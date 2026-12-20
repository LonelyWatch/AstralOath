#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Editor;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ArenaDirectoryRefreshTests
    {
        private sealed class Assets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                string file = address == ArenaDirectory.Address ? "Res/Prefab/ArenaDirectory.prefab"
                    : address == ArenaCreateRoom.Address ? "Res/Prefab/ArenaCreateRoom.prefab" : "Configs/arena-zh-hans.json";
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Arena/" + file));
            }
        }

        private sealed class DirectoryTransport : HttpMessageHandler
        {
            public const string Room = "{\"id\":\"r1\",\"name\":\"模拟战\",\"rule\":\"basic\",\"host\":{\"id\":\"two\",\"displayName\":\"云朵\",\"avatarId\":\"c1002\"},\"capacity\":8,\"memberCount\":1}";
            public string Entries = Room;
            public bool InRoom, Overlap, HoldList;
            public int Current, Lists, Audits;
            public readonly TaskCompletionSource<bool> ReleaseAudit = new TaskCompletionSource<bool>();
            private int readingMembership;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                if (request.Headers.Authorization?.Parameter != "directory-test") throw new InvalidOperationException("Missing account");
                switch (request.RequestUri.AbsolutePath)
                {
                    case "/api/arena/rooms/current":
                        ++Current;
                        Interlocked.Increment(ref readingMembership);
                        try { await Task.Delay(120, token); }
                        finally { Interlocked.Decrement(ref readingMembership); }
                        return InRoom ? Json("{\"room\":" + Room + "}") : new HttpResponseMessage(HttpStatusCode.NoContent);
                    case "/api/arena/rooms":
                        ++Lists;
                        Overlap |= Volatile.Read(ref readingMembership) != 0;
                        await Task.Delay(HoldList ? Timeout.Infinite : 120, token);
                        return Json("{\"rooms\":[" + Entries + "]}");
                    case "/api/arena/telemetry":
                        ++Audits;
                        await ReleaseAudit.Task;
                        return new HttpResponseMessage(HttpStatusCode.NoContent);
                    default: throw new InvalidOperationException(request.RequestUri.AbsolutePath);
                }
            }

            private static HttpResponseMessage Json(string json) => new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new StringContent(json) };
        }

        [UnityTest]
        public IEnumerator ManualRefreshReusesRowsAndChecksMembershipWhileFetchingTheList()
        {
            var transport = new DirectoryTransport();
            using var lifetime = new BindingScope(default);
            using var windows = new WindowCoordinator(lifetime.Token);
            using var api = new ArenaApi(new Uri("http://localhost/"), lifetime.Token,
                new GameAccountSession("directory-test", "local", "Local", "c1001"), transport);
            using var render = new AnchorRenderScope(ArenaReferenceCapture.Size(2464,1200));
            var canvas = render.Root;
            var raycaster=canvas.AddComponent<GraphicRaycaster>();
            var events = EventSystem.current ? null : new GameObject("DirectoryEvents", typeof(EventSystem));
            try
            {
                var assets = new Assets();
                var registry = new UIViewRegistry();
                registry.Register<ArenaDirectory>();
                registry.Register<ArenaCreateRoom>();
                var directory = registry.CreateAsync<ArenaDirectory>(assets, canvas.transform, lifetime);
                var create = registry.CreateAsync<ArenaCreateRoom>(assets, canvas.transform, lifetime);
                var labels = ArenaLabels.LoadAsync(assets, lifetime, "zh-Hans", "ja");
                yield return new WaitUntil(() => directory.IsCompleted && create.IsCompleted && labels.IsCompleted);
                var view = directory.Result;
                ArenaRoomState entered = null;
                var binder = new ArenaDirectoryBinder(view, create.Result, labels.Result, api, windows,
                    (state, _) => { entered = state; return Task.CompletedTask; }, () => Task.CompletedTask, "Local");
                var art=Task.FromResult(TestCharacterArt.Open(lifetime));
                var slowAvatar=new TaskCompletionSource<CharacterUiArt>();
                int loads=0;
                binder.LoadCharacterArt=()=>++loads==2 ? slowAvatar.Task : art;
                var timer = Stopwatch.StartNew();
                var opening = binder.OpenAsync(lifetime);
                yield return new WaitUntil(() => opening.IsCompleted);
                opening.GetAwaiter().GetResult();
                long cold = timer.ElapsedMilliseconds;
                GameObject VisibleRow() => view.List.content.Cast<Transform>().Single(item => item.gameObject.activeSelf).gameObject;
                var initial = VisibleRow();
                var portrait=initial.GetComponent<BindingMap>().Require<BindingMap>("avatar").Require<Image>("portrait");
                Assert.That(portrait.sprite,Is.SameAs(TestCharacterArt.Thumb("c1002")));
                ArenaRoomEventTests.Record(render,"DirectoryOne");
                yield return DragAndRelease(view.List,render,raycaster,"DirectoryOneDrag");
                transport.Overlap = false;
                timer.Restart();
                view.Refresh.onClick.Invoke();
                view.Refresh.onClick.Invoke();
                yield return new WaitUntil(() => view.Create.interactable);
                UnityEngine.Debug.Log($"ARENA_DIRECTORY_TIMING coldMs={cold} warmMs={timer.ElapsedMilliseconds} latencyPerReadMs=120");
                Assert.That(transport.Current, Is.EqualTo(2));
                Assert.That(transport.Lists, Is.EqualTo(2));
                Assert.That(transport.Audits, Is.EqualTo(1));
                Assert.That(transport.ReleaseAudit.Task.IsCompleted, Is.False);
                Assert.That(transport.Overlap, Is.True, "The manual refresh waited an extra round trip for membership.");
                Assert.That(VisibleRow(), Is.SameAs(initial), "An unchanged snapshot must retain the visible row.");
                transport.Entries = DirectoryTransport.Room.Replace("\"memberCount\":1", "\"memberCount\":2");
                view.Refresh.onClick.Invoke();
                yield return new WaitUntil(() => view.Create.interactable);
                Assert.That(VisibleRow().GetComponent<BindingMap>().Require<GameText>("count").text, Is.EqualTo("2/8"));
                Assert.That(loads,Is.EqualTo(1),"Count changes must not reload the host portrait.");
                Assert.That(portrait.sprite,Is.SameAs(TestCharacterArt.Thumb("c1002")));
                transport.Entries = DirectoryTransport.Room.Replace("c1002","c1003");
                view.Refresh.onClick.Invoke();
                yield return new WaitUntil(() => view.Create.interactable);
                Assert.That(loads,Is.EqualTo(2));
                Assert.That(portrait.enabled,Is.False,"A reused row must not show the previous host's face.");
                transport.Entries = DirectoryTransport.Room.Replace("r1","r2").Replace("c1002","c1004");
                view.Refresh.onClick.Invoke();
                yield return new WaitUntil(() => view.Create.interactable);
                Assert.That(VisibleRow(),Is.SameAs(initial));
                slowAvatar.SetResult(art.Result);
                yield return null;
                Assert.That(portrait.sprite,Is.SameAs(TestCharacterArt.Thumb("c1004")),
                    "A late thumbnail from a previous room must not overwrite the new one.");
                transport.Entries = string.Join(",", Enumerable.Range(1, 15).Select(i =>
                    DirectoryTransport.Room.Replace("r1", "room-" + i)));
                view.Refresh.onClick.Invoke();
                yield return new WaitUntil(() => view.Create.interactable);
                Canvas.ForceUpdateCanvases();
                view.List.verticalNormalizedPosition = .4f;
                var offset = view.List.content.anchoredPosition.y;
                Assert.That(offset, Is.GreaterThan(1f));
                yield return null;
                ArenaRoomEventTests.Record(render,"DirectoryScrolled");
                view.Refresh.onClick.Invoke();
                yield return new WaitUntil(() => view.Create.interactable);
                Assert.That(view.List.content.anchoredPosition.y, Is.EqualTo(offset).Within(1f));
                transport.Entries = "";
                view.Refresh.onClick.Invoke();
                yield return new WaitUntil(() => view.Create.interactable);
                Assert.That(view.List.content.Cast<Transform>().Any(row => row.gameObject.activeSelf), Is.False);
                yield return DragAndRelease(view.List,render,raycaster,"DirectoryEmptyDrag");
                ArenaRoomEventTests.Record(render,"DirectoryRebound");
                transport.InRoom = true;
                transport.HoldList = true;
                transport.Entries = DirectoryTransport.Room;
                view.Refresh.onClick.Invoke();
                yield return new WaitUntil(() => view.Create.interactable);
                Assert.That(entered?.room?.id, Is.EqualTo("r1"));
                Assert.That(view.List.content.Cast<Transform>().Any(row => row.gameObject.activeSelf), Is.False,
                    "Membership must take precedence over the directory result.");
            }
            finally { transport.ReleaseAudit.TrySetResult(true); lifetime.Dispose(); if (events) Object.Destroy(events); }
        }

        private static IEnumerator DragAndRelease(ScrollRect list,AnchorRenderScope render,GraphicRaycaster raycaster,string state)
        {
            Canvas.ForceUpdateCanvases();
            var hint = list.GetComponentInChildren<Scrollbar>(true);
            Assert.That(hint, Is.Not.Null);
            Assert.That(list.movementType, Is.EqualTo(ScrollRect.MovementType.Elastic));
            var drag = new PointerEventData(EventSystem.current)
            {
                button=PointerEventData.InputButton.Left,
                position=RectTransformUtility.WorldToScreenPoint(render.Camera,list.viewport.position),
                pointerPressRaycast=new RaycastResult {module=raycaster}
            };
            list.OnInitializePotentialDrag(drag);
            list.OnBeginDrag(drag);
            drag.position += Vector2.down * 100;
            list.OnDrag(drag);
            yield return null;
            Assert.That(list.content.anchoredPosition.y, Is.LessThan(-1f));
            Assert.That(hint.gameObject.activeInHierarchy, Is.True);
            Assert.That(hint.GetComponent<CanvasGroup>().alpha, Is.GreaterThan(0));
            Assert.That(hint.size, Is.InRange(.01f, .999f));
            ArenaRoomEventTests.Record(render,state);
            list.OnEndDrag(drag);
            var limit = Time.realtimeSinceStartup + 2f;
            while (Mathf.Abs(list.content.anchoredPosition.y) > 1 && Time.realtimeSinceStartup < limit) yield return null;
            Assert.That(list.content.anchoredPosition.y, Is.EqualTo(0f).Within(1f));
        }
    }
}
#endif
