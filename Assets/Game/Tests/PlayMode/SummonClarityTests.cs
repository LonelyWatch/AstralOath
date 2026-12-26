#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.Summon;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // A controlled state exercises the real prefab/Binder/cameras without writing an account or contacting a server.
    public sealed class SummonClarityTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        internal sealed class Assets : IAssetService
        {
            private const string Catalog = "Assets/Game/Modules/Summon/Res/Presentation/SkillPreviews.json";
            private SummonSkillCatalog catalog;

            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                scope.Token.ThrowIfCancellationRequested();
                var path = address switch
                {
                    SummonWindow.Address => "Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab",
                    HeroInformation.Address => "Assets/Game/Modules/Home/Res/Prefab/HeroInformation.prefab",
                    ArtifactInformation.Address => "Assets/Game/Modules/Home/Res/Prefab/ArtifactInformation.prefab",
                    SummonSkillCatalog.Address => Catalog,
                    "summon/stage" => "Assets/Game/Modules/Summon/Res/Presentation/SummonStage.asset",
                    "battle/roster/index" => "Assets/Game/Modules/BattleScene/Configs/BattleRoster.json",
                    "battle/roster/shared" => "Assets/Game/Modules/BattleScene/Res/Roster/Shared.asset",
                    _ when address.StartsWith("battle/roster/c", StringComparison.Ordinal) =>
                        "Assets/Game/Modules/BattleScene/Res/Roster/C" + address.Substring("battle/roster/c".Length) + ".asset",
                    _ => (catalog ??= SummonSkillCatalog.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(Catalog)))
                        .Entries.Single(row => row.address == address).loopPath
                };
                var asset = AssetDatabase.LoadAssetAtPath<T>(path);
                Assert.That(asset, Is.Not.Null, "Missing actual packaged asset for " + address);
                return Task.FromResult(asset);
            }
        }
        private sealed class Locale : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string locale) { }
            public void SelectVoice(string locale) { }
            public string Resolve(string key) => key == "summon.wish.total" ? "愿望单（{0}/14）" : key;
        }
        internal sealed class Page : IDisposable
        {
            internal readonly GameObject canvas;
            internal readonly BindingScope scope = new BindingScope(CancellationToken.None);
            internal readonly SummonWindow view;
            internal readonly SummonWindowBinder binder;
            internal readonly BindingMap map;
            private readonly SummonApi api;
            private readonly bool ownsCanvas;
            internal Page(Action<SummonState> configure = null, AnchorRenderScope render = null, ILocaleService locale = null, IAssetService delayedArt = null, bool choiceOnly = false,
                SummonWindow cached = null, BindingScope owner = null)
            {
                ownsCanvas = render == null;
                canvas = render?.Root ?? new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Summon clarity controlled page"), typeof(RectTransform), typeof(Canvas));
                if (ownsCanvas) canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var registry = new UIViewRegistry(); registry.Register<SummonWindow>();
                var assets = new Assets();
                view = cached ?? registry.CreateAsync<SummonWindow>(assets, canvas.transform, owner ?? scope).GetAwaiter().GetResult();
                map = view.Root.GetComponent<BindingMap>();
                foreach (var sound in view.Root.GetComponentsInChildren<AudioSource>(true)) sound.mute = true;
                var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                api = new SummonApi(new Uri("http://127.0.0.1:1"), _ => Task.FromResult("unused"), scope.Token);
                binder = new SummonWindowBinder(view, api, art, delayedArt == null
                    ? global::AstralOath.Editor.TestCharacterArt.Open(view.Root)
                    : global::AstralOath.Client.CharacterPresentation.CharacterUiArt.CreateAsync(delayedArt, scope).GetAwaiter().GetResult(),
                    AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset"),
                    AssetDatabase.LoadAssetAtPath<SummonPresentation>("Assets/Game/Modules/Summon/Res/Presentation/SummonPresentation.asset"),
                    assets,
                    locale ?? new Locale(), () => Task.CompletedTask);
                if (choiceOnly) return;
                var ids = art.heroes.Take(7).Select(hero => hero.id).ToArray();
                var initial = new SummonState
                {
                    banners = new[] { new SummonBanner { id = "covenant", title = "圣约召唤", usesWishlist = true, entries = Array.Empty<SummonEntry>() } },
                    wishHeroes = ids, wishArtifacts = Array.Empty<string>(), wishHeroCandidates = ids,
                    wishArtifactCandidates = Array.Empty<string>(), ownedWishIds = Array.Empty<string>()
                };
                configure?.Invoke(initial);
                binder.OpenAsync(scope, initial).GetAwaiter().GetResult();
            }
            // 记录放大镜请求的通用英雄详情。无参数，返回 List<string>，保存实际打开的英雄编号。
            internal System.Collections.Generic.List<string> ObserveInspections()
            {
                var opened = new System.Collections.Generic.List<string>();
                binder.OpenInformation = (hero, id, token) =>
                {
                    token.ThrowIfCancellationRequested();
                    Assert.That(hero, Is.True, "英雄放大镜不应打开神器信息");
                    opened.Add(id);
                    return Task.CompletedTask;
                };
                return opened;
            }

            // 校验确认页采用通用物品底框。string id 为通用物品编号，返回 void，底框不一致时测试失败。
            internal void AssertCurrencyFrame(string id)
            {
                var art = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/ItemTooltip.prefab").GetComponent<BindingMap>();
                var tile = map.Require<Image>("confirmFrame");
                Assert.That(tile.isActiveAndEnabled, Is.True);
                Assert.That(tile.transform.parent, Is.SameAs(map.Require<Image>("confirmCoin").transform.parent));
                Assert.That(tile.sprite, Is.SameAs(ItemFrames.Resolve(art, id)), id);
            }

            internal RawImage Image(int index) => map.Require<RawImage>("wishHero" + index);
            internal IEnumerator WaitForBanner()
            {
                var active = typeof(SummonWindowBinder).GetField("busy", Private);
                var deadline = Time.realtimeSinceStartupAsDouble + 8d;
                while ((bool)active.GetValue(binder) && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.That((bool)active.GetValue(binder), Is.False, "Banner transition did not finish.");
            }
            internal HeroRosterPortrait[] Portraits => (HeroRosterPortrait[])typeof(SummonWindowBinder).GetField("wishPortraits", Private).GetValue(binder);
            public void Dispose() { scope.Dispose(); api.Dispose(); if (ownsCanvas) Object.Destroy(canvas); }
        }

        [Test]
        public void PreviouslyAcquiredHeroLosesTheUnobtainedBadgeEvenWhenNotHeld()
        {
            using var page = new Page(state =>
            {
                state.acquiredWishIds = new[] { state.wishHeroes[0] };
                state.ownedWishIds = Array.Empty<string>();
            });
            Assert.That(page.map.Require<GameText>("wishHero0Owned").transform.parent.gameObject.activeSelf, Is.False);
            Assert.That(page.map.Require<GameText>("wishHero1Owned").transform.parent.gameObject.activeSelf, Is.True);
        }

        [Test]
        public void EarlierSummonStateFallsBackToOwnedHeroesForUnobtainedBadges()
        {
            using var page = new Page(state => state.ownedWishIds = new[] { state.wishHeroes[0] });
            Assert.That(page.map.Require<GameText>("wishHero0Owned").transform.parent.gameObject.activeSelf, Is.False);
            Assert.That(page.map.Require<GameText>("wishHero1Owned").transform.parent.gameObject.activeSelf, Is.True);
        }

        [Test]
        public void UnavailableFirstReadHidesTimerAndDisablesDraws()
        {
            using var page = new Page();
            typeof(SummonWindowBinder).GetField("state", Private).SetValue(page.binder, null);
            typeof(SummonWindowBinder).GetField("bannerId", Private).SetValue(page.binder, null);
            typeof(SummonWindowBinder).GetMethod("RenderMain", Private).Invoke(page.binder, null);
            Assert.That(page.map.Require<GameObject>("eventTimerRow").activeSelf, Is.False);
            foreach (string key in new[] { "single", "ten", "free" })
                Assert.That(page.map.Require<GameButton>(key).interactable, Is.False, key);
        }

        internal static LocaleService Chinese()
        {
            var source = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json");
            var rows = Newtonsoft.Json.Linq.JObject.Parse(source.text)["rows"]
                .ToDictionary(r => (string)r["key"], r => (string)r["text"]);
            return new LocaleService(new System.Collections.Generic.Dictionary<string,
                System.Collections.Generic.IReadOnlyDictionary<string, string>> { ["zh-Hans"] = rows }, "zh-Hans", "ja", "ja");
        }

        // 验证神秘、誓约和再次召唤的货币、价格及底框。无参数，返回 IEnumerator，按帧驱动界面并执行断言。
        [UnityTest, Timeout(60000)]
        public IEnumerator MysticQuotesUseOnlyMedalsAndRestoreCovenantAndRepeat()
        {
            var pool = Newtonsoft.Json.JsonConvert.DeserializeObject<SummonBanner>(@"{
                ""id"":""moonlight"", ""title"":""月光召唤"", ""revision"":""rotation"", ""payment"":""mystic_medals"",
                ""featuredHero"":""c2049"", ""bookmarksPerDraw"":50, ""guaranteeAfter"":200, ""misses"":9,
                ""featuredHeroes"":[{""heroId"":""c2049"",""skillId"":""c2049.s3"",""background"":""arena"",""poster"":""hero""}],
                ""entries"":[{""kind"":""hero"",""templateId"":""c2049"",""stars"":5,""featured"":true,""weight"":62500},
                    {""kind"":""artifact"",""templateId"":""efw01"",""stars"":5,""weight"":9937500}]}");
            var output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            using var page = new Page(state =>
            {
                state.bookmarks = 226;
                state.mysticMedals = 530;
                state.galaxyBookmarks = 2;
                state.banners[0].bookmarksPerDraw = 5;
                var ordinary = new SummonBanner
                {
                    id = "ravi", revision = "ordinary", featuredHero = "c1019", featuredArtifact = "efw01",
                    bookmarksPerDraw = 5, guaranteeAfter = 120, misses = 7,
                    featuredHeroes = new[] { new SummonFeature { heroId = "c1019", skillId = "c1019.s3", poster = "ravi", background = "forest" } },
                    entries = new[] { new SummonEntry { kind = "hero", templateId = "c1019", stars = 5, featured = true } }
                };
                state.banners = state.banners.Append(ordinary).Append(pool).ToArray();
            }, render, Chinese());
            void Capture(string name)
            {
                if (string.IsNullOrEmpty(output)) return;
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame { state = name, crop = new Rect(0, 0, 2464, 1200) }, output, null);
            }
            string Label(string key) => page.map.Require<GameText>(key).text;
            void Click(string key) => page.map.Require<GameButton>(key).onClick.Invoke();
            Sprite Coin(string key) => page.map.Require<Image>(key).sprite;
            SummonRequest Quote() => (SummonRequest)typeof(SummonWindowBinder).GetField("quote", Private).GetValue(page.binder);
            var medal = page.map.Require<GameText>("mysticBalance").GetComponentInParent<BindingMap>(true).Require<Image>("icon").sprite;
            Assert.That(medal, Is.Not.Null);
            yield return null;
            yield return null;
            var ravi = page.map.Require<GameButton>("iseria"); // First featured slot in the prefab.
            var moon = page.view.Root.GetComponentsInChildren<GameButton>()
                .Single(button => button.name == NodeLabel.Format("Summon pickup 1"));
            void CheckRavi()
            {
                Assert.That(ravi.IsInteractable() && moon.IsInteractable() &&
                    page.map.Require<GameButton>("covenant").IsInteractable(), Is.True);
                Assert.That(Coin("iseriaPoster").name, Is.EqualTo("GachaC101901Banner"));
                Assert.That(page.map.Require<GameObject>("moonPanel").activeSelf, Is.False);
                Assert.That(page.map.Require<GameObject>("artifactFrame").activeSelf, Is.True);
                Assert.That(Label("featuredHero"), Is.EqualTo("萝菲"));
                Assert.That(Label("pity"), Does.Contain("113"));
                Assert.That(Label("tenPrice"), Is.EqualTo("50"));
                Assert.That(Coin("singleCoin"), Is.SameAs(Coin("normalCoin")));
            }
            CheckRavi();
            Capture("Ravi");
            moon.onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            yield return null;
            Assert.That(page.map.Require<GameObject>("moonPanel").activeInHierarchy, Is.True);
            Assert.That(page.map.Require<GameObject>("artifactFrame").activeSelf, Is.False);
            Assert.That(Label("moonName"), Is.EqualTo("仆人克萝爱"));
            Assert.That(Label("pity"), Does.Contain("191"));
            Capture("Mystic");
            Click("ten");
            yield return null;
            Capture("MysticConfirm");
            Assert.That(Quote().payment, Is.EqualTo("mystic_medals"));
            Assert.That(Coin("singleCoin"), Is.SameAs(medal));
            Assert.That(Coin("tenCoin"), Is.SameAs(medal));
            Assert.That(Coin("confirmCoin"), Is.SameAs(medal));
            page.AssertCurrencyFrame("mysticMedals");
            Assert.That(Label("singlePrice"), Is.EqualTo("50"));
            Assert.That(Label("tenPrice"), Is.EqualTo("500"));
            Assert.That(Label("confirmCost"), Is.EqualTo("500"));
            StringAssert.Contains("神秘奖牌", Label("confirmPrompt"));
            StringAssert.Contains("530", Label("confirmBody"));
            StringAssert.Contains("191", Label("confirmHeroPity"));
            Click("confirmNo");
            yield return null;
            Click("info");
            Click("infoRatesTab");
            Assert.That(page.map.Require<RectTransform>("infoHeroColumn")
                .GetComponentsInChildren<GameText>().Any(text => text.text == "0.625%"), Is.True);
            Click("infoClose");
            yield return null;

            var receipt = Newtonsoft.Json.JsonConvert.DeserializeObject<SummonReceipt>(@"{
                ""bannerId"":""moonlight"", ""revision"":""rotation"", ""payment"":""mystic_medals"",
                ""count"":10, ""cost"":500, ""bookmarks"":226, ""mysticMedals"":30, ""misses"":6}");
            receipt.results = Enumerable.Range(1, 10).Select(i => new SummonReward
                { position = i, kind = "hero", templateId = i == 4 ? "c2049" : "c1001", stars = i == 4 ? 5 : 3 }).ToArray();
            var play = (Task)typeof(SummonWindowBinder).GetMethod("ShowReceipt", Private)
                .Invoke(page.binder, new object[] { receipt, page.scope.Token, false });
            Click("skip");
            while (!play.IsCompleted) yield return null;
            play.GetAwaiter().GetResult();
            yield return null;
            Capture("MysticResult");
            Assert.That(Label("mysticBalance"), Is.EqualTo("30"));
            Assert.That(Label("balance"), Is.EqualTo("226"));
            Assert.That(Coin("resultAgainCurrency"), Is.SameAs(medal));
            Assert.That(Label("resultAgainPrice"), Is.EqualTo("500"));
            Click("resultAgain");
            Assert.That(Quote().payment, Is.EqualTo("mystic_medals"));
            Assert.That(Label("confirmBody"), Is.EqualTo("材料不足"));
            StringAssert.Contains("194", Label("confirmHeroPity"));
            Click("confirmNo");
            yield return null;
            Click("resultClose");
            yield return null;
            Click("single");
            Assert.That(Quote().payment, Is.EqualTo("mystic_medals"));
            Assert.That(Label("confirmCost"), Is.EqualTo("50"));
            Click("confirmNo");
            yield return null;
            Click("covenant");
            yield return page.WaitForBanner();
            Click("single");
            Assert.That(Quote().payment, Is.EqualTo("bookmarks"));
            Assert.That(Coin("confirmCoin"), Is.SameAs(Coin("normalCoin")));
            page.AssertCurrencyFrame("bookmarks");
            Assert.That(Label("confirmCost"), Is.EqualTo("5"));
            Click("confirmNo");
            yield return null;
            ravi.onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            CheckRavi();
            Click("ten");
            Assert.That(Quote().bannerId, Is.EqualTo("ravi"));
            Assert.That(Quote().payment, Is.EqualTo("bookmarks"));
            Assert.That(Label("confirmCost"), Is.EqualTo("50"));
            Assert.That(Label("confirmHeroPity"), Does.Contain("113"));
            Click("confirmNo");
            yield return null;
            moon.onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            Assert.That(Label("pity"), Does.Contain("194"));
            ravi.onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            CheckRavi();
        }

        // 在真实结果页比较同一批英雄和神器的边缘增亮，重抽后检查旧卡回收。无参数，返回 IEnumerator 逐帧验证显示。
        [UnityTest, Timeout(60000)]
        public IEnumerator ResultLightsFollowEachRewardAndReleaseWithTheCards()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2608, 1200));
            using var page = new Page(null, render, Chinese());
            (string id, int stars)[] entries = { ("c1002", 5), ("c2003", 4), ("c1065", 4), ("c2049", 5), ("ef301", 3),
                ("c2002", 5), ("efr02", 5), ("efh05", 4), ("c3062", 3), ("c2004", 4) };
            var receipt = new SummonReceipt
            {
                bannerId = "covenant", count = 10, payment = "bookmarks", cost = 50,
                results = entries.Select((entry, i) => new SummonReward
                {
                    position = i + 1, kind = entry.id[0] == 'c' ? "hero" : "artifact",
                    templateId = entry.id, stars = entry.stars, isNew = i == 3
                }).ToArray()
            };
            var play = (Task)typeof(SummonWindowBinder).GetMethod("ShowReceipt", Private)
                .Invoke(page.binder, new object[] { receipt, page.scope.Token, false });
            page.map.Require<GameButton>("skip").onClick.Invoke();
            while (!play.IsCompleted) yield return null;
            play.GetAwaiter().GetResult();
            yield return new WaitForSecondsRealtime(.4f);
            var list = page.map.Require<RectTransform>("resultItems");
            var rows = list.GetComponentsInChildren<BindingMap>();
            Assert.That(rows, Has.Length.EqualTo(10));
            render.Layer();
            Canvas.ForceUpdateCanvases();
            var output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(output))
                render.Capture(new AnchorRenderScope.Frame { state = "Results", crop = new Rect(0, 0, 2608, 1200) }, output, null);

            // 只采卡顶中段，避开新获得角标和神器六边形。无参数，返回 Color[]，按回执顺序保存平均颜色。
            Color[] ReadEdges()
            {
                Canvas.ForceUpdateCanvases();
                render.Camera.Render();
                var previous = RenderTexture.active;
                var sample = new Texture2D(240, 30, TextureFormat.RGB24, false);
                try
                {
                    RenderTexture.active = render.Target;
                    return rows.Select(row =>
                    {
                        var top = render.Corners((RectTransform)row.transform)[1];
                        sample.ReadPixels(new Rect(top.x + 196, top.y - 15, sample.width, sample.height), 0, 0, false);
                        return sample.GetPixels().Aggregate(Color.clear, (sum, pixel) => sum + pixel) / (sample.width * sample.height);
                    }).ToArray();
                }
                finally { RenderTexture.active = previous; Object.Destroy(sample); }
            }
            var lit = ReadEdges();
            var lights = list.GetComponentsInChildren<RawImage>();
            foreach (var light in lights)
            {
                Assert.That(light.raycastTarget, Is.False);
                light.enabled = false;
            }
            var unlit = ReadEdges();
            var gain = lit.Select((color, i) => color - unlit[i]).ToArray();
            foreach (int i in new[] { 0, 2, 6, 7 })
                Assert.That(gain[i].r, Is.GreaterThan(gain[i].b + .025f), "金色 " + entries[i]);
            foreach (int i in new[] { 1, 3, 5, 9 })
                Assert.That(gain[i].b, Is.GreaterThan(gain[i].g + .025f), "紫色 " + entries[i]);
            foreach (int i in new[] { 4, 8 })
                Assert.That(gain[i].maxColorComponent, Is.LessThan(.005f), "三星不应发光");
            Assert.That(gain[0].grayscale, Is.GreaterThan(gain[2].grayscale));
            Assert.That(gain[3].grayscale, Is.GreaterThan(gain[1].grayscale));
            Assert.That(gain[6].grayscale, Is.GreaterThan(gain[7].grayscale));
            receipt.count = 1;
            receipt.results = new[] { receipt.results[0] };
            typeof(SummonWindowBinder).GetMethod("ShowSummary", Private).Invoke(page.binder, null);
            yield return null;
            Assert.That(lights.All(light => !light), Is.True);
            var single = list.GetComponentInChildren<RawImage>();
            Assert.That(single, Is.Not.Null);
            Canvas.ForceUpdateCanvases();
            var mesh = single.canvasRenderer.GetMesh();
            var colors = mesh.colors32;
            var vertices = mesh.vertices;
            yield return new WaitForSecondsRealtime(.2f);
            var changed = single.canvasRenderer.GetMesh();
            Assert.That(colors.SequenceEqual(changed.colors32) && vertices.SequenceEqual(changed.vertices), Is.False, "单抽闪光应持续变化");
        }

        // 验证放大镜和结果卡共用详情界面且保持召唤状态。无参数，返回 IEnumerator，按帧驱动界面并执行断言。
        [UnityTest, Timeout(60000)]
        public IEnumerator MixedResultsOpenCatalogAndKeepTheSameReceipt()
        {
            var locale = Chinese();
            var output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            using var render = new AnchorRenderScope(new Vector2Int(1920, 1080));
            using var page = new Page(state =>
            {
                state.banners = state.banners.Append(new SummonBanner
                {
                    id = "moonlight", title = "月光召唤", revision = "rotation", payment = "mystic_medals",
                    featuredHero = "c2049", guaranteeAfter = 200, bookmarksPerDraw = 50,
                    entries = new[] { new SummonEntry { kind = "hero", templateId = "c2049", stars = 5, featured = true } }
                }).ToArray();
            }, render, locale);
            var registry = new UIViewRegistry();
            registry.Register<HeroInformation>();
            registry.Register<ArtifactInformation>();
            var assets = new Assets();
            UIBaseView opened = null;
            async Task Open(bool showHero, string id, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var detail = new BindingScope(token);
                var release = page.scope.Add(detail.Dispose);
                void Close()
                {
                    opened.Hide();
                    opened = null;
                    release();
                    detail.Dispose();
                }
                if (showHero)
                {
                    var heroes = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                    var view = await registry.CreateAsync<HeroInformation>(assets, page.canvas.transform, detail);
                    new HeroInformationBinder(view, heroes.heroes.Single(hero => hero.id == id),
                        global::AstralOath.Editor.TestCharacterArt.Open(detail), locale, detail, Close);
                    opened = view;
                }
                else
                {
                    var artifacts = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
                    var view = await registry.CreateAsync<ArtifactInformation>(assets, page.canvas.transform, detail);
                    new ArtifactInformationBinder(view, artifacts.Find(id), locale, detail, Close);
                    opened = view;
                }
            }
            page.binder.OpenInformation = Open;
            void Capture(string state)
            {
                if (string.IsNullOrEmpty(output)) return;
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame { state = state, crop = new Rect(0, 0, 1920, 1080) }, output, null);
            }

            yield return null;
            page.map.Require<GameButton>("moonInspect").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(opened, Is.TypeOf<HeroInformation>());
            var inspected = opened.Root.GetComponent<BindingMap>();
            Assert.That(inspected.Require<GameText>("name").text, Is.EqualTo(page.map.Require<GameText>("moonName").text));
            Assert.That(page.map.Require<GameObject>("revealPanel").activeSelf, Is.False);
            Capture("MysticHeroInformation");
            inspected.Require<GameButton>("close").onClick.Invoke();
            yield return null;
            Assert.That(opened, Is.Null);
            Assert.That(page.map.Require<GameObject>("moonPanel").activeInHierarchy, Is.True);

            var receipt = new SummonReceipt
            {
                bannerId = "moonlight", revision = "rotation", payment = "mystic_medals", count = 10, cost = 500,
                results = Enumerable.Range(1, 10).Select(i => i == 4
                    ? new SummonReward { position = i, kind = "hero", templateId = "c2049", stars = 5 }
                    : i == 7 ? new SummonReward { position = i, kind = "artifact", templateId = "efr02", stars = 5 }
                    : new SummonReward { position = i, kind = "hero", templateId = "c1001", stars = 3 }).ToArray()
            };
            var play = (Task)typeof(SummonWindowBinder).GetMethod("ShowReceipt", Private)
                .Invoke(page.binder, new object[] { receipt, page.scope.Token, false });
            page.map.Require<GameButton>("skip").onClick.Invoke();
            while (!play.IsCompleted) yield return null;
            play.GetAwaiter().GetResult();
            yield return null;
            BindingMap[] Rows() => page.map.Require<RectTransform>("resultItems").GetComponentsInChildren<BindingMap>();
            var rows = Rows();
            Assert.That(rows, Has.Length.EqualTo(10));
            Capture("MixedResults");
            foreach (int index in new[] { 3, 6, 0 })
            {
                var reward = receipt.results[index];
                var expected = reward.kind == "hero" ? typeof(HeroInformation) : typeof(ArtifactInformation);
                var row = rows[index];
                row.Require<GameButton>("button").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.4f);
                Capture("Result" + expected.Name + index);
                Assert.That(page.map.Require<GameObject>("revealPanel").activeInHierarchy, Is.False);
                Assert.That(opened, Is.TypeOf(expected));
                var panel = opened.Root.GetComponent<BindingMap>();
                Assert.That(panel.Require<GameText>("name").text, Is.EqualTo(row.Require<GameText>("name").text));
                panel.Require<GameButton>("close").onClick.Invoke();
                yield return null;
                Assert.That(opened, Is.Null);
                Assert.That(!panel, Is.True, "Closing must release the catalog instance.");
                Assert.That(Rows(), Is.EqualTo(rows), "Closing a detail must not rebuild the result list.");
                Assert.That(page.map.Require<GameText>("resultAgainPrice").text, Is.EqualTo("500"));
            }
            Capture("ResultsReturned");
            page.map.Require<GameButton>("resultAgain").onClick.Invoke();
            var quote = (SummonRequest)typeof(SummonWindowBinder).GetField("quote", Private).GetValue(page.binder);
            Assert.That(quote.bannerId, Is.EqualTo(receipt.bannerId));
            Assert.That(quote.payment, Is.EqualTo(receipt.payment));
            Assert.That(quote.count, Is.EqualTo(receipt.count));
            Assert.That(page.map.Require<GameText>("confirmCost").text, Is.EqualTo("500"));
        }

        [UnityTest]
        public IEnumerator MixedPickupExplainsSharedGuaranteeAndHidesOptionalNotices()
        {
            var banner = new SummonBanner
            {
                id = "mixed", title = "联合召唤", featuredHero = "c1001", bookmarksPerDraw = 5,
                guaranteeAfter = 120, misses = 7, entries = Array.Empty<SummonEntry>(),
                featuredHeroes = new[]
                {
                    new SummonFeature { heroId = "c1001", skillId = "c1001.s1", background = "garden", poster = "hero" },
                    new SummonFeature { heroId = "c2011", skillId = "c2011.s3", background = "arena", poster = "hero" }
                }
            };
            using var page = new Page(state =>
            {
                state.bookmarks = 60;
                state.banners = state.banners.Append(banner).ToArray();
            });
            var locale = Chinese();
            typeof(SummonWindowBinder).GetField("locale", Private).SetValue(page.binder, locale);
            void Render() => typeof(SummonWindowBinder).GetMethod("RenderMain", Private).Invoke(page.binder, null);
            string Label(string key) => page.map.Require<GameText>(key).text;
            void Click(string key) => page.map.Require<GameButton>(key).onClick.Invoke();
            bool Visible(string key) => page.map.Require<GameText>(key).gameObject.activeInHierarchy;
            Render();
            StringAssert.Contains("共享保底", Label("pity"));
            StringAssert.Contains("113", Label("pity"));
            Click("ten");
            StringAssert.Contains("共享保底", Label("confirmHeroPity"));
            StringAssert.Contains("113", Label("confirmHeroPity"));
            Click("confirmNo");
            yield return null;
            Click("info");
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            foreach (var member in banner.featuredHeroes)
                StringAssert.Contains(art.heroes.Single(row => row.id == member.heroId).name, Label("infoNote0"));
            Assert.That(Visible("infoNote1"), Is.False);
            StringAssert.Contains("共享保底", Label("infoNote2"));
            StringAssert.Contains("120", Label("infoNote2"));
            Click("infoClose");
            yield return null;
            banner.misses = banner.guaranteeAfter;
            Render();
            StringAssert.Contains("下次必得", Label("pity"));
            banner.guaranteeAfter = banner.misses = 0;
            Render();
            Assert.That(Label("pity"), Is.Empty);
            Click("ten");
            Assert.That(Label("confirmHeroPity"), Is.Empty);
            Click("confirmNo");
            yield return null;
            Click("info");
            Assert.That(Visible("infoNote0"), Is.True);
            Assert.That(Visible("infoNote2"), Is.False);
        }

        [UnityTest]
        public IEnumerator ExpiredPickupDisappearsAndCovenantRemainsReachable()
        {
            var serverTime = DateTimeOffset.UtcNow;
            using var page = new Page(state =>
            {
                state.serverTimeUtc = serverTime.ToString("O");
                state.banners = state.banners.Append(new SummonBanner
                {
                    id = "iseria", featuredHero = "c1024", entries = Array.Empty<SummonEntry>(),
                    endUtc = serverTime.AddSeconds(.5).ToString("O"), bookmarksPerDraw = 5
                }).ToArray();
                state.bookmarks = 60;
            });
            var pickup = page.map.Require<GameButton>("iseria");
            Assert.That(pickup.gameObject.activeInHierarchy, Is.True);
            page.map.Require<GameButton>("ten").onClick.Invoke();
            var confirmation = page.map.Require<GameObject>("confirmPanel");
            Assert.That(confirmation.activeInHierarchy, Is.True);
            yield return new WaitForSecondsRealtime(.65f);
            Canvas.ForceUpdateCanvases();
            Assert.That(pickup.gameObject.activeInHierarchy, Is.False, "An expired pool must leave the sidebar.");
            Assert.That(confirmation.activeInHierarchy, Is.False, "A quote for an expired pool must close.");
            Assert.That(page.map.Require<GameObject>("eventTimerRow").activeInHierarchy, Is.False);
            Assert.That(page.map.Require<GameObject>("wishRoster").activeInHierarchy, Is.True);
            var covenant = page.map.Require<GameButton>("covenant");
            Assert.That(covenant.IsInteractable(), Is.True);
            Assert.That(((RectTransform)covenant.transform).anchoredPosition,
                Is.EqualTo(((RectTransform)pickup.transform).anchoredPosition));
        }

        // 无参数，返回 IEnumerator，验证无月光池时六期 UP 与誓约一起滚动，末两项仍可切换。
        [UnityTest]
        public IEnumerator ParallelBannersReachLastOfferAndKeepCovenantAccessible()
        {
            using var page = new Page(state =>
            {
                state.banners = state.banners.Concat(Enumerable.Range(0, 6).Select(i =>
                    new SummonBanner { id = "feature" + i, featuredHero = i == 5 ? "c1019" : "c1024",
                        entries = Array.Empty<SummonEntry>(), bookmarksPerDraw = i + 1 })).ToArray();
            });
            yield return null;
            var original = page.map.Require<GameButton>("iseria");
            var scroll = original.GetComponentInParent<ScrollRect>();
            Assert.That(scroll && scroll.content.childCount == 7, Is.True);
            Assert.That(page.map.Require<GameButton>("covenant").transform.parent, Is.SameAs(scroll.content));
            scroll.verticalNormalizedPosition = 0;
            var last = scroll.content.GetChild(5).GetComponent<GameButton>();
            last.onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.That(page.map.Require<GameText>("singlePrice").text, Is.EqualTo("6"));
            Assert.That(last.transform.GetChild(0).gameObject.activeSelf, Is.True);
            page.map.Require<GameButton>("covenant").onClick.Invoke();
            yield return page.WaitForBanner();
            Assert.That(page.map.Require<GameObject>("wishRoster").activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator ExpiredBannerCannotLeaveAnOldProbabilityOverlay()
        {
            using var page = new Page(state =>
            {
                var now = DateTimeOffset.UtcNow;
                state.serverTimeUtc = now.ToString("O");
                state.banners = state.banners.Append(new SummonBanner { id = "short", featuredHero = "c1024",
                    endUtc = now.AddSeconds(1).ToString("O"), entries = Array.Empty<SummonEntry>() }).ToArray();
            });
            page.map.Require<GameButton>("info").onClick.Invoke();
            Assert.That(page.map.Require<GameObject>("infoPanel").activeInHierarchy, Is.True);
            yield return new WaitForSecondsRealtime(1.2f);
            Assert.That(page.map.Require<GameObject>("infoPanel").activeInHierarchy, Is.False);
            Assert.That(page.map.Require<GameObject>("wishRoster").activeInHierarchy, Is.True);
        }

        [UnityTest, Timeout(45000)]
        public IEnumerator RaviBannerPreparesUnderPosterAndKeepsItsStage()
        {
            const string key = "Summon.FeaturedSkillPreview";
            int? prior = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
            PlayerPrefs.SetInt(key, 1);
            try
            {
                using var render = new AnchorRenderScope(new Vector2Int(1704, 960));
                using var page = new Page(state =>
                {
                    state.banners = state.banners.Append(new SummonBanner
                    {
                        id = "ravi", featuredHero = "c1019", featuredArtifact = "efw01",
                        bookmarksPerDraw = 5, guaranteeAfter = 120, entries = Array.Empty<SummonEntry>(),
                        featuredHeroes = new[] { new SummonFeature
                            { heroId = "c1019", skillId = "c1019.s3", poster = "ravi", background = "forest" } }
                    }).ToArray();
                }, render, Chinese());
                yield return null;
                var image = page.map.Require<RawImage>("featuredSkillCanvas");
                var poster = page.map.Require<CanvasGroup>("featuredScenery");
                var loop = (SummonSkillLoop.Player)typeof(SummonWindowBinder).GetField("featuredSkill", Private).GetValue(page.binder);
                var type = typeof(SummonSkillLoop.Player);
                var folder = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
                // Sample the same live player and page at fixed wall times. Screenshot IO must
                // not advance the graph or let a second willRenderCanvases tick change the frame.
                type.GetField("lastRenderedFrame", Private).SetValue(loop, Time.frameCount);
                double previous = 0d;
                void Frame(double at, string state)
                {
                    type.GetField("elapsed", Private).SetValue(loop, previous);
                    type.GetField("lastTime", Private).SetValue(loop, Time.realtimeSinceStartupAsDouble - (at - previous));
                    type.GetMethod("Advance", Private).Invoke(loop, null);
                    previous = at;
                    if (string.IsNullOrEmpty(folder)) return;
                    render.Layer();
                    Canvas.ForceUpdateCanvases();
                    render.Capture(new AnchorRenderScope.Frame
                        { state = state, crop = new Rect(0, 0, 1704, 960) }, folder, null);
                }
                // Bank reads deliberately span multiple Unity frames. Let the poster
                // start that work before driving fixed timestamps for the actual cut.
                Frame(.25, "AudioWarmup");
                var ready = (Task)type.GetField("warmAudio", Private).GetValue(loop);
                Assert.That(ready, Is.Not.Null);
                while (!ready.IsCompleted) yield return null;
                ready.GetAwaiter().GetResult();
                // The stage now warms across multiple poster frames too.
                var deadline = Time.realtimeSinceStartupAsDouble + 15d;
                while ((double)type.GetField("skillSeconds", Private).GetValue(loop) == 0 &&
                    Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                type.GetField("lastRenderedFrame", Private).SetValue(loop, Time.frameCount);
                Frame(3.2, "Poster");
                var prepared = image.texture as RenderTexture;
                bool underPoster = !image.enabled && poster.alpha == 1f && prepared && prepared.IsCreated();
                Frame(3.43, "PosterOut");
                Frame(3.626, "Cut");
                Frame(3.749, "FirstLight");
                float firstLight = image.color.a;
                Frame(4.165, "Cast");
                var target = (RenderTexture)image.texture;
                var original = RenderTexture.active;
                var sample = new Texture2D(80, 45, TextureFormat.RGB24, false);
                int lit;
                try
                {
                    RenderTexture.active = target;
                    sample.ReadPixels(new Rect(target.width * .55f, target.height * .56f, 80, 45), 0, 0);
                    lit = sample.GetPixels32().Count(p => p.g > 8);
                }
                finally { RenderTexture.active = original; Object.DestroyImmediate(sample); }
                Frame(4.65, "Jump");
                Frame(6.5, "Strike");
                Frame(9.65, "Impact");
                TestContext.WriteLine($"Ravi warm={underPoster}, alpha at 124ms={firstLight:F3}, lit background={lit}/3600");
                Assert.That(lit, Is.GreaterThan(1800), "BGSHOW should dim the configured forest, not replace it with black.");
                Assert.That(underPoster, Is.True, "Prepare the actual surface before fading the poster.");
                Assert.That(image.texture, Is.SameAs(prepared), "The preloaded stage must be reused.");
                Assert.That(firstLight, Is.InRange(.008f, .18f), "The source recording has faint light by 124ms.");
            }
            finally
            {
                if (prior.HasValue) PlayerPrefs.SetInt(key, prior.Value);
                else PlayerPrefs.DeleteKey(key);
            }
        }

        [UnityTest, Timeout(45000)]
        public IEnumerator MixedPickupPlaysRosterSkillsInOrderAndChangesBackground()
        {
            const string key = "Summon.FeaturedSkillPreview";
            int? prior = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
            PlayerPrefs.SetInt(key, 1);
            try
            {
                using var page = new Page(state =>
                {
                    var mixed = JsonUtility.FromJson<SummonBanner>(@"{""id"":""mixed"",""featuredHero"":""c1001"",
                        ""featuredHeroes"":[{""heroId"":""c1001"",""skillId"":""c1001.s1"",""background"":""garden"",""poster"":""hero""},
                        {""heroId"":""c2011"",""skillId"":""c2011.s3"",""background"":""arena"",""poster"":""hero""}],
                        ""entries"":[{""kind"":""hero"",""templateId"":""c1001"",""stars"":3,""featured"":true},
                                     {""kind"":""hero"",""templateId"":""c2011"",""stars"":4,""featured"":true}]}");
                    state.banners = state.banners.Append(mixed).Append(new SummonBanner
                        { id = "ravi", featuredHero = "c1019", entries = Array.Empty<SummonEntry>() }).ToArray();
                });
                yield return null;
                var badges = page.map.Require<GameObject>("featuredBadges");
                int Stars() => badges.GetComponentsInChildren<Image>().Count(x =>
                    NodeLabel.Original(x.name).StartsWith("Star ", StringComparison.Ordinal));
                Assert.That(Stars(), Is.EqualTo(3));
                var output = page.map.Require<RawImage>("featuredSkillCanvas");
                foreach (var (skill, backdrop, grade) in new[] { ("c_ras_skill_01", "garden", 3), ("c_karin_m_skill_03", "arena", 4) })
                {
                    double deadline = Time.realtimeSinceStartupAsDouble + 18;
                    while ((!output.enabled || output.color.a < .95f) && Time.realtimeSinceStartupAsDouble < deadline)
                        yield return null;
                    var surface = output.texture as RenderTexture;
                    Assert.That(surface && surface.IsCreated(), Is.True, skill);
                    var stage = Resources.FindObjectsOfTypeAll<Camera>().Single(c => c.targetTexture == surface).transform.parent;
                    Assert.That(stage.name, Is.EqualTo(NodeLabel.Format("Offscreen skill preview " + skill)));
                    Assert.That(stage.GetComponentsInChildren<SpriteRenderer>(true).Any(r =>
                        r.name == NodeLabel.Format("Preview " + backdrop) && r.sprite), Is.True);
                    Assert.That(Stars(), Is.EqualTo(grade));
                    var capture = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
                    if (!string.IsNullOrEmpty(capture))
                    {
                        Directory.CreateDirectory(capture);
                        var saved = RenderTexture.active;
                        var shot = new Texture2D(surface.width, surface.height, TextureFormat.RGB24, false);
                        try
                        {
                            RenderTexture.active = surface;
                            shot.ReadPixels(new Rect(0, 0, surface.width, surface.height), 0, 0);
                            shot.Apply();
                            File.WriteAllBytes(Path.Combine(capture, skill + ".png"), shot.EncodeToPNG());
                        }
                        finally { RenderTexture.active = saved; Object.Destroy(shot); }
                    }
                    yield return null;
                    if (grade == 3)
                    {
                        while (surface && surface.IsCreated() && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                        Assert.That(surface && surface.IsCreated(), Is.False);
                    }
                }
                page.map.Require<GameButton>("covenant").onClick.Invoke();
                yield return page.WaitForBanner();
                Assert.That(output.enabled, Is.False);
                Assert.That(page.map.Require<GameObject>("wishRoster").activeInHierarchy, Is.True);
            }
            finally
            {
                if (prior.HasValue) PlayerPrefs.SetInt(key, prior.Value);
                else PlayerPrefs.DeleteKey(key);
            }
        }

        [UnityTest]
        public IEnumerator ActiveRaviPickupAutomaticallyRendersOwnS3AndReleasesOnSwitch()
        {
            using var page = new Page(state =>
            {
                state.banners = state.banners.Append(new SummonBanner
                {
                    id = "ravi", featuredHero = "c1019", featuredArtifact = "efw01", bookmarksPerDraw = 5,
                    entries = Array.Empty<SummonEntry>()
                }).ToArray();
            });
            yield return null;
            var pickup = page.map.Require<GameButton>("iseria");
            Assert.That(pickup.IsInteractable(), Is.True);
            Assert.That(page.map.Require<GameObject>("upBackdrop").activeInHierarchy, Is.True);
            Assert.That(page.map.Require<RawImage>("upPortrait").texture, Is.InstanceOf<RenderTexture>());
            Assert.That(page.map.Require<Image>("iseriaPoster").sprite.name, Is.EqualTo("GachaC101901Banner"));
            Assert.That(page.map.Require<RawImage>("featuredBackdropImage").texture.name, Is.EqualTo("GachaC101901Bg"));
            var preview = page.map.Require<RawImage>("featuredSkillCanvas");
            Assert.That(preview.enabled, Is.False, "The featured hero's poster should appear first.");
            Assert.That(page.map.Require<Image>("artifactArt").sprite, Is.Not.Null);
            const string previewKey = "Summon.FeaturedSkillPreview";
            int? prior = PlayerPrefs.HasKey(previewKey) ? PlayerPrefs.GetInt(previewKey) : (int?)null;
            PlayerPrefs.SetInt(previewKey, 1);
            try
            {
                typeof(SummonWindowBinder).GetMethod("UpdateFeaturedSkill", Private).Invoke(page.binder, null);
                double deadline = Time.realtimeSinceStartupAsDouble + 8d;
                while (!preview.enabled && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    Canvas.ForceUpdateCanvases();
                    yield return null;
                }
                Assert.That(preview.enabled, Is.True, "The current Ravi UP must automatically start a live S3 preview.");
                var surface = preview.texture as RenderTexture;
                Assert.That(surface && surface.IsCreated(), Is.True);
                var camera = Resources.FindObjectsOfTypeAll<Camera>().Single(camera => camera.targetTexture == surface);
                Assert.That(camera.transform.parent.name,
                    Is.EqualTo(NodeLabel.Format("Offscreen skill preview c_ravi_skill_03")));
                var capture=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
                if(!string.IsNullOrEmpty(capture))
                {
                    Directory.CreateDirectory(capture);
                    for(int frame=0;frame<6;frame++)
                    {
                        yield return new WaitForSecondsRealtime(.5f);
                        var previous=RenderTexture.active;
                        var picture=new Texture2D(surface.width,surface.height,TextureFormat.RGB24,false);
                        try
                        {
                            RenderTexture.active=surface;
                            picture.ReadPixels(new Rect(0,0,surface.width,surface.height),0,0);picture.Apply();
                            File.WriteAllBytes(Path.Combine(capture,"RaviS3"+frame.ToString("00")+".png"),picture.EncodeToPNG());
                        }
                        finally{RenderTexture.active=previous;Object.Destroy(picture);}
                    }
                }
                page.map.Require<GameButton>("covenant").onClick.Invoke();
                yield return page.WaitForBanner();
                Assert.That(preview.enabled, Is.False);
                Assert.That(surface && surface.IsCreated(), Is.False, "Leaving the featured banner must immediately release its preview target.");
            }
            finally
            {
                if (prior.HasValue) PlayerPrefs.SetInt(previewKey, prior.Value);
                else PlayerPrefs.DeleteKey(previewKey);
            }
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator ResizeSmokeWaitsForTheRealWishlistCloseBeforeItsTenQuote()
        {
            using var page = new Page();
            using var probeLifetime = CancellationTokenSource.CreateLinkedTokenSource(page.scope.Token);
            var state = (SummonState)typeof(SummonWindowBinder).GetField("state", Private).GetValue(page.binder);
            state.bookmarks = 60;
            state.banners[0].bookmarksPerDraw = 5;
            typeof(SummonWindowBinder).GetMethod("RenderMain", Private).Invoke(page.binder, null);
            bool confirmationOpened = false;
            var confirmation = page.map.Require<GameObject>("confirmPanel");
            var realFade = WindowFade.ForPanels(page.scope.Token);
            async Task<bool> HoldConfirmationExit()
            {
                // Never send a draw: the regression ends as soon as the real quote opens.
                await Task.Delay(System.Threading.Timeout.Infinite, page.scope.Token);
                return false;
            }
            page.binder.FadePanel = (panel, visible) =>
            {
                if (panel == confirmation && visible) confirmationOpened = true;
                if (panel == confirmation && !visible) return HoldConfirmationExit();
                return realFade(panel, visible);
            };
            yield return null;
            page.map.Require<GameButton>("wish").onClick.Invoke();
            var wish = page.map.Require<GameObject>("wishPanel");
            Assert.That(wish.activeInHierarchy, Is.True);
            page.map.Require<GameButton>("wishClose").onClick.Invoke();
            Assert.That(wish.activeInHierarchy, Is.True, "The real close fade must still be in flight.");
            Assert.That((bool)typeof(SummonWindowBinder).GetField("busy", Private).GetValue(page.binder), Is.True);
            page.map.Require<GameButton>("ten").onClick.Invoke();
            Assert.That(confirmation.activeInHierarchy, Is.False,
                "A direct click during the real close is discarded by the production Binder.");
            var smokeType = typeof(AstralOath.Client.FoundationDemo.FoundationEntry).Assembly
                .GetType("AstralOath.Client.FoundationDemo.SummonPlayerSmoke", true);
            var method = smokeType.GetMethod("VerifyResultResizeAsync", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            var probe = (Task)method.Invoke(null, new object[] { page.map, probeLifetime.Token });
            Assert.That(probe.IsCompleted, Is.False,
                "The actual resize probe must wait for the closing wishlist, not fault on inactive confirmYes.");
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!confirmationOpened && !probe.IsCompleted && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(confirmationOpened, Is.True, probe.Exception?.ToString());
            Assert.That(wish.activeInHierarchy, Is.False);
            Assert.That(page.map.Require<GameText>("confirmCost").text, Is.EqualTo("50"));
            Assert.That(probe.IsFaulted, Is.False);
            probeLifetime.Cancel();
            deadline = Time.realtimeSinceStartup + 5f;
            while (!probe.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(probe.IsCompleted, Is.True, "Cancelling the diagnostic must end the actual probe.");
            Assert.That(probe.IsCanceled || probe.Exception?.GetBaseException() is OperationCanceledException, Is.True);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator SevenPortraitsMatchProjectedPixelsAndResizeFromNewCameraFrames()
        {
            using var page = new Page();
            yield return null;
            Canvas.ForceUpdateCanvases();
            foreach (float scale in new[] { 1f, 2f, .8f })
            {
                page.view.Root.transform.localScale = Vector3.one * scale;
                foreach (var image in Enumerable.Range(0, 7).Select(page.Image))
                    if (image.texture is RenderTexture old) Clear(old, Color.magenta);
                yield return null;
                yield return null;
                Canvas.ForceUpdateCanvases();
                for (int i = 0; i < 7; i++)
                {
                    var image = page.Image(i);
                    var surface = image.texture as RenderTexture;
                    Assert.That(surface && surface.IsCreated(), Is.True, "Seven-person page must own a live camera surface.");
                    var corners = new Vector3[4]; image.rectTransform.GetWorldCorners(corners);
                    int projected = Mathf.RoundToInt(Mathf.Max(Vector3.Distance(corners[0], corners[1]), Vector3.Distance(corners[0], corners[3])));
                    int expected = Mathf.Clamp(Mathf.Max(480, projected), 1, Mathf.Min(4096, SystemInfo.maxTextureSize));
                    Assert.That(surface.width, Is.EqualTo(expected).Within(1), $"Portrait {i}: fixed 480-pixel surfaces upscale the source at scale {scale}.");
                    Assert.That(surface.height, Is.EqualTo(surface.width));
                    var pixels = Sample(surface);
                    Assert.That(pixels.Any(color => color.a > 20 && (color.r < 230 || color.g > 20 || color.b < 230)), Is.True,
                        "Resize must render the source skeleton; copying an old surface is not new detail.");
                }
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator RosterIdleAdvancesOnlyWhileVisibleAndClosingReleasesEverySurface()
        {
            using var page = new Page();
            yield return null;
            Canvas.ForceUpdateCanvases();
            var portraits = page.Portraits;
            var camera = CameraFor(page.Image(0));
            var mesh = camera.transform.parent.GetComponentInChildren<MeshFilter>().sharedMesh;
            var before = mesh.vertices;
            yield return new WaitForSecondsRealtime(.25f);
            Canvas.ForceUpdateCanvases();
            Assert.That(mesh.vertices.SequenceEqual(before), Is.False, "The reference roster blinks and breathes; its idle must advance.");

            page.map.Require<GameObject>("mainPage").SetActive(false);
            yield return null;
            Canvas.ForceUpdateCanvases();
            var hidden = mesh.vertices;
            yield return new WaitForSecondsRealtime(.15f);
            Canvas.ForceUpdateCanvases();
            Assert.That(mesh.vertices.SequenceEqual(hidden), Is.True, "Hidden rosters must stop updating.");
            Assert.That(Enumerable.Range(0, 7).Select(i => CameraFor(page.Image(i))).All(item => !item.gameObject.activeInHierarchy), Is.True,
                "A hidden main page must not keep seven offscreen cameras drawing.");
            page.map.Require<GameObject>("mainPage").SetActive(true);
            yield return new WaitForSecondsRealtime(.15f);
            Canvas.ForceUpdateCanvases();
            Assert.That(mesh.vertices.SequenceEqual(hidden), Is.False, "Returning to the pool must resume its original idle.");
            var surfaces = Enumerable.Range(0, 7).Select(i => page.Image(i).texture as RenderTexture).ToArray();
            var cameras = Enumerable.Range(0, 7).Select(i => CameraFor(page.Image(i))).ToArray();
            page.scope.Dispose();
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.That(surfaces.All(surface => !surface), Is.True, "Closing must release all seven render targets.");
            Assert.That(cameras.All(item => !item), Is.True, "Closing must release all seven cameras and stop its canvas callbacks.");
        }

        [UnityTest]
        public IEnumerator RosterNamesUseTheOriginalLocalTenDegreeSlant()
        {
            using var page = new Page();
            yield return null;
            Canvas.ForceUpdateCanvases();
            for (int i = 0; i < 7; i++)
            {
                var label = page.map.Require<GameText>("wishHero" + i + "Name");
                label.ForceMeshUpdate();
                var glyph = label.textInfo.characterInfo.Take(label.textInfo.characterCount).First(item => item.isVisible);
                float shear = (glyph.topLeft.x - glyph.bottomLeft.x) / (glyph.topLeft.y - glyph.bottomLeft.y);
                Assert.That(shear, Is.EqualTo(.18f).Within(.01f), "The source uses a local 10-degree skew, not the shared font's 35% italic shear.");
                Assert.That(label.fontStyle.HasFlag(TMPro.FontStyles.Bold), Is.False);
                Assert.That(label.font.italicStyle, Is.EqualTo(35), "Do not alter the shared main font to fix only this roster.");
            }
        }

        [UnityTest]
        public IEnumerator OtherStaticPortraitsKeepTheirOriginalBudget()
        {
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Unchanged static list budget"), typeof(Canvas));
            var image = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Static portrait"), typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(canvas.transform, false);
            image.rectTransform.sizeDelta = Vector2.one * 1200;
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            try
            {
                using var portrait = new HeroRosterPortrait(image, 480, animated: false, positionOffset: 12500);
                Assert.That(portrait.ShowSource(global::AstralOath.Editor.TestCharacterArt.Source(art.heroes[0].id)), Is.True);
                yield return null; portrait.Tick();
                Assert.That(image.texture.width, Is.EqualTo(480), "A large summon fix must not silently upscale all static list cards.");
            }
            finally { Object.Destroy(canvas); }
        }

        private static Camera CameraFor(RawImage image) => Resources.FindObjectsOfTypeAll<Camera>().Single(camera => camera.targetTexture == image.texture);
        private static void Clear(RenderTexture surface, Color color)
        {
            var prior = RenderTexture.active;
            try { RenderTexture.active = surface; GL.Clear(true, true, color); }
            finally { RenderTexture.active = prior; }
        }
        private static Color32[] Sample(Texture surface)
        {
            var prior = RenderTexture.active;
            var reduced = RenderTexture.GetTemporary(48, 48, 0);
            var texture = new Texture2D(48, 48, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(surface, reduced); RenderTexture.active = reduced;
                texture.ReadPixels(new Rect(0, 0, 48, 48), 0, 0); return texture.GetPixels32();
            }
            finally { RenderTexture.active = prior; RenderTexture.ReleaseTemporary(reduced); Object.Destroy(texture); }
        }
    }
}
#endif
