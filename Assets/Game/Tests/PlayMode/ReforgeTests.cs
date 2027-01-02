#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ReforgeTests
    {
        private const string First = "10000000000000000000000000000001";
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private sealed class Labels : ILocaleService
        {
            private readonly Dictionary<string,string> labels = JObject.Parse(AstralOath.Editor.NameFiles.ReadAllText(
                "Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"].ToDictionary(x => (string)x["key"],x => (string)x["text"]);
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => labels.TryGetValue(key,out string label) ? label : key;
        }

        // result 为模拟服务端的新快照，返回本地受控答复器。故意等待确认，确保界面不提前发放。
        private sealed class Reply : IDisposable
        {
            private readonly HttpListener http = new HttpListener();
            private readonly TaskCompletionSource<bool> gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal readonly ConcurrentQueue<string> Posts = new ConcurrentQueue<string>();
            internal readonly Uri Endpoint;
            internal Reply(EquipmentInventorySnapshot result)
            {
                var port = new TcpListener(IPAddress.Loopback,0);
                port.Start();
                Endpoint = new Uri("http://127.0.0.1:" + ((IPEndPoint)port.LocalEndpoint).Port + "/");
                port.Stop();
                http.Prefixes.Add(Endpoint.AbsoluteUri);
                http.Start();
                byte[] json = Encoding.UTF8.GetBytes(JsonUtility.ToJson(result));
                _ = Task.Run(async () =>
                {
                    try
                    {
                        while (http.IsListening)
                        {
                            var ctx = await http.GetContextAsync();
                            using var read = new StreamReader(ctx.Request.InputStream,Encoding.UTF8);
                            Posts.Enqueue(await read.ReadToEndAsync());
                            await gate.Task;
                            ctx.Response.ContentLength64 = json.Length;
                            await ctx.Response.OutputStream.WriteAsync(json,0,json.Length);
                            ctx.Response.Close();
                        }
                    }
                    catch (Exception) when (!http.IsListening) { }
                });
            }
            internal void Release() => gate.TrySetResult(true);
            public void Dispose() { http.Close(); Release(); }
        }

        // after 指定扣款前后，返回固定背包。包括一件锁定、一件同部位及一件不符合条件的装备。
        private static EquipmentInventorySnapshot Inventory(bool after)
        {
            var items = new EquipmentInventoryItem[3];
            for (int index = 0; index < items.Length; index++)
            {
                bool done = after && index == 0;
                EquipmentStatValue Stat(string kind,int value,int count = 0) =>
                    new EquipmentStatValue { kind = kind, value = value, enhancementCount = count, enhancementCountKnown = true };
                items[index] = new EquipmentInventoryItem
                {
                    instanceId = index == 0 ? First : index.ToString("D32"), slot = "weapon", templateId = "training_speed_weapon",
                    grade = index == 2 ? "rare" : "epic", setId = "speed", locked = index == 0,
                    itemLevel = done ? 90 : 85, enhanceLevel = index == 2 ? 12 : 15, enhancementSupported = true,
                    mainStat = Stat("attack",done ? 525 : 500),
                    substats = new[] { Stat("attackPct",done ? 2700 : 2200,3), Stat("effectivenessBp",done ? 800 : 700),
                        Stat("healthPct",done ? 1300 : 1000,1), Stat("speed",done ? 7 : 6,1) }
                };
            }
            return new EquipmentInventorySnapshot
            {
                capacity = 500, used = items.Length, version = after ? 101 : 100, items = items,
                materials = new EquipmentEnhancementBalances { gold = after ? 850000 : 1200000, items = Array.Empty<EquipmentEnhancementBalance>(),
                    reforge = new ReforgeCatalog { kind = "reforge_crystal", quantity = 200, available = after ? 13 : 213, goldCost = 350000,
                        previews = items.Where(row => row.itemLevel == 85 && row.enhanceLevel == 15)
                            .Select(row => new ReforgePreview { instanceId = row.instanceId, mainValue = 525,
                                values = new[] { 2700, 800, 1300, 7 } }).ToArray() } }
            };
        }

        private sealed class Page : IDisposable
        {
            private readonly BindingScope scope = new BindingScope(CancellationToken.None);
            private readonly Canvas canvas;
            private readonly object binder;
            private readonly EquipmentInventoryApi api;
            internal readonly BindingMap PageMap, Bag;
            internal EquipmentInventorySnapshot Updated;
            internal object ActiveReforge => binder.GetType().GetField("activeReforge", Hidden).GetValue(binder);
            internal BindingMap Forge => PageMap.Require<BindingMap>("reforge");

            // url 是只接受本机请求的测试地址，inventory 是初始报价。返回真实页面与实际背包 Binder。
            internal Page(Uri url, EquipmentInventorySnapshot inventory)
            {
                var root = new GameObject("ReforgeProof",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
                canvas = root.GetComponent<Canvas>();
                if (!Object.FindObjectOfType<AudioListener>()) root.AddComponent<AudioListener>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var scale = root.GetComponent<CanvasScaler>();
                scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scale.referenceResolution = new Vector2(1920,1080);
                scale.matchWidthOrHeight = 1;
                var asset = AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
                var host = Object.Instantiate(asset,root.transform,false);
                host.SetActive(true);
                var view = new HeroInventory();
                typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[] { host });
                PageMap = host.GetComponent<BindingMap>();
                Bag = PageMap.Require<BindingMap>("gearBrowser").Require<BindingMap>("bagPane");
                var type = typeof(HeroInventoryBinder).Assembly.GetType("AstralOath.Client.Home.EquipmentInventoryBinder",true);
                api = new EquipmentInventoryApi(url,_ => Task.FromResult("local-test"),scope.Token);
                api.InventoryChanged += value => Updated = value;
                var hero = new HeroInventoryItem { instanceId = "abc",templateId = "c1001", level = 50, stars = 5 };
                binder = Activator.CreateInstance(type,Hidden,null,new object[] { PageMap, new Labels(), api,
                    (Func<CancellationToken,Task<EquipmentInventorySnapshot>>)(_ => Task.FromResult(inventory)),
                    (Func<HeroInventoryItem[]>)(() => new[] { hero }),(Func<HeroInventoryItem>)(() => hero),
                    (Func<string,string>)(_ => "测试"), (Func<HeroInventoryItem,BattleStats>)(_ => new BattleStats(100,1000,100,100)),
                    (Func<string,(int attack,int health)>)(_ => (0,0)), (Action<Image,string>)((image,id) => image.enabled = false),
                    (Action)(() => { }), null, null },null);
                Call("Bind",scope);
                Call("AcceptSnapshot",inventory);
                Call("Show",false,null);
                var upgrade = Bag.Require<GameButton>("enhance");
                Assert.That(upgrade.IsInteractable() && upgrade.gameObject.activeInHierarchy,Is.True);
                upgrade.onClick.Invoke();
            }

            internal object Call(string method,params object[] args) => binder.GetType().GetMethod(method,Hidden).Invoke(binder,args);
            internal void Shot(string name,int width=2464,int height=1200) =>
                UiProof.Save(canvas,Environment.GetEnvironmentVariable("ASTRAL_ENTRY_CAPTURE_DIR"),name,width,height);
            internal void Click(string key)
            {
                var button = Forge.Require<GameButton>(key);
                Assert.That(button.IsInteractable() && button.gameObject.activeInHierarchy,Is.True,key);
                button.onClick.Invoke();
            }
            public void Dispose() { scope.Dispose(); api.Dispose(); Object.Destroy(canvas.gameObject); }
        }

        [UnityTest]
        public IEnumerator SmallSelectionMarkShadesOnlyTheChosenCard()
        {
            using var reply = new Reply(Inventory(true));
            using var page = new Page(reply.Endpoint,Inventory(false));
            yield return null;
            Canvas.ForceUpdateCanvases();
            var map = page.Forge;
            var cards = map.Require<RectTransform>("cards");
            var first = (RectTransform)cards.GetChild(0);
            var second = (RectTransform)cards.GetChild(1);
            Image Tick(RectTransform card) => card.GetComponentsInChildren<Image>(true)
                .Single(image => image.sprite == map.Require<Image>("check").sprite);
            // 开页选中背包当前装备，未必是重铸列表的第一件。
            if (!first.GetComponent<BindingMap>().Require<Image>("highlight").enabled) (first,second) = (second,first);
            var mark = Tick(first);
            var other = Tick(second);
            Assert.That(mark.rectTransform.rect.width / first.rect.width,Is.InRange(.27f,.36f));
            Assert.That(mark.raycastTarget,Is.False);
            var shade = mark.transform.parent.GetComponent<Image>();
            Assert.That(shade.color.a,Is.InRange(.4f,.65f));
            Assert.That(shade.raycastTarget,Is.False);
            Assert.That(mark.isActiveAndEnabled,Is.True);
            Assert.That(other.isActiveAndEnabled,Is.False);
            var pick = second.GetComponent<BindingMap>().Require<GameButton>("select");
            pick.onClick.Invoke();
            Assert.That(mark.isActiveAndEnabled || shade.isActiveAndEnabled,Is.False);
            Assert.That(other.isActiveAndEnabled,Is.True);
            yield return new WaitForSecondsRealtime(.4f);
            page.Shot("Picked");
            pick.onClick.Invoke();
            Assert.That(other.isActiveAndEnabled,Is.False);
        }

        // 无参数，返回 void。核对重铸确认前的本地报价不丢失服务器下发的自定义展示，不更改原件。
        [Test]
        public void MailGearReforgePreviewPreservesPresentation()
        {
            var snapshot = Inventory(false);
            var item = snapshot.items[0];
            JsonUtility.FromJsonOverwrite(
                @"{""templateId"":""mail_0123456789abcdef0123456789abcdef"",""displayIcon"":""IconEqWeaponArena026"",""displayName"":""纪念战斧"",""displayDescription"":""纪念装备说明""}",item);
            var project = typeof(EquipmentInventoryItem).Assembly.GetType("AstralOath.Client.Home.ReforgeBinder", true)
                .GetMethod("Project", Hidden | BindingFlags.Static);
            var preview = (EquipmentInventoryItem)project.Invoke(null, new object[] { item,snapshot.materials.reforge.previews[0] });
            Assert.That(item.itemLevel, Is.EqualTo(85));
            Assert.That(preview.itemLevel, Is.EqualTo(90));
            var row = JObject.Parse(JsonUtility.ToJson(preview));
            Assert.That((string)row["displayName"], Is.EqualTo("纪念战斧"));
            Assert.That((string)row["displayDescription"], Is.EqualTo("纪念装备说明"));
            Assert.That((string)row["displayIcon"], Is.EqualTo("IconEqWeaponArena026"));
        }

        [TestCase("reforge_crystal")]
        [TestCase("ReforgeCrystal")]
        public void ReforgeMaterialUsesLegendaryFrame(string id) => Assert.That(ItemFrames.Grade(id),Is.EqualTo(5));

        // 无参数，返回 IEnumerator 驱动重铸流程，验证只提交一次并淡入回执。
        [UnityTest,Timeout(35000)]
        public IEnumerator BagQuotesConfirmsOnceAndUsesServerReceipt()
        {
            using var reply = new Reply(Inventory(true));
            var initial = Inventory(false);
            using var page = new Page(reply.Endpoint,initial);
            yield return null;
            var map = page.Forge;
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(map.gameObject.activeInHierarchy,Is.True);
            Assert.That(page.Bag.Require<GameButton>("enhance").GetComponentInChildren<GameText>(true).text,Is.EqualTo("重铸"));
            Assert.That(map.Require<RectTransform>("cards").childCount,Is.EqualTo(2));
            Assert.That(map.Require<GameText>("nextLevel").text,Is.EqualTo("90"));
            Assert.That(map.Require<GameText>("nextMain").text,Is.EqualTo("525"));
            Assert.That(map.Require<GameText>("next0").text,Is.EqualTo("27%"));
            page.Shot("Reforge");
            page.Shot("Reforge16",1920,1080);
            var gesture = map.Require<GameButton>("clear").GetComponent<GameLongPress>();
            var touch = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current) { pointerId=23 };
            gesture.OnPointerDown(touch);
            yield return new WaitForSecondsRealtime(.68f);
            page.Shot("Item");
            gesture.OnPointerUp(touch);
            gesture = map.Require<GameButton>("materialInfo").GetComponent<GameLongPress>();
            gesture.OnPointerDown(touch);
            yield return new WaitForSecondsRealtime(.68f);
            var icon = map.Require<Image>("crystal").sprite;
            var tooltip = map.transform.root.GetComponentsInChildren<Image>()
                .Single(image => image.sprite == icon && !image.transform.IsChildOf(map.transform));
            var tip = tooltip.GetComponentInParent<BindingMap>();
            Assert.That(tip.Require<Image>("tooltipItemBackground").sprite.name,Is.EqualTo("ItembgStuff5"));
            page.Shot("Crystal");
            gesture.OnPointerUp(touch);
            page.Click("slot1");
            yield return null;
            Assert.That(map.Require<RectTransform>("cards").childCount,Is.Zero);
            Assert.That(map.Require<GameButton>("review").interactable,Is.False);
            page.Click("slot0");
            yield return null;
            map.Require<RectTransform>("cards").GetChild(0).GetComponent<BindingMap>().Require<GameButton>("select").onClick.Invoke();
            page.Click("review");
            Assert.That(map.Require<GameObject>("confirmation").activeSelf,Is.True);
            page.Shot("Confirm");
            page.Click("cancel");
            Assert.That(reply.Posts,Is.Empty);
            page.Click("review");
            page.Click("confirm");
            map.Require<GameButton>("confirm").onClick.Invoke();
            for (int i = 0; i < 200 && reply.Posts.IsEmpty; ++i) yield return new WaitForSecondsRealtime(.02f);
            Assert.That(reply.Posts.Count,Is.EqualTo(1));
            Assert.That(page.Updated,Is.Null);
            Assert.That(map.Require<GameObject>("strike").activeSelf,Is.True, "Strike starts before the response.");
            Assert.That(map.Require<GameObject>("confirmation").activeSelf,Is.False);
            yield return new WaitForSecondsRealtime(1.8f);
            Assert.That(map.Require<GameObject>("strike").activeSelf,Is.True);
            Assert.That(page.Updated,Is.Null);
            Assert.That(map.Require<GameObject>("outcome").activeSelf,Is.False);
            Assert.That((bool)page.Call("Back"),Is.True);
            Assert.That(map.gameObject.activeSelf,Is.True);
            var body = JObject.Parse(reply.Posts.Single());
            Assert.That((string)body["action"],Is.EqualTo("reforge"));
            Assert.That((string)body["instanceId"],Is.EqualTo(First));
            Assert.That((long)body["expectedVersion"],Is.EqualTo(100));
            reply.Release();
            for (int i = 0; i < 200 && page.Updated == null; ++i) yield return new WaitForSecondsRealtime(.02f);
            Assert.That(page.Updated.items[0].itemLevel,Is.EqualTo(90));
            Assert.That(initial.items[0].itemLevel,Is.EqualTo(85));
            Assert.That(initial.items[0].mainStat.value,Is.EqualTo(500));
            yield return new WaitForSecondsRealtime(.53f);
            page.Shot("Strike");
            for (int i = 0; i < 180 && !map.Require<GameObject>("outcome").activeSelf; ++i) yield return new WaitForSecondsRealtime(.02f);
            Assert.That(map.Require<GameObject>("outcome").activeSelf,Is.True);
            void Receipt(string key,string amount,string score)
            {
                var panel = map.Require<RectTransform>(key).GetChild(0).GetComponent<BindingMap>();
                var column = panel.Require<BindingMap>("popupItem");
                Assert.That(panel.Require<Image>("popupPlate").sprite,Is.SameAs(panel.Require<Image>("popup_epic").sprite));
                Assert.That(column.Require<BindingMap>("main").Require<GameText>("value").text,Is.EqualTo(amount));
                Assert.That(column.Require<BindingMap>("score").Require<GameText>("value").text,Is.EqualTo(score));
                Assert.That(column.Require<GameText>("description").gameObject.activeInHierarchy,Is.False);
                Assert.That(column.Require<GameText>("set").text,Does.Contain("速度套装"));
                Assert.That(column.Require<GameObject>("detail").transform.Find("SetEffect").gameObject.activeInHierarchy,Is.True);
                Assert.That(panel.GetComponent<CanvasGroup>().blocksRaycasts,Is.False);
                Assert.That(panel.GetComponent<CanvasGroup>().alpha,Is.EqualTo(1));
                Assert.That(column.Require<BindingMap>("sub0").Require<GameText>("label").text,Does.Contain("(3)"));
                Assert.That(panel.Require<GameButton>("dismiss").gameObject.activeSelf,Is.False);
                Assert.That(column.Require<GameButton>("lock").gameObject.activeInHierarchy,Is.False);
            }
            Receipt("before","500","75");
            Receipt("after","525","88");
            Assert.That(map.Require<GameObject>("empty").activeInHierarchy,Is.False);
            Assert.That(reply.Posts.Count,Is.EqualTo(1));
            yield return new WaitForSecondsRealtime(.4f);
            page.Shot("Result");
            page.Shot("Result16",1920,1080);
            page.Shot("Result43",1440,1080);
            // 对同一次服务端回执采样，避免慢帧或截图耗时跳过短暂的淡入区间。
            var forge = page.ActiveReforge;
            var start = forge.GetType().GetField("receiptStart", Hidden);
            Assert.That(start, Is.Not.Null, "The result must fade in after the strike.");
            // elapsed（float）为采样秒数，expected（float）为目标透明度，light（bool）表示是否应看到背光。无返回值。
            void Sample(float elapsed,float expected,bool light)
            {
                start.SetValue(forge, Time.unscaledTime - elapsed);
                Canvas.ForceUpdateCanvases();
                foreach (var target in new[] { map.Require<GameText>("complete").transform,
                    map.Require<RectTransform>("before"),map.Require<RectTransform>("after") })
                    Assert.That(target.GetComponent<CanvasGroup>().alpha, Is.EqualTo(expected).Within(.02f), target.name);
                Assert.That(map.Require<Image>("rays").color.a > 0, Is.EqualTo(light));
                Assert.That(map.Require<GameButton>("dismiss").image.color.a, Is.GreaterThan(.8f));
            }
            Sample(0,0,false);
            page.Shot("FadeStart");
            Sample(.1f,.5f,false);
            page.Shot("FadeHalf");
            Sample(.4f,1,true);
            page.Shot("FadeFull");
            Assert.That(reply.Posts.Count, Is.EqualTo(1));
            page.Click("dismiss");
            yield return null;
            Assert.That(map.Require<RectTransform>("cards").childCount,Is.EqualTo(1));
            Assert.That(map.Require<GameButton>("review").interactable,Is.False);
            Assert.That(map.Require<GameObject>("empty").activeInHierarchy,Is.True);
            page.Shot("Empty");
            page.Click("back");
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(map.gameObject.activeSelf,Is.False);
        }

        [UnityTest]
        public IEnumerator InsufficientMaterialAndRemoteUpdatesCannotSpend()
        {
            using var reply = new Reply(Inventory(true));
            var snapshot = Inventory(false);
            snapshot.materials.reforge.available = 199;
            using var page = new Page(reply.Endpoint,snapshot);
            yield return null;
            var map = page.Forge;
            Assert.That(map.Require<GameButton>("review").interactable,Is.False);
            map.Require<GameButton>("review").onClick.Invoke();
            Assert.That(map.Require<GameObject>("confirmation").activeSelf,Is.False);
            page.Call("OnRemoteInventory",Inventory(true));
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(map.gameObject.activeSelf,Is.False);
            Assert.That(reply.Posts,Is.Empty);
        }
    }
}
#endif
