using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Client.BattleScene
{
    // The BP controller transfers this single pull-only owner to the battle presenter.
    // No background loop reads events or advances the caller's cursor during that transfer.
    public sealed class SpectatorSession : IDisposable
    {
        readonly SpectatorApi api;
        readonly CancellationTokenSource closing;
        readonly SemaphoreSlim reads = new SemaphoreSlim(1, 1);
        readonly object lifecycle = new object();
        readonly string roomId;
        string pinnedDraft, pinnedContent, pinnedRealm;
        int disposed, pending;
        public SpectatorState Current { get; private set; }
        public string RoomId => roomId;
        internal Uri Endpoint => api.Endpoint;

        public SpectatorSession(SpectatorApi api, string roomId, CancellationToken lifetime)
        {
            this.api = api ?? throw new ArgumentNullException(nameof(api));
            if (string.IsNullOrEmpty(roomId)) throw new ArgumentException("A room identity is required.", nameof(roomId));
            this.roomId = roomId;
            closing = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        }

        public async Task<SpectatorState> ReadAsync(ulong after, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (Volatile.Read(ref disposed) != 0) throw new ObjectDisposedException(nameof(SpectatorSession));
            CancellationTokenSource linked;
            lock (lifecycle)
            {
                if (disposed != 0) throw new ObjectDisposedException(nameof(SpectatorSession));
                linked = CancellationTokenSource.CreateLinkedTokenSource(token, closing.Token);
                pending++;
            }
            bool entered = false;
            try
            {
                await reads.WaitAsync(linked.Token).ConfigureAwait(false);
                entered = true;
                var state = await api.ReadAsync(roomId, pinnedDraft, after, linked.Token).ConfigureAwait(false);
                linked.Token.ThrowIfCancellationRequested();
                if (pinnedContent != null && pinnedContent != state.ContentHash || pinnedRealm != null && pinnedRealm != state.RealmId)
                    throw new InvalidDataException("The observed content version changed.");
                pinnedContent = state.ContentHash;
                pinnedRealm = state.RealmId;
                if (state.DraftId != null) pinnedDraft = state.DraftId;
                Current = state;
                return state;
            }
            finally
            {
                if (entered) reads.Release();
                linked.Dispose();
                lock (lifecycle) { if (--pending == 0 && disposed != 0) { reads.Dispose(); closing.Dispose(); } }
            }
        }

        public void Dispose()
        {
            lock (lifecycle)
            {
                if (disposed != 0) return;
                disposed = 1;
                closing.Cancel();
                api.Dispose();
                if (pending == 0) { reads.Dispose(); closing.Dispose(); }
            }
        }
    }
}
