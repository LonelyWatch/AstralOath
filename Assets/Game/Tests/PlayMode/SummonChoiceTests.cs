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
using AstralOath.Client.Mail;
using AstralOath.Client.Summon;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Page = AstralOath.Client.Tests.SummonClarityTests.Page;

namespace AstralOath.Client.Tests
{
    public sealed class SummonChoiceTests
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly Vector2Int[] Sizes = { new(2464, 1200), new(1920, 1080), new(1280, 960) };

        private static string MysticTab => NodeLabel.Format("Summon pickup 1");
        private static string Revision(int version) => version.ToString("x64");

        // Use the network shape to catch dropped selections, including a chosen hero
        // that is neither first in the candidate list nor first in the rate table.
        private static SummonBanner Mystic(bool choices, string five, string four, int guaranteeStars = 5)
        {
            object Feature(string id, int stars) => new { heroId = id, stars, skillId = id + ".s3", background = "arena", poster = "hero" };
            var candidates = new[] { Feature("c2049", 5), Feature("c2036", 4) };
            if (choices) candidates = candidates.Concat(new[] { Feature("c2019", 5), Feature("c2011", 4) }).ToArray();
            return JObject.FromObject(new
            {
                id = "moonlight", revision = Revision(0), title = "神秘召唤", payment = "mystic_medals",
                featuredHero = five, selectedFive = five, selectedFour = four, featuredHeroes = candidates,
                guaranteeStars, fiveMisses = 9, fourMisses = 4, fiveGuaranteeAfter = 200, fourGuaranteeAfter = 110,
                guaranteeAfter = guaranteeStars == 5 ? 200 : 110, misses = guaranteeStars == 5 ? 9 : 4, bookmarksPerDraw = 50,
                entries = new[]
                {
                    new { kind = "hero", templateId = four, stars = 4, weight = 90000, featured = true },
                    new { kind = "hero", templateId = five, stars = 5, weight = 62500, featured = true },
                    new { kind = "artifact", templateId = "efw01", stars = 5, weight = 9847500, featured = false }
                }
            }).ToObject<SummonBanner>();
        }

        /// <summary>构造距离强化还差六次的月光召唤报价。无参数。</summary>
        /// <returns>SummonBanner，含普通和强化两套权重的测试快照。</returns>
        private static SummonBanner Galaxy()
        {
            var entries = new[]
            {
                new SummonEntry { kind = "hero", templateId = "c2049", stars = 5, weight = 25 },
                new SummonEntry { kind = "hero", templateId = "c2036", stars = 4, weight = 275 },
                new SummonEntry { kind = "hero", templateId = "c3004", stars = 3, weight = 700 }
            };
            return JObject.FromObject(new
            {
                id = "galaxy", revision = Revision(9), title = "月光召唤", payment = "galaxy_bookmarks",
                bookmarksPerDraw = 5, entries, bonusAfter = 20, bonusProgress = 14, bonusAvailable = 0,
                bonusEntries = new[]
                {
                    new SummonEntry { kind = "hero", templateId = "c2049", stars = 5, weight = 150 },
                    new SummonEntry { kind = "hero", templateId = "c2036", stars = 4, weight = 850 }
                }
            }).ToObject<SummonBanner>();
        }

        // Exercise the actual HTTP serializer and Binder without connecting to a user account.
        private sealed class Replies : HttpMessageHandler
        {
            internal readonly List<JObject> Calls = new();
            internal Func<JObject, object> Respond;

