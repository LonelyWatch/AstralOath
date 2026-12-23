using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        private readonly Dictionary<string, double> bannerDeadlines = new Dictionary<string, double>(StringComparer.Ordinal);
        private SummonState timedSnapshot;
        private double nextScheduleUpdate = double.PositiveInfinity;
        private double nextBoundary = double.PositiveInfinity;
        private bool refreshingSchedule;
        private int drawGeneration;
        private string infoBannerId;
        private int scheduleFrame = -1;

        private void WatchBannerSchedule(BindingScope scope)
        {
            Canvas.preWillRenderCanvases += CheckSchedule;
            scope.Add(() => Canvas.preWillRenderCanvases -= CheckSchedule);
        }

        private void CheckSchedule()
        {
            // Portrait/cut-in Camera.Render can synchronously re-enter this Canvas callback.
            if (painting || scheduleFrame == Time.frameCount) return;
            scheduleFrame = Time.frameCount;
            var now = Time.realtimeSinceStartupAsDouble;
            if (now >= nextScheduleUpdate && RefreshBannerSchedule()) RenderMain();
            if (busy || screen.Token.IsCancellationRequested) return;
            if (now >= nextBoundary && !refreshingSchedule && api.Pending == null) _ = RefreshOffersAsync(state);
            if (PreviewPaused || moonChoices != null || DisplayFeatures(Banner).Length <= 1) return;
            if (featuredSkill?.ReadyForNext == true ||
                featuredSkillScope == null && now >= nextPoster)
            {
                RunClick(_ => SwitchBanner(Banner, rotationIndex + 1, fade: featuredSkill != null), false);
            }
        }

        private async System.Threading.Tasks.Task RefreshOffersAsync(SummonState before)
        {
            refreshingSchedule = true;
            int generation = drawGeneration;
            var token = screen.Token;
            try
            {
                var fresh = await api.GetAsync(token);
                if (token.IsCancellationRequested || busy || generation != drawGeneration || !ReferenceEquals(state, before)) return;
                state = fresh;
                RenderMain();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested)
                    Debug.LogWarning("Banner schedule refresh failed: " + error.GetType().Name);
            }
            finally
            {
                if (ReferenceEquals(state, before)) nextBoundary = Time.realtimeSinceStartupAsDouble + 5d;
                refreshingSchedule = false;
            }
        }

        private bool RefreshBannerSchedule()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (!ReferenceEquals(timedSnapshot, state))
            {
                timedSnapshot = state;
                bannerDeadlines.Clear();
                nextBoundary = double.PositiveInfinity;
                if (state?.banners != null && ParseServerDate(state.serverTimeUtc, out var serverTime))
                {
                    foreach (string instant in new[] { state.nextBannerChangeUtc, state.freeResetUtc })
                        if (ParseServerDate(instant, out var boundary) && boundary > serverTime)
                            nextBoundary = Math.Min(nextBoundary, now + (boundary - serverTime).TotalSeconds);
                    foreach (var item in state.banners)
                        if (ParseServerDate(item.endUtc, out var end))
                            bannerDeadlines[item.id] = now + (end - serverTime).TotalSeconds;
                }
            }

            var changed = false;
            if (bannerDeadlines.Count != 0 && bannerDeadlines.Values.Min() <= now)
            {
                state.banners = state.banners.Where(item =>
                    !bannerDeadlines.TryGetValue(item.id, out var end) || end > now).ToArray();
                foreach (var expired in bannerDeadlines.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToArray())
                    bannerDeadlines.Remove(expired);
                if (Banner == null)
                    bannerId = state.banners.FirstOrDefault()?.id ?? Covenant;
                changed = true;
            }

            nextScheduleUpdate = bannerDeadlines.Count == 0 ? double.PositiveInfinity : bannerDeadlines.Values.Min();
            bool timed = bannerDeadlines.TryGetValue(bannerId, out var deadline);
            view.Panel("eventTimerRow").SetActive(timed);
            if (timed)
            {
                var left = TimeSpan.FromSeconds(deadline - now);
                string caption = left.TotalDays >= 1 ? F("countdown.days_full", left.Days, left.Hours, left.Minutes)
                    : left.TotalHours >= 1 ? F("countdown.hours", left.Hours, left.Minutes)
                    : left.Minutes > 0 ? F("countdown.minutes", left.Minutes) : L("countdown.last_minute");
                view.Text("eventCountdown").text = caption;
                // Update just after the displayed minute changes; expiry uses its exact deadline.
                nextScheduleUpdate = Math.Min(nextScheduleUpdate, now + left.TotalSeconds % 60d + .01d);
            }
            return changed;
        }

        private void HideUnavailableBannerActions()
        {
            bool Available(string id) => state?.banners?.Any(item => item.id == id) == true;
            if (moonChoices != null && !ChoosingCurrentOffer()) DismissMoonChoices();
            if (openOverlay && openOverlay == view.Panel("infoPanel") && infoBannerId != bannerId)
                ShowPanel(null);
            if (quote != null && (!Available(quote.bannerId) || Banner?.revision != quote.revision))
            {
                quote = null;
                _ = ReturnFromConfirmation();
            }
            if (lastReceipt != null && !Available(lastReceipt.bannerId))
            {
                var repeat = view.Button("resultAgain");
                repeat.interactable = false;
                repeat.gameObject.SetActive(false);
                view.Panel("resultHint").SetActive(false);
            }
        }

        private static bool ParseServerDate(string input, out DateTimeOffset result) =>
            DateTimeOffset.TryParse(input, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out result);
    }
}
