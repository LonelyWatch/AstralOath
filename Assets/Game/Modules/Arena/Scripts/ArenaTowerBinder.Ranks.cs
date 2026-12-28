using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    public sealed partial class ArenaTowerBinder
    {
        private const string RankWindow = "arena/tower/ranks";
        private static readonly string[] Divisions = { "", "I", "II", "III", "IV", "V", "VI" };
        private NotificationBadgeBinder rankDot;
        private Action updateRankRows;
        private bool claimingRank;
        public Func<string, int, CancellationToken, Task<TowerPageDto>> ClaimRank { private get; set; }
        public Action<Sprite, int, CancellationToken> RankGranted { private get; set; }

        private string RankLabel(string id, int division) =>
            locale.Resolve("tower.rank." + id) + Divisions.ElementAtOrDefault(division);

        private bool CanClaim(TowerRankDto rank) =>
            rank.skystones > 0 && !rank.claimed && pageData.score >= rank.requiredScore;

        private void BindRanks(BindingScope owner)
        {
            view.Ranks.gameObject.SetActive(false);
            rankDot = new NotificationBadgeBinder(view.RankDot);
            rankDot.Set(false);
            view.RankProgress.fillAmount = 0;
            foreach (var button in new[] {view.Button("rankOpen"),view.Button("rankInspect")})
            {
                button.KeepBrightnessOnPress = true;
                button.interactable = false;
                button.Bind(owner, _ =>
                {
                    if (pageData?.ranks?.Length > 0) windows.ShowOverlay(RankWindow, ShowDivisions);
                    return Task.CompletedTask;
                }, () => pageData?.ranks?.Length > 0);
            }
            owner.Add(() => { rankDot = null; claimingRank = false; });
        }

        // 刷新段位入口和当前小段进度。参数 next（TowerRankDto）为下一门槛，最高段位传 null。返回 void，只更新视图。
        private void RenderRanks(TowerRankDto next)
        {
            var ranks = pageData.ranks;
            view.Button("rankOpen").interactable = view.Button("rankInspect").interactable = ranks?.Length > 0;
            rankDot.Set(ranks?.Any(CanClaim) == true);
            var current = ranks?.LastOrDefault(r => r.requiredScore <= pageData.score);
            view.RankProgress.fillAmount = current == null ? 0f : next == null ? 1f :
                (float)(pageData.score - current.requiredScore) / (next.requiredScore - current.requiredScore);
            updateRankRows?.Invoke();
        }

        // 展示段位奖励与领取状态。BindingScope owner 管理本次列表及行绑定，返回 void。
        private void ShowDivisions(BindingScope owner)
        {
            var panel = view.Ranks;
            var scroll = panel.Require<ScrollRect>("scroll");
            var group = panel.Require<GameObject>("group");
            var row = panel.Require<GameObject>("row");
            // Use the formation's shipped static digit atlas for the whole quantity,
            // including the thousands separator, with a shadow from that same atlas.
            var digits = view.Overlay.Require<GameText>("teamSize").font;
            var shadows = new SoftTextShadow(owner);
            void Amount(BindingMap entry, string key, int quantity)
            {
                var label = entry.Require<GameText>(key);
                label.fontSize *= .86f;
                label.font = digits;
                label.fontSharedMaterial = digits.material;
                shadows.Bind(label);
                label.text = ScoreText(quantity);
            }
            var score = panel.Require<GameText>("score");
            panel.gameObject.SetActive(true);
            owner.Add(() => { updateRankRows = null; if (panel) panel.gameObject.SetActive(false); });
            panel.Require<GameText>("title").text = locale.Resolve("tower.info");
            panel.Require<GameText>("heading").text = locale.Resolve("tower.divisions");
            panel.Require<GameText>("close").text = locale.Resolve("home.growth.close");
            var close = panel.Require<GameButton>("dismiss");
            close.KeepBrightnessOnPress = true;
            close.BindBack(owner, () => { windows.CloseOverlay(RankWindow); return Task.CompletedTask; });

            // Rows are kept in server order for updates, placed in descending groups like the recording.
            var entries = new List<(int index, BindingMap map)>();
            var ranks = pageData.ranks;
            float top = 20, focus = 0;
            float pitch = ((RectTransform)row.transform).sizeDelta.y;
            for (int last = ranks.Length - 1; last >= 0;)
            {
                int first = last;
                while (first > 0 && ranks[first-1].rankId == ranks[last].rankId) first--;
                var id = ranks[last].rankId;
                var heading = Place(group,top);
                heading.Require<Image>("emblem").sprite = view.RankArt(id);
                heading.Require<GameText>("name").text = RankLabel(id,0);
                heading.Require<GameText>("division").text = locale.Resolve("tower.division");
                heading.Require<GameText>("rewards").text = locale.Resolve("tower.promotion");
                heading.Require<GameText>("weekly").text = locale.Resolve("tower.weekly");
                heading.Require<GameText>("band").text = first == 0 && last+1 < ranks.Length
                    ? Format("tower.entry_band",ScoreText(ranks[last+1].requiredScore))
                    : Format("tower.threshold",ScoreText(ranks[first].requiredScore));
                if (id == pageData.rankId) focus = top - 22;
                top += 54;
                for (int i = last; i >= first; i--)
                {
                    int index = i;
                    var entry = Place(row,top);
                    entries.Add((index,entry));
                    var rank = ranks[index];
                    entry.Require<GameText>("name").text = RankLabel(id,rank.division);
                    entry.Require<GameText>("threshold").text = Format("tower.score",rank.requiredScore);
                    Amount(entry,"weeklySkystones",rank.weeklySkystones);
                    Amount(entry,"weeklyMedals",rank.weeklyMedals);
                    Amount(entry,"value",rank.skystones);
                    var reward = entry.Require<GameButton>("claim");
                    reward.gameObject.SetActive(rank.skystones > 0);
                    reward.KeepBrightnessOnPress = reward.KeepBrightnessWhenDisabled = true;
                    if (rank.skystones > 0 && ClaimRank != null)
                        reward.Bind(owner, _ => Collect(index), () => CanClaim(pageData.ranks[index]));
                    top += pitch;
                }
                top += 34;
                last = first - 1;
            }
            scroll.content.sizeDelta = new Vector2(0, top);
            scroll.StopMovement();
            scroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(focus,0,top-scroll.viewport.rect.height));
            updateRankRows = () =>
            {
                score.text = Format("tower.score",ScoreText(pageData.score));
                foreach (var (index, entry) in entries)
                {
                    var rank = pageData.ranks[index];
                    bool available = CanClaim(rank) && ClaimRank != null;
                    entry.Require<Image>("halo").gameObject.SetActive(available);
                    var reward = entry.Require<GameButton>("claim");
                    reward.interactable = available;
                    var tint = rank.claimed ? new Color(.46f,.46f,.46f,.68f) : Color.white;
                    reward.image.color = tint;
                    entry.Require<Image>("crystal").color = tint;
                    // 数量暗化较轻，保持已领数字在深色格子上仍可读。
                    entry.Require<GameText>("value").color = rank.claimed ? new Color(.65f,.65f,.65f,.85f) : Color.white;
                    var tick = entry.Require<Image>("tick");
                    if (rank.claimed && !tick.TryGetComponent<UnityEngine.UI.Outline>(out _))
                    {
                        tick.preserveAspect = true;
                        tick.raycastTarget = false;
                        // 34×35 原图的绿色图案偏右上，按可见轮廓居中，保留数字上方的空隙。
                        tick.rectTransform.sizeDelta = new Vector2(36, 37);
                        tick.rectTransform.anchoredPosition = new Vector2(-2, -5);
                        var edge = tick.gameObject.AddComponent<UnityEngine.UI.Outline>();
                        edge.effectColor = new Color32(11, 16, 7, 242);
                        edge.effectDistance = new Vector2(1.65f, -1.65f);
                    }
                    tick.gameObject.SetActive(rank.claimed);
                }
            };
            updateRankRows();

            BindingMap Place(GameObject prefab, float offset)
            {
                var child = Clone(prefab,scroll.content,owner);
                ((RectTransform)child.transform).anchoredPosition = new Vector2(0,-offset);
                return child;
            }
        }

        // 领取 int index 指定的段位首达奖励。返回 Task，在回执处理完毕后完成，关掉列表不取消页面的在途领取。
        private async Task Collect(int index)
        {
            if (claimingRank || !CanClaim(pageData.ranks[index])) return;
            var request = pageData.ranks[index];
            var lifetime = page.Token;
            claimingRank = true;
            try
            {
                var result = await ClaimRank(request.rankId, request.division, lifetime);
                lifetime.ThrowIfCancellationRequested();
                if (result?.ranks == null || result.ranks.Length != pageData.ranks.Length ||
                    !result.ranks[index].claimed || result.ranks[index].rankId != request.rankId ||
                    result.ranks[index].division != request.division)
                    throw new InvalidOperationException("Missing tower rank claim receipt.");
                pageData.ranks = result.ranks;
                pageData.crystals = result.crystals;
                pageData.score = result.score;
                pageData.rankId = result.rankId;
                pageData.division = result.division;
                RenderRankSummary(pageData);
                RefreshAccountWallet?.Invoke(lifetime);
                var row = view.Ranks.Require<GameObject>("row").GetComponent<BindingMap>();
                RankGranted?.Invoke(row.Require<Image>("crystal").sprite, result.ranks[index].skystones, lifetime);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception) when (!lifetime.IsCancellationRequested)
            {
                if (updateRankRows != null) view.Ranks.Require<GameText>("score").text = locale.Resolve("tower.claim_error");
            }
            finally { if (!lifetime.IsCancellationRequested) claimingRank = false; }
        }
    }
}
