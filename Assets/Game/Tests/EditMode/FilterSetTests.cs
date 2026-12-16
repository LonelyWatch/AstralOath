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
    public sealed class FilterSetTests
    {
        const string Source = "Assets/Game/Common/Res/Prefab/HeroRosterFilter.prefab";
        static readonly string[] Sets = { "attack", "defense", "health", "speed", "critical", "destruction", "hit", "resistance",
            "lifesteal", "counter", "unity", "immunity", "rage", "penetration", "revenge", "injury", "protection", "torrent", "riposte", "revenant" };

        [Test]
        public void SetArtworkUsesFixedUnitsInsideTheExistingFlexibleTwoColumnRows()
        {
            Check(AssetDatabase.LoadAssetAtPath<GameObject>(Source).GetComponent<BindingMap>());
        }

        [TestCase("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab", 1)]
        [TestCase("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab", 1)]
        [TestCase("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab", 3)]
        public void EverySavedInstanceKeepsFixedSetArtworkAndFlexibleText(string path, int expectedCount)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            if (path.EndsWith("/ArenaTower.prefab", System.StringComparison.Ordinal))
                source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/TeamFormation.prefab")
                    .GetComponent<BindingMap>().Require<BindingMap>("filters").gameObject;
            var maps = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<BindingMap>(true)
                .Where(map => PrefabUtility.GetCorrespondingObjectFromOriginalSource(map.gameObject) == source).ToArray();
            Assert.That(maps.Length, Is.EqualTo(expectedCount));
            foreach (var map in maps) Check(map);
        }

        static void Check(BindingMap map)
        {
            foreach (string key in Sets)
            {
                var row = map.Require<GameButton>("set." + key).GetComponent<RectTransform>();
                Assert.That(row.GetComponent<LayoutElement>().flexibleWidth, Is.EqualTo(1));
                Assert.That(row.parent.GetComponent<LayoutElement>().preferredHeight, Is.EqualTo(72));
                var pair = row.parent.GetComponent<HorizontalLayoutGroup>();
                Assert.That(pair.childControlWidth && pair.childControlHeight && pair.childForceExpandWidth && pair.childForceExpandHeight, Is.True);
                Assert.That(pair.spacing, Is.EqualTo(10));
                foreach (string name in new[] { "Set checkbox", "Set selected", "Set icon" })
                {
                    var graphic = row.GetComponentsInChildren<Image>(true).Single(image => image.name == NodeLabel.Path(name)).rectTransform;
                    Assert.That(graphic.anchorMin, Is.EqualTo(graphic.anchorMax), key + "/" + name + " must have fixed design size.");
                    foreach (float value in new[] { graphic.anchorMin.x, graphic.anchorMin.y })
                        Assert.That(new[] { 0f, .5f, 1f }.Contains(value), Is.True, key + "/" + name);
                    Assert.That(graphic.sizeDelta.x > 0 && graphic.sizeDelta.y > 0, Is.True, key + "/" + name);
                    // Independent literals from the actual Home/Tower2464x1200 reference cell; never freeze the row width.
                    bool icon = name == "Set icon";
                    Assert.That(graphic.anchorMin, Is.EqualTo(new Vector2(0, .5f)), key + "/" + name);
                    Assert.That(Vector2.Distance(graphic.sizeDelta, new Vector2(icon ? 52.4451f : 45.8895f, 47.52f)), Is.LessThan(.001f));
                    Assert.That(Vector2.Distance(graphic.anchoredPosition, new Vector2(icon ? 80.8528f : 32.5597f, 0)), Is.LessThan(.001f));
                }
                var label = row.GetComponentInChildren<GameText>(true).rectTransform;
                Assert.That(label.anchorMin, Is.EqualTo(Vector2.zero), key + " label uses the remaining cell width.");
                Assert.That(label.anchorMax, Is.EqualTo(Vector2.one), key + " label uses the remaining cell width.");
                Assert.That(label.offsetMin.x, Is.GreaterThan(0));
                Assert.That(label.offsetMax.x, Is.LessThanOrEqualTo(0));
                Assert.That(Vector2.Distance(label.offsetMin, new Vector2(113.6310f, 0)), Is.LessThan(.001f));
                Assert.That(Vector2.Distance(label.offsetMax, new Vector2(-8.7409f, 0)), Is.LessThan(.001f));
            }
        }
    }
}
#endif
