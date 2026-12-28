using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Client.PlayerProfile
{
    // Login-scoped, sharing the HTTP transport owned by PlayerProfileSession.
    public sealed class FriendSession : IDisposable
    {
        private sealed class Intent
        {
            public readonly string id = Guid.NewGuid().ToString("N");
            public string kind, playerId, relationId;
            public bool dispatched;
            public FriendReceipt receipt;
            public Task<FriendReceipt> running;
        }

        private readonly IFriendApi api;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly CancellationToken cancellation;
        private Intent pending;
        private int page, displayedPage = -1;
        private long sequence, pageRequest, searchRequest, publishedPage, publishedSearch;

        public FriendSession(IFriendApi api)
        {
            this.api = api ?? throw new ArgumentNullException(nameof(api));
            cancellation = lifetime.Token;
        }

        public FriendSnapshot Snapshot { get; private set; } = new FriendSnapshot();
        public FriendRow[] SearchResults { get; private set; } = Array.Empty<FriendRow>();
        public bool Loaded => displayedPage >= 0;
        public bool HasPending => pending != null;
        public bool HasIncoming => Snapshot.incoming.Length != 0;
        public event Action Changed;

        private bool dirty;
        private Task refreshing;

        // 登录、断线重连或收到好友变化时读取权威列表。请求过程中再次收到通知，只追加一次读取。
        public void Invalidate()
        {
            if (cancellation.IsCancellationRequested) return;
            dirty = true;
            if (refreshing == null || refreshing.IsCompleted) refreshing = RefreshIncomingAsync();
        }

        private async Task RefreshIncomingAsync()
        {
            while (dirty && !cancellation.IsCancellationRequested)
            {
                dirty = false;
                try { await ReadPageAsync(true, cancellation); }
                catch (Exception error) when (error is IOException || error is HttpRequestException || error is OperationCanceledException)
                {
                    // 后台请求失败时保留最后的有效状态，下一次更新或重连会再次同步。
                }
            }
        }

        public Task RefreshAsync(int page, CancellationToken token)
        {
            cancellation.ThrowIfCancellationRequested();
            token.ThrowIfCancellationRequested();
            if (page < 0) throw new ArgumentOutOfRangeException(nameof(page));
            this.page = page;
            return ReadPageAsync(false, token);
        }

        private async Task ReadPageAsync(bool keepShown, CancellationToken token, Intent completed = null)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, token);
            long request = pageRequest = ++sequence;
            var result = await api.FriendsAsync(page, linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            if (request != pageRequest)
            {
                if (completed != null && pending == completed)
                {
                    pending = null;
                    Changed?.Invoke();
                }
                return;
            }
            if (result == null || result.capacity <= 0) throw new IOException("Invalid friend page.");
            CheckRows(result.friends);
            CheckRows(result.incoming);
            CheckRows(result.outgoing);
            CheckRows(result.recommendations);

            // A successful request removes the target from the next server recommendation
            // page. Keep their place and show the new state until an explicit refresh.
            Snapshot = new FriendSnapshot
            {
                capacity = result.capacity, requestCapacity = result.requestCapacity,
                friends = result.friends, incoming = result.incoming, outgoing = result.outgoing,
                recommendations = keepShown && displayedPage == page
                    ? Reconcile(Snapshot.recommendations, result) : result.recommendations
            };
            displayedPage = page;
            publishedPage = request;
            if (completed != null && pending == completed) pending = null;
            if (request > publishedSearch) SearchResults = Reconcile(SearchResults, result);
            Changed?.Invoke();
        }

        public async Task SearchAsync(string mode, string query, CancellationToken token)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, token);
            linked.Token.ThrowIfCancellationRequested();
            long request = searchRequest = ++sequence;
            var results = await api.SearchFriendsAsync(mode, query, linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            if (request != searchRequest) return;
            CheckRows(results);
            publishedSearch = request;
            SearchResults = request < publishedPage ? Reconcile(results, Snapshot) : results;
            Changed?.Invoke();
        }

        private static void CheckRows(FriendRow[] rows)
        {
            if (rows == null || Array.Exists(rows, row => string.IsNullOrWhiteSpace(row?.playerId)))
                throw new IOException("Invalid friend rows.");
        }

        private static FriendRow[] Reconcile(FriendRow[] visible, FriendSnapshot page)
        {
            return Array.ConvertAll(visible, row =>
            {
                bool Same(FriendRow other) => row.playerId == other.playerId;
                var fresh = Array.Find(page.friends, Same) ?? Array.Find(page.incoming, Same)
                    ?? Array.Find(page.outgoing, Same) ?? Array.Find(page.recommendations, Same);
                if (fresh != null) return fresh;
                if (row.relation == "none") return row;
                // A removed relationship may be outside the current recommendation page.
                return new FriendRow
                {
                    playerId = row.playerId, uid = row.uid, displayName = row.displayName, avatarId = row.avatarId,
                    rank = row.rank, greeting = row.greeting, online = row.online, lastActiveSeconds = row.lastActiveSeconds,
                    relation = "none", relationId = ""
                };
            });
        }

        public Task ActAsync(string kind, FriendRow row, CancellationToken token)
        {
            cancellation.ThrowIfCancellationRequested();
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(row?.playerId)) throw new ArgumentException("Missing player.", nameof(row));
            string relationId = kind == "request" ? "" : row.relationId;
            if (pending == null)
                pending = new Intent { kind = kind, playerId = row.playerId, relationId = relationId };
            else if (pending.kind != kind || pending.playerId != row.playerId || pending.relationId != relationId)
                throw new InvalidOperationException("Another friend action is awaiting a receipt.");
            return Start(pending, token);
        }

        public Task RetryPendingAsync(CancellationToken token)
        {
            cancellation.ThrowIfCancellationRequested();
            token.ThrowIfCancellationRequested();
            return pending == null ? Task.CompletedTask : Start(pending, token);
        }

        private Task Start(Intent intent, CancellationToken token)
        {
            if (intent.running == null || intent.running.IsCompleted) intent.running = SendAsync(intent, token);
            return PlayerProfileSession.AwaitPage(intent.running, token);
        }

        private async Task<FriendReceipt> SendAsync(Intent intent, CancellationToken pageToken)
        {
            var call = new FriendActionRequest
            {
                requestId = intent.id, kind = intent.kind, playerId = intent.playerId, relationId = intent.relationId
            };
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            using var registration = pageToken.Register(() => { if (!call.dispatched) attempt.Cancel(); });
            if (intent.receipt == null)
            {
                try
                {
                    var receipt = await api.ActFriendAsync(call, attempt.Token);
                    attempt.Token.ThrowIfCancellationRequested();
                    string expected = call.kind == "request" ? "outgoing" : call.kind == "accept" ? "friend" : "none";
                    if (receipt == null || receipt.playerId != intent.playerId || receipt.relation != expected ||
                        (expected != "none" && string.IsNullOrEmpty(receipt.relationId)) ||
                        (expected == "friend" && receipt.relationId != intent.relationId))
                        throw new IOException("Invalid friend receipt.");
                    intent.receipt = receipt;
                }
                catch (PlayerProfileRequestException error) when ((int)error.Status >= 400 && (int)error.Status < 500)
                {
                    pending = null;
                    if (error.Status == HttpStatusCode.Conflict)
                    {
                        try { await ReadPageAsync(true, attempt.Token); }
                        catch (Exception e) when (e is IOException || e is HttpRequestException || e is OperationCanceledException)
                        {
                            // Preserve the authoritative rejection if the follow-up read fails.
                        }
                    }
                    throw;
                }
                catch
                {
                    intent.dispatched |= call.dispatched;
                    if (!intent.dispatched) pending = null;
                    throw;
                }
            }

            // Retrying a failed follow-up read must not post the action again. A replayed
            // receipt can be much older than the current relationship.
            await ReadPageAsync(true, attempt.Token, intent);
            return intent.receipt;
        }

        public void Dispose()
        {
            if (cancellation.IsCancellationRequested) return;
            lifetime.Cancel();
            Changed = null;
            pending = null;
            displayedPage = -1;
            Snapshot = new FriendSnapshot();
            SearchResults = Array.Empty<FriendRow>();
            lifetime.Dispose();
        }
    }
}
