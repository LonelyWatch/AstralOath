using System;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Home
{
    internal static class HoldTooltipBinding
    {
        public static GameLongPress Bind(GameObject source, BindingScope scope, Action show, Action hide = null)
        {
            scope.Token.ThrowIfCancellationRequested();
            if (!source.TryGetComponent<GameLongPress>(out var gesture))
                gesture = source.AddComponent<GameLongPress>();
            gesture.Cancel();
            gesture.Held = show;
            if (hide != null) gesture.HoldEnded += hide;
            scope.Add(() =>
            {
                if (!gesture) return;
                if (gesture.Held == show)
                {
                    gesture.Cancel();
                    gesture.Held = null;
                }
                if (hide != null) gesture.HoldEnded -= hide;
            });
            return gesture;
        }
    }
}
