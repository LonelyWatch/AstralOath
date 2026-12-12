using System;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    // The launch owns one curtain until the staged scene and its models are ready.
    internal sealed class BattleEntryTransition : IDisposable
    {
        private readonly BattleOnlineGate gate;
        private readonly GameObject curtain;
        private readonly WindowFade fade;
        private readonly CancellationTokenSource lifetime;
        private bool disposed;

        internal BattleEntryTransition(BattleOnlineTransitionAssets assets, bool dungeon, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!dungeon)
            {
                gate = new BattleOnlineGate(assets);
                return;
            }
            lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            curtain = new GameObject("DungeonEntryFade", typeof(RectTransform), typeof(Canvas),
                typeof(GraphicRaycaster), typeof(CanvasGroup), typeof(Image));
            var canvas = curtain.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            curtain.GetComponent<Image>().color = Color.black;
            fade = new WindowFade(curtain.GetComponent<CanvasGroup>(), lifetime.Token);
        }

        // Match the existing navigation curtain, without adding a minimum loading hold.
        internal Task CloseAsync(CancellationToken token) => gate != null ? gate.CloseAsync(token) : FadeAsync(true, token);
        internal Task OpenAsync(CancellationToken token) => gate != null ? gate.OpenAsync(token) : FadeAsync(false, token);
        internal Task IgniteAsync(CancellationToken token) => gate != null ? gate.IgniteAsync(token) : Task.CompletedTask;
        internal void TickClosed() => gate?.TickClosed();

        private async Task FadeAsync(bool closing, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using var cancel = token.Register(lifetime.Cancel);
            bool finished = closing ? await fade.EnterAsync(.24f) : await fade.ExitAsync(.20f);
            token.ThrowIfCancellationRequested();
            lifetime.Token.ThrowIfCancellationRequested();
            if (!finished) throw new InvalidOperationException("The dungeon entry curtain lost its owner.");
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            gate?.Dispose();
            if (curtain)
            {
                lifetime.Cancel();
                curtain.SetActive(false);
                UnityEngine.Object.Destroy(curtain);
            }
            lifetime?.Dispose();
        }
    }
}
