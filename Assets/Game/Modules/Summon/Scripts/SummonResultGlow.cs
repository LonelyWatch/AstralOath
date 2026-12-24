using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Summon
{
    // 每层只提交一个网格，光斑和星芒共享演出资源，随卡片一起隐藏和销毁。
    internal sealed class SummonResultGlow : RawImage
    {
        // 相对卡片中心的轮廓。神器横条接在六边形斜边上，底部突破星和右上角标留在光效前面。
        private static readonly Vector2[] Hero =
        {
            new(-.496f, .511f), new(.496f, .511f), new(.496f, -.477f), new(-.496f, -.477f)
        };
        private static readonly Vector2[] Artifact =
        {
            new(-.492f, .30f), new(-.342f, .60f), new(-.278f, .478f), new(.489f, .478f),
            new(.489f, -.47f), new(-.278f, -.47f), new(-.342f, -.59f), new(-.492f, -.29f)
        };

        private Vector2[] outline;
        private bool five, stars, moonlight;
        private float time, seed;
        private CanvasGroup benefits;
        private Graphic[] originals;

        // 将边缘光和散星放在立绘遮罩外、职业与文字下。row 为 BindingMap 卡片，grade 为 SummonEffectGrade 单张等级，
        // artifact 为 bool 神器标志，position 为 int 回执序号，art 为 SummonPresentation 共享演出资源。
        // benefits 为 CanvasGroup，存在时改用折算蓝光并显现该卡收益。返回 void，不修改任何物品或余额。
        internal static void Attach(BindingMap row, SummonEffectGrade grade, bool artifact, int position, SummonPresentation art, CanvasGroup benefits)
        {
            if (grade == SummonEffectGrade.Blue && !benefits) return;
            bool violet = !benefits && grade is (SummonEffectGrade.Violet or SummonEffectGrade.VioletStars);
            bool bright = !benefits && grade is (SummonEffectGrade.GoldStars or SummonEffectGrade.VioletStars);
            var foreground = benefits ? benefits.transform : row.Require<Image>(artifact ? "badgeStar0" : "role").transform;
            var originals = benefits ? row.GetComponentsInChildren<Graphic>(true) : null;
            for (int i = 0; i < (bright ? 2 : 1); i++)
            {
                var node = new GameObject(benefits ? "ConversionRim" : i == 0 ? "ResultRim" : "ResultStars", typeof(RectTransform));
                node.layer = row.gameObject.layer;
                var rect = (RectTransform)node.transform;
                rect.SetParent(foreground.parent, false);
                rect.SetSiblingIndex(foreground.GetSiblingIndex());
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var layer = node.AddComponent<SummonResultGlow>();
                layer.raycastTarget = false;
                layer.material = art.resultAdditive;
                layer.texture = i == 0 ? art.resultOrb : art.resultStar;
                layer.outline = artifact ? Artifact : Hero;
                layer.five = bright;
                layer.moonlight = violet;
                layer.stars = i != 0;
                layer.seed = position * .371f;
                layer.benefits = benefits;
                layer.originals = originals;
                layer.color = benefits ? new Color32(40, 177, 255, 255) : violet ? new Color32(207, 125, 255, 255) :
                    bright ? new Color32(255, 232, 128, 255) : new Color32(255, 185, 80, 255);
            }
        }

        // 按未缩放时间驱动可见卡片，隐藏期间不补播。无参数，返回 void，仅更新顶点。
        private void Update()
        {
            if (!Application.isPlaying || (!benefits && canvasRenderer.cull)) return;
            time += Mathf.Min(Time.unscaledDeltaTime, .1f);
            if (benefits)
            {
                // 勾边后在约半秒内显现收益。只调原卡的颜色，保留立绘透明边缘和神器异形轮廓。
                float fade = Mathf.SmoothStep(0f, 1f, (time - .32f) / .22f);
                benefits.alpha = fade;
                canvasRenderer.SetAlpha((.35f + .65f * Mathf.Clamp01(time / .12f)) * (1f - fade));
                if (fade > 0)
                {
                    float value = Mathf.Lerp(1f, .35f, fade);
                    var tint = new Color(value, value, value, 1f);
                    foreach (var graphic in originals)
                    {
                        if (!graphic || graphic.transform.IsChildOf(benefits.transform)) continue;
                        // 过渡期间避免逐帧重建原卡网格，结束后写回颜色供弹板关闭、重开时复用。
                        graphic.canvasRenderer.SetColor(fade < 1 ? tint : Color.white);
                        if (fade >= 1) graphic.color *= tint;
                    }
                    if (fade >= 1)
                    {
                        originals = null;
                        enabled = false;
                        return;
                    }
                }
            }
            SetVerticesDirty();
        }

        // mesh 为 VertexHelper，按当前卡框尺寸绘制呼吸光、向外散开的光团或上浮星芒。返回 void，复用 UGUI 顶点缓冲。
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float h = rect.height;
            if (outline == null || h <= 0 || rect.width <= 0) return;
            Color tint;
            if (stars)
            {
                for (int i = 0; i < 15; ++i)
                {
                    float clock = time / 1.5f + i / 15f + seed;
                    float cycle = Mathf.Floor(clock);
                    float age = clock - cycle;
                    float x = Mathf.Repeat(i * .618f + cycle * .357f + seed, 1) - .5f;
                    float y = Mathf.Repeat(i * .427f + seed, 1) * .42f - .36f + age * .59f;
                    Vector2 p = rect.center + new Vector2(x * rect.width * .88f, y * h);
                    float r = (.14f + .17f * Mathf.Repeat(i * .719f, 1)) * h * (1 - age * .84f);
                    tint = Color.Lerp(color, Color.white, .53f);
                    tint.a = Mathf.Sin(Mathf.PI * age) * Mathf.Clamp01(time * 2.5f);
                    Quad(mesh, p, Vector2.right * r, Vector2.up * r, tint);
                    Quad(mesh, p, Vector2.right * r * .88f, Vector2.up * r * .88f, tint);
                }
                return;
            }

            float pulse = .81f + .19f * Mathf.Cos(time * (2 * Mathf.PI / 1.5f));
            for (int j = 0; j < outline.Length; j++)
            {
                Vector2 a = rect.center + Vector2.Scale(outline[j], rect.size);
                Vector2 b = rect.center + Vector2.Scale(outline[(j + 1) % outline.Length], rect.size);
                Vector2 edge = b - a;
                float length = edge.magnitude;
                Vector2 normal = new Vector2(-edge.y, edge.x) / length;
                Vector2 mid = (a + b) * .5f;
                // 沿轮廓均匀分布光斑让相邻边在角上自然衔接。四星只有同步呼吸，五星叠加向外散开的光团。
                int count = Mathf.CeilToInt(10 * length / h);
                tint = moonlight ? (Color)new Color32(192, 88, 255, 255) : color;
                tint.a = five ? (moonlight ? .76f : .42f) : .33f * pulse;
                float halo = h * (five && moonlight ? .52f : .36f);
                for (int i = 0; i < count; ++i)
                    Quad(mesh, a + edge * ((float)i / count), Vector2.right * halo, Vector2.up * halo, tint);

                // 加色光芯沿卡边连续铺开，避免底图不同导致亮边断开。
                tint = color;
                tint.a = five ? 1f : .85f * pulse;
                Quad(mesh, mid, edge * .5f, normal * (.103f * h), tint, true);
                if (five) tint = Color.Lerp(color, Color.white, .85f);
                else tint.a = pulse;
                Quad(mesh, mid, edge * .5f, normal * (.045f * h), tint, true);
                if (!five) continue;

                // 每粒自带相位与寿命，不读写游戏随机数。粒子以透明状态出生、消失，不在循环边界跳位。
                count = Mathf.CeilToInt(32f * length / h);
                for (int i = 0; i < count; ++i)
                {
                    float id = i + j * 73 + seed * 11;
                    float clock = time / (1f + Mathf.Repeat(id * .719f, 1)) + id * .618f;
                    float cycle = Mathf.Floor(clock);
                    float age = clock - cycle;
                    float jitter = .036f * Mathf.Repeat(id * id * .17f, 1);
                    float loc = Mathf.Repeat(id * .41421f + cycle * .367f + jitter, 1);
                    Vector2 p = a + edge * loc + normal * ((age * age * .10f - .025f) * h);
                    float size = Mathf.Repeat(id * .347f, 1);
                    float r = (.13f + .18f * size) * h * (moonlight ? 1.23f : 1f);
                    tint = size > .83f ? Color.Lerp(color, Color.white, .6f) : color;
                    tint.a = Mathf.Sin(age * Mathf.PI) * (moonlight ? .99f : .78f);
                    Quad(mesh, p, Vector2.right * r, Vector2.up * r, tint);
                }
            }
        }

        // mesh 为 VertexHelper 目标网格，center、x、y 为 Vector2 中心与两条半轴，tint 为 Color32 加色强度，
        // strip 为 bool，沿边绘制时采样光斑中央列，独立粒子使用完整贴图。返回 void，追加两个三角形。
        private static void Quad(VertexHelper mesh, Vector2 center, Vector2 x, Vector2 y, Color32 tint, bool strip = false)
        {
            float u = strip ? .5f : 0;
            int n = mesh.currentVertCount;
            mesh.AddVert(center - x - y, tint, new Vector2(u, 0));
            mesh.AddVert(center - x + y, tint, new Vector2(u, 1));
            mesh.AddVert(center + x + y, tint, new Vector2(1 - u, 1));
            mesh.AddVert(center + x - y, tint, new Vector2(1 - u, 0));
            mesh.AddTriangle(n, n + 1, n + 2);
            mesh.AddTriangle(n, n + 2, n + 3);
        }
    }
}