            internal Replies(Page page)
            {
                var api = (SummonApi)typeof(Page).GetField("api", Private).GetValue(page);
                var field = typeof(SummonApi).GetField("http", Private);
                ((HttpClient)field.GetValue(api)).Dispose();
                field.SetValue(api, new HttpClient(this));
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                var body = request.Content == null ? new JObject() : JObject.Parse(await request.Content.ReadAsStringAsync());
                body["request"] = request.Method + " " + request.RequestUri.AbsolutePath;
                Calls.Add(body);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonConvert.SerializeObject(Respond?.Invoke(body)))
                };
            }
        }

        // 无参数，返回 IEnumerator。确认弹板仍在淡出时，抽取应只发一次，揭晓必须等淡出完成。
        [UnityTest, Timeout(45000)]
        public IEnumerator DrawStartsDuringConfirmationFade()
        {
            using var render = new AnchorRenderScope(Sizes[1]);
            using var page = new Page(state =>
            {
                state.bookmarks = 75;
                var banner = state.banners[0];
                banner.revision = Revision(1);
                banner.bookmarksPerDraw = 5;
                banner.payment = "bookmarks";
            }, render, SummonClarityTests.Chinese());
            var ui = new Screen(page, render);
            ui.Replies.Respond = body => new
            {
                requestId = (string)body["requestId"], bannerId = "covenant", revision = Revision(1),
                count = 1, payment = "bookmarks", bookmarks = 70, cost = 5,
                results = new[] { new SummonReward { instanceId = "draw", position = 1, kind = "hero",
                    templateId = "c3004", stars = 3 } }
            };
            yield return null;
            ui.Click("single");
            yield return page.WaitForBanner();
            var fade = new TaskCompletionSource<bool>();
            page.binder.FadePanel = (_, opening) => opening ? Task.FromResult(true) : fade.Task;
            try
            {
                ui.Click("confirmYes");
                ui.Button("confirmYes").onClick.Invoke();
                yield return null;
                Assert.That(ui.Replies.Calls.Count, Is.EqualTo(1), "淡出不能延迟抽取请求或导致重复抽取");
                Assert.That(page.map.Require<GameObject>("revealPanel").activeInHierarchy, Is.False);
            }
            finally { fade.TrySetResult(true); }
            var until = Time.realtimeSinceStartupAsDouble + 5;
            while (!ui.Button("skip").isActiveAndEnabled && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.That(ui.Button("skip").isActiveAndEnabled, Is.True);
            ui.Click("skip");
            yield return page.WaitForBanner();
            Assert.That(ui.Replies.Calls.Count, Is.EqualTo(1));
        }

        private static readonly int[] EpicBalances = { 0, 15, 50 };

        // epic 为保存前后的史诗书签数。返回 IEnumerator，检查愿望单改选只更新名单和版本，两个报价始终按各自整单余额显示。
        [UnityTest]
        public IEnumerator WishlistSaveKeepsCovenantPayment([ValueSource(nameof(EpicBalances))] int epic)
        {
            using var render = new AnchorRenderScope(new Vector2Int(2352, 1303));
            SummonState snapshot = null;
            using var page = new Page(state =>
            {
                snapshot = state;
                var banner = state.banners[0];
                banner.revision = Revision(1);
                banner.allowsEpicBookmarks = true;
                banner.bookmarksPerDraw = 5;
                banner.payment = "bookmarks";
                state.epicBookmarks = epic;
                state.bookmarks = 75;
                state.wishHeroCandidates = new[] { "c1024", "c1002", "c1102", "c1009", "c1095", "c1016", "c1019", "c1076" };
                state.wishHeroes = state.wishHeroCandidates.Skip(1).ToArray();
                state.wishArtifacts = state.wishArtifactCandidates = new[] { "efw01", "efw02", "efw03", "efw04", "efw05", "efw06", "efw07" };
            }, render, SummonClarityTests.Chinese());
            var ui = new Screen(page, render);
            ui.Replies.Respond = request =>
            {
                var reply = JObject.FromObject(snapshot);
                reply["wishHeroes"] = request["heroes"];
                reply["banners"][0]["revision"] = Revision(2);
                return reply;
            };
            yield return null;
            var green = page.map.Require<Image>("epicCoin").sprite;
            var standard = page.map.Require<Image>("normalCoin").sprite;
            Assert.AreNotSame(green, standard);
            Assert.That(page.map.Require<Image>("singleCoin").sprite, Is.SameAs(epic >= 5 ? green : standard));
            Assert.That(page.map.Require<Image>("tenCoin").sprite, Is.SameAs(epic >= 50 ? green : standard));
            ui.Click("wish");
            yield return page.WaitForBanner();
            ui.Click("wishRecommend");
            yield return page.WaitForBanner();
            ui.Click("wishSave");
            yield return page.WaitForBanner();
            yield return null;
            var saved = ui.Replies.Calls.Single();
            Assert.That((string)saved["request"], Is.EqualTo("PUT /api/summon/wishlist"));
            CollectionAssert.AreEquivalent(snapshot.wishHeroCandidates.Take(7), saved["heroes"].ToObject<string[]>());
            Assert.That(ui.Text("mysticBalance"), Is.EqualTo(epic.ToString()));
            Assert.That(ui.Text("balance"), Is.EqualTo("75"));
            ui.Capture("WishSaved" + epic);
            foreach (var (key, cost) in new[] { ("single", 5), ("ten", 50) })
            {
                var icon = epic >= cost ? green : standard;
                Assert.That(page.map.Require<Image>(key + "Coin").sprite, Is.SameAs(icon));
                ui.Click(key);
                yield return page.WaitForBanner();
                var quote = (SummonRequest)typeof(SummonWindowBinder).GetField("quote", Private).GetValue(page.binder);
                Assert.That(quote.revision, Is.EqualTo(Revision(2)));
                Assert.That(quote.payment, Is.EqualTo(epic >= cost ? "epic_bookmarks" : "bookmarks"));
                Assert.That(ui.Text("confirmCost"), Is.EqualTo(cost.ToString()));
                Assert.That(page.map.Require<Image>("confirmCoin").sprite, Is.SameAs(icon));
                ui.Click("confirmNo");
                yield return page.WaitForBanner();
            }
            Assert.That(ui.Replies.Calls.Count, Is.EqualTo(1), "保存和查看报价不应发送抽卡请求");
        }

        // Vector2Int size 为画布分辨率，返回 IEnumerator。按下金光石验证图标、圆环、数量同步移动，再用批量回执验证余数、余额与顶部奖励。
        [UnityTest]
        public IEnumerator StoneBatchShowsUncappedCountAndPresentsOneTopReward([ValueSource(nameof(Sizes))] Vector2Int size)
        {
            using var render = new AnchorRenderScope(size);
            var locale = SummonClarityTests.Chinese();
            using var page = new Page(state =>
            {
                state.drawTotal = 71;
                state.stoneClaimed = 1;
                state.goldTransmitStones = 12;
            }, render, locale);
            var ui = new Screen(page, render);
            yield return null;
            ui.Capture("StoneBeforeTap");
            var button = ui.Button("epic");
            var label = button.GetComponentInChildren<GameText>();
            var ring = button.GetComponentsInChildren<Image>(true).Single(i => i.name == "StoneProgress");
            Assert.That(label.text, Is.EqualTo("51/20"));
            Assert.That(ring.fillClockwise, Is.False);
            Assert.That(ring.fillAmount, Is.EqualTo(1));
            var icon = (RectTransform)button.transform.GetChild(0);
            var rest = icon.anchoredPosition;
            var ringOffset = icon.InverseTransformPoint(ring.transform.position);
            var labelOffset = icon.InverseTransformPoint(label.transform.position);
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            yield return null;
            ui.Capture("StonePressed");
            Assert.That(icon.anchoredPosition.y, Is.LessThan(rest.y));
            Assert.That(Vector3.Distance(icon.InverseTransformPoint(ring.transform.position), ringOffset), Is.LessThan(.1f));
            Assert.That(Vector3.Distance(icon.InverseTransformPoint(label.transform.position), labelOffset), Is.LessThan(.1f));
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            Assert.That(icon.anchoredPosition, Is.EqualTo(rest));
            var navigationType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("AstralOath.Client.FoundationDemo.StartupNavigation")).First(t => t != null);
            var navigation = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(navigationType);
            var registry = new UIViewRegistry();
            registry.Register<SingleItemReward>();
            navigationType.GetField("parent", Private).SetValue(navigation, render.Root.transform);
            navigationType.GetField("views", Private).SetValue(navigation, registry);
            navigationType.GetField("assets", Private).SetValue(navigation, new PurchaseAudioTests.LocalAssets());
            navigationType.GetField("locale", Private).SetValue(navigation, locale);
            var callback = Delegate.CreateDelegate(typeof(Action<Sprite, int, CancellationToken>), navigation,
                navigationType.GetMethod("ShowStoneReward", Private));
            typeof(SummonWindowBinder).GetProperty("StoneGranted").SetValue(page.binder, callback);
            ui.Replies.Respond = _ => new { drawTotal = 71, stoneClaimed = 3, goldTransmitStones = 14, granted = 2 };
            ui.Click("epic");
            yield return new WaitForSecondsRealtime(.48f);
            Assert.That((string)ui.Replies.Calls.Single()["request"], Is.EqualTo("POST /api/summon/stone"));
            Assert.That((long)ui.Replies.Calls.Single()["ordinal"], Is.EqualTo(2));
            Assert.That(label.text, Is.EqualTo("11/20"));
            Assert.That(ui.Text("transmitBalance"), Is.EqualTo("14"));
            Assert.That(ring.fillAmount, Is.EqualTo(.55f).Within(.001f));
            Assert.That(page.map.Require<GameObject>("noticeToast").activeInHierarchy, Is.False);
            var top = render.Root.GetComponentsInChildren<BindingMap>().Single(b =>
                b.GetComponentsInChildren<GameText>().Any(txt => txt.text == "金光传承石") && b.transform.parent != null
                && b.GetComponent<CanvasGroup>() && b.GetComponentsInChildren<GameText>().Any(txt => txt.text == "2"));
            Assert.That(top.Require<GameText>("quantity").text, Is.EqualTo("2"));
            Assert.That(top.Require<Image>("icon").sprite, Is.SameAs(button.transform.GetChild(0).GetComponent<Image>().sprite));
            ui.Capture("StoneGranted");
            var tile = top.Require<BindingMap>("item");
            var frame = tile.Require<Image>("frame");
            Assert.That(frame.sprite, Is.SameAs(top.Require<Image>("rewardGrade5").sprite));
            Assert.That(tile.Require<GameText>("quantity"), Is.SameAs(top.Require<GameText>("quantity")));
            Assert.That(tile.Require<Image>("icon"), Is.SameAs(top.Require<Image>("icon")));
            Assert.That(frame.rectTransform.rect.width, Is.EqualTo(144f).Within(1f));
            Assert.That(top.transform.InverseTransformPoint(frame.transform.position).x, Is.EqualTo(-90).Within(2));
            Assert.That(top.Require<CanvasGroup>("edges").alpha, Is.GreaterThan(.8f));
            Assert.That(tile.Require<Image>("icon").rectTransform.rect.width, Is.EqualTo(126f).Within(1f));
            if (size == Sizes[0])
            {
                yield return new WaitForSecondsRealtime(.55f);
                ui.Capture("StoneSettled");
            }
            ui.Click("epic");
            yield return null;
            Assert.That(ui.Replies.Calls.Count, Is.EqualTo(1));
        }

        private sealed class Screen
        {
            private readonly AnchorRenderScope render;
            private readonly Page page;
            internal readonly Replies Replies;
            internal Screen(Page page, AnchorRenderScope render)
            {
                this.page = page;
                this.render = render;
                Replies = new Replies(page);
                render.Root.AddComponent<GraphicRaycaster>();
                if (!EventSystem.current)
                    new GameObject("SummonInput", typeof(EventSystem)).transform.SetParent(render.Root.transform, false);
            }

            internal string Text(string key) => page.map.Require<GameText>(key).text;
            internal Transform Visible(string name) => page.view.Root.GetComponentsInChildren<Transform>().SingleOrDefault(t => t.name == name);
            internal GameButton Button(string key) => page.map.Require<GameButton>(key);
            internal void Click(string key) => Click(Button(key));
            internal void Named(string name)
            {
                var target = Visible(name);
                Assert.That(target, Is.Not.Null, name);
                Click(target.GetComponent<GameButton>());
            }

            internal IEnumerator ConfirmChoice(SummonState response, string id)
            {
                int before = Replies.Calls.Count;
                response.banners.Single(b => b.id == "moonlight").revision = Revision(before + 1);
                Replies.Respond = _ => response;
                Named("MoonConfirm");
                yield return page.WaitForBanner();
                yield return null;
                Assert.That(Replies.Calls.Count, Is.EqualTo(before + 1));
                var last = Replies.Calls.Last();
                Assert.That((string)last["request"], Is.EqualTo("PUT /api/summon/selection"));
                Assert.That((string)last["bannerId"], Is.EqualTo("moonlight"));
                Assert.That((string)last["revision"], Is.EqualTo(Revision(before)));
                Assert.That((string)last["heroId"], Is.EqualTo(id));
                Assert.That(Visible("MoonChoices"), Is.Null);
            }

            internal void Click(GameButton button, Vector2? normalized = null)
            {
                Assert.That(button && button.isActiveAndEnabled && button.IsInteractable(), Is.True, button?.name);
                Canvas.ForceUpdateCanvases();
                var rect = (RectTransform)button.transform;
                var local = Rect.NormalizedToPoint(rect.rect, normalized ?? Vector2.one * .5f);
                var point = RectTransformUtility.WorldToScreenPoint(render.Camera, rect.TransformPoint(local));
                var pointer = new PointerEventData(EventSystem.current) { position = point };
                var hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(pointer, hits);
                var target = hits.FirstOrDefault(hit => hit.gameObject.transform.IsChildOf(render.Root.transform)).gameObject;
                Assert.That(target && target.GetComponentInParent<GameButton>() == button, Is.True,
                    $"Expected {button.name} at {point}, first hit {target?.name}");
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            }

            internal void Capture(string state)
            {
                string output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
                if (string.IsNullOrEmpty(output)) return;
                render.Layer();
                Canvas.ForceUpdateCanvases();
                var size = render.Resolution;
                render.Capture(new AnchorRenderScope.Frame { state = state, crop = new Rect(0, 0, size.x, size.y) }, output, null);
            }

            internal void VerifyPair(string five, string four, int guaranteeStars = 5)
            {
                Assert.That(Text("moonName"), Is.EqualTo(five));
                Assert.That(Text("moonName2"), Is.EqualTo(four));
                Assert.That(Text("pity"), Does.Contain(guaranteeStars == 5 ? "191" : "106").And.Not.Contain("共享"));
                foreach (string side in new[] { "", "2" })
                {
                    var avatar = page.map.Require<BindingMap>("moonAvatar" + side);
                    Assert.That(avatar.gameObject.activeInHierarchy && avatar.Require<Image>("face").sprite, Is.True);
                    for (int i = 0; i < 6; ++i)
                        Assert.That(avatar.Require<Image>("star" + i).isActiveAndEnabled, Is.EqualTo(i < (side == "" ? 5 : 4)));
                }
            }

            internal void VerifyChoices(bool configurable)
            {
                Canvas.ForceUpdateCanvases();
                // Use the clipped poster, excluding the larger tab hit area and selected rim.
                var clip = (RectTransform)Visible("GalaxyTab").GetComponentInChildren<Mask>().transform;
                var title = (RectTransform)page.map.Require<GameText>("bannerTitle").transform.parent;
                var corners = new Vector3[4];
                clip.GetWorldCorners(corners);
                float right = corners[2].x;
                title.GetWorldCorners(corners);
                Assert.That(corners[0].x, Is.GreaterThanOrEqualTo(right), "The galaxy tab covers the mystic caption.");
                var hints = page.view.Root.GetComponentsInChildren<GameText>().Where(t => t.name == "ChoiceHint").ToArray();
                Assert.That(hints.Length, Is.EqualTo(configurable ? 2 : 0));
                foreach (var hint in hints)
                {
                    hint.ForceMeshUpdate();
                    Assert.That(hint.text, Is.EqualTo("点击头像更换"));
                    Assert.That(hint.isTextTruncated, Is.False);
                    Assert.That(hint.transform.parent.GetComponent<Image>().sprite, Is.Not.Null);
                }
            }
        }

        // size 为 Vector2Int 测试分辨率。返回 IEnumerator，验证整栏滚轮、拖动和末尾卡池切换。
        [UnityTest, Timeout(60000)]
        public IEnumerator AllBannerTabsScrollTogether([ValueSource(nameof(Sizes))] Vector2Int size)
        {
            using var render = new AnchorRenderScope(size);
            using var page = new Page(state =>
            {
                Configure(state, Mystic(false, "c2049", "c2036"));
                state.banners = state.banners.Concat(Enumerable.Range(2, 3).Select(i => new SummonBanner
                {
                    id = "feature" + i, featuredHero = "c1024", bookmarksPerDraw = i + 5,
                    entries = Array.Empty<SummonEntry>()
                })).ToArray();
            }, render, SummonClarityTests.Chinese());
            var ui = new Screen(page, render);
            yield return null;
            ui.Capture("BannerTop");
            var scroll = ui.Button("iseria").GetComponentInParent<ScrollRect>();
            var covenant = ui.Button("covenant");
            var galaxy = ui.Visible("GalaxyTab").GetComponent<GameButton>();
            Assert.That(scroll, Is.Not.Null);
            Assert.That(covenant.transform.parent, Is.SameAs(scroll.content));
            Assert.That(galaxy.transform.parent, Is.SameAs(scroll.content));
            Assert.That(scroll.content.childCount, Is.EqualTo(7));
            var viewport = scroll.viewport;
            var parent = (RectTransform)viewport.parent;
            var rule = (RectTransform)ui.Visible("NativeTopBarRule");
            Assert.That(viewport.rect.height, Is.EqualTo(parent.rect.height + rule.anchoredPosition.y).Within(1));
            // 无参数，返回 void。验证当前处于标题高度的海报都没有挡住普通 UP 分类。
            void CheckPickupCaption()
            {
                var label = (RectTransform)page.map.Require<GameText>("bannerTitle").transform.parent;
                var bounds = new Vector3[4];
                label.GetWorldCorners(bounds);
                float left = bounds[0].x, top = bounds[1].y, bottomEdge = bounds[0].y;
                foreach (RectTransform tab in scroll.content)
                {
                    tab.GetWorldCorners(bounds);
                    if (bounds[0].y >= top || bounds[1].y <= bottomEdge) continue;
                    Assert.That(bounds[2].x, Is.LessThanOrEqualTo(left), tab.name);
                }
            }
            CheckPickupCaption();
            var info = (RectTransform)ui.Button("info").transform;
            if (info.anchoredPosition.x < viewport.rect.width)
            {
                var clip = scroll.content.GetComponentInParent<RectMask2D>().rectTransform;
                Assert.That(clip.rect.height, Is.LessThanOrEqualTo(viewport.rect.height
                    - info.anchoredPosition.y - info.rect.height * info.localScale.y + 1));
                ui.Click("info");
                yield return null;
                Assert.That(page.map.Require<GameObject>("infoPanel").activeInHierarchy, Is.True);
                ui.Click(ui.Button("infoClose"), new Vector2(.5f, .035f));
                yield return page.WaitForBanner();
            }

            // 从按钮以外的左下空白处开始，以实际射线命中对象派发输入。
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(render.Camera,
                    viewport.TransformPoint(viewport.rect.min + new Vector2(6, 40))),
                scrollDelta = Vector2.down
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            var hit = hits.First(item => item.gameObject.transform.IsChildOf(render.Root.transform));
            pointer.pointerPressRaycast = hit;
            Assert.That(ExecuteEvents.ExecuteHierarchy(hit.gameObject, pointer, ExecuteEvents.scrollHandler),
                Is.SameAs(scroll.gameObject));
            float afterWheel = scroll.content.anchoredPosition.y;
            Assert.That(afterWheel, Is.GreaterThan(0));
            ExecuteEvents.ExecuteHierarchy(hit.gameObject, pointer, ExecuteEvents.beginDragHandler);
            pointer.position += Vector2.up * size.y * .5f;
            ExecuteEvents.ExecuteHierarchy(hit.gameObject, pointer, ExecuteEvents.dragHandler);
            ExecuteEvents.ExecuteHierarchy(hit.gameObject, pointer, ExecuteEvents.endDragHandler);
            float bottom = scroll.content.anchoredPosition.y;
            Assert.That(bottom, Is.GreaterThan(afterWheel));
            Assert.That(bottom, Is.EqualTo(scroll.content.rect.height - viewport.rect.height).Within(1));
            ui.Click(scroll.content.GetChild(4).GetComponent<GameButton>());
            yield return page.WaitForBanner();
            Assert.That(ui.Text("singlePrice"), Is.EqualTo("9"));
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(bottom).Within(1));
            CheckPickupCaption();
            ui.Click(covenant);
            yield return page.WaitForBanner();
            ui.Click(galaxy);
            yield return page.WaitForBanner();
            Assert.That(ui.Visible("GalaxyStage"), Is.Not.Null);
            ui.Capture("BannerBottom");
            // 只收窄可用高度，卡池总长度不变时，已选末项也应跟随可见区域移动。
            var window = (RectTransform)page.view.Root.transform;
            window.offsetMin += Vector2.up * 80;
            Canvas.ForceUpdateCanvases();
            yield return null;
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(bottom + 80).Within(1));
        }

        private static void Configure(SummonState state, SummonBanner mystic)
        {
            state.bookmarks = 226;
            state.mysticMedals = 530;
            state.galaxyBookmarks = 30;
            state.skystones = 600;
            state.goldTransmitStones = 4;
            state.banners[0].bookmarksPerDraw = 5;
            // Keep the ordinary pickup above the mystic, covenant and galaxy tabs.
            var ravi = new SummonBanner
            {
                id = "ravi", revision = Revision(8), title = "萝菲／席格勒赛斯",
                featuredHero = "c1019", featuredArtifact = "efw01", bookmarksPerDraw = 5, guaranteeAfter = 120,
                featuredHeroes = new[] { new SummonFeature { heroId = "c1019", skillId = "c1019.s3", poster = "ravi", background = "forest" } },
                entries = new[] { new SummonEntry { kind = "hero", templateId = "c1019", stars = 5, featured = true } }
            };
            state.banners = new[] { state.banners[0], ravi, mystic, Galaxy() };
        }

        // 验证切换保底档时两位固定英雄的头像和信息入口。Vector2Int size 为测试分辨率，返回 IEnumerator，按帧驱动界面并执行断言。
        [UnityTest, Timeout(60000)]
        public IEnumerator FixedHeroesKeepTheirIdentityWhenTheGuaranteeChanges([ValueSource(nameof(Sizes))] Vector2Int size)
        {
            using var render = new AnchorRenderScope(size);
            SummonState original = null;
            using var page = new Page(state =>
            {
                Configure(state, Mystic(false, "c2049", "c2036"));
                original = state;
            }, render, SummonClarityTests.Chinese());
            var ui = new Screen(page, render);
            yield return null;
            yield return null;
            ui.Named(MysticTab);
            yield return page.WaitForBanner();
            yield return null;
            ui.Capture("MysticFixed");
            ui.VerifyChoices(false);
            ui.VerifyPair("仆人克萝爱", "不法之徒克罗泽");
            ui.Click("ten");
            yield return null;
            ui.Capture("MysticTen");
            Assert.That(ui.Text("confirmCost"), Is.EqualTo("500"));
            Assert.That(ui.Text("confirmHeroName"), Is.EqualTo(ui.Text("moonName")));
            Assert.That(ui.Text("confirmHeroPity"), Does.Contain("191"));
            ui.Click("confirmNo");
            yield return page.WaitForBanner();
            ui.Click("info");
            yield return null;
            ui.Capture("MysticInfo");
            var notes = string.Join(" ", page.map.Require<GameObject>("infoNotes")
                .GetComponentsInChildren<GameText>().Select(label => label.text));
            Assert.That(notes, Does.Not.Contain("共享保底").And.Contain("191").And.Contain("106"));
            Assert.That(notes, Does.Contain("0.625%").And.Contain("0.9%"));
            // The close action belongs to the exposed area around the sheet.
            ui.Click(ui.Button("infoClose"), new Vector2(.5f, .035f));
            yield return page.WaitForBanner();
            var current = ui.Button("moonSelect");
            if (current.isActiveAndEnabled && current.IsInteractable()) ui.Click(current);
            yield return page.WaitForBanner();
            Assert.That(ui.Visible("MoonChoices"), Is.Null);
            var opened = page.ObserveInspections();
            ui.Click("moonInspect2");
            yield return null;
            CollectionAssert.AreEqual(new[] { "c2036" }, opened);
            Assert.That(page.map.Require<GameObject>("revealPanel").activeSelf, Is.False);
            ui.Click("moonSelect2");
            yield return page.WaitForBanner();
            yield return null;
            ui.Capture("FixedConfirm");
            Assert.That(ui.Replies.Calls, Is.Empty, "Preview and inspection cannot change the guarantee.");
            var response = JObject.FromObject(original).ToObject<SummonState>();
            Configure(response, Mystic(false, "c2049", "c2036", 4));
            yield return ui.ConfirmChoice(response, "c2036");
            ui.VerifyPair("仆人克萝爱", "不法之徒克罗泽", 4);
            ui.Capture("MysticFour");
            ui.Click("single");
            yield return null;
            Assert.That(ui.Text("confirmHeroName"), Is.EqualTo(ui.Text("moonName2")));
            Assert.That(ui.Text("confirmHeroPity"), Does.Contain("106"));
            ui.Click("confirmNo");
            yield return page.WaitForBanner();
            Assert.That(ui.Text("mysticBalance"), Is.EqualTo("530"));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator AvatarChoicesOnlyChangeTheirOwnGrade([ValueSource(nameof(Sizes))] Vector2Int size)
        {
            using var render = new AnchorRenderScope(size);
            SummonState original = null;
            using var page = new Page(state =>
            {
                Configure(state, Mystic(true, "c2049", "c2036"));
                original = state;
            }, render, SummonClarityTests.Chinese());
            var ui = new Screen(page, render);
            yield return null;
            yield return null;
            ui.Named(MysticTab);
            yield return page.WaitForBanner();
            yield return null;
            string five = "c2049", four = "c2036";
            ui.VerifyChoices(true);
            IEnumerator Choose(string side, string id, string otherGrade, string capture, bool cancel = false)
            {
                ui.Click("moonSelect" + side);
                yield return page.WaitForBanner();
                yield return null;
                var popup = ui.Visible("MoonChoices");
                Assert.That(popup, Is.Not.Null, "A configurable grade opens the chooser.");
                var buttons = popup.GetComponentsInChildren<GameButton>();
                if (ui.Replies.Calls.Count == 0)
                    Assert.That(buttons.Single(b => b.name == "MoonConfirm").IsInteractable(), Is.False,
                        "The current guarantee cannot be submitted again.");
                Assert.That(buttons.Any(b => b.name == "PickC" + otherGrade.Substring(1)), Is.False);
                var pick = buttons.Single(b => b.name == "PickC" + id.Substring(1));
                if (!cancel && capture != null) ui.Capture(capture);
                var previous = ui.Replies.Calls.Count;
                ui.Click(pick);
                yield return null;
                Assert.That(ui.Replies.Calls.Count, Is.EqualTo(previous), "Picking a preview must wait for confirmation.");
                if (cancel)
                {
                    if (capture != null) ui.Capture(capture);
                    ui.Named("MoonCancel");
                    yield return page.WaitForBanner();
                    yield return null;
                    Assert.That(ui.Visible("MoonChoices"), Is.Null);
                    Assert.That(ui.Replies.Calls.Count, Is.EqualTo(previous));
                    yield break;
                }
                if (side == "") five = id;
                else four = id;
                var response = JObject.FromObject(original).ToObject<SummonState>();
                int stars = side == "" ? 5 : 4;
                Configure(response, Mystic(true, five, four, stars));
                yield return ui.ConfirmChoice(response, id);
                ui.VerifyPair(five == "c2049" ? "仆人克萝爱" : "末日萝菲", four == "c2036" ? "不法之徒克罗泽" : "血剑卡琳", stars);
            }
            yield return Choose("", "c2019", "c2011", "MysticPreview", cancel: true);
            Assert.That(ui.Replies.Calls, Is.Empty);
            ui.VerifyPair("仆人克萝爱", "不法之徒克罗泽");

            yield return Choose("", "c2019", "c2011", "FiveChoices");
            yield return Choose("2", "c2011", "c2049", null, cancel: true);
            ui.VerifyPair("末日萝菲", "不法之徒克罗泽");
            yield return Choose("2", "c2011", "c2049", "FourChoices");
            ui.Capture("MysticChanged");
            ui.Click("covenant");
            yield return page.WaitForBanner();
            ui.Named(MysticTab);
            yield return page.WaitForBanner();
            ui.VerifyPair("末日萝菲", "血剑卡琳", 4);
            yield return Choose("", "c2049", "c2036", null);
            yield return Choose("2", "c2036", "c2019", null);
            Assert.That(ui.Text("mysticBalance"), Is.EqualTo("530"));
        }

        /// <summary>检查月光召唤的独立场景、卡池切换、付费及免费强化。</summary>
        /// <param name="size">Vector2Int，捕获窗口的宽高，单位为像素。</param>
        /// <returns>IEnumerator，逐帧等待交互及结算完成的测试序列。</returns>
        [UnityTest, Timeout(60000)]
        public IEnumerator GalaxyTracksProgressAndKeepsCurrenciesSeparate([ValueSource(nameof(Sizes))] Vector2Int size)
        {
            using var render = new AnchorRenderScope(size);
            using var page = new Page(state => Configure(state, Mystic(false, "c2049", "c2036")), render, SummonClarityTests.Chinese());
            var ui = new Screen(page, render);
            yield return null;
            yield return null;
            var hint = page.map.Require<GameText>("pity");
            var initialStyle = (hint.fontSharedMaterial, hint.fontSizeMax, hint.rectTransform.anchoredPosition);
            var galaxy = ui.Visible("GalaxyTab");
            Assert.That(galaxy, Is.Not.Null, "The galaxy tab is available without a featured hero.");
            ui.Click(galaxy.GetComponent<GameButton>());
            yield return page.WaitForBanner();
            yield return null;
            ui.Capture("Galaxy");
            Assert.That(ui.Visible("GalaxyStage"), Is.Not.Null);
            var heading = ui.Visible("GalaxyTitle").GetComponent<Image>();
            Assert.That(heading, Is.Not.Null, "简中月光召唤应使用录屏中的书法标题");
            Assert.That(heading.sprite.name, Is.EqualTo("LunarTitle"));
            Assert.That(ui.Visible("GalaxyTabTitle").GetComponent<Image>().sprite, Is.SameAs(heading.sprite));
            Assert.That(ui.Visible("GalaxyInfo").GetComponent<Image>().sprite.name, Is.EqualTo("LunarInfo"));
            Assert.That(heading.raycastTarget, Is.False);
            Assert.That(ui.Visible("GoldBase"), Is.Null);
            var backdrop = ui.Visible("MoonSky");
            Assert.That(backdrop, Is.Not.Null, "月光召唤需要独立的星云背景");
            var sky = backdrop.GetComponent<Image>();
            Assert.That(sky.sprite.name, Is.EqualTo("MoonSky"));
            Assert.That((Color32)sky.color, Is.EqualTo(new Color32(249, 249, 251, 255)));
            Assert.That(sky.material.IsKeywordEnabled("REFERENCE_BLACK_LEVEL"), Is.True);
            Assert.That(ui.Visible("MoonCount").GetComponent<Image>().sprite.name, Is.EqualTo("MoonCount"));
            var line = ui.Visible("NativeTopBarRule").GetComponent<Image>();
            Assert.That(line.sprite.name, Is.EqualTo("GrowSWhiteCcw"));
            Assert.That(line.rectTransform.anchorMax, Is.EqualTo(Vector2.up));
            Assert.That(ui.Visible("TopRightFade").transform.localScale.x, Is.EqualTo(-1f));
            foreach (var key in new[] { "info", "storage", "settings" })
            {
                var button = page.map.Require<GameButton>(key);
                Assert.That(button.targetGraphic.material.name, Is.EqualTo("SourceOverlay"));
                Assert.That(((Image)button.targetGraphic).sprite.name, Is.EqualTo("BtnCircleBlack76"));
                Assert.That(button.spriteState.pressedSprite.name, Is.EqualTo("BtnCircleBlack76P"));
            }
            Assert.That(ui.Text("pity"), Does.Contain("4~5★月光英雄").And.Contain("6次"));
            Assert.That(sky.raycastTarget, Is.False);
            Assert.That(galaxy.GetComponentsInChildren<Image>().Any(image => image.sprite && image.sprite.name == "MoonTab"), Is.True);
            var guides = ui.Visible("MoonGuides").GetComponent<RawImage>();
            Assert.That(guides.raycastTarget, Is.False);
            var surface = guides.texture as RenderTexture;
            Assert.That(surface && surface.IsCreated(), Is.True, "应显示两侧引导员");
            var guideCamera = Camera.allCameras.Single(camera => camera.targetTexture == surface);
            Assert.That(guideCamera.enabled, Is.True);
            yield return new WaitForSecondsRealtime(.55f);
            ui.Capture("GalaxyIdle");
            Assert.That(ui.Visible("Starlight"), Is.Null, "不能把页签放大后覆盖背景");
            Assert.That(page.map.Require<GameObject>("moonPanel").activeInHierarchy, Is.False);
            Assert.That(ui.Text("singlePrice"), Is.EqualTo("5"));
            var coin = page.map.Require<GameText>("moonBalance").GetComponentInParent<BindingMap>(true).Require<Image>("icon").sprite;
            Assert.That(page.map.Require<Image>("singleCoin").sprite, Is.Not.Null.And.SameAs(coin));
            // 校验概率分页。参数 bonus（bool）指定强化模式，返回 IEnumerator，等待打开并核对两列数据。
            IEnumerator Rates(bool bonus)
            {
                ui.Click("info");
                yield return null;
                ui.Click("infoRatesTab");
                yield return null;
                ui.Capture(bonus ? "BonusRates" : "GalaxyRates");
                // 检查一列。参数 key（string）是控件键，enhanced（bool）表示强化列，返回 void，差异触发断言。
                void VerifyColumn(string key, bool enhanced)
                {
                    var details = page.map.Require<RectTransform>(key).GetComponentsInChildren<GameText>()
                        .Select(t => t.text).ToArray();
                    CollectionAssert.Contains(details, enhanced ? "15%" : "2.5%");
                    CollectionAssert.Contains(details, enhanced ? "85%" : "27.5%");
                    Assert.That(details.Contains("70%"), Is.EqualTo(!enhanced));
                }
                VerifyColumn("infoHeroColumn", bonus);
                VerifyColumn("infoArtifactColumn", !bonus);
                ui.Click(ui.Button("infoClose"), new Vector2(.5f, .035f));
                yield return page.WaitForBanner();
            }
            yield return Rates(false);
            ui.Click("single");
            yield return null;
            ui.Capture("GalaxyConfirm");
            var quote = (SummonRequest)typeof(SummonWindowBinder).GetField("quote", Private).GetValue(page.binder);
            Assert.That(quote.payment, Is.EqualTo("galaxy_bookmarks"));
            Assert.That(quote.count, Is.EqualTo(1));
            Assert.That(ui.Text("confirmCost"), Is.EqualTo("5"));
            Assert.That(ui.Text("confirmPrompt"), Does.Contain("银河书签"));
            Assert.That(page.map.Require<Image>("confirmCoin").sprite, Is.SameAs(coin));
            page.AssertCurrencyFrame("galaxyBookmarks");
            ui.Click("confirmNo");
            yield return page.WaitForBanner();
            ui.Click("covenant");
            yield return page.WaitForBanner();
            Assert.That(ui.Visible("GalaxyStage"), Is.Null);
            Assert.That(guideCamera.enabled, Is.False, "切到誓约召唤应停止绘制引导员");
            yield return null;
            ui.Capture("CovenantSelected");
            var covenantMark = ui.Visible("CovenantMark")?.GetComponent<Image>();
            Assert.That(covenantMark, Is.Not.Null, "誓约页签应使用带星芒的简中美术字");
            Assert.That(covenantMark.sprite.name, Is.EqualTo("CovenantMark"));
            Assert.That(covenantMark.raycastTarget, Is.False);
            Assert.That(covenantMark.transform.IsChildOf(page.map.Require<GameButton>("covenant").transform), Is.True);
            Assert.That(page.map.Require<GameText>("covenantLabel").gameObject.activeInHierarchy, Is.False);
            Assert.That(covenantMark.overrideSprite, Is.SameAs(covenantMark.sprite));
            Assert.That(page.map.Require<Image>("singleCoin").sprite, Is.SameAs(page.map.Require<Image>("normalCoin").sprite));
            ui.Named(MysticTab);
            yield return page.WaitForBanner();
            yield return null;
            Assert.That(ui.Visible("GalaxyStage"), Is.Null);
            Assert.That((hint.fontSharedMaterial, hint.fontSizeMax, hint.rectTransform.anchoredPosition),
                Is.EqualTo(initialStyle), "月光召唤的文字样式不能改变神秘召唤");
            ui.VerifyPair("仆人克萝爱", "不法之徒克罗泽");
            Assert.That(ui.Text("singlePrice"), Is.EqualTo("50"));
            Assert.That(ui.Text("moonBalance"), Is.EqualTo("30"));
            ui.Named("GalaxyTab");
            yield return page.WaitForBanner();
            yield return null;
            Assert.That(guideCamera.enabled, Is.True);
            Assert.That(guides.texture, Is.SameAs(surface), "返回月光召唤应复用同一画面");
            Assert.That(covenantMark.isActiveAndEnabled, Is.True);
            Assert.That(covenantMark.overrideSprite.name, Is.EqualTo("CovenantIdle"));
            Assert.That(page.map.Require<Image>("covenantPoster").color.r, Is.GreaterThan(.7f).And.LessThan(1f));
            Assert.That(galaxy.GetComponentsInChildren<Image>().Any(image => image.sprite == covenantMark.sprite),
                Is.False, "月光页签不能叠加誓约标题");
            Assert.That(ui.Text("tenPrice"), Is.EqualTo("30"));
            Assert.That(ui.Text("tenLabel"), Does.Contain("6"));

            // 提交模拟抽取。payment（string）是支付方式，count（int）是抽取次数，返回 IEnumerator，等待回执和展示。
            IEnumerator Submit(string payment, int count)
            {
                int before = ui.Replies.Calls.Count;
                bool bonus = payment == "galaxy_bonus";
                ui.Replies.Respond = body => new
                {
                    requestId = (string)body["requestId"], bannerId = "galaxy", revision = Revision(9), count, payment,
                    galaxyBookmarks = 0, mysticMedals = 530, bookmarks = 226, cost = bonus ? 0 : 30,
                    bonusProgress = bonus ? 0 : 20, bonusAvailable = bonus ? 0 : 1,
                    results = Enumerable.Range(1, count).Select(index => new SummonReward
                    {
                        instanceId = payment + index, position = index, kind = "hero",
                        templateId = bonus ? "c2036" : "c3004", stars = bonus ? 4 : 3
                    }).ToArray()
                };
                ui.Click("confirmYes");
                var deadline = Time.realtimeSinceStartupAsDouble + 5;
                while (!ui.Button("skip").isActiveAndEnabled && Time.realtimeSinceStartupAsDouble < deadline)
                    yield return null;
                Assert.That(ui.Replies.Calls.Count, Is.EqualTo(before + 1));
                var draw = ui.Replies.Calls.Last();
                Assert.That((string)draw["request"], Is.EqualTo("POST /api/summon/draw"));
                Assert.That((string)draw["bannerId"], Is.EqualTo("galaxy"));
                Assert.That((string)draw["revision"], Is.EqualTo(Revision(9)));
                Assert.That((int)draw["count"], Is.EqualTo(count));
                Assert.That((string)draw["payment"], Is.EqualTo(payment));
                ui.Click("skip");
                yield return page.WaitForBanner();
                yield return null;
                Assert.That(page.map.Require<GameObject>("resultPanel").activeInHierarchy, Is.True);
                Assert.That(page.map.Require<RectTransform>("resultItems").GetComponentsInChildren<BindingMap>()
                    .Count(card => card.transform.parent == page.map.Require<RectTransform>("resultItems")), Is.EqualTo(count));
                Assert.That(ui.Button("resultAgain").gameObject.activeInHierarchy, Is.False,
                    "Neither a newly unlocked bonus nor a spent one should repeat the previous payment.");
                ui.Capture(bonus ? "BonusResult" : "GalaxyResult");
                ui.Click("resultClose");
                yield return page.WaitForBanner();
                yield return null;
                Assert.That(ui.Text("moonBalance"), Is.EqualTo("0"));
                Assert.That(ui.Text("balance"), Is.EqualTo("226"));
                Assert.That(ui.Text("mysticBalance"), Is.EqualTo("530"));
            }
            ui.Click("ten");
            yield return null;
            ui.Capture("GalaxyBatch");
            Assert.That(ui.Text("confirmCost"), Is.EqualTo("30"));
            yield return Submit("galaxy_bookmarks", 6);
            ui.Capture("GalaxyBonus");
            var price = page.map.Require<GameText>("singlePrice");
            price.ForceMeshUpdate();
            Assert.That(price.text, Does.Contain("免费"));
            Assert.That(price.isTextTruncated, Is.False, "The free price must fit the single-draw plate.");
            yield return Rates(true);
            ui.Click("covenant");
            yield return page.WaitForBanner();
            Assert.That(ui.Visible("GalaxyStage"), Is.Null);
            ui.Named("GalaxyTab");
            yield return page.WaitForBanner();
            yield return null;
            Assert.That(ui.Text("moonBalance"), Is.EqualTo("0"));
            Assert.That(ui.Text("singleLabel"), Is.EqualTo("强化召唤"));
            Assert.That(ui.Text("singlePrice"), Is.EqualTo("免费"));
            Assert.That(ui.Button("ten").isActiveAndEnabled && ui.Button("ten").IsInteractable(), Is.False);
            ui.Click("single");
            yield return null;
            ui.Capture("BonusConfirm");
            Assert.That(ui.Text("confirmPrompt"), Does.Contain("免费强化"));
            Assert.That(ui.Text("confirmCost"), Is.EqualTo("0"));
            Assert.That(page.map.Require<Image>("confirmCoin").isActiveAndEnabled, Is.False);
            Assert.That(page.map.Require<RectTransform>("confirmPriceRow").gameObject.activeInHierarchy, Is.False);
            ui.Click("confirmNo");
            yield return page.WaitForBanner();
            Assert.That(ui.Replies.Calls.Count, Is.EqualTo(1));
            Assert.That(ui.Text("singlePrice"), Is.EqualTo("免费"));
            ui.Click("single");
            yield return null;
            yield return Submit("galaxy_bonus", 1);
            ui.Capture("GalaxyReset");
            Assert.That(ui.Text("singlePrice"), Is.EqualTo("5"));
            Assert.That(ui.Text("tenPrice"), Is.EqualTo("50"));
            ui.Click("single");
            yield return null;
            Assert.That(ui.Text("confirmBody"), Is.EqualTo("材料不足"));
            ui.Click("confirmNo");
            yield return page.WaitForBanner();
            Assert.That(ui.Replies.Calls.Count, Is.EqualTo(2));
        }
    }
}
#endif
