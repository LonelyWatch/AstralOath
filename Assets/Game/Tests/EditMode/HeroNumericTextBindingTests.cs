using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class HeroNumericTextBindingTests
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [TestCase(1, "1")]
        [TestCase(9, "9")]
        [TestCase(10, "10")]
        [TestCase(60, "60")]
        public void SharedLevelBadgeWritesItsBoundTextWithoutCreatingDigitNodes(int level, string expected)
        {
            using var surface = new TextSurface("Level badge");
            surface.Picture("frame");
            surface.Picture("element");
            var value = surface.Label("value");
            var map = surface.Bind();
            var show = typeof(HeroLevelBadgeBinder).GetMethod("Show", new[] { typeof(BindingMap), typeof(int) });
            Assert.That(show, Is.Not.Null, "The shared badge consumes one numeric GameText rather than a Sprite lookup.");
            int nodes = surface.NodeCount;
            for (int i = 0; i < 3; i++) show.Invoke(null, new object[] { map, level });
            Assert.That(value.text, Is.EqualTo(expected));
            Assert.That(value.enabled, Is.True);
            Assert.That(surface.NodeCount, Is.EqualTo(nodes));
        }

        [TestCase(0, "0")]
        [TestCase(1103, "1103")]
        [TestCase(1234567, "1234567")]
        public void CommonRosterPowerUsesItsTextAndReusesTheSameNodes(int power, string expected)
        {
            using var surface = RosterSurface();
            var map = surface.Bind();
            var card = new HeroRosterCard(map);
            int nodes = surface.NodeCount;
            card.DisplayPower("拉斯", null, null, null, 3, 9,15,true,true);
            Assert.That(map.Require<BindingMap>("skillPlus").gameObject.activeSelf, Is.True);
            card.DisplayPower("拉斯", null, null, null, 3, power);
            card.DisplayPower("拉斯", null, null, null, 3, power);
            Assert.That(map.Require<BindingMap>("skillPlus").gameObject.activeSelf, Is.False);
            Assert.That(map.Require<Image>("favorite").enabled||map.Require<Image>("representative").enabled,Is.False);
            Assert.That(map.Require<GameText>("power").text, Is.EqualTo(expected));
            Assert.That(map.Require<GameText>("power").enabled, Is.True);
            Assert.That(surface.NodeCount, Is.EqualTo(nodes));
        }

        [TestCase(1, "1")]
        [TestCase(123, "123")]
        public void ArenaRosterSpeedConsumesOneNumericText(int speed, string expected)
        {
            using var surface = RosterSurface();
            var map = surface.Bind();
            var artType = RequiredType("AstralOath.Client.Arena.ArenaDraftArt, AstralOath.Client.Arena");
            var choiceType = RequiredType("AstralOath.Client.Arena.ArenaDraftBinder+Choice, AstralOath.Client.Arena");
            var artwork = ScriptableObject.CreateInstance(artType);
            try
            {
                var choice = Activator.CreateInstance(choiceType, Instance, null,
                    new object[] { map, artwork, false, false, false, true, null }, CultureInfo.InvariantCulture);
                var hero = Activator.CreateInstance(artType.GetNestedType("Hero"));
                hero.GetType().GetField("Speed").SetValue(hero, speed);
                hero.GetType().GetField("Stars").SetValue(hero, 3);
                int nodes = surface.NodeCount;
                var set = choiceType.GetMethod("Set", Instance);
                for (int i = 0; i < 3; i++) set.Invoke(choice, new[] { (object)("hero-" + i), hero, false, true, false });
                Assert.That(map.Require<GameText>("speed").text, Is.EqualTo(expected));
                Assert.That(map.Require<GameText>("speed").enabled, Is.True);
                Assert.That(surface.NodeCount, Is.EqualTo(nodes));
            }
            finally { Object.DestroyImmediate(artwork); }
        }

        // 用真实背包行核对等级和满级字形。level（int）是英雄当前等级，expected（string）是位图字符，M 表示 Max。返回 void，字号、复用或显示不符时测试失败。
        [TestCase(1, "1")]
        [TestCase(9, "9")]
        [TestCase(10, "10")]
        [TestCase(60, "M")]
        public void InventoryBagLevelUsesOneTextForNumericAndMaximumLevels(int level, string expected)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            Assert.That(prefab, Is.Not.Null);
            var instance = Object.Instantiate(prefab.GetComponent<BindingMap>().Require<GameObject>("bagRow"));
            try
            {
                var map = instance.GetComponent<BindingMap>();
                var value = map.Require<GameText>("bagLevel");
                var cardType = typeof(HeroInventoryBinder).GetNestedType("Card", BindingFlags.NonPublic);
                var card = Activator.CreateInstance(cardType, Instance, null, new object[] { instance, false }, CultureInfo.InvariantCulture);
                var artScope=global::AstralOath.Editor.TestCharacterArt.Scope(instance);
                card.GetType().GetField("Images",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(card,new HeroArtImages(global::AstralOath.Editor.TestCharacterArt.Open(artScope),artScope));
                int nodes = instance.GetComponentsInChildren<Transform>(true).Length;
                var item = new HeroInventoryItem { instanceId = "hero", level = level, stars = 6 };
                for (int i = 0; i < 3; i++) cardType.GetMethod("Display", Instance).Invoke(card,
                    new object[] { item, "拉斯", "Lv." + level, null, null, null, false, 1103 });
                Assert.That(value.text, Is.EqualTo(expected));
                Assert.That(value.enabled, Is.True);
                var capture = Environment.GetEnvironmentVariable("ASTRAL_BAG_LEVEL_CAPTURE_DIR");
                if (!string.IsNullOrWhiteSpace(capture)) CaptureBagLevel(instance, capture, level);
                Assert.That(value.enableAutoSizing, Is.False);
                Assert.That(value.fontSize, Is.EqualTo(24f).Within(.01f), "等级数字和 Max 应与 Lv. 前缀保持相近的可见高度");
                item.level = 1;
                cardType.GetMethod("Display", Instance).Invoke(card,
                    new object[] { item, "拉斯", "Lv.1", null, null, null, false, 1103 });
                Assert.That(value.text, Is.EqualTo("1"));
                Assert.That(instance.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(nodes));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        // 将背包列表行按设计尺寸渲染。row（GameObject）为待测行实例，directory（string）为证据目录，level（int）为文件名中的等级。返回 void，输出 PNG 后释放相机和纹理。
        private static void CaptureBagLevel(GameObject row, string directory, int level)
        {
            const int width = 1680, height = 218, layer = 28;
            var canvas = new GameObject("Bag level canvas", typeof(RectTransform), typeof(Canvas));
            var camera = new GameObject("Bag level camera", typeof(Camera)).GetComponent<Camera>();
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(3, 6, 15, 255);
                camera.cullingMask = 1 << layer;
                camera.orthographic = true;
                camera.orthographicSize = height * .5f;
                camera.transform.position = Vector3.back * 10;
                camera.targetTexture = target;
                canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(width, height);
                row.transform.SetParent(canvas.transform, false);
                row.SetActive(true);
                foreach (var child in canvas.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = layer;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                System.IO.Directory.CreateDirectory(directory);
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory, $"bag-level-{level}.png"), image.EncodeToPNG());
            }
            finally
            {
                row.transform.SetParent(null, false);
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(canvas);
            }
        }

        [TestCase(7, "7")]
        [TestCase(70, "70")]
        public void HomeRankShowsItsExistingNumericText(int rank, string expected)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HomeWindow.prefab");
            var instance = Object.Instantiate(prefab);
            try
            {
                var view = new HomeWindow();
                typeof(UIBaseView).GetMethod("Attach", Instance).Invoke(view, new object[] { instance });
                int nodes = instance.GetComponentsInChildren<Transform>(true).Length;
                var show = typeof(HomeWindow).GetMethod("ShowRank", Instance);
                for (int i = 0; i < 3; i++) show.Invoke(view, new object[] { (int?)rank });
                var value = instance.GetComponent<BindingMap>().Require<GameText>("profileRank");
                Assert.That(value.text, Is.EqualTo(expected));
                Assert.That(value.enabled, Is.True);
                Assert.That(instance.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(nodes));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [TestCase(3, "+3")]
        [TestCase(15, "+15")]
        public void EnhancementBadgeUsesItsExistingTextWithoutABitmapNumberDependency(int enhancement, string expected)
        {
            using var surface = new TextSurface("Enhancement badge");
            surface.Picture("mark");
            surface.Picture("normalPlate");
            surface.Picture("maximumPlate");
            var label = surface.Label("label");
            surface.Reference("sourceGroup", surface.Root.transform);
            surface.Reference("scaleLayout", surface.Root.AddComponent<AuthoredHeightLayout>());
            var binder = new NotificationBadgeBinder(surface.Bind());
            int nodes = surface.NodeCount;
            binder.Set(false, enhancement);
            binder.Set(false, enhancement);
            Assert.That(label.text, Is.EqualTo(expected));
            Assert.That(label.enabled, Is.True);
            binder.Set(true);
            Assert.That(label.text, Is.Empty);
            Assert.That(label.enabled, Is.False);
            binder.Set(false, enhancement);
            Assert.That(label.text, Is.EqualTo(expected));
            Assert.That(surface.NodeCount, Is.EqualTo(nodes));
        }

        [TestCase(1, "1")]
        [TestCase(60, "60")]
        public void BattleHudLevelUsesOneTextWithAnExplicitFontAndReusesIt(int level, string expected)
        {
            var type = RequiredType("AstralOath.Client.BattleScene.BattleUnitLevelBadge, AstralOath.Client.BattleScene");
            var constructor = type.GetConstructor(Instance, null, new[] { typeof(Image), typeof(TMP_FontAsset) }, null);
            Assert.That(constructor, Is.Not.Null, "HUD level rendering takes an explicit numeric font, not a Sprite digit bank.");
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EquipmentEnhancementDigits.asset");
            Assert.That(font, Is.Not.Null);
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("HUD level"), typeof(RectTransform), typeof(Image));
            IDisposable binder = null;
            try
            {
                var preview = root.GetComponent<Image>();
                binder = (IDisposable)constructor.Invoke(new object[] { preview, font });
                var show = type.GetMethod("Show", Instance);
                show.Invoke(binder, new object[] { level });
                int nodes = root.GetComponentsInChildren<Transform>(true).Length;
                show.Invoke(binder, new object[] { 9 });
                show.Invoke(binder, new object[] { level });
                var values = root.GetComponentsInChildren<GameText>(true);
                Assert.That(values.Length, Is.EqualTo(1));
                Assert.That(values[0].text, Is.EqualTo(expected));
                Assert.That(values[0].font, Is.SameAs(font));
                Assert.That(root.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(nodes));
                Assert.That(root.GetComponentsInChildren<Image>(true).Length, Is.EqualTo(1),
                    "Only the authored placeholder image remains; runtime adds no per-digit Images.");
                binder.Dispose();
                binder = null;
                Assert.That(preview.enabled, Is.True, "Disposal restores the owned placeholder.");
            }
            finally { binder?.Dispose(); Object.DestroyImmediate(root); }
        }

        private static Type RequiredType(string name)
        {
            var type = Type.GetType(name);
            Assert.That(type, Is.Not.Null, name);
            return type;
        }

        private static TextSurface RosterSurface()
        {
            var surface = new TextSurface("Roster card");
            surface.Button("button");
            foreach (string key in new[] { "portrait", "selection", "guard", "mark", "filled", "element", "role", "dim",
                         "pickedIcon", "bannedIcon", "baseStar", "favorite", "favoritePlate", "representative" }) surface.Picture(key);
            var badge=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Common/Res/Prefab/NotificationBadge.prefab"),surface.Root.transform,false);
            surface.Reference("skillPlus",badge.GetComponent<BindingMap>());
            for (int i = 0; i < 6; i++) surface.Picture("star" + i);
            foreach (string key in new[] { "name", "stars", "state", "rosterLevel", "power", "speed" }) surface.Label(key);
            return surface;
        }

        private sealed class TextSurface : IDisposable
        {
            internal readonly GameObject Root;
            private readonly Dictionary<string, Object> entries = new Dictionary<string, Object>();
            internal TextSurface(string name) => Root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(name), typeof(RectTransform), typeof(BindingMap));
            internal int NodeCount => Root.GetComponentsInChildren<Transform>(true).Length;
            internal Image Picture(string key) => Child<Image>(key);
            internal GameText Label(string key) => Child<GameText>(key);
            internal GameButton Button(string key) => Child<GameButton>(key);
            internal void Reference(string key, Object value) => entries.Add(key, value);
            private T Child<T>(string key) where T : Component
            {
                var child = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(key), typeof(RectTransform));
                child.transform.SetParent(Root.transform, false);
                var component = child.AddComponent<T>();
                entries.Add(key, component);
                return component;
            }
            internal BindingMap Bind()
            {
                var map = Root.GetComponent<BindingMap>();
                var serialized = new SerializedObject(map);
                var bindings = serialized.FindProperty("entries");
                bindings.arraySize = entries.Count;
                int i = 0;
                foreach (var pair in entries)
                {
                    var entry = bindings.GetArrayElementAtIndex(i++);
                    entry.FindPropertyRelative("key").stringValue = pair.Key;
                    entry.FindPropertyRelative("component").objectReferenceValue = pair.Value;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                return map;
            }
            public void Dispose() => Object.DestroyImmediate(Root);
        }
    }
}
#endif
