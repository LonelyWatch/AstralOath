#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed partial class HeroInventoryOnlineTests
    {
        [UnityTest]
        public IEnumerator UncertainImprintReceiptInvalidatesTheRoster()
        {
            foreach (var action in new[] { "imprint", "imprintSwitch", "imprintUnlock" })
            foreach (var status in new[] { HttpStatusCode.RequestTimeout, HttpStatusCode.BadGateway, HttpStatusCode.Conflict })
            {
                yield return VerifyRosterRefresh(action, status, status==HttpStatusCode.Conflict ? 0 : 1);
            }
        }

        private sealed class LostImprintReceipt : HttpMessageHandler
        {
            public HttpStatusCode Status;
            public int Posts;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                if(request.Method==HttpMethod.Post) Posts++;
                return Task.FromResult(new HttpResponseMessage(Status) { Content=new StringContent("{}") });
            }
        }

        private IEnumerator VerifyRosterRefresh(string action, HttpStatusCode status, int expected)
        {
            var wire=new LostImprintReceipt { Status=status };
            using var api=new HeroInventoryApi(new Uri("http://127.0.0.1:1"), _=>Task.FromResult("test"), default);
            var client=typeof(HeroInventoryApi).GetField("http", BindingFlags.Instance | BindingFlags.NonPublic);
            ((HttpClient)client.GetValue(api)).Dispose();
            client.SetValue(api,new HttpClient(wire));
            int changes=0;
            api.GrowthChanged+=()=>changes++;
            var cmd=new HeroGrowthCommand { action=action, requestId=Guid.NewGuid().ToString("N") };
            var operation=api.ApplyGrowthAsync("one",cmd,default);
            while (!operation.IsCompleted) yield return null;
            Assert.That(operation.Exception,Is.Not.Null);
            Assert.That(wire.Posts,Is.EqualTo(1));
            Assert.That(changes,Is.EqualTo(expected));
        }

        [Test]
        public void CatalogImprintFollowsTheRequestedHeroInstance()
        {
            var render = typeof(HeroInformationBinder).GetMethod("PaintCatalogImprint", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(render, Is.Not.Null, "Instance imprint state must override the template's locked placeholder.");
            var hero = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<HomeHeroArt>(
                "Assets/Game/Modules/Home/Configs/HomeHeroArt.asset").heroes.Single(h => h.id == "c1017");
            var focus = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<Sprite>(
                "Assets/Game/Common/Res/Textures/Formation/Controls/HeroDediType2.png");
            var root = UnityEngine.Object.Instantiate(global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HeroInformation.prefab"));
            try
            {
                var map = root.GetComponent<BindingMap>();
                var mark = map.Require<UnityEngine.UI.Image>("imprintFormation");
                var padlock = mark.transform.parent.Find("LockedImprint").gameObject;
                var line = map.Require<GameText>("imprintLabel");
                void Show(int rank, bool self) => render.Invoke(null, new object[] { map, hero, new InventoryText(), rank, self, focus });
                Show(2, false);
                Assert.That(padlock.activeSelf, Is.False);
                Assert.That(mark.sprite, Is.EqualTo(hero.imprintFormation));
                Assert.That(line.text, Is.EqualTo("防御力 +6%"));
                Show(2, true);
                Assert.That(mark.sprite, Is.EqualTo(focus));
                Assert.That(line.text, Is.EqualTo("生命值 +9%"));
                Show(0, false);
                Assert.That(padlock.activeSelf, Is.True);
                Assert.That(mark.sprite, Is.EqualTo(hero.imprintFormation));
                Assert.That(line.text, Does.Contain("home.catalog.imprint.bonus"));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        // 受控 HTTP 回执，消耗成功时才修改服务端报价，便于检查等待期间的操作锁。
        sealed class ImprintWire : HttpMessageHandler
        {
            public readonly HeroInventoryItem Hero = new HeroInventoryItem
                { instanceId = "training", templateId = "c1095", level = 49, stars = 5 };
            public readonly HeroInventoryItem Copy = new HeroInventoryItem
                { instanceId = "duplicate", templateId = "c1095", level = 1, stars = 5, canTransfer = true };
            public readonly TaskCompletionSource<bool> Accept = new();
            public JObject Request;
            public int Writes;
            public bool EnableEffects, EnableMaterials;
            public HeroInventorySnapshot Heroes => new HeroInventorySnapshot
                { heroes = new[] { Hero, Copy }, used = 2, capacity = 100 };

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                if (request.Method == HttpMethod.Post)
                {
                    Request = JObject.Parse(await request.Content.ReadAsStringAsync());
                    ++Writes;
                    using var cancelled = token.Register(() => Accept.TrySetCanceled());
                    await Accept.Task;
                }
                bool done = Writes > 0;
                string json;
                if (request.RequestUri.AbsolutePath.EndsWith("/growth", StringComparison.Ordinal))
                {
                    var quote = JObject.Parse(JsonUtility.ToJson(new TrainingReply().State));
                    quote["imprintSourceGold"] = 1200;
                    quote["imprintRank"] = EnableEffects || done ? 1 : 0;
                    if (EnableMaterials)
                    {
                        quote["items"] = new JArray(new JObject
                        {
                            ["itemId"] = "imprintSlate", ["action"] = "imprint", ["name"] = "未知的石板",
                            ["icon"] = "imprintSlate", ["quantity"] = done ? 1 : 2, ["gold"] = 600, ["rarity"] = 5
                        });
                    }
                    if (EnableEffects)
                    {
                        quote["imprintUnlocked"] = done;
                        quote["imprintSelf"] = Writes == 1;
                        quote["items"] = new JArray(new JObject
                        {
                            ["itemId"] = "potentialShard", ["action"] = "imprintUnlock", ["name"] = "潜能开发碎片",
                            ["icon"] = "ma_devotion1", ["quantity"] = done ? 0 : 1, ["rarity"] = 4
                        });
                    }
                    quote["imprintSources"] = done ? new JArray() : new JArray(Copy.instanceId);
                    json = quote.ToString();
                }
                else
                {
                    var roster = Heroes;
                    if (done) { roster.heroes = new[] { Hero }; roster.used = 1; }
                    json = JsonUtility.ToJson(roster);
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
            }
        }

        Task<BindingMap> OpenImprintWindow(ImprintWire wire, HeroInventoryApi api, BindingScope scope)
        {
            var field = typeof(HeroInventoryApi).GetField("http", BindingFlags.Instance | BindingFlags.NonPublic);
            ((HttpClient)field.GetValue(api)).Dispose();
            field.SetValue(api, new HttpClient(wire));
            var art = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<RookieRewardArt>(
                "Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
            return OpenArtifactWindow(true, scope, api, null, null, initialHeroes: wire.Heroes,
                onCreated: binder => binder.ExtraItemIcon = art.Icon);
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator MemoryPageConsumesOnlyTheQuotedItemAndQuantity()
        {
            using var scope = new BindingScope(default);
            using var api = new HeroInventoryApi(new Uri("http://127.0.0.1:1"), _ => Task.FromResult("test"), scope.Token);
            var wire = new ImprintWire { EnableMaterials = true };
            wire.Accept.TrySetResult(true);
            var open = OpenImprintWindow(wire, api, scope);
            yield return Wait(() => open.IsCompleted, "Hero window");
            var roster = open.GetAwaiter().GetResult();
            Transform Find(string name) => roster.GetComponentsInChildren<Transform>()
                .FirstOrDefault(node => node.name == NodeLabel.Format(name));
            GameButton Button(string name) => Find(name)?.GetComponentInChildren<GameButton>();
            void Tap(string name) => Click(Button(name), name);
            Click(roster, "growthHeroTab");
            yield return Wait(() => roster.Require<GameText>("heroGrowthXp").text.Length > 0, "Overview");
            Click(roster, "growthOpenimprint");
            yield return Wait(() => Button("MemorySource0") && Button("MemorySource0").IsInteractable(), "Source");
            Tap("MemorySource0");
            Tap("MemoryMode");
            Assert.That(Button("MemorySubmit").IsInteractable(), Is.False, "A hero must never mix with an item.");
            Assert.That(Find("MemoryCost").GetComponent<GameText>().text, Is.EqualTo("0"));
            Tap("MemoryMaterial0");
            Assert.That(Find("MemoryCost").GetComponent<GameText>().text, Is.EqualTo("600"));
            Tap("MemoryMaterial0");
            Assert.That(Button("MemoryMaterial0").IsInteractable(), Is.False, "Stock limit");
            Assert.That(Find("MemoryCost").GetComponent<GameText>().text, Is.EqualTo("1,200"));
            Tap("MemoryWithdraw");
            Assert.That(Find("MemoryCost").GetComponent<GameText>().text, Is.EqualTo("600"));
            Assert.That(Find("MemoryQuantity").GetComponent<GameText>().text, Does.Contain("× 1"));
            yield return new WaitForSecondsRealtime(.35f);
            yield return Capture("MemoryMaterial", 2464, 1200);
            Tap("MemorySubmit");
            var prompt = roster.Require<BindingMap>("transferQuestion");
            var yes = prompt.Require<GameButton>("confirm");
            yield return Wait(() => yes.gameObject.activeInHierarchy && yes.IsInteractable(), "Confirm");
            Click(yes, "Confirm");
            yield return Wait(() => Button("MemoryDismiss") && Button("MemoryDismiss").IsInteractable(), "Result");
            Assert.That(wire.Writes, Is.EqualTo(1));
            Assert.That((string)wire.Request["itemId"], Is.EqualTo("imprintSlate"));
            Assert.That((int)wire.Request["quantity"], Is.EqualTo(1));
            Assert.That((int)wire.Request["expectedCost"], Is.EqualTo(600));
            Assert.That(wire.Request["sourceInstanceIds"]?.HasValues ?? false, Is.False);
        }

        // 无参数。返回 IEnumerator，模拟名册比养成状态旧一档，检查同一英雄的最新刻印可解锁。
        [UnityTest, Timeout(30000)]
        public IEnumerator MemoryEffectQuoteRefreshesAnOlderSelection()
        {
            using var scope = new BindingScope(default);
            using var api = new HeroInventoryApi(new Uri("http://127.0.0.1:1"), _ => Task.FromResult("test"), scope.Token);
            var wire = new ImprintWire { EnableEffects = true };
            var open = OpenImprintWindow(wire, api, scope);
            yield return Wait(() => open.IsCompleted, "Hero window");
            var roster = open.GetAwaiter().GetResult();
            var growth = roster.Require<BindingMap>("growth");
            yield return Wait(() => roster.Require<GameText>("heroGrowthXp").text.Length > 0, "Read the newer growth quote");
            Click(roster, "growthInspectImprint");
            yield return Wait(() => growth.Require<GameObject>("imprintModal").GetComponent<CanvasGroup>().alpha > .99f, "Effects");
            var self = roster.GetComponentsInChildren<GameButton>().Single(x => x.name == "MemorySelf");
            Assert.That(self.IsInteractable(), Is.True, "B rank is eligible for unlock despite the older roster.");
            Assert.That(growth.Require<GameObject>("releaseRow0").GetComponent<UnityEngine.UI.Image>().enabled, Is.True);
            Assert.That(wire.Hero.imprintRank, Is.EqualTo(1));
            Assert.That(wire.Copy.imprintRank, Is.Zero);
            Assert.That(wire.Writes, Is.Zero);
            yield return Capture("UpdatedImprintQuote", 1920, 1080);
        }

        // 无参数。返回 IEnumerator，核对升级页徽记，已刻印且自身选项未解锁时不叠加零档白锁。
        [UnityTest, Timeout(30000)]
        public IEnumerator MemoryUnlockedRankHidesTrainingLock()
        {
            using var scope = new BindingScope(default);
            using var api = new HeroInventoryApi(new Uri("http://127.0.0.1:1"), _ => Task.FromResult("test"), scope.Token);
            var wire = new ImprintWire { EnableEffects = true };
            wire.Hero.imprintRank = 1;
            var open = OpenImprintWindow(wire, api, scope);
            yield return Wait(() => open.IsCompleted, "Hero window");
            var roster = open.GetAwaiter().GetResult();
            var growth = roster.Require<BindingMap>("growth");
            Click(roster, "growthHeroTab");
            yield return Wait(() => roster.Require<GameText>("heroGrowthXp").text.Length > 0, "Overview");
            Click(roster, "growthOpenlevel");
            yield return Wait(() => growth.Require<GameObject>("page").GetComponent<CanvasGroup>().alpha > .99f, "Level");
            var icon = growth.Require<UnityEngine.UI.Image>("trainingImprint");
            var badge = icon.transform.parent.Find(NodeLabel.Path("Memory imprint lock"));
            Assert.That(icon.gameObject.activeInHierarchy && icon.enabled, Is.True);
            Assert.That(badge, Is.Not.Null);
            Assert.That(badge.gameObject.activeSelf, Is.False);
            yield return Capture("TrainingImprint", 1920, 1080);
        }

        // 无参数。返回 IEnumerator，验证材料页等待服务端回执后才更新战斗力和攻击，并支持切回开放型。
        [UnityTest, Timeout(30000)]
        public IEnumerator MemoryPageUpdatesCurrentStatsOnModeSwitch()
        {
            using var scope = new BindingScope(default);
            using var api = new HeroInventoryApi(new Uri("http://127.0.0.1:1"), _ => Task.FromResult("test"), scope.Token);
            var wire = new ImprintWire { EnableEffects = true };
            wire.Hero.imprintRank = 1;
            var open = OpenImprintWindow(wire, api, scope);
            yield return Wait(() => open.IsCompleted, "Hero window");
            var roster = open.GetAwaiter().GetResult();
            var growth = roster.Require<BindingMap>("growth");
            GameButton Button(string name) => roster.GetComponentsInChildren<GameButton>().FirstOrDefault(x => x.name == name);
            string Value(int i) => roster.GetComponentsInChildren<GameText>().Single(x => x.name == "StatValue" + i).text;
            Click(roster, "growthHeroTab");
            yield return Wait(() => roster.Require<GameText>("heroGrowthXp").text.Length > 0, "Overview");
            Click(roster, "growthOpenimprint");
            yield return Wait(() => Button("MemoryInspect") && Button("MemoryInspect").IsInteractable(), "Memory page");
            string power = Value(0), attack = Value(1);
            Click(Button("MemoryInspect"), "Open effects");
            yield return Wait(() => Button("MemorySelf") && Button("MemorySelf").IsInteractable(), "Unlock");
            Click(Button("MemorySelf"), "Unlock");
            var question = roster.GetComponentsInChildren<BindingMap>(true).Single(x => x.name == "ImprintUnlockQuestion");
            yield return Wait(() => question.Require<GameButton>("confirm").gameObject.activeInHierarchy &&
                question.Require<GameButton>("confirm").IsInteractable(), "Confirm");
            Click(question, "confirm");
            yield return Wait(() => wire.Writes == 1, "Unlock request");
            Assert.That(Value(0), Is.EqualTo(power));
            Assert.That(Value(1), Is.EqualTo(attack));
            wire.Accept.TrySetResult(true);
            yield return Wait(() => Button("MemoryRelease").IsInteractable(), "Unlock receipt");
            Assert.That(Value(0), Is.Not.EqualTo(power), "Combat power must include the applied focus effect.");
            Assert.That(Value(1), Is.Not.EqualTo(attack), "The fixture hero gains attack from focus.");
            Assert.That(Value(0), Is.EqualTo(growth.Require<GameText>("powerValues").text));
            Assert.That(Value(1), Is.EqualTo(growth.Require<GameText>("statBefore1").text));
            Click(Button("MemoryRelease"), "Switch to release");
            yield return Wait(() => wire.Writes == 2 && Button("MemorySelf").IsInteractable(), "Switch receipt");
            Assert.That(Value(0), Is.EqualTo(power));
            Assert.That(Value(1), Is.EqualTo(attack));
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator MemoryEffectsUnlockOnceAndSwitchFreely()
        {
            using var scope = new BindingScope(default);
            using var api = new HeroInventoryApi(new Uri("http://127.0.0.1:1"), _ => Task.FromResult("test"), scope.Token);
            var wire = new ImprintWire { EnableEffects = true };
            wire.Accept.TrySetResult(true);
            JsonUtility.FromJsonOverwrite("{\"imprintRank\":1}", wire.Hero);
            var open = OpenImprintWindow(wire, api, scope);
            yield return Wait(() => open.IsCompleted, "Hero window");
            var roster = open.GetAwaiter().GetResult();
            var growth = roster.Require<BindingMap>("growth");
            var original = roster.Require<BindingMap>("transferQuestion");
            GameButton Action(string name) => roster.GetComponentsInChildren<GameButton>().FirstOrDefault(x => x.name == name);
            bool Ready(string name) => Action(name) && Action(name).IsInteractable();
            Click(roster, "growthInspectImprint");
            yield return Wait(() => growth.Require<GameObject>("imprintModal").GetComponent<CanvasGroup>().alpha > .99f, "Effects");
            Assert.That(Action("MemorySelf"), Is.Not.Null);
            yield return Wait(() => Ready("MemorySelf"), "Unlock");
            Assert.That(Ready("MemoryRelease"), Is.False);
            var effectScroll = growth.Require<UnityEngine.UI.ScrollRect>("imprintScroll");
            var card = (RectTransform)effectScroll.transform.parent.parent;
            Assert.That(card.rect.width / card.rect.height, Is.EqualTo(620f / 505).Within(.015f));
            var originalButton = original.Require<GameButton>("confirm");
            var originalBounds = (RectTransform)originalButton.transform;
            var originalSize = originalBounds.sizeDelta;
            var originalPosition = originalBounds.anchoredPosition;
            var originalSkin = originalButton.image.sprite;
            yield return Capture("MemoryBeforeUnlock", 2464, 1200);
            Click(Action("MemorySelf"), "Unlock preview");
            var prompt = roster.GetComponentsInChildren<BindingMap>(true).Single(x => x.name == "ImprintUnlockQuestion");
            var confirm = prompt.Require<GameButton>("confirm");
            var bounds = (RectTransform)confirm.transform;
            yield return Wait(() => prompt.Require<GameButton>("cancel").gameObject.activeInHierarchy &&
                prompt.Require<GameButton>("cancel").IsInteractable(), "Prompt");
            yield return new WaitForSecondsRealtime(.35f);
            yield return Capture("MemoryUnlock", 2464, 1200);
            var badge = Action("MemorySelf").transform.Find("BadgeCount");
            Assert.That(badge, Is.Not.Null, "Locked focus displays the required shard count.");
            Assert.That(badge.GetComponent<GameText>().text, Is.EqualTo("1"));
            var cost = confirm.GetComponentsInChildren<GameText>().Single(x => x.name == "UnlockCost");
            Assert.That(cost.text, Is.EqualTo("1"));
            var icon = confirm.GetComponentsInChildren<UnityEngine.UI.Image>().Single(x => x.name == "UnlockPrice");
            Assert.That(icon.sprite, Is.SameAs(Action("MemorySelf").transform.Find("Badge").GetComponent<UnityEngine.UI.Image>().sprite));
            var green = roster.Require<BindingMap>("gearBrowser").Require<GameButton>("manageConfirm");
            Assert.That(confirm.image.sprite, Is.SameAs(green.image.sprite));
            Assert.That(confirm.spriteState.pressedSprite, Is.SameAs(green.spriteState.pressedSprite));
            Assert.That(bounds.rect.width, Is.GreaterThan(((RectTransform)prompt.Require<GameButton>("cancel").transform).rect.width));
            Click(prompt, "cancel");
            yield return Wait(() => !prompt.gameObject.activeInHierarchy, "Cancel");
            Assert.That(Vector2.Distance(originalBounds.sizeDelta, originalSize), Is.LessThan(.001f));
            Assert.That(Vector2.Distance(originalBounds.anchoredPosition, originalPosition), Is.LessThan(.001f));
            Assert.That(originalButton.image.sprite, Is.SameAs(originalSkin));
            Assert.That(original.Require<GameText>("confirmLabel").gameObject.activeSelf, Is.True);
            Assert.That(wire.Writes, Is.Zero);
            Click(Action("MemorySelf"), "Unlock preview");
            yield return Wait(() => prompt.Require<GameButton>("confirm").gameObject.activeInHierarchy &&
                prompt.Require<GameButton>("confirm").IsInteractable(), "Confirm");
            Click(prompt, "confirm");
            yield return Wait(() => wire.Writes == 1 && Ready("MemoryRelease"), "Unlock receipt");
            Assert.That((string)wire.Request["action"], Is.EqualTo("imprintUnlock"));
            Assert.That(Ready("MemorySelf"), Is.False);
            Assert.That(badge.gameObject.activeSelf, Is.False, "Free switching must not display any cost.");
            yield return Capture("MemorySelf", 2464, 1200);
            Click(Action("MemoryRelease"), "Free switch");
            yield return Wait(() => wire.Writes == 2 && Ready("MemorySelf"), "Free switch receipt");
            Assert.That((string)wire.Request["action"], Is.EqualTo("imprintSwitch"));
            Assert.That((bool)wire.Request["imprintSelf"], Is.False);
            Assert.That(Ready("MemoryRelease"), Is.False);
            yield return Capture("MemoryRelease", 2464, 1200);
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator MemoryPagePreviewsRemovesConfirmsAndWaitsForTheReceipt()
        {
            using var scope = new BindingScope(default);
            using var api = new HeroInventoryApi(new Uri("http://127.0.0.1:1"), _ => Task.FromResult("test"), scope.Token);
            var wire = new ImprintWire();
            var open = OpenImprintWindow(wire, api, scope);
            yield return Wait(() => open.IsCompleted, "Hero window");
            var roster = open.GetAwaiter().GetResult();
            var growth = roster.Require<BindingMap>("growth");
            Transform Find(string name) => roster.GetComponentsInChildren<Transform>()
                .FirstOrDefault(node => node.name == NodeLabel.Format(name));
            GameButton Button(string name) => Find(name)?.GetComponentInChildren<GameButton>();
            void Tap(string name) => Click(Button(name), name);

            Click(roster, "growthHeroTab");
            yield return Wait(() => roster.Require<GameText>("heroGrowthXp").text.Length > 0, "Overview");
            Click(roster, "growthOpenimprint");
            yield return Wait(() => growth.Require<GameObject>("page").activeInHierarchy ||
                growth.Require<GameObject>("imprintModal").activeInHierarchy, "Memory page");
            Assert.That(growth.Require<GameObject>("page").activeInHierarchy, Is.True,
                "The growth action must open the material selector, independently of the effect inspector.");
            yield return Wait(() => Button("MemorySource0") && Button("MemorySource0").IsInteractable(), "Source");
            Assert.That(Button("MemorySubmit").IsInteractable(), Is.False);
            Tap("MemorySource0");
            Assert.That(Find("MemoryCost").GetComponent<GameText>().text, Is.EqualTo("1,200"));
            Assert.That(Find("MemoryBeforeValue").GetComponent<GameText>().text, Does.Contain("+0%"));
            Assert.That(Find("MemoryAfterValue").GetComponent<GameText>().text, Does.Contain("5%"));
            Assert.That(Button("MemorySource0").IsInteractable(), Is.False);
            yield return Wait(() => growth.Require<GameObject>("page").GetComponent<CanvasGroup>().alpha > .999f, "Page visible");
            yield return Capture("MemoryPreview", 2464, 1200);
            Tap("MemoryChosen0");
            Assert.That(Button("MemorySubmit").IsInteractable(), Is.False);
            Assert.That(Find("MemoryCost").GetComponent<GameText>().text, Is.EqualTo("0"));
            Tap("MemorySource0");
            Tap("MemorySubmit");
            var prompt = roster.Require<BindingMap>("transferQuestion");
            yield return Wait(() => prompt.Require<GameButton>("cancel").IsInteractable() &&
                prompt.Require<GameButton>("cancel").gameObject.activeInHierarchy, "Cancel");
            Click(prompt, "cancel");
            yield return Wait(() => Button("MemorySubmit").IsInteractable(), "Cancel consumed no materials");
            Assert.That(wire.Writes, Is.Zero);
            Tap("MemorySubmit");
            var yes = prompt.Require<GameButton>("confirm");
            yield return Wait(() => yes.gameObject.activeInHierarchy && yes.IsInteractable(), "Confirm");
            Click(yes, "Confirm");
            yes.onClick.Invoke();
            yield return Wait(() => wire.Writes > 0, "Request");
            Assert.That(wire.Writes, Is.EqualTo(1));
            Assert.That((string)wire.Request["action"], Is.EqualTo("imprint"));
            Assert.That((int)wire.Request["expectedCost"], Is.EqualTo(1200));
            Assert.That(wire.Request["sourceInstanceIds"].Values<string>(), Is.EqualTo(new[] { "duplicate" }));
            Assert.That(Find("MemoryResult"), Is.Null);
            wire.Accept.TrySetResult(true);
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR")))
            {
                yield return Wait(() => Find("MemoryLight"), "Material animation");
                var start = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - start < .56f) yield return null;
                yield return Capture("MemoryFlight", 2464, 1200);
                while (Time.realtimeSinceStartup - start < 1.5f) yield return null;
                yield return Capture("MemoryFlash", 2464, 1200);
            }
            yield return Wait(() => Button("MemoryDismiss") && Button("MemoryDismiss").IsInteractable(), "Result");
            Assert.That(Find("ResultFromValue").GetComponent<GameText>().text, Is.EqualTo("无刻印记忆"));
            Assert.That(Find("ResultToValue").GetComponent<GameText>().rectTransform.anchoredPosition.x, Is.GreaterThan(75));
            Assert.That(Find("MemoryCost").GetComponent<GameText>().text, Is.EqualTo("0"));
            Assert.That(Find("MemoryHint").GetComponent<GameText>().text, Is.Empty);
            yield return Capture("MemoryResult", 2464, 1200);
            Tap("MemoryDismiss");
            yield return Wait(() => !Find("MemoryResult"), "Dismissed");
            Assert.That(Find("MemorySource0"), Is.Null);
            Assert.That(Button("MemorySubmit").IsInteractable(), Is.False);
            Click(growth, "back");
            yield return Wait(() => !growth.Require<GameObject>("page").activeSelf, "Growth closed");
            Assert.That(Find("MemoryPage"), Is.Null);
        }
    }
}
#endif
