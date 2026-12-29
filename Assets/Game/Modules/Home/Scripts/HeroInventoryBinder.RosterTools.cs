using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.Events;

namespace AstralOath.Client.Home
{
    public sealed partial class HeroInventoryBinder
    {
        private BindingMap rosterTools;
        private string preferredRosterId;
        private RosterFilterControls rosterFilters;
        private WindowCoordinator rosterWindows;
        private static readonly string[] RosterSortKeys = { "stars", "level", "name", "acquired", "power", "attack", "defense", "health", "speed", "critChance", "critDamage", "effectiveness", "resistance" };

        // owner 为 BindingScope 英雄页作用域。绑定英雄名册筛选和搜索，无返回值。
        private void BindRosterTools(BindingScope owner)
        {
            rosterTools = view.RosterTools;
            preferredRosterId = null;
            rosterWindows = new WindowCoordinator(owner.Token);
            owner.Add(rosterWindows.Dispose);
            rosterWindows.ShowPageAsync(_ => Task.CompletedTask).GetAwaiter().GetResult();
            void Listen(GameButton button, UnityAction action)
            {
                button.onClick.AddListener(action);
                owner.Add(() => { if (button) button.onClick.RemoveListener(action); });
            }
            var filters = rosterTools.Require<GameObject>("filters");
            var search = rosterTools.Require<GameObject>("searchPanel");
            search.SetActive(false);
            filters.SetActive(false);
            rosterFilters = new RosterFilterControls(filters.GetComponent<BindingMap>(), view.RosterFilterButton,
                view.RosterSortCaption, locale, rosterWindows, RefreshRosterFilters,
                "home/hero-roster-filter", RosterFilterControls.HeroListDefaultSort, RosterSortKeys,view.Root.GetComponent<BindingMap>().Require<UnityEngine.UI.Image>("rosterPowerIcon"));
            Listen(view.RosterFilterButton, () =>
            {
                view.Search.DeactivateInputField();
                _ = panels.SetVisibleAsync(search, false);
                rosterFilters.SetCompact(expanded);
            });
            if (heroArt.gearCards) rosterFilters.ConfigureSets(EquipmentSets.Ids, heroArt.gearCards.SetIcon);
            rosterFilters.Bind(owner);
            view.Root.GetComponent<BindingMap>().Require<RectTransform>("rosterHeaderComposition").GetComponent<RosterPageLayout>().NotePowerLayout(rosterFilters.Sort=="power");
            Listen(view.RosterSearchButton, () =>
            {
                rosterFilters.Close();
                _ = panels.SetVisibleAsync(search, true);
                view.Search.Select();
                view.Search.ActivateInputField();
            });
            Listen(rosterTools.Require<GameButton>("searchPanelDismiss"), () => CloseRosterTools());
            Listen(rosterTools.Require<GameButton>("submit"), () => CloseRosterTools());
            var field = view.Search;
            Listen(rosterTools.Require<GameButton>("clear"), () => { field.text = ""; field.ActivateInputField(); });
            void Submit(string _) => CloseRosterTools();
            field.onSubmit.AddListener(Submit);
            owner.Add(() => { if (field) field.onSubmit.RemoveListener(Submit); });
            locale.TextChanged += PaintRosterSearchCaption;
            owner.Add(() => locale.TextChanged -= PaintRosterSearchCaption);
            PaintRosterSearchCaption();
        }

        private void RefreshRosterFilters()
        {
            view.Root.GetComponent<BindingMap>().Require<RectTransform>("rosterHeaderComposition").GetComponent<RosterPageLayout>().NotePowerLayout(rosterFilters.Sort=="power");
            if (!transferOpen && expanded != rosterFilters.Compact) SetExpanded(rosterFilters.Compact);
            Refresh(resetScroll: true, revealSelected: true);
        }

        private void ResetRosterFilterValues() => rosterFilters.Reset();
        private void PaintRosterFilters() => PaintRosterSearchCaption();

        private void PaintRosterSearchCaption() => view.RosterSearchCaption.text =
            string.IsNullOrWhiteSpace(view.Search.text) ? locale.Resolve(TextPrefix + "roster_search") : view.Search.text;

        private bool CloseRosterTools()
        {
            if (!roster || !rosterTools) return false;
            bool closed = rosterWindows?.TryCloseOverlay() == true;
            var search = rosterTools.Require<GameObject>("searchPanel");
            if (!panels.IsOpen(search)) return closed;
            view.Search.DeactivateInputField();
            _ = panels.SetVisibleAsync(search, false);
            return true;
        }

        // owned 为 IEnumerable<HeroInventoryItem> 持有英雄，query 为 string 搜索词。返回筛选及排序后的同类型序列。
        private IEnumerable<HeroInventoryItem> RosterHeroes(IEnumerable<HeroInventoryItem> owned, string query)
        {
            var matches = owned.Where(item =>
            {
                artwork.TryGetValue(item.templateId, out var art);
                int cap = item.stars == 1 ? 15 : item.stars * 10;
                return (query.Length == 0 || Name(item).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    && rosterFilters.Matches(art?.elementId, art?.heroClass, item.level, item.stars, art?.filterEffects, cap)
                    && rosterFilters.AcceptSets(EquipmentStatCalculator.ActiveSets(
                        equipment?.Pieces(item.instanceId) ?? Array.Empty<EquipmentPiece>()).Keys);
            });
            if (rosterFilters.Sort == "acquired") return rosterFilters.Ascending ? matches : matches.Reverse();
            if (rosterFilters.Sort == "name")
            {
                var names = RosterFilterControls.HeroNameComparer;
                return rosterFilters.Ascending ? matches.OrderBy(Name, names) : matches.OrderByDescending(Name, names);
            }
            int Value(HeroInventoryItem hero)
            {
                if (rosterFilters.Sort == "stars") return hero.stars;
                if (rosterFilters.Sort == "level") return hero.level;
                if (rosterFilters.Sort == "power") return OwnedHeroPower(hero);
                var basis = BaseStats(hero);
                if (basis == null) return 0;
                var (attack, health) = artifacts?.EquippedStats(hero.instanceId) ?? (0, 0);
                var stats = OwnedHeroStats.Equipped(basis, equipment?.Pieces(hero.instanceId) ?? Array.Empty<EquipmentPiece>(), attack, health, FocusFor(hero));
                return rosterFilters.Sort switch {
                    "attack" => stats.Attack, "defense" => stats.Defense, "health" => stats.MaxHealth, "speed" => stats.Speed,
                    "critChance" => stats.CritChanceBp, "critDamage" => stats.CritDamageBp,
                    "effectiveness" => stats.EffectivenessBp, "resistance" => stats.EffectResistanceBp, _ => 0
                };
            }
            // 同名同值的重复英雄保留快照中的获得顺序。
            return (rosterFilters.Ascending ? matches.OrderBy(Value) : matches.OrderByDescending(Value))
                .ThenBy(Name, RosterFilterControls.HeroNameComparer);
        }
    }
}
