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
            fade = WindowFade.ForCurtain(curtain.GetComponent<CanvasGroup>(), lifetime.Token);
        }

        private Task dimming;
        // This overlay can live in the home scene. It must render through both
        // sides of the handoff, including the reveal over the battle cameras.
        internal Canvas Curtain => curtain ? curtain.GetComponent<Canvas>() : null;
        // The formation stays visible while the start request is outstanding.
        internal Task DimAsync() => dimming ??= DimFormationAsync(lifetime.Token);

        private async Task DimFormationAsync(CancellationToken token)
        {
            bool finished = await fade.EnterAsync(.14f, AnimationCurve.Linear(0, 0, 1, .6f));
            token.ThrowIfCancellationRequested();
            if (!finished) throw new InvalidOperationException("The invitation curtain lost its owner.");
        }

        internal Task CloseAsync(CancellationToken token) => gate != null ? gate.CloseAsync(token) : FadeAsync(true, token);
        internal Task OpenAsync(CancellationToken token) => gate != null ? gate.OpenAsync(token) : FadeAsync(false, token);
        internal Task IgniteAsync(CancellationToken token) => gate != null ? gate.IgniteAsync(token) : Task.CompletedTask;
        // 无参数，返回 void。黑幕淡出或竞技场开门后，进场特效不再拦截顶栏操作。
        internal void ReleaseInput()
        {
            if (curtain) curtain.GetComponent<Image>().raycastTarget = false;
            else gate?.ReleaseInput();
        }
        internal void TickClosed() => gate?.TickClosed();

        private async Task FadeAsync(bool closing, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using var cancel = token.Register(lifetime.Cancel);
            if (closing && dimming != null) await dimming;
            // Reference 10:20.17–10:20.73 at 60 Hz. No artificial hold once install finishes.
            bool finished = closing ? await fade.EnterAsync(dimming == null ? .24f : .10f) : await fade.ExitAsync(.05f);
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
                if (Application.isPlaying) UnityEngine.Object.Destroy(curtain);
                else UnityEngine.Object.DestroyImmediate(curtain);
            }
            lifetime?.Dispose();
        }
    }
}
