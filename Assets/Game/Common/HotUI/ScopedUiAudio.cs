using System;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;

namespace AstralOath.Client.Common
{
    public static class ScopedUiAudio
    {
        public static UiAudioPlayback.OneShots For(BindingScope scope) => For(scope, AudioBus.UI);

        public static UiAudioPlayback.OneShots For(BindingScope scope, AudioBus bus)
        {
            if (scope == null) throw new ArgumentNullException(nameof(scope));
            scope.Token.ThrowIfCancellationRequested();
            var playing = new UiAudioPlayback.OneShots(bus);
            scope.Add(playing.FadeOut);
            _ = FadeWhenCancelled(playing, scope.Token);
            return playing;
        }

        // Call on Unity's main thread. This await captures its context, so a
        // network/parent cancellation never manipulates AudioSource on a worker.
        static async Task FadeWhenCancelled(UiAudioPlayback.OneShots playing, CancellationToken token)
        {
            try { await Task.Delay(Timeout.Infinite, token); }
            catch (OperationCanceledException) { playing.FadeOut(); }
        }
    }
}
