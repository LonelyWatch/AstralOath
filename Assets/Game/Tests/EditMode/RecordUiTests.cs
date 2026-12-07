using System;
using System.IO;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using AssetDatabase = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class RecordUiTests
    {
        private const string Records = "Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab";
        private const string Replay = "Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab";
        private const string SourceTexture = "fdf08714e42a5a4ba07c18a4bbc7d209";
        private const string ChoicePrefab = "d897096f176cc07418ca407783ccc1f8";
        private const string ButtonPrefab = "64f146090b2d6904ca7c24b83dafb587";

        [Test]
        public void ResultKeepsTheSharedChoicePopupInstance()
        {
            var map = Load(Records);
            var detail = map.Require<GameObject>("detail");
            var source = PrefabUtility.GetCorrespondingObjectFromSource(detail);
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)), Is.EqualTo(ChoicePrefab));
            Assert.That(detail.GetComponent<BindingMap>().Require<Image>("background").raycastTarget, Is.True);
        }

        [Test]
        public void ResultUsesTheOriginalHistoryInfoCapInsets()
        {
            var surface = Surface();
            Assert.That(surface.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(surface.sprite.border, Is.EqualTo(new Vector4(54, 54, 54, 54)),
                "pvplive_battle_history_info.csb has cap rectangle (54,54,8,8) in the 116px source.");
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(surface.sprite.texture)), Is.EqualTo(SourceTexture));
        }

        [Test]
        public void ResultStretchRegionDoesNotContainTheRoundedWhiteOutline()
        {
            var sprite = Surface().sprite;
            var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.That(source.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite.texture))), Is.True);
                var border = sprite.border;
                for (int y = Mathf.CeilToInt(border.y); y < source.height - border.w; y++)
                    for (int x = Mathf.CeilToInt(border.x); x < source.width - border.z; x++)
                    {
                        Color32 pixel = source.GetPixel(x, y);
                        Assert.That(Math.Max(pixel.r, Math.Max(pixel.g, pixel.b)), Is.LessThanOrEqualTo(1),
                            "A white corner pixel in the stretched center becomes a large jagged wedge: " + x + "," + y);
                        Assert.That(pixel.a, Is.EqualTo(255));
                    }
            }
            finally { Object.DestroyImmediate(source); }
        }

        [Test]
        public void ResultContentAndActionStayWithinTheFrameInterior()
        {
            WithInstance(Records, new Vector2(2464, 1200), map =>
            {
                var body = map.Require<GameObject>("detail").GetComponent<BindingMap>().Require<RectTransform>("body");
                foreach (string key in new[] { "detailTitle", "detailAlly", "detailEnemy", "detailStatus" })
                    Inside(map.Require<GameText>(key).rectTransform, body, 64);
                Inside((RectTransform)map.Require<GameButton>("detailReplay").transform, body, 64);
            });
        }

        [Test]
        public void ReplayFooterUsesTheNative120Of720Height()
        {
            var footer = (RectTransform)Load(Replay).Require<GameText>("progress").transform.parent;
            Assert.That(footer.anchorMin.sqrMagnitude, Is.LessThan(.000000001f));
            Assert.That(footer.anchorMax, Is.EqualTo(Vector2.right));
            Assert.That(footer.anchoredPosition, Is.EqualTo(Vector2.zero));
            Assert.That(footer.sizeDelta, Is.EqualTo(new Vector2(0,180)));
        }

        [Test]
        public void ReplaySourceStripeKeepsItsOwn51PixelRegionAboveTheControls()
        {
            var footer = Load(Replay).Require<GameText>("progress").transform.parent;
            var stripe = footer.Find("TurnBar");
            Assert.That(stripe, Is.Not.Null, "The 2x51 source strip cannot be stretched over the entire footer.");
            var rect = (RectTransform)stripe;
            Assert.That(rect.anchorMin.y, Is.EqualTo(1));
            Assert.That(rect.anchorMax.y, Is.EqualTo(1).Within(.00001f));
            Assert.That(rect.sizeDelta.y, Is.EqualTo(76.5f));
            var image = stripe.GetComponent<Image>();
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(image.sprite)),
                Is.EqualTo("b5a9da7e47e8412d8d48d2a21c3d5ccc"));
            Assert.That(image.raycastTarget, Is.False);
        }

        [Test]
        public void ReplayCaptionsFitTheirControlsWithoutInheritedButtonOffsets()
        {
            WithInstance(Replay, new Vector2(2464, 1200), map =>
            {
                foreach (string key in new[] { "speed", "exit" })
                {
                    var button = (RectTransform)map.Require<GameButton>(key).transform;
                    var label = map.Require<GameText>(key + "Label");
                    Assert.That(label.rectTransform.offsetMin, Is.EqualTo(Vector2.zero), key);
                    Assert.That(label.rectTransform.offsetMax, Is.EqualTo(Vector2.zero), key);
                    Inside(label.rectTransform, button, 0);
                    Assert.That(label.rectTransform.rect.height, Is.GreaterThanOrEqualTo(label.fontSize * 1.2f), key);
                }
            });
        }

        [Test]
        public void ReplayControlsKeepTheirSharedButtonGuidAndBindings()
        {
            var map = Load(Replay);
            foreach (string key in new[] { "previous", "pause", "next", "speed", "exit" })
            {
                var button = map.Require<GameButton>(key);
                var source = PrefabUtility.GetCorrespondingObjectFromSource(button.gameObject);
                Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)), Is.EqualTo(ButtonPrefab), key);
                if(key!="previous"&&key!="next")
                    Assert.That(button.GetComponent<BindingMap>().Require<GameText>("label"), Is.SameAs(map.Require<GameText>(key + "Label")));
            }
        }

        private static BindingMap Load(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            return prefab.GetComponent<BindingMap>();
        }

        private static Image Surface() => Load(Records).Require<GameObject>("detail").GetComponent<BindingMap>().Require<Image>("background");

        private static void WithInstance(string path, Vector2 size, Action<BindingMap> check)
        {
            var parent = new GameObject("RecordUiFixture", typeof(RectTransform));
            try
            {
                var rect = (RectTransform)parent.transform;
                rect.sizeDelta = size;
                var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path), rect, false);
                instance.SetActive(true);
                var map = instance.GetComponent<BindingMap>();
                if (path == Records) map.Require<GameObject>("detail").SetActive(true);
                rect.ForceUpdateRectTransforms();
                Canvas.ForceUpdateCanvases();
                check(map);
            }
            finally { Object.DestroyImmediate(parent); }
        }

        private static void Inside(RectTransform child, RectTransform parent, float margin)
        {
            var corners = new Vector3[4];
            child.GetWorldCorners(corners);
            foreach (var corner in corners)
            {
                var point = parent.InverseTransformPoint(corner);
                Assert.That(point.x, Is.InRange(parent.rect.xMin + margin - .1f, parent.rect.xMax - margin + .1f), child.name);
                Assert.That(point.y, Is.InRange(parent.rect.yMin + margin - .1f, parent.rect.yMax - margin + .1f), child.name);
            }
        }
    }
}
