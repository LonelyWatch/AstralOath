using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace AstralOath.Client.BattleScene
{
    internal sealed partial class BattleSkillPresentation
    {
        private static readonly int PresentationTintId = Shader.PropertyToID("_PresentationTint");

        // CFX RGB is independent of Spine slot/attachment tint and the alpha envelope.
        // Raw byte RGB is supplied to SetColor exactly once; Unity converts active color space.
        private Action PrimitiveTint(JObject part, MeshRenderer renderer)
        {
            Color initial = Color.white;
            bool declared = part["color"] != null;
            if (declared && !TryPrimitiveTintRgb(part["color"], out initial))
            {
                initial = Color.white;
                WarnSource("Unsupported CFX color on '" + (string)part["source"] + "': " + part["color"] + "; keeping the visible primitive without this tint.");
            }
            var steps = new List<(double At, Color Value)>();
            foreach (var action in (part["actions"] as JArray ?? new JArray()).OfType<JObject>())
            {
                if ((string)action["action"] != "Color") continue;
                bool fields = !action.Properties().Any(property => property.Name != "action" && property.Name != "delay" &&
                    property.Name != "interval" && property.Name != "from" && property.Name != "to");
                if (!fields || !TryPrimitiveTintTime(action["delay"], out double delay) ||
                    !TryPrimitiveTintTime(action["interval"], out double interval) || interval != 0 ||
                    !TryPrimitiveTintRgb(action["from"], out Color from) || !TryPrimitiveTintRgb(action["to"], out Color to) || !from.Equals(to))
                {
                    WarnSource("Unsupported CFX Color action on '" + (string)part["source"] + "': " +
                        action.ToString(Newtonsoft.Json.Formatting.None) + "; keeping the visible primitive and its current supported tint.");
                    continue;
                }
                float at = time + (float)delay;
                if (!float.IsFinite(at))
                {
                    WarnSource("Unsupported CFX Color action timestamp on '" + (string)part["source"] + "': " + action["delay"] + "; keeping its current supported tint.");
                    continue;
                }
                steps.Add((at, to));
            }
            if (!declared && steps.Count == 0) return null;
            var ordered = steps.OrderBy(step => step.At).ToArray(); // Stable for equal authored times; timestamps use the existing stage clock precision.
            var properties = new MaterialPropertyBlock();
            Action update = () =>
            {
                if (!renderer) return;
                Color value = initial;
                foreach (var step in ordered)
                {
                    if (step.At > time) break;
                    value = step.Value;
                }
                renderer.GetPropertyBlock(properties);
                properties.SetColor(PresentationTintId, value);
                renderer.SetPropertyBlock(properties);
            };
            update();
            return update;
        }
        private static bool TryPrimitiveTintRgb(JToken value, out Color color)
        {
            color = Color.white;
            if (value?.Type != JTokenType.String) return false;
            string[] components = ((string)value).Split(',');
            if (components.Length != 3) return false;
            var bytes = new int[3];
            for (int i = 0; i < bytes.Length; i++)
                if (!int.TryParse(components[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out bytes[i]) || bytes[i] < 0 || bytes[i] > 255)
                    return false;
            color = new Color(bytes[0] / 255f, bytes[1] / 255f, bytes[2] / 255f, 1);
            return true;
        }
        private static bool TryPrimitiveTintTime(JToken value, out double seconds)
        {
            seconds = 0;
            if (value == null || !double.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double milliseconds) ||
                double.IsNaN(milliseconds) || double.IsInfinity(milliseconds) || milliseconds < 0) return false;
            seconds = milliseconds / 1000d;
            return true;
        }
    }
}
