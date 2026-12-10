using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Arena
{
    // Transport/lifetime adapter for ArenaDraft's original presenters. No page,
    // card rendering, native animation, clock implementation or command API here.
    internal sealed class SpectatorBinder : IDisposable
    {
        readonly ArenaDraft view;
        readonly ArenaDraftBinder display;
        readonly ILocaleService locale;
        readonly Func<Task> returnToRoom;
        readonly Func<SpectatorSession, BattleOnlinePlayers, CancellationToken, Task> launch;
        SpectatorSession session;
        CancellationTokenSource closing;
        CancellationToken ownerToken;
        bool disposed, transferred, returning;
        internal SpectatorBinder(ArenaDraft view, ArenaDraftBinder display, ILocaleService locale,
            SpectatorSession session, Func<Task> returnToRoom,
            Func<SpectatorSession, BattleOnlinePlayers, CancellationToken, Task> launch)
        {
            this.view = view; this.display = display; this.locale = locale;
            this.session = session; this.returnToRoom = returnToRoom; this.launch = launch;
        }
        internal Task OpenAsync(BindingScope owner)
        {
            ownerToken = owner.Token;
            closing = CancellationTokenSource.CreateLinkedTokenSource(ownerToken);
            display.OpenObservation(owner);
            var exit = view.Button("watchExit"); exit.gameObject.SetActive(true);
            exit.Bind(owner, ignored => ReturnAsync(closing.Token));
            display.Observe(session.Current ?? throw new InvalidOperationException("Public observer state is required."));
            _ = PollAsync(closing.Token);
            return Task.CompletedTask;
        }
        async Task PollAsync(CancellationToken token)
        {
            try
            {
                while (!returning && !token.IsCancellationRequested)
                {
                    var state = session.Current;
                    if (state.Phase == "waiting" || state.Phase == "cancelled") { await ReturnAsync(token); return; }
                    if (state.Phase == "battle")
                    {
                        if (returning) return;
                        token.ThrowIfCancellationRequested();
                        using var art = await display.ObserverPlayersAsync(state);
                        token.ThrowIfCancellationRequested();
                        display.BeginObservedBattle();
                        await launch(session, art, token);
                        token.ThrowIfCancellationRequested();
                        transferred = true; session = null;
                        return;
                    }
                    await Task.Delay(650, token);
                    try
                    {
                        var next = await session.ReadAsync(0, token);
                        token.ThrowIfCancellationRequested();
                        if (returning) return;
                        display.Observe(next); view.Label("status").text = "";
                    }
                    catch (IOException) when (!token.IsCancellationRequested)
                    {
                        view.Label("status").text = locale.Resolve("arena.spectate.reconnecting");
                        await Task.Delay(900, token);
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (SpectatorSeatException) { await ReturnAsync(token); }
            catch (InvalidDataException) { await ReturnAsync(token); }
            catch (Exception error) { if (!token.IsCancellationRequested) { Debug.LogException(error); await ReturnAsync(token); } }
        }
        async Task ReturnAsync(CancellationToken token)
        {
            if (returning || token.IsCancellationRequested) return;
            returning = true;
            // End this read/handoff owner immediately. The destination callback
            // has its own navigation token, so its room read may still complete.
            closing.Cancel();
            try { await returnToRoom(); }
            catch (OperationCanceledException) when (ownerToken.IsCancellationRequested) { }
            catch (Exception error) { if (!ownerToken.IsCancellationRequested) Debug.LogException(error); }
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            closing?.Cancel(); closing?.Dispose();
            display.Dispose();
            if (!transferred) session?.Dispose(); session = null;
        }
    }
}
