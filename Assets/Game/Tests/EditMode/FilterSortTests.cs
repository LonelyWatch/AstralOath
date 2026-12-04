#if UNITY_EDITOR
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;

namespace AstralOath.Client.Tests
{
    public sealed class FilterSortTests
    {
        const string Source = "Assets/Game/Modules/Arena/Res/Prefab/HeroRosterFilter.prefab";
        static readonly string[] Main = { "stars", "level", "name", "bond", "imprint", "acquired" };
        static readonly string[] Ability = { "power", "attack", "defense", "health", "speed", "critChance", "critDamage", "effectiveness", "resistance" };

        [TestCase(false, 18)]
        [TestCase(true, 36)]
        public void SortInteriorsUseNativeRelativeRails(bool ability, int count)
        {
            Assert.That(Check(AssetDatabase.LoadAssetAtPath<GameObject>(Source).GetComponent<BindingMap>(), ability), Is.EqualTo(count));
        }

        [TestCase("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab", 1)]
        [TestCase("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab", 1)]
        [TestCase("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab", 3)]
        public void AllSavedSortVariantsInheritTheFull54PartContractIncludingPotionArrowOverrides(string path, int count)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            var maps = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<BindingMap>(true)
                .Where(map => PrefabUtility.GetCorrespondingObjectFromOriginalSource(map.gameObject) == source).ToArray();
            Assert.That(maps.Length, Is.EqualTo(count));
            foreach (var map in maps) Assert.That(Check(map, false) + Check(map, true), Is.EqualTo(54));
        }

        static int Check(BindingMap map, bool ability)
        {
            int count = 0;
            var entries = new UnityEditor.SerializedObject(map).FindProperty("entries");
            bool awakening = Enumerable.Range(0, entries.arraySize).Any(index => entries.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue == "sort_element");
            bool potion = !map.Require<GameButton>("showAbility").gameObject.activeSelf;
            foreach (string slot in ability ? Ability : Main)
            {
                string key = awakening ? slot == "stars" ? "element" : slot == "level" ? "class" : slot : slot;
                var row = map.Require<GameButton>("sort_" + key).GetComponent<RectTransform>();
                var label = map.Require<GameText>("sort_" + key + "_label").rectTransform;
                var up = map.Require<Image>("sort_" + key + "_up").rectTransform;
                var down = map.Require<Image>("sort_" + key + "_down").rectTransform;
                var textRail = row.Find("LabelRail").GetComponent<HorizontalLayoutGroup>();
                var arrowRail = row.Find("ArrowRail").GetComponent<HorizontalLayoutGroup>();
                Assert.That(textRail && arrowRail, Is.True);
                Assert.That(label.parent, Is.SameAs(textRail.transform.Find("Slot")));
                Assert.That(up.parent, Is.SameAs(down.parent), "Directions must overlay in one shared body.");
                Assert.That(up.parent, Is.SameAs(arrowRail.transform.Find("Slot/Body")));
                Weight(textRail.transform.Find("LeftGap"), true, ability ? 21 : 5);
                Weight(textRail.transform.Find("Slot"), true, ability ? 47 : 67);
                Weight(textRail.transform.Find("RightGap"), true, ability ? 32 : 28);
                foreach (var value in new[] { ("LeftGap", potion ? 64f : 69f), ("Slot", potion ? 32f : 25f), ("RightGap", potion ? 4f : 6f) })
                    Weight(arrowRail.transform.Find(value.Item1), true, value.Item2);
                Assert.That(arrowRail.transform.Find("Slot").GetComponent<VerticalLayoutGroup>(), Is.Not.Null);
                foreach (var value in new[] { ("TopGap", potion ? 8f : 14f), ("Body", potion ? 84f : 72f), ("BottomGap", potion ? 8f : 14f) })
                    Weight(arrowRail.transform.Find("Slot/" + value.Item1), false, value.Item2);
                foreach (var part in new[] { label, up, down }) { Fill(part); count++; }
                if (!ability) continue;
                var icon = map.Require<Image>("sort_" + key + "_icon").rectTransform;
                Assert.That(icon.parent, Is.SameAs(row.Find("IconRail/Slot/Body")));
                Assert.That(row.Find("IconRail").GetComponent<HorizontalLayoutGroup>(), Is.Not.Null);
                Weight(row.Find("IconRail/LeftGap"), true, 45);
                Weight(row.Find("IconRail/Slot"), true, 130);
                Weight(row.Find("IconRail/RightGap"), true, 825);
                Weight(row.Find("IconRail/Slot/TopGap"), false, 16);
                Weight(row.Find("IconRail/Slot/Body"), false, 68);
                Weight(row.Find("IconRail/Slot/BottomGap"), false, 16);
                Fill(icon); count++;
                Assert.That(row.GetComponents<LayoutGroup>(), Is.Empty, "Internal rails own layout; the responsive outer row does not change.");
            }
            return count;
        }
        static void Weight(Transform child, bool horizontal, float expected)
        {
            Assert.That(child, Is.Not.Null);
            var element = child.GetComponent<LayoutElement>();
            Assert.That(element, Is.Not.Null);
            Assert.That(horizontal ? element.flexibleWidth : element.flexibleHeight, Is.EqualTo(expected));
            Assert.That(element.minWidth == 0 && element.minHeight == 0 && element.preferredWidth == 0 && element.preferredHeight == 0, Is.True);
        }
        static void Fill(RectTransform rect)
        {
            Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero)); Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(rect.offsetMin, Is.EqualTo(Vector2.zero)); Assert.That(rect.offsetMax, Is.EqualTo(Vector2.zero));
        }
    }
}
#endif
