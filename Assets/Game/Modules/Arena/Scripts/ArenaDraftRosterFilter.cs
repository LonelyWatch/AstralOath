using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    internal sealed class ArenaDraftRosterFilter : RosterFilterControls
    {
        internal ArenaDraftRosterFilter(ArenaDraft view, ILocaleService locale, WindowCoordinator windows,
            Action refreshRoster, bool preban = false)
            : this(view.Node("rosterFilters").GetComponent<BindingMap>(), view.Button(preban ? "preSort" : "openRosterFilters"),
                view.Label(preban ? "preSortLabel" : "rosterFilterLabel"),locale,windows,refreshRoster, false, preban) { }

        internal ArenaDraftRosterFilter(BindingMap panel,GameButton toggle,GameText caption,ILocaleService locale,
            WindowCoordinator windows,Action refreshRoster,bool formation,bool preban=false,Image toolbarPower=null)
            : base(panel,toggle,caption,locale,windows,refreshRoster,
                formation ? "tower/formation/filter" : preban ? "arena/draft-preban-filter" : "arena/draft-roster-filter",
                formation ? "power" : preban ? "stars" : "level",
                formation ? new[]{"stars","level","name","acquired","power"} : new[]{"stars","level","name","attack","defense","health","speed"},toolbarPower)
        {
            if(formation)IdleCaptionColor=caption.color;
        }

        internal bool Matches(ArenaDraftArt.Hero hero) => Matches(hero,hero.Level,hero.BaseStars);
        internal bool Matches(ArenaDraftArt.Hero hero,int level,int stars) =>
            Matches(hero?.Element,hero?.Class,level,stars,hero?.FilterEffects);

        internal IEnumerable<TowerHeroDto> OrderOwned(IEnumerable<TowerHeroDto> rows)
        {
            rows=rows.Where(h=>AcceptSets(h.activeSets));
            if(Sort=="acquired")return Ascending?rows:rows.Reverse();
            if (Sort == "name")
            {
                var names=StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("zh-Hans"),true);
                return Ascending?rows.OrderBy(h=>h.displayName,names):rows.OrderByDescending(h=>h.displayName,names);
            }
            int Value(TowerHeroDto hero)=>Sort switch {"stars"=>hero.stars,"level"=>hero.level,_=>hero.combatPower};
            return (Ascending?rows.OrderBy(Value):rows.OrderByDescending(Value)).ThenBy(h=>h.instanceId,StringComparer.Ordinal);
        }

        internal IEnumerable<T> Order<T>(IEnumerable<T> rows, Func<T, ArenaDraftArt.Hero> hero)
        {
            if (Sort == "name")
            {
                var names = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("zh-Hans"), true);
                return (Ascending ? rows.OrderBy(row => hero(row).Name, names) : rows.OrderByDescending(row => hero(row).Name, names))
                    .ThenBy(row => hero(row).Id, StringComparer.Ordinal);
            }
            return (Ascending ? rows.OrderBy(row => SortValue(hero(row))) : rows.OrderByDescending(row => SortValue(hero(row))))
                .ThenBy(row => hero(row).Id, StringComparer.Ordinal);
        }

        private int SortValue(ArenaDraftArt.Hero hero) => Sort switch
        {
            "stars" => hero.BaseStars,
            "attack" => hero.Attack,
            "defense" => hero.Defense,
            "health" => hero.Health,
            "speed" => hero.Speed,
            _ => hero.Level
        };

    }
}
