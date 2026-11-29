using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    internal sealed class ArenaDraftRosterFilter
    {
        private readonly string overlay;
        private const string LabelPrefix = "arena.draft.filter.";
        private readonly string[] sortKeys;
        private readonly GameButton toggle;
        private readonly GameText caption;
        private readonly Image toolbarPower;
        private readonly ILocaleService locale;
        private readonly WindowCoordinator windows;
        private readonly Action refreshRoster;
        private readonly BindingMap panel;
        private readonly Dictionary<string, HashSet<string>> selections = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        private string sort;
        private bool ascending, hideMax;
        private string equippedSet;

        internal ArenaDraftRosterFilter(ArenaDraft view, ILocaleService locale, WindowCoordinator windows,
            Action refreshRoster, bool preban = false)
            : this(view.Node("rosterFilters").GetComponent<BindingMap>(), view.Button(preban ? "preSort" : "openRosterFilters"),
                view.Label(preban ? "preSortLabel" : "rosterFilterLabel"),locale,windows,refreshRoster, false, preban) { }

        internal ArenaDraftRosterFilter(BindingMap panel,GameButton toggle,GameText caption,ILocaleService locale,
            WindowCoordinator windows,Action refreshRoster,bool formation,bool preban=false,Image toolbarPower=null)
        {
            this.panel=panel;
            this.toggle=toggle;
            this.caption=caption;
            this.toolbarPower=toolbarPower;
            this.locale = locale;
            this.windows = windows;
            this.refreshRoster = refreshRoster;
            overlay=formation ? "tower/formation/filter" : preban ? "arena/draft-preban-filter" : "arena/draft-roster-filter";
            sort=formation?"power":preban?"stars":"level";
            sortKeys=formation?new[]{"stars","level","name","acquired","power"}:new[]{"stars","level","name","attack","defense","health","speed"};
        }

        internal void Bind(BindingScope scope)
        {
            toggle.Bind(scope, _ =>
            {
                if (windows.IsOverlayOpen(overlay)) Close();
                else windows.ShowOverlay(overlay, Open);
                return Task.CompletedTask;
            });
            DrawToolbar();
        }

        internal bool Compact { get; private set; }

        internal void Close() => windows.CloseOverlay(overlay);

        private void Open(BindingScope scope)
        {
            panel.transform.SetAsLastSibling();
            panel.gameObject.SetActive(true);
            scope.Add(() => { if (panel) panel.gameObject.SetActive(false); });
            Listen(scope, panel.Require<GameButton>("close"), Close);
            Listen(scope, panel.Require<GameButton>("resetEffects"), () =>
            {
                foreach (var group in new[] { "enhance", "weaken", "general" })
                {
                    selections.Remove(group);
                    DrawGroup(group, panel.Require<BindingMap>(group));
                }
                Refresh();
            });
            foreach (var group in new[] { "element", "class", "rarity", "enhance", "weaken", "general" })
            {
                BindingMap groupMap = panel.Require<BindingMap>(group);
                foreach (var item in Options(groupMap))
                {
                    string key = item.gameObject.name;
                    Listen(scope, item.Require<GameButton>("button"), () =>
                    {
                        if (key == "all") selections.Remove(group);
                        else
                        {
                            var set = GetSelection(group);
                            if (!set.Add(key)) set.Remove(key);
                        }
                        DrawGroup(group, groupMap);
                        Refresh();
                    });
                }
                DrawGroup(group, groupMap);
            }
            var effectList = panel.Require<GameObject>("effectList");
            var setList=panel.Require<GameObject>("sets");
            setList.SetActive(false);
            if(panel.Require<GameButton>("chooseSet").gameObject.activeSelf)
            {
                Listen(scope,panel.Require<GameButton>("chooseSet"),()=>{effectList.SetActive(false);setList.SetActive(!setList.activeSelf);});
                foreach(string key in new[]{"all","speed","critical"})
                    Listen(scope,panel.Require<GameButton>("set."+key),()=>
                    {
                        equippedSet=key=="all"?null:key;
                        panel.Require<GameText>("setCaption").text=locale.Resolve(equippedSet==null?LabelPrefix+"chooseSet":"home.gear."+key+"Set");
                        setList.SetActive(false);
                        Refresh();
                    });
            }
            foreach (var group in new[] { "enhance", "weaken", "general" })
            {
                Listen(scope, panel.Require<GameButton>("show_" + group), () =>
                {
                    setList.SetActive(false);
                    bool alreadyOpen = effectList.activeSelf && panel.Require<BindingMap>(group).gameObject.activeSelf;
                    foreach (var item in new[] { "enhance", "weaken", "general" })
                        panel.Require<BindingMap>(item).gameObject.SetActive(item == group);
                    effectList.SetActive(!alreadyOpen);
                });
            }
            effectList.SetActive(false);
            Listen(scope, panel.Require<GameButton>("hideMax"), () =>
            {
                hideMax = !hideMax;
                panel.Require<Image>("hideMaxCheck").enabled = hideMax;
                Refresh();
            });
            panel.Require<Image>("hideMaxCheck").enabled = hideMax;
            var compactCheck = panel.Require<Image>("compactCheck");
            compactCheck.enabled = Compact;
            Listen(scope, panel.Require<GameButton>("compact"), () =>
            {
                Compact = !Compact;
                compactCheck.enabled = Compact;
                Refresh();
            });
            foreach (var key in sortKeys)
            {
                Listen(scope, panel.Require<GameButton>("sort_" + key), () =>
                {
                    ascending = key == sort ? !ascending : key == "name";
                    sort = key;
                    DrawSort();
                    Refresh();
                });
            }
            DrawSort();
        }

        internal bool Matches(ArenaDraftArt.Hero hero) => Matches(hero,hero.Level,hero.BaseStars);

        internal bool Matches(ArenaDraftArt.Hero hero,int level,int stars)
        {
            if (hideMax && level >= 60) return false;
            return Accept("element", hero?.Element) && Accept("class", hero?.Class) &&
                Accept("rarity", stars.ToString(System.Globalization.CultureInfo.InvariantCulture)) &&
                AcceptEffect("enhance", hero?.FilterEffects) && AcceptEffect("weaken", hero?.FilterEffects) &&
                AcceptEffect("general", hero?.FilterEffects);
        }

        internal IEnumerable<TowerHeroDto> OrderOwned(IEnumerable<TowerHeroDto> rows)
        {
            if(equippedSet!=null)rows=rows.Where(h=>h.activeSets?.Contains(equippedSet)==true);
            if(sort=="acquired")return ascending?rows:rows.Reverse();
            if (sort == "name")
            {
                var names=StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("zh-Hans"),true);
                return ascending?rows.OrderBy(h=>h.displayName,names):rows.OrderByDescending(h=>h.displayName,names);
            }
            int Value(TowerHeroDto hero)=>sort switch {"stars"=>hero.stars,"level"=>hero.level,_=>hero.combatPower};
            return (ascending?rows.OrderBy(Value):rows.OrderByDescending(Value)).ThenBy(h=>h.instanceId,StringComparer.Ordinal);
        }

        internal IEnumerable<T> Order<T>(IEnumerable<T> rows, Func<T, ArenaDraftArt.Hero> hero)
        {
            if (sort == "name")
            {
                var names = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("zh-Hans"), true);
                return (ascending ? rows.OrderBy(row => hero(row).Name, names) : rows.OrderByDescending(row => hero(row).Name, names))
                    .ThenBy(row => hero(row).Id, StringComparer.Ordinal);
            }
            return (ascending ? rows.OrderBy(row => SortValue(hero(row))) : rows.OrderByDescending(row => SortValue(hero(row))))
                .ThenBy(row => hero(row).Id, StringComparer.Ordinal);
        }

        private int SortValue(ArenaDraftArt.Hero hero) => sort switch
        {
            "stars" => hero.BaseStars,
            "attack" => hero.Attack,
            "defense" => hero.Defense,
            "health" => hero.Health,
            "speed" => hero.Speed,
            _ => hero.Level
        };

        private bool Accept(string group, string value) => !selections.TryGetValue(group, out var set) || set.Count == 0 || set.Contains(value);
        private bool AcceptEffect(string group, string[] values) => !selections.TryGetValue(group, out var set) || set.Count == 0 ||
            (values != null && set.Overlaps(values));

        private HashSet<string> GetSelection(string group)
        {
            if (!selections.TryGetValue(group, out var set))
                selections[group] = set = new HashSet<string>(StringComparer.Ordinal);
            return set;
        }

        private void DrawGroup(string group, BindingMap groupMap)
        {
            var chosen = GetSelection(group);
            foreach (var item in Options(groupMap))
            {
                string key = item.gameObject.name;
                var label = item.Require<GameText>("label");
                bool active = key == "all" ? chosen.Count == 0 : chosen.Contains(key);
                item.Require<Image>("on").enabled = active;
                label.color = active ? new Color32(25, 34, 43, 255) : Color.white;
            }
            if (group is "enhance" or "weaken" or "general")
            {
                var label = panel.Require<GameText>("count_" + group);
                label.text = chosen.Count == 0 ? "All" : chosen.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        private static IEnumerable<BindingMap> Options(BindingMap group) => group.Require<RectTransform>("options")
            .Cast<Transform>().Select(node => node.GetComponent<BindingMap>());

        private void DrawToolbar()
        {
            caption.text = locale.Resolve(LabelPrefix + sort);
            caption.color = selections.Values.Any(items => items.Count > 0) || hideMax ? Mist : Color.white;
            if (toolbarPower)
            {
                toolbarPower.enabled = sort=="power";
                toolbarPower.color = caption.color;
            }
        }

        private static readonly Color Mist = new Color32(130, 210, 255, 255);

        private void DrawSort()
        {
            foreach (var key in sortKeys)
            {
                bool active = key == sort;
                panel.Require<Image>("sort_" + key + "_on").enabled = active;
                panel.Require<GameText>("sort_" + key + "_label").color = active ? new Color32(25, 34, 43, 255) : Color.white;
                if(key=="power") panel.Require<Image>("powerIcon").color=active?new Color32(25,34,43,255):Color.white;
                panel.Require<Image>("sort_" + key + "_down").enabled = active && !ascending;
                panel.Require<Image>("sort_" + key + "_up").enabled = active && ascending;
            }
        }

        private void Refresh()
        {
            DrawToolbar();
            refreshRoster();
        }

        private static void Listen(BindingScope scope, GameButton button, Action handle)
        {
            UnityAction click = () => handle();
            button.onClick.AddListener(click);
            scope.Add(() => { if (button) button.onClick.RemoveListener(click); });
        }
    }
}
