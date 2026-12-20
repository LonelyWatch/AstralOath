#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Editor;
using Newtonsoft.Json.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ArenaRoomEventTests
    {
        private sealed class PendingSocket : MemoryStream
        {
            internal readonly TaskCompletionSource<int> PendingRead = new TaskCompletionSource<int>();
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) => PendingRead.Task;
        }

        private sealed class SocketTransport : HttpMessageHandler
        {
            internal readonly PendingSocket Stream = new PendingSocket();
            internal readonly TaskCompletionSource<HttpResponseMessage> Response = new TaskCompletionSource<HttpResponseMessage>();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
                request.RequestUri.AbsolutePath.EndsWith("/events", StringComparison.Ordinal)
                    ? Task.FromResult(new HttpResponseMessage { Content = new StreamContent(Stream) })
                    : Response.Task;
        }

        public enum SocketScenario { ClosingRoom, LiveRoom, ClosingDraft, LiveDraft, ClosingRoomWebRead, LiveRoomWebRead }
        private static readonly SocketScenario[] SocketScenarios = (SocketScenario[])Enum.GetValues(typeof(SocketScenario));

        [UnityTest, Timeout(5000)]
        public IEnumerator WindowsSocketAbortRespectsRoomAndDraftLifetimes([ValueSource(nameof(SocketScenarios))] SocketScenario scenario)
        {
            bool webRead = scenario is SocketScenario.ClosingRoomWebRead or SocketScenario.LiveRoomWebRead;
            bool feed = webRead || scenario is SocketScenario.ClosingRoom or SocketScenario.LiveRoom;
            bool leaving = scenario is SocketScenario.ClosingRoom or SocketScenario.ClosingDraft or SocketScenario.ClosingRoomWebRead;
            using var scope = new CancellationTokenSource();
            var transport = new SocketTransport();
            using var api = new ArenaApi(new Uri("http://localhost/"), default,
                new GameAccountSession("room-test", "local", "Local", "c1001"), transport);
            var subscribe = typeof(ArenaApi).GetMethod("WatchRoomEventsAsync",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Func<string, Task> receive = _ => Task.CompletedTask;
            Task request = feed ? (Task)subscribe.Invoke(api, new object[] { "r", receive, scope.Token }) :
                api.DraftAsync("r", scope.Token);
            Assert.That(request.IsCompleted, Is.False);
            if (leaving) scope.Cancel();
            var socket = new SocketException((int)(leaving || webRead ? SocketError.OperationAborted : SocketError.ConnectionReset));
            Exception failure = webRead ? new WebException("Read failed", new IOException("Connection read failed", socket)) : socket;
            if (feed) transport.Stream.PendingRead.SetException(failure);
            else transport.Response.SetException(failure);
            yield return new WaitUntil(() => request.IsCompleted);
            if (leaving)
                Assert.That(() => request.GetAwaiter().GetResult(), Throws.InstanceOf<OperationCanceledException>());
            else
            {
                var error = Assert.Throws<ArenaRequestException>(() => request.GetAwaiter().GetResult());
                Assert.That(error.Message, Is.EqualTo("unavailable"));
                Assert.That(error.InnerException, Is.SameAs(failure));
            }
        }

        private sealed class Assets : IAssetService
        {
            public int PortraitReads, Released;
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                if (address.StartsWith("character/",StringComparison.Ordinal))
                {
                    if (address != CharacterArtIndex.Address)
                    {
                        PortraitReads++;
                        scope.Add(()=>Released++);
                    }
                    return Task.FromResult(TestCharacterArt.Read<T>(address));
                }
                var file = address == ArenaRoom.Address ? "Res/Prefab/ArenaRoom.prefab"
                    : address == ArenaCreateRoom.Address ? "Res/Prefab/ArenaCreateRoom.prefab" : "Configs/arena-zh-hans.json";
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Arena/" + file));
            }
        }

        private sealed class RoomTransport : HttpMessageHandler
        {
            public const string State = "{\"room\":{\"id\":\"r\",\"name\":\"Local\",\"rule\":\"basic\",\"memberCount\":1,\"capacity\":8,\"allowChat\":true},\"members\":[]}";
            public readonly List<string> Cursors = new List<string>();
            public int Connections, RoomReads, DraftReads, LastMessage, SpectatorReads;
            public bool HoldInitialSync, Playing, Finished;
            public string Snapshot = State;
            public ArenaMessage[] Chat;
            public Func<HttpRequestMessage,Task<HttpResponseMessage>> Post;
            public const string Archive = "11111111111111111111111111111111";
            private TcpClient sender;

            public void Push(string data)
            {
                var bytes = Encoding.UTF8.GetBytes(data);
                sender.GetStream().Write(bytes, 0, bytes.Length);
            }

            public void Disconnect() => sender?.Close();
            protected override void Dispose(bool disposing) { Disconnect(); base.Dispose(disposing); }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Assert.That(request.Headers.Authorization?.Parameter, Is.EqualTo("room-test"));
                string path = request.RequestUri.AbsolutePath;
                if(request.Method == HttpMethod.Post && Post!=null) return Post(request);
                var response = new HttpResponseMessage(HttpStatusCode.OK);
                if (path.EndsWith("/events", StringComparison.Ordinal))
                {
                    Assert.That(request.Headers.GetValues("Accept"), Is.EqualTo(new[] { "application/x-ndjson" }));
                    var listener = new TcpListener(IPAddress.Loopback, 0);
                    listener.Start();
                    try
                    {
                        sender = new TcpClient();
                        sender.Connect((IPEndPoint)listener.LocalEndpoint);
                        response.Content = new StreamContent(listener.AcceptTcpClient().GetStream());
                    }
                    finally { listener.Stop(); }
                    Connections++;
                    if (!HoldInitialSync) Push("{\"kind\":\"sync\"}\n");
                }
                else if (path.EndsWith("/spectate", StringComparison.Ordinal))
                {
                    Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
                    Assert.That(request.Headers.GetValues("X-Astral-Presentation").Single(), Is.EqualTo(Archive));
                    SpectatorReads++;
                    var body = new JObject { ["roomId"]="r", ["protocolVersion"]=1, ["viewerRole"]="spectator",
                        ["canCommand"]=false, ["canReady"]=false, ["presentationArchiveId"]=Archive,
                        ["contentHash"]="fixture", ["phase"]="waiting", ["version"]=0 };
                    if (Playing)
                    {
                        body["phase"] = "battle"; body["version"] = 8; body["draftId"] = "running";
                        if (Finished) body["winnerSide"] = "host";
                        body["host"] = new JObject { ["id"]="a", ["displayName"]="A", ["avatarId"]="c1001" };
                        body["guest"] = new JObject { ["id"]="b", ["displayName"]="B", ["avatarId"]="c1002" };
                        body["draft"] = new JObject { ["roomId"]="r", ["id"]="running", ["phase"]="battle", ["version"]=8, ["mySide"]="spectator" };
                        body["battle"] = new JObject { ["contentHash"]="fixture", ["snapshot"]=new JObject { ["battleId"]="running", ["lastEventSequence"]=37 } };
                    }
                    response.Content = new StringContent(body.ToString());
                }
                else if (path.EndsWith("/messages", StringComparison.Ordinal))
                {
                    var query = request.RequestUri.Query;
                    Cursors.Add(query);
                    if (Chat != null)
                    {
                        response.Content = new StringContent("{\"messages\":[" + string.Join(",", Chat.Select(m => JsonUtility.ToJson(m))) + "]}");
                        return Task.FromResult(response);
                    }
                    string items = query == "?after=" + LastMessage || LastMessage == 0 ? "" :
                        "{\"id\":" + LastMessage + ",\"kind\":\"system\",\"text\":\"message" + LastMessage + "\"}";
                    response.Content = new StringContent("{\"messages\":[" + items + "]}");
                }
                else if (path.EndsWith("/draft", StringComparison.Ordinal))
                {
                    DraftReads++;
                    response.StatusCode = HttpStatusCode.NoContent;
                }
                else { RoomReads++; response.Content = new StringContent(Snapshot); }
                return Task.FromResult(response);
            }
        }

        [UnityTest] public IEnumerator LateJoinOpensLiveBattleBeforeAnyStreamOrChatResponse() => ObserveRoom(true);

        internal static void Record(AnchorRenderScope render, string state)
        {
            string path=Environment.GetEnvironmentVariable("ASTRAL_ARENA_CAPTURE_DIR");
            if(string.IsNullOrWhiteSpace(path))return;
            render.Layer();
            Canvas.ForceUpdateCanvases();
            var size=render.Resolution;
            render.Capture(new AnchorRenderScope.Frame { state=state, crop=new Rect(0,0,size.x,size.y) },path,null);
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator RoomControlsReceivePointerClicksAndReuseMembersAcrossUpdates()
        {
            using var render = new AnchorRenderScope(ArenaReferenceCapture.Size(2464,1200));
            var raycaster=render.Root.AddComponent<GraphicRaycaster>();
            var events=EventSystem.current?null:new GameObject("RoomEvents",typeof(EventSystem));
            using var scope = new BindingScope(default);
            using var windows = new WindowCoordinator(scope.Token);
            var transport = new RoomTransport { HoldInitialSync=true };
            using var api = new ArenaApi(new Uri("http://localhost/"), scope.Token,
                new GameAccountSession("room-test", "local", "Local", "c1001"), transport);
            try
            {
                var assets = new Assets();
                var art=CharacterUiArt.CreateAsync(assets,scope);
                var registry = new UIViewRegistry();
                registry.Register<ArenaRoom>();registry.Register<ArenaCreateRoom>();
                var view=registry.CreateAsync<ArenaRoom>(assets,render.Root.transform,scope).GetAwaiter().GetResult();
                var edit=registry.CreateAsync<ArenaCreateRoom>(assets,render.Root.transform,scope).GetAwaiter().GetResult();
                var labels=ArenaLabels.LoadAsync(assets,scope,"zh-Hans","ja").GetAwaiter().GetResult();
                int audio=0;
                var binder=new ArenaRoomBinder(view,labels,api,windows,()=>Task.CompletedTask,
                    editView:edit,openAudio:_=>{audio++;return Task.CompletedTask;}) { LoadCharacterArt=()=>art };
                binder.ConfigurePublicChannel(async (owner,parent) =>
                    await ChannelChatBinderTests.OpenRoomChannel(owner,parent,await art), null);
                var host=new ArenaPlayer { id="local",displayName="阿树",avatarId="c1001" };
                var second=new ArenaPlayer { id="two",displayName="云朵",avatarId="c1002" };
                var third=new ArenaPlayer { id="three",displayName="星辰",avatarId="c1003" };
                var state=new ArenaRoomState {
                    room=new ArenaRoomInfo { id="r",name="模拟战",rule="basic",host=host,allowChat=true,capacity=8,memberCount=3,firstPick="host" },
                    members=new[]{host,second,third},seats=new ArenaRoomSeats {left=host.id,right=second.id},supportsDraftReady=true
                };
                transport.Snapshot=JsonUtility.ToJson(state);
                var pending=new TaskCompletionSource<HttpResponseMessage>();
                transport.Post=async request=>
                {
                    string body=await request.Content.ReadAsStringAsync();
                    var data=JObject.Parse(body);
                    if (request.RequestUri.AbsolutePath.EndsWith("/seats",StringComparison.Ordinal))
                        state.seats=JsonUtility.FromJson<ArenaRoomSeats>(body);
                    else
                    {
                        if (data["firstPick"]!=null) state.room.firstPick=(string)data["firstPick"];
                        if (data["banProtection"]!=null) state.room.banProtection=(bool)data["banProtection"];
                        if (data["prebanCount"]!=null) state.room.prebanCount=(int)data["prebanCount"];
                    }
                    transport.Snapshot=JsonUtility.ToJson(state);
                    if(data["firstPick"]!=null)return await pending.Task;
                    return new HttpResponseMessage { Content=new StringContent(transport.Snapshot) };
                };
                var opening=windows.ShowPageAsync(owner=>binder.OpenAsync(JsonUtility.FromJson<ArenaRoomState>(transport.Snapshot),owner));
                yield return new WaitUntil(()=>opening.IsCompleted);
                opening.GetAwaiter().GetResult();
                yield return null;
                var map=view.Root.GetComponent<BindingMap>();
                BindingMap Member(int i)=>view.Members.content.GetChild(i).GetComponent<BindingMap>();
                var firstRow=Member(0);
                var thirdRow=Member(2);
                var first=map.Require<GameButton>("guestFirstPick");
                var protection=map.Require<GameButton>("banProtection");
                var initialReads=assets.PortraitReads;
                void Click(GameButton button, RectTransform target=null)
                {
                    render.Layer();
                    Canvas.ForceUpdateCanvases();
                    var center=target?target:(RectTransform)button.transform;
                    var point=RectTransformUtility.WorldToScreenPoint(render.Camera,center.TransformPoint(center.rect.center));
                    var input=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,position=point};
                    var hits=new List<RaycastResult>();
                    raycaster.Raycast(input,hits);
                    Assert.That(hits,Is.Not.Empty,button.name);
                    var actual=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
                    Assert.That(actual,Is.SameAs(button.gameObject),button.name+" blocked by "+hits[0].gameObject.name);
                    button.FeedbackSound=GameUiFeedback.Sound.Silent;
                    ExecuteEvents.Execute(actual,input,ExecuteEvents.pointerClickHandler);
                }
                Record(render,"RoomTools");
                Assert.That(view.Guest.Require<Image>("portrait").sprite,Is.SameAs(TestCharacterArt.Thumb(second.avatarId)));
                Assert.That(thirdRow.Require<BindingMap>("avatar").Require<Image>("portrait").sprite,Is.SameAs(TestCharacterArt.Thumb(third.avatarId)));
                Click(map.Require<GameButton>("music"));
                Assert.That(audio,Is.EqualTo(1));
                Click(map.Require<GameButton>("settings"));
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(edit.RoomName.text,Is.EqualTo(state.room.name));
                Record(render,"RoomEditor");
                Click(edit.Cancel);
                yield return new WaitForSecondsRealtime(.25f);
                Click(protection);
                yield return new WaitForSecondsRealtime(.25f);
                Record(render,"RoomProtection");
                Click(map.Require<GameObject>("protectionPicker").GetComponent<BindingMap>().Require<GameButton>("choice1"));
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(state.room.banProtection,Is.True);
                Click(map.Require<GameButton>("prebanCount"));
                yield return new WaitForSecondsRealtime(.25f);
                Record(render,"RoomPreban");
                Click(map.Require<GameObject>("prebanPicker").GetComponent<BindingMap>().Require<GameButton>("choice2"));
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(map.Require<GameText>("prebanLabel").text,Is.EqualTo("2"));
                Click(first);
                Assert.That(first.interactable&&protection.interactable,Is.True);
                Assert.That(state.room.firstPick,Is.EqualTo("guest"));
                var saved=transport.Snapshot;
                state.members=new[]{host,second,third,new ArenaPlayer{id="four",displayName="风",avatarId="c1004"}};
                state.room.memberCount=4;
                transport.Snapshot=JsonUtility.ToJson(state);
                transport.Push("{\"kind\":\"room\"}\n");
                yield return new WaitUntil(()=>transport.RoomReads>0);
                pending.SetResult(new HttpResponseMessage { Content=new StringContent(saved) });
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(map.Require<Image>("guestFirstPickCheck").enabled,Is.True);
                Assert.That(view.Count.text,Is.EqualTo("4/8"),"A concurrent join must survive the first-pick reply.");
                Assert.That(Member(0),Is.SameAs(firstRow));
                Assert.That(Member(2),Is.SameAs(thirdRow));
                Assert.That(assets.PortraitReads,Is.EqualTo(initialReads+1));
                Record(render,"RoomFirstPick");
                Click(thirdRow.Require<GameButton>("select"));
                Record(render,"RoomReplacing");
                Click(map.Require<GameButton>("leftSeat"));
                yield return null;
                Assert.That(view.HostName.text,Is.EqualTo(third.displayName));
                Assert.That(view.Host.Require<Image>("portrait").sprite,Is.SameAs(TestCharacterArt.Thumb(third.avatarId)));
                Click(map.Require<GameButton>("leftSeat"));
                Record(render,"RoomSwap");
                Click(map.Require<GameButton>("rightSeat"));
                yield return null;
                Assert.That(view.GuestName.text,Is.EqualTo(third.displayName));
                Click(map.Require<GameButton>("rightSeat"));
                Click(map.Require<GameButton>("rightSeat"));
                yield return null;
                Assert.That(view.Vacant.enabled,Is.True);
                Click(map.Require<GameButton>("leftSeat"));
                var swap=(RectTransform)map.Require<GameObject>("rightSwap").transform;
                Assert.That(swap.gameObject.activeInHierarchy,Is.True);
                var ring=view.Vacant.rectTransform;
                Assert.That(Vector3.Distance(swap.position,ring.position),Is.LessThan(ring.rect.height*ring.lossyScale.y*.04f),
                    "A swap to an empty seat must be centered on the target ring.");
                Click(map.Require<GameButton>("leftSeat"), (RectTransform)view.Host.transform);
                yield return null;
                Assert.That(map.Require<Image>("leftVacant").enabled, Is.True);
                Click(firstRow.Require<GameButton>("select"));
                state.members=new[]{host,second,third};
                state.room.memberCount=3;
                transport.Snapshot=JsonUtility.ToJson(state);
                transport.Push("{\"kind\":\"room\"}\n");
                yield return new WaitUntil(()=>view.Count.text=="3/8");
                Assert.That(firstRow.Require<GameObject>("add").activeInHierarchy,Is.True,
                    "An unrelated member leaving must not cancel the host's pending selection.");
                Assert.That(assets.Released,Is.EqualTo(1));
                Record(render,"RoomEmptySeat");
                Click(map.Require<GameButton>("rightSeat"),view.Vacant.rectTransform);
                yield return null;
                Assert.That(state.seats.right,Is.EqualTo(host.id));
                Assert.That(assets.PortraitReads,Is.EqualTo(initialReads+1),"Changing seats must reuse the roster portraits.");
                transport.Chat = new[]
                {
                    new ArenaMessage { id=1, kind="text", text="大家好", player=second, createdAt=DateTimeOffset.UtcNow.ToString("O") },
                    new ArenaMessage { id=2, kind="system", systemCode="preban_count_changed", text="2" }
                };
                transport.Push("{\"kind\":\"chat\"}\n");
                yield return new WaitUntil(()=>view.Messages.content.childCount>=2);
                yield return null;
                var chatFace=view.Messages.content.GetChild(0).GetComponent<BindingMap>().Require<BindingMap>("avatar").Require<Image>("portrait");
                Assert.That(chatFace.sprite,Is.SameAs(TestCharacterArt.Thumb(second.avatarId)));
                Record(render,"RoomChat");
                Click(view.ChannelTab);
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(binder.IsReadingPublicChat,Is.True);
                var channel=map.Require<RectTransform>("publicChannelHost").GetComponentInChildren<BindingMap>();
                var list=channel.Require<ScrollRect>("messages");
                var message=list.content.Cast<Transform>().Single(item=>item.gameObject.activeInHierarchy);
                Assert.That(message.GetComponent<BindingMap>().Require<Image>("face").sprite,
                    Is.SameAs(TestCharacterArt.Thumb(second.avatarId)));
                Record(render,"RoomChannel");
                Click(view.ArenaTab);
                yield return null;
                Assert.That(binder.IsReadingRoomChat,Is.True);
                Assert.That(chatFace.sprite,Is.SameAs(TestCharacterArt.Thumb(second.avatarId)));
                Click(view.Emoji);
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(view.EmojiPicker.activeInHierarchy,Is.True);
                Record(render,"RoomStickers");
                windows.Dispose();
                Assert.That(assets.Released,Is.EqualTo(assets.PortraitReads));
            }
            finally {windows.Dispose();if(events)Object.Destroy(events);}
        }
        [UnityTest, Timeout(7000)]
        public IEnumerator HostCanSelectEitherSeatWithoutRebuildingMembersOrFlashingControls()
        {
            using var scope = new BindingScope(default);
            using var windows = new WindowCoordinator(scope.Token);
            var transport = new SocketTransport();
            using var api = new ArenaApi(new Uri("http://localhost/"), scope.Token,
                new GameAccountSession("room-test", "local", "Local", "c1001"), transport);
            var canvas = new GameObject("SeatTests", typeof(Canvas));
            try
            {
                var assets = new Assets();
                var registry = new UIViewRegistry(); registry.Register<ArenaRoom>();
                var view = registry.CreateAsync<ArenaRoom>(assets, canvas.transform, scope).GetAwaiter().GetResult();
                var labels = ArenaLabels.LoadAsync(assets, scope, "zh-Hans", "ja").GetAwaiter().GetResult();
                var binder = new ArenaRoomBinder(view, labels, api, windows, () => Task.CompletedTask);
                const string initial = "{\"room\":{\"id\":\"r\",\"name\":\"Test\",\"rule\":\"basic\",\"host\":{\"id\":\"local\"},\"firstPick\":\"host\",\"allowChat\":true}," +
                    "\"seats\":{\"left\":\"local\",\"right\":\"two\"},\"supportsDraftReady\":true,\"members\":[" +
                    "{\"id\":\"local\",\"displayName\":\"Local\"},{\"id\":\"two\",\"displayName\":\"Two\"},{\"id\":\"three\",\"displayName\":\"Three\"}]}";
                var open = windows.ShowPageAsync(owner => binder.OpenAsync(JsonUtility.FromJson<ArenaRoomState>(initial), owner));
                yield return new WaitUntil(() => open.IsCompleted);
                open.GetAwaiter().GetResult();
                var map = view.Root.GetComponent<BindingMap>();
                var third = view.Members.content.GetChild(2).GetComponent<BindingMap>();
                var pick = map.Require<GameButton>("guestFirstPick");
                var protection = map.Require<GameButton>("banProtection");
                map.Require<GameButton>("leftSeat").onClick.Invoke();
                Assert.That(map.Require<GameObject>("leftRemove").activeSelf, Is.True);
                Assert.That(map.Require<GameObject>("rightSwap").activeSelf, Is.True);
                third.Require<GameButton>("select").onClick.Invoke();
                Assert.That(third.Require<GameObject>("add").activeSelf, Is.True);
                map.Require<GameButton>("leftSeat").onClick.Invoke();
                Assert.That(pick.interactable && protection.interactable, Is.True);
                transport.Response.SetResult(new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent(initial.Replace("\"left\":\"local\"", "\"left\":\"three\"")) });
                yield return new WaitUntil(() => view.HostName.text == "Three");
                Assert.That(view.GuestName.text, Is.EqualTo("Two"));
                Assert.That(view.Members.content.GetChild(2).GetComponent<BindingMap>(), Is.SameAs(third));
                Assert.That(third.Require<GameObject>("add").activeSelf, Is.False);
                Assert.That(map.Require<GameObject>("leftRemove").activeSelf, Is.False);
            }
            finally
            {
                // End the subscription before simulating EOF. While live, EOF requests a fresh room snapshot.
                windows.Dispose();
                transport.Stream.PendingRead.TrySetResult(0);
                Object.Destroy(canvas);
            }
        }
        [UnityTest] public IEnumerator WaitingMemberOpensLiveBattleOnRoomNotification() => ObserveRoom(false);

        [UnityTest] public IEnumerator FinishedMatchIsNotAutoOpenedAndHeartbeatCatchesMissedStart() => ObserveRoom(false, finished: true);

        private static IEnumerator ObserveRoom(bool late, bool finished = false)
        {
            using var login = new BindingScope(default);
            using var scope = new BindingScope(login.Token);
            using var windows = new WindowCoordinator(login.Token);
            var feed = new RoomTransport { Playing = late || finished, Finished = finished, HoldInitialSync = late };
            using var api = new ArenaApi(new Uri("http://127.0.0.1:1/"), login.Token,
                new GameAccountSession("room-test", "local", "Local", "c1001"), feed, new CurrentPresentation(RoomTransport.Archive));
            var canvas = new GameObject("WatchRoom", typeof(Canvas));
            SpectatorSession watch = null;
            int openings = 0;
            try
            {
                var assets = new Assets();
                var registry = new UIViewRegistry(); registry.Register<ArenaRoom>();
                var room = registry.CreateAsync<ArenaRoom>(assets, canvas.transform, scope).GetAwaiter().GetResult();
                var labels = ArenaLabels.LoadAsync(assets, scope, "zh-Hans", "ja").GetAwaiter().GetResult();
                var binder = new ArenaRoomBinder(room, labels, api, windows, () => Task.CompletedTask,
                    _ => throw new InvalidOperationException("Observer attempted to take a seat."),
                    session => { watch = session; openings++; scope.Dispose(); return Task.CompletedTask; });
                var initial = JsonUtility.FromJson<ArenaRoomState>(RoomTransport.State);
                initial.members = new[] { new ArenaPlayer { id = "a" }, new ArenaPlayer { id = "b" }, api.Player };
                initial.room.host = initial.members[0]; initial.room.memberCount = 3;
                binder.OpenAsync(initial, scope).GetAwaiter().GetResult();
                float end = Time.realtimeSinceStartup + 4f;
                if (!late)
                {
                    while (feed.Cursors.Count == 0 && Time.realtimeSinceStartup < end) yield return null;
                    Assert.That(feed.Cursors, Is.Not.Empty);
                    Assert.That(openings, Is.Zero);
                    feed.Playing = true; feed.Finished = false;
                    feed.Push(finished ? "{\"kind\":\"heartbeat\"}\n" : "{\"kind\":\"room\"}\n");
                }
                while (openings == 0 && Time.realtimeSinceStartup < end) yield return null;
                Assert.That(openings, Is.EqualTo(1));
                Assert.That(watch.Current.Phase, Is.EqualTo("battle"));
                Assert.That((int)watch.Current.Battle["snapshot"]["lastEventSequence"], Is.EqualTo(37));
                Assert.That(feed.DraftReads, Is.Zero);
                if (late) Assert.That(feed.Cursors, Is.Empty);
                var poll = watch.ReadAsync(37, CancellationToken.None);
                yield return new WaitUntil(() => poll.IsCompleted);
                Assert.That(poll.GetAwaiter().GetResult().DraftId, Is.EqualTo("running"));
                Assert.That(feed.SpectatorReads, Is.GreaterThanOrEqualTo(2));
            }
            finally { watch?.Dispose(); scope.Dispose(); Object.Destroy(canvas); }
        }

        [UnityTest, Timeout(25000)]
        public IEnumerator RoomConsumesOneFeedAndCatchesUpFromItsCursorOnReconnect()
        {
            using var scope = new BindingScope(default);
            using var windows = new WindowCoordinator(scope.Token);
            var transport = new RoomTransport();
            using var api = new ArenaApi(new Uri("http://localhost/"), scope.Token,
                new GameAccountSession("room-test", "local", "Local", "c1001"), transport);
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Room test"), typeof(Canvas));
            try
            {
                var assets = new Assets();
                var registry = new UIViewRegistry();
                registry.Register<ArenaRoom>();
                var room = registry.CreateAsync<ArenaRoom>(assets, canvas.transform, scope).GetAwaiter().GetResult();
                var labels = ArenaLabels.LoadAsync(assets, scope, "zh-Hans", "ja").GetAwaiter().GetResult();
                var binder = new ArenaRoomBinder(room, labels, api, windows, () => Task.CompletedTask, _ => Task.CompletedTask);
                binder.OpenAsync(JsonUtility.FromJson<ArenaRoomState>(RoomTransport.State), scope).GetAwaiter().GetResult();
                Assert.That(transport.Connections, Is.EqualTo(1), "The room must subscribe on open.");
                yield return new WaitUntil(() => transport.Cursors.Count == 1 && transport.DraftReads == 1);
                yield return new WaitForSecondsRealtime(2.25f);
                Assert.That(transport.RoomReads, Is.EqualTo(1));
                Assert.That(transport.DraftReads, Is.EqualTo(1));
                Assert.That(transport.Cursors, Is.EqualTo(new[] { "?after=0" }));
                transport.LastMessage = 11;
                transport.Push("{\"kind\":\"ch");
                yield return null;
                transport.Push("at\"}\n{\"kind\":\"room\"}\n");
                bool Visible(string value) => room.Messages.content.GetComponentsInChildren<GameText>()
                    .Any(label => label.text == value);
                yield return new WaitUntil(() => Visible("message11") && transport.DraftReads == 2);
                Assert.That(transport.RoomReads, Is.EqualTo(2));
                transport.LastMessage = 12;
                transport.Disconnect();
                yield return new WaitUntil(() => transport.Connections == 2 && Visible("message12"));
                Assert.That(transport.Cursors.Last(), Is.EqualTo("?after=11"));
                scope.Dispose();
                yield return new WaitForSecondsRealtime(1.5f);
                Assert.That(transport.Connections, Is.EqualTo(2), "A closed room subscribed again.");
            }
            finally { Object.Destroy(canvas); }
        }
    }
}
#endif
