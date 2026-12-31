#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class GmUsabilityTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => key == "gm.cardOwned" ? "持有{0}" : key.StartsWith("gm.res.") ? throw new KeyNotFoundException(key) : key;
        }
        sealed class Replies : HttpMessageHandler
        {
            internal int Writes, TowerStage = 1, TowerMaxStage = 100;
            internal Newtonsoft.Json.Linq.JObject LastAction;
            // 参数 request 为模拟请求，token 为取消令牌。返回只在内存中生成的 GM 快照响应任务。
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                if (request.Method == HttpMethod.Post)
                {
                    LastAction = Newtonsoft.Json.Linq.JObject.Parse(await request.Content.ReadAsStringAsync());
                    Writes++;
                }
                var resources = Enumerable.Range(0, 35).Select(index => new { key = "resource" + index, value = index, name = "资源" + index, icon = "gold", rarity = 1 }).Cast<object>()
                    .Concat(new[] { new { key = "ma_m8011", value = 0, name = "初始企鹅", icon = "icon_ma_m8011", rarity = 2 },
                        new { key = "ma_m8021", value = 0, name = "老练企鹅", icon = "icon_ma_m8021", rarity = 3 },
                        new { key = "ma_m8031", value = 0, name = "传说企鹅", icon = "icon_ma_m8031", rarity = 4 },
                        new { key = "reforge_crystal", value = 0, name = "星辉熔晶", icon = "reforge_crystal", rarity = 5 } });
                string json = JsonConvert.SerializeObject(new { playerId = "local-owner", realmId = "undying-memory", resources,
                    heroes = Enumerable.Range(0, 40).Select(index => "hero" + index), artifacts = new string[0], equipment = new string[0], towerStage = TowerStage, towerMaxStage = TowerMaxStage,
                    owned = new[] { new { kind = "hero", key = "hero20", count = 7 } } });
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
            }
        }
        sealed class Fixture : IDisposable
        {
            internal readonly GameObject Canvas, Root;
            internal readonly BindingMap Map;
            internal readonly BindingScope Owner = new BindingScope(CancellationToken.None);
            internal readonly WindowCoordinator Windows;
            internal readonly Replies Handler = new Replies();
            internal readonly DevelopmentGmWindowBinder Binder;
            readonly DevelopmentGmApi api;
            internal Fixture()
            {
                Canvas = new GameObject("GmUsability", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                ((RectTransform)Canvas.transform).sizeDelta = new Vector2(1920, 1080);
                // Keep the requested reference geometry independent of batchmode's 640x480 GameView.
                Canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                Root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/FoundationDemo/Res/Prefab/DevelopmentGmWindow.prefab"), Canvas.transform, false);
                Map = Root.GetComponent<BindingMap>();
                foreach (var button in Root.GetComponentsInChildren<GameButton>(true)) button.FeedbackSound = GameUiFeedback.Sound.Silent;
                var view = new DevelopmentGmWindow(); typeof(UIBaseView).GetMethod("Attach", Hidden).Invoke(view, new object[] { Root });
                Windows = new WindowCoordinator(Owner.Token);
                api = new DevelopmentGmApi(new Uri("http://127.0.0.1:1"), _ => Task.FromResult("local-test-token"));
                var field = typeof(DevelopmentGmApi).GetField("http", Hidden); ((HttpClient)field.GetValue(api)).Dispose(); field.SetValue(api, new HttpClient(Handler));
                Binder = new DevelopmentGmWindowBinder(view, Windows, api, new Labels(), (_, key) => key, () => { }, () => Task.CompletedTask);
                Binder.Install(Owner);
            }
            internal IEnumerator Open()
            {
                var page = Windows.ShowPageAsync(_ => Task.CompletedTask); while (!page.IsCompleted) yield return null; page.GetAwaiter().GetResult();
                Click("entry"); yield return Until(() => typeof(DevelopmentGmWindowBinder).GetField("snapshot", Hidden).GetValue(Binder) != null);
                UnityEngine.Canvas.ForceUpdateCanvases(); yield return null;
            }
            internal void Click(string key) => Map.Require<GameButton>(key).onClick.Invoke();
            internal GameButton[] Rows => Map.Require<ScrollRect>("items").content.GetComponentsInChildren<GameButton>().Where(button => button.gameObject.activeSelf).ToArray();
            public void Dispose() { Windows.Dispose(); Owner.Dispose(); api.Dispose(); Object.DestroyImmediate(Canvas); }
        }

        /// <summary>无参数，返回验证旧服和新服跳关上限、越界拦截与实际请求值的测试协程。</summary>
        [UnityTest]
        public IEnumerator TowerSkipAccepts200AndHonorsServerMaximum()
        {
            foreach (int maximum in new[] { 130, 200 })
            {
                using var fixture = new Fixture();
                fixture.Handler.TowerStage = 130;
                fixture.Handler.TowerMaxStage = maximum;
                yield return fixture.Open();
                fixture.Map.Require<TMPro.TMP_InputField>("filter").text = "towerStage";
                yield return null;
                fixture.Rows.Single().onClick.Invoke();
                var amount = fixture.Map.Require<TMPro.TMP_InputField>("amount");
                var increase = fixture.Map.Require<BindingMap>("amountControl").Require<GameButton>("increase");
                Assert.That(amount.text, Is.EqualTo("130"));
                Assert.That(increase.interactable, Is.EqualTo(maximum > 130));
                if (maximum > 130)
                {
                    increase.onClick.Invoke();
                    Assert.That(amount.text, Is.EqualTo("131"));
                }
                amount.text = (maximum + 1).ToString();
                fixture.Click("submit");
                yield return null;
                Assert.That(fixture.Handler.Writes, Is.Zero, "超过服务端关卡上限的请求不应发出");
                amount.text = (maximum - 1).ToString();
                increase.onClick.Invoke();
                Assert.That(amount.text, Is.EqualTo(maximum.ToString()));
                Assert.That(increase.interactable, Is.False);
                fixture.Click("submit");
                yield return Until(() => fixture.Handler.Writes == 1);
                var sent = fixture.Handler.LastAction;
                Assert.That((string)sent["action"], Is.EqualTo("towerSkip"));
                Assert.That((string)sent["key"], Is.EqualTo("stage"));
                Assert.That((int)sent["value"], Is.EqualTo(maximum));
            }
        }

        [UnityTest]
        public IEnumerator SearchingChinesePenguinFindsAllThreeZeroBalanceConfiguredItems()
        {
            using var fixture = new Fixture(); yield return fixture.Open();
            fixture.Map.Require<TMPro.TMP_InputField>("filter").text = "企鹅"; yield return null;
            Assert.That(fixture.Rows.Length, Is.EqualTo(3), "Configured zero-balance penguins must be searchable by their Chinese item names, not only raw ma_* IDs.");
            Assert.That(fixture.Rows.All(row => row.GetComponentInChildren<GameText>().text.Contains("企鹅")), Is.True);
        }

        /// <summary>无参数。返回协程，验证零库存重铸材料在 GM 里可按名称和编号查到，图标与邮件一致。</summary>
        [UnityTest]
        public IEnumerator GmFindsReforgeCrystalWithRegisteredIcon()
        {
            using var fixture = new Fixture();
            var rewards = Assets.LoadAssetAtPath<Home.RookieRewardArt>("Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
            var icon = rewards.Icon("reforge_crystal");
            Assert.That(icon, Is.Not.Null);
            typeof(DevelopmentGmWindowBinder).GetMethod("ConfigureRewardIcons", Hidden).Invoke(fixture.Binder, new object[] { rewards });
            yield return fixture.Open();
            foreach (var search in new[] { "星辉熔晶", "reforge_crystal" })
            {
                fixture.Map.Require<TMPro.TMP_InputField>("filter").text = search;
                yield return null;
                var row = fixture.Rows.Single();
                Assert.That(row.GetComponentInChildren<GameText>().text, Is.EqualTo("星辉熔晶"));
                Assert.That(row.GetComponentsInChildren<Image>().Any(image => image.sprite == icon), Is.True, "GM 重铸材料没有使用邮件目录的物品图标");
            }
            Assert.That(fixture.Handler.Writes, Is.Zero);
        }

        [UnityTest]
        public IEnumerator GrantRefreshKeepsTheSelectedHeroAndTheCurrentScrollOffset()
        {
            using var fixture = new Fixture(); yield return fixture.Open(); fixture.Click("inventory");
            Canvas.ForceUpdateCanvases(); yield return null;
            var rows = fixture.Rows; Assert.That(rows.Length, Is.EqualTo(40)); rows[20].onClick.Invoke();
            var scroll = fixture.Map.Require<ScrollRect>("items"); scroll.verticalNormalizedPosition = .25f;
            fixture.Click("submit"); yield return Until(() => fixture.Handler.Writes == 1);
            for (int i = 0; i < 4; i++) { Canvas.ForceUpdateCanvases(); yield return null; }
            Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(.25f).Within(.01f), "A successful add refresh must not jump the list to its first row.");
            Assert.That(fixture.Rows.Single(row => row.GetComponent<Outline>().enabled).GetComponentInChildren<GameText>().text, Does.Contain("hero20"));
            Assert.That(fixture.Rows.Single(row => row.GetComponent<Outline>().enabled).GetComponentsInChildren<GameText>().Any(text => text.text == "持有7"), Is.True,
                "The card's owned count must come from the authoritative snapshot, not the requested grant quantity.");
        }

        [UnityTest]
        public IEnumerator SelectedCardKeepsItsArtworkAndLabelsAtTheirNormalBrightness()
        {
            using var fixture = new Fixture();
            var penguin = Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Inventory/Growth/IconMaM8011.png");
            Assert.That(penguin, Is.Not.Null);
            var configure = typeof(DevelopmentGmWindowBinder).GetMethod("ConfigureArtwork", Hidden);
            Assert.That(configure, Is.Not.Null);
            configure.Invoke(fixture.Binder, new object[] { new Func<string, string, Sprite>((_, __) => penguin) });
            yield return fixture.Open();
            fixture.Map.Require<TMPro.TMP_InputField>("filter").text = "ma_m8011";
            yield return new WaitForSecondsRealtime(.2f);
            Canvas.ForceUpdateCanvases();
            var row = fixture.Rows.Single();
            Assert.That(row.GetComponent<Outline>().enabled, Is.True, "The selected card keeps its explicit selection border.");
            var artwork = row.GetComponentsInChildren<Image>().Single(image => image.sprite == penguin);
            var labels = row.GetComponentsInChildren<GameText>();
            TestContext.WriteLine("Selected card renderer tints: artwork=" + artwork.canvasRenderer.GetColor() +
                "; labels=" + string.Join(", ", labels.Select(label => label.text + "=" + label.canvasRenderer.GetColor())));
            Assert.That(artwork.canvasRenderer.GetColor().r, Is.GreaterThan(.9f),
                "A selected item is available; its actual source artwork must not receive disabled dimming.");
            Assert.That(labels.All(label => label.canvasRenderer.GetColor().r > .9f), Is.True,
                "The selected name and authoritative owned count remain readable at their normal renderer brightness.");
        }

        [UnityTest]
        public IEnumerator ClickingTheSelectedCardDoesNotReplaceTheEnteredAmount()
        {
            using var fixture = new Fixture(); yield return fixture.Open(); fixture.Click("inventory");
            Canvas.ForceUpdateCanvases(); yield return null;
            var row = fixture.Rows[20]; row.onClick.Invoke();
            var amount = fixture.Map.Require<TMPro.TMP_InputField>("amount"); amount.text = "7";
            // Dispatch the real UGUI button handler; a disabled row is an old no-op control.
            row.OnPointerClick(new UnityEngine.EventSystems.PointerEventData(null)
                { button = UnityEngine.EventSystems.PointerEventData.InputButton.Left });
            yield return null;
            Assert.That(amount.text, Is.EqualTo("7"), "Re-selecting the current card must not erase a prepared grant amount.");
            Assert.That(fixture.Handler.Writes, Is.Zero, "Selection never submits a grant.");
        }

        [UnityTest]
        public IEnumerator HeroAndItemRowsShowTheirRealSquareArtwork()
        {
            using var fixture = new Fixture();
            var penguin = Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Inventory/Growth/IconMaM8011.png");
            Assert.That(penguin, Is.Not.Null);
            var configure = typeof(DevelopmentGmWindowBinder).GetMethod("ConfigureArtwork", Hidden);
            configure?.Invoke(fixture.Binder, new object[] { new Func<string, string, Sprite>((_, __) => penguin) });
            yield return fixture.Open();
            fixture.Map.Require<TMPro.TMP_InputField>("filter").text = "ma_m8011"; yield return null; Canvas.ForceUpdateCanvases();
            var row = fixture.Rows.Single();
            var icon = row.GetComponentsInChildren<Image>().FirstOrDefault(image => image.sprite == penguin);
            Assert.That(icon, Is.Not.Null, "GM item rows must display a real item sprite alongside the name.");
            Assert.That(icon.rectTransform.rect.width, Is.GreaterThan(20));
            Assert.That(icon.rectTransform.rect.width, Is.EqualTo(icon.rectTransform.rect.height).Within(.1f));
            var itemCard = (RectTransform)row.transform;
            Assert.That(itemCard.rect.width, Is.EqualTo(itemCard.rect.height).Within(.1f),
                "The complete item must be a square card; a square icon inside the old wide text row is insufficient.");
            fixture.Click("inventory"); yield return null; Canvas.ForceUpdateCanvases();
            Assert.That(fixture.Rows.All(button => button.GetComponentsInChildren<Image>().Any(image => image.sprite == penguin)), Is.True,
                "Hero rows use the same configured square artwork slot, resolved from actual hero art in production.");
            var grid = fixture.Map.Require<ScrollRect>("items").content.GetComponent<GridLayoutGroup>();
            Assert.That(grid && grid.enabled, Is.True, "The real ScrollRect content must use the native card grid layout.");
            TestContext.WriteLine("Grid fixture geometry: Screen=" + Screen.width + "x" + Screen.height +
                "; Canvas=" + ((RectTransform)fixture.Canvas.transform).rect.size +
                "; Root=" + ((RectTransform)fixture.Root.transform).rect.size +
                "; Viewport=" + fixture.Map.Require<ScrollRect>("items").viewport.rect.size +
                "; Content=" + grid.GetComponent<RectTransform>().rect.size + "; Cell=" + grid.cellSize);
            Assert.That(fixture.Rows.Select(button => Mathf.RoundToInt(((RectTransform)button.transform).anchoredPosition.x)).Distinct().Count(), Is.GreaterThan(1),
                "The actual card catalog must form multiple columns at the reference viewport.");
            Assert.That(fixture.Rows.All(button => Math.Abs(((RectTransform)button.transform).rect.width - ((RectTransform)button.transform).rect.height) < .1f), Is.True);
        }

        static IEnumerator Until(Func<bool> ready)
        {
            float end = Time.realtimeSinceStartup + 5;
            while (!ready()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end)); yield return null; }
        }
    }
}
#endif
