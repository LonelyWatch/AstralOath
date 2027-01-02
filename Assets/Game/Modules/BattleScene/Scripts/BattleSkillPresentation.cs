using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using UnityEngine;
using AstralOath.Client.Core.Rendering;
using Object = UnityEngine.Object;

namespace AstralOath.Client.BattleScene
{
    [Serializable]
    public sealed class BattleSkillPresentationAsset
    {
        public string source;
        public TextAsset document;
        public TextAsset atlas;
        public string[] pageNames;
        public Texture2D[] pages;
        public Texture2D texture;
        public Shader blackCurtainShader;
        public Material materialTemplate;
        public bool premultipliedAlpha;
        public float scale;
    }

    // Read-only playback of already committed actions. The transform is the visual child of a slot.
    internal sealed partial class BattleSkillPresentation : IDisposable
    {
        private const float SourcePixel = 0.01f;
        // The native graphs reserve far instant home-relative placements of 4000+
        // source pixels for an offstage hold. Ordinary staged entrances are smaller.
        private const float OffstageParkingPixels = 4000f;
        private const string EffectPath = "effect/";
        private const string BasicHit = "hit_new_blunt_normal.cfx";
        private readonly Transform root;
        private readonly BattleCinematicStage cinematic;
        private readonly Dictionary<string, JObject> graphs;
        private Dictionary<string, JObject> documents => cache.Documents;
        private readonly Dictionary<string, BattleSkillPresentationAsset> assets;
        private Dictionary<string, SkeletonPlayerSource> skeletons => cache.Skeletons;
        private Dictionary<string, Texture2D> textures => cache.Textures;
        private readonly List<(float At, Action Run)> pending = new List<(float, Action)>();
        private readonly List<(float Until, Action<float> Tick, Action Dispose, bool Afterglow)> active =
            new List<(float, Action<float>, Action, bool)>();
        private readonly Dictionary<string, List<Action>> effectStops = new Dictionary<string, List<Action>>(StringComparer.Ordinal);
        private HashSet<string> diagnostics => cache.Diagnostics;
        private readonly SkeletonPlayerFactory skeletonFactory = new SkeletonPlayerFactory();
        private readonly System.Random cosmeticRandom = new System.Random(137);
        private BattlePreviewActor caster;
        private string currentPresentationId;
        internal bool IsVioletSlash => currentPresentationId == "c_violetto_m_skill_03";
        private Vector3 home;
        private Transform casterShadow;
        private Vector3 shadowHome;
        private (Vector3 From, Vector3 GroundFrom, Vector3 To, float Start, float Duration, float Arc, Vector4? Curve, bool HoldFocus)? motion;
        private float time;
        private float? choreographyEnd;
        private float idleReadyAt;

        // One battle owns parsed data. Successive actions share it, never their clocks or live visuals.
        private sealed class SessionCache
        {
            internal readonly SourceLayerOrder Layers = new SourceLayerOrder();
            internal SourceLayerOrder ScreenLayers;
            internal readonly Dictionary<string, JObject> Documents = new Dictionary<string, JObject>(StringComparer.Ordinal);
            internal readonly Dictionary<string, SkeletonPlayerSource> Skeletons = new Dictionary<string, SkeletonPlayerSource>(StringComparer.Ordinal);
            internal readonly Dictionary<string, BattleSkeletonMetadata> Metadata = new Dictionary<string, BattleSkeletonMetadata>(StringComparer.Ordinal);
            internal readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
            internal readonly Dictionary<(BattlePreviewActor, string), (float At, JObject Node, float Duration, JObject[] Modulators)[]> Cues =
                new Dictionary<(BattlePreviewActor, string), (float, JObject, float, JObject[])[]>();
            internal readonly HashSet<string> Diagnostics = new HashSet<string>(StringComparer.Ordinal);
            internal readonly HashSet<string> PreparedAssets = new HashSet<string>(StringComparer.Ordinal);
        }
        private readonly SessionCache cache;
        private readonly Transform worldRoot;
        private readonly Camera camera;
        private readonly Action<bool> cinematicChanged;
        private readonly GameObject background;
        private readonly BattlePreviewActor[] participants;
        private bool cutinPaused;
        private bool incomingHandoff;
        public float StageTime => time;
        internal float FullDuration { get; private set; }
        internal float CutinRemainingSeconds => cinematic?.CutinRemainingSeconds ?? 0f;
        internal bool HidesDefeatPose(BattlePreviewActor victim) =>
            cinematic?.CoversActors == true ||
            (choreographyEnd.HasValue && !BattlePreviewActor.IsBodyVisible(victim.PresentationRenderer));
        internal bool KeepDimStage { set => cinematic.KeepDimStage = value; }
        public IReadOnlyList<float> HitTimes { get; private set; } = Array.Empty<float>();
        private string[] hitEffects = Array.Empty<string>();
        internal string HitEffect(int index) => index < hitEffects.Length ? hitEffects[index] : null;

        public BattleSkillPresentation(Transform worldRoot, TextAsset[] graphs, BattleSkillPresentationAsset[] assets,
            Camera camera = null, Action<bool> cinematicChanged = null, GameObject background = null)
            : this(worldRoot, graphs, assets, camera, cinematicChanged, background, null) { }

        internal BattleSkillPresentation(Transform worldRoot, TextAsset[] graphs, BattleSkillPresentationAsset[] assets,
            Camera camera, Action<bool> cinematicChanged, GameObject background, TextAsset overrides)
            : this(worldRoot, ReadGraphs(graphs, overrides)
                .ToDictionary(graph => (string)graph["id"], StringComparer.Ordinal),
                (assets ?? Array.Empty<BattleSkillPresentationAsset>()).ToDictionary(asset => asset.source, StringComparer.Ordinal),
                new SessionCache(), camera, cinematicChanged, background) { }

        private static IEnumerable<JObject> ReadGraphs(IEnumerable<TextAsset> assets, TextAsset overrides)
        {
            JObject patches = null;
            if (overrides)
            {
                try { patches = SkillTimelineOverrides.ReadCatalog(overrides.text); }
                catch (Exception error) when (error is InvalidOperationException or Newtonsoft.Json.JsonException)
                {
                    Debug.LogError("Cannot read skill timeline overrides: " + error.Message, overrides);
                }
            }

            foreach (var asset in assets.Where(asset => asset))
            {
                var graph = JObject.Parse(asset.text);
                string id = (string)graph["id"];
                if (patches?[id] is JObject patch)
                {
                    try { graph = SkillTimelineOverrides.Apply(graph, patch); }
                    catch (Exception error) when (error is InvalidOperationException or Newtonsoft.Json.JsonException or FormatException or OverflowException)
                    {
                        Debug.LogError("Cannot apply skill timeline override for " + id + ": " + error.Message, overrides);
                    }
                }
                yield return graph;
            }
        }

#if UNITY_EDITOR
        internal IReadOnlyCollection<string> EditorDiagnostics => diagnostics;

        internal IReadOnlyList<(float At, JObject Node, float Duration, JObject[] Modulators)> GetPreparedCues(
            BattlePreviewActor actor, string presentationId)
        {
            Prepare(actor, presentationId);
            var cues = cache.Cues[(actor, presentationId)];
            var derived = ModelTimelineFrames(graphs[presentationId], cues)
                .Where(frame => (frame.Function is "shake" or "event") ||
                    (frame.Function == "effect" && !string.IsNullOrEmpty((string)frame.Parameters["source"])))
                .Select(frame =>
                {
                    var node = (JObject)frame.Parameters.DeepClone();
                    node["etty"] = frame.Function == "effect" ? "EFFECT" : frame.Function == "shake" ? "SHAKE" : "ONEVENT";
                    node["trackSource"] = frame.Source;
                    float duration = frame.Function == "effect" ? EffectDuration((string)node["source"])
                        : frame.Function == "shake" ? ShakeDuration(node) : 0f;
                    if (duration < 0f) WarnSource("Unverified model-timeline direct particle lifetime for " + node["source"] + "; derived cue withheld without a named STOP.");
                    return (frame.At, node, duration, Array.Empty<JObject>());
                }).Where(cue => cue.duration >= 0f);
            return cues.Concat(derived).OrderBy(cue => cue.At).ToArray();
        }
#endif

        private BattleSkillPresentation(Transform worldRoot, Dictionary<string, JObject> graphs,
            Dictionary<string, BattleSkillPresentationAsset> assets, SessionCache cache,
            Camera camera, Action<bool> cinematicChanged, GameObject background,
            Dictionary<Renderer, TargetBody> targetBodyHolds = null)
        {
            this.worldRoot = worldRoot; this.graphs = graphs; this.assets = assets; this.cache = cache;
            this.targetBodyHolds = targetBodyHolds ?? new Dictionary<Renderer, TargetBody>();
            this.camera = camera; this.cinematicChanged = cinematicChanged; this.background = background;
            root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Battle Skill Effects")).transform;
            root.SetParent(worldRoot, false);
            cinematic = new BattleCinematicStage(camera, cinematicChanged, background);
            participants = worldRoot.GetComponentsInChildren<BattlePreviewActor>(true);
            cinematic.SetParticipants(participants.Select(actor => actor.transform.parent).ToArray());
            cinematic.SetHatchTextures(Enumerable.Range(1, 3).Select(index => assets.TryGetValue("effect/bg_hatch_" + index + ".png", out var asset) ? asset.texture : null).ToArray());
            foreach (var item in assets.Values)
                if (item.texture) textures[item.source] = item.texture;
        }

        public BattleSkillPresentation CreateSuccessor()
        {
            var next = new BattleSkillPresentation(worldRoot, graphs, assets, cache, camera, cinematicChanged, background,
                targetBodyHolds);
            cinematic.HandoffTo(next.cinematic);
            next.incomingHandoff = true;
            return next;
        }

        // Only the dungeon run-in has time to parse large effects off-thread. Capture the Unity
        // assets here, then publish the finished metadata on a later tick of the owning battle.
        internal IEnumerator<Task> PrepareEntrySkill(BattlePreviewActor actor, string presentationId, CancellationToken token)
        {
            if (graphs.TryGetValue(presentationId ?? "", out var graph) && !cache.PreparedAssets.Contains(presentationId))
            {
                foreach (var dependency in graph["assets"])
                {
                    string key = (string)dependency["source"];
                    if (!IsEffectSkeleton((string)dependency["type"], key) || cache.Metadata.ContainsKey(key) ||
                        !assets.TryGetValue(key, out var asset) || !asset.document) continue;
                    var source = Skeleton(key, asset);
                    if (source.Json.Length < 32 * 1024) continue;
                    var work = ReadEntrySkeleton(skeletonFactory, source, token);
                    yield return work;
                    token.ThrowIfCancellationRequested();
                    cache.Metadata[key] = work.GetAwaiter().GetResult();
                }
            }
            // The normal path now sees parsed sources and metadata. It owns the small dependencies,
            // actor-specific cues, diagnostics and final PreparedAssets marker in both paths.
            Prepare(actor, presentationId);
        }

        private static async Task<BattleSkeletonMetadata> ReadEntrySkeleton(SkeletonPlayerFactory factory,
            SkeletonPlayerSource source, CancellationToken token)
        {
            await factory.PrepareAsync(source, token).ConfigureAwait(false);
            return await Task.Run(() => BattleSkeletonMetadata.Read(source.Json), token).ConfigureAwait(false);
        }

        private static bool IsEffectSkeleton(string kind, string key) => kind == "skeleton" &&
            (key.StartsWith("effect/", StringComparison.Ordinal) || key.StartsWith("camera/", StringComparison.Ordinal) ||
             key.StartsWith("spani/", StringComparison.Ordinal));

        // Called before input is enabled: prepare immutable sources and install the actor-owned model environment once.
        public void Prepare(BattlePreviewActor actor, string presentationId)
        {
            actor.PreparePresentation();
            actor.EnsureModelEffects(this);
            PrepareFallbackHit();
            if (!graphs.TryGetValue(presentationId ?? "", out var graph) || cache.Cues.ContainsKey((actor, presentationId))) return;
            if (!cache.PreparedAssets.Contains(presentationId))
            {
                foreach (var dependency in graph["assets"])
                {
                    string key = (string)dependency["source"];
                    string kind = (string)dependency["type"];
                    if (!assets.TryGetValue(key, out var asset) || !asset.document) continue;
                    if (IsEffectSkeleton(kind, key))
                    {
                        try { skeletonFactory.Prepare(Skeleton(key, asset)); }
                        catch(Exception error)when(error is NullReferenceException || error is ArgumentException || error is InvalidDataException)
                        {
                            throw new InvalidDataException("Cannot prepare skeleton '"+key+"' for graph '"+presentationId+
                                "'; document="+asset.document.name+"; atlas="+(asset.atlas?asset.atlas.name:"<missing>")+
                                "; atlasCharacters="+(asset.atlas?asset.atlas.text.Length:0)+"; pages="+string.Join(",",asset.pageNames??Array.Empty<string>()),error);
                        }
                        Metadata(key);
                    }
                    else if (kind == "effect" || kind == "particle" || kind == "timeline" || kind == "cutin") Document(key);
                }
                cache.PreparedAssets.Add(presentationId);
            }
            var previous = caster;
            string previousId = currentPresentationId;
            try
            {
                caster = actor; currentPresentationId = presentationId;
                cache.Cues.Add((actor, presentationId), ReadCues(graph).ToArray());
            }
            finally { caster = previous; currentPresentationId = previousId; }
        }

        private void PrepareFallbackHit()
        {
            string key = EffectPath + BasicHit;
            if (cache.PreparedAssets.Contains(key) || !assets.ContainsKey(key)) return;
            if (Document(key)?["primitive"] is JArray primitives)
                foreach (var part in primitives.OfType<JObject>())
                {
                    string source = EffectPath + (string)part["source"];
                    if ((string)part["format"] == "spine" && assets.TryGetValue(source + ".scsp", out var asset))
                    {
                        skeletonFactory.Prepare(Skeleton(source + ".scsp", asset));
                        Metadata(source + ".scsp");
                    }
                    else if ((string)part["format"] == "particle") Document(source + ".particle");
                }
            cache.PreparedAssets.Add(key);
        }

        // A new attack can take control of this actor as its target on the same tick.
        // Keep the pose on the stage clock until the actual return-to-idle mix completes.
        internal float IncludeIdleRecovery(float duration)
        {
            if (!caster || !choreographyEnd.HasValue) return duration;
            // 只补足最后一次归位还欠的混合时间。较长的镜头、特效和提前切换均可消化这段时间。
            choreographyEnd = Mathf.Max(choreographyEnd.Value, idleReadyAt);
            FullDuration = Mathf.Max(FullDuration, choreographyEnd.Value);
            return Mathf.Max(duration, choreographyEnd.Value);
        }

