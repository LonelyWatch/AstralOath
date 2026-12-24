using System;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class RewardNoticeTests
    {
        [TestCase("gold",1)]
        [TestCase("missing",1)]
        [TestCase("lesserCharm",2)]
        [TestCase("skystones",3)]
        [TestCase("to_paidcrystal",3)]
        [TestCase("mysticMedals",4)]
        [TestCase("token_ticket_special",4)]
        [TestCase("galaxyBookmarks",5)]
        [TestCase("moonlight_hero_choice",5)]
        [TestCase("sp_heromselect_3",5)]
        [TestCase("SpHeromselect3",5)]
        public void EachReusableItemSurfaceUsesTheSameMaterialGrades(string key,int grade)
        {
            var tip=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/ItemTooltip.prefab");
            var expected=AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Game/Common/Res/Textures/ItemCard/ItembgStuff{grade}.png");
            Assert.That(expected,Is.Not.Null);
            foreach(var map in new[]{Panel(),tip.GetComponent<BindingMap>()})
            {
                Assert.That(ItemFrames.Resolve(map,key),Is.SameAs(expected));
                Assert.That(map.Require<Image>("rewardGrade"+grade).gameObject.activeInHierarchy,Is.False);
            }
        }

        static BindingMap Panel()
        {
            var root=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/RewardNotice.prefab");
            Assert.That(root,Is.Not.Null,"Reusable reward presentation cannot depend on Mail or FoundationDemo.");
            return root.GetComponent<BindingMap>();
        }

        [Test]
        public void RewardPresentationLivesInTheHotCommonUiLayerAndUsesCommonPanelTransitions()
        {
            var type=typeof(UIPanelBase).Assembly.GetType("AstralOath.Client.Common.RewardNotice");
            Assert.That(type,Is.Not.Null);
            Assert.That(type.IsSubclassOf(typeof(UIPanelBase)),Is.True);
            Assert.That(type.Assembly.GetReferencedAssemblies().Any(value=>value.Name=="AstralOath.Client.Mail"||value.Name=="AstralOath.Client.FoundationDemo"),Is.False);
        }

        [Test]
        public void OptionalAvatarUsesTheActualSharedAvatarPrefabAndTheBannerUsesOriginalAlphaArt()
        {
            var map=Panel();
            var banner=map.Require<Image>("banner");
            Assert.That(banner.type,Is.EqualTo(Image.Type.Sliced));
            Assert.That(banner.sprite.border,Is.EqualTo(new Vector4(0,30,0,30)));
            var avatar=map.Require<BindingMap>("avatar");
            Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(avatar.gameObject),Is.SameAs(
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/HeroAvatar.prefab")));
            map.Require<Image>("itemIcon");map.Require<Image>("itemBackground");
            foreach(string key in new[]{"title","message","quantity","progress","progressCaption","closeLabel"})map.Require<GameText>(key);
        }

        [Test]
        public void TheSurfaceHasNoPressedDimmingAndThePresenterAcceptsOnlyDisplayData()
        {
            var map=Panel();
            Assert.That(map.Require<GameButton>("dismiss").transition,Is.EqualTo(Selectable.Transition.None));
            var type=typeof(UIPanelBase).Assembly.GetType("AstralOath.Client.Common.RewardNoticeBinder");
            Assert.That(type,Is.Not.Null);
            Assert.That(type.GetMethod("Open"),Is.Not.Null);
            Assert.That(type.GetMethods().Any(method=>method.Name.Contains("Grant")||method.Name.Contains("Claim")),Is.False);
        }
    }
}
