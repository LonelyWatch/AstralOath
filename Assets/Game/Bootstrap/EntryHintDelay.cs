using System;
using UnityEngine;
using AstralOath.Client.Common;
using AstralOath.Client.Core;

namespace AstralOath.Client.Bootstrap
{
    // Stable startup cannot reference the hot UI assembly. Its hint follows the same 350 ms policy.
    internal sealed class EntryHintDelay : MonoBehaviour
    {
        private GameText target;
        private string message;
        private double due;

        internal static Action BindLoading(GameText text, ILocaleService locale, BindingScope scope, string key)
        {
            scope.Token.ThrowIfCancellationRequested();
            var hint = text.gameObject.AddComponent<EntryHintDelay>();
            hint.Initialize(text, locale.Resolve(key));
            void Stop()
            {
                if (!hint) return;
                hint.enabled = false;
                Destroy(hint);
            }
            scope.Add(Stop);
            return Stop;
        }

        internal void Initialize(GameText text, string value)
        {
            target = text;
            message = value;
            due = Time.realtimeSinceStartupAsDouble + .350d;
            target.text = "";
        }

        private void Update()
        {
            if (!target || Time.realtimeSinceStartupAsDouble < due) return;
            target.text = message;
            target = null;
            message = null;
            enabled = false;
        }

        private void OnDisable() { target = null; message = null; }
    }
}
