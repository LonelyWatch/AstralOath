using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    internal sealed partial class BattleSkillPresentation
    {
        private sealed class TargetLayer
        {
            internal string Id;
            internal Renderer[] Bodies;
            internal float Start, FadeSeconds, HoldSeconds, FadeOutSeconds, Opacity;
            internal float? ReleaseStart;
            internal float ReleaseOpacity;
        }

        private sealed class TargetBody
        {
            internal readonly List<TargetLayer> Layers = new List<TargetLayer>();
            internal bool WasHidden;
            internal float OriginalOpacity;
        }

        private static readonly int SkillBodyOpacity = Shader.PropertyToID("_SkillBodyOpacity");
        private readonly MaterialPropertyBlock skillBodyBlock = new MaterialPropertyBlock();
        private readonly List<TargetLayer> targetLayers = new List<TargetLayer>();
        // A dual-attack successor can start while the previous action still owns its recovery.
        private readonly Dictionary<Renderer, TargetBody> targetBodyHolds;

        // A colour with a zero fourth component alone can also be an additive tint.
        private bool IsBodyHide(JObject node, float at,
            (float At, JObject Node, float Duration, JObject[] Modulators)[] cues)
        {
            if (Number(node, "fadeIn") < 0f || Number(node, "fadeOut") < 0f) return false;
            int? target = (int?)node["blend_target"];
            // In these three solo shots the other actors are pure black against a
            // black background. Do not apply this to black tints on a lit battlefield.
            bool blackOnBlack = target == 55 && (string)node["color"] == "0,0,0,255" &&
                node["alpha_channel"] == null && currentPresentationId is
                    "c_aming_skill_03" or "c_acha_skill_03" or "c_lots_skill_03";
            if (!blackOnBlack && Number(node, "alpha_channel", 1f) != 0f) return false;
            if (target is not (null or 6 or 55 or 65 or 66)) return false;
            float duration = Number(node, "duration");
            string id = (string)node["id"];
            if (duration == -1f && string.IsNullOrEmpty(id)) return false;
            if (duration != -1f && duration <= 0f) return false;
            if (string.IsNullOrEmpty(id)) return true;

            // A later tint on the very same actor can replace a zero-alpha colour
            // (e.g. Violet's silhouette). Do not hold it invisible through the next tint.
            foreach (var cue in cues)
            {
                if (cue.At < at || cue.Node == node) continue;
                if (Kind(cue.Node) == "STOP" && (string)cue.Node["targetId"] == id)
                {
                    float release = Number(cue.Node, "time");
                    return release == 0f || release == Number(node, "fadeOut");
                }
                if (target == null && Kind(cue.Node) == "COLOR_BLEND" && cue.Node["blend_target"] == null &&
                    (string)cue.Node["id"] == id && Number(cue.Node, "alpha_channel", 1f) != 0f)
                    return false;
            }
            // Existing indefinite group masks can be owned until action disposal.
            return duration > 0f || target is 55 or 66 && Number(node, "fadeOut") == 0f;
        }

        private void HoldTargetLayer(JObject node, BattlePreviewActor primary, BattlePreviewActor[] recipients)
        {
            IEnumerable<BattlePreviewActor> affected = (int?)node["blend_target"] switch
            {
                null or 65 => new[] { caster },
                6 => new[] { primary },
                55 => participants.Where(actor => actor != caster),
                // Group fades remove the rest of the lineup. Schniel hides his own
                // model later with a separate cue, even though S2 cleanses the whole team.
                _ => recipients.Where(actor => actor != caster)
            };
            var renderers = new HashSet<Renderer>();
            foreach (var actor in affected)
            {
                if (!actor || !actor.PresentationRenderer) continue;
                renderers.Add(actor.PresentationRenderer);
                var shadow = actor.PresentationShadow;
                if (shadow && shadow.TryGetComponent<Renderer>(out var renderer)) renderers.Add(renderer);
            }
            // A STOP addresses a group, not a unique instance. Luluca has three brief
            // target flashes named cb1 inside a long caster hide also called cb1.
            var layer = new TargetLayer
            {
                Id = (string)node["id"],
                Bodies = renderers.ToArray(),
                Start = time,
                FadeSeconds = Seconds(node, "fadeIn"),
                HoldSeconds = Number(node, "duration") / 1000f,
                FadeOutSeconds = Seconds(node, "fadeOut")
            };
            layer.Opacity = layer.FadeSeconds > 0f ? 1f : 0f;
            targetLayers.Add(layer);
            foreach (var renderer in layer.Bodies)
            {
                if (!targetBodyHolds.TryGetValue(renderer, out var body))
                {
                    renderer.GetPropertyBlock(skillBodyBlock);
                    body = new TargetBody
                    {
                        WasHidden = renderer.forceRenderingOff,
                        OriginalOpacity = skillBodyBlock.HasFloat(SkillBodyOpacity) ? skillBodyBlock.GetFloat(SkillBodyOpacity) : 1f
                    };
                    targetBodyHolds.Add(renderer, body);
                }
                body.Layers.Add(layer);
                ApplyTargetLayers(renderer, body);
            }
            if (layer.HoldSeconds > 0f)
                Schedule(time + layer.HoldSeconds + layer.FadeOutSeconds, () => ReleaseTargetLayer(layer));
        }

        private void AdvanceTargetLayers()
        {
            foreach (var layer in targetLayers)
            {
                float elapsed = time - layer.Start;
                float opacity = layer.FadeSeconds > 0f ? 1f - Mathf.Clamp01(elapsed / layer.FadeSeconds) : 0f;
                if (layer.HoldSeconds > 0f && elapsed >= layer.HoldSeconds)
                    opacity = layer.FadeOutSeconds > 0f ? Mathf.Clamp01((elapsed - layer.HoldSeconds) / layer.FadeOutSeconds) : 1f;
                if (layer.ReleaseStart is float start)
                    opacity = Mathf.Lerp(layer.ReleaseOpacity, 1f, (time - start) / layer.FadeOutSeconds);
                if (opacity == layer.Opacity) continue;
                layer.Opacity = opacity;
                foreach (var renderer in layer.Bodies)
                    if (renderer) ApplyTargetLayers(renderer, targetBodyHolds[renderer]);
            }
        }

        private void StopTargetLayer(JObject stop)
        {
            string id = (string)stop["targetId"];
            if (string.IsNullOrEmpty(id)) return;
            float duration = Seconds(stop, "time");
            for (int i = targetLayers.Count - 1; i >= 0; --i)
            {
                var layer = targetLayers[i];
                if (layer.Id != id) continue;
                if (duration <= 0f) { ReleaseTargetLayer(layer); continue; }
                if (layer.ReleaseStart.HasValue) continue;
                layer.ReleaseStart = time;
                layer.ReleaseOpacity = layer.Opacity;
                layer.FadeOutSeconds = duration;
                Schedule(time + duration, () => ReleaseTargetLayer(layer));
            }
        }

        private void ApplyTargetLayers(Renderer renderer, TargetBody body)
        {
            float opacity = 1f;
            foreach (var layer in body.Layers) opacity = Mathf.Min(opacity, layer.Opacity);
            renderer.forceRenderingOff = body.WasHidden || opacity <= 0f;
            renderer.GetPropertyBlock(skillBodyBlock);
            skillBodyBlock.SetFloat(SkillBodyOpacity, body.OriginalOpacity * opacity);
            renderer.SetPropertyBlock(skillBodyBlock);
        }

        private void ReleaseTargetLayer(TargetLayer layer)
        {
            if (!targetLayers.Remove(layer)) return;
            foreach (var renderer in layer.Bodies)
            {
                var body = targetBodyHolds[renderer];
                body.Layers.Remove(layer);
                if (renderer) ApplyTargetLayers(renderer, body);
                if (body.Layers.Count == 0) targetBodyHolds.Remove(renderer);
            }
        }
    }
}
