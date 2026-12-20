using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class QuantityAuthorTests
    {
        static readonly string[] Aliases = { "quantitySlider", "quantityCount", "quantityMin", "quantityMinLabel",
            "quantityMinus", "quantityMinusLabel", "quantityPlus", "quantityPlusLabel", "quantityMax", "quantityMaxLabel" };

        [Test]
        public void SharedAndSweepSlidersFillFromLeftWithAThinTrackBorder()
        {
            var common = NameAssetDb.LoadAssetAtPath<GameObject>(QuantityUiBuilder.PrefabPath).GetComponent<BindingMap>();
            var dungeon = NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab");
            var sweep = dungeon.GetComponent<BindingMap>().Require<BindingMap>("sweepPanel").Require<BindingMap>("quantity");
            foreach (var map in new[] { common, sweep })
            {
                var slider = map.Require<Slider>("slider");
                Assert.That(slider.fillRect, Is.Not.Null, map.name);
                var fill = slider.fillRect.GetComponent<Image>();
                Assert.That(fill.sprite.name, Is.EqualTo("SliderProgress"));
                Assert.That(fill.type, Is.EqualTo(Image.Type.Filled));
                Assert.That(fill.fillMethod, Is.EqualTo(Image.FillMethod.Horizontal));
                Assert.That(fill.fillOrigin, Is.EqualTo((int)Image.OriginHorizontal.Left));
                var track = slider.fillRect.parent.GetComponent<Image>();
                Assert.That(track.type, Is.EqualTo(Image.Type.Sliced));
                Assert.That(track.sprite.border.y / track.pixelsPerUnitMultiplier, Is.EqualTo(1));
                Assert.That(track.raycastTarget, Is.False);
            }
        }

        [Test]
        public void ReconfigureRepairsOnlyOwnedAliasesAfterSharedSourceRefresh()
        {
            WithRoot(map =>
            {
                EnhanceQuantity.Configure(map);
                var quantity = map.Require<BindingMap>("quantity");
                var rect = (RectTransform)quantity.transform;
                var geometry = (rect.anchorMin, rect.anchorMax, rect.pivot, rect.anchoredPosition, rect.sizeDelta, rect.localScale, rect.localRotation);
                var original = Bindings(map);
                var count = map.GetComponentsInChildren<Transform>(true).Length;
                foreach (string alias in Aliases) Set(map, alias, null);
                Assert.Throws<InvalidOperationException>(() => map.Validate(), "The fixture preserves the actual stale alias failure.");

                Assert.DoesNotThrow(() => EnhanceQuantity.Configure(map));
                Assert.That(map.Require<BindingMap>("quantity"), Is.SameAs(quantity));
                Assert.That((rect.anchorMin, rect.anchorMax, rect.pivot, rect.anchoredPosition, rect.sizeDelta, rect.localScale, rect.localRotation), Is.EqualTo(geometry));
                Assert.That(map.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(count));
                Assert.That(map.GetComponentsInChildren<Slider>(true).Length, Is.EqualTo(1));
                var repaired = Bindings(map);
                Assert.That(repaired.Keys, Is.EquivalentTo(original.Keys));
                foreach (var entry in original) Assert.That(repaired[entry.Key], Is.SameAs(entry.Value), entry.Key);
                EnhanceQuantity.Configure(map);
                foreach (var entry in repaired) Assert.That(Bindings(map)[entry.Key], Is.SameAs(entry.Value), entry.Key);
            });
        }

        [Test]
        public void ReconfigureStillRejectsMissingUnownedBindings()
        {
            WithRoot(map =>
            {
                EnhanceQuantity.Configure(map);
                var original = Bindings(map);
                string unowned = original.Keys.First(key => key != "quantity" && !Aliases.Contains(key));
                Set(map, unowned, null);
                Assert.Throws<InvalidOperationException>(() => EnhanceQuantity.Configure(map));
                Assert.That(Bindings(map)[unowned], Is.Null);
            });
        }

        static void WithRoot(Action<BindingMap> run)
        {
            var root = NamePrefabs.LoadPrefabContents(EnhanceQuantity.Path);
            try { run(root.GetComponent<BindingMap>()); }
            finally { NamePrefabs.UnloadPrefabContents(root); }
        }

        static Dictionary<string, Object> Bindings(BindingMap map)
        {
            using var data = new SerializedObject(map);
            var entries = data.FindProperty("entries");
            return Enumerable.Range(0, entries.arraySize).ToDictionary(
                i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue,
                i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("component").objectReferenceValue);
        }

        static void Set(BindingMap map, string key, Object value)
        {
            using var data = new SerializedObject(map);
            var entries = data.FindProperty("entries");
            int index = Enumerable.Range(0, entries.arraySize).Single(i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == key);
            entries.GetArrayElementAtIndex(index).FindPropertyRelative("component").objectReferenceValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
