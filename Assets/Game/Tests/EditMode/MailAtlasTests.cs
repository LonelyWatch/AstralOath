using System;
using System.Reflection;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor.Tests
{
    public sealed class MailAtlasTests
    {
        // 无参数，返回 void。四个实际入口应使用同一个无留白的知识罐，商品展示仍保留原始外边距。
        [Test]
        public void KnowledgeBottleHasOneSharedItemSpriteAcrossAllViews()
        {
            const string home = "Assets/Game/Modules/Home/Res/";
            var card = NameAssetDb.LoadAssetAtPath<global::AstralOath.Client.Home.RookieRewardArt>(
                home + "Attendance/RookieRewardArt.asset").Icon("bottle");
            var mail = NameAssetDb.LoadAssetAtPath<GameObject>(ArenaUiBuilder.MailWindowPath);
            var bag = NameAssetDb.LoadAssetAtPath<GameObject>(home + "Prefab/HeroInventory.prefab");
            var shop = NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab");
            Assert.That(card, Is.Not.Null);
            Assert.That(card.name, Is.EqualTo("KnowledgeBottle"));
            Assert.That(card.rect.size, Is.EqualTo(new Vector2(116, 128)));
            Assert.That(NameAssetDb.GetAssetPath(card), Is.EqualTo("Assets/Game/Common/Res/Textures/ItemIcon/ShopProductEf500B.png"));
            Assert.That(mail.GetComponent<BindingMap>().Require<Image>("art_bottle").sprite, Is.SameAs(card));
            Assert.That(bag.GetComponentsInChildren<Image>(true).Single(x => x.name == "Bottle").sprite, Is.SameAs(card));
            var shopItems = shop.GetComponentsInChildren<Image>(true);
            Assert.That(shopItems.Single(x => x.name == "RewardBottle").sprite, Is.SameAs(card));
            var product = shopItems.Single(x => x.name == "ShopProductEf500B").sprite;
            Assert.That(product.rect.size, Is.EqualTo(new Vector2(167, 158)));
            Assert.That(NameAssetDb.GetAssetPath(product), Is.EqualTo(NameAssetDb.GetAssetPath(card)));
            Assert.That(NameAssetDb.AssetPathToGUID(NameAssetDb.GetAssetPath(product)), Is.EqualTo("621fb8c90d3e446093188e89d53600f1"));
        }

        // 无参数，校验物品图标迁入共用目录后邮件作者工具仍可正确绑定奖励及货币。返回 void。
        [Test]
        public void MailAuthorKeepsCurrencyAndRewardsBindingsAcrossPhysicalFolders()
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var field = typeof(ArenaUiBuilder).GetField("font", flags);
            var previous = field.GetValue(null);
            RectTransform root = null;
            try
            {
                field.SetValue(null, NameAssetDb.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset"));
                var build = typeof(ArenaUiBuilder).GetMethod("BuildMailWindow", flags);
                root = (RectTransform)build.Invoke(null, null);
                var map = root.GetComponent<BindingMap>();
                foreach (string id in new[] { "to_crystal", "to_covenant", "to_epic", "to_galaxy", "to_goldtransmit", "to_mystic", "to_gold", "bottle", "charm_artifact_1" })
                {
                    var actual = map.Require<Image>("art_" + id).sprite;
                    var expected = id == "bottle"
                        ? NameAssetDb.LoadAllAssetsAtPath("Assets/Game/Common/Res/Textures/ItemIcon/ShopProductEf500B.png")
                            .OfType<Sprite>().SingleOrDefault(image => image.name == "KnowledgeBottle")
                        : NameAssetDb.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Mail/Res/Textures/" + id + ".png");
                    Assert.That(expected, Is.Not.Null, id + " source import must exist before authoring.");
                    Assert.That(actual, Is.SameAs(expected), id + " must retain its exact source identity in the real authored Mail view.");
                }
            }
            finally { if (root) UnityEngine.Object.DestroyImmediate(root.gameObject); field.SetValue(null, previous); }
        }
    }
}
