using System;
using System.Collections.Generic;
using System.Globalization;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Mail;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.FoundationDemo
{
    // 顶栏页内共享一个刷新点。时钟只改变显示，余额和下个周期必须由钱包回执确定。
    internal sealed class HeaderRecovery
    {
        private readonly MailSession wallet;
        private readonly Func<string, string> resolve;
        private readonly List<(GameText Label, string Item, RectTransform Fill)> bars = new();
        private BindingMap tip;
        private string held;
        private double next;
        private int shownSeconds = -1;
        private bool wasActive;
        private long shownAmount = -1;

        // wallet 为登录会话，resolve 为文案解析器，page 管理绘制回调及临时进度条。
        internal HeaderRecovery(MailSession wallet, Func<string, string> resolve, BindingScope page)
        {
            this.wallet = wallet;
            this.resolve = resolve;
            page.Add(() =>
            {
                Canvas.willRenderCanvases -= Tick;
                wallet.Changed -= Changed;
                foreach (var bar in bars)
                    if (bar.Fill) Object.Destroy(bar.Fill.gameObject);
                bars.Clear();
                tip = null;
            });
        }

        // label 是实际金额文字，item 为资源 ID。只创建无射线的细金线，长度随实际数字宽度变化。
        internal void Bind(GameText label, string item)
        {
            if (bars.Count == 0)
            {
                Canvas.willRenderCanvases += Tick;
                wallet.Changed += Changed;
            }
            var fill = Line(label.transform, "RecoveryFill", new Color32(250, 185, 84, 255));
            fill.anchorMin = fill.anchorMax = label.rectTransform.pivot;
            fill.pivot = new Vector2(0, .5f);
            var stem = Line(fill, "RecoveryStart", new Color32(234, 149, 62, 255));
            stem.anchorMin = stem.anchorMax = new Vector2(0, .5f);
            stem.pivot = new Vector2(1, .5f);
            stem.sizeDelta = new Vector2(9, 3);
            stem.anchoredPosition = new Vector2(1, 0);
            stem.localRotation = Quaternion.Euler(0, 0, 39);
            fill.gameObject.SetActive(false);
            bars.Add((label, item, fill));
            next = 0;
        }

        // parent 为挂点，name 为节点名，color 为金线颜色。返回带暗投影的线段变换。
        private static RectTransform Line(Transform parent, string name, Color color)
        {
            var line = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Shadow));
            line.transform.SetParent(parent, false);
            line.layer = parent.gameObject.layer;
            var image = line.GetComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            var shadow = line.GetComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, .75f);
            shadow.effectDistance = new Vector2(0, -2);
            return image.rectTransform;
        }

        // map 为复用物品弹板，item 为当前物品，description 为说明，height 为普通弹板高度。
        // 返回重新排版后的卡片高度，短说明优先复用空白，多行说明则向下扩展。
        internal float Prepare(BindingMap map, string item, string description, float height)
        {
            Hide();
            var time = wallet.Recovery(item);
            if (!time.Active && time.Seconds == 0) return height;
            tip = map;
            held = item;
            var body = map.Require<GameText>("tooltipBody");
            var box = (RectTransform)body.transform.parent;
            float bodyHeight = Mathf.Ceil(body.GetPreferredValues(description, box.rect.width, Mathf.Infinity).y) + 2;
            float shift = Mathf.Clamp(box.rect.height - bodyHeight, 0, 41);
            var owned = (RectTransform)map.Require<GameObject>("tooltipOwnedFrame").transform;
            owned.anchoredPosition += Vector2.up * shift;
            tip.Require<GameText>("recoveryText").transform.parent.gameObject.SetActive(true);
            PaintTime(time);
            return height + 41 - shift;
        }

        // 无参数。切换物品或松开长按时立即清空上一项的显示缓存。
        internal void Hide()
        {
            if (tip) tip.Require<GameText>("recoveryText").transform.parent.gameObject.SetActive(false);
            tip = null;
            held = null;
            shownSeconds = -1;
            shownAmount = -1;
        }

        private void Changed(MailSummary _) => next = 0;

        // 无参数。按未缩放时间最多每 250 毫秒检查一次，文字只在整秒变化时重排。
        private void Tick()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (next > now) return;
            next = now + .25;
            bool due = false;
            foreach (var bar in bars)
            {
                var label = bar.Label;
                if (!label || !label.isActiveAndEnabled || !bar.Fill) continue;
                var time = wallet.Recovery(bar.Item);
                var info = label.textInfo;
                bool visible = time.Active && time.Progress > 0 && info.characterCount > 0 && label.text != "—";
                if (bar.Fill.gameObject.activeSelf != visible) bar.Fill.gameObject.SetActive(visible);
                if (visible)
                {
                    var first = info.characterInfo[0];
                    var last = info.characterInfo[info.characterCount - 1];
                    bar.Fill.anchoredPosition = new Vector2(first.origin + 4, first.ascender + 10);
                    bar.Fill.sizeDelta = new Vector2(Mathf.Max(1, (last.xAdvance - first.origin - 4) * time.Progress), 3);
                }
                due |= time.Active && time.Seconds == 0;
            }
            if (tip && tip.gameObject.activeInHierarchy) PaintTime(wallet.Recovery(held));
            if (due) _ = wallet.RefreshDueAsync();
        }

        // time 为当前物品的补充时间。数字长短改变时保持秒表和文字作为整体居中。
        private void PaintTime(RecoveryTime time)
        {
            long amount = (held == "flags" ? wallet.Summary?.balances?.flags : wallet.Summary?.energy?.balance) ?? -1;
            if (amount != shownAmount && amount >= 0)
            {
                shownAmount = amount;
                tip.Require<GameText>("tooltipOwned").text = string.Format(resolve("commerce.ownedTooltip"),
                    amount.ToString("N0", CultureInfo.InvariantCulture));
            }
            if (time.Seconds == shownSeconds && time.Active == wasActive) return;
            shownSeconds = time.Seconds;
            wasActive = time.Active;
            var label = tip.Require<GameText>("recoveryText");
            label.transform.parent.gameObject.SetActive(time.Active || time.Seconds > 0);
            label.text = string.Format(resolve(time.Active ? "commerce.nextRefill" : "commerce.refill"),
                time.Seconds / 60, time.Seconds % 60);
            float width = Mathf.Min(386, label.GetPreferredValues(label.text, Mathf.Infinity, Mathf.Infinity).x);
            tip.Require<Image>("recoveryClock").rectTransform.anchoredPosition = new Vector2(-width * .5f - 4, 0);
        }
    }
}
