using System;
using System.Globalization;
using System.IO;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class RookieCalendarBinder
    {
        public void Open(RookieCalendar view, RookieState state, RookieRewardArt art, ILocaleService locale,
            BindingScope scope, Action close, int highlight)
        {
            state.Validate();
            const float claimedOpacity = .50f;
            var map = view.Map;
            var tooltip = map.Require<BindingMap>("itemTooltip");
            var panels = new UIPanelBase.Panels(scope.Token);
            var avatar = map.Require<BindingMap>("penguin");
            BindingMap tipFace = null;
            var effect = map.Require<MerurinClaimEffect>("claimEffect");
            scope.Add(effect.Stop);
            RookieReward blocked = null;
            foreach (var reward in state.rewards)
            {
                var cell = map.Require<BindingMap>("day" + reward.day);
                Inspect(cell, reward);
                if (!reward.claimed && reward.day <= state.loginDays && reward.requiredRank > state.rank &&
                    (blocked == null || blocked.day > reward.day)) blocked = reward;
                cell.Require<GameText>("day").text = string.Format(locale.Resolve("attendance.day"), reward.day);
                cell.Require<GameText>("rank").text = reward.requiredRank.ToString(CultureInfo.InvariantCulture);
                cell.Require<CanvasGroup>("content").alpha = reward.claimed && reward.day != highlight ? claimedOpacity : 1;
                cell.Require<GameObject>("stamp").SetActive(reward.claimed);
            }
            var warning = map.Require<RectTransform>("rankWarning");
            warning.gameObject.SetActive(blocked != null);
            if (blocked != null)
            {
                var day = (RectTransform)map.Require<BindingMap>("day" + blocked.day).transform;
                warning.anchoredPosition = day.anchoredPosition + Vector2.up * 99;
            }
            for (int i = 0; i < state.streakRewards.Length; i++)
            {
                var cell = map.Require<BindingMap>("bonus" + (i + 1));
                var reward = state.streakRewards[i];
                Inspect(cell, reward);
                // Keep inspection active even when the server has already delivered the bonus.
                bool pending = !reward.claimed && state.consecutiveDays >= 2 && state.rank >= reward.requiredRank;
                cell.Require<CanvasGroup>("content").alpha = pending ? 1 : .095f;
            }

            var confirm = map.Require<GameButton>("confirm");
            void Confirm() => close();
            confirm.onClick.AddListener(Confirm);
            scope.Add(() => confirm.onClick.RemoveListener(Confirm));
            Canvas.willRenderCanvases += view.Fit;
            scope.Add(() => Canvas.willRenderCanvases -= view.Fit);
            view.Show();
            view.Fit();
            if (highlight > 0)
            {
                var cell = map.Require<BindingMap>("day" + highlight);
                // Later days remain above the flash in the calendar's draw order.
                effect.transform.SetSiblingIndex(cell.transform.GetSiblingIndex() + 1);
                var stamp = cell.Require<GameObject>("stamp");
                // Fit the bright outline around the whole day, including its date label.
                effect.Play(cell.Require<Image>("icon").rectTransform, 156f, stamp);
                float showAt = -1;
                Canvas.preWillRenderCanvases += ShowDelivery;
                scope.Add(() => Canvas.preWillRenderCanvases -= ShowDelivery);

                void ShowDelivery()
                {
                    if (!stamp || !stamp.activeSelf || scope.Token.IsCancellationRequested) return;
                    if (showAt < 0)
                    {
                        cell.Require<CanvasGroup>("content").alpha = claimedOpacity;
                        showAt = Time.unscaledTime + .35f;
                    }
                    if (Time.unscaledTime < showAt) return;
                    Canvas.preWillRenderCanvases -= ShowDelivery;
                    var notice = GameToast.ForInstance(map.Require<GameObject>("sent"));
                    new GameToastBinder(notice).Show(locale.Resolve("rookie.sent"), scope);
                }

                ScopedUiAudio.For(scope).Play(map.Require<AudioSource>("audio"), art.cues[(highlight - 1) % art.cues.Length]);
            }

            void Inspect(BindingMap cell, RookieReward reward)
            {
                var sprite = art.Icon(reward.icon);
                if (!sprite) throw new InvalidDataException("Unknown rookie reward icon: " + reward.icon);
                var icon = cell.Require<Image>("icon");
                var frame = cell.Require<Image>("background");
                var button = cell.Require<GameButton>("inspect");
                icon.sprite = sprite;
                frame.sprite = art.Background(reward);
                frame.enabled = frame.sprite != null;
                icon.enabled = frame.enabled;
                if (!frame.enabled)
                {
                    var face = UnityEngine.Object.Instantiate(avatar, frame.transform, false);
                    face.Require<Image>("portrait").sprite = sprite;
                    face.gameObject.SetActive(true);
                }
                cell.Require<GameText>("quantity").text = reward.quantity == 1 ? "" :
                    reward.quantity.ToString("N0", CultureInfo.InvariantCulture);
                HoldTooltipBinding.Bind(button.gameObject, scope, () =>
                {
                    _ = panels.SetVisibleAsync(tooltip.gameObject, true);
                    var artIcon = tooltip.Require<Image>("tooltipIcon");
                    artIcon.sprite = sprite;
                    artIcon.enabled = frame.enabled;
                    if (!frame.enabled)
                    {
                        if (!tipFace) tipFace = UnityEngine.Object.Instantiate(avatar, artIcon.transform, false);
                        tipFace.Require<Image>("portrait").sprite = sprite;
                    }
                    if (tipFace) tipFace.gameObject.SetActive(!frame.enabled);
                    var bg = tooltip.Require<Image>("tooltipItemBackground");
                    bg.sprite = frame.sprite;
                    bg.enabled = frame.enabled;
                    ItemTooltipBinder.Show(tooltip, icon.rectTransform, reward.kindLabel, reward.name, reward.description,
                        365f, GameText.Format(locale, "bag.growth.owned", reward.owned), preferRight: true);
                    view.AnchorDetail(tooltip.Require<RectTransform>("tooltipPanel"), icon.rectTransform, reward.day % 7 == 0);
                }, () => _ = panels.SetVisibleAsync(tooltip.gameObject, false));
            }
        }
    }
}