        // presentationId 为 string 演出图标识，actor、primaryTarget 为 BattlePreviewActor 施法者与主目标，
        // targets 为 IReadOnlyList<BattlePreviewActor> 参演目标。按图调度演出，返回 (float ImpactSeconds, float Duration) 首击与主体时长秒数。
        public (float ImpactSeconds, float Duration) Begin(string presentationId, BattlePreviewActor actor,
            BattlePreviewActor primaryTarget, IReadOnlyList<BattlePreviewActor> targets)
        {
            EndAction(incomingHandoff);
            incomingHandoff = false;
            caster = actor;
            actor.UseGraphForm(presentationId);
            actor.BeginPresentationControl();
            currentPresentationId = string.IsNullOrEmpty(presentationId) ? actor.name : presentationId;
            home = actor.transform.localPosition;
            casterShadow = actor.PresentationShadow;
            shadowHome = casterShadow ? ShadowInSlot : Vector3.zero;
            time = 0f;
            var recipients = targets.Where(target => target).Distinct().ToArray();
            if (recipients.Length == 0 && primaryTarget)
                recipients = new[] { primaryTarget };
            var primary = primaryTarget ? primaryTarget : recipients.FirstOrDefault();
            // 单体锤击只有一条牵引轨迹，预览传入整队时也只移动并打击主目标。
            if (presentationId == "c_corvus_m_skill_03" && primary && recipients.Length > 1)
                recipients = new[] { primary };

            if (!graphs.TryGetValue(presentationId ?? "", out var graph))
            {
                float duration = actor.PlayStageAnimation("skill1");
                float sourceHit = actor.GetBattleAnimationEventTime("skill1", "hit");
                float impact = sourceHit >= 0f ? sourceHit : Mathf.Clamp(duration * 0.5f, 0.12f, 0.45f);
                HitTimes = new[] { impact };
                hitEffects = new[] { BasicHit };
                cinematic.Begin(actor.transform, recipients.Select(target => target.transform).ToArray(), false);
                cinematic.ReturnToBaseline(.2f);
                float end = Mathf.Max(duration, impact + .15f);
                FullDuration = end;
                choreographyEnd = end;
                Schedule(duration, actor.PlayBattleIdle);
                idleReadyAt = duration + BattlePreviewActor.IdleRecoveryMixSeconds;
                if (primary) Schedule(impact, () => Cfx(BasicHit, primary, recipients, 5, 1f, Vector2.zero, true));
                return (impact, end);
            }

            var nodes = ((JObject)graph["source"])["entities"].OfType<JObject>().ToArray();
            if (nodes.Any(node => Kind(node) == "LAYOUT" && (int?)node["mode"] != 1 && Number(node, "away_x") < 1280f))
                diagnostics.Add(presentationId + ": source LAYOUT uses a participant visibility mask; self_x/away_x placement and fade curves remain unverified and authored slots are retained.");
            if (nodes.Any(node => Kind(node) == "MOVE"))
                diagnostics.Add(presentationId + ": source MOVE timing, offsets and authored curves are used. Default movement curves and jump arcs are reconstructed.");
            Prepare(actor, presentationId);
            var cues = cache.Cues[(actor, presentationId)];
            // Only an explicit simultaneous MOVE/CAM/EFFECT32 coordinate group shares
            // the original formation origin. Other CAM32 graphs retain recipient anchoring.
            hasFormationHome = cues.Any(move => Kind(move.Node) == "MOVE" && (int?)move.Node["location"] == 32 &&
                move.Node["x"] != null && Number(move.Node, "x") != 0f &&
                cues.Any(cam => Kind(cam.Node) == "CAM" && (int?)cam.Node["location"] == 32 &&
                    Mathf.Abs(cam.At - move.At) < .001f && Number(cam.Node, "x") == Number(move.Node, "x")) &&
                cues.Any(effect => Kind(effect.Node) == "EFFECT" && (int?)effect.Node["location"] == 32 &&
                    Mathf.Abs(effect.At - move.At) < .001f && Number(effect.Node, "x") == Number(move.Node, "x")));
            cinematic.SharedFormationOrigin = hasFormationHome
                ? () => TryGetCasterFormationCenter(item => item.transform.position, out Vector3 center) ? center : (Vector3?)null
                : (Func<Vector3?>)null;
            var main = cues.First(cue => Kind(cue.Node) == "ANI" &&
                ((string)cue.Node["ani"]).StartsWith("skill", StringComparison.Ordinal));
            string animation = (string)main.Node["ani"];
            float clipDuration = Mathf.Max(0.1f, actor.GetBattleAnimationDuration(animation));
            float lead = main.At;
            // Keep the sound on the same sorted, distinct clock as the damage numbers.
            // Some graphs have multiple nodes at a single impact or leave the cue to the skill bank.
            var groups = cues.Where(cue => Kind(cue.Node) == "HIT").GroupBy(cue => cue.At).ToArray();
            float[] hits = groups.Select(group => group.Key).ToArray();
            hitEffects = groups.Select(group => group.Select(cue => (string)cue.Node["effect"])
                .FirstOrDefault(effect => !string.IsNullOrEmpty(effect))).ToArray();
            float impactTime = hits.Length == 0 ? lead + Mathf.Min(.65f, clipDuration * .8f) : hits[0];
            HitTimes = hits.Length == 0 ? new[] { impactTime } : hits;
            float actionEnd = Mathf.Max(lead + clipDuration, hits.Length == 0 ? impactTime + .15f : hits[hits.Length - 1] + .15f);
            float fullEnd = actionEnd;
            var lastBody = cues.Last(cue => Kind(cue.Node) == "ANI");
            float lastBodyEnd = lastBody.At + lastBody.Duration;
            // 按已排序的指令判断最后一个身体动作之后的第一次待机。部分回跳在落地事件即被 IDLE 打断。
            var lastIdle = cues.SkipWhile(cue => cue.Node != lastBody.Node).Skip(1).FirstOrDefault(cue => Kind(cue.Node) == "IDLE");
            float idleAt = lastIdle.Node != null ? lastIdle.At : float.PositiveInfinity;
            idleReadyAt = idleAt + BattlePreviewActor.IdleRecoveryMixSeconds;
            // Some stages restore the battlefield without an IDLE node. Their last body frame
            // can be a silhouette used only by the cinematic (Jenua's passive).
            if (float.IsPositiveInfinity(idleAt))
            {
                var reveal = cues.FirstOrDefault(cue => Kind(cue.Node) == "BGSHOW" &&
                    (bool?)cue.Node["show"] == true && cue.At >= lastBodyEnd - .001f);
                float settleAt = reveal.Node != null ? reveal.At : lastBodyEnd;
                Schedule(settleAt, actor.PlayBattleIdle);
                idleReadyAt = settleAt + BattlePreviewActor.IdleRecoveryMixSeconds;
            }
            // 最后一段跳回仍由自身跳跃事件决定落点。只有没有回程位移的图才从当前坐标补平移。
            if ((string)lastBody.Node["ani"] == "jump_back")
            {
                float takeoff = actor.GetBattleAnimationEventTime("jump_back", "jump");
                float landing = actor.GetBattleAnimationEventTime("jump_back", "landing");
                if (landing <= 0f) landing = actor.GetBattleAnimationEventTime("jump_back", "dust");
                if (landing > takeoff && takeoff >= 0f && landing <= lastBody.Duration &&
                    !cues.Any(c => Kind(c.Node) == "MOVE" && c.At + c.Duration > lastBody.At))
                    Schedule(lastBody.At + takeoff, () => BeginMissingReturn(landing - takeoff));

                // 着地后的余量足够时，在收势里完成混合。保留提前打断的回跳以及单独校正过的落地姿态。
                float blendAt = lastBodyEnd - BattlePreviewActor.IdleRecoveryMixSeconds;
                if (landing > 0f && lastBody.At + landing <= blendAt && idleAt >= lastBodyEnd &&
                    presentationId is not ("c_acha_skill_01" or "c_angelica_skill_01") &&
                    !cues.Any(c => Kind(c.Node) == "MOVE" && c.At + c.Duration > blendAt))
                {
                    Schedule(blendAt, () => StartLayoutIdle(actor));
                    idleReadyAt = lastBodyEnd;
                }
            }
            else if (float.IsFinite(idleAt) && idleAt - lastBodyEnd >= BattlePreviewActor.IdleRecoveryMixSeconds &&
                !cues.Any(c => c.At + c.Duration > lastBodyEnd && (Kind(c.Node) == "MOVE" ||
                    Kind(c.Node) == "NODE_ANI" && (int?)c.Node["target_node"] == 5)))
            {
                // 远程招式的打击与运镜可能继续很久。人物在原地完成动作后就进入待机，不冻结末帧。
                Schedule(lastBodyEnd, BeginStationaryIdle);
            }
            // Sez's CAM 2 and both root-attached bursts track the displaced victim.
            // Only the cinematic follows the body. Combat and formation slots stay put.
            var cameraTargets = recipients.Select(target => target.transform).ToArray();
            if (presentationId == "c_sez_gaien_skill_03" && recipients.Length == 1 && recipients[0].PresentationRenderer)
                cameraTargets[0] = recipients[0].PresentationRenderer.transform;
            cinematic.Begin(actor.transform, cameraTargets,
                cues.Any(cue => Kind(cue.Node) == "CAM" || Kind(cue.Node) == "CUTIN" || Kind(cue.Node) == "BGHATCH"));
            cinematic.FrameSourceCast = presentationId is "c_bellona_a01_skill_03" or "c_charles_skill_03";
            cinematic.FrameConcert = presentationId is "c_tamarinne_skill_02" or "c_tamarinne_skill_02_2";
            // 仅给已核实的同场远程镜头启用构图约束。目标特写、隐身、画外跳跃等仍用各自的原始取景。
            // 同一套弓手起手轨道采用 CAM 32 横移 200，箭雨分支没有这一偏移。
            cinematic.FrameFormationWithCaster = presentationId is
                "c_vivian_skill_02" or "m_banshee_light_skill_03" or
                "c_tywin_skill_03" or "c_silk_skill_03" or "c_dominiel_skill_03" or "c_roman_skill_03" or
                "c_mercedes_skill_02" or "c_mercedes_m_skill_02" or "c_baal_skill_02" or "c_baal_m_skill_02" or
                "c_schuri_skill_02" or "c_schuri_m_skill_02" or "c_iterre_m_skill_02" or "c_staff_dark_skill_03" or
                "c_dizzy_skill_01" or "c_leo_m_skill_03" or "c_melissa_skill_01" or
                "c_cyborg_ice_skill_03" or "c_cyborg_dark_skill_03" ||
                (presentationId.StartsWith("c_bow_", StringComparison.Ordinal) &&
                 nodes.Any(n => Kind(n) == "CAM" && (int?)n["location"] == 32 && Number(n, "x") == 200f));
            if (presentationId == "c_spear_light_c_skill_03")
                cinematic.ReturnFrameAt = cues.FirstOrDefault(c => Kind(c.Node) == "LAYOUT" && (int?)c.Node["mode"] == 1).At;
            if (!cues.Any(cue => Kind(cue.Node) == "CAM" || Kind(cue.Node) == "ZOOM")) cinematic.ReturnToBaseline(.2f);
            foreach (var cue in cues)
            {
                var node = cue.Node;
                float at = cue.At;
                fullEnd = Mathf.Max(fullEnd, at + cue.Duration);
                float blockingEnd = at + cue.Duration;
                if (node == lastBody.Node && (string)node["ani"] == "jump_back")
                    blockingEnd = Mathf.Min(blockingEnd, idleAt);
                if (Kind(node) == "EFFECT")
                {
                    // Successors retain the full source completion edge in ReadCues. A free-running
                    // emitter's last particles can finish after control returns to the battlefield.
                    blockingEnd = node["$directParticleStopAt"] != null ? (float)node["$directParticleStopAt"] :
                        at + EffectDuration((string)node["source"], includeAfterglow: false);
                    if ((int?)node["location"] == 2 && node["locationParam"] == null && at <= idleAt &&
                        idleAt >= HitTimes[HitTimes.Count - 1] && primary != actor)
                        blockingEnd = Mathf.Min(blockingEnd, idleAt);
                }
                actionEnd = Mathf.Max(actionEnd, blockingEnd);
                // Adventurer Ras returns to the battlefield under the white cover.
                // Reset only the camera, backdrop and actor masks at first impact.
                // The five hits and the final particle retain their source timestamps.
                if (presentationId == "c_ras_c_skill_03" && hits.Length == 5 &&
                    (int?)node["guid"] is 12 or 13 or 14 or 15 or 20)
                    at = hits[0];
                switch (Kind(node))
                {
                    case "ANI":
                        Schedule(at, () => actor.PlayStageAnimation((string)node["ani"]));
                        // 后跳最后一帧已直接切到待机，在落地事件后的停顿内完成过渡。
                        if ((string)node["ani"] == "jump_back")
                        {
                            const float settle = .095f;
                            if (node == lastBody.Node && presentationId is "c_acha_skill_01" or "c_angelica_skill_01")
                                idleReadyAt = Mathf.Min(idleReadyAt, at + cue.Duration);
                            if (presentationId == "c_acha_skill_01")
                                Schedule(at + cue.Duration - settle, () => SettleAchates(actor, settle));
                            else if (presentationId == "c_angelica_skill_01")
                                Schedule(at + cue.Duration - BattlePreviewActor.IdleRecoveryMixSeconds, actor.PlayBattleIdle);
                        }
                        break;
                    case "IDLE":
                        // The hammer clip ends far outside the standing pose. Hide only the caster
                        // through the authored flash so the idle mix never sweeps across the screen.
                        if (presentationId == "c_chloe_m_skill_03" && at >= .18f)
                            Schedule(at - .18f, () => HoldTargetLayer(new JObject
                            {
                                ["fadeIn"] = 150, ["duration"] = 220, ["fadeOut"] = 180
                            }, actor, recipients));
                        // 冒险家拉斯的白场已遮住最后的持剑姿势，回到战场的首帧应是待机。
                        if (presentationId == "c_ras_c_skill_03" && (int?)node["guid"] == 7)
                        {
                            if (node == lastIdle.Node) idleReadyAt = at;
                            Schedule(at, () => actor.BlendBattleIdle(0f));
                        }
                        else Schedule(at, () => StartLayoutIdle(actor));
                        break;
                    case "MODEL_BODY":
                        string bodyKey = "model/" + (string)node["model_id"] + ".scsp";
                        if (assets.TryGetValue(bodyKey, out var body))
                            Schedule(at, () => actor.UseSourceBody(body));
                        else WarnSource("Missing MODEL_BODY skeleton " + bodyKey);
                        break;
                    case "HIT":
                        string hit = (string)node["effect"];
                        if (!string.IsNullOrEmpty(hit))
                            Schedule(at, () => Cfx(hit, primary, recipients, 6, 1f,
                                new Vector2(Number(node, "offset_x"), Number(node, "offset_y")), true,
                                new Vector2(Number(node, "rand_x"), Number(node, "rand_y"))));
                        break;
                    case "SHOT":
                        Schedule(at, () => PlayShot(node, primary, cue.Duration));
                        break;
                    case "EFFECT":
                        Schedule(at, () => Effect(node, primary, recipients));
                        break;
                    case "BGSTAGE":
                        // 该节点与相机共享阵型中心 41。舞台只生成一份，镜头推拉、平移时日蚀随场景一起运动。
                        // 两个图层由同一份 CFX 的 globalZ 区分前后，保持源时长，交由演出统一回收。
                        Schedule(at, () => CfxLayered((string)node["source"], primary, recipients,
                            (int?)node["location"] ?? 41, Number(node, "scale", 1f),
                            new Vector2(Number(node, "x"), Number(node, "y")), false,
                            disableAutoFlipX: (bool?)node["disableAutoFlipX"] == true,
                            effectId: (string)node["id"], layerContext: node));
                        break;
                    case "CUTIN":
                        string key = "cut/fhd/" + (string)node["args"] + ".webp";
                        if (assets.TryGetValue(key, out var cutin)) Schedule(at, () => cinematic.PlayCutinWithNode(cutin, node));
                        else Warn("Missing original CUTIN " + key);
                        break;
                    case "CAM" when currentPresentationId == "c_chloe_skill_03" && (int?)node["guid"] == 3:
                        Schedule(at, () => { cinematic.SetCasterParked(false); cinematic.Play(node); });
                        break;
                    case "BGHATCH" when currentPresentationId == "c_ras_skill_03" && (int?)node["guid"] == 4:
                        // The jump holds all three speed lines up to the portrait. Its authored
                        // hold excludes both fades. Leave graph timing and cached nodes intact.
                        var jump = (JObject)node.DeepClone();
                        jump["time"] = Number(node, "time") + Number(node, "fadeIn") + Number(node, "fadeOut");
                        Schedule(at, () => cinematic.Play(jump));
                        break;
                    case "ZOOM" when currentPresentationId == "c_sol_skill_03" && (int?)node["guid"] == 17:
                        // 同一次横向追击由 17 拉远、20 保持。保留受击者末三击主动飞离和收拳后的画外退场。
                        Schedule(at, () => cinematic.PlayWideStrike(node, idleAt));
                        break;
                    case "ZOOM" when currentPresentationId == "c_tenebria_m_skill_03" && (int?)node["guid"] == 23:
                        // 白闪后，云层的八块前景网格只覆盖画面中段。用落球的近景取景，避免露出拼片边界。
                        var cloudZoom = (JObject)node.DeepClone();
                        cloudZoom["scale"] = Number(node, "scale", 1f) * 1.25f;
                        Schedule(at, () => cinematic.Play(cloudZoom));
                        break;
                    case "CAM" when currentPresentationId == "c_tenebria_m_skill_03" && (int?)node["guid"] is 15 or 24:
                        // 云层镜头从 720 高度换算到舞台画幅，近景跟随上升的球心并收窄横向偏移。
                        bool closeUp = (int?)node["guid"] == 24;
                        var cloudCamera = (JObject)node.DeepClone();
                        cloudCamera["x"] = Number(node, "x") / Stage720Scale / (closeUp ? 1.25f : 1f);
                        cloudCamera["y"] = closeUp ? -Number(node, "y") : Number(node, "y") / Stage720Scale;
                        Schedule(at, () => cinematic.Play(cloudCamera));
                        break;
                    case "CAM" when currentPresentationId == "c_dizzy_skill_03" &&
                        (int?)node["location"] == 2 && (int?)node["guid"] is 27 or 31:
                        // A formation passes through the shot before the beam misses. Resolve
                        // the original single-slot camera on the same group as the blast.
                        var formation = (JObject)node.DeepClone();
                        formation["location"] = 42;
                        Schedule(at, () => { cinematic.Play(formation); cinematic.HideCasterUntilLayoutReset(); });
                        break;
                    case "CAM" when currentPresentationId == "c_elphelt_skill_03" && (int?)node["guid"] == 33:
                        Schedule(at, () => cinematic.PlayPairCloseup(node, actor, primary));
                        break;
                    case "CAM" when currentPresentationId == "c_batters_skill_02" && (int?)node["guid"] == 8:
                        // 巴托斯在横移前半段仍有冲刺动作。敌方特写到位时收起施法者与影子，布局回场时统一恢复。
                        Schedule(at, () => cinematic.Play(node));
                        Schedule(at + cue.Duration, cinematic.HideCasterUntilLayoutReset);
                        break;
                    case "CAM" when currentPresentationId == "c_mercedes_a01_skill_03" && (int?)node["guid"] == 14 && float.IsFinite(idleAt):
                        // 魔神的暗影在横移前段仍有施法动作。保留这一段，在切到待机前收起角色和影子。
                        Schedule(at, () => cinematic.Play(node));
                        Schedule(idleAt, cinematic.HideCasterUntilLayoutReset);
                        break;
                    // 流浪者席可、丽迪卡、卡琳从特写直接切入敌方镜头，回到战场时再显示已归位的待机模型。
                    case "CAM" when currentPresentationId == "c_karin_skill_03" && (int?)node["guid"] == 40:
                    case "CAM" when currentPresentationId == "c_silk_m_skill_03" && (int?)node["guid"] == 17:
                    case "CAM" when currentPresentationId == "c_lidica_skill_03" && (int?)node["guid"] == 21:
                    case "CAM" when currentPresentationId == "c_lilias_skill_03" && (int?)node["guid"] == 29:
                    case "CAM" when currentPresentationId == "c_wilderd_m_skill_03" && (int?)node["guid"] == 16:
                    case "CAM" when currentPresentationId == "c_ras_skill_03" && (int?)node["guid"] == 26:
                    case "CAM" when currentPresentationId == "c_bellona_a01_skill_03" && (int?)node["guid"] == 10:
                        // The cut leaves the actor behind. Movement and blend layers may
                        // end mid-shot, but the body and shadow return only at layout reset.
                        Schedule(at, () => { cinematic.Play(node); cinematic.HideCasterUntilLayoutReset(); });
                        break;
                    case "LAYOUT" when currentPresentationId == "c_bellona_a01_skill_03" && (int?)node["guid"] == 4:
                    case "LAYOUT" when (int?)node["mode"] == null && Number(node, "away_x") > 0f &&
                        currentPresentationId is "c_charles_skill_03" or "c_luluka_skill_03" or
                            "c_dizzy_skill_03" or "c_mercedes_skill_03" or "c_zeno_skill_03":
                        // These opening shots exclude the enemy formation until the cut to the
                        // target. Mercedes pans from her own anchor rather than switching to 42.
                        Schedule(at, () => cinematic.HoldCasterShot(node));
                        break;
                    case "CAM" when currentPresentationId == "c_mercedes_skill_03" && (int?)node["guid"] == 14:
                        Schedule(at, () => { cinematic.Play(node); cinematic.RevealLayoutTargets(); });
                        break;
                    case "LAYOUT" when currentPresentationId == "c_sez_gaien_skill_03" &&
                        (int?)node["guid"] == 43 && Number(node, "self_y") == -2000f:
                        // The second layout sends Sez offstage. Keep node 48's victim
                        // visible for the aerial combo, then let layout 24 restore both.
                        Schedule(at, cinematic.HideCasterUntilLayoutReset);
                        break;
                    case "LAYOUT" when (int?)node["mode"] == 1:
                        Schedule(at, () => { RestoreCasterLayout(node); cinematic.Play(node); });
                        break;
                    case "CAM": case "ZOOM": case "DARK": case "BGSHOW": case "BGHATCH": case "LAYOUT":
                        Schedule(at, () => cinematic.Play(node));
                        break;
                    case "STOP":
                        // A foreground screen cover still occupies the camera during its release.
                        // Let that visible reveal finish before the action resets the cinematic.
                        foreach (var cover in cues.Where(previous => previous.At <= at && Kind(previous.Node) == "DARK" &&
                                     Number(previous.Node, "globalZ", -1f) > 0f && Number(previous.Node, "duration", -1f) < 0f &&
                                     previous.Node["id"] != null && (string)previous.Node["id"] == (string)node["targetId"]))
                            actionEnd = Mathf.Max(actionEnd, at + Seconds(cover.Node, "fadeOut"));
                        Schedule(at, () => { StopEffects(node); StopTargetLayer(node); cinematic.Play(node); });
                        break;
                    case "MOVE":
                        Schedule(at, () => PlayMove(node, primary, recipients, cue.Duration));
                        break;
                    case "NODE_ANI":
                        Schedule(at, () => PlayNodeAnimation(node, at, recipients));
                        break;
                    case "COLOR_BLEND" when currentPresentationId == "c_ravi_m_skill_03" &&
                        (int?)node["guid"] == 27 && (string)node["id"] == "target1":
                        // 同名正常色层接替起手隐身层，并结束 LAYOUT 23 的单人镜头。
                        // 等到 STOP 22 才释放会错过空中交锋。
                        Schedule(at, () =>
                        {
                            cinematic.RevealLayoutTargets();
                            StopTargetLayer(new JObject { ["targetId"] = (string)node["id"] });
                        });
                        break;
                    case "COLOR_BLEND":
                        if (IsBodyHide(node, at, cues))
                            Schedule(at, () => HoldTargetLayer(node, primary, recipients));
                        else diagnostics.Add($"{currentPresentationId}: COLOR_BLEND {node["guid"]} tint layering is pending source verification.");
                        break;
                    case "SHAKE":
                        Schedule(at, () => PlayShake(node));
                        break;
                    case "PPEFFECT":
                        Schedule(at, () =>
                        {
                            if (!cinematic.PlayPostEffect(node, cue.Modulators.Select(ResolvePostModulator).ToArray()))
                                WarnSource($"PPEFFECT program '{node["program"]}' could not play at node {node["guid"]}.");
                        });
                        break;
                }
            }
            // STG completion, camera cues, and hits remain authoritative for the visual action.
            // Model-timeline effects can leave particles after their authored emission windows.
            foreach (var frame in ModelTimelineFrames(graph, cues))
            {
                var node = frame.Parameters;
                switch (frame.Function)
                {
                    case "effect" when !string.IsNullOrEmpty((string)node["source"]):
                        string source = (string)node["source"];
                        fullEnd = Mathf.Max(fullEnd, frame.At + EffectDuration(source));
                        actionEnd = Mathf.Max(actionEnd, frame.At + EffectDuration(source, includeAfterglow: false));
                        Schedule(frame.At, () => CfxLayered(source, actor, recipients, (int?)node["location"] ?? 1,
                            Number(node, "scale", 1f), new Vector2(Number(node, "x"), Number(node, "y")),
                            false, anchorName: (string)node["locationBone"] ?? (string)node["locationParam"],
                            modelTimeline: true, layerContext: node));
                        break;
                    case "remove":
                        string removeId = (string)node["targetId"];
                        Schedule(frame.At, () => { RemoveModelEffect(removeId); actor.RemoveModelEffect(removeId); });
                        break;
                    case "shake":
                        actionEnd = Mathf.Max(actionEnd, frame.At + ShakeDuration(node));
                        Schedule(frame.At, () => PlayShake(node));
                        break;
                }
            }

            FullDuration = Mathf.Max(actionEnd, fullEnd);
            choreographyEnd = actionEnd;
            Tick(0f);
            return (impactTime, actionEnd);
        }

