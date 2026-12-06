using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class SharedUiReuseTests
    {
        private const string Modules = "Assets/Game/Modules/";
        private const string AvatarPath = "Assets/Game/Common/Res/Prefab/PlayerAvatar.prefab";
        private const string HeaderPath = Modules + "Home/Res/Prefab/";
        private static string Source(Object instance) =>
            AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromOriginalSource(instance));

        private static BindingMap Page(string module, string name) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(Modules + module + "/Res/Prefab/" + name + ".prefab")
                .GetComponent<BindingMap>();

        [TestCase("Home", "AccountHeader", "notifications")]
        [TestCase("Shop", "ShopWindow", "bell")]
        public void InteractiveHeaderActionsReuseTheAuthoredButtons(string module, string page, string bellKey)
        {
            var map = Page(module, page);
            var bell = map.Require<GameButton>(bellKey);
            var bag = map.Require<GameButton>("bag");
            var more = map.Require<GameButton>("more");
            Assert.That(Source(bell), Is.EqualTo(HeaderPath + "HeaderBell.prefab"));
            Assert.That(Source(bag), Is.EqualTo(HeaderPath + "HeaderBag.prefab"));
            Assert.That(Source(more), Is.EqualTo(HeaderPath + "HeaderMore.prefab"));
            foreach (var button in new[] { bell, bag, more })
                Assert.That(AccountHeader.TryGetPage(button.GetComponent<BindingMap>(), out _), Is.False,
                    "A control cannot be mistaken for an account page during startup.");
            Assert.That(((RectTransform)bag.transform).rect.size, Is.EqualTo(new Vector2(88.5f, 99f)));
            Assert.That(((RectTransform)more.transform).rect.size, Is.EqualTo(new Vector2(102f, 99f)));
            Assert.That(bag.targetGraphic.raycastTarget && more.targetGraphic.raycastTarget, Is.True);
            Assert.That(bag.spriteState.pressedSprite, Is.Not.Null);
            Assert.That(more.spriteState.pressedSprite, Is.Not.Null);
            if (module == "Home")
            {
                var home = Page("Home", "HomeWindow");
                var homeHeader = FindAccountHeader(home, AccountHeaderPage.Home);
                Assert.That(home.Require<GameButton>("more"), Is.SameAs(homeHeader.Require<GameButton>("more")));
                Assert.That(home.Require<GameButton>("bag"), Is.SameAs(homeHeader.Require<GameButton>("bag")));
                Assert.That(home.Require<GameButton>("feature.notifications"), Is.SameAs(homeHeader.Require<GameButton>("notifications")));
                Assert.That(homeHeader.Require<GameButton>("notifications").FeedbackSound, Is.EqualTo(GameUiFeedback.Sound.Silent));
                var tower = Page("Arena", "ArenaTower");
                var towerHeader = FindAccountHeader(tower, AccountHeaderPage.TowerFormation);
                var formation = towerHeader.transform.parent.parent.GetComponent<BindingMap>();
                if (!formation) formation = towerHeader.GetComponentsInParent<BindingMap>(true)
                    .First(map => map != towerHeader && map != tower);
                foreach (string key in new[] { "bag", "more", "notifications" })
                    Assert.That(formation.Require<GameButton>(key), Is.SameAs(towerHeader.Require<GameButton>(key)), key);
            }
        }

        private static BindingMap FindAccountHeader(BindingMap root, AccountHeaderPage page) =>
            root.GetComponentsInChildren<BindingMap>(true).Single(map =>
                AccountHeader.TryGetPage(map, out var actual) && actual == page);

        [TestCase("Mail", "MailWindow", true)]
        [TestCase("Summon", "SummonWindow", true)]
        [TestCase("Home", "EquipmentEnhancement", true)]
        [TestCase("Home", "SingleSlotEquipment", true)]
        [TestCase("Home", "HomeMoreMenu", false)]
        public void PassiveHeaderActionsHaveNoInputHitArea(string module, string page, bool hasMore)
        {
            var root = Page(module, page);
            var buttons = root.GetComponentsInChildren<GameButton>(true);
            var bag = buttons.FirstOrDefault(button => Source(button) == HeaderPath + "HeaderBag.prefab");
            var more = buttons.FirstOrDefault(button => Source(button) == HeaderPath + "HeaderMore.prefab");
            Assert.That(bag, Is.Not.Null);
            Assert.That(bag.targetGraphic.raycastTarget, Is.False);
            Assert.That(bag.enabled, Is.EqualTo(page == "HomeMoreMenu"));
            Assert.That(AccountHeader.TryGetPage(bag.GetComponent<BindingMap>(), out _), Is.False);
            Assert.That(more != null, Is.EqualTo(hasMore));
            if (hasMore) Assert.That(more.enabled || more.targetGraphic.raycastTarget, Is.False);
        }

        [Test]
        public void SocialFacesReusePlayerAvatarWithoutReplacingTheirInputBindings()
        {
            var chat = Page("ChannelChat", "ChannelChat").Require<GameObject>("row").GetComponent<BindingMap>();
            var chatFace = chat.Require<Image>("face");
            Assert.That(Source(chatFace), Is.EqualTo(AvatarPath));
            Assert.That(chatFace.transform.IsChildOf(chat.Require<GameButton>("avatar").transform), Is.True);
            Assert.That(chatFace.raycastTarget, Is.False);
            var mail = Page("Mail", "MailWindow");
            var row = mail.Require<GameObject>("row").GetComponent<BindingMap>();
            Assert.That(Source(row.Require<Image>("avatar")), Is.EqualTo(AvatarPath));
            Assert.That(Source(mail.Require<Image>("detailAvatar")), Is.EqualTo(AvatarPath));
            Assert.That(row.Require<Image>("avatar").GetComponent<GameButton>(), Is.Null);
            Assert.That(mail.Require<Image>("detailAvatar").GetComponent<GameButton>(), Is.Null);
            Assert.That(row.Require<GameObject>("gm"), Is.Not.Null);
            Assert.That(mail.Require<Image>("detailGm"), Is.Not.Null);
        }

        [Test]
        public void BagSortModesShareTheSameLabelPrefabAndKeepTheirOwnActions()
        {
            var map = Page("Home", "HeroInventory");
            const string source = HeaderPath + "BagSortTrigger.prefab";
            foreach (string key in new[] { "bagSortLabel", "bagEquipmentSortLabel", "bagArtifactSortLabel" })
                Assert.That(Source(map.Require<GameText>(key)), Is.EqualTo(source), key);
            Assert.That(map.Require<GameButton>("bagSort").enabled, Is.True);
            Assert.That(map.Require<Image>("bagSortAttack"), Is.Not.Null);
            var artifactSort = map.Require<GameButton>("artifactSort");
            Assert.That(artifactSort.targetGraphic, Is.Not.Null);
            Assert.That(Source(artifactSort.targetGraphic), Is.EqualTo(source));
            Assert.That(artifactSort.targetGraphic.raycastTarget, Is.True);
            Assert.That(artifactSort.targetGraphic.transform.IsChildOf(artifactSort.transform), Is.True);
        }
    }
}
