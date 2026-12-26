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

        private void RestoreCasterLayout()
        {
            // The army's final dash ends inside the enemy formation. Return both visual
            // transforms during the white LAYOUT cover, before the closing shards drain.
            // 风云苏林的突进停在敌阵。仅在收尾黑场的布局重置时同步归位，避免落叶散去后再次跳回。
            if (caster && currentPresentationId is "c_charles_skill_03" or "c_surin_m_skill_03")
            {
                motion = null;
                caster.transform.localPosition = home;
                if (casterShadow) ShadowInSlot = shadowHome;
            }
            var renderer = caster ? caster.PresentationRenderer : null;
            if (renderer && nodeActorBindings.TryGetValue(renderer.transform, out var current))
                current.ReleaseOnLayoutReset?.Invoke();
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
            return Moves(child) && !Moves(tracks["root"] as JObject) ? "bone" : null;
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
                ? Mathf.Abs(caster.transform.lossyScale.x) : 1f;
            // 科尔布思的横移和击飞均按锤击特效使用的角色单位换算，阵型位置不能参与偏移。
            bool corvusStrike = currentPresentationId == "c_corvus_m_skill_03" && source == "spani/corvus_m_sk3_node.scsp";
            if (corvusStrike) rigScale = Mathf.Abs(caster.transform.lossyScale.x);
            bool raviStrike = currentPresentationId == "c_ravi_m_skill_03" && source == "spani/ravi_m_skill_03_node.scsp";
            bool raviTarget = screenPivot && affectedActors && source == "spani/ravi_m_skill_03_node2.scsp";
            if (raviStrike) rigScale = Mathf.Abs(caster.transform.lossyScale.x);
            bool dorisFlight = screenPivot && !affectedActors && source == "spani/magicbook_light_c_skill3_2_node.scsp";
            if (screenPivot && !dorisFlight && !raviTarget)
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
            // The cut replaces MOVE 11. Start the walk at the spark on the caster's side.
            // Hold its final frame through the 33 ms gap until the white LAYOUT cover.
            bool violetWalk = !affectedActors && source == "spani/violetto_m_03-3_nodeani.scsp";
            Vector3 walkOrigin = violetWalk ? VioletClosingOrigin(recipients) : Vector3.zero;
            // The two Celine paths are paired. At CAM 61 the blade has moved 4600
            // rig units from -300 stage pixels to +2000. V16 38:34–38:37 shows
            // both actors in the chase, including the switch back to CAM 1.
            bool chase = source is "spani/celine_self_skill3_2_node3.scsp" or "spani/celine_target_node_skill3_3.scsp";
            var actorHomes = chase ? actors.Select(actor => actor.transform.localPosition).ToArray() : null;
            var chaseOrigin = chase
                ? worldRoot.position + new Vector3((affectedActors ? 300f : -300f) * facing, -216f) * SourcePixel
                : Vector3.zero;
            bool trampleLaunch = source == "spani/alencia_sk2_1eff_node_target.scsp";
            bool trampleTarget = trampleLaunch || source == "spani/alencia_sk2_2eff_node_target.scsp";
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
            if (currentPresentationId == "c_sez_gaien_skill_03" && source == "spani/sez_gaien_sk3eff_node.scsp")
            {
                // The approach ends at x = -838.6 in the rig. Place that contact
                // over the attacked slot before the vertical launch, not behind Sez.
                var contact = Document(source)?["animations"]?["animation"]?["bones"]?[bone]?["translate"]
                    ?.Children<JObject>().LastOrDefault(key => key["x"] != null);
                if (contact != null) offset.x -= Number(contact, "x") * asset.scale;
            }
            var contactTrack = source == "spani/kylon_sk3eff_node.scsp"
                ? Document(source)?["animations"]?["animation"]?["bones"]?[bone]?["translate"]?.Last as JObject : null;
            var contactEnd = contactTrack == null ? Vector2.zero :
                new Vector2(Number(contactTrack, "x"), Number(contactTrack, "y")) * asset.scale;
            var formation = new Vector3[actors.Length];
            Vector3 center = actors.Aggregate(Vector3.zero, (sum, actor) => sum + actor.transform.position) / actors.Length;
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

            void UpdatePose(float delta)
            {
                if (released) return;
                if (sampler.Time < sampler.Duration) sampler.Tick(Mathf.Min(delta, sampler.Duration - sampler.Time));
                if (!sampler.TryGetBoneSkeletonPosition(bone, out var position) || !sampler.TryGetBonePose(bone, out var pose)) return;
                var translation = new Vector3((position.x * rigScale + offset.x) * facing, position.y * rigScale + offset.y, 0f);
                var rotation = Quaternion.Euler(0f, 0f, pose.LocalRotation * facing);
                var scale = new Vector3(pose.LocalScale.x, pose.LocalScale.y, 1f);
                // The field model already carries its unit scale. Convert the flight path only.
                if (dorisFlight || raviTarget)
                    translation = translation * Stage720Scale + (Vector3)(Stage720Origin * SourcePixel);
                for (int index = 0; index < bindings.Length; index++)
                {
                    var binding = bindings[index];
                    if (!Owns(binding)) continue;
                    if (chase)
                    {
                        // Move the visual root, leaving the formation slot untouched. CAM 1,
                        // model effects and hits all sample this same moving anchor.
                        actors[index].transform.position = chaseOrigin + translation * .5f;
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
                    Vector3 relative = formation[index];
                    Vector3 transformed = targetFormation ? rotation * Vector3.Scale(relative, scale) : relative;
                    binding.Body.position = screenPivot
                        ? cinematic.SourceScreenPoint(origin, translation + transformed)
                        : origin + translation + (transformed - relative);
                    binding.Body.localRotation = binding.Rotation * rotation;
                    binding.Body.localScale = Vector3.Scale(binding.Scale, scale) *
                        (screenPivot ? cinematic.SourceScreenScale : 1f);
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