        internal float WallDuration(BattlePreviewActor actor, string graphId, float stageDuration)
        {
            float duration = stageDuration / StageRate;
            foreach (var cue in cache.Cues[(actor, graphId)])
            {
                if (cue.At > stageDuration || Kind(cue.Node) != "CUTIN") continue;
                string key = "cut/fhd/" + (string)cue.Node["args"] + ".webp";
                if (assets.TryGetValue(key, out var asset) && asset.document)
                    duration += BattleCinematicStage.CutinDuration(JObject.Parse(asset.document.text));
            }
            return duration;
        }

        private JObject ResolvePostModulator(JObject modulator)
        {
            if (Kind(modulator) != "RANDOM_VALUE" || (string)modulator["name"] != "u_range") return modulator;
            // Use one cosmetic sample for the cue. The source sampling cadence is unverified.
            var prepared = (JObject)modulator.DeepClone();
            prepared["value"] = Sample(Number(modulator, "lower"), Number(modulator, "upper"));
            return prepared;
        }

        // graph 为 JObject 演出图。解析节点触发与完成边并过滤已中断的旧特写，返回按起点排序的
        // IEnumerable<(float At, JObject Node, float Duration, JObject[] Modulators)>，依次为起始秒、节点、时长秒及调制节点。
        private IEnumerable<(float At, JObject Node, float Duration, JObject[] Modulators)> ReadCues(JObject graph)
        {
            var source = graph["source"];
            var additions = graph["additions"];
            var nodes = source["entities"].OfType<JObject>()
                .Concat(additions?["entities"]?.OfType<JObject>() ?? Enumerable.Empty<JObject>()).ToArray();
            if ((int?)graph["animationIndex"] is int animationIndex)
            {
                if (animationIndex < 1 || animationIndex > 3)
                    throw new FormatException("Unsupported source skill animation index " + animationIndex);
                for (int index = 0; index < nodes.Length; index++)
                {
                    string name = (string)nodes[index]["ani"];
                    if (name == null || !name.Contains("{idx}")) continue;
                    var resolved = (JObject)nodes[index].DeepClone();
                    resolved["ani"] = name.Replace("{idx}", animationIndex.ToString(CultureInfo.InvariantCulture));
                    nodes[index] = resolved;
                }
            }
            var byId = nodes.ToDictionary(node => (int)node["guid"]);
            var edges = source["connections"].OfType<JObject>()
                .Concat(additions?["connections"]?.OfType<JObject>() ?? Enumerable.Empty<JObject>()).ToLookup(edge => (int)edge["from"]);
            var earliest = new Dictionary<int, (float At, int Order, float Duration)>();
            var model = caster.GraphMetadata((string)graph["id"]);
            var timelineEvents = (graph["assets"] ?? new JArray()).Where(item => (string)item["type"] == "timeline")
                .Select(item => Document((string)item["source"])?["timeline"]?["default"])
                .OfType<JObject>().ToArray();
            float EventTime(string animation, string name)
            {
                if (string.IsNullOrEmpty(animation) || string.IsNullOrEmpty(name)) return -1f;
                float spineTime = model == null ? caster.GetBattleAnimationEventTime(animation, name) :
                    model.Events.TryGetValue(animation, out var events) && events.TryGetValue(name, out var time) ? time : -1f;
                if (spineTime >= 0f) return spineTime;
                return timelineEvents.SelectMany(timeline => timeline[animation]?["frames"]?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
                    .Where(frame => (string)frame["func"] == "event" && (string)frame["param"]?["name"] == name)
                    .Select(frame => Seconds(frame, "time")).DefaultIfEmpty(-1f).Min();
            }
            // A simultaneous camera track can mark the end of the scene while petals
            // continue to drain. Keep their full visual lifetime and other completion edges.
            float CutinBoundary(JObject effect, float duration)
            {
                float choreography = EffectDuration((string)effect["source"], includeAfterglow: false);
                if (choreography <= 0f || choreography >= duration) return duration;
                float cameraEnd = 0f;
                foreach (var edge in edges[(int)effect["guid"]])
                {
                    if ((int?)edge["when"] != 1) continue;
                    var camera = byId[(int)edge["to"]];
                    if (Kind(camera) != "CAM" || camera[SkillTimelineOverrides.AbsoluteTimeField] != null ||
                        Seconds(camera, "time") <= 0f) continue;
                    cameraEnd = Mathf.Max(cameraEnd, Seconds(edge, "delay") + Seconds(camera, "time"));
                }
                // Camera keys are integer milliseconds. Spine key times retain sub-millisecond precision.
                return Mathf.Abs(cameraEnd - choreography) <= .001f ? choreography : duration;
            }

            int ordinal = 0;
            void Visit(JObject node, float at, HashSet<int> path, string animation = null,
                float animationStart = 0f, float? durationOverride = null)
            {
                int id = (int)node["guid"];
                if (node[SkillTimelineOverrides.AbsoluteTimeField] != null)
                    at = Seconds(node, SkillTimelineOverrides.AbsoluteTimeField);
                if (path.Contains(id) || (earliest.TryGetValue(id, out var old) && old.At <= at)) return;
                float duration = durationOverride ?? Completion(node, model);
                // A directly authored infinite emitter is resolved against an independently reachable STOP below.
                // Its completion edges cannot be traversed using a fabricated zero-length lifetime.
                float finish = at + Mathf.Max(0f, duration);
                float? jumpStart = null;
                if (Kind(node) == "ANI") { animation = (string)node["ani"]; animationStart = at; }
                if (Kind(node) == "ANI_SCOPE")
                {
                    string from = (string)node["from"];
                    float start = string.IsNullOrEmpty(from) ? 0f : EventTime(animation, from);
                    string to = (string)node["to"];
                    float end = EventTime(animation, to);
                    // All four skeleton rigs mark jump_forward contact with dust at
                    // 0.6333s. Their second skill leaves the end open until 0.6666s.
                    string graphId = (string)graph["id"];
                    if (end < 0f && to == "landing" &&
                        ((animation == "jump_forward" && graphId?.StartsWith("c_skeleton_", StringComparison.Ordinal) == true) ||
                         ((graphId is "c_rose_skill_01" or "c_rose_m_skill_01") && animation is "jump_forward" or "jump_back")))
                        end = EventTime(animation, "dust");
                    // 有些回跳片段从首帧起飞，仅写 landing。按片段时间还原行程，不移动落点时刻。
                    if (animation == "jump_back" && from == "jump" && start < 0f && to == "landing" && end > 0f)
                        start = 0f;
                    if (start >= 0f && end < 0f)
                    {
                        end = model?.Duration(animation) ?? caster.GetBattleAnimationDuration(animation);
                        if (!string.IsNullOrEmpty(to))
                            WarnSource($"Missing {animation}/{to}; the scope ends with the original clip.");
                    }
                    if (end >= 0f) finish = Mathf.Max(at, animationStart + end);
                    else Warn("Missing source ANI_SCOPE end event " + animation + "/" + node["to"]);
                    if (start >= 0f && end >= start) jumpStart = Mathf.Clamp(animationStart + start, at, finish);
                }
                float displayDuration = duration < 0f ? duration : finish - at;
                // Tint completion schedules successors even while its rendering is unsupported.
                // It must not acquire presentation ownership that the original cue did not have.
                if (Kind(node) == "COLOR_BLEND" && Number(node, "duration") > 0f &&
                    !((int?)node["blend_target"] is 55 or 66 && Number(node, "alpha_channel", 1f) == 0f &&
                        string.IsNullOrEmpty((string)node["id"])))
                    displayDuration = Seconds(node, "time");
                earliest[id] = (at, ordinal++, displayDuration);
                path.Add(id);
                foreach (var edge in edges[id])
                {
                    int when = (int?)edge["when"] ?? 0;
                    if (when == 2 && Kind(node) == "PPEFFECT") continue;
                    if (when != 0 && when != 1)
                    {
                        WarnSource($"Unsupported STG connection when={when} ({id} -> {edge["to"]}).");
                        continue;
                    }
                    var next = byId[(int)edge["to"]];
                    if (when == 0 && duration < 0f)
                    {
                        WarnSource("Unverified direct particle completion edge " + id + " -> " + edge["to"] + "; waiting for an independently reachable STOP.");
                        continue;
                    }
                    float nextAt = when == 0 ? finish : at;
                    float? nextDuration = null;
                    // Style 2 travel and camera commands without their own time occupy the
                    // named scope window. An explicit camera time (including zero) retains the
                    // declared completion edge; start edges and delays retain their source meaning.
                    string nextKind = Kind(next);
                    if (when == 0 && nextKind == "CUTIN" && Kind(node) == "EFFECT" && !durationOverride.HasValue)
                        nextAt = at + CutinBoundary(node, duration);
                    // Charles switches from the slash to the sky when the foreground, camera
                    // and formation clips end together. The trailing sparks keep their own lifetime.
                    if (when == 0 && !durationOverride.HasValue &&
                        (string)node["source"] == "charles_skill_03_02.cfx" &&
                        (string)next["source"] == "charles_skill_03_03.cfx")
                        nextAt = at + EffectDuration((string)node["source"], includeAfterglow: false);
                    // 变身立绘第 29 帧结束，0.8 秒起的白闪遮住场景交接。星屑继续播放，不能阻塞回场。
                    if (when == 0 && !durationOverride.HasValue && (string)graph["id"] == "c_tamarinne_skill_03" &&
                        (string)node["source"] == "tamarinne_skill_03_03.cfx" && nextKind is "LAYOUT" or "IDLE")
                        nextAt = at + EffectDuration((string)node["source"], includeAfterglow: false);
                    // 直线回跳由 jump_back 本身表现腾空。无显式时长的归位仍应从起跳平移至落地。
                    bool returnHome = animation == "jump_back" && (int?)next["style"] == 1 &&
                        (int?)next["location"] == 11 && next["time"] == null;
                    bool scopeTravel = nextKind == "MOVE" && ((int?)next["style"] == 2 || returnHome);
                    bool scopeCamera = (nextKind == "CAM" || nextKind == "ZOOM") && next["time"] == null;
                    // 杀手卡尔图哈用开始边触发整段回跳，起跳标记正好在首帧。保留显式时长与延迟。
                    bool takeoff = when == 1 && next["time"] == null && animation == "jump_back" && jumpStart == at;
                    if ((when == 0 || takeoff) && jumpStart.HasValue && (scopeTravel || scopeCamera))
                    {
                        nextAt = jumpStart.Value;
                        nextDuration = Seconds(next, "time", finish - nextAt);
                    }
                    // 萝菲的手持斧槽在第 29 帧清空，早于 jump_max 两帧。投掷和随后的命中从离手开始计时。
                    if (when == 0 && jumpStart.HasValue && (string)graph["id"] == "c_ravi_skill_03" &&
                        animation == "skill3_1" && (string)next["source"] == "ravi_skeff_sk3_throw.cfx")
                        nextAt = Mathf.Max(at, jumpStart.Value - 2f / 30f);
                    Visit(next, nextAt + Seconds(edge, "delay"), path, animation, animationStart, nextDuration);
                }
                if (Kind(node) == "ANI")
                    foreach (var listener in nodes.Where(item => Kind(item) == "ONEVENT" && (string)item["ani"] == animation))
                    {
                        // A handled hit marker with no subscribers is metadata when HIT
                        // already owns impact timing. Connected listeners still need the clip event.
                        if ((bool?)listener["handled"] == true && (string)listener["name"] == "hit" &&
                            !edges.Contains((int)listener["guid"]) && nodes.Any(item => Kind(item) == "HIT"))
                            continue;
                        float eventTime = EventTime(animation, (string)listener["name"]);
                        if (eventTime >= 0) Visit(listener, at + eventTime, path, animation, at);
                        else WarnSource($"Missing source event {animation}/{listener["name"]}.");
                    }
                path.Remove(id);
            }
            Visit(byId[(int)graph["source"]["entrypoint"]["start"]], 0f, new HashSet<int>());
            // 已被回场分支抢占的镜头，完成边不能重新接管。只清理末端无延时的 CAM → 特写 ZOOM，
            // 不影响显式零时长切镜、手调时间、独立分支和带后继节点的镜头。
            foreach (var track in edges)
            {
                if (Kind(byId[track.Key]) != "CAM" || !earliest.TryGetValue(track.Key, out var previous) || previous.Duration <= 0f)
                    continue;
                foreach (var edge in track)
                {
                    int cut = (int)edge["to"];
                    var node = byId[cut];
                    if (((int?)edge["when"] ?? 0) != 0 || Seconds(edge, "delay") != 0f || Kind(node) != "CAM" ||
                        node["time"] != null || node[SkillTimelineOverrides.AbsoluteTimeField] != null ||
                        (int?)node["location"] != null || !earliest.TryGetValue(cut, out var next) ||
                        !Mathf.Approximately(next.At, previous.At + previous.Duration) || edges[cut].Count() != 1)
                        continue;
                    var pair = edges[cut].First();
                    int close = (int)pair["to"];
                    var zoom = byId[close];
                    if ((int?)pair["when"] != 1 || Seconds(pair, "delay") != 0f || Kind(zoom) != "ZOOM" ||
                        zoom["time"] != null || zoom[SkillTimelineOverrides.AbsoluteTimeField] != null ||
                        Number(zoom, "scale", 1f) <= 1f || edges.Contains(close)) continue;
                    // 里科黎司的 59 → 61 / 62 与归位 38 → 33 / 34 并行，旧特写迟到约 0.32 秒。
                    bool reset = earliest.Any(c => c.Value.At > previous.At && c.Value.At <= next.At &&
                        Kind(byId[c.Key]) == "LAYOUT" && (int?)byId[c.Key]["mode"] == 1);
                    if (!reset || !earliest.Any(c => c.Value.At > previous.At && c.Value.At < next.At &&
                        c.Value.At + c.Value.Duration > next.At && Kind(byId[c.Key]) == "CAM" &&
                        Number(byId[c.Key], "location") == 0f && Number(byId[c.Key], "x") == 0f && Number(byId[c.Key], "y") == 0f))
                        continue;
                    earliest.Remove(cut);
                    earliest.Remove(close);
                }
            }
            var directStops = new Dictionary<int, float>();
            foreach (int id in earliest.Keys.ToArray())
            {
                var cue = earliest[id]; var node = byId[id];
                if (cue.Duration >= 0f) continue;
                string effectId = (string)node["id"];
                var stops = earliest.Where(item => Kind(byId[item.Key]) == "STOP" &&
                    !string.IsNullOrEmpty(effectId) && (string)byId[item.Key]["targetId"] == effectId && item.Value.At >= cue.At)
                    .Select(item => item.Value.At).ToArray();
                if (stops.Length == 0)
                {
                    WarnSource("Unverified direct particle lifetime for " + node["source"] + "; no independently reachable named STOP. Effect withheld.");
                    earliest.Remove(id); continue;
                }
                string key = (string)node["source"];
                if (!key.StartsWith(EffectPath, StringComparison.Ordinal)) key = EffectPath + key;
                DirectParticleDuration(key, true, out float tail);
                float stop = stops.Min();
                directStops[id] = stop;
                earliest[id] = (cue.At, cue.Order, stop - cue.At + tail);
            }
            IEnumerable<JObject> PostModulators(int parent)
            {
                foreach (var edge in edges[parent].Where(item => (int?)item["when"] == 2))
                {
                    if (Seconds(edge, "delay") > 0f)
                    {
                        WarnSource("Unsupported delayed source PPEFFECT modulation at " + parent);
                        continue;
                    }
                    yield return byId[(int)edge["to"]];
                }
            }

            return earliest.OrderBy(cue => cue.Value.At).ThenBy(cue => cue.Value.Order).Select(cue =>
            {
                var node = byId[cue.Key];
                string kind = Kind(node);
                if (directStops.TryGetValue(cue.Key, out float stop))
                {
                    node = (JObject)node.DeepClone();
                    node["$directParticleStopAt"] = stop;
                }
                if ((kind == "CAM" || kind == "ZOOM") && node["time"] == null && cue.Value.Duration > 0f)
                {
                    // Cinematic playback consumes node time. Materialize inherited timing only
                    // in the prepared cue, leaving the shared source graph immutable.
                    node = (JObject)node.DeepClone();
                    node["time"] = cue.Value.Duration * 1000f;
                }
                var modulators = kind == "PPEFFECT" ? PostModulators(cue.Key).ToArray() : Array.Empty<JObject>();
                return (cue.Value.At, node, cue.Value.Duration, modulators);
            });
        }

        private float Completion(JObject node, BattleSkeletonMetadata model)
        {
            switch (Kind(node))
            {
                case "ANI": return model?.Duration((string)node["ani"]) ?? caster.GetBattleAnimationDuration((string)node["ani"]);
                case "ANI_POS": return Seconds(node, "delay");
                case "CUTIN": return 0f; // Wall-clock suspension; source successors remain at the same stage time.
                case "DARK": return Number(node, "duration", -1f) < 0f ? 0f : Seconds(node, "duration") + Seconds(node, "fadeOut");
                case "COLOR_BLEND" when Number(node, "duration") > 0f:
                    return Seconds(node, "duration") + Seconds(node, "fadeOut");
                case "EFFECT": return EffectDuration((string)node["source"]);
                case "SHAKE": return ShakeDuration(node);
                case "NODE_ANI": return NodeAnimationDuration(node);
                case "PPEFFECT": return Seconds(node, "duration");
                default: return Seconds(node, "time");
            }
        }

        private float EffectDuration(string source, bool includeAfterglow = true)
        {
            if (string.IsNullOrEmpty(source)) return 0f;
            string key = EffectKey(source);
            if (key.EndsWith(".particle", StringComparison.Ordinal))
                return DirectParticleDuration(key, includeAfterglow, out _);
            var parts = EffectPrimitives(key)?.OfType<JObject>().ToArray();
            if (parts == null) return 0f;
            var ends = parts.Select(part => Mathf.Max(0f, UpperNumber(part, "delay")) / 1000f +
                (includeAfterglow ? PrimitiveDuration(part) : ChoreographyPrimitiveDuration(part))).ToArray();
            var independent = (float[])ends.Clone();
            static bool HasScalarParentFields(JObject part)
            {
                // Planning must not call ReadPrimitive: ranges and axes would sample or alter state.
                foreach (string field in new[] { "delay", "x", "y", "globalZ", "z", "lifeTime", "scale", "rotate", "timeScale" })
                    if (part[field] != null && !TryScalar(part[field].ToString(), out _)) return false;
                return part["timeScale"] == null || Number(part, "timeScale") > 0f;
            }
            for (int index = 0; index < parts.Length; index++)
            {
                string childFormat = (string)parts[index]["format"];
                if (childFormat != "spine" && childFormat != "particle") continue;
                string attach = (string)parts[index]["attach"];
                if (string.IsNullOrEmpty(attach)) continue;
                string[] target = attach.Split('/');
                if (target.Length != 2 || target.Any(string.IsNullOrEmpty)) continue;
                var matches = parts.Select((part, at) => (part, at))
                    .Where(item => (string)item.part["source"] == target[0]).ToArray();
                if (matches.Length != 1) continue;
                var parent = matches[0].part;
                int parentIndex = matches[0].at;
                // This proof covers a direct, uniquely named finite Spine parent in this invocation.
                // Ambiguous, chained, cyclic or not-yet-active parents keep their independent upper bound.
                if ((string)parent["format"] != "spine" || !string.IsNullOrEmpty((string)parent["attach"]) ||
                    !HasScalarParentFields(parent) ||
                    !TryScalar(parent["delay"]?.ToString() ?? "0", out float parentDelay) ||
                    !TryScalar(parts[index]["delay"]?.ToString() ?? "0", out float childDelay)) continue;
                parentDelay = Mathf.Max(0f, parentDelay); childDelay = Mathf.Max(0f, childDelay);
                if (parentDelay > childDelay || (parentDelay == childDelay && parentIndex >= index)) continue;
                string parentKey = EffectPath + (string)parent["source"] + ".scsp";
                var rig = Document(parentKey);
                if (!(rig?["bones"] is JArray bones) || !bones.Any(bone => (string)bone["name"] == target[1])) continue;
                var skeleton = Metadata(parentKey);
                string animation = InitialSpineAnimation(parent, parentKey, skeleton);
                bool singleClip = animation != null && ((string)parent["ani"] == animation ||
                    (parent["ani"] == null && skeleton.Durations.Count == 1)) &&
                    !(parent["actions"] as JArray ?? new JArray()).OfType<JObject>()
                        .Any(action => (string)action["action"] is string name && skeleton.Durations.ContainsKey(name));
                int parentLoop = 0;
                if (parent["loop"] != null && (!int.TryParse(parent["loop"].ToString(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out parentLoop) || (parentLoop != 0 && parentLoop != 1))) continue;
                bool explicitLifetime = TryScalar(parent["lifeTime"]?.ToString(), out float milliseconds) && milliseconds >= 0f;
                if (!singleClip || skeleton.Duration(animation) <= 0f || (!explicitLifetime && (parentLoop == 1 ||
                    TrySpineLoop(parent, skeleton, out _, out _, out _)))) continue;
                ends[index] = Mathf.Min(ends[index], independent[parentIndex]);
            }
            return ends.DefaultIfEmpty(0f).Max();
        }

        private static string EffectKey(string source)
        {
            string key = source.StartsWith(EffectPath, StringComparison.Ordinal) ? source : EffectPath + source;
            return key.EndsWith(".scsp", StringComparison.Ordinal) || key.EndsWith(".particle", StringComparison.Ordinal) ||
                key.EndsWith(".cfx", StringComparison.Ordinal) ? key : key + ".cfx";
        }

        // key（string）是规范化资源地址。返回 JArray，供时长预算和播放共用。无文档时返回 null。
        private JArray EffectPrimitives(string key)
        {
            const string extension = ".scsp";
            if (!key.EndsWith(extension, StringComparison.Ordinal))
            {
                var parts = Document(key)?["primitive"] as JArray;
                // 这两份原表只写了裸 root。仅在第一项为已核对的唯一骨骼、第二项为对应粒子时补父名，
                // 让时长估算和实际绑定都遵守同一父节点的寿命，保留原始缓存和其他资源的歧义告警。
                if (parts?.Count == 2 && parts[0] is JObject rig && parts[1] is JObject particle &&
                    (string)rig["format"] == "spine" && (string)particle["format"] == "particle" &&
                    (string)particle["attach"] == "root" && (key, (string)rig["source"], (string)particle["source"]) is
                        ("effect/twohanded_skill_04.cfx", "twohanded_sk4", "yellow_splash") or
                        ("effect/onehanded_eff_skill_05.cfx", "onehanded_a_dark_sk5", "blue_wide_pati"))
                {
                    parts = (JArray)parts.DeepClone();
                    parts[1]["attach"] = (string)rig["source"] + "/root";
                }
                return parts;
            }
            if (!assets.TryGetValue(key, out var asset) || !asset.document)
            {
                Warn("Missing skill presentation asset " + key);
                return null;
            }
            string stem = key.Substring(EffectPath.Length, key.Length - EffectPath.Length - extension.Length);
            return new JArray(new JObject { ["format"] = "spine", ["source"] = stem });
        }

        // Negative means authored unbounded emission, never a graph duration or a timeout fallback.
        private float DirectParticleDuration(string key, bool includeTail, out float maximumTail)
        {
            maximumTail = 0f;
            var emitters = Document(key)?["emitters"] as JArray;
            if (emitters == null) return -1f;
            bool unbounded = false; float end = 0f;
            foreach (var emitter in emitters.OfType<JObject>().Where(item => (bool?)item["disable"] != true))
            {
                float life = Mathf.Max(.01f, Number(emitter, "particleLifespan") + Mathf.Abs(Number(emitter, "particleLifespanVariance")));
                maximumTail = Mathf.Max(maximumTail, life);
                bool burst = (int?)emitter["burningType"] == 1;
                float duration = Number(emitter, "duration");
                if (!burst && duration < 0f) { unbounded = true; continue; }
                float start = Mathf.Max(0f, Number(emitter, "startDelay") + Mathf.Abs(Number(emitter, "startDelayVar")));
                float repeats = Mathf.Max(0f, Number(emitter, "repeat") - 1f) * Number(emitter, "interval");
                end = Mathf.Max(end, start + repeats + (burst ? 0f : duration) + (includeTail ? life : 0f));
            }
            return unbounded ? -1f : end;
        }

        // Model-timeline effects preserve authored Spine clips, emission windows, and explicit lifetimes.
        private float ChoreographyPrimitiveDuration(JObject part)
        {
            if ((string)part["format"] != "particle" || UpperNumber(part, "lifeTime", -1f) >= 0f)
                return PrimitiveDuration(part);
            float speed = PrimitiveSpeed(part);
            if (speed <= 0f) return 0f;
            // 半速背景火星可以跨行动继续飘落，交接只需等到点火。完整寿命仍由 PrimitiveDuration 管理。
            if ((string)part["source"] == "ken_sk3nbg" && speed == .5f && part["attach"] == null)
                return 0f;
            var emitters = Document(EffectPath + (string)part["source"] + ".particle")?["emitters"] as JArray;
            if (emitters == null) return PrimitiveDuration(part);
            float end = 0f;
            foreach (var emitter in emitters.OfType<JObject>().Where(item => (bool?)item["disable"] != true))
            {
                bool burst = (int?)emitter["burningType"] == 1;
                float duration = Number(emitter, "duration");
                // Unknown/unbounded emitters keep the existing explicit diagnostic fallback.
                if (!burst && duration < 0f) return PrimitiveDuration(part);
                float start = Mathf.Max(0f, Number(emitter, "startDelay") + Mathf.Abs(Number(emitter, "startDelayVar")));
                float repetitions = Mathf.Max(0f, Number(emitter, "repeat") - 1f) * Number(emitter, "interval");
                end = Mathf.Max(end, start + repetitions + (burst ? 0f : duration));
            }
            return end / speed;
        }

        private float PrimitiveDuration(JObject part)
        {
            float lifetime = UpperNumber(part, "lifeTime", -1f);
            string source = EffectPath + (string)part["source"];
            float speed = PrimitiveSpeed(part);
            if (speed <= 0f) return 0f;
            if ((string)part["format"] == "spine")
            {
                string key = source + ".scsp";
                var skeleton = Metadata(key);
                string animation = InitialSpineAnimation(part, key, skeleton);
                if (animation == null) return 0f;
                if (lifetime >= 0f) return lifetime / 1000f;
                float duration = skeleton.Duration(animation) / speed;
                if (TrySpineLoop(part, skeleton, out _, out string loop, out _)) duration += skeleton.Duration(loop) / speed;
                foreach (var action in (part["actions"] as JArray ?? new JArray()).OfType<JObject>())
                    if ((string)action["action"] == "Opacity")
                        duration = Mathf.Max(duration, Seconds(action, "delay") + Seconds(action, "interval"));
                    else if ((string)action["action"] != "Color" && HasSpineAction(key, skeleton, (string)action["action"]))
                        duration = Mathf.Max(duration, Seconds(action, "delay") + skeleton.Duration((string)action["action"]) / speed);
                return duration;
            }
            if (lifetime >= 0f) return lifetime / 1000f;
            if ((string)part["format"] != "particle") return 0f;

            var emitters = Document(source + ".particle")?["emitters"] as JArray;
            if (emitters == null) return 1.8f;
            float end = 0f;
            foreach (var emitter in emitters.OfType<JObject>().Where(item => (bool?)item["disable"] != true))
            {
                bool burst = (int?)emitter["burningType"] == 1;
                float duration = Number(emitter, "duration");
                if (!burst && duration < 0f)
                {
                    end = Mathf.Max(end, 1.8f);
                    continue;
                }
                float start = Mathf.Max(0f, Number(emitter, "startDelay") + Mathf.Abs(Number(emitter, "startDelayVar")));
                float repetitions = Mathf.Max(0f, Number(emitter, "repeat") - 1f) * Number(emitter, "interval");
                float life = Mathf.Max(.01f, Number(emitter, "particleLifespan") + Mathf.Abs(Number(emitter, "particleLifespanVariance")));
                end = Mathf.Max(end, (start + repetitions + (burst ? 0f : duration) + life) / speed);
            }
            return end;
        }

        // CFX ani selects the initial clip; actions remain separately delayed transitions.
        // Use the same choice for graph completion and native playback so the visual is not retired early.
        private string InitialSpineAnimation(JObject part, string key, BattleSkeletonMetadata skeleton)
        {
            string requested = (string)part["ani"];
            if (requested != null)
            {
                if (skeleton.Durations.ContainsKey(requested)) return requested;
                if (TrySpineLoop(part, skeleton, out string first, out _, out _)) return first;
                WarnSource($"Unknown CFX animation '{requested}' in '{key}'.");
                return null;
            }
            if (skeleton.Duration("animation") > 0f) return "animation";
            if (skeleton.Duration("idle") > 0f) return "idle";
            foreach (var clip in skeleton.Durations)
                if (clip.Value > 0f) return clip.Key;
            WarnSource($"No playable CFX animation in '{key}'.");
            return null;
        }

        private static bool TrySpineLoop(JObject part, BattleSkeletonMetadata skeleton,
            out string first, out string loop, out string end)
        {
            first = loop = end = null;
            string requested = (string)part["ani"];
            if (string.IsNullOrEmpty(requested) || skeleton.Durations.ContainsKey(requested)) return false;
            string[] clips = requested.Split(',');
            // Preserve the verified legacy three-phase convention; arbitrary pairs need an authored loop flag.
            bool pair = clips.Length == 2 && ((int?)part["loop"] == 1 || requested == "intro,loop");
            bool triple = requested == "intro,loop,end" && skeleton.Duration("end") > 0f;
            if ((!pair && !triple) || skeleton.Duration(clips[0]) <= 0f || skeleton.Duration(clips[1]) <= 0f)
                return false;
            first = clips[0]; loop = clips[1]; end = triple ? clips[2] : null;
            return true;
        }

        // 判断特效动作是否能真正切换动画。key（string）为特效资源，skeleton（BattleSkeletonMetadata）为骨骼数据，
        // name（string）为源动作或事件名。返回 bool，已由打击节点驱动的 Fire 标记无需重播骨骼。
        private bool HasSpineAction(string key, BattleSkeletonMetadata skeleton, string name)
        {
            if (name != null && skeleton.Durations.ContainsKey(name)) return true;
            // 这些骨骼的 Fire 对应技能图独立的 HIT。保留正在播放的动画，避免重复命中时从头播放。
            if (name == "Fire" && key is "effect/aming_skill_02_pillar.scsp" or "effect/wildred_sk1_target.scsp"
                or "effect/corvus_m_sk3eff_hit.scsp"
                or "effect/cecilia_skill_02_new.scsp" or "effect/undead_candle_eff.scsp"
                or "effect/eff_magic_dark_01.scsp" or "effect/sez_gaien_sk3eff_target.scsp"
                or "effect/kartua_m_sk3eff.scsp" or "effect/onehanded_a_dark_sk5.scsp"
                or "effect/archer3_hit.scsp" or "effect/axe_sk3eff.scsp" or "effect/twohanded_sk4.scsp"
                or "effect/spear3_sk1eff_f.scsp" or "effect/spear3_sk3eff_f.scsp" or "effect/spear3_sk6eff.scsp"
                or "effect/eff_magic_fire.scsp") return false;
            WarnSource($"Unmapped CFX action '{name}' in '{key}'.");
            return false;
        }

        private static float UpperNumber(JObject node, string name, float fallback = 0f)
        {
            string text = node[name]?.ToString();
            if (TryScalar(text, out float value)) return value;
            var range = text?.Split('~');
            return range?.Length == 2 && TryScalar(range[0], out float a) && TryScalar(range[1], out float b)
                ? Mathf.Max(a, b) : fallback;
        }

        private BattleSkeletonMetadata Metadata(string key)
        {
            if (cache.Metadata.TryGetValue(key, out var value)) return value;
            value = assets.TryGetValue(key, out var asset) && asset.document
                ? BattleSkeletonMetadata.Read(asset.document.text) : new BattleSkeletonMetadata();
            cache.Metadata.Add(key, value);
            return value;
        }

        private static string ShakeSource(JObject node)
        {
            string source = (string)node["source"];
            if (string.IsNullOrEmpty(source)) return null;
            if (!source.StartsWith("camera/", StringComparison.Ordinal)) source = "camera/" + source;
            return source.EndsWith(".scsp", StringComparison.Ordinal) ? source : source + ".scsp";
        }

        private float ShakeDuration(JObject node)
        {
            float duration = Number(node, "duration", -1f);
            if (duration >= 0f) return duration / 1000f;
            string key = ShakeSource(node);
            float speed = Number(node, "timeScale", 1f);
            return key != null && speed > 0f ? Metadata(key).Duration() / speed : 0f;
        }

        private IEnumerable<(float At, string Function, JObject Parameters, string Source)> ModelTimelineFrames(JObject graph,
            IReadOnlyList<(float At, JObject Node, float Duration, JObject[] Modulators)> cues)
        {
            foreach (var dependency in graph["assets"].Where(item => (string)item["type"] == "timeline"))
            {
                string source = (string)dependency["source"];
                var timeline = Document(source)?["timeline"]?["default"];
                foreach (var clip in cues.Where(cue => Kind(cue.Node) == "ANI"))
                {
                    if (!(timeline?[(string)clip.Node["ani"]]?["frames"] is JArray frames)) continue;
                    foreach (var frame in frames.OfType<JObject>())
                        if (frame["param"] is JObject parameters)
                            yield return (clip.At + Seconds(frame, "time"), (string)frame["func"], parameters, source);
                }
            }
        }

        private void PlayShake(JObject node)
        {
            string key = ShakeSource(node);
            if (key == null || !assets.TryGetValue(key, out var asset) || !asset.document)
            {
                Warn("Missing source camera skeleton " + (key ?? "(unspecified)"));
                return;
            }
            cinematic.PlayShake(node, Skeleton(key, asset));
        }
        // The capture clock runs 1.2 source seconds per second outside portraits.
        // Explicit stage ticks (tooling, recovery handoff) already carry source time.
        internal const float StageRate = 1.2f;
        public void Tick(float delta) => TickCore(delta, 1f);
        internal void TickPlayback(float elapsed) => TickCore(elapsed, StageRate);

        private void TickCore(float delta, float rate)
        {
            if(modelOnly){TickModelStage(delta);return;}
            float remaining = Mathf.Max(0f, delta);
            while (true)
            {
                float cutin = cinematic.CutinRemainingSeconds;
                SetCutinPaused(cutin > 0f);
                if (cutin > 0f)
                {
                    if (remaining <= 0f) break;
                    float consumed = Mathf.Min(remaining, cutin);
                    cinematic.TickCutin(consumed);
                    remaining -= consumed;
                    SetCutinPaused(cinematic.CutinRemainingSeconds > 0f);
                    if (cutinPaused) break;
                    continue;
                }
                if (pending.Count > 0 && pending[0].At <= time)
                {
                    var task = pending[0];
                    pending.RemoveAt(0);
                    task.Run();
                    TickCfxLinks();
                    continue;
                }
                if (choreographyEnd is float end && time >= end)
                {
                    EndAction(preserveHandoff: false, preserveAfterglow: true);
                    continue;
                }
                if (remaining <= 0f) break;
                float budget = remaining * rate;
                float step = pending.Count > 0 ? Mathf.Min(budget, pending[0].At - time) : budget;
                if (choreographyEnd is float finish) step = Mathf.Min(step, finish - time);
                Advance(step);
                remaining = step >= budget ? 0f : remaining - step / rate;
            }
            foreach (var actor in participants) if (actor) actor.SyncModelVisibility();
        }

        private void SetCutinPaused(bool value)
        {
            if (cutinPaused == value) return;
            cutinPaused = value;
            foreach (var actor in participants) if (actor) actor.SetPresentationPaused(value);
        }

        private void Advance(float delta)
        {
            time += delta;
            AdvanceTargetLayers();
            if (!modelOnly && caster) caster.AdvancePresentation(delta);
            if (motion is { } movement && caster)
            {
                float progress = Mathf.Clamp01((time - movement.Start) / movement.Duration);
                float eased = movement.Curve is { } curve
                    ? BattleCinematicStage.EvaluateCurve(progress, curve)
                    : Mathf.SmoothStep(0f, 1f, progress);
                caster.transform.localPosition = Vector3.LerpUnclamped(movement.From, movement.To, eased) +
                    Vector3.up * (Mathf.Sin(progress * Mathf.PI) * movement.Arc);
                if (progress >= 1f)
                {
                    caster.transform.localPosition = movement.To;
                    if (!movement.HoldFocus) cinematic.SetCasterParked(false);
                    motion = null;
                }
                if (casterShadow)
                    ShadowInSlot = shadowHome + Vector3.LerpUnclamped(movement.GroundFrom, movement.To, eased) - home;
            }
            // Actor-relative cameras and blade trails sample this frame's displaced root.
            advanceChase?.Invoke(delta);
            cinematic?.Tick(delta);
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var visual = active[i];
                if (time >= visual.Until)
                {
                    visual.Dispose();
                    active.RemoveAt(i);
                }
                else visual.Tick(delta);
            }
            TickCfxLinks();
        }

        // 雅卡泰斯落地与待机的骨骼朝向相反，直接混合会扭曲法杖。按头部锚点衔接模型，站位和影子保持原轨迹。
        private void SettleAchates(BattlePreviewActor actor, float duration)
        {
            var renderer = actor.PresentationRenderer;
            bool tracked = actor.TryGetPresentationAnchor("Head", out var landed);
            actor.BlendBattleIdle(0f);
            if (!tracked || !renderer || !actor.TryGetPresentationAnchor("Head", out var idle)) return;
            var body = renderer.transform;
            Vector3 origin = body.localPosition;
            Vector3 offset = body.parent.InverseTransformVector(landed - idle);
            float start = time;
            void Set(float weight)
            {
                if (body) body.localPosition = origin + offset * weight;
            }
            Set(1f);
            TrackVisual((start + duration, _ => Set(Mathf.SmoothStep(1f, 0f, (time - start) / duration)), () => Set(0f), false));
        }

        private void TrackVisual((float Until, Action<float> Tick, Action Dispose, bool Afterglow) visual)
        {
            active.Add(visual);
            // HIT and model callbacks can create tails beyond the statically planned graph range.
            // Keep their full lifetime without delaying the source choreography handoff.
            // Held NODE_ANI poses follow layout and action ownership, not a timer.
            if (float.IsFinite(visual.Until)) FullDuration = Mathf.Max(FullDuration, visual.Until);
        }

        private void Schedule(float at, Action run)
        {
            int index = pending.FindIndex(item => item.At > at);
            if (index < 0) pending.Add((at, run));
            else pending.Insert(index, (at, run));
        }

        // MOVE positions are authored in the slot. A prefab child needs the same ground path
        // as the original sibling shadow, independent of the airborne body transform.
        private Vector3 ShadowInSlot
        {
            get
            {
                var slot = caster.transform.parent;
                return slot ? slot.InverseTransformPoint(casterShadow.position) : casterShadow.position;
            }
            set
            {
                var slot = caster.transform.parent;
                casterShadow.position = slot ? slot.TransformPoint(value) : value;
            }
        }

        // duration 为 float，表示回跳起飞至着地之间的秒数。返回 void，补足无位移指令的回跳，保留模型自带的腾空。
        private void BeginMissingReturn(float duration)
        {
            if (!caster || motion.HasValue || caster.transform.localPosition == home) return;
            var from = caster.transform.localPosition;
            var ground = casterShadow ? home + ShadowInSlot - shadowHome : from;
            motion = (from, ground, home, time, duration, 0f, null, false);
        }

        // 无参数。返回 void，仅在场内原位、没有独立走位或演出遮挡的情况下提前释放末帧。
        private void BeginStationaryIdle()
        {
            if (!caster || motion.HasValue || caster.transform.localPosition != home ||
                cinematic.CoversActors || OwnsNodeAnimationPose(caster)) return;
            var body = caster.PresentationRenderer;
            if (BattlePreviewActor.IsBodyVisible(body) && !BodyOutsideFrame(body)) caster.PlayBattleIdle();
        }

        private void PlayMove(JObject node, BattlePreviewActor primary, BattlePreviewActor[] targets, float duration)
        {
            if (!caster) return;
            int style = (int?)node["style"] ?? 1;
            int location = (int?)node["location"] ?? 11;
            Vector3 destination = home;
            float approachDirection = 0f, minimumGap = 0f;
            if (location == 16)
            {
                if (!primary || primary == caster) return;
                Vector3 target = primary.transform.position;
                float horizontal = target.x - caster.transform.position.x;
                float gap = .9f;
                if (style is 1 or 2)
                {
                    approachDirection = horizontal == 0f ? caster.FacingDirection : Mathf.Sign(horizontal);
                    float footprint = (ShadowWidth(caster) + ShadowWidth(primary)) * .5f;
                    gap = Mathf.Clamp(footprint + .18f, 1.18f, 2.2f);
                    minimumGap = Mathf.Min(Mathf.Abs(horizontal), Mathf.Clamp(footprint, .9f, 2f));
                }
                float separation = Mathf.Clamp(horizontal, -gap, gap);
                destination = caster.transform.parent.InverseTransformPoint(target - Vector3.right * separation);
            }
            else if (location == 32 && TryGetCasterFormationCenter(actor => actor.transform.position, out Vector3 formationCenter))
                destination = caster.transform.parent.InverseTransformPoint(formationCenter);
            else if (location == 12 && primary)
                destination = caster.transform.parent.InverseTransformPoint(primary.transform.position);
            else if (location == 31 && primary)
                destination = caster.transform.parent.InverseTransformPoint((caster.transform.position + primary.transform.position) * .5f);
            else if ((location == 41 || location == 42) && targets.Length > 0)
            {
                Vector3 contact = TargetCenter(targets);
                if (location == 41 && currentPresentationId == "c_karin_m_skill_03")
                {
                    // The attached front rig strikes ahead of its root. At 0.2666s its
                    // lightning bone10 is at bone8.x + setup.x + translate.x in source pixels.
                    const float lightningX = 160.18f - 277.09f + 715.18f;
                    contact.x -= lightningX * SourcePixel * Mathf.Abs(caster.transform.lossyScale.x) * caster.FacingDirection;
                }
                destination = caster.transform.parent.InverseTransformPoint(contact);
            }
            else if (location != 11)
            {
                WarnSource("Unsupported or unoccupied MOVE location " + location);
                return;
            }
            if (style < 1 || style > 3)
            {
                Warn("Unsupported source MOVE style " + style);
                return;
            }
            // Style 3 has no jump arc. It still carries authored placement offsets,
            // including deliberate offscreen staging before a timed entrance.
            float x = Number(node, "x"), y = Number(node, "y");
            destination += new Vector3(x * caster.FacingDirection, y, 0f) * SourcePixel;
            if (approachDirection != 0f)
            {
                // Preserve authored offsets while preventing a front approach from closing the ground gap.
                var parent = caster.transform.parent;
                var worldDestination = parent.TransformPoint(destination);
                float limit = primary.transform.position.x - approachDirection * minimumGap;
                if ((worldDestination.x - limit) * approachDirection > 0f)
                {
                    worldDestination.x = limit;
                    destination = parent.InverseTransformPoint(worldDestination);
                }
            }
            float arc = style == 3 ? 0f : Number(node, "h", style == 2 ? Number(node, "power") : 0f) * SourcePixel;
            if (duration > 0f)
            {
                Vector3 from = caster.transform.localPosition;
                Vector3 groundFrom = casterShadow ? home + ShadowInSlot - shadowHome : from;
                Vector4? curve = BattleCinematicStage.TryParseCurve((string)node["curve"], out var points) ? points : null;
                // 克劳乌离场后，白幕褪去才会重置镜头，此处继续沿用冲击点。
                bool holdFocus = location == 11 && x == 3000f && (currentPresentationId, (int?)node["guid"]) is
                    ("c_krau_skill_03", 72) or ("c_krau_skill_03_2", 60);
                motion = (from, groundFrom, destination, time, duration, arc, curve, holdFocus);
            }
            else
            {
                motion = null;
                // Chloe parks above the opposing slot twice while the previous camera
                // is still attached. The hammer close-up takes over at camera 3.
                bool parksCaster = style == 3 && ((location == 11 &&
                    Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) >= OffstageParkingPixels) ||
                    // 克劳乌冲过受击点后，1200 → 3000 是马匹退场路径。
                    // 保留 -5000 时已锁定的冲击镜头，避免白幕随马移开、露出竖边。
                    (location == 11 && x == 1200f && (currentPresentationId, (int?)node["guid"]) is
                        ("c_krau_skill_03", 67) or ("c_krau_skill_03_2", 57)) ||
                    (location == 12 && currentPresentationId == "c_chloe_skill_03" &&
                     (int?)node["guid"] is 33 or 20 && y == 2000f));
                cinematic.SetCasterParked(parksCaster);
                caster.transform.localPosition = destination;
                if (casterShadow) ShadowInSlot = shadowHome + destination - home;
            }
        }

