using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed partial class HeroInventoryBinder
    {
        // Borrow the existing global_glow and scan_glow regions from hero_enchant_circle.
        // UVs are relative to the authored atlas, independent of device texture scaling.
        static readonly Rect GlowUv = new Rect(613f/1396, 444f/999, 76f/1396, 76f/999);
        static readonly Rect RingUv = new Rect(1090f/1396, 387f/999, 304f/1396, 304f/999);

        sealed class PenguinLight
        {
            readonly RawImage halo, ring, core;
            public float Strength;

            public PenguinLight(RectTransform face, Texture texture, Material additive)
            {
                RawImage Layer(string name, Rect uv, float size)
                {
                    var node = new GameObject(NodeLabel.Format(name), typeof(RectTransform), typeof(RawImage));
                    node.layer = face.gameObject.layer;
                    var image = node.GetComponent<RawImage>();
                    var rect = image.rectTransform;
                    rect.SetParent(face, false);
                    rect.anchorMin = Vector2.one * ((1f - size) * .5f);
                    rect.anchorMax = Vector2.one * ((1f + size) * .5f);
                    rect.sizeDelta = rect.anchoredPosition = Vector2.zero;
                    image.texture = texture;
                    image.uvRect = uv;
                    image.material = additive;
                    image.raycastTarget = false;
                    return image;
                }

                halo = Layer("Penguin halo", GlowUv, 3.8f);
                ring = Layer("Penguin ring", RingUv, 1.48f);
                core = Layer("Penguin core", GlowUv, 2.62f);
            }

            public void Show(float crest, float tail)
            {
                halo.color = new Color(.31f, .52f, 1f, tail * Strength);
                ring.color = new Color(.56f, 1f, 1f, tail * Strength);
                core.color = new Color(1f, 1f, 1f, crest * Strength);
                halo.enabled = ring.enabled = core.enabled = true;
            }

            public void Hide()
            {
                if (halo) halo.enabled = ring.enabled = core.enabled = false;
            }

            public void Destroy()
            {
                if (halo) Object.Destroy(halo.gameObject);
                if (ring) Object.Destroy(ring.gameObject);
                if (core) Object.Destroy(core.gameObject);
            }
        }

        PenguinLight[] penguinLights;
        double? penguinStart;

        void PulsePenguins()
        {
            if (section != "level" || !growth || !growthCircle?.page || ingredients.Count == 0) return;
            if (penguinLights == null)
            {
                var blend = G<MerurinClaimEffect>("skillLight").material;
                penguinLights = new PenguinLight[3];
                for (int i = 0; i < penguinLights.Length; i++)
                {
                    var frame = G<BindingMap>("chosenFace" + i).Require<Image>("frame");
                    penguinLights[i] = new PenguinLight(frame.rectTransform, growthCircle.page, blend);
                }
                screen.Add(() =>
                {
                    StopPenguinLights();
                    foreach (var light in penguinLights) light.Destroy();
                    penguinLights = null;
                });
            }
            for (int i = 0; i < penguinLights.Length; i++)
                penguinLights[i].Strength = G<GameButton>("remove" + i).interactable ? 1f : .43f;
            penguinStart = Time.unscaledTimeAsDouble;
            TickPenguinLights();
        }

        void TickPenguinLights()
        {
            if (!penguinStart.HasValue) return;
            float time = (float)(Time.unscaledTimeAsDouble - penguinStart.Value);
            if (time >= 1f || section != "level" || ingredients.Count == 0)
            {
                StopPenguinLights();
                return;
            }
            // Auto-fill at 139.5 s holds a white centre for ~.3 s, then the cyan rim fades last.
            float crest = Mathf.SmoothStep(1, 0, Mathf.InverseLerp(.29f, .76f, time));
            float tail = Mathf.SmoothStep(1, 0, Mathf.InverseLerp(.37f, 1f, time));
            foreach (var light in penguinLights) light.Show(crest, tail);
        }

        void StopPenguinLights()
        {
            if (!penguinStart.HasValue) return;
            penguinStart = null;
            foreach (var light in penguinLights) light.Hide();
        }
    }
}
