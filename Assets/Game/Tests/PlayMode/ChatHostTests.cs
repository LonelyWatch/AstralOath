#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.ChannelChat;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    // Actual UIViewRegistry and ChatNotice/ChatEntry prefabs; only asset delivery
    // and message arrival are local. No account, HTTP or persistent asset writes.
    public sealed class ChatHostTests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // 检查两种出货消息与普通文本互换时的文案和样式，无参数，返回 IEnumerator 等待气泡实际绘制。
        [UnityTest]
        public IEnumerator RewardsDisplayTheNamedItemWithoutTreatingThePlayerAsMarkup()
        {
            using var fixture = new Fixture();
            fixture.Resolve((kind,id) => Task.FromResult(id == "a1" ? "秋端染刀" : "海边的维尔萝娜"));
            foreach (bool hero in new[] {false,true})
            {
                fixture.Reward(hero);
                yield return Until(()=>fixture.View!=null && fixture.View.Group.alpha==1f, "Missing drop notice");
                yield return null;
                var view = fixture.View;
                view.Body.ForceMeshUpdate();
                Assert.That(view.Body.GetParsedText(), Is.EqualTo("玩家＜b＞小橙子召唤了"+(hero?"海边的维尔萝娜英雄。":"秋端染刀神器。")));
                Assert.That(view.Body.text, Does.Contain(hero?"#D65D0C":"#23850C").And.Contain("#3579C1"));
                Assert.That(view.Body.isTextTruncated, Is.False);
                Assert.That(view.Sender.gameObject.activeSelf, Is.False);
                Assert.That(view.Sticker.gameObject.activeSelf, Is.False);
                Assert.That(view.Group.blocksRaycasts, Is.False);
                var directory = Environment.GetEnvironmentVariable("ASTRAL_CHAT_CAPTURE_DIR");
                if(!string.IsNullOrWhiteSpace(directory))
                    UiProof.Save(fixture.Portal.GetComponent<Canvas>(),directory,hero?"Hero":"Artifact");
                fixture.Receive("plain <color=blue>");
                yield return Visible(fixture,"plain <color=blue>");
                Assert.That(fixture.View.Sender.gameObject.activeSelf,Is.True);
            }
        }

        // 检查异步查名不会覆盖后来的文本，无参数，返回 IEnumerator 等待旧的查名请求结束。
        [UnityTest]
        public IEnumerator LateRewardCannotReplaceTheLatestBubble()
        {
            using var fixture = new Fixture();
            var pending = new TaskCompletionSource<string>();
            fixture.Resolve((kind,id) => pending.Task);
            fixture.Reward(true);
            fixture.Receive("newer");
            yield return Visible(fixture,"newer");
            pending.SetResult("旧英雄");
            yield return null;
            Assert.That(fixture.View.Body.text, Is.EqualTo(":newer"));
        }

        [UnityTest]
        public IEnumerator HiddenHomeAndBattleWithoutAnyEntryStillShowTheLoginNotice()
        {
            using var fixture = new Fixture();
            fixture.BindHeader();
            fixture.Home.SetActive(false);
            fixture.Receive("hidden home");
            yield return Visible(fixture, "hidden home");
            AssertIndependent(fixture);
            fixture.DropHeader();
            fixture.Call("Clear");
            fixture.Receive("battle without entry");
            yield return Visible(fixture, "battle without entry");
            AssertIndependent(fixture);
            Assert.That(fixture.Source.Calls, Is.EqualTo(1), "A page change must reuse the login-owned view.");
        }

        [UnityTest]
        public IEnumerator NoticeOverAModalDoesNotInheritThePageOrModalAlpha()
        {
            using var fixture = new Fixture();
            fixture.BindHeader();
            fixture.Home.GetComponent<CanvasGroup>().alpha = .15f;
            var modal = new GameObject("NoticeTestModal", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            try
            {
                var modalCanvas = modal.GetComponent<Canvas>(); modalCanvas.renderMode = RenderMode.ScreenSpaceOverlay; modalCanvas.sortingOrder = 220;
                modal.GetComponent<CanvasGroup>().alpha = .25f;
                fixture.Receive("above modal");
                yield return Visible(fixture, "above modal");
                AssertIndependent(fixture);
                Assert.That(fixture.Portal.GetComponent<Canvas>().sortingOrder, Is.GreaterThan(modalCanvas.sortingOrder));
                Assert.That(fixture.View.Group.GetComponentsInParent<CanvasGroup>(true).Aggregate(1f, (alpha, group) => alpha * group.alpha),
                    Is.EqualTo(1f).Within(.0001f), "A modal/page fade must not attenuate the independent notice.");
                Assert.That(fixture.View.Group.blocksRaycasts || fixture.View.Group.interactable, Is.False);
                Assert.That(fixture.Portal.GetComponent<GraphicRaycaster>(), Is.Null, "The passive portal must not intercept battle/modal input.");
            }
            finally { Object.DestroyImmediate(modal); }
        }

        [UnityTest]
        public IEnumerator KnownStickerUsesItsCentredImageAndTextReplacesItWithoutResidue()
        {
            using var fixture = new Fixture();
            fixture.BindHeader();
            fixture.Receive("ordinary baseline");
            yield return Visible(fixture, "ordinary baseline");
            var ordinarySize = fixture.View.Surface.sizeDelta;
            Assert.That(ordinarySize.y, Is.EqualTo(62.1f));
            Assert.That(fixture.View.Surface.anchoredPosition, Is.EqualTo(new Vector2(72.7f, -13.5f)));
            Assert.That(fixture.View.Sender.rectTransform.anchoredPosition.y, Is.EqualTo(-25.2f));
            Assert.That(fixture.View.Arrow.anchoredPosition, Is.EqualTo(new Vector2(9.9f, -18.75f)));
            Assert.That(fixture.View.Arrow.rect.size, Is.EqualTo(new Vector2(36, 21)));

            fixture.ReceiveSticker("c5128_yawn_001");
            yield return Until(() => fixture.View.Group.alpha == 1f, "The replacement notice did not finish opening.");
            Assert.That(fixture.View.Body.gameObject.activeSelf, Is.False, "A known sticker must not show the text placeholder.");
            var sticker = fixture.View.Root.GetComponent<BindingMap>().Require<Image>("sticker");
            Assert.That(sticker.gameObject.activeInHierarchy, Is.True);
            Assert.That(SourceAssetKey.Of(sticker.sprite), Is.EqualTo("c5128_yawn_001"));
            Assert.That(fixture.View.Sender.text, Is.EqualTo("Fixture sender:"));
            Assert.That(sticker.preserveAspect, Is.True);
            Assert.That(sticker.raycastTarget, Is.False);
            Assert.That(sticker.rectTransform.rect.size, Is.EqualTo(new Vector2(205.5f, 165f)));
            Assert.That(sticker.rectTransform.anchoredPosition, Is.EqualTo(new Vector2(-2.25f, -33.6f)));
            Assert.That(sticker.rectTransform.localPosition.y, Is.LessThan(fixture.View.Sender.rectTransform.localPosition.y));
            Assert.That(fixture.View.Surface.sizeDelta, Is.EqualTo(new Vector2(275.4f, 223.8f)));
            Assert.That(fixture.View.Surface.anchoredPosition, Is.EqualTo(new Vector2(57.9f, -12.6f)));
            Assert.That(fixture.View.Arrow.anchoredPosition, Is.EqualTo(new Vector2(-2.25f, -18.3f)));

            fixture.Receive("ordinary baseline");
            yield return Visible(fixture, "ordinary baseline");
            Assert.That(fixture.View.Body.gameObject.activeInHierarchy, Is.True);
            Assert.That(sticker.gameObject.activeSelf, Is.False);
            Assert.That(sticker.sprite, Is.Null);
            Assert.That(fixture.View.Surface.sizeDelta, Is.EqualTo(ordinarySize));
            Assert.That(fixture.Source.Calls, Is.EqualTo(1), "Replacement must reuse the login-owned view and its resident art.");
        }

        [UnityTest]
        public IEnumerator UnknownStickerKeepsTheFallbackAndClearsThePreviousImage()
        {
            using var fixture = new Fixture();
            fixture.ReceiveSticker("missing_notice_art");
            yield return Visible(fixture, ChannelChatLabels.Text("stickerNotice"));
            var sticker = fixture.View.Root.GetComponent<BindingMap>().Require<Image>("sticker");
            Assert.That(sticker.gameObject.activeSelf, Is.False);
            Assert.That(sticker.sprite, Is.Null);

            fixture.ReceiveSticker("c1001_smile_001");
            yield return Until(() => sticker.gameObject.activeInHierarchy && fixture.View.Group.alpha == 1f, "The known sticker never opened.");
            fixture.ReceiveSticker("missing_notice_art");
            yield return Visible(fixture, ChannelChatLabels.Text("stickerNotice"));
            Assert.That(sticker.gameObject.activeSelf, Is.False);
            Assert.That(sticker.sprite, Is.Null);
        }

        [UnityTest]
        public IEnumerator ClearCancelsPendingAndVisibleGenerationsWithoutResurrection()
        {
            using var fixture = new Fixture { Source = { Delayed = true } };
            fixture.Receive("stale pending text");
            Assert.That(fixture.Source.Pending, Is.Not.Null);
            fixture.Call("Clear");
            fixture.Source.Complete();
            yield return Until(() => fixture.View != null, "Notice load must settle after Clear.");
            yield return HiddenFor(fixture, .25f);
            fixture.Receive("current text");
            yield return Visible(fixture, "current text");
            fixture.Call("Clear");
            yield return HiddenFor(fixture, .3f);
            fixture.Reading = true;
            fixture.Receive("reading suppression");
            yield return HiddenFor(fixture, .15f);
            Assert.That(fixture.View.Body.text, Is.EqualTo(":current text"));
            Assert.That(fixture.Source.Calls, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ClosingLoginDestroysItsLivePortalAndReleasesAllAssetScopes()
        {
            using var fixture = new Fixture();
            fixture.Receive("live at logout");
            yield return Visible(fixture, "live at logout");
            var root = fixture.View.Root;
            Assert.That(fixture.Source.ActiveLeases, Is.EqualTo(1));
            fixture.Login.Dispose();
            yield return null;
            Assert.That(root == null, Is.True);
            Assert.That(fixture.CreatedPortals.All(portal => !portal), Is.True);
            Assert.That(fixture.Source.ActiveLeases, Is.Zero);
            Assert.That(fixture.Source.Releases, Is.EqualTo(fixture.Source.Calls));
            fixture.Receive("after logout");
            yield return null;
            Assert.That(fixture.Source.Calls, Is.EqualTo(1));
            Assert.That(fixture.CreatedPortals.Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ClosingLoginCancelsTheActualPendingLoadAndDestroysItsPortal()
        {
            using var fixture = new Fixture { Source = { Delayed = true } };
            fixture.Receive("loading at logout");
            var pending = fixture.Source.Pending;
            Assert.That(pending, Is.Not.Null); Assert.That(pending.Task.IsCompleted, Is.False);
            fixture.Login.Dispose();
            yield return Until(() => pending.Task.IsCompleted && fixture.Source.FinishedLoads == 1, "Login close must cancel the pending asset delivery.");
            yield return null;
            Assert.That(pending.Task.IsCanceled, Is.True);
            Assert.That(fixture.CreatedPortals.All(portal => !portal), Is.True);
            Assert.That(fixture.Source.ActiveLeases, Is.Zero);
            Assert.That(fixture.Source.Releases, Is.EqualTo(1));
            Assert.That(fixture.View == null || !fixture.View.Root, Is.True);
        }

        [UnityTest]
        public IEnumerator FailedLoadsCanRetryWithoutAccumulatingPortalsOrResourceLeases()
        {
            using var fixture = new Fixture { Source = { Failures = 2 } };
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                LogAssert.Expect(LogType.Warning, "Chat notice: IOException");
                fixture.Receive("failed attempt " + attempt);
                int expected = attempt;
                yield return Until(() => fixture.Source.FinishedLoads == expected, "The failed load must finish.");
                yield return null;
                Assert.That(fixture.Source.ActiveLeases, Is.Zero);
                Assert.That(fixture.CreatedPortals.All(portal => !portal), Is.True, "Every failed opening must destroy its own portal.");
                Assert.That(fixture.Field("loading"), Is.Null, "A failed Task must not permanently poison retries.");
            }
            fixture.Receive("successful retry");
            yield return Visible(fixture, "successful retry");
            Assert.That(fixture.Source.Calls, Is.EqualTo(3));
            Assert.That(fixture.Source.ActiveLeases, Is.EqualTo(1));
            Assert.That(fixture.CreatedPortals.Count(portal => portal), Is.EqualTo(1));
            fixture.Login.Dispose(); yield return null;
            Assert.That(fixture.Source.Releases, Is.EqualTo(3));
            Assert.That(fixture.CreatedPortals.All(portal => !portal), Is.True);
        }

        static IEnumerator Visible(Fixture fixture, string body)
        {
            yield return Until(() => fixture.View != null && fixture.View.Body.text == ":" + body && fixture.View.Group.alpha == 1f,
                "The actual Binder must finish showing the requested message.");
            Assert.That(fixture.View.Root.activeInHierarchy, Is.True, "UIViewRegistry creates hidden roots; the notice owner must actually show its view.");
            Assert.That(fixture.View.Sender.text, Is.EqualTo("Fixture sender"));
            Assert.That(fixture.View.Sender.richText || fixture.View.Body.richText, Is.False);
        }
        static IEnumerator HiddenFor(Fixture fixture, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            do
            {
                Assert.That(fixture.View.Group.alpha, Is.EqualTo(0f));
                yield return null;
            } while (Time.realtimeSinceStartup < until);
        }
        static IEnumerator Until(Func<bool> complete, string message)
        {
            float until = Time.realtimeSinceStartup + 3f;
            while (!complete()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), message); yield return null; }
        }
        static void AssertIndependent(Fixture fixture)
        {
            var portal = fixture.Portal;
            Assert.That(portal, Is.Not.Null);
            Assert.That(portal.parent, Is.Null);
            Assert.That(fixture.View.Root.transform.IsChildOf(portal), Is.True);
            Assert.That(portal.IsChildOf(fixture.Home.transform), Is.False);
            var canvas = portal.GetComponent<Canvas>();
            Assert.That(canvas.isRootCanvas, Is.True);
            Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(portal.gameObject.activeInHierarchy, Is.True);
        }

        sealed class Fixture : IDisposable
        {
            internal readonly BindingScope Login;
            internal readonly GameObject Home;
            internal readonly Delivery Source;
            internal readonly List<GameObject> CreatedPortals = new List<GameObject>();
            readonly object host;
            readonly Type type;
            BindingScope headerScope;
            GameObject header;
            internal bool Reading;
            internal ChatNotice View => (ChatNotice)Field("view");
            internal RectTransform Portal => (RectTransform)Field("portal");
            internal Fixture()
            {
                type = Assembly.Load("AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.ChatNoticeHost");
                Assert.That(type, Is.Not.Null);
                var ctor = type.GetConstructor(Members, null, new[] { typeof(UIViewRegistry), typeof(IAssetService), typeof(BindingScope), typeof(Func<bool>) }, null);
                Assert.That(ctor, Is.Not.Null, "ChatNoticeHost must take the explicit login BindingScope; page-owned portals cannot survive battle.");
                Source = new Delivery();
                Login = new BindingScope(default);
                Home = new GameObject("NoticeTestHome", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
                Home.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                host = ctor.Invoke(new object[] { new UIViewRegistry(), Source, Login, (Func<bool>)(() => Reading) });
                Source.Opened = () =>
                {
                    Assert.That(Portal, Is.Not.Null);
                    Assert.That(CreatedPortals.Contains(Portal.gameObject), Is.False, "Each real load owns one distinct portal.");
                    CreatedPortals.Add(Portal.gameObject);
                };
            }
            internal object Field(string name) => type.GetField(name, Members).GetValue(host);
            // 注入查名服务，resolve 为 Func<string,string,Task<string>> 奖品解析器，返回 void。
            internal void Resolve(Func<string,string,Task<string>> resolve)
                => type.GetProperty("RewardNameAsync",Members).SetValue(host, resolve);
            // 发送测试奖励，hero 为 bool 表示英雄或神器，返回 void。
            internal void Reward(bool hero) => Call("Receive",new ChatMessage
            { id="512",channel=1,kind=hero?"hero5":"artifact5",templateId=hero?"h1":"a1",player=new ChatSender { id="test",displayName="<b>小橙子" } });
            internal void Call(string name, params object[] args)
            {
                try { type.GetMethod(name, Members).Invoke(host, args); }
                catch (TargetInvocationException error) { throw error.InnerException; }
            }
            internal void Receive(string body) => Call("Receive", new ChatMessage
            { id = Guid.NewGuid().ToString("N"), channel = 1, kind = "text", text = body, player = new ChatSender { id = "fixture-remote", displayName = "Fixture sender" } });
            internal void ReceiveSticker(string stickerId) => Call("Receive", new ChatMessage
            { id = Guid.NewGuid().ToString("N"), channel = 1, kind = "sticker", stickerId = stickerId, player = new ChatSender { id = "fixture-remote", displayName = "Fixture sender" } });
            internal void BindHeader()
            {
                var prefab = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/ChannelChat/Res/Prefab/ChatEntry.prefab");
                Assert.That(prefab, Is.Not.Null);
                header = Object.Instantiate(prefab, Home.transform, false); header.SetActive(true);
                var map = header.GetComponent<BindingMap>(); Assert.That(map, Is.Not.Null); map.Require<GameButton>("button");
                headerScope = new BindingScope(Login.Token); Login.Add(headerScope.Dispose);
                Call("Bind", map, headerScope);
            }
            internal void DropHeader() { headerScope?.Dispose(); if (header) Object.DestroyImmediate(header); header = null; }
            public void Dispose()
            {
                Login.Dispose(); DropHeader();
                foreach (var portal in CreatedPortals) if (portal) Object.DestroyImmediate(portal);
                if (Home) Object.DestroyImmediate(Home);
            }
        }

        sealed class Delivery : IAssetService
        {
            internal int Calls, ActiveLeases, Releases, FinishedLoads, Failures;
            internal bool Delayed;
            internal Action Opened;
            internal TaskCompletionSource<GameObject> Pending;
            GameObject prefab;
            public async Task<T> LoadAsync<T>(string address, BindingScope owner) where T : Object
            {
                Assert.That(address, Is.EqualTo("chat/notice")); Assert.That(typeof(T), Is.EqualTo(typeof(GameObject)));
                owner.Token.ThrowIfCancellationRequested(); Calls++; ActiveLeases++;
                owner.Add(() => { ActiveLeases--; Releases++; }); Opened?.Invoke();
                try
                {
                    if (Failures > 0) { Failures--; throw new IOException("Explicit fixture asset failure."); }
                    prefab = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/ChannelChat/Res/Prefab/ChatNotice.prefab");
                    Assert.That(prefab, Is.Not.Null, "Use the real generated ChatNotice prefab, never a replacement view.");
                    if (!Delayed) return prefab as T;
                    Pending = new TaskCompletionSource<GameObject>();
                    using (owner.Token.Register(() => Pending.TrySetCanceled())) return await Pending.Task as T;
                }
                finally { FinishedLoads++; }
            }
            internal void Complete() { Assert.That(Pending, Is.Not.Null); Pending.TrySetResult(prefab); }
        }
    }
}
#endif