        private static float ShadowWidth(BattlePreviewActor actor)
        {
            var shadow = actor.PresentationShadow;
            return shadow && shadow.TryGetComponent<SpriteRenderer>(out var renderer) ? renderer.bounds.size.x : 0f;
        }

        private static Vector3 TargetCenter(BattlePreviewActor[] targets) =>
            targets.Aggregate(Vector3.zero, (sum, target) => sum + target.transform.position) / targets.Length;

        // node（JObject）是弹道节点，target（BattlePreviewActor）是受击者，duration（float）为飞行秒数。
        // 返回 void。沿演出时钟从发射骨骼移动到受击者，伤害仍由战斗事件结算。
        private void PlayShot(JObject node, BattlePreviewActor target, float duration)
        {
            string source = (string)node["source"];
            if (string.IsNullOrEmpty(source)) return;
            // Native ranged models may omit selfBone while supplying their launch anchor in the rig.
            string bone = (string)node["selfBone"];
            if (string.IsNullOrWhiteSpace(bone)) bone = "arrow_start";
            if (!target || duration <= 0f || !caster.TryGetPresentationAnchor(bone, out var launch))
            {
                WarnSource($"SHOT {node["guid"]} has no verified launch bone, target or duration.");
                return;
            }

            string key = source.StartsWith(EffectPath, StringComparison.Ordinal) ? source : EffectPath + source;
            if (!key.EndsWith(".cfx", StringComparison.Ordinal)) key += ".cfx";
            if (!(Document(key)?["primitive"] is JArray primitives)) return;

            // The native graph provides a launch bone and travel time. The target's visual center is
            // the preview convention until the default target bone and SHOT y semantics are verified.
            Vector3 arrival = target.Bounds.center + Vector3.up * (Number(node, "y") * SourcePixel);
            // 已逐帧验证的 300 毫秒弹道仍在预览诊断中注明落点推断，其他配置继续告警。
            string landing = $"SHOT {node["guid"]} uses the target bounds and authored y offset; original landing anchor is unverified.";
            if (currentPresentationId == "c_iterre_skill_01" && (int?)node["guid"] == 13 &&
                key == "effect/i_terre_skill_01_ball.cfx" && bone == "hit" && Number(node,"time") == 300f &&
                Number(node,"y") == -60f && (int?)node["rotate"] == 0)
                diagnostics.Add(currentPresentationId + ": " + landing);
            else WarnSource(landing);
            float started = time;
            Vector3 Position() => Vector3.Lerp(launch, arrival, Mathf.Clamp01((time - started) / duration));
            float side = caster.FacingDirection;
            var sourceActor = caster;
            foreach (var raw in primitives.OfType<JObject>())
            {
                var part = ReadPrimitive(raw);
                if (part == null) continue;
                float delay = Seconds(part, "delay");
                if (delay >= duration) continue;
                float remaining = duration - delay;
                part["lifeTime"] = Mathf.Min(PrimitiveDuration(part), remaining) * 1000f;
                Schedule(time + delay, () => Spawn(key, part, Position, sourceActor, 1f, Vector2.zero, side, true));
            }
        }

