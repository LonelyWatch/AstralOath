#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.Home;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class GmVisualProbe
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        sealed class Catalog : HttpMessageHandler
        {
            internal string[] Heroes, Artifacts;
            internal readonly string[] Equipment = { "training_speed_weapon", "training_critical_weapon" };
            internal readonly Dictionary<string, int> Owned = new Dictionary<string, int>();
            internal readonly HashSet<string> Requests = new HashSet<string>();
            internal const int MaxStage = 200;
            internal int TowerStage = 130, HeroGrants, TowerWrites;
            internal JObject LastAction;
            internal Catalog(string[] heroes, string[] artifacts)
            {
                Heroes = heroes; Artifacts = artifacts;
                for (int i = 0; i < heroes.Length; i++) Owned["hero/" + heroes[i]] = i % 4;
                foreach (string id in artifacts) Owned["artifact/" + id] = 2;
                foreach (string id in Equipment) Owned["equipment/" + id] = 1;
            }
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (request.Method == HttpMethod.Post)
                {
                    LastAction = JObject.Parse(await request.Content.ReadAsStringAsync());
                    string id = (string)LastAction["requestId"], kind = (string)LastAction["action"], key = (string)LastAction["key"];
                    int count = (int)LastAction["value"];
                    if (Requests.Add(id))
                    {
                        if (kind == "towerSkip") { Assert.That(key, Is.EqualTo("stage")); Assert.That(count, Is.InRange(1, MaxStage)); TowerStage = Math.Max(TowerStage, count); TowerWrites++; }
                        else { Assert.That(kind, Is.EqualTo("hero")); Owned[kind + "/" + key] += count; HeroGrants++; }
                    }
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonConvert.SerializeObject(new
                {
                    playerId = "local-visual-fixture", realmId = "undying-memory", heroes = Heroes, artifacts = Artifacts, equipment = Equipment,
                    resources = new[] { new { key = "gold", value = 12000, name = "金币", icon = "token_gold", rarity = 1 },
                        new { key = "skystones", value = 800, name = "天空石", icon = "token_crystal", rarity = 1 },
                        new { key = "ma_m8011", value = 0, name = "初始企鹅", icon = "icon_ma_m8011", rarity = 2 },
                        new { key = "ma_m8021", value = 0, name = "老练企鹅", icon = "icon_ma_m8021", rarity = 3 },
                        new { key = "ma_m8031", value = 0, name = "传说企鹅", icon = "icon_ma_m8031", rarity = 4 } },
                    towerStage = TowerStage, towerMaxStage = MaxStage,
                    owned = Owned.Select(pair => new { kind = pair.Key.Split('/')[0], key = pair.Key.Split('/')[1], count = pair.Value })
                })) };
            }
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator RealItemCardCatalogAndTowerUnlockAtThreeRatios()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_GM_USABILITY_CAPTURE");
            Assert.That(output, Is.Not.Null.And.Not.Empty, "Use a fresh D: artifact folder for the visual evidence.");
            Assert.That(Path.GetFullPath(output).StartsWith("D:\\", StringComparison.OrdinalIgnoreCase), Is.True);
            Assert.That(Directory.Exists(output), Is.False, "Preserve previous evidence; this capture folder must be fresh.");
            Directory.CreateDirectory(output);
            var art = Assets.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var artifact = Assets.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var inventory = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var source = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/FoundationDemo/Res/Prefab/DevelopmentGmWindow.prefab");
            var labels = JObject.Parse(Assets.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json").text)["rows"].ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            var locale = new LocaleService(new Dictionary<string, IReadOnlyDictionary<string, string>> { ["zh-Hans"] = labels }, "zh-Hans", "ja", "ja");
            string[] heroes = art.heroes.Take(40).Select(hero => hero.id).ToArray();
            string[] artifacts = JObject.Parse(Assets.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Home/Configs/ArtifactCatalog.json").text)["templates"].Select(row => (string)row["id"]).ToArray();
            Assert.That(heroes.Length, Is.EqualTo(40));
            var proof = new AnchorRenderScope.Proof { phase = "CardGrid", prefabGuid = UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(source)),
                method = "Actual GM prefab/Binder/WindowCoordinator; real Home hero/artifact/inventory sprites and locale; local HttpMessageHandler only. No login, sockets, live accounts, database, reward claim or OS input. Tower response is a controlled fixture, not server-authority acceptance." };
            var observations = new JArray();
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(2464, 1200), new Vector2Int(1280, 1024) })
            {
                using var canvas = new AnchorRenderScope(size); canvas.Camera.enabled = false;
                using var owner = new BindingScope(CancellationToken.None);
                using var windows = new WindowCoordinator(owner.Token);
                using var handler = new Catalog(heroes, artifacts);
                using var api = new DevelopmentGmApi(new Uri("http://127.0.0.1:1"), _ => Task.FromResult("local-fixture"));
                var client = typeof(DevelopmentGmApi).GetField("http", Hidden); ((HttpClient)client.GetValue(api)).Dispose(); client.SetValue(api, new HttpClient(handler, false));
                GameObject host = null, events = null;
                try
                {
                    if (!EventSystem.current) events = new GameObject("GmVisualEvents", typeof(EventSystem));
                    host = Object.Instantiate(source, canvas.Root.transform, false);
                    foreach (var button in host.GetComponentsInChildren<GameButton>(true)) button.FeedbackSound = GameUiFeedback.Sound.Silent;
                    var map = host.GetComponent<BindingMap>(); var view = new DevelopmentGmWindow(); typeof(UIBaseView).GetMethod("Attach", Hidden).Invoke(view, new object[] { host });
                    string Name(string kind, string id) => kind == "hero" ? art.heroes.First(hero => hero.id == id).name : kind == "artifact" ? artifact.Find(id).template.Name :
                        locale.Resolve(id.Contains("_critical_") ? "home.gear.criticalSet" : "home.gear.speedSet") + GameText.Format(locale, "home.gear.title", locale.Resolve("home.gear.weapon"));
                    Sprite Artwork(string kind, string id)
                    {
                        if (kind == "artifact") return artifact.Find(id).combatIcon;
                        if (kind == "equipment") return inventory.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser").Require<Image>("icon_" + id).sprite;
                        return id == "token_gold" ? Assets.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/ItemIcon/TokenGold.png") : id == "token_crystal" ? Assets.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/ItemIcon/TokenCrystal.png") :
                            Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Inventory/Growth/" + SourceAssetKey.LabelFor(id) + ".png");
                    }
                    var binder = new DevelopmentGmWindowBinder(view, windows, api, locale, Name, () => { }, () => Task.CompletedTask);
                    binder.ConfigureArtwork(Artwork); binder.ConfigureCharacterArtwork(global::AstralOath.Editor.TestCharacterArt.Open(owner)); binder.Install(owner); canvas.Layer();
                    var page = windows.ShowPageAsync(_ => Task.CompletedTask); yield return Wait(() => page.IsCompleted); page.GetAwaiter().GetResult();
                    void Click(string key) => map.Require<GameButton>(key).onClick.Invoke();
                    GameButton[] Cards() => map.Require<ScrollRect>("items").content.GetComponentsInChildren<GameButton>().Where(button => button.gameObject.activeSelf).ToArray();
                    Click("entry"); yield return Wait(() => map.Require<GameObject>("panel").activeInHierarchy && Alpha(map.Require<GameObject>("panel").transform) > .99f && typeof(DevelopmentGmWindowBinder).GetField("snapshot", Hidden).GetValue(binder) != null);
                    map.Require<TMPro.TMP_InputField>("filter").text = "企鹅"; yield return Settle();
                    Assert.That(Cards().Length, Is.EqualTo(3)); Record("Penguins", true);
                    Click("inventory"); yield return Settle(); var cards = Cards(); Assert.That(cards.Length, Is.EqualTo(40)); cards[20].onClick.Invoke();
                    var scroll = map.Require<ScrollRect>("items"); scroll.verticalNormalizedPosition = .25f; yield return Settle(); Record("HeroesBeforeGrant", true);
                    Click("submit"); yield return Wait(() => handler.HeroGrants == 1); yield return Settle();
                    Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(.25f).Within(.01f)); Record("HeroesAfterGrant", true);
                    Click("artifact"); yield return Settle(); Record("Artifacts", true);
                    Click("equipment"); yield return Settle(); Record("Equipment", true);
                    Click("resources"); map.Require<TMPro.TMP_InputField>("filter").text = locale.Resolve("gm.towerStage"); yield return Settle();
                    Assert.That(Cards().Length, Is.EqualTo(1)); Cards()[0].onClick.Invoke(); map.Require<TMPro.TMP_InputField>("amount").text = Catalog.MaxStage.ToString(); yield return Settle(); Record("TowerBefore", false);
                    Click("submit"); yield return Wait(() => handler.TowerWrites == 1); yield return Settle();
                    Assert.That((string)handler.LastAction["action"], Is.EqualTo("towerSkip")); Assert.That(handler.TowerStage, Is.EqualTo(Catalog.MaxStage));
                    Assert.That(map.Require<GameText>("selection").text, Is.EqualTo(string.Format(locale.Resolve("gm.towerHint"), Catalog.MaxStage, Catalog.MaxStage))); Record("TowerAfter", false);
                    void Record(string state, bool pictures)
                    {
                        canvas.Layer(); var current = Cards();
                        Assert.That(current.All(button => Math.Abs(((RectTransform)button.transform).rect.width - ((RectTransform)button.transform).rect.height) < .1f), Is.True, state);
                        var icons = current.Select(button => button.transform.Find(NodeLabel.Path("ItemIcon")).GetComponent<Image>()).ToArray();
                        if (pictures) Assert.That(icons.All(image => image.gameObject.activeSelf && image.sprite), Is.True, "Every actual card has original artwork: " + state);
                        var frame = new AnchorRenderScope.Frame { width = size.x, height = size.y, state = state, crop = new Rect(0, 0, size.x, size.y) };
                        foreach (var card in current) canvas.Add(frame, card.GetComponentInChildren<GameText>().text, (RectTransform)card.transform);
                        canvas.Capture(frame, output, null); proof.frames.Add(frame); AnchorRenderScope.Save(output, proof);
                        observations.Add(new JObject { ["width"] = size.x, ["height"] = size.y, ["state"] = state, ["cards"] = current.Length,
                            ["scroll"] = map.Require<ScrollRect>("items").verticalNormalizedPosition, ["columns"] = current.Select(button => Mathf.RoundToInt(((RectTransform)button.transform).anchoredPosition.x)).Distinct().Count(),
                            ["realSprites"] = icons.Count(image => image.gameObject.activeSelf && image.sprite), ["selection"] = map.Require<GameText>("selection").text,
                            ["status"] = map.Require<GameText>("status").text });
                        File.WriteAllText(Path.Combine(output, "Observations.json"), observations.ToString());
                    }
                }
                finally
                {
                    try { windows.Dispose(); }
                    finally
                    {
                        owner.Dispose();
                        if (host) Object.DestroyImmediate(host);
                        if (events) Object.DestroyImmediate(events);
                    }
                }
            }
        }
        static IEnumerator Wait(Func<bool> ready)
        { float end = Time.realtimeSinceStartup + 6; while (!ready()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end)); yield return null; } }
        static IEnumerator Settle()
        { for (int i = 0; i < 3; i++) { Canvas.ForceUpdateCanvases(); yield return null; } }
        static float Alpha(Transform root)
        { float result = 1; foreach (var group in root.GetComponentsInParent<CanvasGroup>()) result *= group.alpha; return result; }
    }
}
#endif
