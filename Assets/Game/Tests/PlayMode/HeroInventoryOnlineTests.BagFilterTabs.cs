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
        /// <summary>无参数。用实际目标宽高渲染英雄和装备页，比较每个页签的同屏矩形。返回 IEnumerator 等待 Unity 完成布局。</summary>
        [UnityTest]
        public IEnumerator BagFiltersKeepTheSameGeometryWhenSwitchingCategories()
        {
            foreach (var size in new[] { new Vector2Int(1920,1080), new Vector2Int(2464,1200), new Vector2Int(1400,1080) })
            {
                using var render = new AnchorRenderScope(size);
                var canvas = render.Root;
                using var scope = new BindingScope(CancellationToken.None);
                using var api = new EquipmentInventoryApi(new Uri("http://127.0.0.1"), _ => throw new InvalidOperationException("Unexpected network read."), scope.Token);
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
                // 目标尺寸在读取矩形前即生效，不能在截图后又退回编辑器分辨率。
                Assert.That(pageRect.rect.width, Is.EqualTo(size.x * 1080f / size.y).Within(.05f));
                map.Require<GameButton>("tabHeroes").onClick.Invoke();
                map.Require<GameButton>("filter_knight").onClick.Invoke();
                yield return null;
                Canvas.ForceUpdateCanvases();
                Assert.That(map.Require<Image>("filterActive_knight").gameObject.activeInHierarchy);
                var positions = heroKeys.Select(key=>Read(map,key)).ToArray();
                Capture("HeroFilters");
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
                    if (size.x >= 1920) Assert.That(current.width, Is.EqualTo(112.5f).Within(.05f));
                    else Assert.That(current.width, Is.InRange(80f,112.5f));
                    Assert.That(current.height,Is.EqualTo(87f).Within(.05f));
                }
                Capture("EquipmentFilters");

                // 参数 state 是截图名，返回 void，未配置证据目录时不写入磁盘。
                void Capture(string state)
                {
                    string folder = Environment.GetEnvironmentVariable("ASTRAL_BAG_FILTER_CAPTURE_DIR");
                    if (string.IsNullOrEmpty(folder)) return;
                    render.Layer();
                    render.Capture(new AnchorRenderScope.Frame { state = state, crop = new Rect(0,0,size.x,size.y) }, folder, null);
                }

                // 参数 toolbar 是页签容器，key 是筛选键。返回 Rect 表示页签在窗口中的实际位置与尺寸。
                Rect Read(BindingMap toolbar,string key)
                {
                    var corners=new Vector3[4];
                    ((RectTransform)toolbar.Require<GameButton>("filter_"+key).transform).GetWorldCorners(corners);
                    Vector2 min=pageRect.InverseTransformPoint(corners[0]),max=pageRect.InverseTransformPoint(corners[2]);
                    return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
                }
            }
        }
    }
}
#endif
