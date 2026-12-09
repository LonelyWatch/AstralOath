using System;
using System.Globalization;
using System.Threading;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace AstralOath.Client.Common
{
    public sealed class NumberStepperBinder
    {
        readonly NumberStepper view;
        readonly TMP_InputField input;
        readonly CancellationToken token;
        int minimum, maximum = int.MaxValue, step = 1;
        bool closed;

        public NumberStepperBinder(NumberStepper view, TMP_InputField input, BindingScope scope)
        {
            this.view = view ?? throw new ArgumentNullException(nameof(view));
            this.input = input ? input : throw new ArgumentNullException(nameof(input));
            token = scope.Token;
            void Hook(GameButton button, int direction)
            {
                UnityAction action = () =>
                {
                    if (closed || token.IsCancellationRequested || !input.IsActive() || !input.IsInteractable()) return;
                    long value = Normalize(long.TryParse(input.text, out long n) ? n : minimum);
                    Commit(value + (long)direction * step);
                };
                button.onClick.AddListener(action);
                scope.Add(() => { if (button) button.onClick.RemoveListener(action); });
            }
            Hook(view.Decrease, -1); Hook(view.Increase, 1);
            UnityAction<string> edited = _ => Refresh();
            UnityAction<string> ended = _ =>
            {
                if (!closed && !token.IsCancellationRequested && input.IsInteractable()) Commit(long.TryParse(input.text, out long n) ? n : minimum);
            };
            input.onValueChanged.AddListener(edited); input.onEndEdit.AddListener(ended);
            var margin = input.textComponent ? input.textComponent.margin : Vector4.zero;
            if (input.textComponent) input.textComponent.margin = new Vector4(28, margin.y, 28, margin.w);
            scope.Add(() =>
            {
                closed = true;
                if (!input) return;
                input.onValueChanged.RemoveListener(edited); input.onEndEdit.RemoveListener(ended);
                if (input.textComponent) input.textComponent.margin = margin;
            });
        }

        public void SetRange(int minimum, int maximum, int step = 1)
        {
            if (closed || token.IsCancellationRequested) return;
            if (maximum < minimum || step < 1) throw new ArgumentOutOfRangeException(nameof(maximum));
            bool rangeChanged = this.minimum != minimum || this.maximum != maximum || this.step != step;
            this.minimum = minimum; this.maximum = maximum; this.step = step;
            // Range changes do not turn a partially typed value into a new recipe.
            if (rangeChanged && !input.isFocused && long.TryParse(input.text, out long value))
                input.SetTextWithoutNotify(Normalize(value).ToString(CultureInfo.InvariantCulture));
            Refresh();
        }

        long Normalize(long value) => minimum + (Math.Max(minimum, Math.Min(maximum, value)) - minimum) / step * step;
        void Commit(long requested)
        {
            string value = Normalize(requested).ToString(CultureInfo.InvariantCulture);
            if (input.text != value) input.text = value;
            Refresh();
        }
        public void Refresh()
        {
            if (closed || token.IsCancellationRequested || !input) return;
            bool editing = input.IsInteractable();
            long value = Normalize(long.TryParse(input.text, out long n) ? n : minimum);
            view.Decrease.interactable = editing && Normalize(value - step) < value;
            view.Increase.interactable = editing && Normalize(value + step) > value;
        }
    }
}
