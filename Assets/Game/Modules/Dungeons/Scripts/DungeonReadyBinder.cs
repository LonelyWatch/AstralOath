using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Dungeons
{
    public sealed class DungeonReadyBinder
    {
        readonly DungeonReady view;
        readonly ILocaleService locale;
        readonly DungeonUiServices services;
        readonly Func<Task> back;
        DungeonStageDto stage;
        DungeonHeroDto[] heroes = Array.Empty<DungeonHeroDto>(), visible = Array.Empty<DungeonHeroDto>();
        DungeonSquadsDto squads;
        string[] slots = new string[4];
        int squad, seat;
        string query = "";
        Func<DungeonHeroDto, bool> filter;
        bool busy, showRoster;
        BindingScope owner, rosterScope, modelScope, squadScope;
        FocusedRosterScroll rosterScroll;

        public DungeonReadyBinder(DungeonReady view, ILocaleService locale, DungeonUiServices services, Func<Task> back)
        { this.view = view; this.locale = locale; this.services = services; this.back = back; }

        public async Task OpenAsync(BindingScope scope, DungeonStageDto selected)
        {
            owner = scope; stage = selected; busy = true; showRoster = false; seat = 0; squads = null;
            view.Show();
            scope.Add(() =>
            {
                rosterScope?.Dispose(); modelScope?.Dispose(); squadScope?.Dispose();
                rosterScope = modelScope = squadScope = null;
                if (owner == scope) { owner = null; if (view.Root) view.Hide(); }
            });
            DungeonUiBits.Fit(view, view.Get<RectTransform>("layout"), scope);
            services.BindHeader?.Invoke(view.Get<BindingMap>("header"), scope);
            view.Get<GameButton>("back").BindBack(scope, back);
            view.Get<GameButton>("start").Bind(scope, Start, CanStart);
            view.Get<GameButton>("rosterToggle").Bind(scope, _ => { showRoster = !showRoster; Panels(); return Task.CompletedTask; });
            view.Get<GameText>("title").text = selected.displayName;
            view.Get<GameText>("squadTitle").text = locale.Resolve("dungeon.squads");
            view.Get<GameText>("enemyTitle").text = locale.Resolve("dungeon.enemies");
            view.Get<GameText>("rewardTitle").text = locale.Resolve("dungeon.rewards");
            view.Get<GameText>("powerLabel").text = locale.Resolve("dungeon.powerLabel");
            var tools = view.Get<RectTransform>("rosterTools").GetComponent<BindingMap>();
            tools.Require<GameText>("searchLabel").text = locale.Resolve("dungeon.search");
            tools.Require<GameText>("filterLabel").text = locale.Resolve("dungeon.filter");
            for (int i = 0; i < 4; i++)
            {
                int index = i;
                var slot = view.Get<BindingMap>("seat" + i);
                slot.Require<GameButton>("button").Bind(scope, _ =>
                { if (!busy) { seat = index; showRoster = true; Panels(); PaintSeatFocus(); } return Task.CompletedTask; }, () => !busy);
                slot.Require<GameButton>("remove").Bind(scope, token => Assign(index, "", token), () => !busy && !string.IsNullOrEmpty(slots[index]));
            }
            Panels(); Gate();
            var loaded = await DungeonUiBits.Request(scope, Status, locale, async token =>
            {
                var assets = new BindingScope(token); scope.Add(assets.Dispose);
                var heroesTask = services.ReadHeroes(assets);
                var squadsTask = services.ReadSquads(token);
                var enemiesTask = services.ReadEnemies == null ? Task.FromResult(Array.Empty<DungeonEnemyDto>()) : services.ReadEnemies(selected, assets);
                await Task.WhenAll(heroesTask, squadsTask, enemiesTask);
                return new Loaded { heroes = await heroesTask, squads = await squadsTask, enemies = await enemiesTask };
            });
            scope.Token.ThrowIfCancellationRequested();
            if (owner != scope || loaded == null) { busy = false; Gate(); return; }
            heroes = loaded.heroes ?? Array.Empty<DungeonHeroDto>(); squads = loaded.squads;
            if (squads?.squads == null || squads.squads.Length == 0) throw new System.IO.InvalidDataException("dungeon_squads_missing");
            UseSquad(squads.selectedSquad);
            PaintSquads(); PaintEnemies(loaded.enemies ?? Array.Empty<DungeonEnemyDto>(), scope); PaintRewards(scope);
            if (services.MountRosterTools != null)
                await services.MountRosterTools(view.Get<RectTransform>("rosterTools"), scope,
                    value => { query = value ?? ""; PaintRoster(); }, predicate => { filter = predicate; PaintRoster(); });
            scope.Token.ThrowIfCancellationRequested();
            busy = false; Status.text = ""; PaintRoster(); Gate();
            await PaintSeats();
        }

        GameText Status => view.Get<GameText>("status");
        sealed class Loaded { internal DungeonHeroDto[] heroes; internal DungeonSquadsDto squads; internal DungeonEnemyDto[] enemies; }

        void UseSquad(int number)
        {
            var row = squads.squads.FirstOrDefault(s => s.number == number) ?? squads.squads[0];
            squad = row.number; slots = DungeonSelection.CopySlots(row.heroInstanceIds);
        }

        void PaintSquads()
        {
            squadScope?.Dispose(); squadScope = new BindingScope(owner.Token);
            var rows = new List<BindingMap>();
            foreach (var saved in squads.squads)
            {
                var row = DungeonUiBits.Clone(view.Get<BindingMap>("squadTemplate"), squadScope, "Squad" + saved.number);
                rows.Add(row);
                row.Require<GameText>("name").text = saved.name;
                row.Require<GameObject>("selected").SetActive(saved.number == squad);
                row.Require<GameButton>("button").Bind(squadScope, async token =>
                {
                    if (busy || squad == saved.number) return;
                    busy = true; Gate();
                    try
                    {
                        var next = await DungeonUiBits.Request(owner, Status, locale, t => services.SelectSquad(saved.number, t));
                        token.ThrowIfCancellationRequested();
                        if (next == null) return;
                        squads = next; UseSquad(next.selectedSquad); Status.text = "";
                        // Do not dispose the clicked row's binding until its handler has returned.
                        foreach (var map in rows)
                            map.Require<GameObject>("selected").SetActive(map.name == "Squad" + squad);
                        PaintRoster(); await PaintSeats();
                    }
                    finally { busy = false; Gate(); }
                }, () => !busy);
            }
        }

        void Panels()
        {
            DungeonUiBits.Visible(view.Get<GameObject>("infoPanel"), !showRoster);
            DungeonUiBits.Visible(view.Get<GameObject>("rosterPanel"), showRoster);
            view.Get<GameText>("toggleLabel").text = locale.Resolve(showRoster ? "dungeon.stageInfo" : "dungeon.editTeam");
        }

        bool CanStart() => !busy && squads != null && stage != null &&
            DungeonSelection.CanEnter(stage, stage.unlockRank) && DungeonSelection.IsValid(slots, heroes);

        void Gate()
        {
            if (owner == null || owner.Token.IsCancellationRequested) return;
            view.Get<GameButton>("start").interactable = CanStart();
            view.Get<GameText>("startLabel").text = locale.Resolve("dungeon.start");
            view.Get<GameText>("startCost").text = DungeonUiBits.Number(stage.energyCost);
            view.Get<GameButton>("rosterToggle").interactable = squads != null;
            for (int i = 0; i < 4; i++)
            {
                var map = view.Get<BindingMap>("seat" + i);
                map.Require<GameButton>("button").interactable = !busy && squads != null;
                var remove = map.Require<GameButton>("remove");
                DungeonUiBits.Visible(remove.gameObject, !string.IsNullOrEmpty(slots[i]));
                remove.interactable = !busy && !string.IsNullOrEmpty(slots[i]);
            }
        }
        void PaintSeatFocus()
        {
            for (int i = 0; i < 4; i++)
            {
                var map = view.Get<BindingMap>("seat" + i);
                map.Require<Image>("focus").enabled = i == seat;
                map.Require<GameText>("name").gameObject.SetActive(string.IsNullOrEmpty(slots[i]) || showRoster || i == seat);
            }
        }

        void PaintRoster()
        {
            if (owner == null || owner.Token.IsCancellationRequested) return;
            rosterScope?.Dispose(); rosterScope = new BindingScope(owner.Token);
            visible = heroes.Where(h => (filter == null || filter(h)) &&
                (query.Length == 0 || (h.name ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
            var scroll = view.Get<ScrollRect>("rosterScroll");
            rosterScroll = FocusedRosterScroll.Bind(scroll, rosterScope, _ => true, _ => { });
            rosterScroll.LayoutCards(visible.Length, 1080);
            var cards = new HeroRosterCard[visible.Length];
            for (int i = 0; i < visible.Length; i++)
            {
                var hero = visible[i];
                var row = DungeonUiBits.Clone(view.Get<BindingMap>("rosterTemplate"), rosterScope, "Hero" + i);
                var card = cards[i] = new HeroRosterCard(row);
                card.DisplayPower(hero.name, hero.face, hero.role, hero.element, hero.stars, hero.combatPower);
                card.Mark(false, slots.Contains(hero.instanceId));
                card.Button.Bind(rosterScope, token => Assign(seat, hero.instanceId, token), () => !busy);
                rosterScroll.PlaceCard(card.Rect, i);
            }
            void Arrange()
            {
                if (owner == null || !scroll) return;
                rosterScroll.LayoutCards(cards.Length, 1080);
                for (int i = 0; i < cards.Length; i++)
                {
                    rosterScroll.PlaceCard(cards[i].Rect, i);
                    cards[i].Mark(i == rosterScroll.Nearest, slots.Contains(visible[i].instanceId));
                }
                FocusedRosterScroll.RaiseNearest(cards.Length, rosterScroll.Nearest, i => cards[i].Rect.SetAsLastSibling());
            }
            Canvas.willRenderCanvases += Arrange; rosterScope.Add(() => Canvas.willRenderCanvases -= Arrange);
        }

        async Task Assign(int index, string id, CancellationToken token)
        {
            if (busy || squads == null) return;
            string[] next;
            try { next = DungeonSelection.Assign(slots, index + 1, id, heroes); }
            catch (ArgumentException) { Status.text = locale.Resolve("dungeon.duplicate"); return; }
            busy = true; Gate();
            try
            {
                var saved = await DungeonUiBits.Request(owner, Status, locale, t => services.SaveSquad(squad, next, t));
                token.ThrowIfCancellationRequested();
                if (saved == null) return;
                squads = saved; UseSquad(squad); Status.text = "";
                seat = Array.FindIndex(slots, string.IsNullOrEmpty); if (seat < 0) seat = index;
                // Keep the current row bindings alive while their button handler completes.
                await PaintSeats();
            }
            finally { busy = false; Gate(); }
        }

        async Task PaintSeats()
        {
            modelScope?.Dispose(); modelScope = new BindingScope(owner.Token); var current = modelScope;
            long power = 0;
            for (int i = 0; i < 4; i++)
            {
                var hero = heroes.FirstOrDefault(h => h.instanceId == slots[i]);
                var map = view.Get<BindingMap>("seat" + i);
                map.Require<GameText>("name").text = hero?.name ?? locale.Resolve("dungeon.emptySlot");
                map.Require<GameText>("level").gameObject.SetActive(false);
                var avatar = map.Require<BindingMap>("avatar"); avatar.gameObject.SetActive(hero != null && services.ShowModel == null);
                var head = map.Require<BindingMap>("head"); head.gameObject.SetActive(hero != null && services.ShowModel != null);
                if (hero != null)
                {
                    DungeonRewardBinder.PaintAvatar(avatar, hero); power += hero.combatPower;
                    DungeonUiBits.Sprite(head.Require<Image>("role"), hero.role);
                    var badge = head.Require<BindingMap>("badge");
                    DungeonUiBits.Sprite(badge.Require<Image>("frame"), services.Art ? services.Art.levelFrame : null);
                    DungeonUiBits.Sprite(badge.Require<Image>("element"), services.Art ? services.Art.LevelElement(hero.elementId) : hero.element);
                    HeroLevelBadgeBinder.Show(badge, hero.level);
                    var avatarBadge = avatar.Require<BindingMap>("level");
                    DungeonUiBits.Sprite(avatarBadge.Require<Image>("frame"), services.Art ? services.Art.levelFrame : null);
                    DungeonUiBits.Sprite(avatarBadge.Require<Image>("element"), services.Art ? services.Art.LevelElement(hero.elementId) : hero.element);
                }
                var model = map.Require<RawImage>("model"); model.texture = null;
                model.gameObject.SetActive(hero != null && services.ShowModel != null);
            }
            view.Get<GameText>("power").text = power.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            PaintSeatFocus();
            if (services.ShowModel == null) return;
            try
            {
                await Task.WhenAll(Enumerable.Range(0, 4).Select(i =>
                {
                    var hero = heroes.FirstOrDefault(h => h.instanceId == slots[i]);
                    return hero == null ? Task.CompletedTask : services.ShowModel(hero, view.Get<BindingMap>("seat" + i).Require<RawImage>("model"), current);
                }));
            }
            catch (OperationCanceledException) when (current.Token.IsCancellationRequested) { }
            catch (System.IO.IOException) when (!current.Token.IsCancellationRequested) { Status.text = locale.Resolve("dungeon.artUnavailable"); }
        }

        void PaintEnemies(DungeonEnemyDto[] enemies, BindingScope scope)
        {
            for (int i = 0; i < enemies.Length; i++)
            {
                var enemy = enemies[i]; var row = DungeonUiBits.Clone(view.Get<BindingMap>("enemyTemplate"), scope, "Enemy" + i);
                row.Require<GameText>("name").text = enemy.name;
                row.Require<GameText>("level").text = string.Format(locale.Resolve("dungeon.level"), enemy.level);
                row.Require<GameText>("level").gameObject.SetActive(false);
                var badge = row.Require<BindingMap>("badge");
                DungeonUiBits.Sprite(badge.Require<Image>("frame"), services.Art ? services.Art.levelFrame : null);
                DungeonUiBits.Sprite(badge.Require<Image>("element"), services.Art ? services.Art.LevelElement(enemy.element) : null);
                HeroLevelBadgeBinder.Show(badge, enemy.level);
                DungeonUiBits.Sprite(row.Require<Image>("face"), enemy.face);
            }
        }
        void PaintRewards(BindingScope scope)
        {
            for (int i = 0; i < stage.fixedRewards.Length; i++)
            {
                var item = stage.fixedRewards[i]; var row = DungeonUiBits.Clone(view.Get<BindingMap>("rewardTemplate"), scope, "Reward" + i);
                DungeonUiBits.Item(row, item, services);
                if (services.InspectItem != null) row.Require<GameButton>("button").Bind(scope,
                    _ => services.InspectItem(item, (RectTransform)row.transform, scope));
            }
        }

        async Task Start(CancellationToken token)
        {
            if (!CanStart()) return;
            busy = true; Gate();
            try
            {
                var accepted = await DungeonUiBits.Request(owner, Status, locale, async t =>
                { await services.Start(stage, (string[])slots.Clone(), t); return true; });
                token.ThrowIfCancellationRequested();
                if (accepted) Status.text = "";
            }
            finally { busy = false; Gate(); }
        }
    }
}