        // One second into the shot, the actor root is at y=435.36 and the
        // moon rig at y=438.78. Both offsets are in the same source pixels.
        private static readonly Vector2 MoonShotOrigin = new Vector2(0f, -435.36f);

        // 多莉丝的飞行与树、末日萝菲的击飞与面具同用 720 高画布。
        // 在 960×540 的画面中，舞台地面距顶部约 414 像素。
        private const float Stage720Scale = 720f / 1080f;
        private static readonly Vector2 Stage720Origin = new Vector2(0f, -288f);

        // string source 是技能图中的外部特效名。返回 bool，判断是否使用末日萝菲的整屏特效层。
        private static bool IsRaviImpact(string source) => source is "ravi_m_skill_03_2.cfx" or "ravi_m_skill_03_lingering.cfx";

        // 参数 source 为技能图中的特效名，返回是否为演唱会回场时覆盖全屏的星屑。三组发射器横向范围 ±1600 到 ±1800，
        // 与单体上的 target 和 trans 分开排序，回场时不能随首个受益者偏移。
        private static bool IsConcertFinale(string source) => source is "tamarinne_skill_02_final.cfx"
            or "tamarinne_t_skill_02_hookup.cfx" or "tamarinne_skill_03_final.cfx";

        // source 为技能特效名。只匹配两张共用同一地面火圈的演出图，返回是否采用战场中线。
        private bool IsAraminthaFloor(string source) => source == "arameenta_sk2.cfx" &&
            (currentPresentationId is "c_araminta_skill_02" or "c_araminta_m_skill_02");

