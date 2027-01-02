using System;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    internal sealed partial class BattleSkillPresentation
    {
        private Transform graspStage;
        private Vector2 graspPoint;
        private float graspCut;

        // source 为 string 特效源，player 为 ISkeletonPlayer 本次实例。返回 void。
        // 只约束图集和实拍帧确认的整幅底图和组合画布，不能把同层的道具、遮光和粒子统一拉满。
        private void BindBackdrop(string source, ISkeletonPlayer player)
        {
            if (!camera || !camera.orthographic || !(player is ISkeletonRegionModifier modifier)) return;
            if (source is "charles_sk2eff_f2" or "ken_nbg_b" or "ken_nbg_tx")
            {
                modifier.SetRegionModifier(FrameModifier(camera, player.Root.transform, source));
                return;
            }
            string slot = source switch
            {
                "alencia_sk3_2eff_b" => "bg_sky_alen",
                "alencia_sk3_2eff_f" or "charles_sk3_2eff_b2" => string.Empty,
                "arameenta_m_skill3_2_b" => "bg_arameent_1",
                "baiken_skill_03_lastscene_b" => "room",
                "celine_skill3_3_b2" => "white_bg",
                "chloe_sk3_bg" or "lunabianca_skill_03_finalbg" => "bg1",
                "diene_skeff_sk3_bg" => "diena/063",
                "dizzy_sk3_bg_1" or "dizzy_sk3_bg_2" => "1",
                "doublesword_wind_c_sk3_2eff_b2" => "bg_d_c_moon",
                "ervalen_3skill_1b_spine" => "valen_bg",
                "haste_m_sk3_bg_b" => "haste_bg1",
                "iseria_skill_03_final_back" or "tamarinne_t_skill_02_bg1" or "yupine_a01_skill_03_last_bg" => "bg",
                "ken_m_sk3_2eff_b" => "ken_m_bg_a",
                "kise_skill_02_back" => "skill_bg",
                "kise_skill_03_bg" => "space",
                "kylon_sk2eff_bg" => "bg_swamp",
                "landy_sk3_2eff_f" => "r01",
                "lidica_skeff_sk2_2" => "lidica/bg22",
                "ludwig_skeff_sk3_2_b" => "ludwig/ludwig_bg_01",
                "lunabianca_skill_03_cloudscroll_b" => "sky_bg",
                "maya_m_skeff_sk3_bg" => "bg&filter/bg1",
                "melisa_sk3eff_b2" => "bg_mel_b2",
                "mort_skeff_sk3_1_bg" => "mort_sk3_bg_1",
                "mort_skeff_sk3_2_bg" => "mort_sk3_bg_2",
                "mui_skill_03-3_background_back" or "mui_skill_3-2_bg" => "background",
                "poli_skeff_sk3_p2_1_1a" => "pol_sk3_p2_bg_01",
                "poli_skeff_sk3_p3" => "pol_sk3_p3_bg",
                "poli_skeff_sk3_p4_1" => "pol_sk3_p4_bg",
                "ravi_m_skill_03_3_rune" => "rune_background",
                "ravi_m_skill_03_4_exp_back" => "bg_color",
                "ring_m_skill3_bg" => "ring_background",
                "roman_m_skill_03_bg" => "bg_01",
                "ruell_m_sk3_2eff_b" => "bg_b",
                "strageth_skeff_sk3_3b" => "strage/sk3_3_bg_uni2",
                "strageth_skeff_sk3_bg" => "strage/sk3_bg1_01",
                "surin_m_sk3_2eff_b" => "surin_m_bg",
                "tenebria_m_sk3_b" => "tene_m/bg_tene_sk3",
                "karin_m_skeff_sk3_2_b" or "upi_skeff_sk3_bg" => "rock/bg_rock_base",
                "upine_a01_sk3_2_b" => "sk3_bg_1",
                "vivian_skeff_sk3_ph2_2" => "bibian/vivibg_01",
                "wildred_sk3_effB" => "bg_rock_base",
                "yuna_fusion_bg" => "fusion_bg",
                _ => null
            };
            if (slot == null) return;
            // 同一场景中存在切换底图或并列色层，只处理已核对过完整画幅的第二个槽。
            string alternate = source switch
            {
                "arameenta_m_skill3_2_b" => "bg_arameent_7",
                "ken_m_sk3_2eff_b" => "ken_m_bg_b",
                "ravi_m_skill_03_4_exp_back" => "bg_sky",
                "strageth_skeff_sk3_3b" => "strage/sk3_3_bg_uni1",
                _ => null
            };
            // 取自底图附件的 Spine hull 字段，前 N 个顶点为有序外轮廓，余下控制点不能拿来计算边缘。
            int outline = source switch
            {
                "arameenta_m_skill3_2_b" => 12,
                "baiken_skill_03_lastscene_b" => 14,
                "kise_skill_03_bg" => 24,
                "lunabianca_skill_03_cloudscroll_b" => 18,
                "poli_skeff_sk3_p3" or "yuna_fusion_bg" => 6,
                _ => 0
            };
            modifier.SetRegionModifier(BackdropModifier(camera, player.Root.transform, slot, alternate, outline));
        }

        // view 为 Camera 战斗相机，body 为 Transform 骨骼，slot、alternate 为 string 底图槽与替换槽，outline 为 int 外轮廓顶点数。
        // 返回 Action<string, float[], int>，空槽表示图层依靠左右拼接。仅约束外沿，保留中缝和云层的内沿变形。
        private static Action<string, float[], int> BackdropModifier(Camera view, Transform body, string slot, string alternate, int outline) =>
            (name, xy, count) =>
            {
                if (name == slot || (alternate != null && name == alternate)) CoverBackdrop(view, body, xy, count, 0, outline);
                else if (slot.Length == 0)
                {
                    if (name is "bg_cloud_4_1" or "bg_cloud_5_1" or "charles_sk3bg_2") CoverBackdrop(view, body, xy, count, -1);
                    if (name is "bg_cloud_4_2" or "bg_cloud_5_2" or "charles_sk3bg_1") CoverBackdrop(view, body, xy, count, 1);
                }
            };

        // view 为正交相机，body 为特效坐标系，source 为图层名。返回同一画布各槽共用的坐标修正。
        // 书法禁镜像且锁屏，施法方向仍会反转原点偏移。只在入场时计算一次，避免镜头脉冲让文字跟着抖动。
        private static Action<string, float[], int> FrameModifier(Camera view, Transform body, string source)
        {
            if (source == "ken_nbg_tx")
            {
                // 闪电从同一幅 6000 × 3000 的画布四边伸入。细留出纹素，题字保留原尺寸，窄屏时等比缩小。
                var center = new Vector2(662f, 1032f) * SourcePixel;
                var frame = FrameBounds(view, body, out var focus);
                float fill = Mathf.Max(1f, Mathf.Max(frame.x, frame.y * 2f) / (2940f * SourcePixel));
                float fit = Mathf.Min(1f, Mathf.Min(frame.x / (2300f * SourcePixel), frame.y / (1460f * SourcePixel)));
                return (name, xy, count) =>
                {
                    float scale = name is "tx1" or "tx2" ? fit : fill;
                    ApplyFrame(xy, count, scale, focus - center * scale);
                };
            }

            // 刀光交替使用宽图和窄图。七帧宽图高 360、中心 Y 在 82 到 89 之间，统一取内侧 350 的高度。
            // 地面与渐变层共用一副取景框，不能把地面本身当成满屏背景放大，岩石、裂纹和高光保持原状。
            bool slash = source == "charles_sk2eff_f2";
            var origin = slash ? new Vector2(0f, 86f * 2.3f) : new Vector2(662f * 1.259f, 1032f);
            var half = slash ? new Vector2(0f, 175f * 2.3f) : new Vector2(2860f, 1450f);
            origin *= SourcePixel;
            half *= SourcePixel;
            return (name, xy, count) =>
            {
                if (!view || !body || !slash && name is not ("bg_grad" or "bg1_1" or "bg1_2")) return;
                var frame = FrameBounds(view, body, out var focus);
                if (Mathf.Abs(focus.y - origin.y) > half.y) return;
                float scale = Mathf.Max(1f, frame.y / half.y);
                if (!slash) scale = Mathf.Max(scale, frame.x / half.x);
                Vector2 slack = Vector2.Max(Vector2.zero, half * scale - frame);
                var target = new Vector2(slash ? 0f : Mathf.Clamp(origin.x, focus.x - slack.x, focus.x + slack.x),
                    Mathf.Clamp(origin.y, focus.y - slack.y, focus.y + slack.y));
                ApplyFrame(xy, count, scale, target - origin * scale);
            };
        }

        // view 为正交相机，body 为特效坐标系。返回视口在局部坐标的半宽和半高，focus 为镜头中心。
        private static Vector2 FrameBounds(Camera view, Transform body, out Vector2 focus)
        {
            var toLocal = body.worldToLocalMatrix * view.transform.localToWorldMatrix;
            focus = toLocal.MultiplyPoint3x4(Vector3.zero);
            return new Vector2(Mathf.Abs(toLocal.m00) * view.aspect + Mathf.Abs(toLocal.m01),
                Mathf.Abs(toLocal.m10) * view.aspect + Mathf.Abs(toLocal.m11)) * view.orthographicSize;
        }

        // xy 为顶点，count 为有效分量数，scale 为等比缩放，shift 为局部偏移。返回 void。
        private static void ApplyFrame(float[] xy, int count, float scale, Vector2 shift)
        {
            if (scale == 1f && shift == Vector2.zero) return;
            for (int i = 0; i < count; i += 2)
            {
                xy[i] = xy[i] * scale + shift.x;
                xy[i + 1] = xy[i + 1] * scale + shift.y;
            }
        }

        // view 为 Camera 战斗相机，body 为 Transform 特效坐标系，xy 为 float[] 当前槽的顶点，count 为 int 有效分量数。
        // side 为 int，-1/0/1 分别指左侧拼片、整幅、右侧拼片，outline 是 int 网格外轮廓顶点数。返回 void，原地调整底图。
        private static void CoverBackdrop(Camera view, Transform body, float[] xy, int count, int side, int outline = 0)
        {
            if (!view || !view.orthographic || count < 8) return;
            var toLocal = body.worldToLocalMatrix * view.transform.localToWorldMatrix;
            Vector2 focus = toLocal.MultiplyPoint3x4(Vector3.zero);
            // 拼片和变形网格给斜边双线性采样多保留一圈纹素。
            float height = view.orthographicSize * (side == 0 && outline == 0 ? 1.004f : 1.012f);
            Vector2 right = toLocal.MultiplyVector(Vector3.right * (height * view.aspect));
            Vector2 up = toLocal.MultiplyVector(Vector3.up * height);

            // 先投影到实际图边。四角图块沿两个边向量取逆，允许骨骼非等比缩放形成斜切。
            // 细分网格的首条边给出旋转方向。左右拼接层继续按原骨骼的外侧方向延展。
            var u = Vector2.right;
            var v = Vector2.up;
            if (side == 0)
            {
                u = new Vector2(xy[2] - xy[0], xy[3] - xy[1]).normalized;
                v = count == 8 ? new Vector2(xy[6] - xy[0], xy[7] - xy[1]).normalized : new Vector2(-u.y, u.x);
            }
            float determinant = u.x * v.y - u.y * v.x;
            if (Mathf.Abs(determinant) < .00001f) return;
            var rowU = new Vector2(v.y, -v.x) / determinant;
            var rowV = new Vector2(-u.y, u.x) / determinant;
            var min = Vector2.positiveInfinity;
            var max = Vector2.negativeInfinity;
            for (int i = 0; i < count; i += 2)
            {
                var p = new Vector2(xy[i], xy[i + 1]) - focus;
                var point = new Vector2(Vector2.Dot(rowU, p), Vector2.Dot(rowV, p));
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            var half = (max - min) * .5f;
            if (half.x <= .00001f || half.y <= .00001f) return;
            var center = (max + min) * .5f;
            var frame = new Vector2(Mathf.Abs(Vector2.Dot(rowU, right)) + Mathf.Abs(Vector2.Dot(rowU, up)),
                Mathf.Abs(Vector2.Dot(rowV, right)) + Mathf.Abs(Vector2.Dot(rowV, up)));
            // 保留候场画面、离场和局部图案的原始边界。底图切入视口中心后才处理露边。
            if (side == 0 && (Mathf.Abs(center.x) > half.x || Mathf.Abs(center.y) > half.y)) return;
            // 左侧云层网格最大旋转 0.81°，内缩其外沿，避免画角漏缝。矩形拼片的两边必须同高。
            if (side < 0 && count > 8) frame += new Vector2(half.y, half.x) * (2f * Mathf.Sin(.81f * Mathf.Deg2Rad));
            // 镜像拼片以原接缝为缩放轴，按较远的屏幕边缘算两侧共用倍率。分开向外推会在横移时露出中缝。
            // 云层是独立变形网格，内沿有意留空，仍只约束外沿。
            bool joined = side != 0 && count == 8;
            float seam = center.x - side * half.x;
            float fillX = side == 0 ? frame.x / half.x : joined ? (frame.x + Mathf.Abs(seam)) / (2f * half.x) : 0f;
            float scale = Mathf.Max(1f, Mathf.Max(fillX, frame.y / half.y));
            var slack = Vector2.Max(Vector2.zero, half * scale - frame);
            var adjusted = Vector2.Min(slack, Vector2.Max(-slack, center));
            if (joined) adjusted.x = seam + side * half.x * scale;
            else if (side < 0) adjusted.x = Mathf.Min(center.x, half.x * scale - frame.x);
            else if (side > 0) adjusted.x = Mathf.Max(center.x, frame.x - half.x * scale);
            if (outline >= 3 && outline * 2 <= count)
            {
                // 变形网格外轮廓的角可能在包围框内缩。用四个角穿过轮廓的实际交点求补偿，保留内部变形。
                var pivot = focus + u * center.x + v * center.y;
                var offset = u * adjusted.x + v * adjusted.y;
                for (int j = 0; j < 4; j++)
                {
                    var ray = ((j & 1) == 0 ? -right : right) + (j < 2 ? -up : up) - offset;
                    var p = new Vector2(xy[2 * outline - 2], xy[2 * outline - 1]) - pivot;
                    for (int i = 0; i < outline * 2; i += 2)
                    {
                        var q = new Vector2(xy[i], xy[i + 1]) - pivot;
                        float d = p.x * q.y - p.y * q.x;
                        if (Mathf.Abs(d) > .00001f)
                        {
                            // ray = a·p + b·q，a 与 b 非负时射线穿过该线段，a+b 即所需缩放。
                            float a = (ray.x * q.y - ray.y * q.x) / d;
                            float b = (p.x * ray.y - p.y * ray.x) / d;
                            if (a >= 0f && b >= 0f) scale = Mathf.Max(scale, a + b);
                        }
                        p = q;
                    }
                }
                // 凹边的中间顶点可能已经进入视口，四个角却仍在底图上。将顶点换到视口轴，
                // 计算它们沿中心向外移动至最近边缘的倍率，避免横向伸缩网格或抹平原有弧度。
                float area = right.x * up.y - right.y * up.x;
                if (Mathf.Abs(area) > .00001f)
                {
                    var screenX = new Vector2(up.y, -up.x) / area;
                    var screenY = new Vector2(-right.y, right.x) / area;
                    float dx = Vector2.Dot(screenX, offset);
                    float dy = Vector2.Dot(screenY, offset);
                    if (Mathf.Abs(dx) < 1f && Mathf.Abs(dy) < 1f)
                    {
                        for (int i = 0; i < outline * 2; i += 2)
                        {
                            var point = new Vector2(xy[i], xy[i + 1]) - pivot;
                            float x = Vector2.Dot(screenX, point);
                            float y = Vector2.Dot(screenY, point);
                            float reach = Mathf.Max(x / (Mathf.Sign(x) - dx), y / (Mathf.Sign(y) - dy));
                            if (reach > .00001f) scale = Mathf.Max(scale, 1f / reach);
                        }
                    }
                }
            }
            if (scale == 1f && adjusted == center) return;
            Vector2 delta = adjusted - center * scale;
            var shift = focus * (1f - scale) + u * delta.x + v * delta.y;
            for (int i = 0; i < count; i += 2)
            {
                xy[i] = xy[i] * scale + shift.x;
                xy[i + 1] = xy[i + 1] * scale + shift.y;
            }
        }

        private Action BindShotArtwork(string key, string source, ISkeletonPlayer player)
        {
            if (source == "kylon_sk3_2eff_f")
            {
                // The first attack-point key coincides with the cut in the target's displacement rig.
                var keyframe = Document(key)?["animations"]?["animation"]?["bones"]?["ap"]?["translate"]?.First as JObject;
                if (keyframe == null) return null;
                var stage = player.Root.transform;
                graspStage = stage;
                graspCut = Number(keyframe, "time");
                graspPoint = new Vector2(Number(keyframe, "x"), Number(keyframe, "y")) * assets[key].scale;
                return () => { if (graspStage == stage) graspStage = null; };
            }
            if (source != "kylon_sk3_1eff_b") return null;

            const string upper = "rock_ky_3_1_bg2", lower = "rock_ky_3_1_bg1";
            var skin = Document(key)?["skins"]?["default"];
            float HalfWidth(string slot) => ((float?)skin?[slot]?[slot]?["width"] ?? 0f) * assets[key].scale * .5f;
            float upperWidth = HalfWidth(upper), lowerWidth = HalfWidth(lower);
            if (upperWidth <= 0f || lowerWidth <= 0f) return null;
            Vector2 Plate(string name, float width)
            {
                if (!player.TryGetBoneSkeletonPosition(name, out var center) || !player.TryGetBonePose(name, out var pose))
                    return Vector2.zero;
                var body = player.Root.transform;
                float x = body.TransformPoint(center).x;
                float extent = Mathf.Abs(body.lossyScale.x * pose.LocalScale.x) * width;
                return new Vector2(x - extent, x + extent);
            }
            Func<Vector2> range = () =>
            {
                var top = Plate(upper, upperWidth);
                var bottom = Plate(lower, lowerWidth);
                return new Vector2(Mathf.Max(top.x, bottom.x), Mathf.Min(top.y, bottom.y));
            };
            cinematic.OpeningPlateRange = range;
            return () => { if (cinematic.OpeningPlateRange == range) cinematic.OpeningPlateRange = null; };
        }
    }
}
