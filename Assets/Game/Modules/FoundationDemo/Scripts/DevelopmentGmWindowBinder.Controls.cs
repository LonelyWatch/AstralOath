using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class DevelopmentGmWindowBinder
    {
        readonly List<OptionDropdownBinder> choices = new List<OptionDropdownBinder>();
        readonly Dictionary<string, NumberStepperBinder> numbers = new Dictionary<string, NumberStepperBinder>();

        void BindGmControls(BindingScope scope)
        {
            choices.Clear(); numbers.Clear();
            foreach (string key in new[] { "amount", "forgeEnhance", "forgeCount", "forgeRolls0", "forgeRolls1", "forgeRolls2", "forgeRolls3",
                "forgeValue0", "forgeValue1", "forgeValue2", "forgeValue3", "mailExpiry", "mailQuantity" })
            {
                var map = view.Control(key);
                numbers.Add(key, new NumberStepperBinder(new NumberStepper(map), view.Field(key), scope));
            }
            scope.Add(() => { choices.Clear(); numbers.Clear(); });
        }

        void Choice(BindingScope scope, string key, Func<string[]> options, Func<string, string> caption,
            Func<string> current, Action<string> select)
        {
            var dropdown = new OptionDropdownBinder(new OptionDropdown(view.Control(key)), view.Button(key),
                (RectTransform)view.Panel.transform, scope, options, caption, current, value =>
                {
                    CloseChoices(); select(value);
                });
            choices.Add(dropdown);
        }
        void CloseChoices() { foreach (var choice in choices) choice.Close(); }
        void Range(string key, int min, int max, int step = 1)
        {
            if (numbers.TryGetValue(key, out var control)) control.SetRange(min, Math.Max(min, max), step);
        }
        void RefreshNumbers() { foreach (var control in numbers.Values) control.Refresh(); }
        void AmountRange()
        {
            bool stage = kind == "set" && selected == TowerKey;
            Range("amount", kind == "set" && !stage ? 0 : 1, stage ? snapshot?.towerMaxStage ?? 1 : kind == "set" ? 1_000_000_000 : 10);
            view.Amount.interactable = selected != null && pending == null;
            RefreshNumbers();
        }
    }
}
