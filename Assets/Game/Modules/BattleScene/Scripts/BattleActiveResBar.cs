using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    // Reuses the active HP strip's slanted fill geometry with original CP/BP pixels, not painted colours.
    // Its separate frame is the existing BattleActiveHealthBar with fillAmount zero.
    public sealed class BattleActiveResBar : Image
    {
        [SerializeField] bool dividerMode;
        int sections = 1;
        public bool DividerMode { get => dividerMode; set { if (dividerMode == value) return; dividerMode = value; SetVerticesDirty(); } }
        public int SectionCount { get => sections; set { int next = Mathf.Max(1, value); if (sections == next) return; sections = next; SetVerticesDirty(); } }
        public int DividerCount => dividerMode ? Mathf.Max(0, sections - 1) : 0;
        public override Texture mainTexture => sprite ? sprite.texture : Texture2D.whiteTexture;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            if (!sprite || rect.width <= 0 || rect.height <= 0) return;
            float slope = Mathf.Min(rect.width * .25f, rect.height * .36f);
            var uv = DataUtility.GetOuterUV(sprite);
            if (dividerMode)
            {
                // Official Focus 2/5 and 5/5 pictures show one split per point; Spirit stays continuous.
                // Original split PNG: 2x6, one black 50%-alpha column and one transparent column.
                float width = rect.height * sprite.rect.width / sprite.rect.height;
                for (int i = 1; i < sections; i++)
                {
                    float at = rect.xMin + (rect.width - slope) * i / sections;
                    int first = mesh.currentVertCount;
                    mesh.AddVert(new Vector3(at - width * .5f, rect.yMin), color, new Vector2(uv.x, uv.y));
                    mesh.AddVert(new Vector3(at - width * .5f + slope, rect.yMax), color, new Vector2(uv.x, uv.w));
                    mesh.AddVert(new Vector3(at + width * .5f + slope, rect.yMax), color, new Vector2(uv.z, uv.w));
                    mesh.AddVert(new Vector3(at + width * .5f, rect.yMin), color, new Vector2(uv.z, uv.y));
                    mesh.AddTriangle(first, first + 1, first + 2); mesh.AddTriangle(first, first + 2, first + 3);
                }
                return;
            }
            if (fillAmount <= 0) return;
            float fillWidth = (rect.width - slope) * fillAmount;
            // Both original CP and BP are 2x4: three painted rows and one transparent bottom row.
            // Map their three painted rows onto the measured visible strip; original runtime UV code is unavailable.
            float bottom = sprite.rect.height == 4 ? Mathf.Lerp(uv.y, uv.w, .25f) : uv.y;
            mesh.AddVert(new Vector3(rect.xMin, rect.yMin), color, new Vector2(uv.x, bottom));
            mesh.AddVert(new Vector3(rect.xMin + slope, rect.yMax), color, new Vector2(uv.x, uv.w));
            mesh.AddVert(new Vector3(rect.xMin + fillWidth + slope, rect.yMax), color, new Vector2(uv.z, uv.w));
            mesh.AddVert(new Vector3(rect.xMin + fillWidth, rect.yMin), color, new Vector2(uv.z, bottom));
            mesh.AddTriangle(0, 1, 2); mesh.AddTriangle(0, 2, 3);
        }
    }
}
