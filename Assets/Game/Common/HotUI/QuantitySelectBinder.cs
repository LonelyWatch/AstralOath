using System;
using System.Globalization;
using AstralOath.Client.Core;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class QuantitySelectBinder
    {
        readonly QuantitySelect view;
        readonly ILocaleService locale;
        Action<int> changed;
        int minimum, maximum;
        bool interactable = true, closed, rendering;
        public int Value { get; private set; }

        public QuantitySelectBinder(QuantitySelect view, ILocaleService locale, BindingScope scope, Action<int> changed)
        {
            this.view = view ?? throw new ArgumentNullException(nameof(view));
            this.locale = locale ?? throw new ArgumentNullException(nameof(locale));
            this.changed = changed;
            scope.Token.ThrowIfCancellationRequested();
            void Hook(string key, Func<long> value)
            {
                var button = view.Get<GameButton>(key);
                UnityAction handler = () => { if (!closed && interactable && maximum > minimum) Select(value()); };
                button.onClick.AddListener(handler);
                scope.Add(() => { if (button) button.onClick.RemoveListener(handler); });
            }
            Hook("minimum", () => minimum);
            Hook("minus", () => (long)Value - 1);
            Hook("plus", () => (long)Value + 1);
            Hook("maximum", () => maximum);
            var slider = view.Get<Slider>("slider");
            slider.wholeNumbers = true;
            UnityAction<float> slide = value =>
            {
                if (rendering) return;
                if (!closed && interactable && maximum > minimum) Select((long)Math.Round(value));
                else if (!closed) Paint();
            };
            slider.onValueChanged.AddListener(slide);
            locale.TextChanged += Paint;
            scope.Add(() =>
            {
                closed = true;
                this.changed = null;
                if (slider) slider.onValueChanged.RemoveListener(slide);
                locale.TextChanged -= Paint;
            });
            SetRange(0, 0, 0);
        }

        // Rendering a new business range never emits an input event.
        public void SetRange(int minimum, int maximum, int value)
        {
            if (minimum < 0 || maximum < minimum) throw new ArgumentOutOfRangeException(nameof(maximum));
            this.minimum = minimum;
            this.maximum = maximum;
            Value = Math.Max(minimum, Math.Min(maximum, value));
            var slider = view.Get<Slider>("slider");
            rendering = true;
            try
            {
                slider.minValue = minimum;
                slider.maxValue = maximum;
                slider.SetValueWithoutNotify(Value);
            }
            finally { rendering = false; }
            Paint();
        }

        public void SetInteractable(bool value)
        {
            interactable = value;
            Paint();
        }

        void Select(long requested)
        {
            int next = (int)Math.Max(minimum, Math.Min(maximum, requested));
            if (next == Value) { Paint(); return; }
            Value = next;
            Paint();
            changed?.Invoke(Value);
        }

        void Paint()
        {
            if (closed || !view.Root) return;
            foreach (string key in new[] { "minimum", "minus", "plus", "maximum" })
            {
                view.Get<GameText>(key + "Label").text = locale.Resolve("common.quantity." + key);
                view.Get<GameButton>(key).interactable = interactable && maximum > minimum;
            }
            var slider = view.Get<Slider>("slider");
            slider.SetValueWithoutNotify(Value);
            slider.interactable = interactable && maximum > minimum;
            view.Get<GameText>("count").text = string.Format(CultureInfo.InvariantCulture,
                locale.Resolve("common.quantity.count"), Value, maximum);
        }
    }
}
