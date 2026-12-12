using System;
using System.Globalization;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    // Ordinary C# lifetime adapter: the consumer supplies its already-presented amount, never a rule clock.
    internal sealed class BattleActiveResource : IDisposable
    {
        readonly GameObject root;
        readonly Image fill;
        readonly BattleActiveResBar marks;
        readonly GameText number;
        readonly Sprite focus, spirit;
        string owner;
        int maximum;
        BattleResourceKind kind;
        bool disposed;

        internal BattleActiveResource(BindingMap hud, BattleUnitPresentationProfile art)
        {
            if (!hud || !art) throw new ArgumentNullException();
            root = hud.Require<GameObject>("activeResource");
            fill = hud.Require<Image>("activeResourceFill");
            marks = hud.Require<BattleActiveResBar>("activeResourceMarks");
            number = hud.Require<GameText>("activeResourceCount");
            focus = art.FocusFill;
            spirit = art.FightingSpiritFill;
            if (!focus || !spirit || !marks.sprite || !marks.DividerMode ||
                !fill.transform.IsChildOf(root.transform) || !marks.transform.IsChildOf(root.transform))
                throw new InvalidOperationException("An authored original active-resource surface is required.");
            Hide();
        }

        internal void Show(BattleUnitSnapshot actor, int presentedAmount)
        {
            if (disposed) return;
            if (actor?.Resource == null || actor.Resource.Maximum <= 0 || !actor.IsAlive)
            {
                Hide();
                return;
            }
            owner = actor.InstanceId;
            maximum = actor.Resource.Maximum; kind = actor.Resource.Kind;
            fill.sprite = kind switch
            {
                BattleResourceKind.Focus => focus,
                BattleResourceKind.FightingSpirit => spirit,
                _ => throw new InvalidOperationException("Unsupported personal resource kind.")
            };
            // The number uses the source CP/BP highlight palette with the existing HP numeral material.
            number.color = kind == BattleResourceKind.Focus ? new Color32(255, 240, 0, 255) : new Color32(255, 124, 99, 255);
            marks.SectionCount = kind == BattleResourceKind.Focus ? maximum : 1;
            marks.gameObject.SetActive(kind == BattleResourceKind.Focus && maximum > 1);
            Paint(presentedAmount);
            root.SetActive(true);
        }

        internal void SetAmount(string actorId, int presentedAmount)
        {
            if (disposed || owner == null || actorId != owner) return;
            Paint(presentedAmount);
        }

        void Paint(int value)
        {
            int amount = Math.Max(0, Math.Min(value, maximum));
            fill.fillAmount = maximum > 0 ? amount / (float)maximum : 0;
            number.text = amount.ToString(CultureInfo.InvariantCulture) + "/" + maximum.ToString(CultureInfo.InvariantCulture);
        }

        internal void Hide()
        {
            owner = null;
            maximum = 0;
            if (fill) { fill.fillAmount = 0; fill.sprite = null; }
            if (marks) { marks.SectionCount = 1; marks.gameObject.SetActive(false); }
            if (number) number.text = string.Empty;
            if (root) root.SetActive(false);
        }

        public void Dispose()
        {
            if (disposed) return;
            Hide();
            disposed = true;
        }
    }
}
