#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class CardOwnerProbe
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string HeroPath = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string ReviewPath = "Assets/Game/Modules/Home/Res/Prefab/EquipmentReview.prefab";
        static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080),new Vector2Int(2464,1200),
            new Vector2Int(3440,1440),new Vector2Int(1280,1080),new Vector2Int(2464,1080) };
        static readonly Type GearType = typeof(HeroInventoryBinder).Assembly.GetType("AstralOath.Client.Home.EquipmentInventoryBinder",true);

        [UnityTest, Timeout(300000)]
        public IEnumerator Remaining14OwnersKeepActualFactoryParentAndQuantityGeometry()
        {
            Assert.That(Application.isPlaying, Is.True);
            string root = Environment.GetEnvironmentVariable("ASTRAL_CARD257_QA");
            string output = Environment.GetEnvironmentVariable("ASTRAL_CARD_OWNER_QA");
            Assert.That(root, Is.Not.Null.And.Not.Empty); Assert.That(output, Is.Not.Null.And.Not.Empty);
            var contract = JObject.Parse(File.ReadAllText(Path.Combine(root,"Contract.json")));
            var cases = ((JArray)contract["cases"]).Where(c => (string)c["category"] != "SquareThumbnail" && (string)c["path"] != "").ToArray();
            Assert.That(cases.Length, Is.EqualTo(14));
            var source = AssetDatabase.LoadAssetAtPath<GameObject>((string)contract["source"]);
            bool converted = source.GetComponents<MonoBehaviour>().Any(c => c && c.GetType().Name == "EquipmentCardLayout");
            string phase = converted ? "After" : "Before", file = Path.Combine(output,phase,"Geometry.json");
            Assert.That(File.Exists(file), Is.False,"Do not overwrite a measured baseline."); Directory.CreateDirectory(Path.GetDirectoryName(file));
            var result = new JObject { ["phase"] = phase,["complete"] = false,["owners"] = new JArray(),
                ["method"] = "Real full HeroInventory/EquipmentReview hierarchy; actual CreateCard, ShowCards/DisplayGear, EquipmentReviewBinder.SetItems and PaintGrowthBag/FitGrowthGrids. Controlled in-memory items, no BindGrowthBag portrait renderer or account/API request. Geometry and glyphs only; no PNG/raycast/audio.",
                ["sourceHashes"] = JObject.FromObject(((JArray)contract["checks"]).ToDictionary(c => (string)c["path"],c => Hash((string)c["path"]))) };
            File.WriteAllText(file,result.ToString());
            foreach (var size in Sizes)
            {
                object scope = Activator.CreateInstance(typeof(CardAnchorProbe).GetNestedType("ProbeScope",BindingFlags.NonPublic),Hidden,null,new object[] { size },null);
                var canvasRoot = (GameObject)scope.GetType().GetField("Root",Hidden).GetValue(scope);
                using var lifetime = new BindingScope(CancellationToken.None);
                GameObject heroRoot = null, reviewRoot = null; HomeHeroArt art = null; HeroInventoryBinder heroBinder = null;
                EquipmentInventoryApi api = null; int network = 0;
                try
                {
                    heroRoot = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HeroPath),canvasRoot.transform);
                    var page = heroRoot.GetComponent<BindingMap>(); var view = new HeroInventory();
                    typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[] { heroRoot });
                    Call(view,"FitInventoryLayout",false); Canvas.ForceUpdateCanvases(); Call(view,"FitEquipmentLayout");
                    var hero = new HeroInventoryItem { instanceId = "CardOwnerHero",templateId = "c1001",level = 50,stars = 5 };
                    string[] slots = (string[])GearType.GetField("Slots",Static).GetValue(null);
                    var items = slots.Select((slot,index) => Item("CardOwner"+index,slot,hero.instanceId)).ToArray();
                    var snapshot = new EquipmentInventorySnapshot { capacity = 500,used = items.Length,version = 1,items = items,materials = new EquipmentEnhancementBalances() };
                    api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"),_ => { network++; throw new InvalidOperationException("No network in CardOwnerProbe."); },lifetime.Token);
                    var portrait = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath("9202a49f69995d947b4cd2718f213774")); Assert.That(portrait, Is.Not.Null);
                    var gear = Activator.CreateInstance(GearType,Hidden,null,new object[] { page,new Labels(),api,
                        (Func<CancellationToken,Task<EquipmentInventorySnapshot>>)(_ => Task.FromResult(snapshot)),
                        (Func<HeroInventoryItem[]>)(() => new[] { hero }),(Func<HeroInventoryItem>)(() => hero),
                        (Func<string,string>)(_ => "Card hero"),(Func<HeroInventoryItem,BattleStats>)(_ => new BattleStats(100,1000,100,100)),
                        (Func<string,(int attack,int health)>)(_ => (0,0)),(Action<Image,string>)((image,id)=>{image.sprite=id==null?null:portrait;image.enabled=image.sprite;}),(Action)(() => { }),null,null },null);
                    Call(gear,"AcceptSnapshot",snapshot);

                    // Management: the hidden author template must be cloned into its real driven items content.
                    var ordinary = cases.Single(c => (string)c["category"] == "OrdinaryCard");
                    var browser = page.Require<BindingMap>("gearBrowser"); var template = browser.Require<GameObject>("template");
                    Assert.That(template.transform, Is.SameAs(heroRoot.transform.Find((string)ordinary["path"]))); Source(template.GetComponent<BindingMap>());
                    var content = browser.Require<ScrollRect>("items").content; Activate(content,heroRoot.transform);
                    var card = (EquipmentItemCardBinder)Call(gear,"CreateCard",items[0],template,content,(Action)(() => { }));
                    LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)heroRoot.transform); yield return null; Canvas.ForceUpdateCanvases();
                    Add(result,scope,ordinary,size,card.Select.GetComponent<BindingMap>(),"EquipmentInventoryBinder.CreateCard"); Save(file,result);

                    // Both concrete review hosts use their real View/Binder, populated before measuring all columns.
                    reviewRoot = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ReviewPath),canvasRoot.transform);
                    foreach (var pair in new[] { (Root:reviewRoot,Map:reviewRoot.GetComponent<BindingMap>(),Asset:ReviewPath),
                        (Root:heroRoot,Map:page.Require<BindingMap>("gearReview"),Asset:HeroPath) })
                    {
                        Activate(pair.Map.transform,pair.Root.transform);
                        var review = new EquipmentReview(pair.Map);
                        var binder = new EquipmentReviewBinder(review,lifetime,new Labels(),() => { },
                            (bound,item) => Call(gear,"BindSlotArt",bound,item),_ => "Card item",_ => "Epic",_ => "Health",_ => "19%",_ => "Critical",_ => (Sprite)Helper("Art","icon_set_speed"));
                        binder.SetItems(items.Take(3).ToArray());
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)pair.Root.transform); yield return null; Canvas.ForceUpdateCanvases();
                        for (int i = 0; i < 3; i++)
                        {
                            var map = pair.Map.Require<BindingMap>("column"+i).Require<BindingMap>("card"); Source(map);
                            var owner = cases.Single(c => (string)c["asset"] == pair.Asset && (string)c["category"] == "ReviewColumn" && pair.Root.transform.Find((string)c["path"]) == map.transform);
                            Add(result,scope,owner,size,map,"EquipmentReviewBinder.SetItems");
                        }
                        Save(file,result); binder.SetItems(Array.Empty<EquipmentInventoryItem>());
                        for (int i = 0; i < 3; i++) Assert.That(pair.Map.Require<BindingMap>("column"+i).gameObject.activeSelf, Is.False);
                        pair.Map.gameObject.SetActive(false);
                    }
                    Object.DestroyImmediate(reviewRoot); reviewRoot = null;

                    // Native six-slot row: ShowCards supplies the real217.5 row and DisplayGear paints all six items.
                    var rowTemplate = page.Require<GameObject>("bagRow"); var rowMap = rowTemplate.GetComponent<BindingMap>();
                    art = ScriptableObject.CreateInstance<HomeHeroArt>();
                    art.heroes = new[] { new HomeHeroArt.Hero { id = "c1001",name = "Card hero",
                        element = rowMap.Require<Image>("element").sprite,role = rowMap.Require<Image>("role").sprite } };
                    var rosterMap = page.Require<GameObject>("rosterRow").GetComponent<BindingMap>();
                    art.star = rosterMap.Require<Image>("baseStar").sprite; art.awakenedStar = rosterMap.Require<Image>("awakenedStar").sprite;
                    var imageScope=global::AstralOath.Editor.TestCharacterArt.Scope(view.Root);
                    var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(imageScope);
                    heroBinder = new HeroInventoryBinder(view, art, imageArt,new Labels(),_ => Task.FromResult(new HeroInventorySnapshot()),() => Task.CompletedTask);
                    typeof(HeroInventoryBinder).GetField("images",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(heroBinder,new HeroArtImages(imageArt,imageScope));
                    Set(heroBinder,"equipment",gear); Set(heroBinder,"snapshot",new HeroInventorySnapshot { heroes = new[] { hero } });
                    Set(heroBinder,"visible",new[] { hero }); Set(heroBinder,"screen",lifetime);
                    var scroll = page.Require<ScrollRect>("bagScroll"); Activate(scroll.transform,heroRoot.transform);
                    typeof(HeroInventoryBinder).GetProperty("Scroll",Hidden).SetValue(heroBinder,scroll);
                    Call(heroBinder,"ResizeGridContent"); Call(heroBinder,"ShowCards");
                    LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)heroRoot.transform); yield return null; Canvas.ForceUpdateCanvases();
                    var rows = (IList)Field(heroBinder,"bagCards"); Assert.That(rows.Count, Is.EqualTo(1));
                    var liveRow = (RectTransform)Field(rows[0],"Root"); Assert.That(liveRow.rect.height, Is.EqualTo(217.5f).Within(.003f));
                    var liveMap = liveRow.GetComponent<BindingMap>();
                    for (int i = 0; i < 6; i++)
                    {
                        var original = Worn(rowMap,i); Source(original);
                        var owner = cases.Single(c => (string)c["category"] == "NativeHeroWornCard" && heroRoot.transform.Find((string)c["path"]) == original.transform);
                        var live = Worn(liveMap,i); Assert.That(live.gameObject.activeInHierarchy, Is.True);
                        Assert.That(live.Require<GameText>("stat").transform.parent.gameObject.activeSelf, Is.True);
                        Add(result,scope,owner,size,live,"HeroInventoryBinder.ShowCards/DisplayGear/PaintWornSlots");
                    }
                    Save(file,result);

                    // Materials: actual PaintGrowthBag creates eight cells with quantity state, and FitGrowthGrids owns resize.
                    var growth = page.Require<BindingMap>("bagGrowth"); var grid = growth.Require<GridLayoutGroup>("grid");
                    var growthOwner = cases.Single(c => (string)c["category"] == "GrowthDynamicGrid");
                    Assert.That(growth.Require<BindingMap>("item").transform, Is.SameAs(heroRoot.transform.Find((string)growthOwner["path"]))); Source(growth.Require<BindingMap>("item"));
                    Activate(growth.transform,heroRoot.transform); growth.Require<BindingMap>("itemTooltip").gameObject.SetActive(false);
                    Set(heroBinder,"growthBag",growth); Set(heroBinder,"bagGrid",grid); Set(heroBinder,"panels",new UIPanelBase.Panels(lifetime.Token));
                    var tab = typeof(HeroInventoryBinder).GetField("tab",Hidden); tab.SetValue(heroBinder,Enum.Parse(tab.FieldType,"Materials"));
                    Set(heroBinder,"growthBagState",new HeroGrowthBagState { items = Enumerable.Range(0,8).Select(i => new HeroGrowthItem {
                        itemId = "CardMaterial"+i,category = "material",subcategory = "growth",action = "awaken",icon = "icon_ma_m8011",rarity = 3,
                        name = "Card material",description = "Geometry fixture",quantity = i % 3 == 0 ? 1 : i % 3 == 1 ? 12 : 99999999 }).ToArray() });
                    Call(heroBinder,"PaintGrowthBag"); Call(heroBinder,"FitGrowthGrids");
                    LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)heroRoot.transform); yield return null; Canvas.ForceUpdateCanvases();
                    Call(heroBinder,"FitGrowthGrids"); LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)grid.transform); Canvas.ForceUpdateCanvases();
                    var tiles = (IList)Field(heroBinder,"itemTiles"); Assert.That(tiles.Count, Is.EqualTo(8));
                    var entry = Add(result,scope,growthOwner,size,((GameObject)tiles[0]).GetComponent<BindingMap>(),"HeroInventoryBinder.PaintGrowthBag/FitGrowthGrids");
                    entry["instances"] = new JArray(); entry["gridCell"] = JObject.FromObject(new { width = grid.cellSize.x,height = grid.cellSize.y });
                    float parentWidth = ((RectTransform)grid.transform.parent).rect.width, gap = Mathf.Round(parentWidth*.014f);
                    Assert.That(grid.cellSize.x, Is.EqualTo(Mathf.Floor((parentWidth-grid.padding.horizontal-7*gap)/8)).Within(.003f));
                    for (int i = 0; i < tiles.Count; i++)
                    {
                        var map = ((GameObject)tiles[i]).GetComponent<BindingMap>();
                        Assert.That(map.Require<Image>("icon").sprite, Is.Not.Null); Assert.That(map.Require<GameText>("level").gameObject.activeSelf, Is.False);
                        Assert.That(map.Require<GameText>("stat").transform.parent.GetComponent<HorizontalLayoutGroup>().enabled, Is.False);
                        var data = Measure(scope,map); data["instance"] = i; ((JArray)entry["instances"]).Add(data);
                        Assert.That(((JArray)data["texts"]["stat"]["glyphs"]).Count, Is.GreaterThan(0),"Measure actual quantity glyphs.");
                    }
                    Assert.That(network, Is.Zero); Save(file,result);
                }
                finally
                {
                    if (heroBinder != null) (Field(heroBinder,"bagItemsScope") as IDisposable)?.Dispose();
                    lifetime.Dispose(); if (reviewRoot) Object.DestroyImmediate(reviewRoot); if (heroRoot) Object.DestroyImmediate(heroRoot);
                    if (art) Object.DestroyImmediate(art); ((IDisposable)scope).Dispose();
                    if ((object)api is IDisposable disposable) disposable.Dispose();
                }
            }
            Assert.That(((JArray)result["owners"]).Count, Is.EqualTo(70));
            foreach (var group in ((JArray)result["owners"]).GroupBy(c => c["width"] + "x" + c["height"]))
                Assert.That(group.Select(c => (string)c["key"]).Distinct().Count(), Is.EqualTo(14));
            foreach (var hash in ((JObject)result["sourceHashes"]).Properties()) Assert.That(Hash(hash.Name), Is.EqualTo((string)hash.Value));
            result["complete"] = true;
            if (converted)
            {
                var prior = JObject.Parse(File.ReadAllText(Path.Combine(output,"Before","Geometry.json")));
                Assert.That((bool)prior["complete"], Is.True); Helper("Compare",prior,result);
                var old = ((JArray)prior["owners"]).Where(c => c["instances"] != null).ToDictionary(Key);
                foreach (var owner in ((JArray)result["owners"]).Where(c => c["instances"] != null))
                {
                    var a = (JArray)owner["instances"]; var b = (JArray)old[Key(owner)]["instances"]; Assert.That(a.Count, Is.EqualTo(b.Count));
                    for (int i = 0; i < a.Count; i++) CompareInstance(b[i],a[i]);
                }
            }
            Save(file,result);
        }

        static JObject Add(JObject result,object scope,JToken owner,Vector2Int size,BindingMap map,string factory)
        {
            var data = Measure(scope,map); data["key"] = (string)owner["key"]; data["asset"] = (string)owner["asset"]; data["path"] = (string)owner["path"];
            data["width"] = size.x; data["height"] = size.y; data["runtimeFactory"] = factory; ((JArray)result["owners"]).Add(data); return data;
        }
        static JObject Measure(object scope,BindingMap map)
        {
            var rt = (RectTransform)map.transform;
            Assert.That(rt.rect.width, Is.GreaterThan(0)); Assert.That(rt.rect.height, Is.GreaterThan(0));
            var data = new JObject { ["root"] = (JObject)Helper("Geometry",scope,rt),["parent"] = (JObject)Helper("Geometry",scope,(RectTransform)rt.parent),
                ["rects"] = new JObject(),["texts"] = new JObject() };
            foreach (string key in new[] { "art","icon","gradeFrame","setIcon","wearer","badge","level","statIcon","stat","selectedPlate","highlight" })
                ((JObject)data["rects"])[key] = (JObject)Helper("Geometry",scope,(RectTransform)Helper("Rect",map,key));
            foreach (string key in new[] { "level","stat","enhancement" }) ((JObject)data["texts"])[key] = (JObject)Helper("Text",scope,map.Require<GameText>(key));
            return data;
        }
        static void CompareInstance(JToken before,JToken after)
        {
            var a = (JObject)after.DeepClone(); var b = (JObject)before.DeepClone();
            foreach (var item in new[] { a,b }) { item["key"] = "Growth"; item["width"] = 0; item["height"] = 0; }
            Helper("Compare",new JObject { ["complete"] = true,["owners"] = new JArray(b) },new JObject { ["owners"] = new JArray(a) });
        }
        static BindingMap Worn(BindingMap row,int index) => row.Require<Image>("emptyGear"+index).GetComponentInParent<BindingMap>(true).Require<BindingMap>("wornCard");
        static EquipmentInventoryItem Item(string id,string slot,string hero) => new EquipmentInventoryItem { instanceId = id,templateId = "Card"+slot,slot = slot,
            grade = "epic",setId = "critical",itemLevel = 85,enhanceLevel = 15,equippedHeroId = hero,mainStat = new EquipmentStatValue { kind = "healthPct",value = 1900 } };
        static string Key(JToken value) => value["key"] + "/" + value["width"] + "x" + value["height"];
        static object Helper(string name,params object[] args) => typeof(CardAnchorProbe).GetMethod(name,Static).Invoke(null,args);
        static object Call(object target,string name,params object[] args) => target.GetType().GetMethod(name,Hidden).Invoke(target,args);
        static object Field(object target,string name) => target.GetType().GetField(name,Hidden).GetValue(target);
        static void Set(object target,string name,object value) => target.GetType().GetField(name,Hidden).SetValue(target,value);
        static void Activate(Transform node,Transform root) { while (node) { node.gameObject.SetActive(true); if (node == root) break; node = node.parent; } }
        static void Source(BindingMap map) => Helper("Source",(RectTransform)map.transform,4920291520471238964L);
        static void Save(string file,JObject data) => File.WriteAllText(file,data.ToString());
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Application.dataPath,"..",path)))).Replace("-","").ToLowerInvariant(); }
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => key;
        }
    }
}
#endif
