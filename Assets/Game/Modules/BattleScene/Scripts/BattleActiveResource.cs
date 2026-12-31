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

        // actor 为 BattleUnitSnapshot，仅提供资源类型与上限。presentedAmount 为 int 当前表现数值。返回 void，显隐由当前表现生命控制。
        internal void Bind(BattleUnitSnapshot actor, int presentedAmount)
        {
            if (disposed) return;
            if (actor?.Resource == null || actor.Resource.Maximum <= 0)
            {
                Hide();
                return;
            }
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
            SetAmount(presentedAmount);
        }

        // alive 为 bool，指当前画面角色是否存活。返回 void，死亡时隐藏个人资源，复活时恢复。
        internal void SetAlive(bool alive)
        {
            if (disposed) return;
            bool visible = alive && maximum > 0;
            if (root.activeSelf != visible) root.SetActive(visible);
        }

        // value 为 int 当前头像所绑定角色已显示的资源值。返回 void，同步数值和进度条。
        internal void SetAmount(int value)
        {
            if (disposed || maximum <= 0) return;
            int amount = Math.Max(0, Math.Min(value, maximum));
            fill.fillAmount = maximum > 0 ? amount / (float)maximum : 0;
            number.text = amount.ToString(CultureInfo.InvariantCulture) + "/" + maximum.ToString(CultureInfo.InvariantCulture);
        }

        // 无参数，返回 void。取消资源条显示并清空此前角色的数据。
        internal void Hide()
        {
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
