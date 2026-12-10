using System;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Dungeons
{
    public sealed class DungeonRewardBinder
    {
        readonly DungeonReward view;
        readonly ILocaleService locale;
        readonly DungeonUiServices services;
        readonly Func<Task> confirm;
        public DungeonRewardBinder(DungeonReward view, ILocaleService locale, DungeonUiServices services, Func<Task> confirm)
        { this.view = view; this.locale = locale; this.services = services; this.confirm = confirm; }

        public async Task OpenAsync(BindingScope scope, DungeonRewardDto result)
        {
            if (result == null || string.IsNullOrEmpty(result.battleId)) throw new ArgumentException("An authoritative dungeon receipt is required.", nameof(result));
            scope.Token.ThrowIfCancellationRequested(); view.Show();
            scope.Add(() => { if (view.Root) view.Hide(); });
            DungeonUiBits.Fit(view, view.Get<RectTransform>("layout"), scope);
            view.Get<GameText>("status").text = "";
            view.Get<GameText>("title").text = locale.Resolve(result.outcome == "ally_win" ? "dungeon.victory" : "dungeon.result");
            view.Get<GameText>("mvpName").text = result.mvp?.name ?? "";
            view.Get<GameText>("mvpLabel").text = locale.Resolve("dungeon.mvp");
            view.Get<GameText>("mvpLabel").transform.parent.gameObject.SetActive(result.mvp != null);
            view.Get<GameText>("rewardTitle").text = locale.Resolve("dungeon.received");
            view.Get<GameText>("rank").text = string.Format(locale.Resolve("dungeon.rank"), result.rank);
            view.Get<GameText>("accountExp").text = string.Format(locale.Resolve("dungeon.accountExp"), result.accountExperience);
            view.Get<GameText>("confirmLabel").text = locale.Resolve("dungeon.confirm");
            view.Get<GameText>("detailsLabel").text = locale.Resolve("dungeon.statistics");
            view.Get<GameButton>("confirm").BindBack(scope, confirm);
            var details = view.Get<GameButton>("details"); details.interactable = services.ShowStatistics != null;
            details.Bind(scope, _ => services.ShowStatistics(result, scope), () => services.ShowStatistics != null);
            for (int i = 0; i < 4; i++)
            {
                var row = view.Get<BindingMap>("hero" + i);
                var hero = i < result.heroes.Length ? result.heroes[i] : null;
                row.gameObject.SetActive(hero?.hero != null);
                if (hero?.hero == null) continue;
                PaintAvatar(row.Require<BindingMap>("avatar"), hero.hero);
                row.Require<GameText>("name").text = hero.hero.name;
                var xp = row.Require<GameText>("experience"); xp.gameObject.SetActive(hero.experience.HasValue);
                xp.text = hero.experience.HasValue ? string.Format(locale.Resolve("dungeon.heroExp"), hero.experience.Value) : "";
            }
            for (int i = 0; i < result.items.Length; i++)
            {
                var item = result.items[i];
                var row = DungeonUiBits.Clone(view.Get<BindingMap>("rewardTemplate"), scope, "Reward" + i);
                DungeonUiBits.Item(row, item, services);
                if (services.InspectItem != null) row.Require<GameButton>("button").Bind(scope,
                    _ => services.InspectItem(item, (RectTransform)row.transform, scope));
            }
            var image = view.Get<RawImage>("mvpImage"); image.texture = null;
            if (result.mvp != null && services.ShowMvp != null) await services.ShowMvp(result.mvp, image, scope);
            scope.Token.ThrowIfCancellationRequested();
        }

        internal static void PaintAvatar(BindingMap map, DungeonHeroDto hero)
        {
            // The shared avatar's own binding identity and framing are retained.
            DungeonUiBits.Sprite(map.Require<Image>("face"), hero?.face);
            DungeonUiBits.Sprite(map.Require<Image>("role"), hero?.role);
            var level = map.Require<BindingMap>("level");
            DungeonUiBits.Sprite(level.Require<Image>("element"), hero?.element);
            HeroLevelBadgeBinder.Show(level, hero?.level ?? 0);
            for (int i = 0; i < 6; i++)
            {
                var star = map.Require<Image>("star" + i);
                star.sprite = map.Require<Image>(i < (hero?.awakenings ?? 0) ? "awakened" : "gold").sprite;
                star.gameObject.SetActive(i < (hero?.stars ?? 0));
            }
        }
    }
}
