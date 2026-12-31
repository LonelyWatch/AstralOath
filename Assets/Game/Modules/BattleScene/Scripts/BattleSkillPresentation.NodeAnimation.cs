using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    internal sealed partial class BattleSkillPresentation
    {
        private readonly Dictionary<Transform, NodeActorBinding> nodeActorBindings = new Dictionary<Transform, NodeActorBinding>();
        private Action<float> advanceChase;

        private sealed class NodeActorBinding
        {
            public readonly Transform Body;
            public readonly Vector3 Position;
            public readonly Quaternion Rotation;
            public readonly Vector3 Scale;
            public Action ReleaseReaction;
            public Action ReleaseOnLayoutReset;
            public bool IndependentReaction;

            public NodeActorBinding(Transform body, NodeActorBinding previous)
            {
                Body = body;
                Position = previous?.Position ?? body.localPosition;
                Rotation = previous?.Rotation ?? body.localRotation;
                Scale = previous?.Scale ?? body.localScale;
            }

            public void Restore()
            {
                if (!Body) return;
                Body.localPosition = Position;
                Body.localRotation = Rotation;
                Body.localScale = Scale;
            }
        }

        internal bool OwnsNodeAnimationPose(BattlePreviewActor actor)
        {
            var renderer = actor ? actor.PresentationRenderer : null;
            return renderer && nodeActorBindings.TryGetValue(renderer.transform, out var binding) && binding.ReleaseReaction != null;
        }

        // actor 为 BattlePreviewActor 施法者。返回 void，画外结束的动作不再带着末姿混回画内。
        private void StartLayoutIdle(BattlePreviewActor actor)
        {
            if (!actor) return;
            // 冲出画面后镜头停留在命中点。白幕收尾时远端的待机小人和影子要随阵位一起恢复。
            if (motion?.HoldFocus == true) cinematic.HideCasterUntilLayoutReset();
            if (BodyOutsideFrame(actor.PresentationRenderer)) actor.BlendBattleIdle(0f);
            else actor.PlayBattleIdle();
        }

        // body 为 Renderer 人物模型。返回 bool，仅当整个包围盒位于正交相机视口之外时才判定离场。
        private bool BodyOutsideFrame(Renderer body)
        {
            if (!body || !camera || !camera.orthographic) return false;
            Bounds bounds = body.bounds;
            var center = bounds.center - camera.transform.position;
            var extents = bounds.extents;
            // axis 为 Vector3 相机的横轴或纵轴，返回包围盒在该轴上的半长 float。
            float Radius(Vector3 axis) => Mathf.Abs(axis.x) * extents.x +
                Mathf.Abs(axis.y) * extents.y + Mathf.Abs(axis.z) * extents.z;
            return Mathf.Abs(Vector3.Dot(center, camera.transform.right)) > camera.orthographicSize * camera.aspect + Radius(camera.transform.right) ||
                Mathf.Abs(Vector3.Dot(center, camera.transform.up)) > camera.orthographicSize + Radius(camera.transform.up);
        }

        // layout 为 JObject 布局复原指令。返回 void，先释放独立骨骼走位，再判断最后一段 MOVE 是否需要回程。
        private void RestoreCasterLayout(JObject layout)
        {
            if (!caster) return;
            var renderer = caster.PresentationRenderer;
            if (renderer && nodeActorBindings.TryGetValue(renderer.transform, out var current))
                current.ReleaseOnLayoutReset?.Invoke();

            // 轨迹按时间及原图顺序排列。后续还有位移，或图中自带回到原位的轨迹时，保留其完整运动。
            var last = cache.Cues[(caster, currentPresentationId)].LastOrDefault(cue => Kind(cue.Node) == "MOVE");
            if (last.Node == null || last.At > time || ((int?)last.Node["location"] ?? 11) == 11 &&
                Number(last.Node, "x") == 0f && Number(last.Node, "y") == 0f) return;
            // 对已走完的场内平移，按布局时长与镜头一起退回。遮幕、画外停放和瞬移继续在切镜帧复位。
            float duration = Seconds(layout, "time");
            if (duration > 0f && last.Duration > 0f && last.At + last.Duration <= time && !motion.HasValue &&
                (int?)last.Node["location"] == 11 && (int?)last.Node["style"] == 1 &&
                !cinematic.CoversActors && BattlePreviewActor.IsBodyVisible(renderer) && !BodyOutsideFrame(renderer))
            {
                var from = caster.transform.localPosition;
                var ground = casterShadow ? home + ShadowInSlot - shadowHome : from;
                motion = (from, ground, home, time, duration, 0f, null, false);
                return;
            }
            // 苏林的最后一次瞬移和布局复原同一帧，必须等原图的同帧指令全部落地后再开放战场。
            if (last.At == time) Schedule(time, RestoreCasterPosition);
            else RestoreCasterPosition();
        }

        // 无参数，返回 void。只清理表现位移，人物及影子在同一帧归位，已由骨骼轨道归位的角色无需重复处理。
        private void RestoreCasterPosition()
        {
            if (!caster || !motion.HasValue && caster.transform.localPosition == home) return;
            motion = null;
            caster.transform.localPosition = home;
            if (casterShadow) ShadowInSlot = shadowHome;
        }

        private static string NodeAnimationSource(JObject node)
        {
            string source = (string)node["source"];
            if (string.IsNullOrWhiteSpace(source)) return null;
            if (!source.StartsWith("spani/", StringComparison.Ordinal)) source = "spani/" + source;
            return source.EndsWith(".scsp", StringComparison.Ordinal) ? source : source + ".scsp";
        }

        private float NodeAnimationDuration(JObject node)
        {
            string source = NodeAnimationSource(node);
            return source == null ? 0f : Metadata(source).Duration("animation");
        }

        private string NodeAnimationBone(JObject node, string source)
        {
            string selected = (string)node["bone"];
            if (!string.IsNullOrWhiteSpace(selected)) return selected;
            // The root→bone rigs used for target displacement also occur with an explicit "bone".
            // An omitted name is unambiguous only when that child owns the motion.
            var rig = Document(source);
            var tracks = rig?["animations"]?["animation"]?["bones"];
            if (!(rig?["bones"] is JArray bones) || bones.Count != 2 ||
                (string)bones[0]["name"] != "root" || (string)bones[1]["parent"] != "root" ||
                (string)bones[1]["name"] != "bone" || !(tracks?["bone"] is JObject child)) return null;

            bool Moves(JObject track) => track != null && track.Properties().SelectMany(property =>
                property.Value.Children<JObject>()).Any(key => (float?)key["time"] > 0f);
            // 根骨的单位姿态也会在末帧打点标记片长。只放行没有实际变换的根骨，保留歧义检查。
            bool Identity(JProperty channel) => channel.Value is JArray keys && keys.Children<JObject>().All(key =>
                channel.Name switch
                {
                    "translate" => Number(key, "x") == 0f && Number(key, "y") == 0f,
                    "rotate" => Number(key, "angle") == 0f,
                    "scale" => Number(key, "x", 1f) == 1f && Number(key, "y", 1f) == 1f,
                    _ => false
                });
            var rootTrack = tracks["root"] as JObject;
            return Moves(child) && (!Moves(rootTrack) || rootTrack.Properties().All(Identity)) ? "bone" : null;
        }

        private Vector3 VioletClosingOrigin(BattlePreviewActor[] targets)
        {
            // CAM 12 looks at the target, but the closing set has its own 1720 px offset.
            // At frame 20 the spark sits at (107,400) on the 960x540 source frame.
            var offset = new Vector3(-1720f * caster.FacingDirection, -360f, 0f);
            foreach (var target in targets)
                if (target) return target.transform.position + offset * (SourcePixel * Mathf.Abs(caster.transform.lossyScale.x));
            return caster.transform.parent.TransformPoint(home);
        }

        // 播放并跟踪节点动画。JObject node 为源节点，float at 是起始秒数，BattlePreviewActor[] recipients 为受影响角色。
        // 返回 void，姿势和受击动作由演出时间轴接管并释放。
        private void PlayNodeAnimation(JObject node, float at, BattlePreviewActor[] recipients)
        {
            // r4262 names node 76 "teamtarget" (Alencia) and "node_target" (Cerise).
            // Its transform acts on the target formation, including the gaps between bodies.
            bool targetFormation = (int?)node["target_node"] == 76;
            bool affectedActors = node["target_node"] == null || targetFormation;
            if (!affectedActors && (int?)node["target_node"] != 5)
            {
                WarnSource($"Unmapped NODE_ANI target_node {node["target_node"]}.");
                return;
            }

            if (affectedActors) cinematic.RevealLayoutTargets();

            string source = NodeAnimationSource(node);
            if (source == null || !assets.TryGetValue(source, out var asset) || !asset.document)
            {
                WarnSource($"Missing NODE_ANI skeleton or bone for node {node["guid"]} ({source}).");
                return;
            }
            string bone = NodeAnimationBone(node, source);
            if (string.IsNullOrEmpty(bone))
            {
                WarnSource($"Unresolved NODE_ANI bone for node {node["guid"]} ({source}).");
                return;
            }

            var actors = (affectedActors ? recipients : new[] { caster })
                .Where(actor => actor && (!affectedActors || actor != caster) && actor.PresentationRenderer).ToArray();
            if (actors.Length == 0) return;
            bool screenPivot = (bool?)node["screen_pivot"] ?? false;
            if (screenPivot && !camera)
            {
                WarnSource($"NODE_ANI {node["guid"]} needs a camera for its screen pivot.");
                return;
            }
            // These tracks displace bodies in the local units of their corresponding sea rigs.
            // The parasol at y=74.25 lands on the reflection only after the same actor fit.
            // 岩台与蓝焰也按角色的场景缩放播放，第一段起跳轨迹必须与它们使用相同的单位。
            float rigScale = source is "spani/bellona_a01_3_2eff_node.scsp" or "spani/bellona_a01_sk3_4eff_node.scsp"
                or "spani/ras_c_sk3_1eff_node.scsp" or "spani/tenebria_m_node.scsp"
                // 连踢和抛飞的受击轨迹与角色特效采用同一套模型坐标。
                or "spani/ken_skill_02_node.scsp" or "spani/surin_sk2_node.scsp"
                ? Mathf.Abs(caster.transform.lossyScale.x) : 1f;
            // 以施法者为镜头原点的双倍采样轨道。攻击者与目标均换算到布局使用的半幅单位。
            // 单独采样位移轨道时没有舞台布局，使用骨骼自身的单位和目标阵心。
            bool hasLayout = cache.Cues.TryGetValue((caster, currentPresentationId), out var layoutCues);
            bool rangedFormation = hasLayout && targetFormation && source is
                "spani/ceris_sk3_2eff_node_target.scsp" or "spani/iseria_m_sk3_3eff_node_target.scsp" or
                "spani/krau_m_sk3_2eff_node_target.scsp" or "spani/secrete_m_sk3_3eff_node_target.scsp" or
                "spani/secrete_m_sk3_2eff_node_target.scsp" or "spani/upine_a01_sk3_1_targetnode.scsp";
            bool modelTarget = hasLayout && source is "spani/luluka_m_3_2eff_node_target.scsp" or "spani/luluka_m_3_3eff_node_target.scsp";
            // 克劳乌冲撞末击 x≈3643，半幅换算后位于平移 1500 的镜头右侧。
            if (rangedFormation || modelTarget || source is "spani/luluka_m_3_3eff_node_self.scsp" or
                "spani/krau_skill_02_node.scsp" or "spani/celine_target_node_skill2.scsp" or
                "spani/spear_dark_c_sk3eff_node.scsp" or "spani/onehanded_fire_c_skill_3-3_node.scsp")
                rigScale = .5f;
            // 科尔布思的横移和击飞均按锤击特效使用的角色单位换算，阵型位置不能参与偏移。
            bool corvusStrike = currentPresentationId == "c_corvus_m_skill_03" && source == "spani/corvus_m_sk3_node.scsp";
            if (corvusStrike) rigScale = Mathf.Abs(caster.transform.lossyScale.x);
            bool raviStrike = currentPresentationId == "c_ravi_m_skill_03" && source == "spani/ravi_m_skill_03_node.scsp";
            bool raviTarget = screenPivot && affectedActors && source == "spani/ravi_m_skill_03_node2.scsp";
            if (raviStrike) rigScale = Mathf.Abs(caster.transform.lossyScale.x);
            bool dorisFlight = screenPivot && !affectedActors && source == "spani/magicbook_light_c_skill3_2_node.scsp";
            bool hasteImpact = screenPivot && affectedActors && source is
                "spani/haste_m_sk3_node3.scsp" or "spani/haste_m_sk3_node4.scsp";
            bool puppetShot = screenPivot && source is
                "spani/banshee_wind_c_sk03_02_self_node.scsp" or "spani/banshee_wind_c_sk03_02_target_node.scsp";
            if (screenPivot && !dorisFlight && !raviTarget && !hasteImpact && !puppetShot)
                diagnostics.Add($"{currentPresentationId}: NODE_ANI {node["guid"]} uses a reconstructed screen-center pivot.");

            ISkeletonPlayer sampler = skeletonFactory.Create(Skeleton(source, asset), root);
            if (!sampler.Animations.Any(clip => clip.Name == "animation" && clip.Duration > 0f))
            {
                sampler.Dispose();
                WarnSource($"NODE_ANI skeleton '{source}' has no playable animation clip.");
                return;
            }
            sampler.Play("animation", false);
            if (!sampler.TryGetBonePose(bone, out _))
            {
                sampler.Dispose();
                WarnSource($"NODE_ANI bone '{bone}' is absent in '{source}'.");
                return;
            }

            float facing = caster ? caster.FacingDirection : 1f;
            float until = time + sampler.Duration;
            if (hasteImpact)
            {
                // 牵引结束与爆炸接管之间有一段空白。保留末姿直到下一条轨道或回场，避免敌人短暂闪回阵位。
                foreach (var cue in cache.Cues[(caster, currentPresentationId)])
                {
                    if (cue.At <= at) continue;
                    if ((Kind(cue.Node) == "LAYOUT" && (int?)cue.Node["mode"] == 1) ||
                        (Kind(cue.Node) == "NODE_ANI" && NodeAnimationSource(cue.Node) == "spani/haste_m_sk3_node4.scsp"))
                    {
                        until = Mathf.Max(until, cue.At);
                        break;
                    }
                }
            }
            // The cut replaces MOVE 11. Start the walk at the spark on the caster's side.
            // Hold its final frame through the 33 ms gap until the white LAYOUT cover.
            bool violetWalk = !affectedActors && source == "spani/violetto_m_03-3_nodeani.scsp";
            Vector3 walkOrigin = violetWalk ? VioletClosingOrigin(recipients) : Vector3.zero;
            // The two Celine paths are paired. At CAM 61 the blade has moved 4600
            // rig units from -300 stage pixels to +2000. V16 38:34–38:37 shows
            // both actors in the chase, including the switch back to CAM 1.
            bool duel = source is "spani/baiken_skill_02_node_self.scsp" or "spani/baiken_skill_02_node_target.scsp" or
                "spani/sol_sk2eff_node_self.scsp" or "spani/sol_sk2eff_node.scsp";
            bool chase = duel || source is "spani/celine_self_skill3_2_node3.scsp" or "spani/celine_target_node_skill3_3.scsp";
            var actorHomes = chase ? actors.Select(actor => actor.transform.localPosition).ToArray() : null;
            var chaseOrigin = chase
                ? worldRoot.position + new Vector3((affectedActors ? 300f : -300f) * facing, -216f) * SourcePixel
                : Vector3.zero;
            bool trampleLaunch = source == "spani/alencia_sk2_1eff_node_target.scsp";
            bool trampleTarget = trampleLaunch || source == "spani/alencia_sk2_2eff_node_target.scsp";
            // 击飞和落地轨迹先于镜头结束。萝里娜在切镜时释放，践踏则随回场镜头平滑归队。
            float returnAt = float.PositiveInfinity, returnDuration = 0f;
            if (hasLayout && (trampleTarget && !trampleLaunch || source == "spani/spear_dark_c_sk3eff_node.scsp"))
            {
                foreach (var cue in layoutCues)
                {
                    if (cue.At < until - .001f || Kind(cue.Node) != "LAYOUT" || (int?)cue.Node["mode"] != 1) continue;
                    // 践踏的落地位移先于镜头约 0.1 秒结束。保留一帧落地姿态后让开施法者，仍随镜头一起到位。
                    returnAt = trampleTarget ? Mathf.Min(cue.At, until + 1f / 60f) : cue.At;
                    until = cue.At + Seconds(cue.Node, "time");
                    returnDuration = until - returnAt;
                    break;
                }
            }
            bool elpheltThrow = source is "spani/elphelt_node_sk2_target.scsp" or "spani/elphelt_node_sk2_target_fin.scsp";
            bool elpheltFlowers = source == "spani/elphelt_node_sk3_target.scsp";
            bool alenciaLaunch = source == "spani/alencia_sk3_1eff_node_target.scsp";
            bool alenciaFormation = hasLayout && targetFormation &&
                (alenciaLaunch || source == "spani/alencia_sk3_2eff_node_target.scsp");
            bool holdPose = violetWalk || trampleLaunch || ((bool?)node["disable_restore"] ?? false);
            Vector2 offset = new Vector2(Number(node, "offset_x"), Number(node, "offset_y")) * SourcePixel;
            // 受击者从右侧画布外移至爆心。末帧横轴 -1978.3 加节点偏移 -430 接近 -2400，
            // 这里把画布原点还原到与爆炸一致的底线，保留骨骼本身的击飞弧线和镜像方向。
            if (raviTarget) offset.x += 2400f * SourcePixel;
            bool released = false;
            var bindings = new NodeActorBinding[actors.Length];
            // Both rigs use a root at the bottom of the moon shot. The node holds its
            // displacement through the cutin, until the stage resets its layout.
            if (screenPivot && !affectedActors && source == "spani/haste_m_sk3_node1.scsp")
                offset += MoonShotOrigin * SourcePixel;
            float sezApproach = 0f, sezContactAt = 0f;
            if (currentPresentationId == "c_sez_gaien_skill_03" && source == "spani/sez_gaien_sk3eff_node.scsp")
            {
                // The approach ends at x = -838.6 in the rig. Place that contact
                // over the attacked slot before the vertical launch, not behind Sez.
                var contact = Document(source)?["animations"]?["animation"]?["bones"]?[bone]?["translate"]
                    ?.Children<JObject>().LastOrDefault(key => key["x"] != null);
                if (contact != null)
                {
                    sezApproach = -Number(contact, "x") * asset.scale;
                    sezContactAt = Number(contact, "time");
                }
            }
            var contactTrack = source == "spani/kylon_sk3eff_node.scsp"
                ? Document(source)?["animations"]?["animation"]?["bones"]?[bone]?["translate"]?.Last as JObject : null;
            var contactEnd = contactTrack == null ? Vector2.zero :
                new Vector2(Number(contactTrack, "x"), Number(contactTrack, "y")) * asset.scale;
            var formation = new Vector3[actors.Length];
            Vector3 center = actors.Aggregate(Vector3.zero, (sum, actor) => sum + actor.transform.position) / actors.Length;
            float alenciaGap = 0f;
            if (rangedFormation || modelTarget || alenciaFormation || hasLayout && duel && affectedActors)
            {
                // 跟拍镜头以施法者为原点，目标阵心位于半幅加布局横移量。璐璐卡交汇时 -2475/2 + 640 - 35 ≈ -1262/2。
                float away = 0f;
                foreach (var cue in layoutCues)
                {
                    if (cue.At > at) break;
                    if (Kind(cue.Node) == "LAYOUT") away = Number(cue.Node, "away_x");
                }
                float gap = (640f + away) * SourcePixel;
                if (alenciaFormation) alenciaGap = away * SourcePixel;
                else if (duel) chaseOrigin = caster.transform.parent.TransformPoint(home) + Vector3.right * (gap * facing);
                else offset.x += (caster.transform.position.x - center.x) * facing + gap;
            }
            else if (duel && !affectedActors) chaseOrigin = caster.transform.parent.TransformPoint(home);
            for (int index = 0; index < actors.Length; index++)
            {
                var body = actors[index].PresentationRenderer.transform;
                nodeActorBindings.TryGetValue(body, out var previous);
                previous?.ReleaseReaction?.Invoke();
                var binding = new NodeActorBinding(body, previous);
                // A held caster pose belongs to this layout for both world and screen pivots.
                // Release before the cut back to formation, while the frame is still covered.
                if (!affectedActors && holdPose) binding.ReleaseOnLayoutReset = Release;
                bindings[index] = binding;
                nodeActorBindings[body] = binding;
                if (affectedActors && node["timeline"] is JArray frames)
                    ScheduleReactionTracks(actors[index], binding, frames);
                formation[index] = actors[index].transform.position - center;
            }
            UpdatePose(0f);
            if (chase)
            {
                advanceChase += UpdatePose;
                TrackVisual((until, _ => { }, Release, false));
            }
            else TrackVisual((holdPose ? float.PositiveInfinity : until, UpdatePose, Release, false));

            // BattlePreviewActor actor 为受击者，NodeActorBinding binding 管理动作所有权，JArray frames 为源反应关键帧。
            // 返回 void，按实际可用动作的时长调度播放和释放。
            void ScheduleReactionTracks(BattlePreviewActor actor, NodeActorBinding binding, JArray frames)
            {
                foreach (string entry in frames.Values<string>())
                {
                    string[] fields = entry?.Split(',');
                    if (fields?.Length != 3 || !TryScalar(fields[0], out float delay) || delay < 0f)
                    {
                        WarnSource($"Unmapped NODE_ANI timeline entry '{entry}'.");
                        continue;
                    }
                    string clip = fields[1];
                    if (clip == "attacked_damage" && !actor.HasBattleAnimation(clip) && actor.HasBattleAnimation("attacked"))
                    {
                        diagnostics.Add($"{currentPresentationId}: NODE_ANI reaction '{clip}' uses 'attacked' on '{actor.name}'.");
                        clip = "attacked";
                    }
                    float duration = actor.GetBattleAnimationDuration(clip);
                    bool firstPass = fields[2] == "0" && duration > 0f;
                    if (fields[2] != "1" && !(fields[2] == "0" && duration == 0f) && !firstPass)
                    {
                        WarnSource($"Unmapped NODE_ANI timeline entry '{entry}'.");
                        continue;
                    }
                    Schedule(at + delay / 1000f, () =>
                    {
                        if (!Owns(binding) || actor.IsDefeatPoseActive) return;
                        var previous = binding.ReleaseReaction;
                        binding.ReleaseReaction = actor.HoldSourceReaction(clip);
                        binding.IndependentReaction = false;
                        previous?.Invoke();
                        if (binding.ReleaseReaction == null)
                            WarnSource($"NODE_ANI reaction '{clip}' is absent on '{actor.name}'.");
                        else if (firstPass)
                        {
                            // Flag 0 plays the authored clip once, whether it is flying, attacked or knock_down.
                            var releasePose = binding.ReleaseReaction;
                            object reactionOwner = actor.SourceReactionOwner;
                            actor.BeginPresentationControl();
                            bool playing = true;
                            Action release = null;
                            release = () =>
                            {
                                if (!playing) return;
                                playing = false;
                                if (actor)
                                {
                                    actor.EndPresentationControl();
                                    releasePose();
                                }
                                if (binding.ReleaseReaction != release) return;
                                binding.IndependentReaction = false;
                                binding.ReleaseReaction = null;
                            };
                            binding.ReleaseReaction = release;
                            binding.IndependentReaction = true;
                            // Matrix ownership ends with the displacement rig. A target clip keeps its
                            // own finite clock, but cancellation of this presentation still releases it.
                            TrackVisual((time + duration, delta =>
                            {
                                if (!playing) return;
                                if (!actor || actor.IsDefeatPoseActive || actor.SourceReactionOwner != reactionOwner)
                                {
                                    release();
                                    return;
                                }
                                actor.AdvancePresentation(delta);
                            }, release, true));
                        }
                    });
                }
            }

            // delta 为 float 源时间轴本帧推进的秒数。返回 void，采样骨骼，同步人物位置、朝向和跟拍镜头。
            void UpdatePose(float delta)
            {
                if (released) return;
                if (sampler.Time < sampler.Duration) sampler.Tick(Mathf.Min(delta, sampler.Duration - sampler.Time));
                if (!sampler.TryGetBoneSkeletonPosition(bone, out var position) || !sampler.TryGetBonePose(bone, out var pose)) return;
                // 铃儿在跑动时越过敌方约 200 像素。负向离场及纵向下潜保持原轨迹，避免特写结束后露出待机。
                if (source == "spani/ring_m_skill3-1_node_self.scsp" && position.x > 0f && recipients.Length > 0 && recipients[0])
                {
                    float stride = Mathf.Abs(recipients[0].transform.position.x - caster.transform.position.x);
                    position.x *= stride / (1280f * SourcePixel);
                }
                // 父骨 bone2 的 -1139 是布景横移，受击者与弹道共用子骨的局部横坐标。
                if (elpheltThrow) position.x = pose.LocalPosition.x;
                // 赛兹追击前只抵消已经走过的负向位移，避免第一击前把受击者推到画外。
                if (sezApproach > 0f)
                    position.x += sampler.Time < sezContactAt ? Mathf.Clamp(-position.x, 0f, sezApproach) : sezApproach;
                var translation = new Vector3((position.x * rigScale + offset.x) * facing, position.y * rigScale + offset.y, 0f);
                var rotation = Quaternion.Euler(0f, 0f, pose.LocalRotation * facing);
                var scale = new Vector3(pose.LocalScale.x, pose.LocalScale.y, 1f);
                // The field model already carries its unit scale. Convert the flight path only.
                // 制偶师双轨同为屏幕坐标，纵向基准 216 与动作位移一并从双倍采样换算。
                if (puppetShot) translation *= .5f;
                else if (dorisFlight || raviTarget)
                    translation = translation * Stage720Scale + (Vector3)(Stage720Origin * SourcePixel);
                else if (hasteImpact)
                {
                    // 爆炸中心 450.97 减去脚点 93.4，再除以节点缩放。代入牵引末段 267.82 加 0.75 倍中心高度，
                    // 得到 469.31，与交汇点 470.33 仅差约一个源像素。两段共用同一月亮画布。
                    const float centerHeight = (450.97f - 93.4f) / 1.331f;
                    var impactCenter = MoonShotOrigin + Vector2.up * (centerHeight * scale.y);
                    translation = (translation + (Vector3)(impactCenter * SourcePixel)) * Stage720Scale;
                }
                for (int index = 0; index < bindings.Length; index++)
                {
                    var binding = bindings[index];
                    if (!Owns(binding)) continue;
                    if (chase)
                    {
                        // Move the visual root, leaving the formation slot untouched. CAM 1,
                        // model effects and hits all sample this same moving anchor.
                        var next = chaseOrigin + translation * .5f;
                        if (duel && !affectedActors) cinematic.MoveDuelPanOrigin(next - actors[index].transform.position);
                        actors[index].transform.position = next;
                        continue;
                    }
                    if (violetWalk)
                    {
                        // Move the visual actor root so its model-timeline highlight, reflection
                        // and ground shadow follow the same walk as the body.
                        var actor = caster.transform;
                        actor.position = walkOrigin + translation * Mathf.Abs(actor.lossyScale.x);
                        if (casterShadow) ShadowInSlot = shadowHome + actor.localPosition - home;
                        continue;
                    }
                    var parent = binding.Body.parent;
                    Vector3 origin = parent.TransformPoint(binding.Position);
                    // 1280 的入场原点加骨骼位移 -897，落在 4.10 秒 flash_ground 的 x=383.17。
                    // 用原位移曲线混合真实站位与演出原点，起手、归位时不让敌人瞬移。
                    if (corvusStrike)
                    {
                        float approach = -position.x / (897f * SourcePixel);
                        var stageOrigin = caster.transform.position + Vector3.right * (1280f * SourcePixel * rigScale * facing);
                        origin = Vector3.Lerp(origin, stageOrigin, approach);
                    }
                    // Both Trample paths use one distant target origin. The second rig
                    // holds x = -2207 px at the impact. Align that key with the caster's
                    // slot on both sides and leave the actual formation untouched.
                    if (trampleTarget)
                        origin.x = caster.transform.position.x + 2207f * SourcePixel * facing;
                    if (alenciaFormation)
                    {
                        // 首轨横移从零阶跃到 -2089，切换到第二段共用的远景原点，两段使用同一个目标阵心。
                        float gap = alenciaLaunch && Mathf.Approximately(position.x, 0f)
                            ? alenciaGap : 2f * (640f * SourcePixel + alenciaGap);
                        origin.x += caster.transform.position.x + gap * facing - center.x;
                    }
                    Vector3 relative = formation[index];
                    Vector3 transformed = targetFormation ? rotation * Vector3.Scale(relative, scale) : relative;
                    binding.Body.position = screenPivot
                        ? cinematic.SourceScreenPoint(origin, translation + transformed)
                        : origin + translation + (transformed - relative);
                    binding.Body.localRotation = binding.Rotation * rotation;
                    binding.Body.localScale = Vector3.Scale(binding.Scale, scale) *
                        (screenPivot ? cinematic.SourceScreenScale : 1f);
                    if (elpheltFlowers && camera && camera.orthographic && translation.y < 0f)
                    {
                        // 花海前景覆盖视口下部。放大时仅补偿被花丛遮挡的矮目标，保留正常角色的下沉和横移。
                        const float clearHeight = .395f;
                        Vector3 up = camera.transform.up;
                        float lift = Vector3.Dot(camera.transform.position - actors[index].Bounds.center, up) -
                            (1f - clearHeight * 2f) * camera.orthographicSize;
                        if (lift > 0f)
                            binding.Body.position += up * (lift * Mathf.SmoothStep(0f, 1f, (scale.y - 1f) / .15f));
                    }
                    if (time > returnAt && returnDuration > 0f)
                    {
                        float t = Mathf.SmoothStep(0f, 1f, (time - returnAt) / returnDuration);
                        binding.Body.localPosition = Vector3.Lerp(binding.Body.localPosition, binding.Position, t);
                        binding.Body.localScale = Vector3.Lerp(binding.Body.localScale, binding.Scale, t);
                        binding.Body.localRotation = Quaternion.Slerp(binding.Body.localRotation, binding.Rotation, t);
                    }
                    if (hasteImpact)
                    {
                        // 以实际渲染中心对齐，避免同一组脚点对矮小怪物和英雄产生不同偏差。保留原有深度、旋转和大小。
                        var deltaToCenter = binding.Body.position - actors[index].Bounds.center;
                        binding.Body.position += new Vector3(deltaToCenter.x, deltaToCenter.y, 0f);
                    }
                    if (contactTrack != null && graspStage && sampler.Time >= graspCut &&
                        actors[index].TryGetPresentationAnchor("target", out var torso))
                    {
                        Vector2 localContact = graspPoint + position - contactEnd;
                        Vector3 deltaToContact = graspStage.TransformPoint(localContact) - torso;
                        binding.Body.position += new Vector3(deltaToContact.x, deltaToContact.y, 0f);
                    }
                }
            }

            bool Owns(NodeActorBinding binding) => binding.Body &&
                nodeActorBindings.TryGetValue(binding.Body, out var current) && ReferenceEquals(current, binding);

            void Release()
            {
                if (released) return;
                released = true;
                if (chase) advanceChase -= UpdatePose;
                sampler.Dispose();
                for (int index = 0; index < bindings.Length; index++)
                {
                    var binding = bindings[index];
                    // A later cue inherits the original pose. An older cue may release its sampler,
                    // but must never reset the body owned by that replacement.
                    if (nodeActorBindings.TryGetValue(binding.Body, out var current) && ReferenceEquals(current, binding))
                    {
                        nodeActorBindings.Remove(binding.Body);
                        binding.Restore();
                        if (chase && actors[index]) actors[index].transform.localPosition = actorHomes[index];
                        if (violetWalk && caster)
                        {
                            caster.transform.localPosition = home;
                            if (casterShadow) ShadowInSlot = shadowHome;
                        }
                        if (!binding.IndependentReaction) binding.ReleaseReaction?.Invoke();
                    }
                }
            }
        }
    }
}
