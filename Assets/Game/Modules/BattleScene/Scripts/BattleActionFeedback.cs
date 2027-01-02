using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // Generic action acknowledgements live outside skill stages and their successor handoffs.
    internal sealed class BattleActionFeedback : IDisposable
    {
        private readonly BattleFeedbackCueTracker cues = new BattleFeedbackCueTracker();
        private readonly BattleNativeFeedbackEffect.Library library;
        private readonly AudioSource chainSound;
        private readonly UiAudioPlayback.OneShots chainCues = new UiAudioPlayback.OneShots(AudioBus.Battle);
        private readonly Dictionary<(BattlePreviewActor Actor, string Source, string Bone), BattleNativeFeedbackEffect> effects =
            new Dictionary<(BattlePreviewActor, string, string), BattleNativeFeedbackEffect>();
        private bool disposed;
        private BattleNativeFeedbackEffect extraTurn;
        internal bool PlayingExtraTurn => extraTurn?.Active == true;

        internal BattleActionFeedback(BattleSkillPresentationAsset[] assets, Transform soundHost, AudioClip chainFlash)
        {
            library = new BattleNativeFeedbackEffect.Library(assets);
            if (chainFlash && soundHost)
            {
                chainSound = soundHost.gameObject.AddComponent<AudioSource>();
                chainSound.playOnAwake = false;
                chainSound.clip = chainFlash;
            }
        }

        internal bool PresentAction(BattleFlowEvent item, BattlePreviewActor actor)
        {
            if (disposed || item == null || item.Kind != BattleFlowEventKind.Action) return false;
            if (!cues.TryTake(item.Sequence, item.Kind, item.Origin, item.UseSoulBurn, out var cue, out bool burn)) return false;
            Show(BattleFeedbackCueTracker.SourceFor(cue), actor);
            return burn;
        }

        // item 为 BattleFlowEvent 权威授权，actor 为 BattlePreviewActor 受益人。返回 void，金环只播放一次。
        internal void PresentExtraTurn(BattleFlowEvent item, BattlePreviewActor actor)
        {
            if (disposed || item == null || item.Kind != BattleFlowEventKind.ExtraTurnGranted) return;
            if (cues.TryTake(item.Sequence, item.Kind, item.Origin, false, out var cue, out _))
                extraTurn = Show(BattleFeedbackCueTracker.SourceFor(cue), actor, "target");
        }

        internal void PresentHealing(BattleFlowEvent item, BattlePreviewActor recipient)
        {
            if (!disposed && recipient && item?.Kind == BattleFlowEventKind.Healing && item.CalculatedHealing > 0 && cues.TryMark(item.Sequence))
                Show(BattleNativeFeedbackEffect.HealingSource, recipient, "target");
        }

        internal void PresentDispel(BattleFlowEvent item, BattlePreviewActor recipient, bool buff)
        {
            if (disposed || !recipient || item?.Kind != BattleFlowEventKind.StatusRemoved ||
                !item.StatusKind.HasValue || !cues.TryMark(item.Sequence)) return;
            Show(buff ? BattleNativeFeedbackEffect.DispelSource : BattleNativeFeedbackEffect.CleanseSource, recipient, "target");
        }

        internal void PresentStatusGain(BattleFlowEvent item, BattlePreviewActor recipient)
        {
            if (disposed || !recipient || item?.Kind != BattleFlowEventKind.StatusApplied || item.Status == null) return;
            var (source, bone) = StatusCue(item.Status.Kind);
            if (source != null && cues.TryMark(item.Sequence)) Show(source, recipient, bone);
        }

        // cs_player.cs_effect and cs_eff_bone describe the gain animation separately from the HUD icon.
        private static (string Source, string Bone) StatusCue(BattleStatusKind kind) => kind switch
            {
                BattleStatusKind.HitChanceUp => ("stse_accuracy_up", "top"),
                BattleStatusKind.Fear => ("stse_fear", "top"),
                BattleStatusKind.Seal => ("stse_dizzy", "top"),
                BattleStatusKind.AttackUp or BattleStatusKind.GreaterAttackUp or BattleStatusKind.Torrent
                    or BattleStatusKind.Vigor or BattleStatusKind.Rage or BattleStatusKind.CriticalDamageUp => ("stse_attackpower_up", "top"),
                BattleStatusKind.DefenseUp or BattleStatusKind.CriticalResistanceUp or BattleStatusKind.EffectivenessUp
                    or BattleStatusKind.EffectResistanceUp or BattleStatusKind.SkillNullifier or BattleStatusKind.Escort
                    or BattleStatusKind.PenetrationResistanceUp or BattleStatusKind.MagicBarrier or BattleStatusKind.Indomitable => ("stse_defense_up", "top"),
                BattleStatusKind.Curse => ("stse_bleed", "target"),
                BattleStatusKind.SpeedUp or BattleStatusKind.GreaterSpeedUp => ("stse_speed_up", "top"),
                BattleStatusKind.Immunity => ("stse_immune_weak", "top"),
                BattleStatusKind.Counter => ("stse_counter", "top"),
                BattleStatusKind.EvasionUp => ("stse_evade", "top"),
                BattleStatusKind.Immortality => ("stse_immortality", "top"),
                BattleStatusKind.ReviveBuff => ("stse_revive", "top"),
                BattleStatusKind.Reflect => ("stse_defense_reflect", "top"),
                BattleStatusKind.CriticalChanceUp => ("stse_critup", "shadow"),
                BattleStatusKind.ContinuousHealing => (BattleNativeFeedbackEffect.HealingSource, "target"),
                _ => (null, null)
            };

        // 前十帧只有苏醒增益的头顶羽翼，目标光层从第十一帧才有可见内容。
        private const float RevivalLightStart = 10f / 30f;
        private BattleNativeFeedbackEffect revival;
        internal float RevivalProgress => revival == null ? 1f :
            Mathf.InverseLerp(RevivalLightStart, revival.Duration, revival.Elapsed);

        // actor 为 BattlePreviewActor 复活目标。返回 float，表示金光层实际剩余的播放秒数。
        internal float BeginRevival(BattlePreviewActor actor)
        {
            revival = Show("stse_revive", actor, "target");
            if (revival == null) return 0f;
            revival.Tick(RevivalLightStart);
            return Mathf.Max(0f, revival.Duration - RevivalLightStart);
        }

        // actor 为 BattlePreviewActor 复活目标，seconds 为 float 战斗时间增量。返回 void，推进复活专用轨。
        internal void TickRevival(BattlePreviewActor actor, float seconds)
        {
            if (revival?.Active != true || !actor) return;
            Place(actor, revival, "target");
            revival.Tick(seconds);
        }

        internal void EndRevival()
        {
            revival?.Stop();
            revival = null;
        }

        // source 为 string 特效名，actor 为 BattlePreviewActor 持有者，bone 为可空 string 骨点。
        // 返回 BattleNativeFeedbackEffect，资源不可用时返回 null。
        private BattleNativeFeedbackEffect Show(string source, BattlePreviewActor actor, string bone = null)
        {
            if (source == null || !actor || disposed) return null;
            // P2 08:05.2 and 08:06.9 show the chain lightning at counter-action onset.
            // stse_counter is a buff-add icon, not this action cue. Dual/extra attack
            // retain the brief chain reuse pending their own video occurrence.
            if (!library.Contains(source) && !(source == BattleNativeFeedbackEffect.CleanseSource &&
                library.Contains(BattleNativeFeedbackEffect.DispelSource))) return null;
            var key = (actor, source, bone);
            if (!effects.TryGetValue(key, out var effect))
            {
                var renderer = actor.PresentationRenderer;
                // P2 counter rays span the battle viewport; the earlier .003
                // reduction produced only a 1.5-character-height ring.
                const float pixelScale = .01f;
                effect = new BattleNativeFeedbackEffect(library, source, actor.transform, pixelScale,
                    renderer ? renderer.sortingLayerID : 0, renderer ? renderer.sortingOrder + 5 : 60,
                    revival: source == "stse_revive" && bone == "target");
                effects.Add(key, effect);
            }
            effect.Play();
            if (source == "stse_chain" && chainSound) chainCues.Play(chainSound, chainSound.clip);
            Place(actor, effect, bone, source);
            return effect;
        }

        // delta 为 float 播放秒数。返回 void，使用本帧角色姿态更新所有在播提示。
        internal void Tick(float delta)
        {
            if (disposed) return;
            foreach (var pair in effects)
            {
                if (!pair.Value.Active || pair.Value == revival) continue;
                if (!pair.Key.Actor) { pair.Value.Stop(); continue; }
                Place(pair.Key.Actor, pair.Value, pair.Key.Bone, pair.Key.Source);
                pair.Value.Tick(delta);
            }
        }

        // actor 为 BattlePreviewActor 跟随目标，effect 为 BattleNativeFeedbackEffect 特效，bone、source 为可空 string 骨点与资源名。
        // 返回 void，按当前世界姿态定位，保留原生层级、镜像补偿和粒子相对位置。
        private static void Place(BattlePreviewActor actor, BattleNativeFeedbackEffect effect, string bone, string source = null)
        {
            var body = actor.PresentationRenderer;
            if (!body || !effect.Root) return;
            var center = bone != null && actor.TryGetPresentationAnchor(bone, out var anchor)
                ? anchor : actor.Bounds.center;
            var parentScale = effect.Root.transform.parent.lossyScale;
            var bodyScale = body.transform.lossyScale;
            effect.Root.transform.localScale = new Vector3(Mathf.Abs(bodyScale.x) / Mathf.Max(.000001f, Mathf.Abs(parentScale.x)),
                Mathf.Abs(bodyScale.y) / Mathf.Max(.000001f, Mathf.Abs(parentScale.y)), 1f);
            // 金环主层和粒子在 CFX 中同偏移 -100。用主层中心反推容器原点，不修改任何子层。
            var root = effect.Root.transform;
            root.position = source == BattleFeedbackCueTracker.SourceFor(BattleFeedbackCue.ExtraTurn)
                ? center - root.TransformVector(root.GetChild(0).localPosition) : center;
            effect.SetActorSorting(body);
            // Never queue stale flashes through a full cut-in; visual time still expires.
            effect.Root.SetActive(effect.Active && BattlePreviewActor.IsBodyVisible(body));
        }

        internal void Clear(ulong lastEventSequence = 0)
        {
            EndRevival();
            extraTurn = null;
            cues.Clear(lastEventSequence);
            chainCues.FadeOut();
            foreach (var effect in effects.Values) effect.Stop();
        }

        internal void SetPaused(bool paused) => chainCues.SetPaused(paused);

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            EndRevival();
            chainCues.FadeOut();
            if (chainSound) UnityEngine.Object.Destroy(chainSound);
            foreach (var effect in effects.Values) effect.Dispose();
            effects.Clear();
        }
    }
}
