#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
#else
using File = global::System.IO.File;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed partial class HeroInventoryOnlineTests
    {
        [UnityTest]
        public IEnumerator BagFiltersKeepTheSameGeometryWhenSwitchingCategories()
        {
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Bag filter comparison"), typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920,1080);
            scaler.matchWidthOrHeight = 1f;
            using var scope = new BindingScope(CancellationToken.None);
            using var api = new EquipmentInventoryApi(new Uri("http://127.0.0.1"), _ => throw new InvalidOperationException("Unexpected network read."), scope.Token);
            try
            {
                var registry = new UIViewRegistry();
                registry.Register<HeroInventory>();
                var view = registry.CreateAsync<HeroInventory>(new InventoryPrefab(),canvas.transform,scope).GetAwaiter().GetResult();
                var heroes = new HeroInventorySnapshot { capacity=1000,used=1,
                    heroes=new[] { new HeroInventoryItem { instanceId="first",templateId="c1001",level=1,stars=3 } } };
                var equipment = new EquipmentInventorySnapshot{capacity=500,items=Array.Empty<EquipmentInventoryItem>()};
                var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                var labels = JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/arena-zh-hans.json"))["rows"]
                    .ToDictionary(row=>(string)row["key"],row=>(string)row["text"]);
                var locale = new LocaleService(new Dictionary<string,IReadOnlyDictionary<string,string>>{["zh"]=labels},"zh","ja","ja");
                var binder = new HeroInventoryBinder(view, art, global::AstralOath.Editor.TestCharacterArt.Open(view.Root), locale, _=>Task.FromResult(heroes), ()=>Task.CompletedTask,
                    equipmentApi:api,readEquipment:_=>Task.FromResult(equipment));
                binder.OpenAsync(false,scope,heroes,null,equipment).GetAwaiter().GetResult();
                var map = view.Root.GetComponent<BindingMap>();
                var gear = map.Require<BindingMap>("gearBrowser").Require<BindingMap>("bagPane");
                var pageRect = (RectTransform)view.Root.transform;
                var heroKeys = new[]{"all","warrior","knight","thief","ranger","mage","soul_weaver"};
                var gearKeys = new[]{"all","weapon","helmet","armor","necklace","ring","boots"};
                foreach(var size in new[]{new Vector2Int(1920,1080), new Vector2Int(2464,1200)})
                {
                    map.Require<GameButton>("tabHeroes").onClick.Invoke();
                    map.Require<GameButton>("filter_knight").onClick.Invoke();
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    Assert.That(map.Require<Image>("filterActive_knight").gameObject.activeInHierarchy);
                    var positions = heroKeys.Select(key=>Read(map,key)).ToArray();
                    yield return MailPresentationTests.Frame(canvas,"hero-"+size.x,size.x,size.y,"ASTRAL_BAG_FILTER_CAPTURE_DIR");
                    map.Require<GameButton>("tabEquipment").onClick.Invoke();
                    gear.Require<GameButton>("filter_helmet").onClick.Invoke();
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    Assert.That(gear.Require<Image>("active_helmet").gameObject.activeInHierarchy);
                    for(int i=0;i<gearKeys.Length;i++)
                    {
                        Rect current=Read(gear,gearKeys[i]);
                        Assert.That((current.position-positions[i].position).magnitude,Is.LessThan(.05f),gearKeys[i]);
                        Assert.That((current.size-positions[i].size).magnitude,Is.LessThan(.05f),gearKeys[i]);
                        Assert.That(current.width,Is.EqualTo(112.5f).Within(.05f));
                        Assert.That(current.height,Is.EqualTo(87f).Within(.05f));
                    }
                    yield return MailPresentationTests.Frame(canvas,"equipment-"+size.x,size.x,size.y,"ASTRAL_BAG_FILTER_CAPTURE_DIR");
                }

                Rect Read(BindingMap toolbar,string key)
                {
                    var corners=new Vector3[4];
                    ((RectTransform)toolbar.Require<GameButton>("filter_"+key).transform).GetWorldCorners(corners);
                    Vector2 min=pageRect.InverseTransformPoint(corners[0]),max=pageRect.InverseTransformPoint(corners[2]);
                    return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
                }
            }
            finally { scope.Dispose(); UnityEngine.Object.Destroy(canvas); }
        }
    }
}
#endif
