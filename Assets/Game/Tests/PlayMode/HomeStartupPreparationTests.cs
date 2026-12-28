#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using AstralOath.Client.Arena;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.ChannelChat;
using AstralOath.Client.Mail;
using AstralOath.Client.PlayerProfile;
using AstralOath.Client.Home;
using AstralOath.Client.Skeletons;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public class HomeStartupPreparationTests
    {
        private const string TestArchiveId = "33333333333333333333333333333333";

        private sealed class Art : IAssetService, ISceneAssetService
        {
            internal readonly List<string> Loaded = new List<string>();
            internal readonly TaskCompletionSource<bool> Gate = new TaskCompletionSource<bool>();
            private static readonly Dictionary<string, string> Files = new Dictionary<string, string>
            {
                ["arena/zh-hans"]="Arena/Configs/arena-zh-hans.json", ["home/main"]="Home/Res/Prefab/HomeWindow.prefab",
                ["development/gm-window"]="FoundationDemo/Res/Prefab/DevelopmentGmWindow.prefab",
                [RookieRewardArt.Address]="Home/Res/Attendance/RookieRewardArt.asset",
                ["mail/window"]="Mail/Res/Prefab/MailWindow.prefab",
                [FriendWindow.Address]="PlayerProfile/Res/Prefab/FriendWindow.prefab",
                ["arena/directory"]="Arena/Res/Prefab/ArenaDirectory.prefab", ["arena/create-room"]="Arena/Res/Prefab/ArenaCreateRoom.prefab",
                ["arena/room"]="Arena/Res/Prefab/ArenaRoom.prefab", ["home/more-menu"]="Home/Res/Prefab/HomeMoreMenu.prefab",
                ["arena/draft"]="Arena/Res/Prefab/ArenaDraft.prefab", ["arena/draft-art"]="Arena/Configs/ArenaDraftArt.asset",
                ["arena/tower"]="Arena/Res/Prefab/ArenaTower.prefab",
                [BattleRecords.Address]="Arena/Res/Prefab/BattleRecords.prefab",
                [BattleRecordLabels.Address]="Arena/Configs/BattleRecordText.json",
                ["home/hero-inventory"]="Home/Res/Prefab/HeroInventory.prefab", ["summon/window"]="Summon/Res/Prefab/SummonWindow.prefab",
                ["home/hero-art"]="Home/Configs/HomeHeroArt.asset", ["home/artifact-art"]="Home/Configs/ArtifactArtCatalog.asset",
                ["summon/presentation"]="Summon/Res/Presentation/SummonPresentation.asset", ["summon/iseria-skill"]="Summon/Res/Presentation/IseriaSkillLoop/IseriaSkillLoop.asset"
            };
            public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                Loaded.Add(address);
                using var cancel = scope.Token.Register(() => Gate.TrySetCanceled());
                await Gate.Task;
                scope.Token.ThrowIfCancellationRequested();
                if (address.StartsWith("character/ui/", StringComparison.Ordinal))
                    return global::AstralOath.Editor.TestCharacterArt.Read<T>(address);
                return AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/" + Files[address]);
            }
            public Task<ILoadedScene> LoadAdditiveAsync(string address, CancellationToken token) => throw new NotSupportedException();
        }

        private sealed class ReadServer : IDisposable
        {
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly Task worker;
            // This fixture predates Mail/Profile/ChannelChat. Keep its original four-read
            // and GM/room accounting exact; login-owned background reads belong to a separate contract.
            internal readonly ConcurrentQueue<string> Calls = new ConcurrentQueue<string>();
            internal readonly ConcurrentQueue<string> SupplementaryCalls = new ConcurrentQueue<string>();
            internal readonly ConcurrentQueue<string> UnexpectedSupplementaryCalls = new ConcurrentQueue<string>();
            internal readonly ConcurrentQueue<string> PreparationWarnings = new ConcurrentQueue<string>();
            private readonly TaskCompletionSource<bool> supplementaryEventsClosed =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal readonly TaskCompletionSource<bool> AllowResponse = new TaskCompletionSource<bool>();
            internal readonly TaskCompletionSource<bool> SignalRoomChange = new TaskCompletionSource<bool>();
            internal readonly TaskCompletionSource<bool> AllowDirectoryList = new TaskCompletionSource<bool>();
            internal readonly TaskCompletionSource<bool> AllowTowerRead = new TaskCompletionSource<bool>();
            internal readonly TaskCompletionSource<bool> AllowFriendRead = new TaskCompletionSource<bool>();
            internal bool CrossOpening, CrossFreeReset, FailFirstArtifact, KeepArenaRoom, SlowDirectory;
            internal bool HoldTowerRead, WithRoster;
            internal volatile bool SimulationLocked;
            internal int InventoryVersion;
            internal int EquipmentVersion = 1;
            internal bool RejectEquipment;
            internal string LastEquipmentValidator;
            internal string DrawReceipt;
            internal bool RejectDraw;
            internal string StoredRewards = "{\"items\":[]}";
            internal readonly ConcurrentQueue<string> GmRequests = new ConcurrentQueue<string>();
            internal int HoldGmRequest;
            internal readonly TaskCompletionSource<bool> ReleaseGmFailure =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal string GmAuthorization;
            internal readonly ConcurrentQueue<(string bearer,string archive)> SeatRequests = new ConcurrentQueue<(string,string)>();
            internal volatile string DraftId = "settled-draft";
            internal volatile bool BattleEnded;
            private volatile bool stopping;
            internal Uri Address => new Uri("http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port);
            internal ReadServer()
            {
                Application.logMessageReceived += OnLog;
                listener.Start(); worker = Task.Run(Run);
            }
            private void OnLog(string message, string stack, LogType type)
            {
                if (type == LogType.Warning && (message.StartsWith("Social preparation:", StringComparison.Ordinal) ||
                    message.StartsWith("Mail preparation:", StringComparison.Ordinal))) PreparationWarnings.Enqueue(message);
            }
            private static bool IsSupplementary(string path) => path.StartsWith("/api/mail/", StringComparison.Ordinal) ||
                path.StartsWith("/api/profile/", StringComparison.Ordinal) || path.StartsWith("/api/chat/", StringComparison.Ordinal) ||
                path.StartsWith("/api/attendance/", StringComparison.Ordinal) || path.StartsWith("/api/friends?", StringComparison.Ordinal);
            private static string ProfileId(string authorization)
            {
                const string prefix = "Bearer test-token-";
                return authorization != null && authorization.StartsWith(prefix, StringComparison.Ordinal) &&
                    int.TryParse(authorization.Substring(prefix.Length), out int login) && login > 0 ? "p" + login : "test";
            }
            private static string MailSummary(string player) => "{\"realmId\":\"test-realm\",\"playerId\":\"" + player +
                "\",\"serverUtc\":\"2030-01-01T00:00:00Z\",\"nextExpiryAt\":null,\"version\":1,\"effectiveCount\":0,\"capacity\":100," +
                "\"energy\":{\"balance\":0,\"naturalCap\":360,\"absoluteCap\":20000,\"revision\":1}," +
                "\"balances\":{\"revision\":1,\"gold\":30,\"crystals\":250}}";
            private async Task RespondSupplementary(NetworkStream stream, string method, string target, string authorization)
            {
                string path = target.Split('?')[0];
                string player = ProfileId(authorization);
                if (method == "GET" && (path == "/api/mail/events" || path.StartsWith("/api/chat/channels/", StringComparison.Ordinal) && path.EndsWith("/events", StringComparison.Ordinal)))
                {
                    string first = path == "/api/mail/events" ? "{\"kind\":\"sync\",\"version\":1}\n" : "{\"kind\":\"sync\"}\n";
                    var header = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/x-ndjson\r\nConnection: close\r\n\r\n" + first);
                    await stream.WriteAsync(header, 0, header.Length).ConfigureAwait(false);
                    // Do not let the arena's SignalRoomChange terminate or mutate unrelated login streams.
                    await supplementaryEventsClosed.Task.ConfigureAwait(false);
                    return;
                }
                string body = null;
                if (method == "GET")
                {
                    if (path == "/api/mail/summary") body = MailSummary(player);
                    else if (path == "/api/friends")
                    {
                        await AllowFriendRead.Task.ConfigureAwait(false);
                        body = "{\"capacity\":20,\"requestCapacity\":20,\"friends\":[],\"incoming\":[],\"outgoing\":[],\"recommendations\":[]}";
                    }
                    else if (path == "/api/mail/inbox" || path == "/api/mail/history") body = "{\"items\":[],\"nextCursor\":null,\"summary\":" + MailSummary(player) + "}";
                    else if (path == "/api/profile/me") body = "{\"playerId\":\"" + player + "\",\"realmId\":\"test-realm\",\"displayName\":\"Prepared-" + player +
                        "\",\"avatarId\":\"c1001\",\"version\":1,\"isSelf\":true,\"canEdit\":true,\"greetingIsDefault\":true,\"greeting\":\"\",\"representativeConfigured\":false,\"representativeHero\":null," +
                        "\"visibility\":{\"seasonVisible\":true,\"bestVisible\":true},\"rank\":{\"available\":false,\"value\":0},\"seasonRecord\":{\"available\":false,\"visible\":true,\"data\":null},\"bestRecord\":{\"available\":false,\"visible\":true,\"data\":null}}";
                    else if (path == "/api/attendance/rookie") body = "{\"serviceDay\":\"2030-01-01\",\"completed\":true,\"canClaim\":false}";
                    else if (path == "/api/attendance/merurin") body = "{\"cycle\":1,\"claimedDays\":0,\"consecutiveDays\":0,\"serviceDay\":\"2030-01-01\",\"canClaim\":false,\"rewards\":[]}";
                    else if (path == "/api/chat/preferences") body = "{\"version\":1,\"favoriteChannel\":null,\"notifications\":{\"hero5\":true,\"artifact5\":true,\"guildPromotion\":true,\"generalChat\":true},\"keywords\":[],\"transparentBackground\":false}";
                    else if (path.StartsWith("/api/chat/channels/", StringComparison.Ordinal) && path.EndsWith("/messages", StringComparison.Ordinal) &&
                        int.TryParse(path.Split('/')[4], out int channel) && channel >= 1 && channel <= 9999)
                        body = "{\"channel\":" + channel + ",\"messages\":[],\"nextAfter\":\"0\",\"hasMore\":false}";
                }
                string status = "200 OK";
                if (body == null)
                {
                    UnexpectedSupplementaryCalls.Enqueue(method + " " + target);
                    status = "501 Not Implemented"; body = "{\"code\":\"unexpected_fixture_route\"}";
                }
                var data = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: " + body.Length + "\r\n\r\n" + body);
                await stream.WriteAsync(data, 0, data.Length).ConfigureAwait(false);
            }
            private async Task Run()
            {
                var connections = new List<Task>();
                try
                {
                    while (!stopping)
                    {
                        var client = await listener.AcceptTcpClientAsync();
                        connections.Add(Respond(client));
                    }
                }
                catch (ObjectDisposedException) when (stopping) { }
                catch (SocketException) when (stopping) { }
                finally { await Task.WhenAll(connections); }
            }

            private async Task Respond(TcpClient client)
            {
                using var connection = client;
                try
                {
                    using var stream = client.GetStream();
                    using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                    var line = (await reader.ReadLineAsync()).Split(' ');
                    if (IsSupplementary(line[1])) SupplementaryCalls.Enqueue(line[0] + " " + line[1]);
                    else Calls.Enqueue(line[0] + " " + line[1]);
                    string validator = null, field, authorization = null, presentation = null;
                    int contentLength = 0;
                    bool sendContinue = false;
                    while (!string.IsNullOrEmpty(field = await reader.ReadLineAsync()))
                    {
                        if (field.StartsWith("Authorization: ", StringComparison.OrdinalIgnoreCase))
                        {
                            authorization = field.Substring("Authorization: ".Length);
                            if (line[1].StartsWith("/api/development/gm")) GmAuthorization = authorization;
                        }
                        if (field.StartsWith("X-Astral-Presentation:", StringComparison.OrdinalIgnoreCase))
                            presentation = field.Substring("X-Astral-Presentation:".Length).Trim();
                        if (field.StartsWith("If-None-Match:", StringComparison.OrdinalIgnoreCase))
                            validator = field.Substring("If-None-Match:".Length).Trim();
                        else if (field.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                            contentLength = int.Parse(field.Substring("Content-Length:".Length).Trim());
                        else if (field.Equals("Expect: 100-continue", StringComparison.OrdinalIgnoreCase))
                            sendContinue = true;
                    }
                    if (sendContinue)
                    {
                        var interim = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                        await stream.WriteAsync(interim, 0, interim.Length);
                    }
                    if (contentLength > 0)
                    {
                        // Drain the request before closing. An unread POST body can reset this test socket on Windows.
                        var payload = new char[Math.Min(contentLength, 1024)];
                        var gmPayload = line[1] == "/api/development/gm/actions" ? new StringBuilder() : null;
                        while (contentLength > 0)
                        {
                            int consumed = await reader.ReadAsync(payload, 0, Math.Min(contentLength, payload.Length));
                            if (consumed == 0) return;
                            gmPayload?.Append(payload, 0, consumed);
                            contentLength -= consumed;
                        }
                        if (gmPayload != null) GmRequests.Enqueue(gmPayload.ToString());
                    }
                    await AllowResponse.Task.ConfigureAwait(false);
                    if (IsSupplementary(line[1]))
                    {
                        await RespondSupplementary(stream, line[0], line[1], authorization).ConfigureAwait(false);
                        return;
                    }
                    if (line[0] == "HEAD" && line[1] == "/api/inventory/equipment")
                    {
                        LastEquipmentValidator = validator;
                        string tag = "\"" + EquipmentVersion + "\"";
                        string statusLine = tag == validator ? "304 Not Modified" : "200 OK";
                        var bytes = Encoding.ASCII.GetBytes("HTTP/1.1 " + statusLine + "\r\nETag: " + tag + "\r\nConnection: close\r\n\r\n");
                        await stream.WriteAsync(bytes, 0, bytes.Length);
                        return;
                    }
                    if (line[1].EndsWith("/events", StringComparison.Ordinal))
                    {
                        var header = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/x-ndjson\r\nConnection: close\r\n\r\n{\"kind\":\"sync\"}\n");
                        await stream.WriteAsync(header, 0, header.Length);
                        await SignalRoomChange.Task;
                        var change = Encoding.ASCII.GetBytes("{\"kind\":\"room\"}\n");
                        await stream.WriteAsync(change, 0, change.Length);
                        return;
                    }
                    bool warmup = Calls.Count(x => x.EndsWith("/summon")) == 1;
                    string schedule = warmup && CrossOpening ? "\"serverTimeUtc\":\"2030-01-01T01:00:00Z\",\"nextBannerChangeUtc\":\"2030-01-01T01:00:00.001Z\"," :
                        warmup && CrossFreeReset ? "\"serverTimeUtc\":\"2030-01-01T01:00:00Z\",\"freeResetUtc\":\"2030-01-01T01:00:00.001Z\"," : "";
                    string body = line[1].Contains("summon") ? "{" + schedule + "\"banners\":[{\"id\":\"covenant\",\"entries\":[]}],\"wishHeroes\":[],\"wishArtifacts\":[]}" :
                        "{\"capacity\":" + (1000 + InventoryVersion) + ",\"used\":0,\"version\":1,\"items\":[],\"heroes\":[],\"artifacts\":[],\"materials\":{}}";
                    if (WithRoster && line[1] == "/api/inventory/heroes")
                        body = "{\"capacity\":1000,\"used\":1,\"heroes\":[{\"instanceId\":\"Hero\",\"templateId\":\"c1001\",\"level\":1,\"stars\":3}]}";
                    bool fail = FailFirstArtifact && line[1].EndsWith("/artifacts") && Calls.Count(x => x.EndsWith("/artifacts")) == 1;
                    string status = fail ? "503 Unavailable" : "200 OK";
                    if (line[1] == "/api/arena/tower")
                    {
                        if (HoldTowerRead) await AllowTowerRead.Task.ConfigureAwait(false);
                        body = "{\"rankId\":\"bronze\",\"playerRank\":40,\"simulationHeroCount\":" + (SimulationLocked ? 9 : 10) +
                            ",\"currentStage\":1,\"stages\":[{\"stage\":1,\"level\":1,\"heroIds\":[],\"unlocked\":true}]}";
                    }
                    if (line[1] == "/api/arena/tower/squads")
                        body = "{\"selectedSquad\":1,\"squads\":[{\"number\":1,\"heroInstanceIds\":[\"\",\"\",\"\",\"\"]}]}";
                    if (line[1].StartsWith("/api/development/gm"))
                    {
                        var otherBalances = new[] { "epicBookmarks", "goldTransmitStones", "galaxyBookmarks", "mysticMedals",
                            "lesserCharm", "greaterCharm", "epicCharm", "bottle", "powder" };
                        var resources = "{\"key\":\"gold\",\"value\":30},{\"key\":\"bookmarks\",\"value\":50},{\"key\":\"skystones\",\"value\":250}," +
                            string.Join(",", otherBalances.Select(key => "{\"key\":\"" + key + "\",\"value\":0}"));
                        body = "{\"playerId\":\"test\",\"realmId\":\"test-realm\",\"resources\":[" + resources + "]," +
                            "\"heroes\":[\"c1001\",\"c1002\",\"c1003\",\"c1004\",\"c1005\",\"c1006\",\"c1007\",\"c1008\",\"c1009\",\"c1010\"],\"artifacts\":[],\"equipment\":[],\"forgeRules\":" +
                            DevelopmentGmForgeChecks.Rules + "}";
                        if (line[0] == "POST" && GmRequests.Count == 1) status = "503 Unavailable";
                        if (line[0] == "POST" && GmRequests.Count == HoldGmRequest)
                        {
                            await ReleaseGmFailure.Task.ConfigureAwait(false);
                            status = "503 Unavailable";
                        }
                    }
                    if (line[1].StartsWith("/api/inventory/equipment", StringComparison.Ordinal))
                    {
                        body = "{\"capacity\":100,\"used\":0,\"version\":" + EquipmentVersion + ",\"items\":[]}";
                        if (line[0] == "POST" && RejectEquipment)
                        {
                            status = "409 Conflict";
                            body = "{\"code\":\"equipment_version_conflict\"}";
                        }
                    }
                    if (line[1] == "/api/summon/draw" && DrawReceipt != null) body = DrawReceipt;
                    if (line[1] == "/api/summon/draw" && RejectDraw)
                    {
                        status = "409 Conflict";
                        body = "{\"code\":\"insufficient_bookmarks\"}";
                    }
                    if (line[1] == "/api/summon/storage") body = StoredRewards;
                    if (line[1] == "/api/summon/storage/claim") body = "{\"items\":[]}";
                    if (line[1] == "/api/arena/rooms/current") { status = "204 No Content"; body = ""; }
                    if (line[1].StartsWith("/api/battle-records?", StringComparison.Ordinal)) body = "{\"records\":[]}";
                    if (SimulationLocked && line[1] == "/api/arena/rooms/current")
                    {
                        status = "403 Forbidden";
                        body = "{\"code\":\"simulation_locked\"}";
                    }
                    if (line[1].StartsWith("/api/arena/rooms?", StringComparison.Ordinal)) body = "{\"rooms\":[]}";
                    if ((KeepArenaRoom || SlowDirectory) && line[1].StartsWith("/api/arena/rooms", StringComparison.Ordinal))
                    {
                        status = "200 OK";
                        const string host = "{\"id\":\"host\",\"displayName\":\"Host\",\"avatarId\":\"c1001\"}";
                        const string guest = "{\"id\":\"test\",\"displayName\":\"Guest\",\"avatarId\":\"c1001\"}";
                        if (line[1].EndsWith("/leave"))
                        {
                            status = KeepArenaRoom ? "503 Unavailable" : "204 No Content";
                            body = KeepArenaRoom ? "{\"code\":\"unavailable\"}" : "";
                        }
                        else if (SlowDirectory && BattleEnded && line[1].EndsWith("/current")) { status = "204 No Content"; body = ""; }
                        else if (line[1].Contains("/rooms?"))
                        {
                            await AllowDirectoryList.Task.ConfigureAwait(false);
                            body = "{\"rooms\":[]}";
                        }
                        else if (line[1].Contains("/spectate?"))
                        {
                            SeatRequests.Enqueue((authorization,presentation));
                            status = "403 Forbidden";
                            body = "{\"code\":\"spectator_seated\"}";
                        }
                        else if (line[1].Contains("/messages?")) body = "{\"messages\":[]}";
                        else if (line[1].EndsWith("/draft"))
                        {
                            string phase = BattleEnded && DraftId == "settled-draft" ? "battle" : "preban";
                            body = "{\"id\":\"" + DraftId + "\",\"roomId\":\"surviving-room\",\"phase\":\"" + phase +
                                "\",\"battleId\":\"finished-battle\",\"firstPick\":\"host\",\"prebanCount\":2,\"mySide\":\"guest\",\"eligibleHeroIds\":[],\"host\":{\"player\":" +
                                host + ",\"prebans\":[],\"picks\":[],\"formation\":[]},\"guest\":{\"player\":" + guest + ",\"prebans\":[],\"picks\":[],\"formation\":[]}}";
                        }
                        else body = "{\"room\":{\"id\":\"surviving-room\",\"name\":\"Recovered room\",\"rule\":\"basic\",\"firstPick\":\"host\",\"prebanCount\":2,\"capacity\":2,\"memberCount\":2,\"host\":" + host + "},\"members\":[" + host + "," + guest + "]}";
                    }
                    byte[] data = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: " + body.Length + "\r\n\r\n" + body);
                    await stream.WriteAsync(data, 0, data.Length);
                }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) when (stopping) { }
                catch (SocketException) { }
                catch (IOException) { }
            }
            public void Dispose()
            {
                stopping = true;
                Application.logMessageReceived -= OnLog;
                listener.Stop();
                supplementaryEventsClosed.TrySetResult(true);
                SignalRoomChange.TrySetResult(true);
                AllowResponse.TrySetResult(true);
                ReleaseGmFailure.TrySetResult(true);
                AllowDirectoryList.TrySetResult(true);
                AllowTowerRead.TrySetResult(true);
                AllowFriendRead.TrySetResult(true);
                worker.GetAwaiter().GetResult();
            }
        }

        [UnityTest]
        public IEnumerator HeaderAvatarLeaseMayClearAfterSceneUnload()
        {
            using var owner = new BindingScope(default);
            var assets = new Art();
            assets.Gate.SetResult(true);
            var views = new UIViewRegistry();
            views.Register<HomeWindow>();
            var parent = new GameObject("HeaderLease", typeof(RectTransform));
            var view = views.CreateAsync<HomeWindow>(assets, parent.transform, owner).GetAwaiter().GetResult();
            var binder = new HomeWindowBinder(view, null, null, null, null, null);
            UnityEngine.Object.Destroy(parent);
            yield return null;
            Assert.That(!view.Root, Is.True);
            Assert.DoesNotThrow(() => binder.ApplyPlayerHeader(null, null));
        }

        [UnityTest]
        public IEnumerator LobbyNameplateMatchesRecordedAccountAndTracksNicknameWidth()
        {
            using var owner = new BindingScope(default);
            var assets = new Art();
            assets.Gate.SetResult(true);
            var camera = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Nameplate capture camera"),typeof(Camera)).GetComponent<Camera>();
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Nameplate capture canvas"),typeof(Canvas)).GetComponent<Canvas>();
            var target = RenderTexture.GetTemporary(2464,1200,24);
            try
            {
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;
                canvas.scaleFactor = 1200f / 1080f;
                var views = new UIViewRegistry();
                views.Register<HomeWindow>();
                var view = views.CreateAsync<HomeWindow>(assets,canvas.transform,owner).GetAwaiter().GetResult();
                var locale = ArenaLabels.LoadAsync(assets,owner,"zh-Hans","ja").GetAwaiter().GetResult();
                var binder = new HomeWindowBinder(view,locale,null,null,null,null);
                binder.OpenAsync(owner).GetAwaiter().GetResult();
                var avatar=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Hud/Faces/c1065_s.png");
                Assert.That(avatar,Is.Not.Null);
                float prior = 0f;
                foreach (string nickname in new[] { "一只小守望", "一只小守望试用" })
                {
                    binder.ApplyPlayerHeader(nickname,avatar,null,70,1f);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    var mark = view.ProfileAccountMark;
                    Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(mark.sprite),Is.EqualTo("account_tier3_icon"));
                    Assert.That(view.Profile.fontSize,Is.EqualTo(24f*.77f*1.5f).Within(.01f));
                    Assert.That(view.Profile.characterSpacing,Is.LessThan(-2f));
                    var map=view.Root.GetComponent<BindingMap>();
                    Assert.That(map.Require<GameText>("profileRank").text,Is.EqualTo("70"));
                    Assert.That(map.Require<GameText>("profileRank").enabled,Is.True);
                    Assert.That(map.Require<GameText>("profileRank").font.name,Is.EqualTo("HeroLevelDigits"));
                    Assert.That(mark.rectTransform.anchoredPosition.x - view.Profile.preferredWidth,Is.EqualTo(24f).Within(.1f));
                    Assert.That(mark.rectTransform.anchoredPosition.x,Is.GreaterThan(prior));
                    prior = mark.rectTransform.anchoredPosition.x;
                    string folder = Environment.GetEnvironmentVariable("ASTRAL_LOBBY_CAPTURE");
                    if (string.IsNullOrWhiteSpace(folder) || nickname != "一只小守望") continue;
                    Directory.CreateDirectory(folder);
                    camera.Render();
                    var previous = RenderTexture.active;
                    var shot = new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                    try
                    {
                        RenderTexture.active = target;
                        shot.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                        shot.Apply();
                        File.WriteAllBytes(Path.Combine(folder,"home-recorded-nickname.png"),shot.EncodeToPNG());
                    }
                    finally { RenderTexture.active = previous; Object.Destroy(shot); }
                }
            }
            finally
            {
                camera.targetTexture = null;
                owner.Dispose();
                Object.Destroy(canvas.gameObject);
                Object.Destroy(camera.gameObject);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [UnityTest]
        public IEnumerator LobbyPortraitMatches1080pAnd4kWithoutChangingFraming()
        {
            using var owner = new BindingScope(default);
            var assets = new Art();
            assets.Gate.SetResult(true);
            var camera = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Lobby resolution test"), typeof(Camera)).GetComponent<Camera>();
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Lobby resolution canvas"), typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1f;
            RenderTexture screen = null;
            try
            {
                var views = new UIViewRegistry();
                views.Register<HomeWindow>();
                var view = views.CreateAsync<HomeWindow>(assets, canvas.transform, owner).GetAwaiter().GetResult();
                var locale = ArenaLabels.LoadAsync(assets, owner, "zh-Hans", "ja").GetAwaiter().GetResult();
                var binder = new HomeWindowBinder(view, locale, null, null, null, null);
                using var page = new BindingScope(owner.Token);
                binder.OpenAsync(page).GetAwaiter().GetResult();
                var actor = view.Root.GetComponentsInChildren<RawImage>().Single(image => image.name == global::AstralOath.Client.Core.NodeLabel.Format("Charlotte portrait"));
                var target = (RenderTexture)actor.texture;
                var portraitCamera = Resources.FindObjectsOfTypeAll<Camera>().Single(c => c.targetTexture == target);
                var folder = Environment.GetEnvironmentVariable("ASTRAL_LOBBY_CAPTURE");
                if (!string.IsNullOrEmpty(folder))
                {
                    var portrait = actor.GetComponent<UISkeletonPortrait>();
                    var player = (ISkeletonPlayer)typeof(UISkeletonPortrait)
                        .GetField("player", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(portrait);
                    player.Pause(true);
                    player.Seek(6.5f); // The fish is fully opaque here, with its snout already outside the old square.
                }
                foreach (var (width, height) in new[] {(1920, 1080), (3840, 2160), (1440, 1080), (3440, 1440), (1920, 1080)})
                {
                    camera.targetTexture = null;
                    if (screen) RenderTexture.ReleaseTemporary(screen);
                    screen = RenderTexture.GetTemporary(width, height, 16);
                    camera.targetTexture = screen;
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    portraitCamera.Render();
                    Assert.That(portraitCamera.orthographicSize, Is.EqualTo(3.10f).Within(.001f));
                    Assert.That(portraitCamera.transform.localPosition, Is.EqualTo(new Vector3(0, 4.85f, -10)));
                    var expectedHeight = Mathf.RoundToInt(height * 1.10f);
                    var expectedCenter = new Vector2(width * .508f, height * .485f);
                    var pixelsPerUnit = expectedHeight / 6.20f;
                    // Sample the leftmost fish pose and two points in the original view.
                    foreach (var point in new[] { new Vector2(-5.044f, 6.338f), new Vector2(0, 4.85f), new Vector2(1, 5.85f) })
                    {
                        var world = portraitCamera.transform.parent.TransformPoint(point);
                        var viewport = (Vector2)portraitCamera.WorldToViewportPoint(world);
                        Rect surface = actor.rectTransform.rect;
                        var pixel = RectTransformUtility.WorldToScreenPoint(camera, actor.rectTransform.TransformPoint(
                            surface.min + Vector2.Scale(surface.size, viewport)));
                        var expectedPixel = expectedCenter + (point - new Vector2(0, 4.85f)) * pixelsPerUnit;
                        Assert.That(Vector2.Distance(pixel, expectedPixel), Is.LessThan(1.0f), "Preserve the original world-to-screen transform.");
                        if (expectedPixel.x > 0 && expectedPixel.x < width && expectedPixel.y > 0 && expectedPixel.y < height)
                            Assert.That(viewport.x, Is.InRange(0f, 1f), "Visible source geometry must survive the portrait target.");
                    }
                    if (!string.IsNullOrEmpty(folder))
                    {
                        camera.Render();
                        var active = RenderTexture.active;
                        var shot = new Texture2D(screen.width, screen.height, TextureFormat.RGB24, false);
                        try
                        {
                            RenderTexture.active = screen;
                            shot.ReadPixels(new Rect(0, 0, screen.width, screen.height), 0, 0);
                            shot.Apply();
                            Directory.CreateDirectory(folder);
                            File.WriteAllBytes(Path.Combine(folder, $"lobby-{width}x{height}.png"), shot.EncodeToPNG());
                        }
                        finally { RenderTexture.active = active; Object.Destroy(shot); }
                    }
                    Assert.That(actor.texture, Is.SameAs(target), "The source actor must retain ownership of its target.");
                    Assert.That(target.height, Is.EqualTo(expectedHeight).Within(1), $"Lobby portrait at {height}p");
                    Assert.That(target.width, Is.GreaterThan(target.height));
                    Assert.That((float)target.width/target.height, Is.EqualTo(portraitCamera.aspect).Within(.002f));
                }
                page.Dispose();
                Assert.That(actor.texture, Is.Null);
                Assert.That(actor.GetComponent<AspectRatioFitter>().aspectRatio, Is.EqualTo(1f));
            }
            finally
            {
                camera.targetTexture = null;
                if (screen) RenderTexture.ReleaseTemporary(screen);
                Object.Destroy(canvas.gameObject);
                Object.Destroy(camera.gameObject);
            }
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator DisposedEntryOwnerStillFinishesBorrowedApplicationShutdown()
        {
            using var server=new ReadServer();
            using var owner=new BindingScope(default);
            using var services=new ServiceRegistry(owner.Token);
            using var entry=new FoundationEntry();
            var canvas=new GameObject(NodeLabel.Format("Disposed entry shutdown contract"),typeof(Canvas));
            var assets=new Art();
            services.Add<IAssetService>(assets);services.Add<ISceneAssetService>(assets);
            services.Add(new GameServerEndpoint(server.Address.AbsoluteUri));
            services.Add(new GameAccountSession("sample-test-session","test","test","c1001"));
            var status=new GameObject(NodeLabel.Format("Status"),typeof(RectTransform),typeof(GameText)).GetComponent<GameText>();
            var open=new GameObject(NodeLabel.Format("Open"),typeof(RectTransform),typeof(GameButton)).GetComponent<GameButton>();
            status.transform.SetParent(canvas.transform,false);open.transform.SetParent(canvas.transform,false);
            const BindingFlags members=BindingFlags.Instance|BindingFlags.NonPublic;
            const BindingFlags statics=BindingFlags.Static|BindingFlags.NonPublic;
            var launch=typeof(BattleOnlineLaunch);
            var handle=launch.GetField("sceneHandle",statics);
            var returning=launch.GetField("Returning",statics);var exited=launch.GetField("Exited",statics);
            Assert.That(handle.GetValue(null),Is.Null);Assert.That(BattleOnlineLaunch.IsActive,Is.False);
            var previousReturning=returning.GetValue(null);var previousExited=exited.GetValue(null);
            var scene=new DisposedOwnerShutdownScene();
            bool mediaReleased=false;
            using var media=new BindingScope(default);
            media.Add(()=>{Assert.That(scene.Completed,Is.True,"A disposed entry must still wait for native unload before borrowed media release.");mediaReleased=true;});
            var lease=new DisposedOwnerShutdownLease(()=>Assert.That(mediaReleased,Is.True,"Archive close must still follow media-scope release."));
            Task close=null;
            try
            {
                assets.Gate.TrySetResult(true);server.AllowResponse.TrySetResult(true);
                var start=entry.StartAsync(new GameLaunchContext(services,owner,canvas.transform,open,status,status,"zh-Hans","ja",false,true));
                while(!start.IsCompleted)yield return null;
                start.GetAwaiter().GetResult();
                var business=services.Get<IAppShutdown>();
                var type=business.GetType();
                var work=(CancellationTokenSource)type.GetField("navigationWork",members).GetValue(business);
                var cached=(CancellationToken)type.GetField("token",members).GetValue(business);
                var navigationOwner=(BindingScope)type.GetField("lifetime",members).GetValue(business);
                Assert.That(cached.IsCancellationRequested,Is.False,"This must be a normally initialized navigation owner.");
                // This is the same real owner teardown performed by FoundationEntry's
                // StartAsync catch before Bootstrap later consults its borrowed service.
                entry.Dispose();
                Assert.That(navigationOwner.Token.IsCancellationRequested,Is.True);
                Assert.That(cached.IsCancellationRequested,Is.True);
                Assert.Throws<ObjectDisposedException>(()=>{var disposed=work.Token;});
                Assert.That(services.Get<IAppShutdown>(),Is.SameAs(business));
                // Retained work can still require an awaited final teardown. These
                // controlled handles prove that the cancellation guard is not an early return.
                returning.SetValue(null,null);exited.SetValue(null,null);handle.SetValue(null,scene);
                type.GetField("replayScope",members).SetValue(business,media);
                type.GetField("replayLease",members).SetValue(business,lease);
                close=business.ShutdownAsync();
                Assert.That(business.ShutdownAsync(),Is.SameAs(close));
                while(scene.Calls==0)yield return null;
                Assert.That(close.IsCompleted,Is.False);Assert.That(mediaReleased,Is.False);Assert.That(lease.Calls,Is.Zero);
                scene.Complete();
                while(lease.Calls==0)yield return null;
                Assert.That(mediaReleased,Is.True);Assert.That(close.IsCompleted,Is.False);
                lease.Complete();
                while(!close.IsCompleted)yield return null;
                close.GetAwaiter().GetResult();
                Assert.That(scene.Calls,Is.EqualTo(1));Assert.That(lease.Calls,Is.EqualTo(1));
                Assert.That(handle.GetValue(null),Is.Null);
                Assert.That(business.ShutdownAsync(),Is.SameAs(close));
            }
            finally
            {
                scene.Complete();lease.Complete();
                returning.SetValue(null,previousReturning);exited.SetValue(null,previousExited);handle.SetValue(null,null);
                if(close?.IsFaulted==true){var observed=close.Exception;}
                Object.Destroy(canvas);
            }
        }

        private sealed class DisposedOwnerShutdownScene:ILoadedScene
        {
            private readonly TaskCompletionSource<bool> completion=new TaskCompletionSource<bool>();
            internal int Calls;internal bool Completed;
            public UnityEngine.SceneManagement.Scene Scene=>default;
            public Task UnloadAsync(){Calls++;return completion.Task;}
            internal void Complete(){Completed=true;completion.TrySetResult(true);}
        }
        private sealed class DisposedOwnerShutdownLease:IReplayArchiveLease
        {
            private readonly Action closing;private readonly TaskCompletionSource<bool> completion=new TaskCompletionSource<bool>();
            internal int Calls;
            internal DisposedOwnerShutdownLease(Action closing){this.closing=closing;}
            public string ArchiveId=>new string('c',32);public IAssetService Assets=>null;public ISceneAssetService Scenes=>null;
            public Task CloseAsync(){Calls++;closing();return completion.Task;}
            internal void Complete()=>completion.TrySetResult(true);
        }

        [UnityTest, Timeout(10000)]
        public IEnumerator FullPageCoverLimitsVisibleBrightnessChangeAfterAStall()
        {
            using var owner = new BindingScope(default);
            var type = typeof(FoundationEntry).Assembly.GetType("AstralOath.Client.FoundationDemo.ScreenFadeTransition", true);
            var fade = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, new object[]{ owner }, null);
            var opening = (Task)type.GetMethod("RunAsync", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(fade, new object[]{ (Func<Task>)(() => Task.CompletedTask), owner.Token });
            var group = GameObject.Find(NodeLabel.Path("Home loading curtain")).GetComponent<CanvasGroup>();
            float last = 1f, minimum = 1f;
            Thread.Sleep(270);
            while (!opening.IsCompleted)
            {
                yield return null;
                float light = 1f - group.alpha;
                if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                    light = Mathf.LinearToGammaSpace(light);
                minimum = Mathf.Min(minimum, light);
                Assert.That(Mathf.Abs(light - last), Is.LessThan(.35f), "Limit the displayed step, including the last frame into black.");
                last = light;
            }
            opening.GetAwaiter().GetResult();
            Assert.That(minimum, Is.Zero.Within(.001f));
            Assert.That(last, Is.EqualTo(1f).Within(.001f));
        }

        [UnityTest, Timeout(10000)]
        public IEnumerator QuickNavigationFadesBothWaysAndSwapsOnlyWhileBlack()
        {
            using var owner = new BindingScope(default);
            using var outgoing = new CancellationTokenSource();
            var type = typeof(FoundationEntry).Assembly.GetType("AstralOath.Client.FoundationDemo.ScreenFadeTransition", true);
            var fade = Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, new object[]{ owner }, null);
            var method = type.GetMethod("RunCoveredAsync", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            Task Swap(Func<Task> open, CancellationToken request, Func<CancellationToken,Task> prepare = null) =>
                (Task)method.Invoke(fade, new object[] {open, request, prepare});

            var pending = new TaskCompletionSource<bool>();
            var loading = new TaskCompletionSource<bool>();
            bool started = false;
            int swaps = 0;
            var opening = Swap(() =>
            {
                swaps++;
                outgoing.Cancel(); // Closing the previous page invalidates its button token.
                return pending.Task;
            }, outgoing.Token, ct => { started = true; return loading.Task; });
            Assert.That(started, Is.True, "Page IO starts on the click frame, in parallel with dimming.");
            var cover = GameObject.Find(NodeLabel.Path("Home loading curtain"));
            Assert.That(cover.GetComponent<Image>().color, Is.EqualTo(Color.black));
            var group = cover.GetComponent<CanvasGroup>();
            Assert.That(group.alpha, Is.Zero, "The previous page must not jump to black.");
            Assert.That(group.blocksRaycasts, Is.True);
            bool dimmed = false, revealed = false;
            while (group.alpha < 1)
            {
                dimmed |= group.alpha > 0 && group.alpha < 1;
                yield return null;
            }
            Assert.That(dimmed, Is.True, "Render an intermediate sample before closing the old page.");
            Assert.That(swaps, Is.Zero, "Do not remove the old page if preparation is still pending.");
            loading.SetResult(true);
            yield return new WaitUntil(() => outgoing.IsCancellationRequested);
            Assert.That(group.alpha, Is.EqualTo(1f));
            yield return null;
            Assert.That(cover.activeInHierarchy, Is.True);
            Assert.That(group.alpha, Is.EqualTo(1f));
            pending.SetResult(true);
            while (!opening.IsCompleted)
            {
                revealed |= group.alpha > 0 && group.alpha < 1;
                yield return null;
            }
            opening.GetAwaiter().GetResult();
            Assert.That(revealed, Is.True, "The ready page must not jump back to full brightness.");
            Assert.That(swaps, Is.EqualTo(1));
            Assert.That(cover.activeInHierarchy, Is.False);

            var failed = Swap(() => Task.FromException(new IOException("Page not available")), owner.Token);
            yield return new WaitUntil(() => failed.IsCompleted);
            Assert.That(failed.Exception?.GetBaseException(), Is.TypeOf<IOException>());
            Assert.That(cover.activeInHierarchy, Is.False);
            using var abandoned = new CancellationTokenSource();
            var cancelled = Swap(() => { swaps++; return Task.CompletedTask; }, abandoned.Token);
            abandoned.Cancel();
            yield return new WaitUntil(() => cancelled.IsCompleted);
            Assert.That(cancelled.IsCanceled, Is.True);
            Assert.That(swaps, Is.EqualTo(1), "Cancelling while dimming must leave the current page in place.");
            Assert.That(cover.activeInHierarchy, Is.False);
            var retry = Swap(() => Task.CompletedTask, owner.Token);
            yield return new WaitUntil(() => retry.IsCompleted);
            Assert.That(retry.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(cover.activeInHierarchy, Is.False);
        }

        [UnityTest, Timeout(45000)] public IEnumerator HeroBagSwapKeepsTheSharedCurtainUntilContentIsReady() =>
            Check(false, false, coverBag: true);
        [UnityTest] public IEnumerator HomeReusesLoginResourcesForBagHeroesAndSummon() => Check(false, false);
        [UnityTest, Timeout(30000)] public IEnumerator TowerFirstReadIsCoveredUntilReadyFrame() => Check(false, false, coverTower: true);
        // 无参数，返回 IEnumerator。从两个真实入口进入战报，模拟回放结束后沿原路返回，并复核失去资格的情况。
        [UnityTest, Timeout(60000)] public IEnumerator BattleRecordsBackTracksEntryAcrossReplay() => Check(false, false, records: true);
        [UnityTest, Timeout(30000)] public IEnumerator FriendEntryCoversFirstReadAndReopens() => Check(false, false, coverFriends: true);
        [UnityTest, Timeout(120000)] public IEnumerator GmActionsRetryAndRefreshTheAccount() => Check(false, false, gm: true);
        [UnityTest] public IEnumerator CancellingLoginRemovesTheBlackScreen() => Check(true, false);
        [UnityTest] public IEnumerator FailedHomeLoadRemovesTheBlackScreen() => Check(false, true);
        [UnityTest] public IEnumerator FullPageFadeSamplesBothRampsWhileGameTimeIsPaused()
        {
            float previous = Time.timeScale;
            try
            {
                Time.timeScale = 0f;
                yield return Check(false, false, sampleFade: true);
            }
            finally { Time.timeScale = previous; }
        }
        [UnityTest, Timeout(30000)] public IEnumerator SummonRereadsStateAfterPickupStarts() => Check(false, false, crossOpening: true);
        [UnityTest] public IEnumerator SummonRereadsStateAfterTheFreeReset() => Check(false, false, crossFreeReset: true);
        [UnityTest] public IEnumerator BagRetriesOnlyTheUnavailableInitialRead() => Check(false, false, failFirstArtifact: true);
        [UnityTest, Timeout(65000)]
        public IEnumerator BagAndHeroSnapshotsStayResidentWhileWaitingInTheArena() => Check(false, false, waitInArena: true);
        [UnityTest] public IEnumerator BattleReturnReopensTheOriginalRoomWithoutLeavingOrReplayingDraft() => Check(false, false, recoverRoom: true);
        [UnityTest] public IEnumerator ReturnedDirectoryCanCloseWhileTheRoomListIsStillLoading() => Check(false, false, slowDirectory: true);

        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        [UnityTest]
        public IEnumerator SettledDrawsUpdateResidentInventoriesBeforeTheHeroPageOpens()
        {
            using var server = new ReadServer();
            server.AllowResponse.SetResult(true);
            var navigationType = typeof(FoundationEntry).Assembly.GetType("AstralOath.Client.FoundationDemo.StartupNavigation", true);
            var start = navigationType.GetMethod("StartAsync", BindingFlags.NonPublic | BindingFlags.Static);
            for (int login = 1; login <= 2; ++login)
            {
                using var owner = new BindingScope(default);
                using var services = new ServiceRegistry(owner.Token);
                var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Account pages"), typeof(Canvas));
                try
                {
                    var assets = new Art();
                    assets.Gate.SetResult(true);
                    services.Add<IAssetService>(assets);
                    services.Add<ISceneAssetService>(assets);
                    services.Add(new GameServerEndpoint(server.Address.AbsoluteUri));
                    services.Add(new GameAccountSession("test-token-" + login, "p" + login, "Player", "c1001"));
                    server.InventoryVersion = login * 10;
                    var open = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Open"), typeof(RectTransform), typeof(GameButton)).GetComponent<GameButton>();
                    var status = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Status"), typeof(RectTransform), typeof(GameText)).GetComponent<GameText>();
                    open.transform.SetParent(canvas.transform, false);
                    status.transform.SetParent(canvas.transform, false);
                    var context = new GameLaunchContext(services, owner, canvas.transform, open, status, status, "zh-Hans", "ja", false, true);
                    var opening = (Task)start.Invoke(null, new object[] { context, owner });
                    yield return new WaitUntil(() => opening.IsCompleted);
                    opening.GetAwaiter().GetResult();
                    var nav = opening.GetType().GetProperty("Result").GetValue(opening);
                    AssertPreparedSupplementarySessions(nav, "p" + login);
                    AssertSupplementaryReads(server, login);
                    var cache = navigationType.GetField("firstReads", PrivateInstance).GetValue(nav);
                    object Value(string name) => cache.GetType().GetProperty(name, PrivateInstance).GetValue(cache);
                    Task Fetch(string name) => (Task)cache.GetType().GetMethod(name, PrivateInstance)
                        .Invoke(cache, new object[] { owner.Token });
                    var heroes = (HeroInventorySnapshot)Value("Heroes");
                    Assert.That(heroes.capacity, Is.EqualTo(1000 + login * 10));
                    Assert.That(((ArtifactInventorySnapshot)Value("Artifacts")).capacity, Is.EqualTo(1000 + login * 10));
                    Assert.That(((EquipmentInventorySnapshot)Value("Equipment")).version, Is.EqualTo(server.EquipmentVersion));
                    if (login == 2) continue;

                    var equipment = (EquipmentInventoryApi)navigationType.GetField("equipment", PrivateInstance).GetValue(nav);
                    string item = Guid.NewGuid().ToString("N"), ownerId = Guid.NewGuid().ToString("N");
                    Task<EquipmentInventorySnapshot> Change() => equipment.ChangeAsync("equip", Guid.NewGuid().ToString("N"),
                        ownerId, item, "weapon", 1, owner.Token);
                    server.EquipmentVersion = 2;
                    var equip = Change();
                    yield return new WaitUntil(() => equip.IsCompleted);
                    Assert.That(Value("Equipment"), Is.SameAs(equip.GetAwaiter().GetResult()));
                    Assert.That(server.Calls.Count(x => x == "GET /api/inventory/equipment"), Is.EqualTo(1));
                    server.EquipmentVersion = 3;
                    server.RejectEquipment = true;
                    var conflict = Change();
                    yield return new WaitUntil(() => conflict.IsCompleted);
                    Assert.That((conflict.Exception?.InnerException as EquipmentRequestException)?.Code, Is.EqualTo("equipment_version_conflict"));
                    var reload = Fetch("ReadEquipmentAsync");
                    yield return new WaitUntil(() => reload.IsCompleted);
                    reload.GetAwaiter().GetResult();
                    Assert.That(((EquipmentInventorySnapshot)Value("Equipment")).version, Is.EqualTo(3));
                    cache.GetType().GetMethod("ApplyEquipment", PrivateInstance).Invoke(cache, new object[] { equip.Result });
                    Assert.That(((EquipmentInventorySnapshot)Value("Equipment")).version, Is.EqualTo(3),
                        "Replaying an older equipment receipt must preserve the reconciled inventory.");
                    Assert.That(server.Calls.Count(x => x == "GET /api/inventory/equipment"), Is.EqualTo(2));
                    Assert.That(Value("Heroes"), Is.SameAs(heroes));
                    var focus = navigationType.GetMethod("RefreshEquipmentOnReturnAsync", PrivateInstance);
                    Assert.That(focus, Is.Not.Null, "Switching back to this client must validate the known equipment version.");
                    Task Refocus() => (Task)focus.Invoke(nav, null);
                    var unchanged = Refocus();
                    yield return new WaitUntil(() => unchanged.IsCompleted);
                    unchanged.GetAwaiter().GetResult();
                    Assert.That(server.LastEquipmentValidator, Is.EqualTo("\"3\""));
                    Assert.That(server.Calls.Count(x => x == "GET /api/inventory/equipment"), Is.EqualTo(2));
                    server.EquipmentVersion = 4;
                    var remoteChange = Refocus();
                    yield return new WaitUntil(() => remoteChange.IsCompleted);
                    remoteChange.GetAwaiter().GetResult();
                    Assert.That(((EquipmentInventorySnapshot)Value("Equipment")).version, Is.EqualTo(4));
                    Assert.That(server.Calls.Count(x => x == "GET /api/inventory/equipment"), Is.EqualTo(3));

                    ++server.InventoryVersion;
                    var artifacts = (ArtifactInventoryApi)navigationType.GetField("artifacts", PrivateInstance).GetValue(nav);
                    var locking = artifacts.LockAsync("a1", Guid.NewGuid().ToString("N"), true, owner.Token);
                    yield return new WaitUntil(() => locking.IsCompleted);
                    locking.GetAwaiter().GetResult();
                    Assert.That(Value("Artifacts"), Is.Null);
                    Assert.That(Value("Heroes"), Is.SameAs(heroes));
                    var refresh = Fetch("ReadArtifactsAsync");
                    yield return new WaitUntil(() => refresh.IsCompleted);
                    refresh.GetAwaiter().GetResult();
                    Assert.That(((ArtifactInventorySnapshot)Value("Artifacts")).capacity, Is.EqualTo(1011));

                    ++server.InventoryVersion;
                    var summon = navigationType.GetField("summon", PrivateInstance).GetValue(nav);
                    var draw = summon.GetType().GetMethod("DrawAsync");
                    var requestType = draw.GetParameters()[0].ParameterType;
                    var request = Activator.CreateInstance(requestType);
                    requestType.GetField("requestId").SetValue(request, Guid.NewGuid().ToString("N"));
                    requestType.GetField("bannerId").SetValue(request, "covenant");
                    requestType.GetField("count").SetValue(request, 1);
                    var newHero = Guid.NewGuid().ToString("N");
                    var newArtifact = Guid.NewGuid().ToString("N");
                    foreach (var reward in new[] { ("hero", newHero, false), ("hero", newHero, false),
                        ("hero", Guid.NewGuid().ToString("N"), true), ("artifact", newArtifact, false) })
                    {
                        string requestId = Guid.NewGuid().ToString("N");
                        requestType.GetField("requestId").SetValue(request, requestId);
                        string template = reward.Item1 == "hero" ? "c1001" : "ef0001";
                        server.DrawReceipt = "{\"requestId\":\"" + requestId + "\",\"bannerId\":\"covenant\",\"count\":1,\"results\":[{\"kind\":\"" +
                            reward.Item1 + "\",\"templateId\":\"" + template + "\",\"instanceId\":\"" + reward.Item2 +
                            "\",\"stars\":3,\"inStorage\":" + (reward.Item3 ? "true" : "false") + "}]}";
                        var drawing = (Task)draw.Invoke(summon, new object[] { request, owner.Token });
                        yield return new WaitUntil(() => drawing.IsCompleted);
                        drawing.GetAwaiter().GetResult();
                        Assert.That(Value("Heroes"), Is.Not.Null, "A confirmed draw evicted the login roster.");
                        Assert.That(Value("Artifacts"), Is.Not.Null);
                    }
                    var granted = (HeroInventorySnapshot)Value("Heroes");
                    Assert.That(granted.used, Is.EqualTo(1));
                    Assert.That(granted.heroes.Single().instanceId, Is.EqualTo(newHero));
                    Assert.That(granted.heroes.Single().level, Is.EqualTo(1));
                    Assert.That(((ArtifactInventorySnapshot)Value("Artifacts")).artifacts.Single().instanceId, Is.EqualTo(newArtifact));
                    server.RejectDraw = true;
                    var rejected = (Task)draw.Invoke(summon, new object[] { request, owner.Token });
                    yield return new WaitUntil(() => rejected.IsCompleted);
                    Assert.That(rejected.Exception?.InnerException?.GetType().Name, Is.EqualTo("SummonRequestException"));
                    Assert.That(Value("Heroes"), Is.SameAs(granted));
                    string storedId = Guid.NewGuid().ToString("N");
                    server.StoredRewards = "{\"items\":[{\"kind\":\"hero\",\"templateId\":\"c1001\",\"instanceId\":\"" +
                        storedId + "\",\"stars\":3}]}";
                    var storage = (Task)summon.GetType().GetMethod("StorageAsync").Invoke(summon, new object[] { owner.Token });
                    yield return new WaitUntil(() => storage.IsCompleted);
                    storage.GetAwaiter().GetResult();
                    var claim = (Task)summon.GetType().GetMethod("ClaimAsync").Invoke(summon, new object[] { new[] { storedId }, owner.Token });
                    yield return new WaitUntil(() => claim.IsCompleted);
                    claim.GetAwaiter().GetResult();
                    Assert.That(((HeroInventorySnapshot)Value("Heroes")).heroes.Select(hero => hero.instanceId),
                        Is.EqualTo(new[] { newHero, storedId }));
                    var inventory = (Task)navigationType.GetMethod("OpenInventory", PrivateInstance)
                        .Invoke(nav, new object[] { true, owner.Token });
                    yield return new WaitUntil(() => inventory.IsCompleted);
                    inventory.GetAwaiter().GetResult();
                    var page = canvas.GetComponentsInChildren<BindingMap>(true)
                        .Single(map => map.name == NodeLabel.Format("HeroInventory(Clone)") || map.name == NodeLabel.Format("HeroInventory"));
                    var toBag = (Task)navigationType.GetMethod("OpenInventory", PrivateInstance)
                        .Invoke(nav, new object[] { false, owner.Token });
                    Assert.That(page.Require<GameObject>("roster").activeInHierarchy, Is.True,
                        "Hero to bag should retain the current page during the short dissolve.");
                    Assert.That(GameObject.Find(NodeLabel.Path("Home loading curtain")), Is.Null);
                    yield return new WaitUntil(() => toBag.IsCompleted);
                    toBag.GetAwaiter().GetResult();
                    Assert.That(page.Require<GameObject>("bag").activeInHierarchy, Is.True);
                    Assert.That(server.Calls.Count(x => x == "GET /api/inventory/heroes"), Is.EqualTo(1));
                }
                finally { owner.Dispose(); Object.Destroy(canvas); }
            }
            Assert.That(server.Calls.Count(x => x == "GET /api/inventory/heroes"), Is.EqualTo(2));
            Assert.That(server.Calls.Count(x => x == "GET /api/inventory/artifacts"), Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator PendingReadCannotRestoreTheSnapshotInvalidatedByAWrite()
        {
            var type = typeof(FoundationEntry).Assembly.GetType("AstralOath.Client.FoundationDemo.HomeFirstReads", true)
                .GetNestedType("Snapshot`1", BindingFlags.NonPublic).MakeGenericType(typeof(HeroInventorySnapshot));
            var before = new TaskCompletionSource<HeroInventorySnapshot>();
            var after = new TaskCompletionSource<HeroInventorySnapshot>();
            int fetches = 0;
            Func<CancellationToken, Task<HeroInventorySnapshot>> fetch = _ => ++fetches == 1 ? before.Task : after.Task;
            var cache = Activator.CreateInstance(type, PrivateInstance, null, new object[] { fetch, CancellationToken.None }, null);
            Task<HeroInventorySnapshot> Read(CancellationToken ct) =>
                (Task<HeroInventorySnapshot>)type.GetMethod("GetAsync", PrivateInstance).Invoke(cache, new object[] { ct });
            var first = Read(default);
            using var closing = new CancellationTokenSource();
            var closedPage = Read(closing.Token);
            closing.Cancel();
            yield return new WaitUntil(() => closedPage.IsCompleted);
            Assert.That(closedPage.IsCanceled, Is.True);
            Assert.That(fetches, Is.EqualTo(1), "Closing one page cannot cancel another page's account read.");
            type.GetMethod("Invalidate", PrivateInstance).Invoke(cache, null);
            var second = Read(default);
            var authoritative = new HeroInventorySnapshot { used = 2 };
            after.SetResult(authoritative);
            yield return new WaitUntil(() => second.IsCompleted);
            before.SetResult(new HeroInventorySnapshot { used = 1 });
            yield return new WaitUntil(() => first.IsCompleted);
            Assert.That(first.GetAwaiter().GetResult(), Is.SameAs(authoritative));
            Assert.That(second.GetAwaiter().GetResult(), Is.SameAs(authoritative));
            Assert.That(Read(default).Result, Is.SameAs(authoritative));
            Assert.That(fetches, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator ClosingTheReturnedDirectoryWhileItsRoomReadIsPendingIsANormalExit()
        {
            using var server = new ReadServer();
            using var lifetime = new BindingScope(default);
            using var page = new BindingScope(lifetime.Token);
            using var windows = new WindowCoordinator(lifetime.Token);
            using var api = new ArenaApi(server.Address, lifetime.Token, new GameAccountSession("sample-test-session", "test", "test", "c1001"));
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Directory cancellation"), typeof(Canvas));
            try
            {
                var assets = new Art();
                assets.Gate.SetResult(true);
                var views = new UIViewRegistry();
                views.Register<ArenaDirectory>();
                views.Register<ArenaCreateRoom>();
                var directory = views.CreateAsync<ArenaDirectory>(assets, canvas.transform, lifetime);
                var create = views.CreateAsync<ArenaCreateRoom>(assets, canvas.transform, lifetime);
                var labels = ArenaLabels.LoadAsync(assets, lifetime, "zh-Hans", "ja");
                yield return new WaitUntil(() => directory.IsCompleted && create.IsCompleted && labels.IsCompleted);
                var binder = new ArenaDirectoryBinder(directory.Result, create.Result, labels.Result, api, windows,
                    (_, __) => Task.CompletedTask, () => Task.CompletedTask, "test");
                var opening = binder.OpenAsync(page);
                yield return new WaitUntil(() => !server.Calls.IsEmpty);
                page.Dispose();
                yield return new WaitUntil(() => opening.IsCompleted);
                Assert.That(opening.Status, Is.EqualTo(TaskStatus.RanToCompletion),
                    "Closing the page while its room request is pending must not report a task cancellation to the player.");
            }
            finally { Object.Destroy(canvas); }
        }

        private static void AssertSupplementaryReads(ReadServer server, int logins)
        {
            var calls = server.SupplementaryCalls.ToArray();
            Assert.That(calls.Count(call => call == "GET /api/profile/me"), Is.EqualTo(logins), "Each new login prepares its own profile.");
            Assert.That(calls.Count(call => call == "GET /api/chat/preferences"), Is.EqualTo(logins), "Chat preferences are prepared once per login.");
            Assert.That(calls.Count(call => call == "GET /api/mail/summary"), Is.GreaterThanOrEqualTo(logins));
            Assert.That(calls.Any(call => call == "GET /api/chat/channels/1/messages?after=0&waitMs=0"), Is.True, "A new account joins public channel one.");
            Assert.That(calls.Where(call => call.StartsWith("GET /api/chat/channels/", StringComparison.Ordinal))
                .All(call => call.StartsWith("GET /api/chat/channels/1/", StringComparison.Ordinal)), Is.True);
            Assert.That(calls.All(call => call.StartsWith("GET ", StringComparison.Ordinal)), Is.True, "Preparation never writes Mail/Profile/Chat data.");
            Assert.That(server.UnexpectedSupplementaryCalls, Is.Empty, "New module endpoints need a deliberate fixture response.");
            Assert.That(server.PreparationWarnings, Is.Empty, "Invalid fixture responses must not be hidden behind optional preparation warnings.");
        }
        private static void AssertPreparedSupplementarySessions(object navigation, string player)
        {
            object Field(string name) => navigation.GetType().GetField(name, PrivateInstance).GetValue(navigation);
            var profile = ((PlayerProfileSession)Field("profileSession")).Self;
            Assert.That(profile, Is.Not.Null); Assert.That(profile.playerId, Is.EqualTo(player));
            Assert.That(profile.isSelf && profile.canEdit, Is.True); Assert.That(profile.displayName, Is.EqualTo("Prepared-" + player));
            var chat = (ChannelChatSession)Field("chatSession");
            Assert.That(chat.Channel, Is.EqualTo(1)); Assert.That(chat.Preferences, Is.Not.Null);
            Assert.That(chat.Preferences.favoriteChannel, Is.Null); Assert.That(chat.Preferences.keywords, Is.Empty);
            Assert.That(chat.Preferences.notifications.hero5 && chat.Preferences.notifications.artifact5 &&
                chat.Preferences.notifications.guildPromotion && chat.Preferences.notifications.generalChat, Is.True);
            var summary = ((MailSession)Field("mailSession")).Summary;
            Assert.That(summary, Is.Not.Null); Assert.That(summary.playerId, Is.EqualTo(player));
            Assert.That(summary.realmId, Is.EqualTo("test-realm")); Assert.That(summary.energy, Is.Not.Null); Assert.That(summary.balances, Is.Not.Null);
        }

        private static IEnumerator WaitForState(Func<bool> condition, string message)
        {
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(condition(), Is.True, message);
        }

        // 参数均为 bool。cancel 取消登录，fail 模拟主页加载失败，crossFreeReset 跨免费重置，failFirstArtifact 让神器首读失败，
        // recoverRoom 恢复原房间，slowDirectory 延迟目录，waitInArena 验证缓存，sampleFade 采样过场，gm 验证管理操作，
        // coverTower 检查竞技场遮罩，crossOpening 跨卡池开放，coverFriends 和 coverBag 检查好友及背包遮罩，
        // records 检查战报入口、回放与模拟战资格。返回 IEnumerator，在登录后的真实页面上执行所选场景。
        private static IEnumerator Check(bool cancel, bool fail, bool crossFreeReset = false, bool failFirstArtifact = false, bool recoverRoom = false, bool slowDirectory = false, bool waitInArena = false, bool sampleFade = false, bool gm = false, bool coverTower = false, bool crossOpening = false, bool coverFriends = false, bool coverBag = false, bool records = false)
        {
            using var server = new ReadServer { CrossOpening = crossOpening, CrossFreeReset = crossFreeReset, FailFirstArtifact = failFirstArtifact, KeepArenaRoom = recoverRoom, SlowDirectory = slowDirectory, HoldTowerRead = coverTower, WithRoster = coverBag };
            using var owner = new BindingScope(default);
            using var services = new ServiceRegistry(owner.Token);
            using var entry = new FoundationEntry();
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Prepared home test"), typeof(Canvas));
            // 战报返回用实际高度缩放的画布，避免默认 100×100 世界画布误判通用消息栏的排版。
            if (gm || records)
            {
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = canvas.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = 1;
            }
            var assets = new Art();
            services.Add<IAssetService>(assets);
            services.Add<ISceneAssetService>(assets);
            services.Add(new GameServerEndpoint(server.Address.AbsoluteUri));
            services.Add(new GameAccountSession("sample-test-session", "test", "test", "c1001"));
            if (recoverRoom || slowDirectory) services.Add(new CurrentPresentation(TestArchiveId));
            var status = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Status"), typeof(RectTransform), typeof(GameText)).GetComponent<GameText>();
            var open = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Open"), typeof(RectTransform), typeof(GameButton)).GetComponent<GameButton>();
            open.transform.SetParent(canvas.transform, false);
            status.transform.SetParent(canvas.transform, false);
            BindingMap Page(string name) => canvas.GetComponentsInChildren<BindingMap>(true)
                .SingleOrDefault(v => v.name == global::AstralOath.Client.Core.NodeLabel.Format(name) || v.name == global::AstralOath.Client.Core.NodeLabel.Format(name + "(Clone)"));
            try
            {
                var start = entry.StartAsync(new GameLaunchContext(services, owner, canvas.transform, open, status, status, "zh-Hans", "ja", false, true));
                yield return null;
                var cover = GameObject.Find(global::AstralOath.Client.Core.NodeLabel.Path("Home loading curtain"));
                Assert.That(cover, Is.Not.Null, "The admitted player must see black while the first load is pending.");
                Assert.That(cover.GetComponent<Image>().color, Is.EqualTo(Color.black));
                Assert.That(cover.GetComponent<Image>().raycastTarget, Is.True);
                var fade = cover.GetComponent<CanvasGroup>();
                Assert.That(fade, Is.Not.Null, "The cover must fade between the two pages.");
                if (!cancel)
                {
                    if (sampleFade)
                    {
                        yield return new WaitUntil(() => fade.alpha > 0f);
                        Assert.That(fade.alpha, Is.LessThan(1f), "Fade to black must draw intermediate frames.");
                    }
                    yield return new WaitUntil(() => fade.alpha >= 1f);
                    Assert.That(cover.activeInHierarchy, Is.True);
                }
                Assert.That(Page("HomeWindow"), Is.Null);
                if (cancel) owner.Dispose();
                else if (fail) assets.Gate.SetException(new IOException("Test unavailable asset"));
                else
                {
                    assets.Gate.SetResult(true);
                    yield return new WaitUntil(() => !server.Calls.IsEmpty || start.IsCompleted);
                    if (start.IsFaulted || start.IsCanceled) start.GetAwaiter().GetResult();
                    Assert.That(cover.activeInHierarchy, Is.True, "The account read is still pending.");
                    Assert.That(Page("HomeWindow").gameObject.activeInHierarchy, Is.False);
                    server.AllowResponse.SetResult(true);
                    if (sampleFade)
                    {
                        yield return new WaitUntil(() => fade.alpha < 1f || start.IsCompleted);
                        Assert.That(fade.alpha, Is.GreaterThan(0f), "Reveal the new page over multiple frames.");
                        Assert.That(Page("HomeWindow").gameObject.activeInHierarchy, Is.True);
                    }
                }
                yield return new WaitUntil(() => start.IsCompleted);
                Assert.That(GameObject.Find(global::AstralOath.Client.Core.NodeLabel.Path("Home loading curtain")), Is.Null);
                if (cancel || fail) { Assert.That(start.IsCanceled || start.IsFaulted, Is.True); yield break; }
                start.GetAwaiter().GetResult();
                var home = Page("HomeWindow");
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                if (records)
                {
                    var navigation = services.Get<IAppShutdown>();
                    const BindingFlags privateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
                    var type = navigation.GetType();
                    yield return ClickReady(home, "arena");
                    yield return WaitForState(() => Page("ArenaTower") && Page("ArenaTower").gameObject.activeInHierarchy &&
                        !cover.activeInHierarchy, "竞技场未打开。");
                    var tower = Page("ArenaTower");
                    var directory = Page("ArenaDirectory");
                    foreach (bool simulation in new[] { false, true, true })
                    {
                        bool revoked = simulation && directory.gameObject.activeInHierarchy;
                        if (simulation && !revoked)
                        {
                            yield return ClickReady(tower, "simulation");
                            yield return WaitForState(() => directory.gameObject.activeInHierarchy &&
                                directory.Require<GameButton>("create").IsInteractable(), "模拟战未打开。");
                        }
                        yield return ClickReady(simulation ? directory : tower, simulation ? "records" : "record");
                        yield return WaitForState(() => Page("BattleRecords") && Page("BattleRecords").gameObject.activeInHierarchy &&
                            !cover.activeInHierarchy, "记录页未打开。");
                        if (!revoked)
                        {
                            // 走原生场景发出的两个通知，跳过测试服务器没有提供的回放带和演出资源。
                            var previous = Page("BattleRecords");
                            type.GetField("returnToRecords", privateInstance).SetValue(navigation, true);
                            var returning = (Task)type.GetMethod("ReturnFromBattleAsync", privateInstance).Invoke(navigation, null);
                            yield return WaitForState(() => returning.IsCompleted, "回放未返回记录页。");
                            returning.GetAwaiter().GetResult();
                            type.GetMethod("ReplayExited", privateInstance).Invoke(navigation, null);
                            yield return null;
                            Assert.That(Page("BattleRecords"), Is.Not.SameAs(previous));
                        }
                        server.SimulationLocked = revoked;
                        int checks = server.Calls.Count(x => x == "GET /api/arena/rooms/current");
                        yield return ClickReady(Page("BattleRecords"), "back");
                        yield return WaitForState(() => (tower.gameObject.activeInHierarchy || directory.gameObject.activeInHierarchy)
                            && !cover.activeInHierarchy, "战报没有返回竞技场或模拟战。");
                        Assert.That(directory.gameObject.activeInHierarchy, Is.EqualTo(simulation && !revoked));
                        Assert.That(tower.gameObject.activeInHierarchy, Is.EqualTo(!simulation || revoked));
                        if (!simulation) Assert.That(server.Calls.Any(x => x.Contains("/api/arena/rooms")), Is.False);
                        Assert.That(server.Calls.Count(x => x == "GET /api/arena/rooms/current"),
                            Is.EqualTo(checks + (simulation ? 1 : 0)), "返回时只有模拟战入口应读一次当前房间。");
                    }
                    // 目录已拒绝资格且刷新到 9 名英雄，点击塔页模拟战不得发请求。
                    int prior = server.Calls.Count(x => x == "GET /api/arena/rooms/current");
                    yield return ClickReady(tower, "simulation");
                    yield return null;
                    Assert.That(server.Calls.Count(x => x == "GET /api/arena/rooms/current"), Is.EqualTo(prior));
                    yield return new WaitForSecondsRealtime(.3f);
                    var locked = tower.GetComponentsInChildren<GameText>().Single(t => t.text.Contains("不同的可选英雄"));
                    Assert.That(locked.GetComponentInParent<ToastLayout>(), Is.Not.Null, "模拟战资格通过通用底部弹板提示。");
                    Canvas.ForceUpdateCanvases();
                    locked.ForceMeshUpdate();
                    Assert.That(locked.isTextTruncated, Is.False, $"完整展示模拟战等级和可选英雄数，区域 {locked.rectTransform.rect}，字号 {locked.fontSize}。");
                    yield return MailPresentationTests.Frame(locked.canvas.rootCanvas.gameObject, "SimulationLocked", 2348, 1320, "ASTRAL_ENTRY_CAPTURE_DIR");
                    yield return null;
                    // 通过普通战报返回，刷新到合格状态。再次点击之前失去资格，不能让旧快照打开目录。
                    server.SimulationLocked = false;
                    yield return ClickReady(tower, "record");
                    yield return WaitForState(() => Page("BattleRecords") && Page("BattleRecords").gameObject.activeInHierarchy &&
                        !cover.activeInHierarchy, "未能重新打开普通战报。");
                    yield return ClickReady(Page("BattleRecords"), "back");
                    yield return WaitForState(() => tower.gameObject.activeInHierarchy && !cover.activeInHierarchy, "未能刷新竞技场资格。");
                    server.SimulationLocked = true;
                    int reads = server.Calls.Count(x => x == "GET /api/arena/tower");
                    yield return ClickReady(tower, "simulation");
                    yield return WaitForState(() => directory.gameObject.activeInHierarchy ||
                        (server.Calls.Count(x => x == "GET /api/arena/tower") > reads && !cover.activeInHierarchy),
                        "资格失效后没有刷新竞技场。");
                    Assert.That(directory.gameObject.activeInHierarchy, Is.False, "资格失效后不能先展示空目录再处理拒绝。");
                    Assert.That(tower.gameObject.activeInHierarchy, Is.True);
                    Assert.That(server.Calls.Count(x => x == "GET /api/arena/rooms/current"), Is.EqualTo(prior + 1));
                    Assert.That(tower.GetComponentsInChildren<ToastLayout>().Any(t =>
                        t.GetComponentsInChildren<GameText>().Any(label => label.text.Contains("不同的可选英雄"))), Is.True,
                        "已失去资格时刷新本页后也要明确说明原因。");
                    yield break;
                }
                if (coverFriends)
                {
                    const string read = "GET /api/friends?page=0";
                    for (int attempt = 1; attempt <= 2; attempt++)
                    {
                        yield return ClickReady(home, "more");
                        yield return WaitForState(() => Page("HomeMoreMenu") && Page("HomeMoreMenu").gameObject.activeInHierarchy, "Drawer did not open.");
                        yield return ClickReady(Page("HomeMoreMenu"), "feature.friends");
                        Assert.That(cover.activeInHierarchy, Is.True, "Opening friends must reuse the black navigation curtain.");
                        yield return WaitForState(() => server.SupplementaryCalls.Count(x => x == read) == attempt, "Friends were not loaded.");
                        var friends = Page("FriendWindow");
                        Assert.That(friends.gameObject.activeInHierarchy, Is.True);
                        if (attempt == 1)
                        {
                            Assert.That(fade.alpha, Is.EqualTo(1f), "The first read must remain covered.");
                            server.AllowFriendRead.SetResult(true);
                            yield return WaitForState(() => !string.IsNullOrEmpty(friends.Require<GameText>("total").text), "The first friend page never rendered.");
                            Assert.That(fade.alpha, Is.EqualTo(1f), "Reveal only after the populated layout has rendered.");
                        }
                        yield return WaitForState(() => !cover.activeInHierarchy, "The friends entry left the curtain up.");
                        yield return ClickReady(friends, "back");
                        yield return WaitForState(() => !Page("FriendWindow"), "The previous friends overlay was not released.");
                    }
                    Assert.That(server.SupplementaryCalls.Count(x => x == read), Is.EqualTo(2));
                    Assert.That(home.gameObject.activeInHierarchy, Is.True);
                    yield break;
                }
                if (coverTower)
                {
                    home.Require<GameButton>("arena").onClick.Invoke();
                    yield return new WaitUntil(() => server.Calls.Contains("GET /api/arena/tower"));
                    Assert.That(cover.activeInHierarchy, Is.True, "The first tower read is still pending.");
                    Assert.That(fade.alpha, Is.EqualTo(1f), "The loading-only tower frame must stay behind black.");
                    server.AllowTowerRead.SetResult(true);
                    var tower = Page("ArenaTower");
                    Assert.That(tower, Is.Not.Null);
                    yield return new WaitUntil(() => tower.Require<GameButton>("challenge").interactable);
                    Assert.That(fade.alpha, Is.EqualTo(1f), "The first populated tower frame is still covered.");
                    yield return new WaitUntil(() => !cover.activeInHierarchy);
                    Assert.That(tower.gameObject.activeInHierarchy, Is.True);
                    Assert.That(server.Calls.Count(call => call == "GET /api/arena/tower"), Is.EqualTo(1));
                    tower.Require<GameButton>("back").onClick.Invoke();
                    yield return new WaitUntil(() => home.gameObject.activeInHierarchy);
                    yield break;
                }
                Assert.That(Page("DevelopmentGmWindow"), Is.Not.Null, "A signed-in Editor account must have a floating GM entry.");
                Assert.That(Page("DevelopmentGmWindow").Require<GameObject>("panel").activeSelf, Is.False);
                Assert.That(assets.Loaded.Count(address => address == RookieRewardArt.Address), Is.EqualTo(1),
                    "The GM window preloads the shared reward icons during login.");
                Assert.That(assets.Loaded.Where(address => address != RookieRewardArt.Address && !address.StartsWith("character/ui/", StringComparison.Ordinal)).Distinct().Count(), Is.EqualTo(13), "The developer entry and seven first-open dependencies should be resident.");
                Assert.That(server.Calls.Count(x => x == "GET /api/inventory/equipment"), Is.EqualTo(1),
                    "Equipment must load during the login curtain, before the first page opens.");
                Assert.That(server.Calls.Count, Is.EqualTo(4), string.Join(", ", server.Calls));
                Assert.That(server.Calls.All(x => x.StartsWith("GET ")), Is.True);
                AssertSupplementaryReads(server, 1);
                Assert.That(home.Require<GameText>("profile").text, Is.EqualTo("Prepared-test"),
                    "The server's self profile must update the home header, rather than being swallowed as an optional read failure.");
                Assert.That(assets.Loaded.Count(address => address == "character/ui/index"), Is.EqualTo(1));
                Assert.That(assets.Loaded.Where(address => address.StartsWith("character/ui/", StringComparison.Ordinal)),
                    Has.All.Matches<string>(address => address == "character/ui/index" || address.StartsWith("character/ui/thumbs/", StringComparison.Ordinal)),
                    "Initial home may load its account thumbnail, never every hero's detailed art.");
                int beforeClicks = assets.Loaded.Count(address => !address.StartsWith("character/ui/", StringComparison.Ordinal));
                if (gm)
                {
                    var panel = Page("DevelopmentGmWindow");
                    void Click(string key) => panel.Require<GameButton>(key).onClick.Invoke();
                    GameButton Row() => panel.Require<ScrollRect>("items").content.GetComponentsInChildren<GameButton>()
                        .FirstOrDefault(button => button.gameObject.activeInHierarchy);
                    yield return DevelopmentGmCapture.Frame(canvas, "entry");
                    DevelopmentGmCapture.DragAndTapEntry(panel);
                    yield return new WaitUntil(() => Row() != null);
                    Assert.That(server.GmAuthorization, Is.EqualTo("Bearer sample-test-session"));
                    yield return DevelopmentGmCapture.Frame(canvas, "resources");
                    Click("diagnostics");
                    Assert.That(panel.Require<GameText>("report").text, Does.Contain("test-realm").And.Not.Contain("sample-test-session"));
                    yield return new WaitUntil(() => !panel.Require<GameText>("report").text.Contains("— FPS"));
                    yield return DevelopmentGmCapture.Frame(canvas, "diagnostics");
                    Click("inventory");
                    Row().onClick.Invoke();
                    yield return DevelopmentGmCapture.Frame(canvas, "inventory");
                    panel.Require<TMPro.TMP_InputField>("amount").text = "11";
                    Click("submit");
                    Assert.That(server.GmRequests, Is.Empty);
                    panel.Require<TMPro.TMP_InputField>("amount").text = "2";
                    Click("submit");
                    yield return new WaitUntil(() => panel.Require<GameText>("submitLabel").text == "重试原请求");
                    Click("close");
                    var gmPanel = panel.Require<GameObject>("panel");
                    Assert.That(gmPanel.GetComponent<CanvasGroup>().interactable, Is.False);
                    yield return WaitForState(() => !gmPanel.activeSelf,"GM panel did not finish its close transition.");
                    Click("entry");
                    yield return new WaitUntil(() => panel.Require<GameText>("status").text.Contains("尚未确认"));
                    Click("submit");
                    yield return new WaitUntil(() => panel.Require<GameText>("status").text.Contains("已生效"));
                    var payloads = server.GmRequests.ToArray();
                    Assert.That(payloads.Length, Is.EqualTo(2));
                    Assert.That(payloads[1], Is.EqualTo(payloads[0]));
                    Assert.That(payloads[0], Does.Contain("\"action\":\"hero\"").And.Contain("\"key\":\"c1001\"").And.Contain("\"value\":2"));
                    yield return new WaitUntil(() => server.Calls.Count(call => call == "GET /api/inventory/heroes") >= 3);
                    Click("resources");
                    panel.Require<TMPro.TMP_InputField>("amount").text = "1000000001";
                    Click("submit");
                    Assert.That(panel.Require<GameText>("status").text, Does.Contain("1,000,000,000"));
                    Assert.That(server.GmRequests.Count, Is.EqualTo(2));
                    panel.Require<TMPro.TMP_InputField>("amount").text = "123";
                    Click("submit");
                    yield return new WaitUntil(() => panel.Require<GameText>("status").text.Contains("已生效"));
                    Assert.That(server.GmRequests.Last(), Does.Contain("\"action\":\"set\"").And.Contain("\"key\":\"gold\"").And.Contain("\"value\":123"));
                    server.HoldGmRequest = server.GmRequests.Count + 1;
                    yield return DevelopmentGmForgeChecks.Check(panel, server.GmRequests, canvas,
                        () => server.ReleaseGmFailure.TrySetResult(true));
                    Click("close");
                    yield return DevelopmentGmCapture.Frame(canvas, "entry-dragged");
                    yield return DevelopmentGmCapture.BattleRoundTrip(canvas, panel);
                    owner.Dispose();
                    yield return null;
                    Assert.That(Page("DevelopmentGmWindow"), Is.Null);
                    yield break;
                }
                IEnumerator ClickReady(BindingMap map,string key)
                {
                    var button = map.Require<GameButton>(key);
                    yield return WaitForState(() => button.isActiveAndEnabled && button.IsInteractable(),key+" did not become interactive.");
                    button.onClick.Invoke();
                }

                if (waitInArena || recoverRoom || slowDirectory)
                {
                    yield return ClickReady(home,"arena");
                    yield return WaitForState(() => Page("ArenaTower")?.Require<GameButton>("challenge").interactable == true &&
                        !cover.activeInHierarchy,"Tower never revealed its populated controls.");
                    yield return ClickReady(Page("ArenaTower"),"simulation");
                }
                if (waitInArena)
                {
                    yield return new WaitUntil(() => Page("ArenaDirectory")?.Require<GameButton>("create").interactable == true &&
                        server.Calls.Any(call => call.StartsWith("GET /api/arena/rooms?")));
                    yield return new WaitForSecondsRealtime(30.25f);
                    Page("ArenaDirectory").Require<GameButton>("back").onClick.Invoke();
                    yield return WaitForState(() => home.gameObject.activeInHierarchy,"Home did not reopen after leaving the room list.");
                    var arenaLoads = assets.Loaded.Where(address => !address.StartsWith("character/ui/",StringComparison.Ordinal)).Skip(beforeClicks);
                    Assert.That(arenaLoads,Is.EquivalentTo(new[]{"arena/tower","arena/draft-art"}));
                    beforeClicks += 2;
                }
                if (recoverRoom || slowDirectory)
                {
                    yield return WaitForState(() => Page("ArenaDraft")?.Require<GameObject>("preban").activeInHierarchy == true &&
                        server.Calls.Contains("GET /api/arena/rooms/current"),"Initial seated preban did not open.");
                    Assert.That(server.SeatRequests.TryPeek(out var firstSeatRequest), Is.True);
                    Assert.That(firstSeatRequest.bearer, Is.EqualTo("Bearer sample-test-session"));
                    Assert.That(firstSeatRequest.archive, Is.EqualTo(TestArchiveId));
                    server.BattleEnded = true;
                    var returning = BattleOnlineLaunch.ExitAsync();
                    if (slowDirectory)
                    {
                        yield return new WaitUntil(() => server.Calls.Any(x => x.StartsWith("GET /api/arena/rooms?")));
                        yield return WaitForState(() => returning.IsCompleted,"Returning must finish while the room listing response is held.");
                        Assert.That(server.AllowDirectoryList.Task.IsCompleted, Is.False);
                        returning.GetAwaiter().GetResult();
                        Assert.That(Page("ArenaDirectory").gameObject.activeInHierarchy, Is.True);
                        Page("ArenaDirectory").Require<GameButton>("back").onClick.Invoke();
                        yield return WaitForState(() => home.gameObject.activeInHierarchy,"Back must return home while the room listing is held.");
                        Assert.That(server.AllowDirectoryList.Task.IsCompleted, Is.False);
                        server.AllowDirectoryList.SetResult(true);
                        yield return null;
                        yield break;
                    }
                    yield return new WaitUntil(() => returning.IsCompleted);
                    returning.GetAwaiter().GetResult();
                    Assert.That(server.Calls.Count(x => x == "POST /api/arena/rooms/surviving-room/leave"), Is.Zero);
                    Assert.That(server.Calls.Count(x => x == "GET /api/arena/rooms/current"), Is.EqualTo(2));
                    Assert.That(Page("ArenaRoom").gameObject.activeInHierarchy, Is.True);
                    Assert.That(Page("ArenaDirectory").gameObject.activeInHierarchy, Is.False);
                    yield return new WaitUntil(() => server.Calls.Count(x => x.EndsWith("/events")) >= 2);
                    yield return new WaitUntil(() => server.Calls.Count(x => x.EndsWith("/draft")) >= 2);
                    yield return new WaitForSecondsRealtime(.1f);
                    Assert.That(assets.Loaded.Count(x => x == "arena/draft"), Is.EqualTo(1), "The resumed room reopened the settled draft.");
                    server.DraftId = "new-draft";
                    server.SignalRoomChange.SetResult(true);
                    yield return new WaitUntil(() => Page("ArenaDraft") && Page("ArenaDraft").gameObject.activeInHierarchy);
                    Assert.That(assets.Loaded.Count(x => x == "arena/draft"), Is.EqualTo(2));
                    yield break;
                }
                var portrait = home.Require<RawImage>("lobbyPortrait").texture;
                yield return ClickReady(home,"bag");
                yield return WaitForState(() => Page("HeroInventory")?.Require<GameObject>("bag").activeInHierarchy == true,
                    "The bag did not open.");
                Assert.That(assets.Loaded.Count(address => address == RookieRewardArt.Address), Is.EqualTo(1));
                var inventory = Page("HeroInventory");
                var rows = inventory.Require<ScrollRect>("bagScroll");
                var sheet = inventory.GetComponent<CanvasGroup>();
                Assert.That(sheet, Is.Not.Null, "Bag entry and exit overlap the lobby, without a black curtain.");
                Assert.That(sheet.alpha, Is.LessThan(1f), "The first frame must retain part of the previous page.");
                Assert.That(home.gameObject.activeInHierarchy, Is.True);
                Assert.That(sheet.interactable, Is.False);
                Assert.That(portrait, Is.Not.Null);
                Assert.That(home.Require<RawImage>("lobbyPortrait").texture, Is.SameAs(portrait),
                    "Do not restart the lobby portrait while the bag is still translucent.");
                yield return WaitForState(() => sheet.interactable && !home.gameObject.activeInHierarchy, "Bag never took ownership.");
                Assert.That(sheet.alpha, Is.EqualTo(1f));
                var entrance = rows.viewport.GetComponent<CanvasGroup>();
                Assert.That(entrance, Is.Not.Null, "Reveal the bag list without dimming the header or the full window.");
                Assert.That(cover.activeInHierarchy, Is.False);
                yield return WaitForState(() => entrance.alpha == 1f, "Bag entrance did not settle.");
                if (coverBag)
                {
                    var bagHeader=inventory.GetComponentsInChildren<BindingMap>().Single(map =>
                        AccountHeader.TryGetPage(map,out var page) && page==AccountHeaderPage.Bag);
                    yield return ClickReady(bagHeader,"more");
                    var quick=Page("HomeMoreMenu");
                    yield return ClickReady(quick,"close");
                    yield return WaitForState(()=>!quick.gameObject.activeInHierarchy,"Drawer did not return to the bag.");
                    Assert.That(inventory.Require<GameObject>("bag").activeInHierarchy,Is.True);
                }
                if (failFirstArtifact)
                {
                    yield return new WaitUntil(() => server.Calls.Count == 5);
                    Assert.That(server.Calls.Count(x => x.EndsWith("/artifacts")), Is.EqualTo(2));
                    yield return ClickReady(inventory,"back");
                    yield return ClickReady(home,"more");
                    yield return ClickReady(Page("HomeMoreMenu"),"heroes");
                    yield return WaitForState(() => inventory.Require<GameObject>("roster").activeInHierarchy && !cover.activeInHierarchy,
                        "Hero roster did not reopen after the initial retry.");
                    Assert.That(server.Calls.Count(x => x.EndsWith("/artifacts")), Is.EqualTo(2),
                        "A successful retry must be retained for the next page in this login.");
                    yield break;
                }
                yield return ClickReady(inventory,"back");
                yield return WaitForState(() => !inventory.gameObject.activeInHierarchy, "Bag did not finish its return.");
                Assert.That(sheet.alpha, Is.EqualTo(1f));
                Assert.That(cover.activeSelf, Is.False);
                yield return ClickReady(home,"more");
                var drawer = Page("HomeMoreMenu");
                yield return ClickReady(drawer,"heroes");
                Assert.That(cover.activeInHierarchy, Is.True, "The hero route must reuse the login curtain.");
                Assert.That(drawer.GetComponent<CanvasGroup>().interactable, Is.False,"The closing drawer must release input immediately.");
                yield return WaitForState(() => !drawer.gameObject.activeInHierarchy,"The drawer did not finish its exit.");
                yield return WaitForState(() => inventory.Require<GameObject>("roster").activeInHierarchy && !cover.activeInHierarchy,
                    "The queued hero route did not reveal the roster.");
                Assert.That(inventory.gameObject.activeInHierarchy, Is.True);
                Assert.That(Page("HeroInventory"), Is.SameAs(inventory));
                if (coverBag)
                {
                    var heroHeader = inventory.GetComponentsInChildren<BindingMap>().Single(map =>
                        AccountHeader.TryGetPage(map, out var page) && page == AccountHeaderPage.Hero);
                    yield return ClickReady(heroHeader,"bag");
                    Assert.True(cover.activeInHierarchy,"The isolated blue inventory wallpaper must not replace the live roster.");
                    var bagRoot=inventory.Require<GameObject>("bag");
                    yield return WaitForState(()=>bagRoot.activeInHierarchy,"Bag never took over.");
                    Assert.That(fade.alpha,Is.EqualTo(1f).Within(.001f),"Swap only under an opaque curtain.");
                    yield return WaitForState(()=>!cover.activeInHierarchy,"Cover remained after the bag was ready.");
                    Assert.That(rows.content.childCount,Is.GreaterThan(0));
                    yield break;
                }
                if (waitInArena)
                {
                    yield return new WaitForSecondsRealtime(.15f);
                    Assert.That(assets.Loaded.Count(address => !address.StartsWith("character/ui/", StringComparison.Ordinal)), Is.EqualTo(beforeClicks));
                    Assert.That(server.Calls.Count(x => x == "GET /api/inventory/heroes"), Is.EqualTo(1));
                    Assert.That(server.Calls.Count(x => x == "GET /api/inventory/artifacts"), Is.EqualTo(1));
                    Assert.That(server.Calls.Count(x => x == "GET /api/inventory/equipment"), Is.EqualTo(1));
                    yield break;
                }
                yield return ClickReady(inventory,"back");
                Assert.That(cover.activeInHierarchy, Is.True, "Roster return must not cut directly to the lobby.");
                yield return WaitForState(() => home.gameObject.activeInHierarchy && !cover.activeInHierarchy, "Lobby did not reveal.");
                yield return ClickReady(home,"more");
                // The drawer shares the visible home navigation. Its duplicate summon button is hidden.
                yield return ClickReady(home,"summon");
                yield return new WaitUntil(() => Page("SummonWindow") && Page("SummonWindow").gameObject.activeInHierarchy);
                if (crossFreeReset || crossOpening)
                {
                    var deadline = Time.realtimeSinceStartupAsDouble + 2d;
                    yield return new WaitUntil(() => server.Calls.Count >= 5 || Time.realtimeSinceStartupAsDouble >= deadline);
                }
                Assert.That(Page("SummonWindow").Require<GameButton>("covenant").interactable, Is.True);
                Assert.That(server.Calls.Count, Is.EqualTo(crossFreeReset || crossOpening ? 5 : 4), string.Join(", ", server.Calls));
                Assert.That(assets.Loaded.Count(address => !address.StartsWith("character/ui/", StringComparison.Ordinal)), Is.EqualTo(beforeClicks));
                Debug.Log("Home warm login: " + beforeClicks + " asset loads, " + string.Join(", ", server.Calls) + "; bag, heroes and summon reused all reads.");
            }
            finally { owner.Dispose(); Object.Destroy(canvas); }
        }
    }
}
#endif
