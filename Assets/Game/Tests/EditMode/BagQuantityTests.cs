using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class BagQuantityTests
    {
        [Test]
        public void EverySkillCostKeepsItsOriginalGoldIconAfterResourceRenaming()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var growth=prefab.GetComponent<BindingMap>().Require<BindingMap>("growth");
            foreach(string key in new[]{"goldIcon"}.Concat(Enumerable.Range(0,7).Select(i=>"costGoldIcon"+i)))
            {
                var icon=growth.Require<Image>(key);
                Assert.That(icon.sprite,Is.Not.Null,key+" must use the canonical source lookup, not a stale physical filename.");
                Assert.That(SourceAssetKey.Of(icon.sprite),Is.EqualTo("token_gold"),key);
            }
        }

        [Test]
        public void RewardIconLookupUsesTheCanonicalFileLabelWhileKeepingTheOriginalIdentity()
        {
            var builder=System.AppDomain.CurrentDomain.GetAssemblies().Select(assembly=>assembly.GetType("AstralOath.Editor.ArenaUiBuilder",false)).First(type=>type!=null);
            var method=builder.GetMethod("FindRewardIcon",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            var sprite=(Sprite)method.Invoke(null,new object[]{"token_gold"});
            Assert.That(sprite,Is.Not.Null,"FindAssets(token_gold) cannot find a file physically named TokenGold.");
            Assert.That(SourceAssetKey.Of(sprite),Is.EqualTo("token_gold"));
        }

        [TestCase("token_gold")]
        [TestCase("token_crystal")]
        [TestCase("token_ticket_rare")]
        [TestCase("token_ticket_special")]
        [TestCase("token_ticket_moon")]
        public void SupportedCurrencyHasAnExplicitNonEmptyOriginalIconInTheGeneratedPool(string source)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var pool=prefab.GetComponent<BindingMap>().Require<BindingMap>("bagGrowth").Require<RectTransform>("icons");
            var node=pool.Find(global::AstralOath.Client.Core.NodeLabel.Path(source));
            Assert.That(node,Is.Not.Null,"Supported currency cannot depend on whether another optional art catalog was populated.");
            var sprite=node.GetComponent<Image>().sprite;Assert.That(sprite,Is.Not.Null);
            Assert.That(SourceAssetKey.Of(sprite),Is.EqualTo(source));
        }

        [TestCase(148490421L)]
        [TestCase(2147483647L)]
        [TestCase(long.MaxValue)]
        public void LargeOwnedQuantityFitsOneCenteredVisibleLine(long amount)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var original=prefab.GetComponent<BindingMap>().Require<BindingMap>("bagGrowth").Require<BindingMap>("item");
            var canvas=new GameObject("QuantityCanvas",typeof(RectTransform),typeof(Canvas));
            var root=Object.Instantiate(original.gameObject,canvas.transform,false);
            try
            {
                root.SetActive(true);var map=root.GetComponent<BindingMap>();
                var rect=(RectTransform)root.transform;rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                rect.sizeDelta=new Vector2(142,177);rect.anchoredPosition=Vector2.zero;
                EquipmentItemCardBinder.SetQuantity(map,amount);
                var label=map.Require<GameText>("stat");
                Assert.That(label.enableWordWrapping,Is.False,"Original213.7s compresses long stacks on one line.");
                Assert.That(label.enableAutoSizing,Is.True,"Actual player counts must fit the item's footer.");
                Canvas.ForceUpdateCanvases();label.ForceMeshUpdate(true,true);
                Assert.That(label.alignment,Is.EqualTo(TextAlignmentOptions.Center));
                Assert.That(label.textInfo.lineCount,Is.EqualTo(1));
                Assert.That(label.textInfo.characterCount,Is.EqualTo(label.text.Length));
                Assert.That(label.isTextTruncated,Is.False);
                Assert.That(label.textBounds.size.x,Is.LessThanOrEqualTo(label.rectTransform.rect.width+1));
                Assert.That(label.fontSize,Is.GreaterThanOrEqualTo(label.fontSizeMin));
            }
            finally{Object.DestroyImmediate(canvas);}
        }
    }
}
