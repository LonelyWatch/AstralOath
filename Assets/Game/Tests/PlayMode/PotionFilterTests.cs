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
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class PotionFilterTests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        [UnityTest]
        public IEnumerator ActualAwakeningPickerOpensItsElementFilterAndReleasesClosedListeners() => Run(true);

        [UnityTest]
        public IEnumerator ActualPromotionPickerKeepsTheStarsFilterAndReleasesClosedListeners() => Run(false);

        // 从背包进入通用英雄选择页。参数 awakening 为 true 时用觉醒的灵药，否则用飞翔的灵药。width 指定实拍画面宽度。
        // 返回 IEnumerator，逐帧核对资格筛选、同名实例切换、取消及最终使用对象，网络读写由本地样本替代。
        [UnityTest, Timeout(45000)]
        public IEnumerator BothPotionsUseSharedChoice([Values(false, true)] bool awakening, [Values(2348, 2464, 1280)] int width)
        {
            var roster = new[] {
                new HeroInventoryItem { instanceId = "First", templateId = "c1001", level = awakening ? 60 : 40, stars = awakening ? 6 : 4, awakenings = 1 },
                new HeroInventoryItem { instanceId = "Second", templateId = "c1001", level = awakening ? 60 : 50, stars = awakening ? 6 : 5, awakenings = 2 },
                new HeroInventoryItem { instanceId = "Maxed", templateId = "c1002", level = 60, stars = 6, awakenings = 6 },
                new HeroInventoryItem { instanceId = "OtherPotion", templateId = "c1003", level = awakening ? 50 : 60, stars = awakening ? 5 : 6, awakenings = 3 }
            }.Concat(new[] { "c1047", "c1102", "c1004", "c1006" }.Select(id => new HeroInventoryItem {
                instanceId = id + "-copy", templateId = id, level = awakening ? 60 : 50, stars = awakening ? 6 : 5, awakenings = 4
            })).ToArray();
            using var render = new AnchorRenderScope(new Vector2Int(width, width == 2348 ? 1320 : width == 2464 ? 1200 : 960));
            using var fixture = new Fixture();
            using var page = new SummonClarityTests.Page(null, render, SummonClarityTests.Chinese(), choiceOnly: true);
            Task show = null;
            string readId = null, usedId = null;
            int uses = 0;
            fixture.OpenChoice = (choice, token) =>
            {
                var scope = new BindingScope(token);
                page.scope.Add(scope.Dispose);
                choice.Read = (id, ct) =>
                {
                    ct.ThrowIfCancellationRequested();
                    var hero = roster.Single(h => h.instanceId == id);
                    readId = id;
                    return Task.FromResult(new HeroGrowthState {
                        instanceId = id, heroId = hero.templateId, stars = hero.stars,
                        level = hero.level, awakenings = hero.awakenings, items = new[] { choice.Item }
                    });
                };
                choice.Apply = (id, ct) =>
                {
                    ct.ThrowIfCancellationRequested();
                    usedId = id;
                    uses++;
                    return Task.CompletedTask;
                };
                return show = page.binder.OpenPotionAsync(scope, choice);
            };

            // 保存可选的实拍图。参数 suffix 标明是否打开确认框，返回 void，未配置目录时跳过写盘。
            void Capture(string suffix)
            {
                var output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
                if (string.IsNullOrWhiteSpace(output)) return;
                render.Layer();
                Canvas.ForceUpdateCanvases();
                var size = render.Resolution;
                var state = (awakening ? "PotionAwaken" : "PotionAscend") + suffix;
                render.Capture(new AnchorRenderScope.Frame { state = state, crop = new Rect(0, 0, size.x, size.y) }, output, null);
            }

            var opening = fixture.Open(awakening, roster);
            while (!opening.IsCompleted) yield return null;
            opening.GetAwaiter().GetResult();
            fixture.Use();
            var root = page.view.Root.transform;
            var until = Time.realtimeSinceStartupAsDouble + 10;
            while (root.Find("ChoiceBox/Selection/Candidates/Roster/PairSecond") == null &&
                   show?.IsCompleted != true && Time.realtimeSinceStartupAsDouble < until) yield return null;
            if (show?.IsFaulted == true) show.GetAwaiter().GetResult();
            Assert.NotNull(show, "背包的使用按钮应打开通用英雄选择页");
            Assert.IsFalse(fixture.Picker.gameObject.activeInHierarchy, "不可同时弹出旧版药水列表");
            var panel = root.Find("ChoiceBox/Selection");
            Assert.NotNull(panel);
            var grid = panel.Find("Candidates/Roster");
            CollectionAssert.AreEquivalent(new[] { "PairFirst", "PairSecond", "Pairc1047-copy", "Pairc1102-copy", "Pairc1004-copy", "Pairc1006-copy" },
                grid.Cast<Transform>().Select(child => child.name), "筛选应按实例区分，不可合并同名英雄或显示不适用目标");
            var first = grid.Find("PairFirst");
            var second = grid.Find("PairSecond");
            first.GetComponent<GameButton>().onClick.Invoke();
            yield return null;
            Assert.IsTrue(first.Find("Selection").gameObject.activeInHierarchy);
            second.GetComponent<GameButton>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(.4f);
            Assert.IsFalse(first.Find("Selection").gameObject.activeSelf);
            Assert.IsTrue(second.Find("Selection").gameObject.activeInHierarchy);
            Assert.AreEqual("使用", panel.Find("Choose").GetComponentInChildren<GameText>().text);
            Assert.IsFalse(panel.Find("OnlyNew").gameObject.activeInHierarchy);
            var badge = second.Find("Face").GetComponent<BindingMap>().Require<BindingMap>("level");
            Assert.AreEqual(awakening ? "60" : "50", badge.Require<GameText>("value").text);
            Assert.AreEqual(awakening ? 6 : 5, panel.Find("Grade").GetComponentsInChildren<Image>().Count(image => image.enabled));
            Capture("");
            var choose = panel.Find("Choose").GetComponent<GameButton>();
            var popup = panel.parent.Find("Confirmation");
            foreach (var accept in new[] { false, true })
            {
                Assert.IsTrue(choose.interactable);
                choose.onClick.Invoke();
                until = Time.realtimeSinceStartupAsDouble + 5;
                while (!popup.gameObject.activeInHierarchy && !show.IsCompleted && Time.realtimeSinceStartupAsDouble < until) yield return null;
                Assert.IsTrue(popup.gameObject.activeInHierarchy);
                Assert.AreEqual("Second", readId, "应为当前实例读取成长状态");
                var prompt = popup.GetComponentInChildren<BannerTextLayout>().GetComponent<BindingMap>();
                Assert.That(prompt.Require<GameText>("body").text, Does.Contain(panel.Find("Name").GetComponent<GameText>().text));
                Assert.Zero(uses, "预览和取消都不应消耗药水");
                if (!accept) Capture("Confirm");
                prompt.Require<GameButton>(accept ? "confirm" : "cancel").onClick.Invoke();
                yield return null;
                if (!accept)
                {
                    Assert.IsFalse(popup.gameObject.activeSelf);
                    Assert.IsTrue(second.Find("Selection").gameObject.activeInHierarchy);
                    Assert.Zero(uses);
                }
            }
            until = Time.realtimeSinceStartupAsDouble + 5;
            while (!show.IsCompleted && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.IsTrue(show.IsCompleted, "点击确认后应退出通用选择页");
            show.GetAwaiter().GetResult();
            Assert.AreEqual(1, uses);
            Assert.AreEqual("Second", usedId, "同模板的第二名英雄必须按实例编号使用药水");
        }

        // 无参数。返回 IEnumerator，检查大背包仅创建视口所需头像，滚动到底后仍能定位并预览最后一个实例。
        [UnityTest, Timeout(30000)]
        public IEnumerator PotionRosterReusesVisibleAvatars()
        {
            var roster = Enumerable.Range(1, 90).Select(i => new HeroInventoryItem {
                instanceId = "Copy" + i, templateId = "c1001", stars = 5, level = 45, awakenings = i % 6
            }).ToArray();
            using var fixture = new Fixture();
            using var page = new SummonClarityTests.Page(null, null, SummonClarityTests.Chinese(), choiceOnly: true);
            string preview = null;
            Task show = null;
            fixture.OpenChoice = (choice, ct) =>
            {
                choice.Read = (id, _) => Task.FromResult(new HeroGrowthState { instanceId = preview = id, heroId = "c1001" });
                var scope = new BindingScope(ct);
                page.scope.Add(scope.Dispose);
                return show = page.binder.OpenPotionAsync(scope, choice);
            };
            var opening = fixture.Open(false, roster);
            while (!opening.IsCompleted) yield return null;
            opening.GetAwaiter().GetResult();
            fixture.Use();
            var root = page.view.Root.transform;
            var until = Time.realtimeSinceStartupAsDouble + 10;
            while (!root.Find("ChoiceBox/Selection/Candidates/Roster/PairCopy1/Face") &&
                   show?.IsCompleted != true && Time.realtimeSinceStartupAsDouble < until) yield return null;
            if (show?.IsFaulted == true) show.GetAwaiter().GetResult();
            var panel = root.Find("ChoiceBox/Selection");
            var scroll = panel.Find("Candidates").GetComponent<ScrollRect>();
            var grid = scroll.content;
            int count = grid.Cast<Transform>().Count(cell => cell.Find("Face"));
            Assert.That(count, Is.InRange(12, 21), "不应为屏外所有英雄实例化头像");
            scroll.verticalNormalizedPosition = 0;
            yield return null;
            yield return null;
            var last = grid.Find("PairCopy90");
            Assert.IsNotNull(last.Find("Face"));
            Assert.AreEqual(count, grid.Cast<Transform>().Count(cell => cell.Find("Face")));
            last.GetComponent<GameButton>().onClick.Invoke();
            Assert.AreEqual("Copy90", preview);
            Assert.IsTrue(last.Find("Selection").gameObject.activeInHierarchy);
            panel.Find("Cancel").GetComponent<GameButton>().onClick.Invoke();
            while (!show.IsCompleted && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.IsTrue(show.IsCompleted);
            show.GetAwaiter().GetResult();
            Assert.AreEqual(1, fixture.Quantity);
        }

        // 参数 awakening 指定觉醒或晋升，返回 IEnumerator。通过实际按钮提交，核对临时失败不扣药、重试复用请求编号及成功回写。
        [UnityTest, Timeout(30000)]
        public IEnumerator PotionRetryAppliesOnlyToSelectedInstance([Values(false, true)] bool awakening)
        {
            var roster = new[] { "First", "Second" }.Select(id => new HeroInventoryItem {
                instanceId = id, templateId = "c1001", level = awakening ? 60 : 50, stars = awakening ? 6 : 5, awakenings = 2
            }).ToArray();
            var service = new PotionReceipt { Awakening = awakening };
            using var fixture = new Fixture();
            using var page = new SummonClarityTests.Page(null, null, SummonClarityTests.Chinese(), choiceOnly: true);
            Task show = null;
            fixture.OpenChoice = async (choice, token) =>
            {
                using var scope = new BindingScope(token);
                await (show = page.binder.OpenPotionAsync(scope, choice));
            };
            var opening = fixture.Open(awakening, roster, service);
            while (!opening.IsCompleted) yield return null;
            opening.GetAwaiter().GetResult();
            fixture.Use();
            var root = page.view.Root.transform;
            var until = Time.realtimeSinceStartupAsDouble + 10;
            while (!root.Find("ChoiceBox/Selection/Candidates/Roster/PairSecond") &&
                   show?.IsCompleted != true && Time.realtimeSinceStartupAsDouble < until) yield return null;
            if (show?.IsFaulted == true) show.GetAwaiter().GetResult();
            Assert.NotNull(show);
            var panel = root.Find("ChoiceBox/Selection");
            panel.Find("Candidates/Roster/PairSecond").GetComponent<GameButton>().onClick.Invoke();
            panel.Find("Choose").GetComponent<GameButton>().onClick.Invoke();
            var prompt = panel.parent.Find("Confirmation").GetComponentInChildren<BannerTextLayout>().GetComponent<BindingMap>();
            var confirm = prompt.Require<GameButton>("confirm");
            confirm.onClick.Invoke();
            while (!confirm.interactable && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.AreEqual(1, service.Posts.Count);
            Assert.IsFalse(show.IsCompleted);
            Assert.AreEqual(2, fixture.Quantity);
            Assert.AreEqual(awakening ? 2 : 5, awakening ? roster[1].awakenings : roster[1].stars);
            confirm.onClick.Invoke();
            while (!show.IsCompleted && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.IsTrue(show.IsCompleted, "临时失败后应能在原确认框重试");
            show.GetAwaiter().GetResult();
            Assert.AreEqual(2, service.Posts.Count);
            var requestId = service.Posts[0].command.requestId;
            Assert.IsTrue(Guid.TryParseExact(requestId, "N", out _));
            foreach (var (route, command) in service.Posts)
            {
                Assert.AreEqual("/api/inventory/heroes/Second/growth", route);
                Assert.AreEqual(requestId, command.requestId);
                Assert.AreEqual(awakening ? "awaken" : "ascend", command.action);
                Assert.AreEqual(awakening ? "ma_awakenjump_1" : "ma_gradejump_1", command.itemId);
                Assert.AreEqual(1, command.quantity);
            }
            Assert.AreEqual(1, fixture.Quantity);
            Assert.AreEqual((awakening ? 60 : 50, awakening ? 6 : 5, 2), (roster[0].level, roster[0].stars, roster[0].awakenings));
            Assert.AreEqual((awakening ? 60 : 50, 6, awakening ? 6 : 2), (roster[1].level, roster[1].stars, roster[1].awakenings));
            var result = fixture.Growth.Require<GameObject>("result");
            var prelude = fixture.Growth.Require<GameObject>("potionPrelude");
            while ((!result.activeInHierarchy || prelude.activeSelf) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.IsTrue(result.activeInHierarchy, "确认后应进入成长结果页。" + fixture.Status);
            Assert.That(fixture.Growth.Require<GameText>("resultRank").text, Does.EndWith("6"));
            fixture.Growth.Require<GameButton>("closeResult").onClick.Invoke();
            while (result.activeSelf && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.IsFalse(result.activeSelf);
            Assert.IsFalse(page.view.Root.activeInHierarchy);
            Assert.AreEqual(1, fixture.Quantity);
        }

        // 参数 awakening 指定觉醒或晋升，返回 IEnumerator。所有英雄均不适用灵药时，检查只提示且不打开任一选择页。
        [UnityTest, Timeout(15000)]
        public IEnumerator PotionWithNoEligibleHeroKeepsBagOpen([Values(false, true)] bool awakening)
        {
            using var fixture = new Fixture();
            bool opened = false;
            fixture.OpenChoice = (_, _) => { opened = true; return Task.CompletedTask; };
            var opening = fixture.Open(awakening, new[] {
                new HeroInventoryItem { instanceId = "Maxed", templateId = "c1001", level = 60, stars = 6, awakenings = 6 },
                new HeroInventoryItem { instanceId = "BelowCap", templateId = "c1001", level = 59, stars = 6, awakenings = 5 }
            });
            while (!opening.IsCompleted) yield return null;
            opening.GetAwaiter().GetResult();
            fixture.Use();
            yield return null;
            Assert.AreEqual(1, fixture.Fetches);
            Assert.IsFalse(opened || fixture.Picker.gameObject.activeInHierarchy);
            Assert.AreEqual("没有可使用此物品的英雄。", fixture.Status);
            Assert.AreEqual(1, fixture.Quantity);
        }

        [UnityTest, Timeout(18000)]
        public IEnumerator AwakeningStockAndEligibilityFollowTheSelectedHero()
        {
            using var fixture = new Fixture();
            var opening = fixture.Open(true);
            while (!opening.IsCompleted) yield return null;
            opening.GetAwaiter().GetResult();
            var art = ((Dictionary<string, HomeHeroArt.Hero>)typeof(HeroInventoryBinder).GetField("artwork", Members)
                .GetValue(fixture.Binder))["c1001"];
            var state = new HeroGrowthState
            {
                level = 60, stars = 6, awakenings = 6, skills = Array.Empty<HeroGrowthSkill>(),
                awakeningSteps = Enumerable.Range(1,6).Select(rank => new HeroGrowthAwakening { rank = rank }).ToArray(),
                items = new[] { new HeroGrowthItem { itemId = "ma_awakenjump_1", action = "awaken", value = 6, quantity = 1 } }
            };
            typeof(HeroInventoryBinder).GetField("growthState", Members).SetValue(fixture.Binder, state);
            void Paint() => typeof(HeroInventoryBinder).GetMethod("PaintAwakening", Members).Invoke(fixture.Binder, new object[] { art });
            Paint();
            var stock = fixture.Growth.Require<GameText>("awakeningPotionStock");
            var icon = fixture.Growth.Require<Image>("awakeningPotionIcon");
            var button = fixture.Growth.Require<GameButton>("awakenSubmit");
            Assert.IsFalse(button.interactable);
            Assert.IsFalse(stock.gameObject.activeSelf);
            Assert.IsFalse(icon.gameObject.activeSelf);
            state.awakenings = 5;
            state.level = 59;
            Paint();
            Assert.IsFalse(button.interactable);
            state.level = 60;
            Paint();
            Assert.IsTrue(button.interactable);
            Assert.IsTrue(icon.gameObject.activeSelf && stock.gameObject.activeSelf);
            Assert.AreEqual("1", stock.text);
        }

        [UnityTest, Timeout(15000)]
        public IEnumerator PotionConfirmationCanCancelAStalledPreviewAndRetry()
        {
            using var fixture = new Fixture();
            using var page = new SummonClarityTests.Page(null, null, SummonClarityTests.Chinese(), choiceOnly: true);
            var service = new PotionReceipt { Awakening = true, StallFirstRead = true };
            Task show = null;
            fixture.OpenChoice = async (choice, token) =>
            {
                using var scope = new BindingScope(token);
                await (show = page.binder.OpenPotionAsync(scope, choice));
            };
            var opening = fixture.Open(true, service: service);
            while (!opening.IsCompleted) yield return null;
            opening.GetAwaiter().GetResult();
            fixture.Use();
            var root = page.view.Root.transform;
            var until = Time.realtimeSinceStartupAsDouble + 8;
            while (!root.Find("ChoiceBox/Selection/Choose") && Time.realtimeSinceStartupAsDouble < until) yield return null;
            var choose = root.Find("ChoiceBox/Selection/Choose").GetComponent<GameButton>();
            choose.onClick.Invoke();
            var popup = root.Find("ChoiceBox/Confirmation");
            var panel = popup.GetComponentInChildren<BannerTextLayout>().GetComponent<BindingMap>();
            var confirm = panel.Require<GameButton>("confirm");
            confirm.onClick.Invoke();
            yield return null;
            panel.Require<GameButton>("cancel").onClick.Invoke();
            yield return null;
            Assert.IsFalse(popup.gameObject.activeSelf, "Waiting for the skill preview must not trap the confirmation");
            Assert.Zero(service.Posts.Count);
            Assert.IsFalse(show.IsCompleted);
            choose.onClick.Invoke();
            confirm.onClick.Invoke();
            while (service.Posts.Count==0 && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.AreEqual(1, service.Posts.Count);
            Assert.AreEqual(2, fixture.Quantity);
        }

        sealed class PotionReceipt : HttpMessageHandler
        {
            public bool Awakening, StallFirstRead;
            public readonly List<(string route, HeroGrowthCommand command)> Posts = new();

            // request 是成长预览或灵药提交请求，token 随窗口关闭取消。返回 Task<HttpResponseMessage>，首次提交模拟 503，重试返回成长回执。
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                bool post = request.Method == HttpMethod.Post;
                if (!post && StallFirstRead)
                {
                    StallFirstRead = false;
                    await Task.Delay(Timeout.Infinite, token);
                }
                if (post)
                {
                    Posts.Add((request.RequestUri.AbsolutePath, JsonUtility.FromJson<HeroGrowthCommand>(await request.Content.ReadAsStringAsync())));
                    if (Posts.Count == 1) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                }
                var result = new HeroGrowthState {
                    instanceId = request.RequestUri.Segments[4].TrimEnd('/'), heroId = "c1001",
                    level = Awakening ? 60 : 50, stars = post || Awakening ? 6 : 5, awakenings = post && Awakening ? 6 : 2,
                    awakeningSteps = Enumerable.Range(1, 6).Select(rank => new HeroGrowthAwakening { rank = rank, healthFlat = 60 }).ToArray(),
                    items = new[] { new HeroGrowthItem { itemId = Awakening ? "ma_awakenjump_1" : "ma_gradejump_1",
                        category = "tool", subcategory = "all", action = Awakening ? "awaken" : "ascend", value = 6,
                        name = Awakening ? "觉醒的灵药" : "飞翔的灵药", quantity = post ? 1 : 2 } }
                };
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonUtility.ToJson(result)) };
            }
        }

        // 在内存中打开共用选择界面。参数 awakening 表示觉醒模式。返回 IEnumerator，按帧检查筛选、领取前取消与资源释放。
        static IEnumerator Run(bool awakening)
        {
            using var fixture = new Fixture();
            var opening = fixture.Open(awakening);
            while (!opening.IsCompleted) yield return null;
            opening.GetAwaiter().GetResult();
            fixture.Use();
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(fixture.Picker.gameObject.activeInHierarchy, Is.True);
            if(!awakening)yield return MailPresentationTests.Frame(fixture.Picker.GetComponentInParent<Canvas>().rootCanvas.gameObject,
                "Potion",2464,1200,"ASTRAL_POTION_REVIEW_DIR");
            var filter = fixture.Picker.Require<BindingMap>(awakening ? "awakeningFilter" : "filter");
            var controls = (RosterFilterControls)typeof(HeroInventoryBinder).GetField("potionFilters", Members).GetValue(fixture.Binder);
            Assert.That(controls.Sort, Is.EqualTo(awakening ? "element" : "stars"), "Use the real GrowthBag constructor policy.");
            for (int repeat = 0; repeat < 2; repeat++)
            {
                fixture.Picker.Require<GameButton>("sort").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(filter.gameObject.activeInHierarchy, Is.True);
                Assert.That(filter.Require<Image>("sort_" + controls.Sort + "_on").enabled, Is.True);
                bool expected = controls.Sort == "name" ? !controls.Ascending : true;
                filter.Require<GameButton>("sort_name").onClick.Invoke();
                Assert.That(controls.Sort, Is.EqualTo("name"));
                Assert.That(controls.Ascending, Is.EqualTo(expected), "Reopening must attach exactly one live choice listener.");
                filter.Require<GameButton>("close").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(filter.gameObject.activeSelf, Is.False);
                bool closed = controls.Ascending;
                filter.Require<GameButton>("sort_name").onClick.Invoke();
                Assert.That(controls.Ascending, Is.EqualTo(closed), "Closed overlay scope must release its listeners.");
            }
            fixture.Picker.Require<GameButton>("cancel").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(fixture.Picker.gameObject.activeSelf, Is.False);
            Assert.That(fixture.Fetches, Is.EqualTo(1), "Only the actual picker entry refreshes this local read-only snapshot.");
        }

        sealed class Assets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope owner) where T : Object => Task.FromResult(
                AssetDatabase.LoadAssetAtPath<T>(address == HeroInventory.Address ? "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab" :
                    "Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"));
        }

        sealed class Fixture : IDisposable
        {
            readonly BindingScope scope = new BindingScope(default);
            readonly GameObject canvas = new GameObject("PotionFilterFixture", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            GameObject events;
            BindingMap bag;
            public BindingMap Picker, Growth;
            public HeroInventoryBinder Binder;
            public int Fetches;
            public Func<PotionChoice, CancellationToken, Task> OpenChoice;
            public string Status => bag.Require<GameText>("status").text;
            public long Quantity => ((HeroGrowthBagState)typeof(HeroInventoryBinder).GetField("growthBagState", Members).GetValue(Binder)).items.Single().quantity;

            // 创建本地背包样本。参数 awakening 选择觉醒或晋升，roster 可指定英雄实例列表，service 可提供离线成长回执。返回 Task 表示界面就绪。
            public async Task Open(bool awakening, HeroInventoryItem[] roster = null, HttpMessageHandler service = null)
            {
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1;
                if (!EventSystem.current) events = new GameObject("PotionFilterEvents", typeof(EventSystem), typeof(StandaloneInputModule));
                var account = new HeroInventorySnapshot { capacity = 100, used = 2, heroes = new[] {
                    new HeroInventoryItem { instanceId = "AwakeTarget", templateId = "c1001", level = 60, stars = 6, awakenings = 0 },
                    new HeroInventoryItem { instanceId = "PromoteTarget", templateId = "c1005", level = 30, stars = 4, awakenings = 0 } } };
                bool review=!awakening && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASTRAL_POTION_REVIEW_DIR"));
                if (roster != null)
                {
                    account.heroes = roster;
                    account.used = roster.Length;
                }
                else if(review)
                {
                    var samples=new[]{"c1047","c1102","c1002","c1003","c1004","c1006","c1009","c1010","c1011","c1012","c1013","c1014"};
                    account.heroes=samples.Select((id,index)=>new HeroInventoryItem{instanceId="Sample-"+id,templateId=id,
                        level=index<9?50:33,stars=index<9?5:4,awakenings=index==0?5:0}).ToArray();
                    account.used=account.heroes.Length;
                }
                var assets = new Assets(); var registry = new UIViewRegistry(); registry.Register<HeroInventory>();
                var view = await registry.CreateAsync<HeroInventory>(assets, canvas.transform, scope);
                var locale = await ArenaLabels.LoadAsync(assets, scope, "zh-Hans", "ja");
                var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                HeroInventoryApi api = null;
                if (service != null)
                {
                    api = new HeroInventoryApi(new Uri("http://127.0.0.1:1/"), _ => Task.FromResult("offline"), scope.Token);
                    scope.Add(api.Dispose);
                    var http = typeof(HeroInventoryApi).GetField("http", Members);
                    ((HttpClient)http.GetValue(api)).Dispose();
                    http.SetValue(api, new HttpClient(service));
                }
                Binder = new HeroInventoryBinder(view, art, global::AstralOath.Editor.TestCharacterArt.Open(view.Root), locale,
                    _ => { Fetches++; return Task.FromResult(account); }, () => Task.CompletedTask, growthApi: api) { OpenPotionChoice = OpenChoice };
                await Binder.OpenAsync(false, scope, account, null);
                var page = view.Root.GetComponent<BindingMap>(); bag = page.Require<BindingMap>("bagGrowth"); Picker = page.Require<BindingMap>("bagPotionPicker");
                Growth = page.Require<BindingMap>("growth");
                // Seed only the read-only inventory input. Production BindGrowthBag, painting,
                // Use/OpenPotionPicker, sort/close and scoped callbacks all execute unchanged.
                var tab = typeof(HeroInventoryBinder).GetField("tab", Members);
                tab.SetValue(Binder, Enum.Parse(tab.FieldType, "Tools"));
                typeof(HeroInventoryBinder).GetField("growthBagState", Members).SetValue(Binder, new HeroGrowthBagState { items = new[] {
                    new HeroGrowthItem { itemId = awakening ? "ma_awakenjump_1" : "ma_gradejump_1", category = "tool", subcategory = "all", action = awakening ? "awaken" : "ascend",
                        name = awakening ? "觉醒的灵药" : "飞翔的灵药", value = 6, rarity = 4, quantity = service == null ? 1 : 2 } } });
                typeof(HeroInventoryBinder).GetMethod("PaintGrowthTabVisibility", Members).Invoke(Binder, null);
                typeof(HeroInventoryBinder).GetMethod("PaintGrowthBag", Members).Invoke(Binder, null);
                Canvas.ForceUpdateCanvases();
                var tile = bag.Require<GridLayoutGroup>("grid").transform.Cast<Transform>().Single(child => child.gameObject.activeSelf);
                tile.GetComponent<BindingMap>().Require<GameButton>("select").onClick.Invoke();
            }

            public void Use()
            {
                var use = bag.Require<GameButton>("use"); Assert.That(use.gameObject.activeInHierarchy && use.interactable, Is.True);
                use.onClick.Invoke();
            }

            public void Dispose() { scope.Dispose(); if (canvas) Object.DestroyImmediate(canvas); if (events) Object.DestroyImmediate(events); }
        }
    }
}
#endif
