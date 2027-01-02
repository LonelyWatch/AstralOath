#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Offline fixture captures of production prefabs and binders, not reconstructed UI.
    public sealed class EquipmentUiFollowupPresentationTests
    {
        private const string Home = "Assets/Game/Modules/Home/";
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly int[] Main = { 1200, 1400, 1600, 1900, 2100, 2400, 2600, 2800, 3100, 3400, 3600, 3900, 4300, 4600, 5000, 6000 };
        private static readonly long[] Xp = { 0, 525, 1182, 1969, 3019, 4594, 6694, 9582, 13257, 17719, 23232, 30319, 39244, 50269, 64182, 82032 };

        [Serializable] private sealed class SweepSample { public float requestedSeconds; public int sourceFrame; public bool visible; }
        [Serializable] private sealed class Evidence
        {
            public string kind = "offline fixture / production prefabs and binders";
            public string network = "No requests; fixture snapshot and rules supplied in memory.";
            public string sweepClock = "Production Binder elapsed-time sampling, 0..1.1s in 1/30s steps; controlled phase rather than real-time network flow.";
            public string sourceAnimation = "itemupgrade_statup, original curves, 32 frames at30fps, 1.0333s";
            public string equipmentData = "Project training_critical_boots ID and description; Lv85 values and receipts are controlled visual fixture data, not that server template's reproduction.";
            public int[] sweepCropBottomLeft = { 160, 360, 520, 440 };
            public string[] fullFrames = { "0000", "0200", "0600", "1100" };
            public string[] viewports = { "1920x1080", "1400x1080" };
            public string boundary = "Fixture economy, characters and receipts do not replace real-server, original-account or Player acceptance.";
            public SweepSample[] samples;
        }

        private sealed class Labels : ILocaleService
        {
            [Serializable] private sealed class Row { public string key, text; }
            [Serializable] private sealed class File { public Row[] rows; }
            private readonly Dictionary<string, string> values = JsonUtility.FromJson<File>(global::AstralOath.Editor.NameFiles.ReadAllText(
                "Assets/Game/Modules/Arena/Configs/arena-zh-hans.json")).rows.ToDictionary(row => row.key, row => row.text);
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => values.TryGetValue(key, out var value) ? value : key;
        }

        private static object Field(object target, string key) => target.GetType().GetField(key, Hidden).GetValue(target);
        private static void Set(object target, string key, object value) => target.GetType().GetField(key, Hidden).SetValue(target, value);
        private static object Call(object target, string key, params object[] args) => target.GetType().GetMethod(key, Hidden).Invoke(target, args);
        private static IEnumerator Visible(GameObject root)
        {
            float deadline = Time.realtimeSinceStartup + 3;
            while (Time.realtimeSinceStartup < deadline &&
                   (!root.activeInHierarchy || root.GetComponentsInParent<CanvasGroup>(true).Any(group => group.alpha < .999f) ||
                    root.GetComponentsInChildren<CanvasGroup>().Any(group => group.alpha < .999f)))
                yield return null;
            Assert.That(root.activeInHierarchy, Is.True, "The production page must be shown before capture.");
            Assert.That(root.GetComponentsInParent<CanvasGroup>(true).All(group => group.alpha >= .999f), Is.True,
                "Wait for the actual panel entrance instead of recording its transparent first frame.");
            Assert.That(root.GetComponentsInChildren<CanvasGroup>().All(group => group.alpha >= .999f), Is.True,
                "Every visible nested panel must finish its real entrance before capture.");
            Canvas.ForceUpdateCanvases();
        }
        private static Sprite Art(string key) => AssetDatabase.LoadAssetAtPath<Sprite>(Home + "Res/Textures/Inventory/Equipment/" + key + ".png");
        private static string Stat(EquipmentStatValue stat) => stat.kind == "attack" ? stat.value.ToString(CultureInfo.InvariantCulture)
            : (stat.value / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%";
        private static void PaintCard(EquipmentItemCardBinder card, EquipmentInventoryItem item) => card.Set(
            Art("icon_eq_boot_arena026"), Art("_itembg_equip_5"), Art("icon_set_cri"), Art("cm_icon_stat_max_hp"),
            null, item.itemLevel, item.enhanceLevel, "");

        private static EquipmentInventoryItem Item(int level, string id = "followup-current", string hero = null) => new EquipmentInventoryItem
        {
            instanceId = id, templateId = "training_critical_boots", slot = "boots", setId = "critical", grade = "epic", itemLevel = 85,
            equippedHeroId = hero, enhanceLevel = level, xp = level == 3 ? 2000 : level == 6 ? 6700 : Xp[level], enhancementSupported = true,
            mainStat = new EquipmentStatValue { kind = "healthPct", value = Main[level] },
            substats = new[] { new EquipmentStatValue { kind = "attack", value = 34 },
                new EquipmentStatValue { kind = "critChanceBp", value = 400 },
                new EquipmentStatValue { kind = "defensePct", value = level >= 3 ? 1000 : 500, enhancementCount = level >= 3 ? 1 : 0, enhancementCountKnown = true },
                new EquipmentStatValue { kind = "critDamageBp", value = level >= 6 ? 1200 : 700, enhancementCount = level >= 6 ? 1 : 0, enhancementCountKnown = true } }
        };

        private sealed class Capture : IDisposable
        {
            internal readonly GameObject Root;
            private readonly Canvas surface;
            private readonly Camera camera;
            private RenderTexture target;
            private readonly string directory;
            /// <summary>output（string）是可选截图目录，缺省沿用强化测试目录。构造函数无返回值，建立离线画布与相机。</summary>
            internal Capture(string output = null)
            {
                directory = output ?? Environment.GetEnvironmentVariable("ASTRAL_ENHANCEMENT_CAPTURE_DIR");
                Root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Offline equipment followup capture"), typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                surface = Root.GetComponent<Canvas>(); surface.sortingOrder = 30000;
                camera = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Followup capture camera"), typeof(Camera)).GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.01f, .02f, .04f, 1);
                camera.cullingMask = 1 << 31; camera.enabled = false;
                surface.renderMode = RenderMode.ScreenSpaceCamera; surface.worldCamera = camera; surface.planeDistance = 1;
                var scaler = Root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1;
                Resize(1920);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            }
            internal void Resize(int width)
            {
                camera.targetTexture = null;
                if (target) RenderTexture.ReleaseTemporary(target);
                target = RenderTexture.GetTemporary(width, 1080, 24);
                camera.targetTexture = target;
            }
            internal GameObject Instantiate(string name) => Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                Home + "Res/Prefab/" + name + ".prefab"), Root.transform, false);

            internal void Frame(string name, bool cropped = false)
            {
                foreach (var child in Root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 31;
                Canvas.ForceUpdateCanvases(); camera.Render();
                var previous = RenderTexture.active;
                var region = cropped ? new Rect(160, 360, 520, 440) : new Rect(0, 0, target.width, target.height);
                var picture = new Texture2D((int)region.width, (int)region.height, TextureFormat.RGB24, false);
                try
                {
                    RenderTexture.active = target; picture.ReadPixels(region, 0, 0); picture.Apply();
                    // A real camera/Canvas rendering must contain more than the clear color.
                    var pixels = picture.GetPixels32();
                    Assert.That(pixels.Any(pixel => Math.Max(pixel.r, Math.Max(pixel.g, pixel.b)) > 100), Is.True, name + " rendered blank");
                    if (!string.IsNullOrEmpty(directory))
                    {
                        var path = Path.Combine(directory, name + ".png");
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        File.WriteAllBytes(path, picture.EncodeToPNG());
                    }
                }
                finally { RenderTexture.active = previous; Object.Destroy(picture); }
            }

            internal void Manifest(string text)
            {
                if (!string.IsNullOrEmpty(directory)) File.WriteAllText(Path.Combine(directory, "followup-evidence.json"), text);
            }

            internal Color32[] Pixels(Rect region)
            {
                var previous = RenderTexture.active;
                var picture = new Texture2D((int)region.width, (int)region.height, TextureFormat.RGB24, false);
                try
                {
                    RenderTexture.active = target; picture.ReadPixels(region, 0, 0); picture.Apply();
                    return picture.GetPixels32();
                }
                finally { RenderTexture.active = previous; Object.Destroy(picture); }
            }

            internal Color32 Pixel(RectTransform rect, Vector2 normalized)
            {
                var local = new Vector3(rect.rect.xMin + normalized.x * rect.rect.width,
                    rect.rect.yMin + normalized.y * rect.rect.height, 0);
                var point = camera.WorldToScreenPoint(rect.TransformPoint(local));
                var previous = RenderTexture.active;
                var picture = new Texture2D(1, 1, TextureFormat.RGB24, false);
                try
                {
                    RenderTexture.active = target;
                    picture.ReadPixels(new Rect(Mathf.Floor(point.x), Mathf.Floor(point.y), 1, 1), 0, 0); picture.Apply();
                    return picture.GetPixels32()[0];
                }
                finally { RenderTexture.active = previous; Object.Destroy(picture); }
            }

            public void Dispose()
            {
                camera.targetTexture = null;
                if (target) RenderTexture.ReleaseTemporary(target);
                Object.Destroy(camera.gameObject); Object.Destroy(Root);
            }
        }

        private sealed class Enhancement : IDisposable
        {
            internal readonly GameObject Root;
            internal readonly BindingMap Map;
            private readonly BindingScope scope = new BindingScope(CancellationToken.None);
            private readonly object binder;
            internal Enhancement(Capture capture)
            {
                Root = capture.Instantiate("EquipmentEnhancement"); Map = Root.GetComponent<BindingMap>();
                var view = (EquipmentEnhancement)Activator.CreateInstance(typeof(EquipmentEnhancement), Hidden, null, new object[] { Map }, null);
                var type = typeof(EquipmentEnhancement).Assembly.GetType("AstralOath.Client.Home.EquipmentEnhancementBinder");
                var locale = new Labels();
                binder = Activator.CreateInstance(type, Hidden, null, new object[] { view, scope, locale, null,
                    (Action)(() => { }), (Action<EquipmentInventorySnapshot>)(_ => { }),
                    (Action<EquipmentItemCardBinder, EquipmentInventoryItem>)PaintCard,
                    (Func<EquipmentInventoryItem, string>)(_ => GameText.Format(locale, "home.gear.title", locale.Resolve("home.gear.boots"))),
                    (Func<EquipmentStatValue, Sprite>)(_ => Art("cm_icon_stat_max_hp")), (Func<EquipmentStatValue, string>)Stat,
                    (Func<EquipmentInventoryItem, string>)(_ => locale.Resolve("home.gear.epic") + locale.Resolve("home.gear.boots")),
                    (Func<EquipmentInventoryItem, string>)(_ => locale.Resolve("home.gear.criticalSet") + " (0/2)") }, null);
                var opening = Item(0);
                Set(binder, "target", opening);
                Set(binder, "profile", new EquipmentEnhancementProfile { supported = true, mainValues = Main, xpThresholds = Xp });
                var materials = new[] { ("ma_est1e", 100, 1600), ("ma_est2e", 1500, 14400), ("ma_est4e", 4500, 43200), ("ma_est6e", 13500, 129600) }
                    .Select(row => new EquipmentEnhancementMaterialRule { id = row.Item1, experience = row.Item2, goldPerUnit = row.Item3, slots = new[] { "boots" } }).ToArray();
                Set(binder, "materials", materials);
                Set(binder, "inventory", Snapshot(opening, materials));
                var display = typeof(EquipmentEnhancement).Assembly.GetType("AstralOath.Client.Home.EquipmentEnhancementResultDisplay");
                Set(binder, "resultDisplay", Activator.CreateInstance(display, Hidden, null, new object[] { opening }, null));
                view.Show(); Call(binder, "Refresh");
            }

            private static EquipmentInventorySnapshot Snapshot(EquipmentInventoryItem item, EquipmentEnhancementMaterialRule[] materials) =>
                new EquipmentInventorySnapshot { capacity = 500, used = 1, version = item.enhanceLevel + 1, items = new[] { item },
                    materials = new EquipmentEnhancementBalances { gold = 148608996,
                        items = materials.Select(row => new EquipmentEnhancementBalance { kind = row.id, quantity = 10000 }).ToArray() } };

            internal void Click(string key)
            {
                var button = Map.Require<GameButton>(key);
                Assert.That(button.IsInteractable() && button.gameObject.activeInHierarchy, Is.True, key);
                button.onClick.Invoke();
            }
            internal void Reveal(int level)
            {
                var item = Item(level);
                Set(binder, "presentedReceipt", Snapshot(item, (EquipmentEnhancementMaterialRule[])Field(binder, "materials")));
                string changed = level == 3 ? "defensePct" : "critDamageBp";
                Set(binder, "lastResult", new EquipmentEnhancementResult { changes = new[] { new EquipmentEnhancementChange
                    { kind = changed, before = level == 3 ? 500 : 700, after = level == 3 ? 1000 : 1200 } } });
                Set(binder, "animating", true); Set(binder, "startPlayed", true); Set(binder, "finishPlayed", true);
                Set(binder, "animationStart", Time.unscaledTime - 2.3f);
                Call(binder, "Animate");
            }
            internal void Pose(float elapsed)
            {
                Set(binder, "resultSweepStart", Time.unscaledTime - elapsed);
                Call(binder, "UpdateResultSweeps");
            }
            public void Dispose() { scope.Dispose(); Object.Destroy(Root); }
        }

        // 仅替换测试 HTTP 传输。仍走正式按钮、序列化、回执校验和刷新，不接触真实背包。
        private sealed class SaleReceipt : HttpMessageHandler
        {
            internal int Calls;
            internal string Body, Route, Reply, SuccessMessage;
            internal Func<HttpRequestMessage, Task<HttpResponseMessage>> Respond;

            /// <summary>记录 request 发出的售卖动作，token 控制取消，返回 Task&lt;HttpResponseMessage&gt; 包含剩余的已穿戴装备。</summary>
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Calls++;
                Body = request.Content == null ? null : await request.Content.ReadAsStringAsync();
                Route = request.Method + " " + request.RequestUri.AbsolutePath;
                if (Respond != null) return await Respond(request);
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(Reply) };
            }
        }

        private sealed class Inventory : IDisposable
        {
            internal readonly GameObject Root;
            internal readonly BindingMap Single;
            private readonly object binder;
            private readonly BindingScope scope = new BindingScope(CancellationToken.None);
            private readonly EquipmentInventoryApi api;
            /// <summary>构建背包测试界面。capture 是渲染环境，transfer 指定候选装备是否已被占用，
            /// sale 可指定售卖回执，batch 为真时提供同部位多选和锁定装备。wornLocked 为真时锁定已佩戴装备，
            /// reused 为真时复用上次显示锁定底板的视图。构造完成后得到可释放的 Inventory 实例。</summary>
            internal Inventory(Capture capture, bool transfer = false, SaleReceipt sale = null, bool batch = false, bool wornLocked = false, bool reused = false)
            {
                Root = capture.Instantiate("HeroInventory");
                // Keep the fixture focused on the production equipment page and its overlays.
                foreach (Transform child in Root.transform) child.gameObject.SetActive(false);
                Root.SetActive(true);
                var map = Root.GetComponent<BindingMap>();
                Single = map.Require<BindingMap>("gearBrowser").Require<BindingMap>("singleSlot");
                var hero = new HeroInventoryItem { instanceId = "followup-hero", templateId = "c1001", level = 50, stars = 5 };
                var snapshot = new EquipmentInventorySnapshot { capacity = 500, used = 2, version = 1,
                    items = new[] { Item(3, hero: hero.instanceId), Item(15, "followup-candidate", transfer ? "donor" : null) }, materials = new EquipmentEnhancementBalances() };
                JsonUtility.FromJsonOverwrite(@"{""saleGold"":25525,""salePowder"":396,""salePowderKind"":""ma_est1e""}", snapshot.items[1]);
                snapshot.items[0].locked = wornLocked;
                if (reused)
                    map.Require<BindingMap>("gearBrowser").Require<BindingMap>("bagPane").Require<GameButton>("lock")
                        .GetComponent<Image>().sprite = map.Require<Image>("artifactDetailSkillActive").sprite;
                // 无模拟传输时禁止任何网络请求。
                api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"),
                    _ => sale == null ? throw new InvalidOperationException("Network is forbidden in this offline Canvas fixture.") :
                        Task.FromResult("offline"), scope.Token);
                if (sale != null)
                {
                    hero.instanceId = snapshot.items[0].equippedHeroId = Guid.NewGuid().ToString("N");
                    snapshot.items[0].instanceId = "00000000000000000000000000000001";
                    snapshot.items[1].instanceId = "00000000000000000000000000000002";
                    sale.Reply = JsonUtility.ToJson(new EquipmentInventorySnapshot { capacity = 500, used = 1,
                        version = 2, items = new[] { snapshot.items[0] }, materials = new EquipmentEnhancementBalances { gold = 25525 } });
                    if (batch)
                    {
                        var extra = Item(0, "00000000000000000000000000000003");
                        extra.grade = "good";
                        extra.saleGold = 125;
                        extra.salePowder = 2;
                        extra.salePowderKind = "ma_est1e";
                        var locked = Item(0, "00000000000000000000000000000004");
                        locked.locked = true;
                        locked.saleGold = locked.salePowder = 1;
                        locked.salePowderKind = "ma_est1e";
                        snapshot.items = snapshot.items.Concat(new[] { extra, locked }).ToArray();
                        snapshot.used = 4;
                        sale.Reply = JsonUtility.ToJson(new EquipmentInventorySnapshot { capacity = 500, used = 2,
                            version = 2, items = new[] { snapshot.items[0], locked }, materials = new EquipmentEnhancementBalances { gold = 25650 } });
                    }
                    api.InventoryChanged += incoming => snapshot = incoming;
                    var http = typeof(EquipmentInventoryApi).GetField("http", Hidden);
                    ((HttpClient)http.GetValue(api)).Dispose();
                    http.SetValue(api, new HttpClient(sale));
                }
                var homeArt = AssetDatabase.LoadAssetAtPath<HomeHeroArt>(Home + "Configs/HomeHeroArt.asset");
                var heroArt = homeArt.heroes.First(row => row.id == "c1001");
                var type = typeof(HeroInventoryBinder).Assembly.GetType("AstralOath.Client.Home.EquipmentInventoryBinder");
                binder = Activator.CreateInstance(type, Hidden, null, new object[] { map, new Labels(), api,
                    (Func<CancellationToken, Task<EquipmentInventorySnapshot>>)(_ => Task.FromResult(snapshot)),
                    (Func<HeroInventoryItem[]>)(() => new[] { hero }), (Func<HeroInventoryItem>)(() => hero),
                    (Func<string, string>)(id => id == "donor" ? homeArt.heroes.First(row => row.id == "c1005").name : heroArt.name),
                    (Func<HeroInventoryItem, BattleStats>)(_ => new BattleStats(100, 1000, 100, 100)),
                    (Func<string, (int attack, int health)>)(_ => (0, 0)), (Action<Image,string>)((image,id)=>{image.sprite=id==null?null:global::AstralOath.Editor.TestCharacterArt.Thumb(heroArt.id);image.enabled=image.sprite;}), (Action)(() => { }),
                    homeArt.star, homeArt.awakenedStar }, null);
                if (sale != null)
                    type.GetProperty("ShowNotice", Hidden).SetValue(binder, (Action<string>)(message => sale.SuccessMessage = message));
                Call(binder, "Bind", scope);
                ((Task)Call(binder, "LoadAsync", snapshot, scope.Token)).GetAwaiter().GetResult();
                Call(binder, "Show", true, "boots");
            }
            internal void Compare()
            {
                Single.Require<GameButton>("change").onClick.Invoke();
                var row = Single.Require<ScrollRect>("candidates").content.GetComponentsInChildren<BindingMap>(true)
                    .First(map => map.gameObject.name == global::AstralOath.Client.Core.NodeLabel.Format("followup-candidate"));
                row.Require<GameButton>("select").onClick.Invoke();
            }
            internal void Worn() => Call(binder, "Show", true, "boots");
            internal void Bag() => Call(binder, "Show", false, null);
            public void Dispose() { scope.Dispose(); api.Dispose(); Object.Destroy(Root); }
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator WornEquipmentTransferUsesTheCommonConfirmation()
        {
            using var capture = new Capture();
            using var inventory = new Inventory(capture, transfer:true);
            var gear = inventory.Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var dialog = gear.Require<GameObject>("dialog");
            yield return Visible(inventory.Single.Require<GameObject>("popup"));
            inventory.Compare();
            inventory.Single.Require<GameButton>("equip").onClick.Invoke();
            yield return Visible(dialog);
            capture.Frame("equipment-transfer");
            Assert.That(gear.Require<GameObject>("ordinaryQuote").activeInHierarchy,Is.False);
            var prompt = dialog.GetComponentInChildren<BannerTextLayout>().GetComponent<BindingMap>();
            Assert.That(prompt.Require<GameText>("title").text,Does.Contain("拉斯"));
            Assert.That(prompt.Require<GameText>("body").text,Does.Contain("原佩戴者").And.Contain("梅赛德丝").And.Contain("→"));
            Assert.That(prompt.Require<GameButton>("confirm").IsInteractable(),Is.True);
            prompt.Require<GameButton>("cancel").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(dialog.activeSelf,Is.False);
            Assert.That(inventory.Single.Require<GameButton>("equip").IsInteractable(),Is.True);
        }

        /// <summary>验证选框贴合卡片、穿戴保护、售卖报价与取消。参数无，返回 IEnumerator 让 Unity 逐帧等待界面切换。</summary>
        [UnityTest, Timeout(30000)]
        public IEnumerator BagSelectionAndSaleQuote()
        {
            using var capture = new Capture();
            var receipt = new SaleReceipt();
            using var inventory = new Inventory(capture, sale: receipt);
            inventory.Bag();
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", Hidden).Invoke(view, new object[] { inventory.Root });
            view.Validate();
            Canvas.ForceUpdateCanvases();
            Call(view, "LayoutBagPage");
            var gear = inventory.Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var bag = gear.Require<BindingMap>("bagPane");
            yield return Visible(bag.gameObject);
            var rows = bag.Require<ScrollRect>("items").content.GetComponentsInChildren<BindingMap>();
            var current = rows.First(row => row.name == global::AstralOath.Client.Core.NodeLabel.Format("00000000000000000000000000000001"));
            current.Require<GameButton>("select").onClick.Invoke();
            var sell = bag.Require<GameButton>("delete");
            Assert.That(sell.IsInteractable(), Is.False);
            var candidate = rows.First(row => row.name == global::AstralOath.Client.Core.NodeLabel.Format("00000000000000000000000000000002"));
            candidate.Require<GameButton>("select").onClick.Invoke();
            yield return null;
            capture.Frame("equipment-bag");
            foreach (var width in new[] { 1400, 2348, 1920 })
            {
                capture.Resize(width);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Call(view, "LayoutBagPage");
                yield return null;
                if (width != 1920) capture.Frame("equipment-bag-" + width);
            }
            var outline = candidate.Require<Image>("highlight");
            Assert.That(outline.enabled, Is.True);
            Assert.That(sell.gameObject.activeInHierarchy, Is.True);
            Assert.That(((RectTransform)sell.transform).rect.width, Is.GreaterThan(0));
            Assert.That(bag.Require<GameText>("set").richText, Is.True);
            Assert.That(outline.rectTransform.localScale, Is.EqualTo(Vector3.one));
            Assert.That(bag.Require<GameText>("wearer").gameObject.activeInHierarchy, Is.False);
            Assert.That(sell.IsInteractable(), Is.True);
            sell.onClick.Invoke();
            var dialog = gear.Require<GameObject>("dialog");
            yield return Visible(dialog);
            capture.Frame("equipment-sale");
            var prompt = dialog.GetComponentInChildren<BannerTextLayout>().GetComponent<BindingMap>();
            Assert.That(prompt.Require<GameText>("title").text, Is.EqualTo("出售"));
            Assert.That(prompt.Require<GameText>("body").text, Does.Contain("1件道具"));
            var values = prompt.GetComponentsInChildren<GameText>().Select(label => label.text).ToArray();
            Assert.That(values, Does.Contain("25,525").And.Contain("396"));
            prompt.Require<GameButton>("cancel").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(dialog.activeSelf, Is.False);
            Assert.That(sell.IsInteractable(), Is.True);
            Assert.That(receipt.Calls, Is.Zero);
            Assert.That(receipt.SuccessMessage, Is.Null);
            sell.onClick.Invoke();
            yield return Visible(dialog);
            prompt.Require<GameButton>("confirm").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.55f);
            Assert.That(receipt.Calls, Is.EqualTo(1));
            Assert.That(receipt.Route, Is.EqualTo("POST /api/inventory/equipment/actions"));
            Assert.That(receipt.Body, Does.Contain("\"sell\"").And.Contain("00000000000000000000000000000002").And.Not.Contain("25525"));
            Assert.That(dialog.activeSelf, Is.False);
            Assert.That(bag.Require<GameText>("capacity").text, Is.EqualTo("1/500"));
            Assert.That(sell.IsInteractable(), Is.False);
            Assert.That(receipt.SuccessMessage, Does.Contain("25,525"));
            capture.Frame("equipment-sold");
        }

        // 无参数，返回 IEnumerator。等待真实背包重排和离线售卖回执，核对套装行显示及选择、取消、库存更新、成交和末页收缩时的滚动位置。
        [UnityTest, Timeout(30000)]
        public IEnumerator BagSaleKeepsScrollAndClampsShorterInventory()
        {
            using var capture = new Capture();
            var receipt = new SaleReceipt();
            using var inventory = new Inventory(capture, sale: receipt);
            inventory.Bag();
            var binder = Field(inventory, "binder");
            var gear = inventory.Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var bag = gear.Require<BindingMap>("bagPane");
            var scroll = bag.Require<ScrollRect>("items");
            yield return Visible(bag.gameObject);
            var items = Enumerable.Range(1, 80).Select(index => Item(0, index.ToString("D32", CultureInfo.InvariantCulture))).ToArray();
            foreach (var item in items)
            {
                item.saleGold = 125;
                item.salePowder = 2;
                item.salePowderKind = "ma_est1e";
            }
            // version（int）是模拟库存版本，rows（EquipmentInventoryItem[]）为剩余装备。返回 EquipmentInventorySnapshot，供推送和成交回执共用。
            EquipmentInventorySnapshot Stock(int version, EquipmentInventoryItem[] rows) => new EquipmentInventorySnapshot
            {
                capacity = 500, used = rows.Length, version = version, items = rows, materials = new EquipmentEnhancementBalances()
            };
            Call(binder, "OnRemoteInventory", Stock(2, items));
            yield return null;
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = .5f;
            yield return null;
            float offset = scroll.content.anchoredPosition.y;
            Assert.That(offset, Is.GreaterThan(200f), "测试库存必须足以滚动。");
            bag.Require<GameButton>("review").onClick.Invoke();
            yield return null;
            var tools = bag.transform.Find(NodeLabel.Format("BagSaleTools")).GetComponent<BindingMap>();
            var candidates = scroll.content.GetComponentsInChildren<BindingMap>()
                .Where(row => row.transform.parent == scroll.content && scroll.viewport.rect.Contains(
                    (Vector2)scroll.viewport.InverseTransformPoint(row.transform.position))).Take(2).ToArray();
            Assert.That(candidates.Length, Is.EqualTo(2));
            var first = candidates[0].Require<GameButton>("select");
            first.onClick.Invoke();
            yield return null;
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(offset).Within(1f));
            first.onClick.Invoke();
            yield return null;
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(offset).Within(1f));
            first.onClick.Invoke();
            candidates[1].Require<GameButton>("select").onClick.Invoke();
            var sold = candidates.Select(row => row.name).ToArray();
            var remaining = items.Where(item => !sold.Contains(NodeLabel.Format(item.instanceId))).ToArray();
            Assert.That(remaining.Length, Is.EqualTo(78));
            capture.Frame("equipment-sale-scrolled");
            var set = bag.Require<GameText>("set");
            set.ForceMeshUpdate();
            Assert.That(set.GetParsedText(), Is.EqualTo("暴击套装 (0/2)"), "整理首次渲染不能显示富文本标签。");
            Call(binder, "OnRemoteInventory", Stock(3, items));
            yield return null;
            float afterUpdate = scroll.content.anchoredPosition.y;
            Assert.That(tools.Require<GameText>("count").text, Is.EqualTo("[ 2 ]"));
            // 独立检查回执，即使库存推送已经丢失位置也能复现售卖回顶。
            scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, offset);
            receipt.Reply = JsonUtility.ToJson(Stock(4, remaining));
            tools.Require<GameButton>("sell").onClick.Invoke();
            var dialog = gear.Require<GameObject>("dialog");
            yield return Visible(dialog);
            dialog.GetComponentInChildren<BannerTextLayout>().GetComponent<BindingMap>().Require<GameButton>("confirm").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.55f);
            Assert.That(receipt.Calls, Is.EqualTo(1));
            Assert.That(bag.Require<GameText>("capacity").text, Is.EqualTo("78/500"));
            capture.Frame("equipment-sale-receipt");
            set.ForceMeshUpdate();
            Assert.That(set.GetParsedText(), Is.EqualTo("暴击套装 (0/2)"), "出售后仍应显示套装名及实际件数。");
            float afterSale = scroll.content.anchoredPosition.y;
            scroll.verticalNormalizedPosition = 0f;
            yield return null;
            Call(binder, "OnRemoteInventory", Stock(5, remaining.Take(45).ToArray()));
            yield return null;
            Canvas.ForceUpdateCanvases();
            float lastPage = scroll.content.rect.height - scroll.viewport.rect.height;
            Assert.That(lastPage, Is.GreaterThan(0f));
            Assert.That(new[] { afterUpdate, afterSale, scroll.content.anchoredPosition.y },
                Is.EqualTo(new[] { offset, offset, lastPage }).Within(1f), "刷新与售卖应保留原位置，超过末行时只收回到新末页。");
        }

        /// <summary>无参数，返回 IEnumerator。用真实装备背包工具条核对等级和分数边界、原有条件、受保护装备及无效区间。</summary>
        [UnityTest, Timeout(30000)]
        public IEnumerator BagSaleRulesFilterLevelAndScoreInclusively()
        {
            using var capture = new Capture(Environment.GetEnvironmentVariable("ASTRAL_BAG_RULE_CAPTURE"));
            var receipt = new SaleReceipt();
            using var inventory = new Inventory(capture, sale: receipt);
            inventory.Bag();
            var binder = Field(inventory, "binder");
            var bag = inventory.Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser").Require<BindingMap>("bagPane");
            yield return Visible(bag.gameObject);
            var items = Enumerable.Range(1, 10).Select(index =>
            {
                var item = Item(index == 7 ? 1 : 0, index.ToString("D32", CultureInfo.InvariantCulture));
                item.itemLevel = 78;
                item.grade = "good";
                item.saleGold = 125;
                item.salePowder = 2;
                item.salePowderKind = "ma_est1e";
                return item;
            }).ToArray();
            items[0].itemLevel = 70;
            items[1].itemLevel = 85;
            items[2].itemLevel = 69;
            items[3].itemLevel = 86;
            items[4].substats[2].value += 100;
            items[5].grade = "heroic";
            items[6].mainStat.value = items[0].mainStat.value;
            items[7].locked = true;
            items[8].equippedHeroId = "donor";
            items[9].saleGold = 0;
            int score = EquipmentScoreCalculator.Calculate(items[0].ToPiece());
            Assert.That(EquipmentScoreCalculator.Calculate(items[4].ToPiece()), Is.EqualTo(score + 1));
            Call(binder, "OnRemoteInventory", new EquipmentInventorySnapshot
            {
                capacity = 500, used = items.Length, version = 2, items = items, materials = new EquipmentEnhancementBalances()
            });
            yield return null;
            bag.Require<GameButton>("review").onClick.Invoke();
            yield return null;
            var tools = bag.transform.Find(NodeLabel.Format("BagSaleTools")).GetComponent<BindingMap>();
            // key（string）是实际整理控件的绑定键。返回 void，检查可用后触发其点击事件。
            void Click(string key)
            {
                var button = tools.Require<GameButton>(key);
                Assert.That(button.isActiveAndEnabled && button.IsInteractable(), Is.True, key);
                button.onClick.Invoke();
            }
            Click("settings");
            yield return null;
            var rules = tools.Require<RectTransform>("rules");
            capture.Frame("empty");
            // key（string）为条件栏子节点名。返回可见且可编辑的 TMP_InputField。
            TMPro.TMP_InputField Input(string key)
            {
                var field = rules.Find(key)?.GetComponent<TMPro.TMP_InputField>();
                Assert.That(field && field.isActiveAndEnabled && field.IsInteractable(), Is.True, key);
                return field;
            }
            var min = Input("LevelMin");
            var max = Input("LevelMax");
            var limit = Input("ScoreMax");
            Assert.That(new[] { min.text, max.text, limit.text }, Is.All.Empty);
            min.text = "70";
            max.text = "85";
            limit.text = score.ToString(CultureInfo.InvariantCulture);
            Click("dismiss");
            Click("settings");
            yield return null;
            Assert.That(new[] { min.text, max.text, limit.text }, Is.EqualTo(new[] { "70", "85", score.ToString(CultureInfo.InvariantCulture) }));
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", Hidden).Invoke(view, new object[] { inventory.Root });
            view.Validate();
            var corners = new Vector3[4];
            var screen = (RectTransform)capture.Root.transform;
            foreach (int width in new[] { 1400, 2348, 1920 })
            {
                capture.Resize(width);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Call(view, "LayoutBagPage");
                yield return null;
                capture.Frame(width == 1920 ? "rules" : "rules-" + width);
                rules.GetWorldCorners(corners);
                Assert.That(corners.All(point => screen.rect.Contains(screen.InverseTransformPoint(point))), Is.True, "条件框超出屏幕 " + width);
                foreach (var input in new[] { min, max, limit })
                {
                    ((RectTransform)input.transform).GetWorldCorners(corners);
                    Assert.That(corners.All(point => rules.rect.Contains(rules.InverseTransformPoint(point))), Is.True, input.name + " 超出条件框 " + width);
                }
            }
            Click("dismiss");
            Click("auto");
            yield return null;
            var chosen = (List<string>)Field(binder, "bagChoices");
            Assert.That(chosen, Is.EquivalentTo(items.Take(2).Select(item => item.instanceId)));
            Assert.That(tools.Require<GameText>("count").text, Is.EqualTo("[ 2 ]"));
            capture.Frame("selected");
            Click("settings");
            limit.text = "";
            Click("dismiss");
            Click("auto");
            Assert.That(chosen, Is.EquivalentTo(new[] { items[0].instanceId, items[1].instanceId, items[4].instanceId }));
            Click("settings");
            max.text = "";
            Click("dismiss");
            Click("auto");
            Assert.That(chosen, Is.EquivalentTo(new[] { items[0].instanceId, items[1].instanceId, items[3].instanceId, items[4].instanceId }));
            Click("settings");
            min.text = "";
            max.text = "85";
            Click("dismiss");
            Click("auto");
            Assert.That(chosen, Is.EquivalentTo(new[] { items[0].instanceId, items[1].instanceId, items[2].instanceId, items[4].instanceId }));
            Click("settings");
            max.text = "";
            Click("dismiss");
            Click("auto");
            Assert.That(chosen, Is.EquivalentTo(items.Take(5).Select(item => item.instanceId)));
            Click("reset");
            Click("settings");
            limit.text = "0";
            Click("dismiss");
            Click("auto");
            Assert.That(chosen, Is.Empty, "分数上限 0 不能等同于不限");
            Click("settings");
            limit.text = "";
            min.text = "85";
            max.text = "70";
            Click("dismiss");
            Click("auto");
            Assert.That(rules.gameObject.activeInHierarchy, Is.True);
            yield return null;
            capture.Frame("invalid");
            Assert.That(rules.Find("LevelTitle").GetComponent<GameText>().text, Is.EqualTo("最低等级不能高于最高等级"));
            Assert.That(chosen, Is.Empty);
            Assert.That(tools.Require<GameButton>("sell").IsInteractable(), Is.False);
            Assert.That(receipt.Calls, Is.Zero);
        }

        /// <summary>无参数。验证受保护装备不可加入、默认自动选择、同部位多选以及成交后退出整理。返回 IEnumerator 等待真实界面和模拟 HTTP 回执。</summary>
        [UnityTest, Timeout(30000)]
        public IEnumerator BagCommitsSameSlotSelectionOnce()
        {
            using var capture = new Capture();
            var receipt = new SaleReceipt();
            using var inventory = new Inventory(capture, sale: receipt, batch: true);
            inventory.Bag();
            var gear = inventory.Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var bag = gear.Require<BindingMap>("bagPane");
            yield return Visible(bag.gameObject);
            var content = bag.Require<ScrollRect>("items").content;
            var manage = bag.Require<GameButton>("review");
            manage.onClick.Invoke();
            yield return null;
            var tools = bag.transform.Find(NodeLabel.Format("BagSaleTools")).GetComponent<BindingMap>();
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", Hidden).Invoke(view, new object[] { inventory.Root });
            view.Validate();
            foreach (int width in new[] { 1400, 2348, 1920 })
            {
                capture.Resize(width);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Call(view, "LayoutBagPage");
                yield return null;
                capture.Frame("equipment-organizing-" + width);
                var corners = new Vector3[4];
                ((RectTransform)tools.Require<GameButton>("reset").transform).GetWorldCorners(corners);
                float right = corners[2].x;
                ((RectTransform)bag.Require<GameButton>("sort").transform).GetWorldCorners(corners);
                Assert.That(right, Is.LessThan(corners[0].x), "重置按钮不能覆盖排序入口");
            }
            var available = content.GetComponentsInChildren<BindingMap>().Where(row => row.transform.parent == content).ToArray();
            Assert.That(available.Length, Is.EqualTo(2));
            tools.Require<GameButton>("settings").onClick.Invoke();
            yield return null;
            capture.Frame("equipment-criteria");
            tools.Require<GameButton>("dismiss").onClick.Invoke();
            tools.Require<GameButton>("auto").onClick.Invoke();
            Assert.That(tools.Require<GameText>("count").text, Is.EqualTo("[ 1 ]"));
            available.First(row => row.name == NodeLabel.Format("00000000000000000000000000000002"))
                .Require<GameButton>("select").onClick.Invoke();
            Assert.That(tools.Require<GameText>("count").text, Is.EqualTo("[ 2 ]"));
            bag.Require<GameButton>("sort").onClick.Invoke();
            yield return null;
            tools.Require<GameButton>("sell").onClick.Invoke();
            var dialog = gear.Require<GameObject>("dialog");
            yield return Visible(dialog);
            var prompt = dialog.GetComponentInChildren<BannerTextLayout>().GetComponent<BindingMap>();
            Assert.That(prompt.GetComponentsInChildren<GameText>().Select(text => text.text), Does.Contain("25,650").And.Contain("398"));
            prompt.Require<GameButton>("confirm").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.55f);
            Assert.That(receipt.Calls, Is.EqualTo(1));
            Assert.That(receipt.Body, Does.Contain("\"sellBatch\"").And.Contain("00000000000000000000000000000002")
                .And.Contain("00000000000000000000000000000003").And.Not.Contain("00000000000000000000000000000004").And.Not.Contain("25650"));
            Assert.That(receipt.SuccessMessage, Does.Contain("25,650"));
            Assert.That(tools.gameObject.activeSelf, Is.False);
            Assert.That(manage.GetComponent<BindingMap>().Require<GameText>("label").text, Is.EqualTo("管理"));
            Assert.That(bag.Require<GameText>("capacity").text, Is.EqualTo("2/500"));
            Assert.That(dialog.activeSelf, Is.False);
        }

        /// <summary>无参数，返回 IEnumerator。暂停锁定回执，核对背包即时反馈、切换、连续锁不同物品和增量合并。</summary>
        [UnityTest, Timeout(30000)]
        public IEnumerator EquipmentLockPreviewsBeforeAcknowledgement()
        {
            using var capture = new Capture();
            var gate = new TaskCompletionSource<bool>();
            var sent = new List<string>();
            bool requestedDelta = false;
            var receipt = new SaleReceipt();
            receipt.Respond = async request =>
            {
                requestedDelta = request.Headers.Contains("X-Equipment-Lock-Delta");
                var change = JsonUtility.FromJson<LockChange>(receipt.Body);
                sent.Add(change.instanceId);
                await gate.Task;
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(
                    "{\"lockAction\":\"" + change.action + "\",\"requestId\":\"" + change.requestId +
                    "\",\"instanceId\":\"" + change.instanceId + "\",\"baseVersion\":" + change.expectedVersion +
                    ",\"version\":" + (change.expectedVersion + 1) + "}") };
            };
            using var inventory = new Inventory(capture, sale: receipt, batch: true);
            inventory.Bag();
            var binder = Field(inventory, "binder");
            var root = inventory.Root.GetComponent<BindingMap>();
            var gear = root.Require<BindingMap>("gearBrowser");
            var bag = gear.Require<BindingMap>("bagPane");
            yield return Visible(bag.gameObject);
            var original = (EquipmentInventorySnapshot)Field(binder, "snapshot");
            var items = bag.Require<ScrollRect>("items").content;
            var target = items.Find(NodeLabel.Format(original.items[1].instanceId));
            var other = items.Find(NodeLabel.Format(original.items[2].instanceId));
            var button = bag.Require<GameButton>("lock");
            var icon = button.transform.Find("Icon").GetComponent<Image>();
            target.GetComponent<BindingMap>().Require<GameButton>("select").onClick.Invoke();
            Assert.That(bag.Require<GameButton>("delete").IsInteractable(), Is.True);
            button.onClick.Invoke();
            try
            {
                Assert.That(icon.color, Is.EqualTo(Color.black), "点击时就应显示闭锁");
                Assert.That(target.Find("Protection").gameObject.activeSelf, Is.True);
                Assert.That(original.items[1].locked, Is.False, "不能提前改写共享背包");
                Assert.That(bag.Require<GameButton>("delete").IsInteractable(), Is.False);
                bag.Require<GameButton>("delete").onClick.Invoke();
                Assert.That(gear.Require<GameObject>("dialog").activeSelf, Is.False);
                button.onClick.Invoke();
                Assert.That(receipt.Calls, Is.EqualTo(1));
                Assert.That(requestedDelta, Is.True);
                yield return null;
                capture.Frame("lock-pending");
                other.GetComponent<BindingMap>().Require<GameButton>("select").onClick.Invoke();
                Assert.That(icon.color, Is.EqualTo(Color.white), "等待中仍可查看别的装备");
                Assert.That(button.IsInteractable(), Is.True);
                button.onClick.Invoke();
                Assert.That(other.Find("Protection").gameObject.activeSelf, Is.True);
                Assert.That(receipt.Calls, Is.EqualTo(1), "第二件需要等待前一次库存版本");
                Call(binder, "Hide");
                inventory.Bag();
                yield return null;
                Assert.That(bag.gameObject.activeInHierarchy, Is.True);
                var reopened = items.Find(NodeLabel.Format(original.items[1].instanceId));
                Assert.That(reopened.Find("Protection").gameObject.activeSelf, Is.True);
            }
            finally { gate.TrySetResult(true); }
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(sent, Is.EqualTo(new[] { original.items[1].instanceId, original.items[2].instanceId }));
            var fresh = (EquipmentInventorySnapshot)Field(binder, "snapshot");
            Assert.That(fresh.version, Is.EqualTo(3));
            Assert.That(fresh.items[0], Is.SameAs(original.items[0]));
            Assert.That(fresh.items[1].locked && fresh.items[2].locked, Is.True);
            Assert.That(original.items[1].locked || original.items[2].locked, Is.False);
            Assert.That(button.IsInteractable() && bag.Require<GameButton>("review").IsInteractable(), Is.True);
        }

        [Serializable] private sealed class LockChange
        {
            public string action, instanceId, requestId;
            public long expectedVersion;
        }

        /// <summary>无参数，返回 IEnumerator。锁定遇到版本冲突只查一次库存，读取期间禁止出售，随后采用服务端锁定状态。</summary>
        [UnityTest, Timeout(30000)]
        public IEnumerator EquipmentLockConflictReadsOnceAndBlocksSaleUntilVerified()
        {
            using var capture = new Capture();
            var read = new TaskCompletionSource<HttpResponseMessage>();
            var routes = new List<string>();
            var receipt = new SaleReceipt();
            receipt.Respond = request =>
            {
                routes.Add(receipt.Route);
                if (request.Method == HttpMethod.Get) return read.Task;
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Conflict)
                    { Content = new StringContent("{}") });
            };
            using var inventory = new Inventory(capture, sale: receipt);
            inventory.Bag();
            var binder = Field(inventory, "binder");
            var gear = inventory.Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var bag = gear.Require<BindingMap>("bagPane");
            yield return Visible(bag.gameObject);
            var original = (EquipmentInventorySnapshot)Field(binder, "snapshot");
            var server = JsonUtility.FromJson<EquipmentInventorySnapshot>(JsonUtility.ToJson(original));
            server.version += 2;
            var target = bag.Require<ScrollRect>("items").content.Find(NodeLabel.Format(original.items[1].instanceId));
            target.GetComponent<BindingMap>().Require<GameButton>("select").onClick.Invoke();
            var button = bag.Require<GameButton>("lock");
            var icon = button.transform.Find("Icon").GetComponent<Image>();
            var delete = bag.Require<GameButton>("delete");
            Assert.That(delete.IsInteractable(), Is.True);
            var expected = new[] { "POST /api/inventory/equipment/actions", "GET /api/inventory/equipment" };
            button.onClick.Invoke();
            try
            {
                float deadline = Time.realtimeSinceStartup + 3;
                while (routes.Count < 2 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(routes, Is.EqualTo(expected));
                Assert.That(icon.color, Is.EqualTo(Color.black));
                Assert.That(original.items[1].locked, Is.False);
                Assert.That(button.IsInteractable() || delete.IsInteractable(), Is.False);
                delete.onClick.Invoke();
                button.onClick.Invoke();
                Assert.That(gear.Require<GameObject>("dialog").activeSelf, Is.False);
                Assert.That(routes, Is.EqualTo(expected));
            }
            finally
            {
                read.TrySetResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                    { Content = new StringContent(JsonUtility.ToJson(server)) });
            }
            float until = Time.realtimeSinceStartup + 3;
            while (!button.IsInteractable() && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(routes, Is.EqualTo(expected), "冲突后不得重发锁定请求或重复读取库存");
            var fresh = (EquipmentInventorySnapshot)Field(binder, "snapshot");
            Assert.That(fresh.version, Is.EqualTo(server.version));
            Assert.That(fresh.items[1].locked, Is.False);
            Assert.That(icon.color, Is.EqualTo(Color.white));
            Assert.That(button.IsInteractable() && delete.IsInteractable(), Is.True);
        }

        /// <summary>无参数，返回 IEnumerator。已穿装备解锁被明确拒绝时恢复锁标，旧服务返回全量也可正常解锁。</summary>
        [UnityTest, Timeout(30000)]
        public IEnumerator EquipmentLockRevertsOnRejectionAndSupportsFullReceipts()
        {
            using var capture = new Capture();
            var delay = new TaskCompletionSource<HttpResponseMessage>();
            var receipt = new SaleReceipt { Respond = _ => delay.Task };
            using var inventory = new Inventory(capture, sale: receipt, wornLocked: true);
            var binder = Field(inventory, "binder");
            var popup = inventory.Single.Require<BindingMap>("popupItem");
            yield return Visible(inventory.Single.Require<GameObject>("popup"));
            var button = popup.Require<GameButton>("lock");
            var icon = button.transform.Find("Icon").GetComponent<Image>();
            button.onClick.Invoke();
            try
            {
                Assert.That(icon.color, Is.EqualTo(Color.white));
                Assert.That(button.IsInteractable(), Is.False);
            }
            finally { delay.TrySetResult(new HttpResponseMessage(System.Net.HttpStatusCode.BadRequest) { Content = new StringContent("{}") }); }
            yield return new WaitForSecondsRealtime(.2f);
            Assert.That(receipt.Calls, Is.EqualTo(1), "明确拒绝不再请求全量");
            Assert.That(icon.color, Is.EqualTo(Color.black));
            Assert.That(button.IsInteractable(), Is.True);
            var legacy = JsonUtility.FromJson<EquipmentInventorySnapshot>(JsonUtility.ToJson(Field(binder, "snapshot")));
            legacy.items[0].locked = false;
            legacy.version++;
            receipt.Respond = null;
            receipt.Reply = JsonUtility.ToJson(legacy);
            button.onClick.Invoke();
            yield return null;
            Assert.That(receipt.Calls, Is.EqualTo(2));
            Assert.That(((EquipmentInventorySnapshot)Field(binder, "snapshot")).items[0].locked, Is.False);
            Assert.That(icon.color, Is.EqualTo(Color.white));
        }

        // 无参数，返回 IEnumerator。依次验证已锁装备、背包重排与未锁装备，确认锁与按钮底色始终可区分。
        [UnityTest, Timeout(30000)]
        public IEnumerator LockedEquipmentGlyphContrastsAfterLayoutAndSelection()
        {
            using var capture = new Capture();
            using var inventory = new Inventory(capture, wornLocked:true);
            var root = inventory.Root.GetComponent<BindingMap>();
            var popup = inventory.Single.Require<BindingMap>("popupItem");
            yield return Visible(inventory.Single.Require<GameObject>("popup"));
            void Check(BindingMap pane, bool locked, string frame)
            {
                capture.Frame(frame);
                var control = pane.Require<GameButton>("lock");
                var glyph = control.transform.Find("Icon").GetComponent<Image>();
                Assert.That(control.IsInteractable(), Is.True);
                Assert.That(glyph.isActiveAndEnabled, Is.True);
                Assert.That(glyph.sprite, Is.SameAs(root.Require<Image>(locked ? "artifactLockOn" : "artifactLockOff").sprite));
                Assert.That(glyph.color, Is.EqualTo(locked ? Color.black : Color.white), frame);
            }
            Check(popup, true, "lock-worn");
            inventory.Bag();
            var bag = root.Require<BindingMap>("gearBrowser").Require<BindingMap>("bagPane");
            yield return Visible(bag.gameObject);
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", Hidden).Invoke(view, new object[] { inventory.Root });
            view.Validate();
            var rows = bag.Require<ScrollRect>("items").content.GetComponentsInChildren<BindingMap>();
            void Select(string id) => rows.First(row => row.name == NodeLabel.Format(id)).Require<GameButton>("select").onClick.Invoke();
            Select("followup-current");
            Canvas.ForceUpdateCanvases();
            Call(view, "LayoutBagPage");
            Check(bag, true, "lock-bag");
            Select("followup-candidate");
            Check(bag, false, "unlock-bag");
            inventory.Worn();
            yield return Visible(inventory.Single.Require<GameObject>("popup"));
            Check(popup, true, "lock-reopened");
        }

        // 背包停在锁定装备时再次绑定同一页面，未锁装备应恢复开锁白字与深色按钮。
        [UnityTest, Timeout(30000)]
        public IEnumerator UnlockedEquipmentRestoresDarkPlateOnReboundInventory()
        {
            using var capture = new Capture();
            using var inventory = new Inventory(capture, reused:true);
            var popup = inventory.Single.Require<BindingMap>("popupItem");
            yield return Visible(inventory.Single.Require<GameObject>("popup"));
            capture.Frame("lock-rebound");
            var button = popup.Require<GameButton>("lock");
            Assert.That(button.GetComponent<Image>().sprite, Is.SameAs(popup.Require<GameButton>("share").GetComponent<Image>().sprite));
            Assert.That(button.transform.Find("Icon").GetComponent<Image>().color, Is.EqualTo(Color.white));
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator WornEquipmentLockIsInteractiveInPopupAndBag()
        {
            using var capture = new Capture();
            using var inventory = new Inventory(capture);
            var popup = inventory.Single.Require<BindingMap>("popupItem");
            yield return Visible(inventory.Single.Require<GameObject>("popup"));
            Assert.That(popup.Require<GameButton>("lock").IsInteractable(), Is.True);
            inventory.Bag();
            var bag = inventory.Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser").Require<BindingMap>("bagPane");
            yield return Visible(bag.gameObject);
            Assert.That(bag.Require<GameButton>("lock").IsInteractable(), Is.True);
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator AutomaticRegistrationOccludesBrightContentAcrossItsWholeBody()
        {
            using var capture = new Capture();
            using var page = new Enhancement(capture);
            page.Click("auto");
            var panel = (RectTransform)page.Map.Require<GameObject>("autoPopup").transform;
            // A bright test probe behind the actual production panel isolates its coverage.
            // This is an occlusion regression fixture, not a replacement panel or gameplay reference.
            var probe = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Automatic menu occlusion probe"), typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)probe.transform;
            rect.SetParent(panel.parent, false); rect.anchorMin = panel.anchorMin; rect.anchorMax = panel.anchorMax;
            rect.pivot = panel.pivot; rect.sizeDelta = panel.sizeDelta; rect.anchoredPosition = panel.anchoredPosition;
            rect.SetSiblingIndex(panel.GetSiblingIndex());
            probe.GetComponent<Image>().color = Color.magenta; probe.GetComponent<Image>().raycastTarget = false;
            yield return Visible(panel.gameObject);
            capture.Frame("followup-auto-occlusion-probe");
            // Stay inside the native gold trim and outside the stage button outlines.
            foreach (float x in new[] { .035f, .965f })
                foreach (float y in new[] { .22f, .45f, .72f })
                {
                    var pixel = capture.Pixel(panel, new Vector2(x, y));
                    Assert.That(Math.Max(pixel.r, Math.Max(pixel.g, pixel.b)), Is.LessThanOrEqualTo(10),
                        $"Opaque black menu body must hide underlying content at ({x},{y}); got RGB({pixel.r},{pixel.g},{pixel.b}).");
                }
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator AutomaticRegistrationSelectedStageRetainsTheOriginalGoldBrownFill()
        {
            using var capture = new Capture();
            using var page = new Enhancement(capture);
            page.Click("auto"); yield return Visible(page.Map.Require<GameObject>("autoPopup"));
            capture.Frame("followup-auto-selected-color");
            var selected = page.Map.Require<Image>("auto3Selected");
            Assert.That(selected.enabled, Is.True);
            var pixel = capture.Pixel(selected.rectTransform, new Vector2(.2f, .25f));
            // Original 74s crop flat selected pixels are RGB112,80,38. Avoid text and corner antialiasing.
            Assert.That(pixel.r, Is.InRange(104, 124), "Selected fill was darkened by a second RGB linear conversion.");
            Assert.That(pixel.g, Is.InRange(72, 90));
            Assert.That(pixel.b, Is.InRange(28, 46));
        }

        [Test]
        public void FixtureEquipmentUsesAnExistingDescriptionKey()
        {
            string key = "home.gear.description." + Item(0).templateId;
            Assert.That(new Labels().Resolve(key), Does.Not.StartWith("home.gear.description."),
                "A missing fixture description must not render its raw key in the acceptance screenshots.");
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator ResultSweepBrightFlameMatchesTheOriginal1080Projection()
        {
            using var capture = new Capture();
            using var page = new Enhancement(capture);
            // Ensure the controlled source phase can be represented by the Binder's nonnegative start time.
            yield return new WaitForSecondsRealtime(.25f);
            page.Reveal(3); page.Reveal(6);
            page.Pose(1.1f); capture.Frame("followup-sweep-projection-baseline");
            // Bounds use bottom-left pixels in the actual 1920x1080 production Canvas.
            var region = new Rect(340, 490, 330, 140);
            var baseline = capture.Pixels(region);
            page.Pose(.205f);
            // Isolate the changed substat from the separate score sweep; do not redraw either control.
            page.Map.Require<RawImage>("scoreSweep").enabled = false;
            capture.Frame("followup-sweep-projection-0205");
            var active = capture.Pixels(region);
            int left = 330, right = -1, bottom = 140, top = -1;
            for (int y = 0; y < 140; y++)
                for (int x = 0; x < 330; x++)
                {
                    int index = y * 330 + x;
                    int energy = Math.Max(active[index].g - baseline[index].g, active[index].b - baseline[index].b);
                    if (energy < 50) continue;
                    left = Math.Min(left, x); right = Math.Max(right, x);
                    bottom = Math.Min(bottom, y); top = Math.Max(top, y);
                }
            // Original92.309/92.350s upper bright bounds normalize to216x93.6 /220.5x95.4.
            // Allow screenshot compression and gamma blending around glyphs; old projection was~62x27.
            Assert.That(right - left + 1, Is.InRange(190, 245), "Source flame is projected too small or too wide on the actual Canvas.");
            Assert.That(top - bottom + 1, Is.InRange(78, 110), "Keep the original flame height and uniform source proportions.");
            float centerX = region.x + (left + right + 1) * .5f;
            Assert.That(centerX, Is.InRange(505, 540), "Source root should sit slightly left of the current+delta text visual center.");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ProductionControlsResultsAndFixedDetailsRenderWithOfflineData()
        {
            using var capture = new Capture();
            using (var inventory = new Inventory(capture))
            {
                yield return Visible(inventory.Single.gameObject);
                inventory.Compare(); yield return null;
                foreach (var key in new[] { "currentEnhance", "candidateEnhance", "equip" })
                    Assert.That(inventory.Single.Require<GameButton>(key).gameObject.activeInHierarchy, Is.True);
                Assert.That(inventory.Single.Require<BindingMap>("current").Require<BindingMap>("card").Require<GameText>("enhancement").text, Is.EqualTo("+3"));
                Assert.That(inventory.Single.Require<BindingMap>("candidate").Require<BindingMap>("card").Require<GameText>("enhancement").text, Is.EqualTo("+15"));
                capture.Frame("followup-controls-plus3-plus15");
                inventory.Worn(); yield return Visible(inventory.Single.Require<GameObject>("popup"));
                var panel = (RectTransform)inventory.Single.Require<GameObject>("popup").transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Detail safe area/Equipment details"));
                Assert.That(panel.rect.size, Is.EqualTo(new Vector2(585, 900)));
                capture.Frame("followup-detail-wide");
                capture.Resize(1400); yield return null;
                Assert.That(panel.rect.size, Is.EqualTo(new Vector2(585, 900)));
                capture.Frame("followup-detail-narrow");
                inventory.Root.SetActive(false);
            }
            yield return null; capture.Resize(1920); yield return null;
            using (var page = new Enhancement(capture))
            {
                yield return Visible(page.Root);
                page.Click("auto"); page.Click("auto3"); yield return null;
                Assert.That(page.Map.Require<GameText>("cost").text, Is.EqualTo("22,400"));
                capture.Frame("followup-enhancement-green-cost");
                page.Click("auto"); page.Click("powderOnly"); yield return Visible(page.Map.Require<GameObject>("autoPopup"));
                Assert.That(page.Map.Require<Image>("powderOnlyCheck").enabled, Is.True);
                foreach (int stage in new[] { 3, 6, 9, 12, 15 })
                    Assert.That(page.Map.Require<GameButton>("auto" + stage).gameObject.activeInHierarchy, Is.True);
                capture.Frame("followup-auto-checked"); page.Click("auto");
                page.Reveal(3);
                Assert.That(page.Map.Require<GameText>("mainValue").text, Is.EqualTo("19%"));
                var samples = new List<SweepSample>();
                for (int frame = 0; frame <= 33; frame++)
                {
                    yield return null;
                    float elapsed = frame / 30f;
                    page.Pose(elapsed);
                    capture.Frame("followup-sweep/f" + frame.ToString("D3"), cropped: true);
                    var sweep = page.Map.Require<RawImage>("subSweep2");
                    int sourceFrame = Mathf.RoundToInt((1 - sweep.uvRect.y) * 4 - 1) * 8 + Mathf.RoundToInt(sweep.uvRect.x * 8);
                    samples.Add(new SweepSample { requestedSeconds = elapsed, sourceFrame = sweep.enabled ? sourceFrame : -1, visible = sweep.enabled });
                    if (frame == 0 || frame == 6 || frame == 18 || frame == 33)
                        capture.Frame("followup-result-" + Mathf.RoundToInt(elapsed * 1000).ToString("D4"));
                    if (frame == 6 || frame == 18) Assert.That(page.Map.Require<RawImage>("subSweep2").enabled, Is.True);
                }
                Assert.That(page.Map.Require<RawImage>("subSweep2").enabled, Is.False);
                Assert.That(page.Map.Require<RawImage>("scoreSweep").enabled, Is.False);
                page.Reveal(6); yield return null; page.Pose(.2f);
                Assert.That(page.Map.Require<GameText>("mainValue").text, Is.EqualTo("26%"));
                Assert.That(page.Map.Require<GameText>("subValue2").text, Does.Contain("(+5%)"));
                Assert.That(page.Map.Require<GameText>("score").text, Does.Contain("(+16)"));
                capture.Frame("followup-result-plus6");
                capture.Manifest(JsonUtility.ToJson(new Evidence { samples = samples.ToArray() }, true));
            }
            yield return null;
        }
    }
}
#endif
