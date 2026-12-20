#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class ArtifactCardTests
    {
        const string Card = "Assets/Game/Modules/Home/Res/Prefab/ArtifactInventoryCard.prefab";
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        [Test]
        public void ArtifactRankMatchesBagDetailInkAndWeightWithoutChangingCardSize()
        {
            var hero = AssetDatabase.LoadAssetAtPath<GameObject>(Hero).GetComponent<BindingMap>();
            var detail = hero.Require<GameText>("artifactLevel");
            var rank = hero.Require<GameObject>("artifactCard").GetComponent<BindingMap>()
                .Require<GameText>("artifactCardLimit");
            Assert.That(rank.font, Is.SameAs(detail.font));
            Assert.That(rank.fontStyle, Is.EqualTo(detail.fontStyle));
            Assert.That(rank.color, Is.EqualTo(detail.color));
            Assert.That(rank.fontSize, Is.EqualTo(31));
            foreach (var label in new[] { rank, detail })
            {
                Assert.That(label.font.name, Is.EqualTo("HeroLevelDigits"));
                Assert.That(label.fontSharedMaterial, Is.SameAs(label.font.material));
                Assert.That(label.fontStyle, Is.EqualTo(TMPro.FontStyles.Normal));
                Assert.That(label.color, Is.EqualTo(Color.white));
                var prefix = label.GetComponentInChildren<Image>(true);
                Assert.That(prefix, Is.Not.Null);
                Assert.That(SourceAssetKey.Of(prefix.sprite), Is.EqualTo("hero_lv_artiskill"));
                Assert.That(prefix.raycastTarget, Is.False);
                Assert.That(label.margin.x, Is.EqualTo(prefix.rectTransform.rect.width).Within(.01f));
            }
        }

        [Test]
        public void ArtifactSaleUsesSharedConfirmationInsideItsOwnBackdrop()
        {
            var hero = AssetDatabase.LoadAssetAtPath<GameObject>(Hero).GetComponent<BindingMap>();
            var backdrop = hero.Require<GameObject>("artifactConfirmation");
            var sale = hero.Require<BindingMap>("artifactSaleConfirm");
            Assert.That(sale.transform.parent, Is.EqualTo(backdrop.transform));
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(sale.gameObject),
                Is.EqualTo("Assets/Game/Common/Res/Prefab/SourceConfirmation.prefab"));
            Assert.That(sale.Require<Image>("surface").sprite, Is.Not.Null);
            Assert.That(sale.Require<GameButton>("cancel"), Is.Not.EqualTo(sale.Require<GameButton>("confirm")));
        }

        const string Guid = "35f96ec1b8b148a09f00b0b41639f72b";
        static readonly string[] Ids = { "8460181725071220463", "5817054145204919989", "3841520509544518159", "2566006554777833743", "5786059661843842025", "2466908548739232341", "7468003830332831198", "6844463060116178098", "3244853527493036562", "6854222783697687815", "9110523444194971628", "4236829848048789630", "8694863756156816814", "5442673372792283201", "234977357106015790", "3864315721708839290", "278171336986215359", "6897199113021175608", "4521463990125961075", "8626400767989037104", "5552194007680146467", "4911704724228046257", "8307292945229784394", "1045905164518877187", "564183081279032412" };
        [Test]
        public void ThreeNativeCardSourcesHaveExactOwnedRolesAndCanonicalAnchors()
        {
            var hero = AssetDatabase.LoadAssetAtPath<GameObject>(Hero).GetComponent<BindingMap>();
            var sources = new[] { AssetDatabase.LoadAssetAtPath<GameObject>(Card), hero.Require<GameObject>("artifactCard"), hero.Require<BindingMap>("artifactHeroEquipment").Require<GameObject>("row") };
            var errors = new List<string>();
            foreach (var source in sources)
            {
                var rects = new Dictionary<string, RectTransform>();
                foreach (var rect in source.GetComponentsInChildren<RectTransform>(true))
                {
                    var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
                    if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original ? original : rect, out string guid, out long id) && guid == Guid && Ids.Contains(id.ToString())) rects.Add(id.ToString(), rect);
                }
                Assert.That(rects.Keys, Is.EquivalentTo(Ids)); source.GetComponent<BindingMap>().Validate();
                var owners = source.GetComponents<LayoutGroup>().Where(owner => owner.GetType().FullName == "AstralOath.Client.Common.ArtifactCardLayout").ToArray();
                if (owners.Length != 1) errors.Add(source.name + " requires its inherited native25 owner.");
                else
                {
                    var owned = ((IEnumerable<RectTransform>)owners[0].GetType().GetProperty("OwnedRects").GetValue(owners[0])).ToArray();
                    if (owned.Length != 25 || !new HashSet<RectTransform>(owned).SetEquals(rects.Values)) errors.Add("Original25 owner references differ.");
                    owners[0].CalculateLayoutInputHorizontal(); owners[0].CalculateLayoutInputVertical();
                    if (owners[0].minWidth != 0 || owners[0].minHeight != 0 || owners[0].preferredWidth != 0 || owners[0].preferredHeight != 0 || owners[0].flexibleWidth != 0 || owners[0].flexibleHeight != 0) errors.Add("Native card owner cannot request parent space.");
                }
                foreach (var rect in rects)
                {
                    Vector2 min = Vector2.one * .5f, max = min;
                    if (rect.Key == "3864315721708839290") { min = Vector2.zero; max = Vector2.one; }
                    if (rect.Value.anchorMin != min || rect.Value.anchorMax != max) errors.Add(source.name + "/" + rect.Key + " retains undeclared fraction anchors.");
                }
            }
            Assert.That(errors, Is.Empty);
        }
    }
}
#endif
