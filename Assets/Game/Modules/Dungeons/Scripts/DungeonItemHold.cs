using System;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Dungeons
{
    internal static class DungeonItemHold
    {
        internal static void Bind(BindingMap row, DungeonItemDto item, DungeonUiServices services, BindingScope owner, Func<bool> canInspect = null)
        {
            var button = row.Require<GameButton>("button");
            button.interactable = services.InspectItem != null;
            if (!button.interactable) return;
            BindingScope active = null;
            void Close()
            {
                var previous = active;
                active = null;
                previous?.Dispose();
            }
            async void Show()
            {
                if (canInspect != null && !canInspect()) return;
                Close();
                var held = active = new BindingScope(owner.Token);
                try { await services.InspectItem(item, (RectTransform)row.transform, held); }
                catch (OperationCanceledException) when (held.Token.IsCancellationRequested) { }
                catch (Exception error)
                {
                    if (ReferenceEquals(active, held)) Close();
                    Debug.LogException(error, button);
                }
            }
            HoldTooltipBinding.Bind(button.gameObject, owner, Show, Close);
            owner.Add(Close);
        }
    }
}
