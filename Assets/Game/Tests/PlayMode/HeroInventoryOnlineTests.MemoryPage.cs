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

        // 无参数，返回 void。按录屏时间轴验证起飞前悬停、回摆和收束位置，不依赖测试机帧率。
        [Test]
        public void MemoryOfferingHoversThenSweepsToThePortraitAboveTheGrid()
        {
            var page = typeof(HeroInventoryBinder).GetNestedType("MemoryPage", BindingFlags.NonPublic);
            var flight = page.GetNestedType("OfferingFlight", BindingFlags.NonPublic);
            var method = flight.GetMethod("PositionAt", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, "The comet head and the whole trail must use the same time sampler.");
            var position = (Func<Vector2, float, Vector2>)method.CreateDelegate(typeof(Func<Vector2, float, Vector2>));
            var first = new Vector2(-171, -70);
            var last = new Vector2(191, -310);
            Assert.That(position(first, -.04f), Is.EqualTo(first), "Staggered slots stay at rest until launch.");
            Assert.That(position(first, .26f).y, Is.GreaterThan(first.y + 60));
            Assert.That(position(first, .53f).x, Is.LessThan(first.x - 28));
            Assert.That(position(first, .53f).y, Is.LessThan(first.y + 35), "Ease back before the upward arc.");
            Assert.That(position(last, .53f).x, Is.GreaterThan(last.x + 28));
            Assert.That(position(first, .73f).y, Is.GreaterThan(145), "The trail should already cross the upper body.");
            var impact = position(first, .86f);
            Assert.That(impact.y, Is.InRange(175f, 240f), "The impact stays well above the material grid.");
            Assert.That(position(last, .86f), Is.EqualTo(impact));
            Assert.That(position(new Vector2(0, -133), 1.3f), Is.EqualTo(impact), "Slates converge on the same impact.");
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
            public int ExtraCopies;
            public HeroInventoryItem[] Candidates;
            public HeroInventorySnapshot Heroes => new HeroInventorySnapshot
            {
                heroes = Candidates != null ? new[] { Hero }.Concat(Candidates).ToArray() :
                    new[] { Hero, Copy }.Concat(Enumerable.Range(1, ExtraCopies).Select(index =>
                    new HeroInventoryItem { instanceId = "other" + index, templateId = Copy.templateId, level = index + 1,
                        stars = 5, locked = index == ExtraCopies, canTransfer = index != ExtraCopies })).ToArray(),
                used = Candidates == null ? 2 + ExtraCopies : 1 + Candidates.Length, capacity = 100
            };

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
                            ["icon"] = "ma_devotion1", ["quantity"] = done ? 0 : 1, ["rarity"] = 5
                        });
                    }
                    quote["imprintSources"] = done ? new JArray() : new JArray(Heroes.heroes.Skip(1).Where(h => h.canTransfer).Select(h => h.instanceId));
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

        // wire（ImprintWire）提供刻印回执，api（HeroInventoryApi）为名册接口，scope（BindingScope）管理窗口。
        // 返回 Task<BindingMap>，打开英雄页后提供绑定表，不为刻印单独补图。
        Task<BindingMap> OpenImprintWindow(ImprintWire wire, HeroInventoryApi api, BindingScope scope)
        {
            var field = typeof(HeroInventoryApi).GetField("http", BindingFlags.Instance | BindingFlags.NonPublic);
            ((HttpClient)field.GetValue(api)).Dispose();
            field.SetValue(api, new HttpClient(wire));
            return OpenArtifactWindow(true, scope, api, null, null, initialHeroes: wire.Heroes);
        }

        // 无参数。返回 IEnumerator，逐帧检查石板脉冲复用、消退，以及提交的数量和费用。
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
            var socket = Find("MemorySocket");
            Assert.That(socket, Is.Not.Null, "The slate page must not use a promotion star.");
            Assert.That(socket.GetComponent<UnityEngine.UI.Image>().sprite.name, Is.EqualTo("ImprintSocket"));
            Assert.That(Find("MemoryOffering").GetComponentsInChildren<Transform>().Any(n => n.name == NodeLabel.Format("Star frame")), Is.False);
            // 等成长页的切换淡出和法阵入场完成，再记录未选择材料的正常画面。
            yield return new WaitForSecondsRealtime(.92f);
            yield return Capture("SlateEmpty", 2464, 1200);
            Assert.That(Button("MemorySubmit").IsInteractable(), Is.False, "A hero must never mix with an item.");
            Assert.That(Find("MemoryCost").GetComponent<GameText>().text, Is.EqualTo("0"));
            Tap("MemoryMaterial0");
            var pulse = Find("SlatePulse");
            Assert.That(pulse, Is.Not.Null);
            Assert.That(pulse.GetComponentsInChildren<UnityEngine.UI.RawImage>().All(x => x.enabled && !x.raycastTarget), Is.True);
            Assert.That(Find("MemoryCost").GetComponent<GameText>().text, Is.EqualTo("600"));
            Tap("MemoryMaterial0");
            Assert.That(Find("SlatePulse"), Is.SameAs(pulse), "A second slate restarts the same pulse.");
            Assert.That(Button("MemoryMaterial0").IsInteractable(), Is.False, "Stock limit");
            Assert.That(Find("MemoryCost").GetComponent<GameText>().text, Is.EqualTo("1,200"));
            Tap("MemoryWithdraw");
            Assert.That(Find("MemoryCost").GetComponent<GameText>().text, Is.EqualTo("600"));
            var growth = roster.Require<BindingMap>("growth");
            var digits = Find("CurrentLevel").GetComponent<GameText>();
            Assert.That(digits.font, Is.SameAs(growth.Require<GameText>("level").font));
            Assert.That(digits.transform.Find("LevelPrefix")?.GetComponent<UnityEngine.UI.Image>().sprite,
                Is.SameAs(growth.Require<GameText>("level").transform.Find("LevelPrefix").GetComponent<UnityEngine.UI.Image>().sprite));
            Assert.That(Find("MemoryStars").GetChild(0).GetComponent<RectTransform>().rect.width, Is.GreaterThanOrEqualTo(39));
            Assert.That(Find("MemoryGradient").GetComponent<UnityEngine.UI.Image>().color.a, Is.GreaterThan(.65f));
            Assert.That(Find("MemoryQuantity").GetComponent<GameText>().text, Does.EndWith(" 1/1"));
            Assert.That(Find("ItemStock").GetComponent<GameText>().text, Does.Contain("1(-1)").And.EndWith("/1"));
            var slateStart = Time.realtimeSinceStartupAsDouble;
            var frames = new System.Collections.Generic.Dictionary<string, Texture2D>();
            try
            {
                foreach (var (ms, name) in new[] { (75, "SlateWhite"), (310, "SlateRim") })
                {
                    while (Time.realtimeSinceStartupAsDouble - slateStart < ms / 1000d) yield return null;
                    var capture = Capture(name, 2464, 1200, frames);
                    while (capture.MoveNext()) yield return capture.Current;
                }
                yield return Wait(() => pulse.GetComponentsInChildren<UnityEngine.UI.RawImage>().All(x => !x.enabled), "Slate light released");
                foreach (var frame in frames) System.IO.File.WriteAllBytes(frame.Key, frame.Value.EncodeToPNG());
            }
            finally { foreach (var image in frames.Values) UnityEngine.Object.Destroy(image); }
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

        // 无参数，无返回值。以各模板配置的开放型刻印说明为独立依据，核对从第一档到满档的实际图标。
        [Test]
        public void AllRosterImprintGradesMatchCatalog()
        {
            var catalog = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<HomeHeroArt>(
                "Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            Assert.That(catalog.imprintGrades, Has.Length.EqualTo(7));
            var seen = new System.Collections.Generic.HashSet<int>();
            foreach (var hero in catalog.heroes.Where(h => !string.IsNullOrEmpty(h.imprint?.release)))
            {
                int stars = hero.growth.nativeStars;
                seen.Add(stars);
                var labels = System.Text.RegularExpressions.Regex.Matches(hero.imprint.release, @"(SSS|SS|S|A|B|C|D)\s+\+");
                Assert.That(labels.Count, Is.EqualTo(10 - stars), hero.id);
                Assert.That(catalog.ImprintIcon(stars, 0), Is.Null);
                for (int i = 0; i < labels.Count; i++)
                {
                    var grade = labels[i].Groups[1].Value;
                    var icon = catalog.ImprintIcon(stars, i + 1);
                    Assert.That(icon, Is.Not.Null, hero.id + " " + grade);
                    Assert.That(icon.name, Is.EqualTo("HeroDediA" + grade).IgnoreCase, hero.id);
                }
                Assert.That(catalog.ImprintIcon(stars, labels.Count + 1), Is.Null);
            }
            Assert.That(seen, Is.EquivalentTo(new[] { 3, 4, 5 }));
        }

        // 无参数，返回 IEnumerator。验证同名英雄在列表、展开页和刻印素材中分别显示自身刻印与锁定状态。
        [UnityTest, Timeout(30000)]
        public IEnumerator RosterImprintIsPerOwnedCopy()
        {
            using var scope = new BindingScope(default);
            using var api = new HeroInventoryApi(new Uri("http://127.0.0.1:1"), _ => Task.FromResult("test"), scope.Token);
            var wire = new ImprintWire { EnableEffects = true, ExtraCopies = 2 };
            wire.Hero.stars = 6;
            wire.Hero.imprintRank = 1;
            wire.Hero.locked = true;
            wire.Copy.imprintRank = 5;
            var open = OpenImprintWindow(wire, api, scope);
            yield return Wait(() => open.IsCompleted, "Hero window");
            var roster = open.GetAwaiter().GetResult();
            yield return new WaitForSecondsRealtime(.35f);
            yield return Capture("RosterGrades", 2464, 1200);
            yield return Capture("HeroRows", 1565, 720);
            Click(roster, "expand");
            yield return new WaitForSecondsRealtime(.35f);
            yield return Capture("HeroGrid", 1565, 720);
            var content = roster.Require<UnityEngine.UI.ScrollRect>("rosterScroll").content;
            Transform Row(string id) => content.Find(NodeLabel.Format(id));
            UnityEngine.UI.Image Grade(string id) => Row(id).Find("ImprintGrade")?.GetComponent<UnityEngine.UI.Image>();
            Assert.That(Grade("training"), Is.Not.Null, "A promoted hero keeps its native starting grade");
            Assert.That(Grade("training").sprite.name, Is.EqualTo("HeroDediAB"));
            Assert.That(Grade("duplicate").sprite.name, Is.EqualTo("HeroDediASss"));
            Assert.That(Grade("training").rectTransform.sizeDelta.y, Is.EqualTo(24.2f).Within(.01f));
            Assert.That(Grade("duplicate").rectTransform.sizeDelta.x, Is.EqualTo(42.35f).Within(.01f));
            Assert.That(Grade("training").raycastTarget, Is.False);
            Assert.That(Grade("other1") && Grade("other1").enabled, Is.False);
            // 无参数，返回 void。同一模板的每份英雄仅按实例显示一份锁标。
            void AssertLocks()
            {
                foreach (string id in new[] { "training", "duplicate", "other1", "other2" })
                {
                    var image = Row(id).Find("RosterLock")?.GetComponent<UnityEngine.UI.Image>();
                    Assert.That(image && image.isActiveAndEnabled, Is.EqualTo(id == "training" || id == "other2"), id);
                }
            }
            AssertLocks();
            Click(roster, "expand");
            yield return new WaitForSecondsRealtime(.35f);
            AssertLocks();
            Click(roster, "growthHeroTab");
            yield return Wait(() => roster.Require<GameText>("heroGrowthXp").text.Length > 0, "Overview");
            Click(roster, "growthOpenimprint");
            yield return Wait(() => roster.GetComponentsInChildren<GameButton>().Any(x => x.name == "MemorySource0"), "Sources");
            var copy = roster.GetComponentsInChildren<GameButton>().First(x => x.name == "MemorySource0");
            Assert.That(copy.transform.Find("ImprintGrade").GetComponent<UnityEngine.UI.Image>().sprite.name, Is.EqualTo("HeroDediASss"));
            yield return new WaitForSecondsRealtime(.65f);
            yield return Capture("RosterMaterial", 2464, 1200);
            yield return Capture("RosterMaterialWide", 2608, 1200);
            var marks = copy.transform.parent.GetComponentsInChildren<UnityEngine.UI.Image>()
                .Where(x => x.enabled && (x.name == "RosterLock" || x.name == "MemoryLock")).ToArray();
            Assert.That(marks.Length, Is.EqualTo(1));
            Assert.That(marks.Single().name, Is.EqualTo("RosterLock"));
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
            var content = roster.Require<UnityEngine.UI.ScrollRect>("rosterScroll").content;
            var grade = content.Find(NodeLabel.Format("training")).Find("ImprintGrade");
            Assert.That(grade.GetComponent<UnityEngine.UI.Image>().sprite.name, Is.EqualTo("HeroDediAB"));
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

        // 无参数，返回 IEnumerator。核对英雄页解锁入口、材料卡和确认价格使用真实碎片，取消重开后只扣一次。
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
            yield return new WaitForSecondsRealtime(.32f);
            yield return Capture("FormationOwned",2608,1200);
            var formation = roster.Require<UnityEngine.UI.Image>("growthImprintIcon");
            Assert.That(formation.transform.Find("ImprintGrade")?.GetComponent<UnityEngine.UI.Image>()?.sprite,Is.Not.Null);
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
            var shard = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<Sprite>(
                "Assets/Game/Common/Res/Textures/ItemIcon/Potential.png");
            Assert.That(shard, Is.Not.Null);
            var material = prompt.transform.Find("UnlockInfo/UnlockShard/ShardIcon").GetComponent<UnityEngine.UI.Image>();
            var entry = Action("MemorySelf").transform.Find("Badge").GetComponent<UnityEngine.UI.Image>();
            foreach (var image in new[] { material, icon, entry })
            {
                Assert.That(image.sprite, Is.SameAs(shard), image.name);
                Assert.That(image.isActiveAndEnabled, Is.True, image.name);
            }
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
            yield return Capture("FocusChoice", 2608, 1200);
            var focusRect = growth.Require<UnityEngine.UI.Image>("focusMark").rectTransform;
            var releaseRect = growth.Require<UnityEngine.UI.Image>("releaseMark").rectTransform;
            Assert.That(focusRect.rect.height / focusRect.rect.width, Is.EqualTo(106f/104f).Within(.01f));
            Assert.That(releaseRect.rect.height / releaseRect.rect.width, Is.EqualTo(85f/104f).Within(.01f));
            Click(growth, "closeImprint");
            yield return Wait(() => !growth.Require<GameObject>("imprintModal").activeInHierarchy, "Close effects");
            yield return new WaitForSecondsRealtime(.32f);
            Assert.That(formation.sprite, Is.SameAs(growth.Require<UnityEngine.UI.Image>("focusMark").sprite));
            yield return Capture("FormationSelf", 2608, 1200);
            Click(roster, "growthInspectImprint");
            yield return Wait(() => Ready("MemoryRelease"), "Reopen effects");
            Click(Action("MemoryRelease"), "Free switch");
            yield return Wait(() => wire.Writes == 2 && Ready("MemorySelf"), "Free switch receipt");
            Assert.That((string)wire.Request["action"], Is.EqualTo("imprintSwitch"));
            Assert.That((bool)wire.Request["imprintSelf"], Is.False);
            Assert.That(Ready("MemoryRelease"), Is.False);
            yield return Capture("MemoryRelease", 2464, 1200);
        }

        // 无参数。返回 IEnumerator，检查预选、确认、成功回执后演出及结果展示时的光层回收。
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
            Assert.That(Find("MemorySource0"), Is.Null, "The chosen copy leaves the candidate list.");
            yield return Wait(() => growth.Require<GameObject>("page").GetComponent<CanvasGroup>().alpha > .999f, "Page visible");
            yield return Capture("MemoryPreview", 2464, 1200);
            yield return Capture("FormationPreview", 2608, 1200);
            var beforeMark = Find("MemoryBeforeValue").transform.parent.GetChild(0).GetComponent<UnityEngine.UI.Image>();
            float brightness=QualitySettings.activeColorSpace==ColorSpace.Linear
                ? Mathf.LinearToGammaSpace(beforeMark.color.a) : beforeMark.color.a;
            Assert.That(brightness,Is.InRange(.28f,.35f));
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
            Assert.That(Find("MemoryLight"), Is.Not.Null, "The offering lights before the receipt, without granting the imprint.");
            Assert.That(wire.Hero.imprintRank, Is.Zero);
            wire.Accept.TrySetResult(true);
            yield return Wait(() => Find("MemoryLight"), "Material animation");
            var flight = Find("MemoryLight");
            var start = Time.realtimeSinceStartupAsDouble;
            Assert.That(Find("MemoryStreak"), Is.Not.Null);
            Assert.That(Find("MemoryFlash"), Is.Not.Null);
            Assert.That(flight.GetComponentsInChildren<UnityEngine.UI.RawImage>()
                .All(x => x.texture && x.material && !x.raycastTarget), Is.True);
            // 先读取各帧，等结果出现再编码，防止 PNG 压缩错过拖尾、十字光或耽误转场。
            var frames = new System.Collections.Generic.Dictionary<string, Texture2D>();
            try
            {
                if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR")))
                {
                    foreach (var (ms, name) in new[] { (137, "MemoryIgnition"), (676, "MemoryFlight"),
                        (821, "MemoryImpact"), (1140, "MemorySweep"), (1520, "MemoryFlash") })
                    {
                        while (Time.realtimeSinceStartupAsDouble - start < ms / 1000d) yield return null;
                        var capture = Capture(name, 2464, 1200, frames);
                        while (capture.MoveNext()) yield return capture.Current;
                    }
                }
                yield return Wait(() => Button("MemoryDismiss") && Button("MemoryDismiss").IsInteractable(), "Result");
                foreach (var frame in frames) System.IO.File.WriteAllBytes(frame.Key, frame.Value.EncodeToPNG());
            }
            finally { foreach (var image in frames.Values) UnityEngine.Object.Destroy(image); }
            Assert.That(Find("MemoryLight"), Is.Null, "No light or input interceptors can cover the result.");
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
