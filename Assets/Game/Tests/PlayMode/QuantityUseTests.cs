#if UNITY_EDITOR
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class QuantityUseTests
    {
        [TestCase("Assets/Game/Modules/Home/Res/Prefab/EquipmentEnhancement.prefab", true)]
        [TestCase("Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab", false)]
        public void ConsumersEmbedTheSameQuantityPrefabWithOneSlider(string path, bool equipment)
        {
            var prefab = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, "The actual quantity consumer is missing: " + path);
            var map = prefab.GetComponent<BindingMap>();
            var data = new SerializedObject(map);
            var entries = data.FindProperty("entries");
            var index = Enumerable.Range(0, entries.arraySize).Where(i =>
                entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == "quantity").DefaultIfEmpty(-1).First();
            Assert.That(index, Is.GreaterThanOrEqualTo(0), "Consumer must use the shared quantity control, not inline duplicates.");
            var quantity = map.Require<BindingMap>("quantity");
            var source = global::UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(quantity.gameObject);
            Assert.That(global::AstralOath.Editor.NameAssetDb.GetAssetPath(source),
                Is.EqualTo("Assets/Game/Common/Res/Prefab/QuantitySelect.prefab"));
            Assert.That(prefab.GetComponentsInChildren<Slider>(true).Length, Is.EqualTo(1));
            if (!equipment) return;
            Assert.That(map.Require<Slider>("quantitySlider"), Is.SameAs(quantity.Require<Slider>("slider")));
            Assert.That(map.Require<GameText>("quantityCount"), Is.SameAs(quantity.Require<GameText>("count")));
            foreach (var pair in new[] { ("quantityMin", "minimum"), ("quantityMinus", "minus"), ("quantityPlus", "plus"), ("quantityMax", "maximum") })
                Assert.That(map.Require<GameButton>(pair.Item1), Is.SameAs(quantity.Require<GameButton>(pair.Item2)));
        }
    }
}
#endif
