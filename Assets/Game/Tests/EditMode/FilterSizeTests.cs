#if UNITY_EDITOR
using System;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class FilterSizeTests
    {
        const string FilterPath = "Assets/Game/Modules/Arena/Res/Prefab/HeroRosterFilter.prefab";
        GameObject container;
        FieldInfo fontField;
        MethodInfo builder;
        object previousFont;

        [SetUp]
        public void SetUp()
        {
            container = new GameObject("FilterSizeTest", typeof(RectTransform));
            fontField = typeof(ArenaUiBuilder).GetField("font", BindingFlags.Static | BindingFlags.NonPublic);
            builder = typeof(ArenaUiBuilder).GetMethod("BuildRosterEffectChoice", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(fontField, Is.Not.Null); Assert.That(builder, Is.Not.Null);
            previousFont = fontField.GetValue(null);
            fontField.SetValue(null, AssetDatabase.LoadAssetAtPath<GameObject>(FilterPath)
                .GetComponent<BindingMap>().Require<GameText>("sort_level_label").font);
        }

        [TearDown]
        public void TearDown()
        {
            if (fontField != null) fontField.SetValue(null, previousFont);
            if (container) Object.DestroyImmediate(container);
        }

        [Test]
        public void AContainerWithoutTheFixedGridOwnerCannotGenerateAnEffectChoice()
        {
            Reject(false);
        }

        [TestCase(0, 0, false)]
        [TestCase(300, 82.5f, false)]
        [TestCase(151.5f, 84, true)]
        public void UnknownOrOtherTemplateCellDimensionsAreRejectedBeforeAnyRowIsCreated(float width, float height, bool general)
        {
            Grid(new Vector2(width, height), general ? 2 : 4);
            Reject(general);
        }

        [TestCase(false, 2)]
        [TestCase(true, 4)]
        public void AColumnPolicyFromTheOtherTemplateCannotGenerateFixedEffectCells(bool general, int columns)
        {
            Grid(general ? new Vector2(300, 82.5f) : new Vector2(151.5f, 84), columns);
            Reject(general);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ADeclaredFixedGridRemainsValidBeforeItsContentRectangleHasBeenLaidOut(bool general)
        {
            var size = general ? new Vector2(300, 82.5f) : new Vector2(151.5f, 84);
            var content = (RectTransform)container.transform;
            content.anchorMin = content.anchorMax = Vector2.one * .5f;
            content.sizeDelta = Vector2.zero;
            Grid(size, general ? 2 : 4);
            Build(general);
            Assert.That(container.transform.childCount, Is.EqualTo(1));
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            var row = (RectTransform)content.GetChild(0);
            Assert.That(Vector2.Distance(row.rect.size, size), Is.LessThan(.005f),
                "The actual GridLayoutGroup declares the cell size even while content size is zero.");
            var check = row.GetComponent<BindingMap>().Require<Image>("check").rectTransform;
            Assert.That(check.anchorMin, Is.EqualTo(Vector2.one * .5f));
            Assert.That(check.anchorMax, Is.EqualTo(Vector2.one * .5f));
            Assert.That(Vector2.Distance(check.sizeDelta, general ? new Vector2(39, 49.5f) : new Vector2(40.905f, 50.4f)), Is.LessThan(.001f));
        }

        void Grid(Vector2 size, int columns)
        {
            var grid = container.AddComponent<GridLayoutGroup>();
            grid.cellSize = size;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = columns;
        }

        void Reject(bool general)
        {
            var error = Assert.Throws<TargetInvocationException>(() => Build(general));
            Assert.That(error.InnerException, Is.TypeOf<InvalidOperationException>());
            Assert.That(container.transform.childCount, Is.Zero,
                "Dimension ownership must be validated before creating any source row or graphics.");
        }

        void Build(bool general) => builder.Invoke(null,
            new object[] { (RectTransform)container.transform, "testEffect", "真实效果名", null, general });
    }
}
#endif
