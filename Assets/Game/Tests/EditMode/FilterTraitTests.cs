#if UNITY_EDITOR
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;

namespace AstralOath.Client.Tests
{
    public sealed class FilterTraitTests
    {
        const string Source = "Assets/Game/Modules/Arena/Res/Prefab/HeroRosterFilter.prefab";

        [TestCase("element", 11)]
        [TestCase("class", 13)]
        [TestCase("rarity", 11)]
        public void AttributeArtworkUsesFixedUnitsAndEmptyOrAllLabelsFillTheirResponsiveSlots(string group, int expectedParts)
        {
            Assert.That(Check(AssetDatabase.LoadAssetAtPath<GameObject>(Source).GetComponent<BindingMap>(), group), Is.EqualTo(expectedParts));
        }

        [TestCase("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab", 1)]
        [TestCase("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab", 1)]
        [TestCase("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab", 3)]
        public void EverySavedHostInheritsTheSame35FixedAttributeInteriors(string path, int count)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            var maps = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<BindingMap>(true)
                .Where(map => PrefabUtility.GetCorrespondingObjectFromOriginalSource(map.gameObject) == source).ToArray();
            Assert.That(maps.Length, Is.EqualTo(count));
            foreach (var map in maps) Assert.That(new[] { "element", "class", "rarity" }.Sum(group => Check(map, group)), Is.EqualTo(35));
        }

        static int Check(BindingMap filter, string group)
        {
            int count = 0;
            var options = filter.Require<BindingMap>(group).Require<RectTransform>("options");
            foreach (Transform child in options)
            {
                var choice = child.GetComponent<BindingMap>();
                Assert.That(choice, Is.Not.Null);
                var selected = choice.Require<Image>("on").rectTransform;
                Fill(selected); // The selected state still belongs to the whole responsive slot.
                var icon = child.Find(NodeLabel.Path("Filter choice icon")) as RectTransform;
                if (icon)
                {
                    Fixed(icon);
                    Literal(icon, group == "rarity" ? new Vector2(18.9948f, 22.9025f) : new Vector2(62.6829f, 52.9620f),
                        group == "rarity" ? new Vector2(-8.0728f, 0) : Vector2.zero);
                    count++;
                }
                var label = choice.Require<GameText>("label").rectTransform;
                if (group == "rarity" && icon)
                {
                    Fixed(label); Literal(label, new Vector2(36.0901f, 71.5703f), new Vector2(18.0451f, 0));
                }
                else Fill(label); // All is centered; icon-only entries carry an empty full-slot label.
                count++;
            }
            return count;
        }

        static void Fixed(RectTransform rect)
        {
            Assert.That(rect.anchorMin, Is.EqualTo(Vector2.one * .5f), rect.name + " artwork must use fixed local units.");
            Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one * .5f), rect.name);
            Assert.That(rect.sizeDelta.x > 0 && rect.sizeDelta.y > 0, Is.True, rect.name);
        }

        static void Literal(RectTransform rect, Vector2 size, Vector2 position)
        {
            // Independent actual2464 Home/Tower measurements; never use the generator to calculate expected units.
            Assert.That(Vector2.Distance(rect.sizeDelta, size), Is.LessThan(.001f), rect.name + " size");
            Assert.That(Vector2.Distance(rect.anchoredPosition, position), Is.LessThan(.001f), rect.name + " position");
        }

        static void Fill(RectTransform rect)
        {
            Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero), rect.name + " fills its responsive owner.");
            Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one), rect.name);
            Assert.That(rect.offsetMin, Is.EqualTo(Vector2.zero), rect.name);
            Assert.That(rect.offsetMax, Is.EqualTo(Vector2.zero), rect.name);
        }
    }
}
#endif
