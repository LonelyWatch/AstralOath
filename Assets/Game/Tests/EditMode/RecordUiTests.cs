using System;
using System.Linq;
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
        public void ReplayUsesTheDungeonPausePrefabEvenForArchivedBattles()
        {
            var map = Load(Replay);
            var options = map.Require<BindingMap>("options");
            var source = PrefabUtility.GetCorrespondingObjectFromSource(options.gameObject);
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)),
                Is.EqualTo("a2442b03521dab24e87d880f36a55fbb"));
            Assert.That(options.gameObject.activeSelf, Is.False);
            foreach (var key in new[] { "resume", "abandon", "restart", "close" })
                Assert.That(options.Require<GameButton>(key), Is.Not.Null);
            Assert.That(map.Require<GameObject>("controls"), Is.SameAs(map.Require<GameText>("progress").transform.parent.gameObject));
            Assert.That(map.Require<GameObject>("nearGradient"), Is.SameAs(map.transform.Find("NearGradient").gameObject));
            Assert.That(map.Require<GameObject>("farGradient"), Is.SameAs(map.transform.Find("FarGradient").gameObject));
        }

        [Test]
        public void ReplayFooterUsesTheNative120Of720Height()
        {
            var footer = (RectTransform)Load(Replay).Require<GameText>("progress").transform.parent;
            Assert.That(footer.anchorMin.sqrMagnitude, Is.LessThan(.000000001f));
            Assert.That(footer.anchorMax, Is.EqualTo(Vector2.right));
            Assert.That(footer.anchoredPosition, Is.EqualTo(new Vector2(0,-4.5f)));
            Assert.That(footer.sizeDelta, Is.EqualTo(new Vector2(0,180)));
        }

        [Test]
        public void ReplaySourceStripeKeepsItsOwn51PixelRegionAboveTheControls()
        {
            var footer = Load(Replay).Require<GameText>("progress").transform.parent;
            var stripe = footer.Find("TurnBar");
            Assert.That(stripe, Is.Not.Null, "The 2x51 source strip cannot be stretched over the entire footer.");
            var rect = (RectTransform)stripe;
            Assert.That(rect.anchorMin.y, Is.Zero);
            Assert.That(rect.anchorMax.y, Is.Zero);
            Assert.That(rect.anchoredPosition.y, Is.EqualTo(103.5f));
            Assert.That(rect.sizeDelta.y, Is.EqualTo(76.5f));
            var image = stripe.GetComponent<Image>();
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(image.sprite)),
                Is.EqualTo("b5a9da7e47e8412d8d48d2a21c3d5ccc"));
            Assert.That((Color32)image.color, Is.EqualTo((Color32)Color.white));
            Assert.That(image.material.shader.name, Is.EqualTo("AstralOath/UI/SourceOverlay"));
            Assert.That(image.raycastTarget, Is.False);

            var frame = footer.Find("TurnFrame").GetComponent<Image>();
            Assert.That(frame.sprite, Is.SameAs(image.sprite));
            Assert.That((Color32)frame.color, Is.EqualTo(new Color32(0,0,0,204)));
            Assert.That(frame.rectTransform.anchoredPosition.y, Is.EqualTo(102));
            Assert.That(frame.rectTransform.sizeDelta.y, Is.EqualTo(79.5f));
        }

        [Test]
        public void ReplaySingleArrowsAndPauseMatchTheSourceLayout()
        {
            var map = Load(Replay);
            foreach (var (key, x, width) in new[] { ("previous", -145.5f, 130.5f), ("pause", 0f, 138f), ("next", 147f, 130.5f) })
            {
                var button = map.Require<GameButton>(key);
                var rect = (RectTransform)button.transform;
                Assert.That(rect.anchorMin, Is.EqualTo(new Vector2(.5f, 0)), key);
                Assert.That(rect.anchorMax, Is.EqualTo(rect.anchorMin), key);
                Assert.That(rect.anchoredPosition, Is.EqualTo(new Vector2(x, 60)), key);
                Assert.That(rect.sizeDelta, Is.EqualTo(new Vector2(width, 114)), key);
                Assert.That(((Image)button.targetGraphic).sprite.name, Is.EqualTo("ReplayBlank"));
                var glyph = rect.Find(key == "pause" ? "PauseIcon" : "StepIcon").GetComponent<Image>();
                Assert.That(glyph.rectTransform.sizeDelta, Is.EqualTo(key == "pause" ? new Vector2(67.5f, 67.5f) : new Vector2(22.5f, 36)));
                Assert.That(glyph.rectTransform.localScale, Is.EqualTo(key == "previous" ? new Vector3(-1, -1, 1) : Vector3.one));
                Assert.That(glyph.raycastTarget, Is.False);
            }
        }

        [Test]
        public void ReplayUsesBothSourceGradientsAndTheDoubleArrowPairs()
        {
            var map = Load(Replay);
            foreach (var (name, y, height, alpha) in new[] { ("NearGradient", 124.5f, 271.2f, 204), ("FarGradient", 162f, 406.8f, 153) })
            {
                var gradient = map.transform.Find(name).GetComponent<Image>();
                Assert.That(gradient.sprite.name, Is.EqualTo("ReplayGradient"));
                Assert.That(gradient.material.shader.name, Is.EqualTo("AstralOath/UI/SourceOverlay"));
                Assert.That(gradient.rectTransform.anchoredPosition.y, Is.EqualTo(y).Within(.001f));
                Assert.That(gradient.rectTransform.sizeDelta.y, Is.EqualTo(height).Within(.001f));
                Assert.That(gradient.rectTransform.localScale.y, Is.EqualTo(-1));
                Assert.That(((Color32)gradient.color).a, Is.EqualTo(alpha));
                Assert.That(gradient.raycastTarget, Is.False);
            }
            foreach (var (key, x) in new[] { ("previousTurn", -280.5f), ("nextTurn", 277.5f) })
            {
                var button = map.Require<GameButton>(key);
                Assert.That(((RectTransform)button.transform).anchoredPosition, Is.EqualTo(new Vector2(x, 60)));
                var glyphs = button.GetComponentsInChildren<Image>().Where(item => item.sprite && item.sprite.name == "ReplayArrow")
                    .OrderBy(item => item.rectTransform.anchoredPosition.x).ToArray();
                Assert.That(glyphs.Select(item => item.rectTransform.anchoredPosition.x), Is.EqualTo(new[] { -7.5f, 9f }));
                Assert.That(glyphs.All(item => !item.raycastTarget), Is.True);
            }
        }

        [Test]
        public void ReplayFooterKeepsItsHintAndTurnNumberWithinTheSourceBand()
        {
            WithInstance(Replay, new Vector2(2464, 1200), map =>
            {
                var progress = map.Require<GameText>("progress");
                var hint = map.Require<GameText>("stepHint");
                Assert.That(progress.rectTransform.anchoredPosition.y, Is.GreaterThan(hint.rectTransform.anchoredPosition.y));
                Assert.That(progress.rectTransform.rect.height, Is.EqualTo(39f));
                Assert.That(hint.rectTransform.rect.height, Is.GreaterThanOrEqualTo(hint.fontSize * 1.2f));
                Assert.That(hint.text, Does.Contain("\n"));
                hint.ForceMeshUpdate();
                Assert.That(hint.isTextOverflowing, Is.False, "The full replay hint must fit in the original two-line band.");
                CollectionAssert.AreEquivalent(new[] { "PreviousTurn", "Previous", "Pause", "Next", "NextTurn" },
                    map.Require<GameObject>("controls").GetComponentsInChildren<GameButton>(true).Select(button => button.name));
            });
        }

        [Test]
        public void RuntimeReplayHintKeepsClearOfTheArrowHitAreasAt1280()
        {
            WithInstance(Replay,new Vector2(1280,720),map=>
            {
                var parent=(RectTransform)map.transform.parent;
                var canvas=parent.gameObject.AddComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
                parent.sizeDelta=new Vector2(1280,720);
                var hint=map.Require<GameText>("stepHint");
                var text=Newtonsoft.Json.Linq.JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/BattleRecordText.json").text);
                hint.text=(string)text["rows"].Single(row=>(string)row["key"]=="record.replay.stepHint")["text"];
                Canvas.ForceUpdateCanvases();hint.ForceMeshUpdate(true,true);
                var visible=hint.textInfo.characterInfo.Take(hint.textInfo.characterCount).Where(character=>character.isVisible).ToArray();
                Assert.That(visible,Is.Not.Empty,"Measure actual glyph geometry rather than an empty unrendered label.");
                float right=visible.Max(character=>hint.rectTransform.TransformPoint(character.topRight).x);
                var corners=new Vector3[4];
                foreach(string key in new[]{"previousTurn","previous","pause","next","nextTurn"})
                {
                    ((RectTransform)map.Require<GameButton>(key).transform).GetWorldCorners(corners);
                    Assert.That(right,Is.LessThanOrEqualTo(corners.Min(point=>point.x)-8),"Replay hint intrudes on "+key);
                }
            });
        }

        [Test]
        public void ReplayControlsKeepTheirSharedButtonGuidAndBindings()
        {
            var map = Load(Replay);
            foreach (string key in new[] { "previousTurn", "previous", "pause", "next", "nextTurn" })
            {
                var button = map.Require<GameButton>(key);
                var source = PrefabUtility.GetCorrespondingObjectFromSource(button.gameObject);
                Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)), Is.EqualTo(ButtonPrefab), key);
                if(key=="pause")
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
