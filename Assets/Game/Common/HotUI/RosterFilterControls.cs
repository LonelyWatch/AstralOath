using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public class RosterFilterControls
    {
        private readonly string overlay;
        private UIPanelBase.Panels panels;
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
        public string Sort => sort;
        public bool Ascending => ascending;
        public string SelectedSet => equippedSet;
        private string sort;
        private bool ascending, hideMax;
        private string equippedSet;

        public RosterFilterControls(BindingMap panel, GameButton toggle, GameText caption, ILocaleService locale,
            WindowCoordinator windows, Action refreshRoster, string overlay, string defaultSort, string[] sortKeys, Image toolbarPower=null)
        {
            this.panel=panel;
            this.toggle=toggle;
            this.caption=caption;
            this.locale=locale;
            this.windows=windows;
            this.refreshRoster=refreshRoster;
            this.overlay=overlay;
            this.sortKeys=sortKeys;
            this.toolbarPower=toolbarPower;
            sort=defaultSort;
        }

        public void Bind(BindingScope scope)
        {
            panels = new UIPanelBase.Panels(scope.Token);
            toggle.BindBack(scope, () =>
            {
                if (windows.IsOverlayOpen(overlay)) Close();
                else windows.ShowOverlay(overlay, Open);
                return Task.CompletedTask;
            });
            DrawToolbar();
        }

        public bool Compact { get; private set; }

        public void Close() => windows.CloseOverlay(overlay);

        private void Open(BindingScope scope)
        {
            panel.transform.SetAsLastSibling();
            panels.OpenScoped(panel.gameObject, scope);
            var options = new UIPanelBase.Panels(scope.Token);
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
                    string key = AstralOath.Client.Core.NodeLabel.Original(item.gameObject.name);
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
                Listen(scope,panel.Require<GameButton>("chooseSet"),()=>{_ = options.SetVisibleAsync(effectList,false); _ = options.SetVisibleAsync(setList,!options.IsOpen(setList));});
                foreach(string key in new[]{"all","speed","critical"})
                    Listen(scope,panel.Require<GameButton>("set."+key),()=>
                    {
                        equippedSet=key=="all"?null:key;
                        panel.Require<GameText>("setCaption").text=locale.Resolve(equippedSet==null?LabelPrefix+"chooseSet":"home.gear."+key+"Set");
                        _ = options.SetVisibleAsync(setList,false);
                        Refresh();
                    });
            }
            foreach (var group in new[] { "enhance", "weaken", "general" })
            {
                Listen(scope, panel.Require<GameButton>("show_" + group), () =>
                {
                    _ = options.SetVisibleAsync(setList,false);
                    bool alreadyOpen = options.IsOpen(effectList) && panel.Require<BindingMap>(group).gameObject.activeSelf;
                    foreach (var item in new[] { "enhance", "weaken", "general" })
                        panel.Require<BindingMap>(item).gameObject.SetActive(item == group);
                    _ = options.SetVisibleAsync(effectList,!alreadyOpen);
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

        public bool Matches(string element, string role, int level, int stars, string[] effects)
        {
            return (!hideMax || level < 60) && Accept("element",element) && Accept("class",role) &&
                Accept("rarity", stars.ToString(System.Globalization.CultureInfo.InvariantCulture)) &&
                AcceptEffect("enhance",effects) && AcceptEffect("weaken",effects) && AcceptEffect("general",effects);
        }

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
                string key = AstralOath.Client.Core.NodeLabel.Original(item.gameObject.name);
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
