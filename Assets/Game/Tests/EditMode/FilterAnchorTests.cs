#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;

namespace AstralOath.Client.Tests
{
    public sealed class FilterAnchorTests
    {
        const string FilterPath = "Assets/Game/Modules/Arena/Res/Prefab/HeroRosterFilter.prefab";
        const string FilterGuid = "35a816b11720e7641839f3379fefda41";

        [TestCase("enhance")]
        [TestCase("weaken")]
        [TestCase("general")]
        public void SavedEffectCellsExpressTheirFixedGridGeometryWithoutFractionalAnchors(string group)
        {
            Assert.That(AssetDatabase.AssetPathToGUID(FilterPath), Is.EqualTo(FilterGuid));
            CheckGroup(AssetDatabase.LoadAssetAtPath<GameObject>(FilterPath).GetComponent<BindingMap>(), group);
        }

        [TestCase("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab", 1)]
        [TestCase("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab", 1)]
        [TestCase("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab", 3)]
        public void EverySavedHostInheritsTheSameFixedEffectCells(string path, int expectedInstances)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(FilterPath);
            var host = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var filters = host.GetComponentsInChildren<BindingMap>(true).Where(map =>
                PrefabUtility.GetCorrespondingObjectFromOriginalSource(map.gameObject) == source).ToArray();
            Assert.That(filters.Length, Is.EqualTo(expectedInstances), path);
            foreach (var filter in filters)
                foreach (string group in new[] { "enhance", "weaken", "general" }) CheckGroup(filter, group);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TheActualChoiceGeneratorKeepsFixedGeometryForFutureRegeneration(bool general)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(FilterPath).GetComponent<BindingMap>();
            var fontField = typeof(ArenaUiBuilder).GetField("font", BindingFlags.Static | BindingFlags.NonPublic);
            var builder = typeof(ArenaUiBuilder).GetMethod("BuildRosterEffectChoice", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(fontField, Is.Not.Null); Assert.That(builder, Is.Not.Null);
            object previousFont = fontField.GetValue(null);
            var parent = new GameObject("FilterCellTest", typeof(RectTransform));
            try
            {
                // Keep this positive generation fixture faithful to its actual source owner.
                var grid = parent.AddComponent<GridLayoutGroup>();
                grid.cellSize = general ? new Vector2(300, 82.5f) : new Vector2(151.5f, 84);
                grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                grid.constraintCount = general ? 2 : 4;
                fontField.SetValue(null, source.Require<GameText>("sort_level_label").font);
                var icon = source.Require<BindingMap>("enhance").Require<RectTransform>("options")
                    .GetComponentsInChildren<Image>(true).First(image => image.sprite &&
                        NodeLabel.Original(image.name) == "Filter choice icon").sprite;
                builder.Invoke(null, new object[] { (RectTransform)parent.transform, "testEffect", "真实效果名", icon, general });
                CheckChoice(parent.transform.GetChild(0).GetComponent<BindingMap>(), general);
            }
            finally
            {
                fontField.SetValue(null, previousFont);
                Object.DestroyImmediate(parent);
            }
        }

        static void CheckGroup(BindingMap filter, string group)
        {
            bool general = group == "general";
            var content = filter.Require<BindingMap>(group).Require<RectTransform>("options");
            var grid = content.GetComponent<GridLayoutGroup>();
            Assert.That(grid, Is.Not.Null, group);
            Assert.That(grid.cellSize, Is.EqualTo(general ? new Vector2(300, 82.5f) : new Vector2(151.5f, 84)));
            Assert.That(grid.constraintCount, Is.EqualTo(general ? 2 : 4));
            Assert.That(grid.spacing, Is.EqualTo(Vector2.zero));
            foreach (Transform child in content) CheckChoice(child.GetComponent<BindingMap>(), general);
        }

        static void CheckChoice(BindingMap choice, bool general)
        {
            Assert.That(choice, Is.Not.Null);
            var box = (RectTransform)choice.transform.Find(NodeLabel.Path("Effect checkbox"));
            var check = choice.Require<Image>("check").rectTransform;
            // Literals come from the existing fixed GridLayoutGroup cells, independently of the generator.
            var checkSize = general ? new Vector2(39, 49.5f) : new Vector2(40.905f, 50.4f);
            var checkPosition = new Vector2(general ? -128.1f : -29.5425f, 0);
            Fixed(box, checkSize, checkPosition); Fixed(check, checkSize, checkPosition);
            var icon = choice.transform.Find(NodeLabel.Path("Filter choice icon"));
            if (icon) Fixed((RectTransform)icon, general ? new Vector2(96, 49.5f) : new Vector2(48.48f, 50.4f),
                new Vector2(general ? 63 : 31.815f, 0));
            var label = choice.Require<GameText>("label").rectTransform;
            if (general) Fixed(label, new Vector2(243, 82.5f), new Vector2(24, 0));
            else Fill(label);
            Fill(choice.Require<Image>("on").rectTransform);
        }

        static void Fixed(RectTransform rect, Vector2 size, Vector2 position)
        {
            Assert.That(rect, Is.Not.Null);
            Assert.That(rect.anchorMin, Is.EqualTo(Vector2.one * .5f), rect.name);
            Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one * .5f), rect.name);
            Assert.That(rect.pivot, Is.EqualTo(Vector2.one * .5f), rect.name);
            Assert.That(Vector2.Distance(rect.sizeDelta, size), Is.LessThan(.001f), rect.name + " size");
            Assert.That(Vector2.Distance(rect.anchoredPosition, position), Is.LessThan(.001f), rect.name + " position");
        }

        static void Fill(RectTransform rect)
        {
            Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero), rect.name);
            Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one), rect.name);
            Assert.That(rect.offsetMin, Is.EqualTo(Vector2.zero), rect.name);
            Assert.That(rect.offsetMax, Is.EqualTo(Vector2.zero), rect.name);
        }
    }
}
#endif
