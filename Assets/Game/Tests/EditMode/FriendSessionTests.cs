using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.PlayerProfile;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class FriendSessionTests
    {
        private static FriendRow Row(string id, string state = "none", string relationId = "") =>
            new FriendRow { playerId = id, relation = state, relationId = relationId, rank = 1 };

        private sealed class Api : IFriendApi
        {
            internal FriendSnapshot data = new FriendSnapshot { capacity = 20, requestCapacity = 20 };
            internal FriendRow[] results = Array.Empty<FriendRow>();
            internal readonly List<FriendActionRequest> sent = new List<FriendActionRequest>();
            internal TaskCompletionSource<FriendSnapshot> slowPage;
            internal TaskCompletionSource<FriendRow[]> slowSearch;
            internal TaskCompletionSource<FriendReceipt> slowWrite;
            internal Exception error;
            internal int lastPage = -1;

            public Task<FriendSnapshot> FriendsAsync(int page, CancellationToken token)
            {
                lastPage = page;
                return slowPage?.Task ?? Task.FromResult(data);
            }

            public Task<FriendRow[]> SearchFriendsAsync(string mode, string query, CancellationToken token) =>
                slowSearch?.Task ?? Task.FromResult(results);

            public Task<FriendReceipt> ActFriendAsync(FriendActionRequest request, CancellationToken token)
            {
                request.dispatched = true;
                sent.Add(request);
                if (error != null) throw error;
                return slowWrite?.Task ?? Task.FromResult(new FriendReceipt
                {
                    playerId = request.playerId, relation = "outgoing", relationId = "one"
                });
            }
        }

        private sealed class Transport : HttpMessageHandler
        {
            internal string path, body, auth, response;
            internal HttpStatusCode status = HttpStatusCode.OK;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                path = request.RequestUri.PathAndQuery;
                auth = request.Headers.Authorization?.ToString();
                body = request.Content == null ? null : await request.Content.ReadAsStringAsync();
                return new HttpResponseMessage(status) { Content = new StringContent(response) };
            }
        }

        private static IEnumerator Done(Task task)
        {
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) throw task.Exception.InnerException;
            Assert.That(task.IsCanceled, Is.False);
        }

        [UnityTest] public IEnumerator IncomingDotsTrackRefreshAndResolution() => Done(Incoming());
        private static async Task Incoming()
        {
            foreach (var action in new[] { "accept", "decline" })
            {
                var api = new Api();
                using var session = new FriendSession(api);
                var applicant = Row("b", "incoming", "r");
                api.data.incoming = new[] { applicant };
                session.Invalidate();
                Assert.That(session.HasIncoming, Is.True);
                api.slowWrite = new TaskCompletionSource<FriendReceipt>();
                var change = session.ActAsync(action, applicant, default);
                Assert.That(session.HasIncoming, Is.True);
                api.data.incoming = Array.Empty<FriendRow>();
                api.slowWrite.SetResult(new FriendReceipt
                {
                    playerId = "b", relation = action == "accept" ? "friend" : "none",
                    relationId = action == "accept" ? "r" : ""
                });
                await change;
                Assert.That(session.HasIncoming, Is.False);
            }
        }

        [UnityTest] public IEnumerator SocialAuthPathsAndPayloads() => Done(Contract());
        private static async Task Contract()
        {
            var transport = new Transport { response = "{\"capacity\":20,\"friends\":[{\"addedAtUnixSeconds\":3000000001}]}" };
            using var api = new PlayerProfileApi(new Uri("http://localhost"), _ => Task.FromResult("test"), transport);
            IFriendApi friends = api;
            var page = await friends.FriendsAsync(3, default);
            Assert.That(transport.path, Is.EqualTo("/api/friends?page=3"));
            Assert.That(transport.auth, Is.EqualTo("Bearer test"));
            Assert.That(transport.body, Is.Null);
            Assert.That(page.friends[0].addedAtUnixSeconds, Is.EqualTo(3000000001L));
            transport.response = "{\"players\":[{\"uid\":\"6123456789\"}]}";
            var rows = await friends.SearchFriendsAsync("uid", "6123456789", default);
            Assert.That(transport.path, Is.EqualTo("/api/friends/search"));
            Assert.That((string)JObject.Parse(transport.body)["query"], Is.EqualTo(rows[0].uid));
            transport.response = "{\"playerId\":\"a\",\"relation\":\"friend\",\"relationId\":\"r\"}";
            var action = new FriendActionRequest { requestId = "id", playerId = "a", relationId = "r", kind = "accept" };
            var receipt = await friends.ActFriendAsync(action, default);
            Assert.That(transport.path, Is.EqualTo("/api/friends/actions"));
            Assert.That(receipt.relationId, Is.EqualTo("r"));
            Assert.That((string)JObject.Parse(transport.body)["kind"], Is.EqualTo("accept"));
            Assert.That(JObject.Parse(transport.body)["dispatched"], Is.Null);
            Assert.That(action.dispatched, Is.True);
        }

        [UnityTest] public IEnumerator ProfileCountChangesWithoutEdit() => Done(ProfileCount());
        private static async Task ProfileCount()
        {
            var transport = new Transport();
            using var session = new PlayerProfileSession(new PlayerProfileApi(new Uri("http://localhost"), _ => Task.FromResult("test"), transport));
            int updates = 0;
            session.Changed += _ => updates++;
            foreach (int count in new[] { 0, 1, 1, 0 })
            {
                transport.response = "{\"isSelf\":true,\"playerId\":\"me\",\"realmId\":\"r\",\"version\":4,\"friendCapacity\":20,\"friendCount\":" + count + "}";
                await session.ReadAsync(null, default);
                Assert.That(session.Self.friendCount, Is.EqualTo(count));
            }
            Assert.That(updates, Is.EqualTo(3));
        }

        [UnityTest] public IEnumerator RequestKeepsVisibleRecommendationAndSearchState() => Done(Recommended());
        private static async Task Recommended()
        {
            var api = new Api { results = new[] { Row("a") } };
            api.data.recommendations = new[] { Row("a"), Row("b") };
            using var session = new FriendSession(api);
            await session.RefreshAsync(2, default);
            await session.SearchAsync("nickname", "Alice", default);
            var old = session.Snapshot.recommendations[0];
            api.data = new FriendSnapshot
            {
                capacity = 20, outgoing = new[] { Row("a", "outgoing", "one") },
                recommendations = new[] { Row("b"), Row("c") }
            };
            bool? pendingAtRefresh=null;
            session.Changed+=()=>pendingAtRefresh=session.HasPending;
            await session.ActAsync("request", old, default);
            Assert.That(pendingAtRefresh,Is.False,"Published success must hide Retry even when opened via another profile.");
            Assert.That(api.lastPage, Is.EqualTo(2));
            Assert.That(session.Snapshot.recommendations[0].relation, Is.EqualTo("outgoing"));
            Assert.That(session.Snapshot.recommendations[1].playerId, Is.EqualTo("b"));
            Assert.That(session.SearchResults[0].relationId, Is.EqualTo("one"));
            await session.RefreshAsync(3, default);
            Assert.That(session.Snapshot.recommendations[0].playerId, Is.EqualTo("b"));
            Assert.That(api.lastPage, Is.EqualTo(3));
        }

        [UnityTest] public IEnumerator DirectRequestRetriesSameIntentBeforeAnyListOpen() => Done(Direct());
        private static async Task Direct()
        {
            var api = new Api { error = new IOException("lost") };
            using var session = new FriendSession(api);
            var target = Row("a");
            try { await session.ActAsync("request", target, default); Assert.Fail(); }
            catch (IOException) { }
            Assert.That(session.HasPending, Is.True);
            target.playerId = "b";
            api.error = null;
            api.data.outgoing = new[] { Row("a", "outgoing", "one") };
            await session.RetryPendingAsync(default);
            Assert.That(api.sent.Count, Is.EqualTo(2));
            Assert.That(api.sent[1].requestId, Is.EqualTo(api.sent[0].requestId));
            Assert.That(Guid.TryParseExact(api.sent[0].requestId, "N", out _), Is.True);
            Assert.That(api.sent[1].playerId, Is.EqualTo("a"));
            Assert.That(session.HasPending, Is.False);
            Assert.That(session.Loaded, Is.True);
            Assert.That(session.Snapshot.outgoing.Length, Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator ConflictReloadsCurrentRelationWithoutRepeatingWrite() => Done(Conflict());
        private static async Task Conflict()
        {
            var api = new Api { error = new PlayerProfileRequestException(HttpStatusCode.Conflict, "friend_changed") };
            api.data.incoming = new[] { Row("target", "incoming", "next") };
            using var session = new FriendSession(api);
            try { await session.ActAsync("accept", Row("target", "incoming", "old"), default); Assert.Fail(); }
            catch (PlayerProfileRequestException ex) { Assert.That(ex.Code, Is.EqualTo("friend_changed")); }
            Assert.That(api.sent.Count, Is.EqualTo(1));
            Assert.That(api.sent[0].relationId, Is.EqualTo("old"));
            Assert.That(session.HasPending, Is.False);
            Assert.That(session.Snapshot.incoming[0].relationId, Is.EqualTo("next"));
        }

        [UnityTest] public IEnumerator StaleReadsCannotOverwriteNewerPageOrSearch() => Done(Races());
        private static async Task Races()
        {
            var api = new Api();
            using var session = new FriendSession(api);
            var slowPage = api.slowPage = new TaskCompletionSource<FriendSnapshot>();
            var slowSearch = api.slowSearch = new TaskCompletionSource<FriendRow[]>();
            var oldPage = session.RefreshAsync(0, default);
            var oldSearch = session.SearchAsync("nickname", "Alice", default);
            api.slowPage = null;
            api.slowSearch = null;
            api.data.friends = new[] { Row("b", "friend", "new") };
            api.results = new[] { Row("c") };
            await session.RefreshAsync(1, default);
            await session.SearchAsync("nickname", "Charlie", default);
            slowPage.SetResult(new FriendSnapshot { capacity = 20 });
            slowSearch.SetResult(new[] { Row("a") });
            try { await oldPage; } catch (OperationCanceledException) { }
            try { await oldSearch; } catch (OperationCanceledException) { }
            Assert.That(session.Snapshot.friends[0].playerId, Is.EqualTo("b"));
            Assert.That(session.SearchResults[0].playerId, Is.EqualTo("c"));
        }

        [UnityTest] public IEnumerator ClosedPageStopsWaitingWhileLoginOwnsWrite() => Done(Closing());
        private static async Task Closing()
        {
            var api = new Api { slowWrite = new TaskCompletionSource<FriendReceipt>() };
            using var session = new FriendSession(api);
            using var page = new CancellationTokenSource();
            var task = session.ActAsync("request", Row("a"), page.Token);
            page.Cancel();
            bool detached = task.IsCompleted || await Task.WhenAny(task, Task.Delay(1000)) == task;
            api.data.outgoing = new[] { Row("a", "outgoing", "one") };
            api.slowWrite.SetResult(new FriendReceipt { playerId = "a", relation = "outgoing", relationId = "one" });
            Assert.That(detached, Is.True);
            try { await task; Assert.Fail(); } catch (OperationCanceledException) { }
            await session.RetryPendingAsync(default);
            Assert.That(api.sent.Count, Is.EqualTo(1));
            Assert.That(session.Snapshot.outgoing.Length, Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator LogoutStopsLatePublish() => Done(Logout());
        private static async Task Logout()
        {
            var api = new Api { slowPage = new TaskCompletionSource<FriendSnapshot>() };
            using var session = new FriendSession(api);
            int changed = 0;
            session.Changed += () => changed++;
            var task = session.RefreshAsync(0, default);
            session.Dispose();
            api.slowPage.SetResult(new FriendSnapshot { capacity = 20 });
            try { await task; Assert.Fail(); } catch (OperationCanceledException) { }
            Assert.That(changed, Is.Zero);
            Assert.That(session.Loaded, Is.False);
        }
    }
}
