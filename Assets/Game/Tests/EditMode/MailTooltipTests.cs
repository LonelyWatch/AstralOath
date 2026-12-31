using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Mail;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class MailTooltipTests
    {
        // 无参数，返回 void。确认邮件展示冻结的装备介绍，普通奖励不受无关装备字段影响。
        [Test]
        public void MailGearTooltipUsesFrozenDescription()
        {
            var reward = Newtonsoft.Json.JsonConvert.DeserializeObject<MailReward>(
                @"{""kind"":""equipment"",""key"":""mail_0123456789abcdef0123456789abcdef"",""equipment"":{""displayDescription"":""纪念装备说明""}}");
            Assert.That(MailItemDescriptions.GetDescription(reward), Is.EqualTo("纪念装备说明"));
            reward.kind = "energy";
            Assert.That(MailItemDescriptions.GetDescription(reward), Is.EqualTo(RewardItemText.Description("energy")));
        }

        // 核对邮件和其他界面的同一物品是否使用相同图像与说明。
        // 参数 alias 为邮件图标名，source 为已核验的资源路径，key 为物品标识，description 为简中文案。返回 void，差异由断言报告。
        [TestCase("ToGoldtransmit","Common/Res/Textures/ItemIcon/TokenHero2.png","goldTransmitStones","用于缔结新缘分的神秘灵魂结晶。")]
        [TestCase("ToEpic","Modules/Home/Res/Textures/Rookie/Icons/TicketRare2.png","epicBookmarks","可展现镌刻于继承者记忆中的英雄史诗的书签")]
        public void MailTokensMatchTheirInventoryArtAndText(string alias,string source,string key,string description)
        {
            byte[] actual=global::System.IO.File.ReadAllBytes("Assets/Game/Common/Res/Textures/ItemIcon/"+alias+".png");
            CollectionAssert.AreEqual(global::System.IO.File.ReadAllBytes("Assets/Game/"+source),actual);
            Assert.That(MailItemDescriptions.GetDescription(new MailReward{kind="currency",key=key}),Is.EqualTo(description));
        }

        // 核对月光自选箱在邮件、背包和奖励中的原图、背景与说明。无参数，返回 void，任一引用不符时断言失败。
        [Test]
        public void MoonlightChoiceUsesTheSharedFiveStarBook()
        {
            var catalog = Newtonsoft.Json.Linq.JObject.Parse(global::AstralOath.Editor.NameFiles.ReadAllText("Config/Mail/Catalog.json"));
            var reward = catalog["resources"].ToObject<MailReward[]>().Single(r => r.key == "moonlight_hero_choice");
            Assert.That(reward.name, Is.EqualTo("5★月光英雄自选箱"));
            Assert.That(reward.icon, Is.EqualTo("sp_heromselect_3"));
            var art = AssetDatabase.LoadAssetAtPath<Home.RookieRewardArt>("Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
            var icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/ItemIcon/SpHeromselect3.png");
            var frame = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/ItemCard/ItembgStuff5.png");
            Assert.That(icon, Is.Not.Null);
            Assert.That(art.items.Single(item => item.key == reward.icon).icon, Is.SameAs(icon));
            Assert.That(art.quality[ItemFrames.Grade(reward.key) - 1], Is.SameAs(frame));
            Assert.That(MailItemDescriptions.GetKind(reward), Is.Not.Empty);
            Assert.That(MailItemDescriptions.GetDescription(reward), Does.Contain("5★月光英雄"));
        }

        [Test]
        public void DailyQuestRewardsResolveTheirOriginalSpritesAndInspectionText()
        {
            var catalog = Newtonsoft.Json.Linq.JObject.Parse(global::AstralOath.Editor.NameFiles.ReadAllText("Config/Mail/DailyQuest.json"));
            var art = AssetDatabase.LoadAssetAtPath<Home.RookieRewardArt>("Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
            var mail = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab").GetComponent<BindingMap>();
            var rewards = catalog["rewards"].ToObject<MailReward[]>();
            Assert.That(rewards.Select(r => r.key), Is.EqualTo(new[] { "friendship", "gold", "skystones", "bookmarks", "silverTransmitStones", "goldTransmitStones" }));
            foreach (var reward in rewards)
            {
                Assert.That(MailItemDescriptions.GetKind(reward), Is.Not.Empty, reward.key);
                Assert.That(MailItemDescriptions.GetDescription(reward), Is.Not.Empty, reward.key);
                var sprite = art.Icon(reward.icon);
                if (!sprite) sprite = mail.Require<Image>("art_" + reward.icon).sprite;
                Assert.That(sprite, Is.Not.Null, reward.icon);
                string source = reward.key switch
                {
                    "friendship" => "Friendship", "silverTransmitStones" => "TokenHero1", _ => null
                };
                if (source != null)
                {
                    Assert.That(art.items.Count(item => item.key == reward.icon), Is.EqualTo(1), reward.key);
                    Assert.That(sprite.name, Is.EqualTo(source), reward.icon);
                }
            }
        }

        [Test]
        public void UnverifiedItemDoesNotInventDescriptionOrEchoClaimQuantity()
        {
            var unknown = new MailReward { kind = "currency", key = "future_item", name = "测试物品", quantity = 100 };
            Assert.That(MailItemDescriptions.GetKind(unknown), Is.Empty);
            Assert.That(MailItemDescriptions.GetDescription(unknown), Is.Empty);
            Assert.That(MailItemDescriptions.GetDescription(null), Is.Empty);
        }

        [Test]
        public void EveryConfiguredShopLetterHasInspectionTextForItsContents()
        {
            var packs=Newtonsoft.Json.Linq.JArray.Parse(global::AstralOath.Editor.NameFiles.ReadAllText("Config/Shop/Packs.json"));
            var items=packs.SelectMany(pack=>new[]{(string)pack["material"]}
                .Concat(pack["extraRewards"].Select(extra=>(string)extra["id"]))).Distinct();
            foreach(var key in items)
            {
                var item=new MailReward{kind="material",key=key};
                Assert.That(MailItemDescriptions.GetKind(item),Is.Not.Empty,key);
                Assert.That(MailItemDescriptions.GetDescription(item),Is.Not.Empty,key);
            }
        }

        [Test]
        public void ImprintUnlockUsesTheFiveStarPotentialShardFrame()
        {
            Assert.That(ItemFrames.Grade("potentialShard"), Is.EqualTo(5));
            Assert.That(ItemFrames.Grade("ma_devotion1"), Is.EqualTo(5));
        }

        [TestCase("imprintSlate",5,"初始 5★")]
        [TestCase("imprintIlyos",3,"冒险家拉斯")]
        [TestCase("imprintWorld",4,"外太空的玫勒赛德丝")]
        public void ImprintMaterialsUseSharedArtworkGradesAndDescriptions(string key, int grade, string target)
        {
            var art = AssetDatabase.LoadAssetAtPath<Home.RookieRewardArt>("Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
            var reward = new MailReward { kind="material", key=key, icon=key };
            Assert.That(art.items.Single(item => item.key == reward.icon).icon, Is.Not.Null);
            Assert.That(ItemFrames.Grade(reward.key), Is.EqualTo(grade));
            Assert.That(MailItemDescriptions.GetKind(reward), Is.EqualTo("刻印记忆材料"));
            Assert.That(MailItemDescriptions.GetDescription(reward), Does.Contain(target));
        }

        [Test]
        public void EnergyAndGiftUseFilmedDescriptionsAndSeparateFixedTemplates()
        {
            var energy = new MailReward { kind = "energy", key = "energy", quantity = 50 };
            var gift = new MailReward { kind = "bundle", key = "gm_gift", quantity = 1 };
            Assert.That(MailItemDescriptions.GetKind(energy), Is.EqualTo("入场券"));
            Assert.That(MailItemDescriptions.GetDescription(energy), Is.EqualTo("冒险时必不可少的行动力。"));
            Assert.That(MailItemDescriptions.DesignHeight(energy), Is.EqualTo(375));
            Assert.That(MailItemDescriptions.GetKind(gift), Is.EqualTo("特别礼物"));
            Assert.That(MailItemDescriptions.GetDescription(gift), Does.Contain("领取时可立即获得箱内所有道具"));
            Assert.That(MailItemDescriptions.DesignHeight(gift), Is.EqualTo(285));
            Assert.That(MailItemDescriptions.Owned(1960), Is.EqualTo("目前持有1,960个"));
        }

        [Test]
        public void CovenantBookmarkUsesSourceClassificationAndDescriptionInsteadOfClaimAmount()
        {
            var reward = new MailReward { kind = "currency", key = "bookmarks", name = "誓约书签", quantity = 5 };
            Assert.That(MailItemDescriptions.GetKind(reward), Is.EqualTo("召唤"));
            Assert.That(MailItemDescriptions.GetDescription(reward), Is.EqualTo("可帮助继承者翻启特别之页召唤出英雄的书签。"));
            Assert.That(MailItemDescriptions.GetDescription(reward), Does.Not.Contain("×5"));
        }

        [Test]
        public void ItemCardUsesOriginalFrameAndFixedCanvasDimensions()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab");
            var map = prefab.GetComponent<BindingMap>();
            var layer = map.Require<GameObject>("tooltip");
            var card = map.Require<RectTransform>("tooltipPanel");
            var shared = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/ItemTooltip.prefab")
                .GetComponent<BindingMap>();
            Assert.That(card.IsChildOf(layer.transform), Is.True);
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(card), Is.SameAs(shared.Require<RectTransform>("tooltipPanel")));
            Assert.That(card.anchorMin, Is.EqualTo(card.anchorMax), "物品卡不得随窗口分别拉伸长宽");
            Assert.That(card.sizeDelta, Is.EqualTo(new Vector2(480, 375)));
            var background = card.Find(global::AstralOath.Client.Core.NodeLabel.Path("Original frame and shadow")).GetComponent<Image>();
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(background.sprite), Is.EqualTo("MailItemTooltipFrame"));
            Assert.That(background.sprite.border, Is.EqualTo(new Vector4(65, 60, 65, 60)));
            Assert.That(background.type, Is.EqualTo(Image.Type.Sliced));
            var icon = map.Require<Image>("tooltipIcon");
            var iconBackground = icon.transform.parent.GetComponent<Image>();
            Assert.That(iconBackground, Is.Not.Null, "物品图必须保留方形原物品底板");
            Assert.That(iconBackground, Is.SameAs(map.Require<Image>("tooltipItemBackground")));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(iconBackground.sprite), Is.EqualTo("_itembg_stuff_1"));
            Assert.That(icon.preserveAspect, Is.True);
        }

        [Test]
        public void SharedItemTooltipUsesOriginalCommonArtworkOnly()
        {
            const string tooltip = "Assets/Game/Common/Res/Prefab/ItemTooltip.prefab";
            const string common = "Assets/Game/Common/Res/Textures/";
            var dependencies = global::UnityEditor.AssetDatabase.GetDependencies(tooltip, true);
            Assert.That(dependencies.Where(path => path.StartsWith("Assets/Game/Modules/")), Is.Empty);

            AssertArtwork("Popup/MailItemTooltipFrame.png", "0f0d9652b6f05298a5aafd3dddccd0af", new Vector4(65, 60, 65, 60));
            AssertArtwork("Popup/TooltipDivider.png", "2e5f4a71784253e2bb194081d4880866", new Vector4(32, 4, 32, 4));
            AssertArtwork("ItemCard/ItembgStuff1.png", "8dd1bf0d40755281a4fbd441fe9fde95", Vector4.zero);
            AssertArtwork("ItemIcon/ToStamina.png", "0be413393eea5315afab5aa9406e99a1", Vector4.zero);

            void AssertArtwork(string relative, string guid, Vector4 border)
            {
                string path = common + relative;
                Assert.That(dependencies, Does.Contain(path));
                Assert.That(global::UnityEditor.AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
                var sprite = global::UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(path);
                Assert.That(sprite, Is.Not.Null);
                Assert.That(sprite.border, Is.EqualTo(border));
            }
        }
    }
}
