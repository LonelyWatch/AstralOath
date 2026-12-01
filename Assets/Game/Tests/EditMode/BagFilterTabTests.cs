using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class BagFilterTabTests
    {
        [Test]
        public void HeroAndEquipmentFiltersUseTheSameFixedSizeNestedTabs()
        {
            const string folder = "Assets/Game/Modules/Home/Res/Prefab/";
            var page = AssetDatabase.LoadAssetAtPath<GameObject>(folder+"HeroInventory.prefab").GetComponent<BindingMap>();
            var gear = page.Require<BindingMap>("gearBrowser").Require<BindingMap>("bagPane");
            Check(page,"filterActive_",new[] {"all","warrior","knight","thief","ranger","mage","soul_weaver"});
            Check(gear,"active_",new[] {"all","weapon","helmet","armor","necklace","ring","boots"});
            var emptyGear = page.Require<GameObject>("emptyEquipmentChrome").transform;
            for(int i=0;i<7;i++)
            {
                var tab=emptyGear.Find(global::AstralOath.Client.Core.NodeLabel.Path("Category "+i)).GetComponent<GameButton>();
                Assert.That(tab.enabled,Is.False);
                Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(tab.gameObject)),Is.EqualTo(folder+"BagFilterTab.prefab"));
            }
            for(int i=0;i<8;i++)
            {
                var tab=page.Require<GameButton>("artifactFilter"+i);
                Assert.That(tab.enabled);
                Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(tab.gameObject)),Is.EqualTo(folder+"BagFilterTab.prefab"));
                Assert.That(page.Require<Image>("artifactFilterActive"+i),Is.SameAs(tab.GetComponent<BindingMap>().Require<Image>("selected")));
            }

            void Check(BindingMap map,string selection,string[] keys)
            {
                for(int i=0;i<keys.Length;i++)
                {
                    var button=map.Require<GameButton>("filter_"+keys[i]);
                    Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(button.gameObject)),Is.EqualTo(folder+"BagFilterTab.prefab"));
                    var rect=(RectTransform)button.transform;
                    Assert.That(rect.sizeDelta,Is.EqualTo(new Vector2(112.5f,87)));
                    Assert.That(rect.offsetMin.x,Is.EqualTo((145.5f+75f*i)*1.5f));
                    var tab=button.GetComponent<BindingMap>();
                    Assert.That(map.Require<Image>(selection+keys[i]),Is.SameAs(tab.Require<Image>("selected")));
                    Assert.That(tab.Require<Image>("icon").sprite,Is.SameAs(tab.Require<Image>("selectedIcon").sprite));
                }
            }
        }
    }
}
