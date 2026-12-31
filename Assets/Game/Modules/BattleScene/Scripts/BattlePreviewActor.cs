using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Skeletons;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AstralOath.Client.BattleScene
{
    [DisallowMultipleComponent]
    public sealed class BattlePreviewActor : MonoBehaviour
    {
        [SerializeField, Tooltip("在战斗配表中查找此角色 ID，开始战斗时自动装载模型。")]
        private string heroId;
        [SerializeField] private TextAsset skeleton;
        [SerializeField] private TextAsset atlas;
        [SerializeField] private Texture2D page;
        [SerializeField] private string pageName;
        [SerializeField] private string skin = "default";
        [SerializeField] private bool faceLeft;
        [SerializeField] private int drawOrder;
        [SerializeField] private bool premultipliedAlpha = true;
        [SerializeField] private float sourceScale = .01f;
        private Material materialTemplate;
        private string[] sourceIdleAnimations=Array.Empty<string>();
        private string naturalIdleAnimation;
        [SerializeField] private Transform shadow;
        [SerializeField] private Vector2 shadowSizeMultiplier = Vector2.one;
        [SerializeField] private Vector3 shadowOffset;
        private bool shadowNormalized;
        private ISkeletonPlayer player;
        private BattleSkillPresentation.ModelEffects modelEffects;
        internal string ModelTimelineSource { get; private set; }
        // 编队预览只借用已经在播放的身体和它的骨骼坐标。无战斗图、相机控制或第二个身体时钟。
        public sealed class IdleAttachments : IDisposable
        {
            private BattlePreviewActor anchor;

            // stage 为编队离屏舞台，body 由编队独占，assets 以模型时间轴为首项。构造无返回值。
            public IdleAttachments(Transform stage, ISkeletonPlayer body, BattleSkillPresentationAsset[] assets)
            {
                var node = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Formation idle anchor"));
                node.transform.SetParent(stage, false);
                // 只取挂点，不允许 OnEnable / Update / OnDisable 创建、推进或销毁编队的身体。
                node.SetActive(false);
                anchor = node.AddComponent<BattlePreviewActor>();
                anchor.player = body;
                anchor.ModelTimelineSource = assets[0].source;
                try
                {
                    anchor.modelEffects = new BattleSkillPresentation.ModelEffects(anchor, stage, assets);
                    anchor.modelEffects.Animation(assets[0].document, body.CurrentAnimation, false);
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            // 身体更新后传入 float delta 秒，重采手部位置并推进挂件。返回 void。
            public void Tick(float delta)
            {
                if (!anchor) return;
                anchor.modelEffects.Tick(delta);
                anchor.modelEffects.RefreshPose();
            }

            // 无参数，返回 void。换人或关闭预览时先释放特效，再由编队释放身体。
            public void Dispose()
            {
                if (!anchor) return;
                anchor.modelEffects?.Dispose();
                anchor.modelEffects = null;
                anchor.player = null;
                if (Application.isPlaying) UnityEngine.Object.Destroy(anchor.gameObject);
                else UnityEngine.Object.DestroyImmediate(anchor.gameObject);
                anchor = null;
            }
        }

        internal void EnsureModelEffects(BattleSkillPresentation stage)
        {
            if(modelEffects!=null||player==null)return;
            modelEffects=stage.CreateModelEffects(this);
            modelEffects.Animation(skeleton,player.CurrentAnimation,false);
        }
        // 无参数和返回值。舞台操作模型可见性后，立即同步该英雄持有的特效。
        internal void SyncModelVisibility() => modelEffects?.SyncVisibility();

        // id（string）为技能时间轴上的移除指令。追击、反击等可以从普通待机直接起手，返回 void。
        internal void RemoveModelEffect(string id)
        {
            modelEffects?.Remove(id);
            if (id == "b_idle_orb") modelEffects?.Remove("idle_orb");
        }
        internal void ConfigureIdleAnimations(string[] animations)
        {
            var values=animations??Array.Empty<string>();
            if(values.Length>16||values.Any(string.IsNullOrEmpty)||values.Distinct(StringComparer.Ordinal).Count()!=values.Length)
                throw new ArgumentException("The source idle animation list is invalid.",nameof(animations));
            sourceIdleAnimations=values.ToArray();
        }
        internal bool IsSourceIdleAnimation(string animation)=>sourceIdleAnimations.Contains(animation,StringComparer.Ordinal);
        private void ApplyConfiguredIdle()
        {
            idleAnimation=naturalIdleAnimation;
            if(sourceIdleAnimations.Length==0||player==null)return;
            idleAnimation=sourceIdleAnimations.FirstOrDefault(value=>player.Animations.Any(animation=>animation.Name==value&&animation.Duration>0))
                ??throw new InvalidOperationException("The configured source idle has no playable animation: "+name);
        }
        private void PlaySourceClip(string animation,bool loop,float mixSeconds=0,bool stageOwnsTimeline=false)
        {
            player.Play(animation,loop,mixSeconds);
            modelEffects?.Animation(skeleton,animation,stageOwnsTimeline);
        }
        private void AdvanceSource(float delta)
        {
            // Consume the old clip's authored timeline before body completion can select
            // another clip. A 866ms primitive cannot disappear behind a 866.6ms ready end.
            modelEffects?.Tick(delta);
            player.Tick(TurnEntryBodyDelta(delta));
            modelEffects?.RefreshPose();
        }
        private float TurnEntryBodyDelta(float delta)
        {
            // Celine's ready clip holds its identical setup pose for 100 ms. Show
            // that pose for one 30 Hz frame, then mix into the first moving pose
            // over the remaining blend. The next source key is at 166.6 ms.
            // Keep the model effect on its own clock and rejoin before that key.
            if (resolvedHeroId != "c1103" || !PlayingTurnEntry || player.Time >= IdleRecoveryMixSeconds ||
                !turnReady || delta <= 0f || !eventTimes.TryGetValue(turnEntryAnimation, out var events) ||
                events.Count != 0) return delta;
            const float hold = .1f, shown = 1f / 30f;
            float before = player.Time;
            float elapsed = before < hold ? before * (shown / hold) :
                Mathf.Lerp(shown, IdleRecoveryMixSeconds, Mathf.InverseLerp(hold, IdleRecoveryMixSeconds, before));
            elapsed += delta;
            float next = elapsed >= IdleRecoveryMixSeconds ? elapsed : elapsed < shown ? elapsed * (hold / shown) :
                Mathf.Lerp(hold, IdleRecoveryMixSeconds, Mathf.InverseLerp(shown, IdleRecoveryMixSeconds, elapsed));
            return Mathf.Max(0f, next - before);
        }
        private float battleDisplayScale = 1f;
        private string resolvedHeroId;
        private string idleAnimation;
        private string turnIdleAnimation;
        private string turnEntryAnimation;
        private string incapacitatedAnimation;
        private bool turnReady, turnEntryPending, actionBlocked;
        private bool playingBattleAnimation;
        private bool defeatPose;
        private float hitBeforeSlump;
        private object sourceReaction;
        // Recovery is presentation-only: authored hit/return tails do not necessarily
        // end at the battle idle pose. Keep the displayed pose while entering idle.
        internal const float IdleRecoveryMixSeconds = .15f;
        private bool paused;
        private bool externallyClocked;
        private int presentationPauseCount;
        private int presentationControlCount;
        private SharedSource sourceLease, warmedSource;
        private BattleHudPreview.ModelForm baseForm;
        private BattleHudPreview.ModelForm[] forms = Array.Empty<BattleHudPreview.ModelForm>();

        // Only live actors retain entries. Scene identity prevents independent battles from
        // sharing a lifetime; each player still owns its pose, tracks, mesh and materials.
        private static readonly Dictionary<SourceKey, SharedSource> SharedSources =
            new Dictionary<SourceKey, SharedSource>();

        internal readonly struct SourceKey : IEquatable<SourceKey>
        {
            private readonly int scene, skeleton, atlas, page,template;
            private readonly string pageName;
            private readonly bool premultipliedAlpha;
            private readonly float scale;
            internal SourceKey(BattlePreviewActor actor)
                : this(actor.gameObject.scene, actor.skeleton, actor.atlas, actor.page, actor.pageName,
                    actor.premultipliedAlpha, actor.sourceScale,actor.materialTemplate) { }

            internal SourceKey(Scene scene, TextAsset skeleton, TextAsset atlas, Texture2D page, string pageName,
                bool premultipliedAlpha, float scale)
                :this(scene,skeleton,atlas,page,pageName,premultipliedAlpha,scale,null){ }
            internal SourceKey(Scene scene,TextAsset skeleton,TextAsset atlas,Texture2D page,string pageName,
                bool premultipliedAlpha,float scale,Material materialTemplate)
            {
                this.scene = scene.handle;
                this.skeleton = skeleton.GetInstanceID();
                this.atlas = atlas.GetInstanceID();
                this.page = page.GetInstanceID();
                this.pageName = pageName;
                this.premultipliedAlpha = premultipliedAlpha;
                this.scale = scale;
                template=materialTemplate?materialTemplate.GetInstanceID():0;
            }
            public bool Equals(SourceKey other) => scene == other.scene && skeleton == other.skeleton &&
                atlas == other.atlas && page == other.page && template==other.template && premultipliedAlpha == other.premultipliedAlpha &&
                scale.Equals(other.scale) && StringComparer.Ordinal.Equals(pageName, other.pageName);
            public override bool Equals(object value) => value is SourceKey other && Equals(other);
            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = scene;
                    hash = hash * 397 ^ skeleton; hash = hash * 397 ^ atlas;
                    hash = hash * 397 ^ page;hash=hash*397^template;
                    hash = hash * 397 ^ StringComparer.Ordinal.GetHashCode(pageName);
                    hash = hash * 397 ^ premultipliedAlpha.GetHashCode();
                    return hash * 397 ^ scale.GetHashCode();
                }
            }
        }

        internal sealed class SharedSource
        {
            internal readonly SourceKey Key;
            internal readonly SkeletonPlayerSource Source;
            internal Dictionary<string, Dictionary<string, float>> Events;
            internal int Owners;
            internal SharedSource(SourceKey key, SkeletonPlayerSource source) { Key = key; Source = source; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSharedSources() => SharedSources.Clear();

        private SharedSource AcquireSource()
        {
            var key = new SourceKey(this);
            var prepared = warmedSource;
            warmedSource = null;
            if (!SharedSources.TryGetValue(key, out var entry))
            {
                entry = prepared?.Key.Equals(key) == true ? prepared : new SharedSource(key,
                    CreateModelSource(skeleton, atlas, page, pageName, premultipliedAlpha, sourceScale,materialTemplate));
                SharedSources.Add(key, entry);
            }
            entry.Owners++;
            return entry;
        }

        private static SkeletonPlayerSource CreateModelSource(TextAsset skeleton, TextAsset atlas, Texture2D page,
            string pageName, bool premultipliedAlpha, float scale, Material materialTemplate = null, string json = null)
        {
            var textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal) { { pageName, page } };
            return new SkeletonPlayerSource(json ?? skeleton.text, atlas.text, textures, premultipliedAlpha, scale, materialTemplate);
        }

        // 预热完整战斗骨骼和事件。scene (Scene) 为所属场景，model (BattleSkillPresentationAsset) 为借用的模型资源，
        // skin 和 label (string) 分别是皮肤名及诊断标签，workers (SemaphoreSlim) 限制并发解析数，
        // token (CancellationToken) 随阵容失效或场景释放取消，preview (bool) 表示技能预览，
        // onDemand (Func<bool>) 用于判断预热中的模型是否已被正式开战接管。
        // 返回 Task<SharedSource>，成功后供相同资源的角色共享解析结果，不接管贴图所有权。
        internal static async Task<SharedSource> WarmModelAsync(Scene scene, BattleSkillPresentationAsset model, string skin,
            string label, SemaphoreSlim workers, CancellationToken token, bool preview = false, Func<bool> onDemand = null)
        {
            await workers.WaitAsync(token);
            try
            {
                token.ThrowIfCancellationRequested();
                ValidateModel(model, skin, label);
                var key = new SourceKey(scene, model.document, model.atlas, model.pages[0], model.pageNames[0],
                    model.premultipliedAlpha, model.scale,model.materialTemplate);
                string json = null;
                var document = model.document;
                if (document.GetData<byte>().Length >= TextAssetSnapshot.LargeDocumentBytes)
                {
                    // 技能预览已在等待模型，阵容预热则可在开战时切换为前台复制。
                    if (preview) onDemand = () => true;
                    var bytes = await TextAssetSnapshot.CopyAsync(document, token, onDemand);
                    // 标准导出是无 BOM 的 UTF-8，其他编码沿用 Unity 的文本识别规则。
                    if (bytes[0] == '{')
                        json = await Task.Run(() => System.Text.Encoding.UTF8.GetString(bytes), token);
                    token.ThrowIfCancellationRequested();
                }
                var source = CreateModelSource(document, model.atlas, model.pages[0], model.pageNames[0],
                    model.premultipliedAlpha, model.scale, model.materialTemplate, json);
                await new SkeletonPlayerFactory().PrepareAsync(source, token);
                var events = await Task.Run(() => BattleSkeletonMetadata.Read(source.Json, false).Events, token);
                token.ThrowIfCancellationRequested();
                return new SharedSource(key, source) { Events = events };
            }
            finally { workers.Release(); }
        }

        private void ReleaseSource()
        {
            var entry = sourceLease;
            sourceLease = null;
            if (entry == null) return;
            entry.Owners--;
            // Old players may still own an entry after SubsystemRegistration. Their release
            // must not evict a different entry created with the same asset IDs in the new session.
            if (entry.Owners == 0 && SharedSources.TryGetValue(entry.Key, out var current) && ReferenceEquals(current, entry))
                SharedSources.Remove(entry.Key);
        }

        private static void ValidateModel(BattleSkillPresentationAsset model, string skinName, string label)
        {
            if (model == null || !model.document || !model.atlas || model.pages?.Length != 1 ||
                !model.pages[0] || model.pageNames?.Length != 1 || string.IsNullOrEmpty(model.pageNames[0]) ||
                !float.IsFinite(model.scale) || model.scale <= 0f || string.IsNullOrEmpty(skinName))
                throw new ArgumentException("Battle actor requires a complete single-page model: " + label, nameof(model));
        }

        internal void UseModel(BattleSkillPresentationAsset model, string skinName, string label) =>
            UseBattleModel(model, skinName, label, null);

        internal void UseMonsterSkin(BattleElement element)
        {
            string selected=element switch
            {
                BattleElement.Fire=>"fire",BattleElement.Ice=>"ice",BattleElement.Wind=>"wind",BattleElement.Dark=>"dark",
                _=>throw new ArgumentOutOfRangeException(nameof(element))
            };
            if(!skeleton||!atlas||!page||SourceAssetKey.Of(skeleton)!="slime.spine"||!string.IsNullOrEmpty(heroId))
                throw new InvalidOperationException("The authored actor is not the supported Slime source.");
            resolvedHeroId="preview.slime";
            if(skin==selected)return;
            bool loaded=player!=null;
            if(loaded)ReleasePlayer();
            skin=selected;
            if(loaded)InitializePlayer();
        }

        internal void UseBattleModel(BattleSkillPresentationAsset model, string skinName, string label, string definitionId,
            SharedSource prepared = null)
        {
            ValidateModel(model, skinName, label);
            baseForm = null;
            forms = Array.Empty<BattleHudPreview.ModelForm>();
            resolvedHeroId = definitionId;
            warmedSource = prepared;
            if (skeleton == model.document && atlas == model.atlas && page == model.pages[0] &&
                pageName == model.pageNames[0] && skin == skinName && sourceScale == model.scale &&
                premultipliedAlpha == model.premultipliedAlpha && materialTemplate==model.materialTemplate)
            {
                ModelTimelineSource = TimelineKey(model.source);
                ApplyConfiguredIdle();
                if(player!=null&&!playingBattleAnimation&&!defeatPose&&sourceReaction==null)ApplyTurnIdleIfFree();
                return;
            }

            bool wasEnabled = enabled;
            enabled = false;
            AssignModel(model, skinName);
            name = global::AstralOath.Client.Core.NodeLabel.Format(label);
            enabled = wasEnabled;
        }

        // key（string）是当前模型资源地址。普通英雄的本体在技能表外，返回其模型时间轴地址，非模型地址返回 null。
        private static string TimelineKey(string key)
        {
            const string prefix = "characterlab/source/";
            if (key?.StartsWith(prefix, StringComparison.Ordinal) == true) key = key.Substring(prefix.Length);
            return key?.StartsWith("model/", StringComparison.Ordinal) == true &&
                key.EndsWith(".scsp", StringComparison.Ordinal) ? key.Substring(0, key.Length - 5) + ".timeline" : null;
        }

        // model 为当前身体资源，skinName（string）为皮肤。切换形态时一起切换时间轴。无返回值。
        private void AssignModel(BattleSkillPresentationAsset model, string skinName)
        {
            ModelTimelineSource = TimelineKey(model.source);
            skeleton = model.document;
            atlas = model.atlas;
            page = model.pages[0];
            pageName = model.pageNames[0];
            skin = skinName;
            sourceScale = model.scale;
            premultipliedAlpha = model.premultipliedAlpha;
            materialTemplate=model.materialTemplate;
        }

        internal void ConfigureForms(BattleSkillPresentationAsset ordinary, string normalSkin, BattleHudPreview.ModelForm[] variants)
        {
            if (variants == null || variants.Length == 0) return;
            forms = variants;
            baseForm = new BattleHudPreview.ModelForm { skeleton = ordinary, skin = normalSkin, prepared = sourceLease };
            foreach (var form in forms)
            {
                if (form.prepared != null) continue;
                var model = form.skeleton;
                ValidateModel(model, form.skin, name);
                var key = new SourceKey(gameObject.scene, model.document, model.atlas, model.pages[0],
                    model.pageNames[0], model.premultipliedAlpha, model.scale,model.materialTemplate);
                var source = CreateModelSource(model.document, model.atlas, model.pages[0], model.pageNames[0],
                    model.premultipliedAlpha, model.scale,model.materialTemplate);
                new SkeletonPlayerFactory().Prepare(source);
                form.prepared = new SharedSource(key, source);
            }
        }

        private BattleHudPreview.ModelForm GraphForm(string id) =>
            forms.FirstOrDefault(form => Array.IndexOf(form.graphs, id) >= 0) ?? baseForm;

        internal BattleSkeletonMetadata GraphMetadata(string id)
        {
            var form = GraphForm(id);
            if (form == null) return null;
            return form.metadata ??= BattleSkeletonMetadata.Read(form.skeleton.document.text);
        }

        internal void UseGraphForm(string id)
        {
            var form = GraphForm(id);
            if (form != null) SwapBody(form.skeleton, form.skin, form.prepared);
        }

        internal void ReconcileForm(BattleUnitSnapshot state)
        {
            if (baseForm == null) return;
            var form = forms.FirstOrDefault(item => Enum.TryParse<BattleStatusKind>(item.status, out var kind) &&
                state.GetStatus(kind) != null) ?? baseForm;
            SwapBody(form.skeleton, form.skin, form.prepared);
        }

        internal void UseSourceBody(BattleSkillPresentationAsset model)
        {
            var form = forms.FirstOrDefault(candidate => candidate.skeleton.document == model.document);
            SwapBody(model, form?.skin ?? skin, form?.prepared);
        }

        private void SwapBody(BattleSkillPresentationAsset model, string skinName, SharedSource prepared)
        {
            if (skeleton == model.document && skin == skinName && materialTemplate==model.materialTemplate) return;
            ValidateModel(model, skinName, name);
            bool loaded = player != null;
            if (loaded) ReleasePlayer();
            AssignModel(model, skinName);
            warmedSource = prepared;
            if (!loaded) return;
            InitializePlayer();
            ApplyTurnIdleIfFree();
        }

        internal void BeginArrivalRun()
        {
            BeginPresentationControl();
            if (GetBattleAnimationDuration("run") > 0f)
                PlaySourceClip("run", true);
        }

        internal void EndArrivalPose()
        {
            PlayIdleLoop();
            EndPresentationControl();
        }

        internal void BeginPresentationControl() => presentationControlCount++;
        internal void EndPresentationControl()
        {
            presentationControlCount = Math.Max(0, presentationControlCount - 1);
            ApplyTurnIdleIfFree();
        }

        internal void AdvancePresentation(float delta)
        {
            if (player == null || paused || defeatPose || presentationPauseCount > 0) return;
            AdvanceSource(delta);
        }

        internal bool IsDefeatPoseActive => defeatPose;

        internal void BeginDefeatPose()
        {
            if (!playingBattleAnimation) PlayBattleAnimation("attacked");
            // Preserve a knockdown already authored by the skill. Ordinary lethal hits
            // keep both feet on the ground as the silhouette darkens.
            hitBeforeSlump = player != null && incapacitatedAnimation != null &&
                player.CurrentAnimation != "knock_down" && player.CurrentAnimation != "down" &&
                player.CurrentAnimation != incapacitatedAnimation ? .11f : 0f;
            defeatPose = true;
            modelEffects?.Reset();
        }

        internal void TickDefeatPose(float delta)
        {
            if (!defeatPose || player == null || delta <= 0f) return;
            if (hitBeforeSlump > 0f)
            {
                float hit = Mathf.Min(delta, hitBeforeSlump);
                if (playingBattleAnimation && player.Time < player.Duration)
                    player.Tick(Mathf.Min(hit, player.Duration - player.Time));
                hitBeforeSlump -= hit;
                if (hitBeforeSlump > 0f) return;
                delta -= hit;
                // Borrow only the pose. A defeat does not apply stun, stars or an idle loop.
                sourceReaction = null;
                player.Play(incapacitatedAnimation, false, .14f);
                playingBattleAnimation = true;
            }
            if (playingBattleAnimation && delta > 0f && player.Time < player.Duration)
                player.Tick(Mathf.Min(delta, player.Duration - player.Time));
        }

        // Advance on the same presentation clock as the wings, independently of ambient Update.
        internal float BeginRevivalPose()
        {
            SetPresentationPaused(true);
            float length = PlayBattleAnimation("rise");
            return length > 0f ? length : PlayBattleAnimation("appear");
        }

        internal void TickRevivalPose(float seconds)
        {
            if (player == null || seconds <= 0f) return;
            AdvanceSource(seconds);
            if (playingBattleAnimation && player.Time >= player.Duration) PlayBattleIdle();
        }

        internal void EndRevivalPose()
        {
            PlayBattleIdle();
            SetPresentationPaused(false);
        }

        internal void EndDefeatPose()
        {
            if (!defeatPose) return;
            defeatPose = false;
            PlayBattleIdle();
        }

        public void SetPaused(bool value)
        {
            paused = value;
            if (!value) ApplyTurnIdleIfFree();
        }

        internal void SetPresentationPaused(bool value)
        {
            presentationPauseCount = Math.Max(0, presentationPauseCount + (value ? 1 : -1));
            if (!value) ApplyTurnIdleIfFree();
        }

        internal void PreparePresentation()
        {
            if (eventTimes != null) return;
            // The event dictionaries are read-only after construction; no player clock or pose is stored here.
            eventTimes = sourceLease != null
                ? sourceLease.Events ??= BattleSkeletonMetadata.Read(sourceLease.Source.Json, false).Events
                : BattleSkeletonMetadata.Read(skeleton.text, false).Events;
        }
        private Dictionary<string, Dictionary<string, float>> eventTimes;

        internal Renderer PresentationRenderer => player?.Root ? player.Root.GetComponent<Renderer>() : null;

        internal static bool IsBodyVisible(Renderer body) =>
            body && body.enabled && !body.forceRenderingOff && body.gameObject.activeInHierarchy;

        public Bounds Bounds => player != null
            ? player.Root.GetComponent<MeshRenderer>().bounds : new Bounds(transform.position, Vector3.zero);

        // Applied only to the skeleton. HUD projection still follows animation and camera scale.
        internal float BattleDisplayScale => battleDisplayScale;
        internal void SetBattleDisplayScale(float value)
        {
            if (!float.IsFinite(value) || value <= 0f)
                throw new ArgumentOutOfRangeException(nameof(value));
            battleDisplayScale = value;
            if (player != null) ApplyBattleDisplayScale(player);
        }

        private void ApplyBattleDisplayScale(ISkeletonPlayer model) =>
            model.Root.transform.localScale = new Vector3(FacingDirection * battleDisplayScale, battleDisplayScale, 1f);

        internal string HeroId => resolvedHeroId ?? heroId;
        internal string AuthoredHeroId => heroId;
        private bool FacesLeft
        {
            get
            {
                var slot = transform.parent;
                var team = slot ? slot.parent : null;
                if (team && team.parent && team.parent.name == global::AstralOath.Client.Core.NodeLabel.Format("Units"))
                    return team.name == global::AstralOath.Client.Core.NodeLabel.Format("Enemies");
                return faceLeft;
            }
        }
        internal float FacingDirection => FacesLeft ? -1f : 1f;
        internal int PresentationDrawOrder => drawOrder;
        internal event Action<BattlePreviewActor, SkeletonPlaybackEvent> TurnEntryCue;

        internal Transform PresentationShadow
        {
            get
            {
                if (shadow) return shadow;
                // Older battle scenes and source playback fixtures authored the shadow on the slot.
                var slot = transform.parent;
                if (slot)
                    foreach (Transform child in slot)
                        if (child.TryGetComponent<SpriteRenderer>(out _))
                            return child;
                return null;
            }
        }

        private void NormalizeShadow()
        {
            if (!shadow || shadowNormalized) return;
            Vector3 scale = transform.localScale;
            if (Mathf.Approximately(scale.x, 0f) || Mathf.Approximately(scale.y, 0f) ||
                Mathf.Approximately(scale.z, 0f)) return;
            // The common shadow is authored at slot size. The hero's root scale fits its model
            // to the formation, so compensate once when the instance begins presentation.
            shadow.localPosition = Matrix4x4.TRS(Vector3.zero, transform.localRotation, scale)
                .inverse.MultiplyPoint3x4(shadow.localPosition + shadowOffset);
            shadow.localScale = Vector3.Scale(shadow.localScale, new Vector3(
                shadowSizeMultiplier.x / Mathf.Abs(scale.x),
                shadowSizeMultiplier.y / Mathf.Abs(scale.y), 1f / Mathf.Abs(scale.z)));
            shadowNormalized = true;
        }

        internal bool TryGetPresentationAnchor(string anchor, out Vector3 position)
        {
            position = transform.position;
            if (string.IsNullOrEmpty(anchor)) return true;
            if (anchor == "shadow")
            {
                var shadow = PresentationShadow;
                if (!shadow) return false;
                position = shadow.position;
                return true;
            }
            if (!TryGetSkeletonAnchor(anchor, out var skeletonPosition)) return false;
            position = player.Root.transform.TransformPoint(skeletonPosition);
            return true;
        }

        internal bool TryGetSkeletonAnchor(string anchor, out Vector2 position)
        {
            position = default;
            return player != null && player.TryGetBoneSkeletonPosition(anchor, out position);
        }

        private bool PlayingTurnEntry => turnEntryAnimation != null && player.CurrentAnimation == turnEntryAnimation;
        internal bool IsTurnEntryPlaying => player != null &&
            (turnEntryPending || PlayingTurnEntry && player.Time < player.Duration);

        internal void SetTurnReady(bool value)
        {
            if (turnReady == value) return;
            turnReady = value;
            turnEntryPending = value && !actionBlocked && turnEntryAnimation != null;
            ApplyTurnIdleIfFree();
        }

        internal void SetActionBlocked(bool value)
        {
            if (actionBlocked == value) return;
            actionBlocked = value;
            if (value) turnEntryPending = false;
            ApplyTurnIdleIfFree();
        }

        private void ApplyTurnIdleIfFree()
        {
            if (player == null || playingBattleAnimation || paused || defeatPose ||
                presentationPauseCount > 0 || presentationControlCount > 0)
                return;

            if (turnEntryPending)
            {
                turnEntryPending = false;
                PlaySourceClip(turnEntryAnimation, false, IdleRecoveryMixSeconds);
            }
            else if (actionBlocked || !turnReady || !PlayingTurnEntry || player.Time >= player.Duration)
                PlayIdleLoop();
        }

        private void PlayIdleLoop(float mixSeconds = IdleRecoveryMixSeconds)
        {
            string animation = actionBlocked ? incapacitatedAnimation ?? idleAnimation : turnReady ? turnIdleAnimation : idleAnimation;
            if (player.CurrentAnimation != animation)
                PlaySourceClip(animation, true, mixSeconds);
        }

        internal void PlayBattleIdle() => BlendBattleIdle(IdleRecoveryMixSeconds);

        // seconds 为 float 待机混合秒数。返回 void，布局隐藏或目标遮罩期间直接切换，保留失能和回合准备分支。
        internal void BlendBattleIdle(float seconds)
        {
            if (player == null || defeatPose || !playingBattleAnimation) return;
            playingBattleAnimation = false;
            sourceReaction = null;
            if (turnEntryPending && !paused && presentationPauseCount == 0 && presentationControlCount == 0)
                ApplyTurnIdleIfFree();
            else
            {
                var body = PresentationRenderer;
                PlayIdleLoop(body && (!body.enabled || body.forceRenderingOff) ? 0f : seconds);
            }
        }

        internal void ResetReplayPose()
        {
            if(player==null||defeatPose)return;
            playingBattleAnimation=false;
            turnEntryPending=false;
            sourceReaction=null;
            PlayIdleLoop(0f);
        }

        // string animation 为源动作名，返回 bool 表示当前模型是否包含该动作，含零时长的定格姿势。
        internal bool HasBattleAnimation(string animation)
        {
            if (player != null)
                foreach (var clip in player.Animations)
                    if (clip.Name == animation) return true;
            return false;
        }

        internal float GetBattleAnimationDuration(string animation)
        {
            if (player != null)
                foreach (var clip in player.Animations)
                    if (clip.Name == animation && clip.Duration > 0f)
                        return clip.Duration;
            return 0f;
        }

        internal float GetBattleAnimationEventTime(string animation, string eventName)
        {
            PreparePresentation();
            return eventTimes.TryGetValue(animation, out var values) && values.TryGetValue(eventName, out float value)
                ? value : -1f;
        }

        public float PlayBattleAnimation(string animation)=>PlayAnimation(animation,false);
        internal float PlayStageAnimation(string animation)=>PlayAnimation(animation,true);
        private float PlayAnimation(string animation,bool stageOwnsTimeline)
        {
            if (player == null || defeatPose) return 0f;
            foreach (var clip in player.Animations)
                if (clip.Name == animation && clip.Duration > 0)
                {
                    sourceReaction = null;
                    PlaySourceClip(animation, false, stageOwnsTimeline:stageOwnsTimeline);
                    playingBattleAnimation = true;
                    return clip.Duration;
                }
            return 0f;
        }

        internal object SourceReactionOwner => sourceReaction;

        internal Action HoldSourceReaction(string animation)
        {
            var instance = player;
            if (instance == null || defeatPose) return null;
            foreach (var clip in instance.Animations)
            {
                if (clip.Name != animation) continue;
                var ownership = new object();
                sourceReaction = ownership;
                PlaySourceClip(animation, false);
                playingBattleAnimation = true;
                return () =>
                {
                    if (player != instance || sourceReaction != ownership) return;
                    sourceReaction = null;
                    if (!paused) PlayBattleIdle();
                };
            }
            return null;
        }

#if UNITY_EDITOR
        internal void EnableEditorPreview() => OnEnable();
        internal void DisableEditorPreview() => OnDisable();
        internal void AdvanceEditorPreview(float delta) => AdvanceAmbient(delta, delta);
#endif

        private void OnEnable()
        {
            OnDisable(); // Also makes a repeated activation safe when editor reload options change.
            InitializePlayer();
        }

        private void InitializePlayer()
        {
            // The additive scene briefly enables the authored roots before the staging
            // callback parks them. Only the verified online roster may initialize rigs.
            if (BattleOnlineLaunch.IsStaging(gameObject.scene)) return;
            NormalizeShadow();
            // A newly placed generic prefab can have only a Hero ID. The battle host resolves
            // the corresponding catalog model before it creates the simulation.
            if (!skeleton && !atlas && !page) return;
            if (!skeleton || !atlas || !page || string.IsNullOrWhiteSpace(pageName))
                throw new InvalidOperationException($"Battle preview actor {name} has incomplete Spine data.");

            ISkeletonPlayer instance = null;
            try
            {
                sourceLease = AcquireSource();
                instance = new SkeletonPlayerFactory().Create(sourceLease.Source, transform);
                instance.SetSkin(skin);
                string neutralIdle = null;
                string battleIdle = null;
                foreach (var animation in instance.Animations)
                {
                    if (animation.Duration <= 0)
                        continue;
                    switch (animation.Name)
                    {
                        case "b_idle": battleIdle = animation.Name; break;
                        case "b_idle_ready": turnEntryAnimation = animation.Name; break;
                        case "idle": neutralIdle = animation.Name; break;
                        case "groggy": incapacitatedAnimation = animation.Name; break;
                    }
                }
                turnIdleAnimation = battleIdle ?? neutralIdle;
                // The authored entry joins neutral idle to battle idle. Legacy rigs without
                // that entry retain their existing idle selection.
                idleAnimation = turnEntryAnimation != null ? neutralIdle ?? battleIdle : turnIdleAnimation;
                naturalIdleAnimation=idleAnimation;
                if (idleAnimation == null)
                    throw new InvalidOperationException($"Battle preview actor {name} has no playable idle animation.");
                if(sourceIdleAnimations.Length>0)
                    idleAnimation=sourceIdleAnimations.FirstOrDefault(value=>instance.Animations.Any(animation=>animation.Name==value&&animation.Duration>0))
                        ??throw new InvalidOperationException("The configured source idle has no playable animation: "+name);

                instance.Root.GetComponent<MeshRenderer>().sortingOrder = drawOrder;
                ApplyBattleDisplayScale(instance);
                instance.Play(idleAnimation, true);
                PreparePresentation();
                player = instance;
                player.Event += OnPlaybackEvent;
                modelEffects?.Animation(skeleton,player.CurrentAnimation,false);
            }
            catch
            {
                try { instance?.Dispose(); }
                finally { ReleaseSource(); eventTimes = null; }
                throw;
            }
        }

        private void OnPlaybackEvent(SkeletonPlaybackEvent item)
        {
            if (turnReady && !playingBattleAnimation && PlayingTurnEntry && item.Kind == SkeletonPlaybackEventKind.Event)
                TurnEntryCue?.Invoke(this, item);
        }

        internal void ConfigureOffscreenPreview(BattleSkillPresentationAsset model, string modelSkin,
            string label, string definitionId, SharedSource prepared = null)
        {
            externallyClocked = true;
            drawOrder = 55;
            UseBattleModel(model, modelSkin, label, definitionId, prepared);
        }

        internal void StepPreviewAmbient(float delta) => AdvanceAmbient(delta, delta);

        private void Update()
        {
            if (!externallyClocked) AdvanceAmbient(Time.deltaTime, Time.unscaledDeltaTime);
        }

        private void AdvanceAmbient(float idleDelta, float battleDelta)
        {
            if (player == null || paused || defeatPose || presentationPauseCount > 0 || presentationControlCount > 0) return;
            if (sourceReaction != null && player.Time >= player.Duration) return;
            AdvanceSource(playingBattleAnimation ? battleDelta : idleDelta);
            if (sourceReaction == null && playingBattleAnimation && player.Time >= player.Duration)
                PlayBattleIdle();
            else if (!playingBattleAnimation && PlayingTurnEntry && player.Time >= player.Duration)
                ApplyTurnIdleIfFree();
        }

        private void OnDisable()
        {
            try { ReleasePlayer(); }
            finally
            {
                actionBlocked = false;
                turnReady = false;
                turnEntryPending = false;
                paused = false;
                defeatPose = false;
                presentationPauseCount = 0;
                presentationControlCount = 0;
            }
        }

        private void OnDestroy()
        {
            modelEffects?.Dispose();modelEffects=null;
        }

        internal void ReleaseRosterModel()
        {
            OnDisable();
            modelEffects?.Dispose();modelEffects=null;
            ModelTimelineSource = null;
            skeleton = null; atlas = null; page = null; pageName = null;
            forms = Array.Empty<BattleHudPreview.ModelForm>(); baseForm = null; warmedSource = null;
            sourceIdleAnimations=Array.Empty<string>();materialTemplate=null;
        }

        private void ReleasePlayer()
        {
            modelEffects?.Reset();
            try
            {
                if (player != null)
                {
                    player.Event -= OnPlaybackEvent;
                    if (player.Root) player.Root.SetActive(false);
                    player.Dispose();
                }
            }
            finally
            {
                player = null;
                ReleaseSource();
                eventTimes = null;
                idleAnimation = null;
                naturalIdleAnimation=null;
                turnIdleAnimation = null;
                turnEntryAnimation = null;
                incapacitatedAnimation = null;
                hitBeforeSlump = 0f;
                playingBattleAnimation = false;
                sourceReaction = null;
            }
        }
    }
}