        // 按原始锚点或已识别的屏幕层播放特效。JObject node 为特效节点，BattlePreviewActor primary 为主目标，
        // BattlePreviewActor[] targets 为本次作用对象。返回 void，仅创建表现。
        private void Effect(JObject node, BattlePreviewActor primary, BattlePreviewActor[] targets)
        {
            string source = (string)node["source"];
            if (string.IsNullOrEmpty(source)) return;
            int? location = (int?)node["location"];
            string anchorName = (string)node["locationParam"];
            // 镜头复位后，终击与最后一个 HIT 共用主目标落点。
            if (!location.HasValue && currentPresentationId == "c_tenebria_m_skill_03" &&
                source == "tenebria_m_sk3_end.cfx" && (int?)node["guid"] == 39) location = 12;
            // 仅变身插画接管舞台镜头。鞋跟、手套与过场仍使用原始机位。
            if (currentPresentationId == "c_tamarinne_skill_03" && source == "tamarinne_skill_03_03.cfx")
                cinematic.FrameConcert = true;
            // 部分普攻和芙兰全体弱化的目标特效沿用单体挂点 12。多目标时按已去重的直接目标分发，
            // 仍使用原骨骼挂点和时序，不复制施法层、全景或镜头。
            if (location == 12 && targets.Length > 1 &&
                source is "tenebria_skill_01_target.cfx" or "wildred_sk1eff_target.cfx" or "flan_skill_03_target.cfx")
                location = 6;
            // 两版巴尔的 42 都取敌方阵型中心，0 是占位值，保留原图 25 像素纵向偏移。
            if ((currentPresentationId == "c_baal_m_skill_02" && (int?)node["guid"] == 10 ||
                 currentPresentationId == "c_baal_skill_02" && (int?)node["guid"] == 4) &&
                source == "baalcezanne_skill2.cfx" && location == 42 && anchorName == "0") anchorName = null;
            // 弗里蒂斯人偶袭击的是目标躯干。受击方自身的 hit 可能位于武器前端，部分角色也没有该点。
            if (currentPresentationId == "c_politis_skill_01" && (int?)node["guid"] == 14 &&
                source == "politis_skeff_sk1_target.cfx" && location == 6 && anchorName == "hit") anchorName = "target";
            var offset = new Vector2(Number(node, "x"), Number(node, "y"));
            bool disableAutoFlipX = (bool?)node["disableAutoFlipX"] == true;
            // 末日萝菲的面具、爆炸与落石共享镜头底线，中心不随敌人的站位左右移动。
            if (!location.HasValue && string.IsNullOrEmpty(anchorName) &&
                (source is "magicbook_light_c_skill3_1.cfx" or "magicbook_light_c_skill3_2.cfx" ||
                 (currentPresentationId == "c_ravi_m_skill_03" && IsRaviImpact(source))))
            {
                CfxLayered(source, primary, targets, null, Number(node, "scale", 1f) * Stage720Scale,
                    Stage720Origin + offset * Stage720Scale, false,
                    disableAutoFlipX: disableAutoFlipX, layerContext: node);
                return;
            }
            if (!location.HasValue && string.IsNullOrEmpty(anchorName) && source == "haste_m_sk3_bg_b.cfx")
            {
                // The backdrop uses the 720-unit shot against a 1080-unit battle frame.
                // Scale around its moon, keeping the caster on the independent motion rig.
                const float shotScale = 720f / 1080f;
                CfxLayered(source, primary, targets, null, Number(node, "scale", 1f) * shotScale,
                    offset + MoonShotOrigin * shotScale, false,
                    disableAutoFlipX: disableAutoFlipX, layerContext: node);
                return;
            }
            // 海斯特俯冲、蛛网和爆裂共用月景画布。交汇点 energy_star 与 energyball1 分别在 470.33 和
            // 450.97 源像素，必须和悬空受击轨迹同屏缩放。位置 2 的命中闪光仍跟随目标躯干。
            if (!location.HasValue && string.IsNullOrEmpty(anchorName) && currentPresentationId == "c_haste_m_skill_03" &&
                source is "haste_m_sk3_down.cfx" or "haste_m_sk3_spider.cfx" or "haste_m_sk3_boom.cfx" or
                    "haste_m_sk3_boom_parti.cfx")
            {
                CfxLayered(source, primary, targets, null, Number(node, "scale", 1f) * Stage720Scale,
                    (MoonShotOrigin + offset) * Stage720Scale, false, disableAutoFlipX: disableAutoFlipX,
                    effectId: (string)node["id"], layerContext: node);
                return;
            }
            if (!location.HasValue && source is "tenebria_skill_03.cfx" or "tenebria_skill_03_cloud.cfx")
            {
                // The mirrored upper and lower moons share a horizon at the center of the target shot.
                cinematic.FrameFormationHorizon(targets);
                CfxLayered(source, primary, targets, null, Number(node, "scale", 1f), Vector2.zero, false,
                    disableAutoFlipX: disableAutoFlipX, layerContext: node);
                return;
            }
            if (!location.HasValue && TryPlayEffectObject(node, primary, targets, offset))
                return;
            if (!location.HasValue && string.IsNullOrEmpty(anchorName) && source == "iseria_skill_03_gate.cfx")
            {
                // At 13:30.5 the outer sword lights span 55% of the 1920-wide reference.
                // The gate rig places them 1541 source units apart, with its origin near the lower edge.
                CfxLayered(source, primary, targets, null, Number(node, "scale", 1f) * .69f,
                    offset + new Vector2(0f, -350f), false, disableAutoFlipX: disableAutoFlipX, layerContext: node);
                return;
            }
            // The post-cut rigs use a 720-unit frame, with y=216 at its centre.
            // Preserve both offsets and the same fit as the world-space opening.
            if (!location.HasValue && string.IsNullOrEmpty(anchorName) &&
                source is "bellona_a01_skill_03_03.cfx" or "charles_skill_03_03.cfx")
            {
                float cover = camera ? Mathf.Max(1f, camera.aspect / (16f / 9f)) : 1f;
                float fit = Mathf.Abs(caster.transform.lossyScale.x) / BattleCinematicStage.CastCrop;
                CfxLayered(source, primary, targets, null, Number(node, "scale", 1f) * fit * cover,
                    (offset - new Vector2(0f, 216f)) * (1080f / 720f), false,
                    disableAutoFlipX: disableAutoFlipX, layerContext: node);
                return;
            }
            if (!location.HasValue && source == "charles_skill_03_final.cfx") location = 41;
            // The ken_nbg_tx lettering stays at the same pixels through the source's 0.60 → 0.65 → 0.60 zoom.
            bool fixedArtwork = !location.HasValue && string.IsNullOrEmpty(anchorName) && disableAutoFlipX &&
                source == "ken_skill_03_tx.cfx";
            // The sky spans the recording frame through the wide pre-portrait shot. Its graph
            // gives a 20-pixel vertical offset and no actor anchor for either cloud primitive.
            bool fullSky = !location.HasValue && string.IsNullOrEmpty(anchorName) && source == "lunabianca_skill_03_sky.cfx";
            // The gem replaces Schniel at his own position before the party-wide burst.
            if (!location.HasValue && source == "schniel_skeff_sk2_2.cfx") location = 11;
            // 兰蒂终击与镜头 19 同时指向敌方阵型，爆炸应保持在整队中心，不能跟随首个目标移动。
            if (!location.HasValue && string.IsNullOrEmpty(anchorName) && currentPresentationId == "c_landy_skill_03" &&
                (int?)node["guid"] == 23 && source == "landy_skill_03_final.cfx") location = 42;
            // Confirmed screen cues use the authored 216-unit vertical offset without an actor location.
            // Violet's closing petals cover the screen after LAYOUT resets, even
            // as the target moves. Keep their own (280,390) screen offset.
            bool petals = IsVioletSlash && source == "violetto_m_skill_03_last_particle.cfx" && string.IsNullOrEmpty(anchorName);
            // C1103 的 S2 与 S3 共用同一屏幕背景。C1112 的前景三组粒子横纵发射范围均为 ±2000，
            // 与绑定敌方阵型位置 42 的主体分开，避免镜头移动时前景被锁在某个受击者上。
            bool screenLayer = string.IsNullOrEmpty(anchorName) && (IsConcertFinale(source) || (currentPresentationId, source) is
                ("c_celine_skill_02" or "c_celine_skill_03", "celine_skill2_bg.cfx") or
                ("c_celine_skill_03", "celine_skill3_3_bg.cfx") or
                ("c_politis_skill_03", "politis_skeff_sk3_2_f.cfx") or
                ("c_tenebria_m_skill_03", "tenebria_m_sk3_pat.cfx") or
                ("c_surin_m_skill_03", "surin_m_skill_03_final.cfx") or
                ("c_baal_m_skill_03", "baal_sezan_m_skill_03_cusion.cfx"));
            // 里科黎司 72 号的四字共用 text2 骨骼。按原槽位和 0.782 骨骼缩放，
            // 墨迹合框约 2538 × 1224，纵向中心在原点上方 413。26 号笔触仍留在受击层。
            if (!location.HasValue && string.IsNullOrEmpty(anchorName) && disableAutoFlipX && camera &&
                currentPresentationId == "c_spear_light_c_skill_03" && source == "spear_light_c_skill3-3_text2.cfx")
            {
                // 在 1080 高的屏幕层等比收进三分之二屏高、四分之三屏宽。仅翻转留白方向，保留字序和节点原始偏移。
                float frameWidth = 1080f * camera.aspect;
                float fit = Mathf.Min(Number(node, "scale", 1f), Mathf.Min(frameWidth * .75f / 2538f, 720f / 1224f));
                // 末击震屏约占屏高 10%，中心高度含源偏移后取 55%，两行均留在画内。
                var origin = new Vector2(frameWidth * .09f, 64f - 413f * fit);
                CfxLayered(source, primary, targets, null, fit, offset + origin, false,
                    disableAutoFlipX: disableAutoFlipX, effectId: (string)node["id"], layerContext: node);
                return;
            }
            // The S3 star is on the center line in V16 (31:13.973 + frame 63).
            // Only the individual blasts (eff_05) use each target's location.
            bool starfield = currentPresentationId == "c_elena_skill_03" && string.IsNullOrEmpty(anchorName)
                && source is "ellena_sk03_eff_02.cfx" or "ellena_sk03_eff_03.cfx" or "ellena_sk03_eff_04.cfx";
            // S2 opens its burst at 2.2 s, after CAM 18 switches to the allied formation at 2.166 s.
            if (!location.HasValue && currentPresentationId == "c_elena_skill_02" &&
                string.IsNullOrEmpty(anchorName) && source == "ellena_sk02_target.cfx") location = 32;
            if (!location.HasValue && starfield)
            {
                // The star rig's pivot is +932.26. Its 720-high sky uses a horizon
                // 30% below viewport center, separate from the recipients' ground.
                float fit = source == "ellena_sk03_eff_02.cfx" ? 720f / 1080f : 1f;
                CfxLayered(source, primary, targets, null, Number(node, "scale", 1f) * fit,
                    offset + new Vector2(0f, -324f), false, disableAutoFlipX: disableAutoFlipX, layerContext: node);
                return;
            }
            if (!location.HasValue && !fullSky && !petals && !screenLayer &&
                ((offset.y != 216f && !IsAraminthaFloor(source)) || !string.IsNullOrEmpty(anchorName)))
            {
                WarnSource($"EFFECT {node["guid"]} has no confirmed default location. Using the primary target.");
                location = 5;
            }
            float scale = Number(node, "scale", 1f);
            if (fullSky && camera) scale *= Mathf.Max(1f, camera.aspect / (16f / 9f));
            // Mort's pre-impact dragon and opening flare share the caster camera. The landing uses formation 41.
            if ((int?)node["location"] == 5 && source == "mort_skeff_sk3_1.cfx")
            {
                // Fit the composite, including its glow layers, in source units. The three dragon
                // close-ups at 1129.523–1130.023 s agree on a 9:8 ratio around the caster origin.
                primary = caster;
                scale *= 9f / 8f;
                offset.y -= 60f;
            }
            // 起手剑光、自身法阵和随施法者取景的背景共用本人原点，受击斩痕仍由 HIT 绑定敌方。
            else if ((int?)node["location"] == 5 &&
                (source is "mort_skeff_sk1_1.cfx" or "mort_skeff_sk1_2.cfx" or "mort_skeff_sk2.cfx" or
                    "mort_skeff_sk3_ready.cfx" or "charge_03.cfx" or "charles_skill_03_01.cfx" or
                    "bellona_a01_skill_03_02.cfx" or "ras_c_skill_03_01.cfx" ||
                    UsesCasterAtRelease(currentPresentationId, source) || SharesCasterMotion(node, source)))
                primary = caster;
            CfxLayered(source, primary, targets, location, scale, offset, false,
                anchorName: anchorName, disableAutoFlipX: disableAutoFlipX, fixedArtwork: fixedArtwork,
                effectId: (string)node["id"], layerContext: node);
        }

        // stage 为技能图，source 为位置 5 的特效。仅已核对的施法层、枪口、起跑点返回 true，保留其余主目标挂点。
        private static bool UsesCasterAtRelease(string stage, string source) => (stage, source) switch
        {
            // 取节点触发时的原点。烟尘要留在出发处，瞬移后的命中层仍独立定位。
            ("c_ravi_skill_03", "ravie_sk3_dash.cfx") or
            ("c_kaweric_skill_01", "kaweric_skeff_sk1_start.cfx" or "kaweric_skeff_sk1_comeback.cfx") or
            ("c_cyborg_fire_skill_01" or "c_cyborg_ice_skill_01" or "c_cyborg_wind_skill_01", "eff_cyborg_sk1.cfx") or
            ("c_cyborg_light_skill_01" or "c_cyborg_dark_skill_01", "eff_cyborg_sk2.cfx") or
            // 暗安洁莉卡首段前后层与本人轨迹共用六个关键帧，终段治疗特效另按队友分派。
            ("c_angelica_m_skill_03", "angelica_m_skill_03_01.cfx") or
            ("c_politis_skill_01", "politis_skeff_sk1_self.cfx") or
            ("c_kaweric_skill_02", "kaweric_skeff_sk2_self.cfx") or
            ("c_elphelt_skill_01", "elphelt_skeff_sk1_self.cfx") or
            ("c_kizunaai_skill_01", "kizuna_skeff_sk1_self.cfx") or
            ("c_silk_m_skill_03", "silk_m_skill_03_self.cfx") or
            ("c_tywin_skill_03", "tywin_eff_sk3_self.cfx") or
            ("m_banshee_fire_skill_02" or "c_banshee_fire_c_skill_02", "banshee_skill_03_self.cfx") or
            ("c_cyborg_ice_skill_02" or "c_cyborg_light_skill_02", "eff_cyborg_sk4_self.cfx") or
            ("c_baal_skill_01" or "c_baal_m_skill_01", "baal_sezan_eff_casting.cfx" or "baal_sezan_eff_casting_b.cfx") or
            ("c_baal_skill_02" or "c_baal_m_skill_02", "baal_sezan_eff_casting2.cfx" or "baal_sezan_eff_casting_b.cfx") => true,
            _ => false
        };

        private bool SharesCasterMotion(JObject effect, string source)
        {
            var stage = effect.Ancestors().OfType<JObject>().FirstOrDefault();
            if (!(stage?["connections"] is JArray links)) return false;
            var starts = links.OfType<JObject>().Where(link => (int?)link["to"] == (int?)effect["guid"])
                .Select(Start).ToHashSet();
            var siblings = links.OfType<JObject>().Where(link => starts.Contains(Start(link)))
                .Select(link => (int?)link["to"]).ToHashSet();
            foreach (var node in stage["entities"].OfType<JObject>().Where(node => siblings.Contains((int?)node["guid"]) &&
                Kind(node) == "NODE_ANI" && (int?)node["target_node"] == 5))
            {
                string rig = System.IO.Path.GetFileNameWithoutExtension((string)node["source"]);
                const string suffix = "_node_self";
                if (rig == null || !rig.EndsWith(suffix, StringComparison.Ordinal)) continue;
                string family = rig.Substring(0, rig.Length - suffix.Length) + "_";
                string key = source.StartsWith(EffectPath, StringComparison.Ordinal) ? source : EffectPath + source;
                if (!key.EndsWith(".cfx", StringComparison.Ordinal)) key += ".cfx";
                if (Document(key)?["primitive"] is JArray parts && parts.OfType<JObject>().Any(part =>
                    ((string)part["source"])?.StartsWith(family, StringComparison.Ordinal) == true)) return true;
            }
            return false;

            static (int?, int, float) Start(JObject link) =>
                ((int?)link["from"], (int?)link["when"] ?? 0, Number(link, "delay"));
        }

        private bool TryPlayEffectObject(JObject node, BattlePreviewActor primary, BattlePreviewActor[] targets,
            Vector2 offset)
        {
            string id = (string)node["id"];
            if (string.IsNullOrEmpty(id) || !primary) return false;
            var tracks = cache.Cues[(caster, currentPresentationId)].Where(cue => (string)cue.Node["targetId"] == id &&
                Kind(cue.Node) is "OBJ_MOVE_BY" or "OBJ_SCALE_TO").ToArray();
            if (tracks.Length == 0) return false;

            var effectObject = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Skill object " + id)).transform;
            cinematic.FrameSourceObject();
            effectObject.SetParent(root, false);
            float side = caster.FacingDirection;
            primary.TryGetPresentationAnchor(null, out var anchor);
            effectObject.position = anchor + new Vector3(offset.x * side, offset.y) * SourcePixel;
            effectObject.localScale = Vector3.one * Number(node, "scale", 1f);
            string source = (string)node["source"];
            TrackVisual((time + EffectDuration(source), _ => { }, () =>
            {
                if (effectObject) DestroyVisual(effectObject.gameObject);
            }, false));
            CfxLayered(source, primary, targets, null, 1f, Vector2.zero, false, effectObject: effectObject, layerContext: node);
            foreach (var track in tracks)
            {
                var motion = track.Node;
                Schedule(track.At, () =>
                {
                    if (!effectObject) return;
                    bool scale = Kind(motion) == "OBJ_SCALE_TO";
                    var start = scale ? effectObject.localScale : effectObject.localPosition;
                    var end = scale ? Vector3.one * Number(motion, "scale", 1f) :
                        start + new Vector3(side * Number(motion, "x"), Number(motion, "y")) * SourcePixel;
                    float from = time, duration = Seconds(motion, "time");
                    bool hasCurve = BattleCinematicStage.TryParseCurve((string)motion["curve"], out var curve);
                    void Set(float progress)
                    {
                        if (!effectObject) return;
                        float eased = hasCurve ? BattleCinematicStage.EvaluateCurve(progress, curve) : progress;
                        var value = Vector3.LerpUnclamped(start, end, eased);
                        if (scale) effectObject.localScale = value;
                        else effectObject.localPosition = value;
                    }
                    if (duration > 0f)
                        TrackVisual((from + duration, _ => Set(Mathf.Clamp01((time - from) / duration)), () => Set(1f), false));
                    else Set(1f);
                });
            }
            return true;
        }

        private void Cfx(string source, BattlePreviewActor primary, BattlePreviewActor[] targets, int? location,
            float scale, Vector2 offset, bool hit, Vector2 spread = default, string anchorName = null,
            bool modelTimeline = false, bool disableAutoFlipX = false, bool fixedArtwork = false,
            Transform effectObject = null, string effectId = null)
            => CfxLayered(source,primary,targets,location,scale,offset,hit,spread,anchorName,modelTimeline,
                disableAutoFlipX,fixedArtwork,effectObject,effectId,null);

