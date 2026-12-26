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

        // source 为已核对的 CFX 分层，player 为本次实例。只给确有底图的分层注册回调。
        private void BindBackdrop(string source, ISkeletonPlayer player)
        {
            string slot = source switch
            {
                "alencia_sk3_2eff_b" => "bg_sky_alen",
                "tenebria_m_sk3_b" => "tene_m/bg_tene_sk3",
                "mort_skeff_sk3_1_bg" => "mort_sk3_bg_1",
                "mort_skeff_sk3_2_bg" => "mort_sk3_bg_2",
                "tamarinne_t_skill_02_bg1" => "bg",
                _ => null
            };
            if ((slot == null && source != "alencia_sk3_2eff_f") || !camera ||
                !(player is ISkeletonRegionModifier modifier)) return;
            modifier.SetRegionModifier(BackdropModifier(camera, player.Root.transform, slot));
        }

        // slot 留空表示艾莲西雅的拼接云层。只约束外沿，保留朝向云眼的透明内沿和变形动画。
        private static Action<string, float[], int> BackdropModifier(Camera view, Transform body, string slot) =>
            (name, xy, count) =>
            {
                if (name == slot) CoverBackdrop(view, body, xy, count, 0);
                else if (slot == null)
                {
                    if (name is "bg_cloud_4_1" or "bg_cloud_5_1") CoverBackdrop(view, body, xy, count, -1);
                    if (name is "bg_cloud_4_2" or "bg_cloud_5_2") CoverBackdrop(view, body, xy, count, 1);
                }
            };

        // view 为战斗正交相机，body 是图块所属的骨骼坐标系，xy 前 count 个浮点数为此槽当帧顶点。
        // side 的 -1、0、1 分别表示左侧拼片、连续整幅、右侧拼片。
        // 在图块坐标中求视窗四角范围。先按需等比放大，再只平移露边的轴，保留原始运镜和翻转。
        private static void CoverBackdrop(Camera view, Transform body, float[] xy, int count, int side)
        {
            if (!view || !view.orthographic || count < 8) return;
            Vector2 min = new Vector2(xy[0], xy[1]), max = min;
            for (int i = 2; i < count; i += 2)
            {
                var point = new Vector2(xy[i], xy[i + 1]);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            var half = (max - min) * .5f;
            if (half.x <= .00001f || half.y <= .00001f) return;
            var center = (max + min) * .5f;
            var toLocal = body.worldToLocalMatrix * view.transform.localToWorldMatrix;
            Vector2 focus = toLocal.MultiplyPoint3x4(Vector3.zero);
            // 拼片原图仅 239 像素高，给双线性采样保留一圈纹素。
            float height = view.orthographicSize * (side == 0 ? 1.004f : 1.012f);
            var right = toLocal.MultiplyVector(Vector3.right * (height * view.aspect));
            var up = toLocal.MultiplyVector(Vector3.up * height);
            var frame = new Vector2(Mathf.Abs(right.x) + Mathf.Abs(up.x), Mathf.Abs(right.y) + Mathf.Abs(up.y));
            // 左侧云片的原始旋转轨道达到 -0.81°，以斜边内侧约束视窗，避免外包矩形遮住了顶边的漏缝。
            if (side < 0) frame += new Vector2(half.y, half.x) * (2f * Mathf.Sin(.81f * Mathf.Deg2Rad));
            float scale = Mathf.Max(1f, Mathf.Max(side == 0 ? frame.x / half.x : 0f, frame.y / half.y));
            var slack = Vector2.Max(Vector2.zero, half * scale - frame);
            var adjusted = Vector2.Min(focus + slack, Vector2.Max(focus - slack, center));
            if (side < 0) adjusted.x = Mathf.Min(center.x, focus.x - frame.x + half.x * scale);
            if (side > 0) adjusted.x = Mathf.Max(center.x, focus.x + frame.x - half.x * scale);
            if (scale == 1f && adjusted == center) return;
            for (int i = 0; i < count; i += 2)
            {
                xy[i] = adjusted.x + (xy[i] - center.x) * scale;
                xy[i + 1] = adjusted.y + (xy[i + 1] - center.y) * scale;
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
