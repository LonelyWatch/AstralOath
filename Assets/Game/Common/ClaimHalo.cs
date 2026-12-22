using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    // One masked Canvas mesh. The owner toggles this node with reward availability.
    [RequireComponent(typeof(CanvasRenderer)), AddComponentMenu("UI/Claim Halo")]
    public sealed class ClaimHalo : Image
    {
        private const int Steps = 48;
        private const float Extent = 25f;
        private const float Corner = 5f;
        private float phase;

        protected override void OnEnable()
        {
            raycastTarget = false;
            base.OnEnable();
        }

        private void Update()
        {
            if (!Application.isPlaying || canvasRenderer.cull || !sprite) return;
            phase = Mathf.Repeat(phase + Mathf.Min(Time.unscaledDeltaTime, .05f) / 3.8f, 1f);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float scale = Mathf.Min(rect.width, rect.height) / 56f;
            if (!sprite || scale <= 0f) return;
            var uv = DataUtility.GetOuterUV(sprite);
            float middle = (uv.x + uv.z) * .5f;
            var center = rect.center;
            Color rim = color * new Color(1f, .82f, .38f);
            Color light = color * new Color(1f, .97f, .75f);

            // Stretch only the radial falloff through the middle of the soft particle.
            for (int i = 0; i <= Steps; ++i)
            {
                float t = (float)i / Steps;
                Vector2 p = Sample(t, out var normal);
                float offset = Mathf.Repeat(phase - t + .035f, .5f) - .035f;
                float trail = Mathf.Clamp01(1f - Mathf.Abs(offset) / (offset < 0f ? .035f : .14f));
                Color tint = rim;
                tint.a *= (.43f + .47f * trail) * CountClearance(p);
                int index = mesh.currentVertCount;
                mesh.AddVert(center + (p + normal * 2.4f) * scale, tint, new Vector2(middle, uv.w));
                mesh.AddVert(center + (p - normal * 2.4f) * scale, tint, new Vector2(middle, uv.y));
                if (i == 0) continue;
                mesh.AddTriangle(index - 2, index, index - 1);
                mesh.AddTriangle(index - 1, index, index + 1);
            }

            for (int head = 0; head < 2; ++head)
            for (int i = 0; i < 5; ++i)
            {
                Vector2 p = Sample(phase + head * .5f - i * .022f, out _);
                float strength = 1f - i * .19f;
                Color tint = light;
                tint.a *= strength * CountClearance(p);
                float r = (.85f + strength * 2.1f) * scale;
                Vector2 pos = center + p * scale;
                int index = mesh.currentVertCount;
                mesh.AddVert(pos + new Vector2(-r, -r), tint, new Vector2(uv.x, uv.y));
                mesh.AddVert(pos + new Vector2(-r, r), tint, new Vector2(uv.x, uv.w));
                mesh.AddVert(pos + new Vector2(r, r), tint, new Vector2(uv.z, uv.w));
                mesh.AddVert(pos + new Vector2(r, -r), tint, new Vector2(uv.z, uv.y));
                mesh.AddTriangle(index, index + 1, index + 2);
                mesh.AddTriangle(index, index + 2, index + 3);
            }
        }

        private static float CountClearance(Vector2 p) =>
            p.y > -Extent + Corner ? 1f : Mathf.Lerp(.24f, 1f, Mathf.InverseLerp(11f, 20f, Mathf.Abs(p.x)));

        // Arc-length parameterization keeps the particles moving at constant speed through corners.
        private static Vector2 Sample(float t, out Vector2 normal)
        {
            const float half = Extent - Corner;
            const float side = half * 2f + Corner * Mathf.PI * .5f;
            float turn = t * 4f;
            int whole = Mathf.FloorToInt(turn);
            int quadrant = whole & 3;
            float s = (turn - whole) * side;
            Vector2 up = quadrant == 0 ? Vector2.up : quadrant == 1 ? Vector2.right :
                quadrant == 2 ? Vector2.down : Vector2.left;
            Vector2 right = new Vector2(up.y, -up.x);
            if (s <= half * 2f)
            {
                normal = up;
                return up * Extent + right * (s - half);
            }
            float angle = (s - half * 2f) / Corner;
            normal = up * Mathf.Cos(angle) + right * Mathf.Sin(angle);
            return (up + right) * half + normal * Corner;
        }
    }
}