        // 分层生成特效。string source 是资源名，BattlePreviewActor primary 是主目标，BattlePreviewActor[] targets 是作用对象，
        // int? location 指定锚点或留空使用屏幕层，float scale 是缩放，Vector2 offset、spread 分别是偏移和散布范围。
        // bool hit、modelTimeline、disableAutoFlipX、fixedArtwork 分别控制命中特效、模型时间轴、禁止自动翻转和固定构图。
        // string anchorName、effectId 分别是挂点名和实例标识，Transform effectObject 为附着对象，JObject layerContext 为图层来源。
        // 返回 void，特效的创建和释放由演出调度器管理。
        private void CfxLayered(string source, BattlePreviewActor primary, BattlePreviewActor[] targets, int? location,
            float scale, Vector2 offset, bool hit, Vector2 spread = default, string anchorName = null,
            bool modelTimeline = false, bool disableAutoFlipX = false, bool fixedArtwork = false,
            Transform effectObject = null, string effectId = null, JObject layerContext = null)
        {
            string key = EffectKey(source);
            JArray primitives;
            if (key.EndsWith(".particle", StringComparison.Ordinal))
            {
                if (Document(key)?["emitters"] == null) return;
                if (DirectParticleDuration(key, true, out _) < 0f && string.IsNullOrEmpty(effectId))
                { WarnSource("Unverified direct particle lifetime for " + key + "; unbounded emission requires a named STOP. Effect withheld."); return; }
                // A typed invocation only; the original STG and imported documents remain immutable.
                primitives = new JArray(new JObject { ["format"] = "particle", ["source"] =
                    key.Substring(EffectPath.Length, key.Length - EffectPath.Length - ".particle".Length), ["$directParticle"] = true });
            }
            else
            {
                primitives = EffectPrimitives(key);
                if (primitives == null) return;
            }

            // V32 980.69 秒仅剩右侧单个敌人，前后两层火圈仍以战场底线中点为圆心。
            if (!location.HasValue && IsAraminthaFloor(source))
            {
                Vector3 floor = worldRoot.position + Vector3.down * (216f * SourcePixel);
                SpawnAt(() => floor, caster, false);
                return;
            }
            if (!location.HasValue)
            {
                if (!camera && !effectObject)
                {
                    WarnSource($"Screen CFX '{key}' needs a camera.");
                    return;
                }
                var parts = primitives.OfType<JObject>().Select(ReadPrimitive).Where(part => part != null).ToArray();
                // B2 has local z=-1500 and belongs with B behind the chase, even
                // though it omits the global depth. ReadPrimitive returns a clone.
                if (key == "effect/celine_skill3_3_bg.cfx")
                    foreach (var part in parts)
                        if ((string)part["source"] == "celine_skill3_3_b2" && part["globalZ"] == null && Number(part, "z") < 0)
                            part["globalZ"] = -1f;
                var depths = parts.Select(part => Number(part, "globalZ", 1f)).Distinct().OrderBy(depth => depth).ToArray();
                var behind = depths.Where(depth => depth < 0f).ToArray();
                var inFront = depths.Where(depth => depth >= 0f).ToArray();
                float side = caster.FacingDirection;
                var links = new CfxLinkGroup(parts, WarnSource); cfxLinks.Add((effectId, links));
                // 已识别的屏幕背景和前景在独立域内排序，不与角色相对位置的刀光、主特效混排。
                bool absolute = IsConcertFinale(source) || IsRaviImpact(source) || key is "effect/celine_skill3_3_bg.cfx" or "effect/celine_skill2_bg.cfx"
                    or "effect/politis_skeff_sk3_2_f.cfx" or "effect/haste_m_sk3_bg_b.cfx"
                    or "effect/haste_m_sk3_down.cfx" or "effect/haste_m_sk3_spider.cfx"
                    or "effect/haste_m_sk3_boom.cfx" or "effect/haste_m_sk3_boom_parti.cfx"
                    or "effect/tenebria_m_sk3_pat.cfx" or "effect/spear_light_c_skill3-3_text2.cfx"
                    or "effect/surin_m_skill_03_final.cfx" or "effect/baal_sezan_m_skill_03_cusion.cfx";
                var domain = absolute ? (cache.ScreenLayers ??= new SourceLayerOrder()) : cache.Layers;
                links.EnableLayersWithSourcePlanes(domain,domain.CreateOwner(root,null,new SourceLayerAnchor(0,65,3000),WarnSource),
                    layerContext,true,cinematic==null?null:new Func<float,Renderer,Func<Material,bool>,SourceLayerAnchor?>(ResolveEffectPlane));
                int sourceIndex=0;
                foreach (var part in parts)
                {
                    if (!string.IsNullOrEmpty(effectId)) part["$effectId"] = effectId;
                    links.AddLayer(part,sourceIndex++);
                    float depth = Number(part, "globalZ", 1f);
                    // Keep source layers ordered around the actors, below the full-screen flash and HUD.
                    int order = depth < 0f ? -10 + Array.IndexOf(behind, depth) : 65 + Array.IndexOf(inFront, depth);
                    QueueCfx(time + Seconds(part, "delay"), links, () => {
                        if (!links.Canceled) SpawnOwned(key, part, null, null, scale, offset, side, true, order,
                            disableAutoFlipX: disableAutoFlipX, effectObject: effectObject, links: links);
                    });
                }
                return;
            }
            if (location == 1 && currentPresentationId == "c_tenebria_m_skill_03" &&
                key == "effect/tenebria_m_sk3.cfx" && caster && primary)
            {
                // 起手跟随施法者，切入云层后切换到受击者坐标系。球心 bone201 与受击轨迹 eb
                // 横向相距 2240 个源单位，不能用阵型中两人的实际间距替代。
                var pan = cache.Cues[(caster, currentPresentationId)]
                    .FirstOrDefault(c => Kind(c.Node) == "CAM" && (int?)c.Node["guid"] == 15);
                if (pan.Node != null)
                {
                    float duration = Mathf.Max(.001f, Seconds(pan.Node, "time"));
                    float distance = 2240f * SourcePixel * Mathf.Abs(caster.transform.lossyScale.x) * caster.FacingDirection;
                    SpawnAt(() =>
                    {
                        float t = Mathf.Clamp01((time - pan.At) / duration);
                        var origin = primary.transform.position - Vector3.right * distance;
                        return Vector3.Lerp(caster.transform.position, origin, t);
                    }, caster, true);
                    return;
                }
            }
            if (location == 2 && key == "effect/alencia_skill_02_02.cfx")
            {
                // Trample lands on its stage origin while the victim is displaced.
                SpawnAt(() => caster.transform.position, caster, false);
                return;
            }
            if (location == 32)
            {
                if (TryGetCasterFormationCenter(Position, out Vector3 center))
                    SpawnAt(() => center, caster, false);
                return;
            }
            if (location == 31)
            {
                var other = primary ? primary : targets.FirstOrDefault(target => target);
                if (caster && other)
                    SpawnAt(() => (Position(caster) + Position(other)) * .5f, caster, false);
                else if (caster)
                    SpawnAt(() => Position(caster), caster, false);
                return;
            }
            if (location == 41 || location == 42)
            {
                var occupied = targets.Where(target => target).ToArray();
                if (occupied.Length == 0) return;
                Vector3 center = occupied.Aggregate(Vector3.zero, (sum, item) => sum + Position(item)) / occupied.Length;
                // 飞斧的首帧圆心在落点左侧约 1500 像素，图层自带 1.5 倍缩放。按实际投掷距离适配整条轨迹。
                if (key == "effect/ravi_skeff_sk3_throw.cfx" && caster)
                {
                    float width = 1500f * 1.5f * SourcePixel * Mathf.Abs(occupied[0].transform.lossyScale.x);
                    float distance = Mathf.Abs(center.x - caster.transform.position.x);
                    if (width > .001f && distance > .001f) scale *= distance / width;
                }
                SpawnAt(() => center, occupied[0], false);
                return;
            }
            // The closing cathedral stays fixed at the start of the walking track.
            if (location == 11 && key == "effect/violetto_m_skill_03-3.cfx" && caster)
            {
                Vector3 origin = VioletClosingOrigin(targets);
                SpawnAt(() => origin, caster, false);
                return;
            }
            IEnumerable<BattlePreviewActor> anchors = location switch
            {
                1 => new[] { caster },
                11 => new[] { caster },
                2 => targets.Length > 0 ? targets : new[] { primary },
                5 or 12 => new[] { primary },
                6 => targets,
                _ => null
            };
            if (anchors == null)
            {
                WarnSource($"Unsupported CFX location {location} for '{key}'.");
                return;
            }
            foreach (var anchor in anchors.Where(item => item))
            {
                bool follow = location == 1 || location == 11 ||
                    (location == 2 && !string.IsNullOrEmpty(anchorName) && anchor.PresentationRenderer &&
                     nodeActorBindings.ContainsKey(anchor.PresentationRenderer.transform));
                Vector3 initial = Position(anchor);
                SpawnAt(() => follow && anchor ? Position(anchor) : initial, anchor, follow);
            }

            Vector3 Position(BattlePreviewActor anchor)
            {
                // 目标独立求点，优先保留原 center。拉斯等没有 center 的角色用受击挂点，整队效果仍逐人取均值。
                if (!anchor.TryGetPresentationAnchor(anchorName, out var position) &&
                    !(anchorName == "center" && (location is 2 or 42) &&
                      (key is "effect/tamarinne_t_skill_01_target.cfx" or "effect/banshee_fire_c_skill3_1_target.cfx" or
                          "effect/banshee_fire_c_skill3_2_target.cfx") && anchor.TryGetPresentationAnchor("target", out position)))
                    WarnSource($"CFX '{key}' locationParam '{anchorName}' is unavailable on '{anchor.name}'. Using the visual actor origin.");
                // 锤击与盾击只位移受击模型。位置 6 的地面层和命中闪光在生成时应取当前模型坐标。
                if ((currentPresentationId is "c_corvus_m_skill_03" or "c_krau_skill_02") && location == 6 &&
                    string.IsNullOrEmpty(anchorName) && anchor.PresentationRenderer)
                    position = anchor.PresentationRenderer.transform.position;
                if (hit) position.y = anchor.Bounds.center.y;
                return position;
            }

            // anchor 为原始空间挂点。仅缺省位置且双层均为 997–999 的群攻收尾余波返回队列最前角色，空间参数仍用原挂点。
            BattlePreviewActor ForegroundAnchor(BattlePreviewActor anchor)
            {
                if (location != 5 || layerContext == null || layerContext["location"] != null || layerContext["globalZ"] != null ||
                    !string.IsNullOrEmpty(anchorName) || !caster || targets == null || targets.Length < 2 ||
                    primitives.Count != 2 || primitives[0] is not JObject wash || primitives[1] is not JObject sparks ||
                    (string)wash["format"] != "spine" || (string)sparks["format"] != "particle" ||
                    wash["attach"] != null || sparks["attach"] != null ||
                    Number(wash, "globalZ") is not (997f or 998f or 999f) ||
                    Number(sparks, "globalZ") is not (997f or 998f or 999f))
                    return anchor;

                // 继承的仅是绘制顺序，避免队列下方的单个角色穿透全队余波。
                var front = caster;
                foreach (var unit in targets)
                {
                    if (!unit || !unit.PresentationRenderer) continue;
                    if (unit.FacingDirection == caster.FacingDirection) return anchor;
                    if (!front.PresentationRenderer || unit.PresentationRenderer.sortingOrder > front.PresentationRenderer.sortingOrder)
                        front = unit;
                }
                return front;
            }

            void SpawnAt(Func<Vector3> position, BattlePreviewActor anchor, bool follow)
            {
                var drawAnchor = ForegroundAnchor(anchor);
                Vector2 variation = new Vector2(Sample(-spread.x, spread.x), Sample(-spread.y, spread.y));
                var links = new CfxLinkGroup(primitives.OfType<JObject>(), WarnSource); cfxLinks.Add((effectId, links));
                // Violet and Celine keep their final impacts visible over the white cut.
                // Borrow its live ordering band for this local CFX without changing actor or global depth.
                var flash = hit && key == "effect/hit_new_blunt_normal.cfx"
                    ? currentPresentationId switch
                    {
                        "c_violetto_m_skill_03" => cinematic?.ActiveWhiteFlash(38),
                        "c_celine_skill_03" => cinematic?.ActiveWhiteFlash(29),
                        _ => null
                    } : null;
                var owner = flash
                    ? cache.Layers.CreateOwner(flash, () => flash,
                        new SourceLayerAnchor(flash.sortingLayerID, flash.sortingOrder, flash.sharedMaterial.renderQueue), WarnSource)
                    : cache.Layers.CreateOwner(drawAnchor, () => drawAnchor ? drawAnchor.PresentationRenderer : null,
                        new SourceLayerAnchor(0, 55, 3000), WarnSource);
                links.EnableLayersWithSourcePlanes(cache.Layers, owner, layerContext, false,
                    cinematic == null ? null : new Func<float, Renderer, Func<Material, bool>, SourceLayerAnchor?>(ResolveEffectPlane));
                int sourceIndex=0;
                foreach (var raw in primitives.OfType<JObject>())
                {
                    var part = ReadPrimitive(raw);
                    if (part == null) {sourceIndex++;continue;}
                    // 童话泰妮布里雅沿用普通版粒子的挂点名，骨骼在她自己的球体上。
                    if ((key is "effect/tenebria_a01_idle_orb.cfx" or "effect/tenebria_a01_b_idle_orb.cfx") &&
                        (string)part["attach"] == "tenebria_idle_eff/orb_anker")
                        part["attach"] = "tenebria_a01_idle_eff/orb_anker";
                    // 实验体赛兹的前层只有准备动作和普通待机。回合待机循环由 b_idle 时间轴的后层接管。
                    if (key == "effect/sez_gaien_m_b_idle_ready.cfx" &&
                        (string)part["source"] == "sez_gaien_m_b_idle_readyeff_f" && (string)part["ani"] == "b_idle")
                    {
                        sourceIndex++;
                        continue;
                    }
                    links.AddLayer(part,sourceIndex++);
                    if (!string.IsNullOrEmpty(effectId)) part["$effectId"] = effectId;
                    float side = caster.FacingDirection;
                    QueueCfx(time + Seconds(part, "delay"), links, () => {
                        if (!links.Canceled) SpawnOwned(key, part, position, anchor, scale, offset + variation, side, follow,
                            modelTimeline: modelTimeline, disableAutoFlipX: disableAutoFlipX, fixedArtwork: fixedArtwork,
                            links: links, drawAnchor: drawAnchor);
                    });
                }
            }
        }

        private JObject ReadPrimitive(JObject raw)
        {
            var part = (JObject)raw.DeepClone();
            foreach (string field in new[] { "delay", "x", "y", "globalZ", "z", "lifeTime", "scale", "rotate" })
            {
                if (part[field] == null) continue;
                string text = part[field].ToString();
                if (TryScalar(text, out float value))
                {
                    part[field] = value;
                    continue;
                }

                string[] range = text.Split('~');
                if (range.Length == 2 && TryScalar(range[0], out float lower) && TryScalar(range[1], out float upper))
                {
                    part[field] = Sample(lower, upper);
                    continue;
                }

                string[] axes = text.Split(',');
                if (field == "scale" && axes.Length == 2 &&
                    TryScalar(axes[0], out float width) && TryScalar(axes[1], out float height) &&
                    width != 0f && height != 0f)
                {
                    part["scale"] = 1f;
                    part["scaleX"] = width;
                    part["scaleY"] = height;
                    continue;
                }

                Warn($"{part["source"]} uses unsupported CFX {field}={part[field]}");
                return null;
            }
            return part;
        }

        // Variation affects presentation only and never consumes the battle RNG.
        private float Sample(float lower, float upper) => Mathf.Lerp(lower, upper, (float)cosmeticRandom.NextDouble());

        private static bool TryScalar(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);

        private void Spawn(string key, JObject part, Func<Vector3> position, BattlePreviewActor anchor, float scale,
            Vector2 offset, float side, bool follow, int? screenOrder = null, bool modelTimeline = false,
            bool disableAutoFlipX = false, bool fixedArtwork = false, Transform effectObject = null) =>
            SpawnOwned(key, part, position, anchor, scale, offset, side, follow, screenOrder, modelTimeline, disableAutoFlipX, fixedArtwork, effectObject, null);
        private void SpawnOwned(string key, JObject part, Func<Vector3> position, BattlePreviewActor anchor, float scale,
            Vector2 offset, float side, bool follow, int? screenOrder = null, bool modelTimeline = false,
            bool disableAutoFlipX = false, bool fixedArtwork = false, Transform effectObject = null, CfxLinkGroup links = null,
            BattlePreviewActor drawAnchor = null)
        {
            if (links != null) { links.Resolve(part, out _, out bool expired); if (expired) return; }
            string source = (string)part["source"];
            if (string.IsNullOrWhiteSpace(source)) return;
            string format = (string)part["format"];
            var renderer = anchor ? anchor.PresentationRenderer : null;
            // Model timeline meshes and emitter offsets use the same source space as the visible body.
            float anchorScale = anchor ? Mathf.Abs(anchor.transform.lossyScale.x) : 1f;
            float bodyScale = modelTimeline && renderer ? Mathf.Abs(renderer.transform.lossyScale.x) : anchorScale;
            float size = Mathf.Max(0.01f, Number(part, "scale", 1f) * scale * bodyScale);
            // 冲击前景末帧本身带白幕。按相机实际宽高比等比例扩展，避免 20:9 画面边缘漏出暗场。
            if (camera && key == "effect/krau_skill_03_05.cfx" && source == "krau_sk3_5eff_f")
                size *= Mathf.Max(1f, camera.aspect / (16f / 9f));
            // Destina's rear meadow fills the source stage at the 0.37 pullback.
            // Its 780x360 background uses the stage pixel scale, independent of the actor's 0.6 fit.
            if (key == "effect/ruell_m_skill_03_02.cfx" && source == "ruell_m_sk3_2eff_b")
                size = Mathf.Max(size, scale);
            // The upper and lower moon rigs share the 720-high source composition. The surrounding
            // sky, water and horizontal light still cover the whole camera at wide aspect ratios.
            if (key == "effect/tenebria_skill_03.cfx" &&
                source is "tenebria_skill_03_up_moon" or "tenebria_skill_03_up_wave" or "tenebria_skill_03_up_doom_L")
                size *= 720f / 1080f;
            var orderRenderer = drawAnchor && drawAnchor != anchor ? drawAnchor.PresentationRenderer : renderer;
            int order = screenOrder ??
                ((orderRenderer ? orderRenderer.sortingOrder : 55) + (int)Mathf.Sign(Number(part, "globalZ", 1f)) * 2);
            var group = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Skill CFX " + key.Substring(EffectPath.Length))).transform;
            group.SetParent(effectObject ? effectObject : root, false);
            if (modelOnly) group.gameObject.layer = root.gameObject.layer;
            // STG offsets locate the effect on the formation. Its primitives can retain their authored orientation.
            float visualFacing = disableAutoFlipX ? 1f : side;
            Vector3 translation = new Vector3(offset.x * side + Number(part, "x") * visualFacing,
                offset.y + Number(part, "y"), 0f) * (SourcePixel * (modelTimeline ? bodyScale : 1f));
            // 光徽中心取 sk2_glow_c 定格时的 bone11 横坐标，后层地面法阵已有独立的脚下原点。
            if (source == "mort_skeff_sk2_f")
                translation.x -= 137.35f * SourcePixel * size * visualFacing;
            group.localRotation = Quaternion.Euler(0f, 0f, -Number(part, "rotate") * visualFacing);
            var partScale = new Vector3(Number(part, "scaleX", 1f), Number(part, "scaleY", 1f), 1f);
            // 独立粒子的发射范围和速度属于局部空间。已挂骨骼的图层继承宿主朝向，不再翻转。
            if (format == "particle" && string.IsNullOrEmpty((string)part["attach"]))
                partScale.x *= visualFacing;
            Vector3 viewportAnchor = default;
            UpdatePosition(true);
            try
            {
                switch (format)
                {
                    case "spine":
                        SpawnSpineOwned(source, part, group, size, order, visualFacing, () => UpdatePosition(false),
                            !follow && anchor && anchor != caster, links);
                        break;
                    case "particle":
                        SpawnParticlesOwned(source, part, group, size, order, () =>
                        {
                            if (caster) UpdatePosition(false);
                        }, !effectObject, links);
                        break;
                    default:
                        throw new FormatException("Unsupported primitive format " + format);
                }
            }
            catch (Exception error) when (error is FormatException || error is InvalidOperationException || error is KeyNotFoundException)
            {
                if (group) DestroyVisual(group.gameObject);
                Warn(source + ": " + error.Message);
            }

            void UpdatePosition(bool initial)
            {
                if (effectObject)
                {
                    group.localPosition = translation;
                    group.localScale = partScale;
                }
                else if (screenOrder.HasValue)
                {
                    group.position = cinematic.SourceScreenPoint(root.position, translation);
                    group.localScale = partScale * cinematic.SourceScreenScale;
                }
                else if (fixedArtwork && camera)
                {
                    if (initial) viewportAnchor = camera.WorldToViewportPoint(position() + translation);
                    group.position = camera.ViewportToWorldPoint(viewportAnchor);
                    group.localScale = partScale * cinematic.SourceScreenScale;
                }
                else if (initial || follow)
                {
                    group.position = position() + translation;
                    if (initial) group.localScale = partScale;
                }
            }
        }

