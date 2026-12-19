using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class ShopStaticTests
    {
        [Test]
        public void ProductsHaveLocalNonBlockingLightAndSharedVoucherArtwork()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopItem.prefab");
            var map=prefab.GetComponent<BindingMap>();
            var effect=map.Require<RectTransform>("productLight");
            Assert.AreEqual(map.Require<Image>("icon").transform,effect.parent);
            var lights=effect.GetComponentsInChildren<Image>(true);
            Assert.GreaterOrEqual(lights.Length,4);
            Assert.True(lights.All(x=>x.sprite&&!x.raycastTarget&&x.maskable));
            var art=AssetDatabase.LoadAssetAtPath<AstralOath.Client.Home.RookieRewardArt>(
                "Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
            Assert.IsNotNull(art.Icon("voucher"));
            var window=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab");
            Assert.AreEqual(art.Icon("voucher"),window.GetComponent<BindingMap>().Require<Image>("art.voucher").sprite);
        }


        [Test]
        public void CashHeaderIncludesTheOriginalStaticDecoUnderTheAnimatedHighlight()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab");
            Assert.That(prefab, Is.Not.Null);
            var image = prefab.GetComponentsInChildren<Image>(true).SingleOrDefault(i => i.name == "SkyStoneDeco");
            Assert.That(image, Is.Not.Null, "shop_skystone_base_renew.csb has an ImageView deco as well as n_eff_skystone; the static Sky stone lettering cannot be replaced by an intermittent CFX highlight.");
            Assert.That(prefab.GetComponent<BindingMap>().Require<Image>("commerceMotionBase"), Is.SameAs(image));
            Assert.That(image.sprite, Is.Not.Null);
            string path = AssetDatabase.GetAssetPath(image.sprite);
            Assert.That(path, Is.EqualTo("Assets/Game/Modules/Shop/Res/Effects/Motion/SkyStoneDeco.png"));
            using var sha = SHA256.Create();
            Assert.That(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(),
                Is.EqualTo("1aae265b96ea01604f969ee45081bc360bc3509b08f77fd94b7119b11fff4600"));
            Assert.That(image.sprite.rect.size, Is.EqualTo(new Vector2(649, 117)));
            Assert.That(image.type, Is.EqualTo(Image.Type.Simple));
            Assert.That(image.color, Is.EqualTo(Color.white));
            Assert.That(image.raycastTarget, Is.False);
            Assert.That(image.material, Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Common/Res/Materials/SourceOverlay.mat")),
                "Normal translucent source ImageView uses the existing Cocos-style gamma overlay; do not reuse the additive CFX render-target material.");
            var animated = prefab.GetComponent<BindingMap>().Require<RawImage>("commerceMotion");
            Assert.That(image.transform.parent, Is.SameAs(animated.transform.parent));
            Assert.That(image.transform.GetSiblingIndex(), Is.LessThan(animated.transform.GetSiblingIndex()));
        }
    }
}
