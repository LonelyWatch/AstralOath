#if UNITY_EDITOR
using System.Linq;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class CommerceCatalogTests
    {
        [Test]
        public void SixVoucherTiersChargeTheQuotedTokenCountWithAFirstOrderBonus()
        {
            var rows = JArray.Parse(AstralOath.Editor.NameFiles.ReadAllText("Config/Shop/Skystones.json"));
            Assert.That(rows.Count, Is.EqualTo(6));
            var quantities = new[] { 60, 155, 320, 990, 1800, 3800 };
            var prices = new[] { 6, 18, 30, 98, 168, 328 };
            Assert.That(rows.Select(row => (int)row["quantity"]), Is.EqualTo(quantities), "The actual native grid fills down two rows, then moves right.");
            for (int i = 0; i < rows.Count; i++)
            {
                Assert.That((int)rows[i]["price"], Is.EqualTo(prices[i]));
                Assert.That((int)rows[i]["bonusQuantity"], Is.EqualTo(quantities[i]));
                Assert.That((string)rows[i]["payment"], Is.EqualTo("exchange"));
                Assert.That((string)rows[i]["currency"], Is.EqualTo("voucher"));
            }
        }

        [Test]
        public void CurrentTiersAndTheArchivedThirtyStoneFixtureHaveTheirMatchingIllustration()
        {
            var prefab = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab");
            Assert.That(prefab, Is.Not.Null);
            var map = prefab.GetComponent<BindingMap>();
            using var data = new SerializedObject(map);
            var entries = data.FindProperty("entries");
            var keys = Enumerable.Range(0, entries.arraySize).Select(i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue).ToArray();
            int[] tiers = { 30, 60, 155, 320, 990, 1800, 3800 };
            string[] images = { "SkySmall", "SkyThree", "SkyPile", "SkyBag", "SkyCrate", "SkyCase", "SkyChest" };
            for (int i = 0; i < tiers.Length; i++)
            {
                string key = "art.skystones." + tiers[i];
                Assert.That(keys, Does.Contain(key));
                var sprite = map.Require<Image>(key).sprite;
                Assert.That(Assets.GetAssetPath(sprite), Is.EqualTo("Assets/Game/Modules/Shop/Res/Textures/Commerce/" + images[i] + ".png"));
            }
        }
    }
}
#endif