        private float PrimitiveSpeed(JObject part)
        {
            if (part["timeScale"] == null) return 1f;
            if (TryScalar(part["timeScale"].ToString(), out float speed) && speed > 0f) return speed;
            WarnSource($"Unsupported CFX timeScale={part["timeScale"]} for '{part["source"]}'.");
            return 0f;
        }

        private void SpawnSpine(string source, JObject part, Transform group, float size, int order, float side, Action follow,
            bool allowAfterglow) => SpawnSpineOwned(source, part, group, size, order, side, follow, allowAfterglow, null);
        private void SpawnSpineOwned(string source, JObject part, Transform group, float size, int order, float side, Action follow,
            bool allowAfterglow, CfxLinkGroup links)
        {
            string key = EffectPath + source + ".scsp";
            float speed = PrimitiveSpeed(part);
            if (speed <= 0f) throw new FormatException("Unplayable CFX speed in " + key);
            var metadata = Metadata(key);
            string animation = InitialSpineAnimation(part, key, metadata);
            if (animation == null) throw new FormatException($"Unplayable CFX animation '{(string)part["ani"] ?? "(default)"}' in '{key}'.");
            var player = skeletonFactory.Create(Skeleton(key, assets[key]), group);
            IDisposable layerLease=null;
            try
            {
                player.Root.name = global::AstralOath.Client.Core.NodeLabel.Format(source);
                player.Root.transform.localScale = new Vector3(side * size, size, size);
                var renderer = player.Root.GetComponent<MeshRenderer>();
                renderer.sortingOrder = order;
                MaterialPropertyBlock opacityBlock = null;
                if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                {
                    opacityBlock = new MaterialPropertyBlock();
                    // Iseria's luminous rigs stack authored additive colours. At 13:30.72
                    // the gate's six white cores occupy 14% of the central shot.
                    if (source is "iseria_skill_03_gateopen" or "iseria_skill_03_swordswing_01")
                        opacityBlock.SetFloat("_PresentationBrightness", .80f);
                    else if (source is "iseria_skill_03_final_front" or "iseria_skill_03_final_back")
                        opacityBlock.SetFloat("_PresentationBrightness", .90f);
                    else opacityBlock.SetFloat("_SrgbVertexTint", 1f);
                    renderer.SetPropertyBlock(opacityBlock);
                }
                var updateOpacity = PrimitiveOpacity(part, value =>
                {
                    opacityBlock ??= new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(opacityBlock);
                    opacityBlock.SetFloat("_PresentationOpacity", value);
                    renderer.SetPropertyBlock(opacityBlock);
                });
                var updateTint = PrimitiveTint(part, renderer);
                links?.RegisterLayerPlayer(part,player);
                BindBackdrop(source, player);
                Action releaseContact = BindShotArtwork(key, source, player);
                float lifetime = PrimitiveDuration(part);
                bool ending = false, released = false;
                SkeletonBoneBind binding = null;
                Action untrack = null;
                bool sequence = TrySpineLoop(part, metadata, out string firstClip, out string loopClip, out string endClip);
                if (sequence && metadata.Duration(firstClip) / speed < lifetime)
                    QueueCfx(time + metadata.Duration(firstClip) / speed, links, () =>
                    {
                        if (player.Root && !ending) player.Play(loopClip, true);
                    });
                foreach (var action in (part["actions"] as JArray ?? new JArray()).OfType<JObject>())
                {
                    string name = (string)action["action"];
                    if (name == "Opacity" || name == "Color" || !HasSpineAction(key, metadata, name)) continue;
                    QueueCfx(time + Seconds(action, "delay"), links, () =>
                    {
                        if (player.Root && !ending) player.Play(name, false);
                    });
                }
                string effectId = (string)part["$effectId"];
                bool hasLifetime = UpperNumber(part, "lifeTime", -1f) >= 0f;
                bool finiteOwn = TryScalar(part["lifeTime"]?.ToString(), out float ownMilliseconds) && ownMilliseconds >= 0f;
                double? deadline = finiteOwn ? time + (double)ownMilliseconds / 1000d : null;
                float expiresAt = time + lifetime;
                bool holdForStop = !hasLifetime && !string.IsNullOrEmpty(effectId) && (int?)part["loop"] == 1 && (sequence || modelOnly);
                Action stop = null;
                Action dispose = () =>
                {
                    if (released) return; released = true;
                    ending = true;
                    untrack?.Invoke();
                    binding?.Dispose();
                    if (stop != null && effectStops.TryGetValue(effectId, out var subscriptions))
                    {
                        subscriptions.Remove(stop);
                        if (subscriptions.Count == 0) effectStops.Remove(effectId);
                    }
                    releaseContact?.Invoke();
                    layerLease?.Dispose();
                    player.Dispose();
                    if (group) DestroyVisual(group.gameObject);
                };
                binding = links?.Bind(part, group,
                    new Vector3(Number(part, "x"), Number(part, "y"), 0) * SourcePixel,
                    Quaternion.Euler(0, 0, -Number(part, "rotate")),
                    new Vector3(Number(part, "scaleX", 1), Number(part, "scaleY", 1), 1),
                    () => { active.RemoveAll(item => item.Dispose == dispose); dispose(); });
                double parentDeadline = 0d;
                bool finiteParent = binding != null && links.TryParentDeadline(part, out parentDeadline);
                if (finiteParent)
                {
                    deadline = deadline.HasValue ? Math.Min(deadline.Value, parentDeadline) : parentDeadline;
                    expiresAt = Mathf.Min(expiresAt, (float)parentDeadline);
                }
                bool singleClip = !sequence && ((string)part["ani"] == animation ||
                    (part["ani"] == null && metadata.Durations.Count == 1)) &&
                    !(part["actions"] as JArray ?? new JArray()).OfType<JObject>()
                        .Any(action => (string)action["action"] is string name && metadata.Durations.ContainsKey(name));
                bool boundedLoop = (int?)part["loop"] == 1 && singleClip && deadline.HasValue;
                if (boundedLoop)
                {
                    expiresAt = (float)deadline.Value;
                    holdForStop = false;
                }
                else if ((int?)part["loop"] == 1 && !sequence && !modelOnly)
                    WarnSource("Unverified CFX loop lifetime for '" + source +
                        "'; retaining finite single-play behavior without a verified single clip and own/attached-parent deadline.");
                player.Play(animation, boundedLoop || (modelOnly && (int?)part["loop"] == 1));
                // A finite non-looping single clip really retires at expiresAt without an explicit lifeTime.
                // An unknown loop fallback still cannot establish a deadline for descendants.
                double? parentEnd = deadline;
                if (!holdForStop && !sequence && singleClip && metadata.Duration(animation) > 0f &&
                    (part["loop"] == null || (int?)part["loop"] == 0))
                    parentEnd = parentEnd.HasValue ? Math.Min(parentEnd.Value, expiresAt) : expiresAt;
                // A failed attachment cannot establish a lifetime proof for descendants.
                links?.Register(source, player, string.IsNullOrEmpty((string)part["attach"]) || binding != null ? parentEnd : null);
                untrack = links?.Own(() => player.Root && player.Root.activeSelf,
                    () => { active.RemoveAll(item => item.Dispose == dispose); dispose(); });
                layerLease=links?.RegisterLayer(part,renderer,material=>(player as ISkeletonMaterialOwner)?.OwnsMaterial(material)==true);
                if (binding != null) player.Root.transform.localScale = Vector3.one * Mathf.Max(.01f, Number(part, "scale", 1));
                TrackVisual((holdForStop ? float.PositiveInfinity : expiresAt, delta =>
                {
                    if (binding == null) follow();
                    player.Tick(delta * speed);
                    updateOpacity?.Invoke();
                    updateTint?.Invoke();
                }, dispose, !holdForStop && allowAfterglow));
                if (!string.IsNullOrEmpty(effectId) && (sequence || boundedLoop))
                {
                    stop = () =>
                    {
                        if (ending || !player.Root) return;
                        ending = true;
                        if (endClip == null)
                        {
                            int stopped = active.FindIndex(item => item.Dispose == dispose);
                            if (stopped >= 0) active.RemoveAt(stopped);
                            dispose();
                            return;
                        }
                        player.Play(endClip, false);
                        float until = time + metadata.Duration(endClip) / speed;
                        // A named sequence's initial loop cycle is not its STOP end deadline.
                        if (hasLifetime) until = Mathf.Min(until, expiresAt);
                        if (finiteParent) until = Mathf.Min(until, (float)parentDeadline);
                        int index = active.FindIndex(item => item.Dispose == dispose);
                        if (index < 0) return;
                        var visual = active[index];
                        active[index] = (until, visual.Tick, visual.Dispose, true);
                        FullDuration = Mathf.Max(FullDuration, until);
                    };
                    if (!effectStops.TryGetValue(effectId, out var registered))
                        effectStops.Add(effectId, registered = new List<Action>());
                    registered.Add(stop);
                }
            }
            catch
            {
                layerLease?.Dispose();
                player.Dispose();
                throw;
            }
        }

        // Primitive actions use the stage clock in milliseconds, independently of Spine animation speed.
        private Action PrimitiveOpacity(JObject part, Action<float> set)
        {
            var fades = (part["actions"] as JArray)?.OfType<JObject>()
                .Where(action => (string)action["action"] == "Opacity")
                .Select(action => (Start: Seconds(action, "delay"), Duration: Seconds(action, "interval"),
                    From: Number(action, "from", 1f), To: Number(action, "to", 0f)))
                .OrderBy(fade => fade.Start).ToArray();
            float initial = Mathf.Clamp01(Number(part, "opacity", 1f));
            if (fades == null || fades.Length == 0)
            {
                if (!Mathf.Approximately(initial, 1f)) set(initial);
                return null;
            }
            float start = time;
            void Apply()
            {
                float elapsed = time - start;
                float value = initial;
                foreach (var fade in fades)
                {
                    if (elapsed < fade.Start) break;
                    float progress = fade.Duration > 0f ? (elapsed - fade.Start) / fade.Duration : 1f;
                    value = Mathf.Lerp(fade.From, fade.To, progress);
                }
                set(Mathf.Clamp01(value));
            }
            Apply();
            return Apply;
        }

        private void SpawnParticles(string source, JObject part, Transform group, float size, int order, Action follow,
            bool allowAfterglow) => SpawnParticlesOwned(source, part, group, size, order, follow, allowAfterglow, null);
        private void SpawnParticlesOwned(string source, JObject part, Transform group, float size, int order, Action follow,
            bool allowAfterglow, CfxLinkGroup links)
        {
            string key = EffectPath + source + ".particle";
            float speed = PrimitiveSpeed(part);
            if (speed <= 0f) throw new FormatException("Unplayable CFX speed in " + key);
            bool direct = (bool?)part["$directParticle"] == true;
            float directDuration = direct ? DirectParticleDuration(key, true, out _) : 0f;
            DirectParticleDuration(key, true, out float maximumTail);
            bool attached = links != null && links.Resolve(part, out _, out _);
            float particleSize = attached ? Mathf.Max(.01f, Number(part, "scale", 1)) : size;
            // The underwater bursts are additive and inherit the zooming eye bones.
            // Keep the bubbles from washing the eye and the deep-water shadows out.
            bool bubbles = attached && source is "bellona_a01_skill_03_03_pati1" or
                "bellona_a01_skill_03_03_pati2" or "bellona_a01_skill_03_03_pati3";
            if (bubbles) particleSize *= .5f;
            var particles = new BattleHudParticles(assets[key].document, textures, group, Vector2.zero, particleSize * SourcePixel, order);
            particles.Play();
            if (bubbles) particles.SetOpacity(.25f);
            var updateOpacity = PrimitiveOpacity(part, particles.SetOpacity);
            SkeletonBoneBind binding = null;
            bool released = false;
            Action untrack = null, stop = null;
            string effectId = direct ? (string)part["$effectId"] : null;
            IDisposable layerLease=null;
            Action dispose = () =>
            {
                if (released) return; released = true;
                if (stop != null && effectStops.TryGetValue(effectId, out var subscriptions))
                { subscriptions.Remove(stop); if (subscriptions.Count == 0) effectStops.Remove(effectId); }
                untrack?.Invoke(); binding?.Dispose(); layerLease?.Dispose(); particles.Dispose(); if (group) DestroyVisual(group.gameObject);
            };
            binding = links?.Bind(part, group,
                new Vector3(Number(part, "x"), Number(part, "y"), 0) * SourcePixel,
                Quaternion.Euler(0, 0, -Number(part, "rotate")),
                new Vector3(Number(part, "scaleX", 1), Number(part, "scaleY", 1), 1),
                () => { active.RemoveAll(item => item.Dispose == dispose); dispose(); });
            layerLease=links?.RegisterLayers(part,group.GetComponentsInChildren<Renderer>(true),particles.OwnsMaterial);
            untrack = links?.Own(() => group && group.gameObject.activeSelf,
                () => { active.RemoveAll(item => item.Dispose == dispose); dispose(); });
            // An externally STOP-owned visual is held internally, never exported as an infinite prepared cue.
            float expiresAt = direct && directDuration < 0f ? float.PositiveInfinity :
                time + (direct ? directDuration / speed : PrimitiveDuration(part));
            double parentEnd = 0d;
            bool finiteParent = binding != null && links.TryParentDeadline(part, out parentEnd);
            if (finiteParent) expiresAt = Mathf.Min(expiresAt, (float)parentEnd);
            TrackVisual((expiresAt, delta =>
            {
                if (binding == null) follow();
                particles.Tick(delta * speed);
                updateOpacity?.Invoke();
            }, dispose, allowAfterglow));
            if (!string.IsNullOrEmpty(effectId))
            {
                bool stopped = false;
                stop = () =>
                {
                    if (released || stopped) return; stopped = true; particles.StopEmission();
                    int index = active.FindIndex(item => item.Dispose == dispose);
                    if (index < 0) return;
                    var visual = active[index]; float until = time + maximumTail / speed;
                    if (finiteParent) until = Mathf.Min(visual.Until, Mathf.Min(until, (float)parentEnd));
                    active[index] = (Mathf.Min(visual.Until, until), visual.Tick, visual.Dispose, true);
                    FullDuration = Mathf.Max(FullDuration, until);
                };
                if (!effectStops.TryGetValue(effectId, out var registered)) effectStops.Add(effectId, registered = new List<Action>());
                registered.Add(stop);
            }
        }

        private SkeletonPlayerSource Skeleton(string key, BattleSkillPresentationAsset asset)
        {
            if (skeletons.TryGetValue(key, out var source)) return source;
            var names = asset.pageNames ?? Array.Empty<string>();
            var textures = asset.pages ?? Array.Empty<Texture2D>();
            var pages = names.Zip(textures, (name, page) => (name, page))
                .ToDictionary(pair => pair.name, pair => pair.page, StringComparer.Ordinal);
            source = new SkeletonPlayerSource(asset.document.text, asset.atlas ? asset.atlas.text : string.Empty,
                pages, asset.premultipliedAlpha, asset.scale, asset.materialTemplate);
            skeletons.Add(key, source);
            return source;
        }

        private JObject Document(string source)
        {
            if (documents.TryGetValue(source, out var value)) return value;
            if (!assets.TryGetValue(source, out var asset) || !asset.document)
            {
                Warn("Missing skill presentation asset " + source);
                return null;
            }
            value = JObject.Parse(asset.document.text);
            documents.Add(source, value);
            return value;
        }

        private SourceLayerAnchor? ResolveEffectPlane(float global, Renderer effect, Func<Material,bool> owns) =>
            cinematic.ResolveEffectPlane(global, effect, owns, currentPresentationId);

        private void WarnSource(string message) => Warn(currentPresentationId + ": " + message);

        private void Warn(string message)
        {
            if (diagnostics.Add(message)) Debug.LogWarning(message);
        }

        private void StopEffects(JObject node)
        {
            string id = (string)node["targetId"];
            if (id == null) return;
            CancelCfxLinks(id);
            if (!effectStops.TryGetValue(id, out var stops)) return;
            effectStops.Remove(id);
            foreach (var stop in stops) stop();
        }

        internal void EndAction() => EndAction(false);

        private void EndAction(bool preserveHandoff, bool preserveAfterglow = false)
        {
            if (targetLayers.Count > 0)
                foreach (var layer in targetLayers.ToArray()) ReleaseTargetLayer(layer);
            SetCutinPaused(false);
            if (!preserveHandoff) cinematic?.Reset();
            if (!modelOnly && caster)
            {
                caster.transform.localPosition = home;
                caster.PlayBattleIdle();
                caster.EndPresentationControl();
            }
            if (caster && casterShadow) ShadowInSlot = shadowHome;
            casterShadow = null;
            caster = null;
            hasFormationHome = false;
            if (cinematic != null) cinematic.SharedFormationOrigin = null;
            motion = null;
            choreographyEnd = null;
            pending.Clear();
            foreach (var group in cfxLinks) group.Links.CancelPending();
            for (int index = active.Count - 1; index >= 0; index--)
            {
                var visual = active[index];
                if (preserveAfterglow && visual.Afterglow) continue;
                visual.Dispose();
                active.RemoveAt(index);
            }
            effectStops.Clear();
            TickCfxLinks();
            if (!preserveAfterglow) DisposeCfxLinks();
            foreach (var actor in participants) if (actor) actor.SyncModelVisibility();
        }

        private static void DestroyVisual(Object value)
        {
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }


        public void Dispose()
        {
            EndAction();
            if (root)
            {
                if (Application.isPlaying) Object.Destroy(root.gameObject);
                else Object.DestroyImmediate(root.gameObject);
            }
        }

        private static string Kind(JObject node) => (string)node["etty"];
        private static float Number(JObject node, string key, float fallback = 0f) =>
            float.TryParse(node[key]?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) &&
                float.IsFinite(value) ? value : fallback;
        private static float Seconds(JObject node, string key, float fallback = 0f) =>
            Mathf.Max(0f, Number(node, key, fallback * 1000f) / 1000f);
    }
}
