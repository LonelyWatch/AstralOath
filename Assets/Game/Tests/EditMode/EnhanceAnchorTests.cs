#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine.UI;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class EnhanceAnchorTests
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/EquipmentEnhancement.prefab";
        const string Guid = "13c818b709820cb40b851e0c3ff4887d";
        static readonly string[] Center = { "905306648869308690", "1307821283268972388", "1568104031007597991", "7821649513994051939", "387640089265407725", "8632279173355867364", "954133605393673430", "598242383370141221" };
        static readonly string[] WidthFill = { "3211521482145619849", "4154205893987846149", "1102742826560959534", "7473539088587077893", "5264751307126906616", "3135976517867801674", "685468456581688821", "6939299011058864371", "5894593867640379172", "2170862667502545658" };
        static readonly string[] Background = { "5588311279811504144", "8510986448195464305" };
        const string Header = "6949804634616272550";

        [Test]
        public void NativeRolesUseDeclaredCanonicalAxes()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Page); Assert.That(source, Is.Not.Null);
            Assert.That(AssetDatabase.AssetPathToGUID(Page), Is.EqualTo(Guid));
            var targets = Center.Concat(WidthFill).Concat(Background).Append(Header).ToArray();
            Assert.That(targets.Distinct().Count(), Is.EqualTo(21));
            var found = new Dictionary<string, RectTransform>();
            foreach (var rect in source.GetComponentsInChildren<RectTransform>(true))
            {
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect, out string guid, out long id) || guid != Guid) continue;
                string key = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (targets.Contains(key)) found.Add(key, rect);
            }
            Assert.That(found.Keys, Is.EquivalentTo(targets), "Preserve all 21 page-local identities, including duplicate Ornament names.");
            var errors = new List<string>();
            foreach (var target in found)
            {
                Vector2 min, max;
                if (Center.Contains(target.Key)) min = max = Vector2.one * .5f;
                else if (WidthFill.Contains(target.Key)) { min = new Vector2(0, .5f); max = new Vector2(1, .5f); }
                else if (Background.Contains(target.Key)) { min = Vector2.zero; max = Vector2.one; }
                else { min = new Vector2(0, 1); max = Vector2.one; }
                if (!target.Value.anchorMin.Equals(min) || !target.Value.anchorMax.Equals(max))
                    errors.Add(target.Key + "/" + target.Value.name + " expected " + min + ".." + max + " actual " + target.Value.anchorMin + ".." + target.Value.anchorMax);
            }
            Assert.That(errors, Is.Empty, "Each page role must express its declared fixed/edge/stretch ownership.");

            // EnhanceQuantity replaced the old page-local count, slider and track with shared
            // instances. Check all three against their source instead of obsolete page file IDs.
            const string quantityPath = "Assets/Game/Common/Res/Prefab/QuantitySelect.prefab";
            var map = source.GetComponent<BindingMap>();
            var quantity = map.Require<BindingMap>("quantity");
            var count = map.Require<GameText>("quantityCount");
            var slider = map.Require<Slider>("quantitySlider");
            Assert.That(quantity.Require<GameText>("count"), Is.SameAs(count));
            Assert.That(quantity.Require<Slider>("slider"), Is.SameAs(slider));
            Assert.That(source.GetComponentsInChildren<Slider>(true), Is.EqualTo(new[] { slider }));
            var track = slider.transform.Find("Track") as RectTransform;
            Assert.That(track, Is.Not.Null);
            foreach (var rect in new[] { count.rectTransform, (RectTransform)slider.transform, track })
            {
                var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
                Assert.That(AssetDatabase.GetAssetPath(original), Is.EqualTo(quantityPath), rect.name);
                Assert.That(rect.anchorMin, Is.EqualTo(Vector2.one * .5f), rect.name);
                Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one * .5f), rect.name);
                Assert.That(rect.sizeDelta, Is.EqualTo(original.sizeDelta), rect.name);
            }
        }
    }
}
#endif
