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
        // 英雄与模拟战名册默认按等级，配队单独指定战力。主排序相同时统一按名称升序。
        public const string HeroListDefaultSort = "level";
        public static StringComparer HeroNameComparer { get; } =
            StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("zh-Hans"), true);
        private readonly string overlay;
        private UIPanelBase.Panels panels;
        private const string LabelPrefix = "arena.draft.filter.";
        private readonly string[] sortKeys;
        private readonly string defaultSort;
        private readonly GameButton toggle;
        private readonly GameText caption;
        protected Color IdleCaptionColor { get; set; } = Color.white;
        private readonly Image toolbarPower;
        private readonly TMPro.TextAlignmentOptions toolbarAlignment;
        private readonly ILocaleService locale;
        private readonly WindowCoordinator windows;
        private readonly Action refreshRoster;
        private readonly BindingMap panel;
        private readonly List<(GameObject target,bool active)> abilityHidden = new List<(GameObject,bool)>();
        private readonly List<(Graphic target,bool enabled)> abilityGraphics = new List<(Graphic,bool)>();
        private readonly Dictionary<string,Sprite> effectPlates = new Dictionary<string,Sprite>(StringComparer.Ordinal);
        private readonly Dictionary<string, HashSet<string>> selections = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        public string Sort => sort;
        public bool Ascending => ascending;
        public string SelectedSet => equippedSets.Count == 1 ? equippedSets.First() : null;
        public IReadOnlyCollection<string> SelectedSets => equippedSets;
        private string sort;
        private bool ascending, hideMax;
        private readonly HashSet<string> equippedSets = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> enabledSets;
        private IReadOnlyList<string> catalogSets;
        private Func<string, Sprite> setIcon;
        private static readonly string[] SetKeys = { "attack", "defense", "health", "speed", "critical", "destruction", "hit", "resistance",
            "lifesteal", "counter", "unity", "immunity", "rage", "penetration", "revenge", "injury", "protection", "torrent", "riposte", "revenant" };

        // 创建筛选控件，无返回值。panel 为 BindingMap 筛选板，toggle 为 GameButton 入口，caption 为 GameText 标题。
        // locale 为 ILocaleService 文案，windows 为 WindowCoordinator 窗口栈，refreshRoster 为 Action 刷新回调。
        // overlay 与 defaultSort 分别为 string 窗口键和初始排序，sortKeys 为 string[] 可用排序。
        // toolbarPower 为 Image 战力图标，enabledSets 为 string[] 可选套装。
        public RosterFilterControls(BindingMap panel, GameButton toggle, GameText caption, ILocaleService locale,
            WindowCoordinator windows, Action refreshRoster, string overlay, string defaultSort, string[] sortKeys, Image toolbarPower=null,
            string[] enabledSets=null)
        {
            this.panel=panel;
            this.toggle=toggle;
            this.caption=caption;
            this.locale=locale;
            this.windows=windows;
            this.refreshRoster=refreshRoster;
            this.overlay=overlay;
            this.sortKeys=sortKeys;
            this.defaultSort=defaultSort;
            this.toolbarPower=toolbarPower;
            if(toolbarPower)toolbarPower.sprite=panel.Require<Image>("powerIcon").sprite;
            toolbarAlignment=caption.alignment;
            this.enabledSets=new HashSet<string>(enabledSets ?? new[]{"speed","critical"},StringComparer.Ordinal);
            RestoreSort();
        }

        // 无参数，无返回值。新建与重置沿用手动首次选择同一排序项的默认方向。
        private void RestoreSort()
        {
            sort = defaultSort;
            ascending = sort == "name";
        }

        public void ConfigureSets(IReadOnlyList<string> ids, Func<string, Sprite> icon)
        {
            catalogSets = ids ?? throw new ArgumentNullException(nameof(ids));
            setIcon = icon ?? throw new ArgumentNullException(nameof(icon));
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
            locale.TextChanged += DrawToolbar;
            scope.Add(() =>
            {
                locale.TextChanged -= DrawToolbar;
                if(caption)caption.color=IdleCaptionColor;
            });
        }

        public bool Compact { get; private set; }

        public void SetCompact(bool value) => Compact = value;

        // 无参数，无返回值。恢复入口的排序、筛选和展开状态，重新绘制工具栏。
        public void Reset()
        {
            selections.Clear();equippedSets.Clear();hideMax=false;Compact=false;
            RestoreSort();
            DrawToolbar();
        }

        public void Close() => windows.CloseOverlay(overlay);

        private void Open(BindingScope scope)
        {
            RestoreAbilityMain();
            panel.transform.SetAsLastSibling();
            panels.OpenScoped(panel.gameObject, scope);
            // A shared formation may be nested before later page-owned artwork.
            // Raise this existing modal only after OpenScoped has enabled it;
            // keep its original BindingMap hierarchy and the same close scope.
            var owner=panel.transform.parent.GetComponentInParent<Canvas>();
            if(owner)
            {
                var layer=panel.GetComponent<Canvas>();if(!layer)layer=panel.gameObject.AddComponent<Canvas>();
                layer.overrideSorting=true;layer.sortingLayerID=owner.sortingLayerID;
                layer.sortingOrder=owner.sortingOrder+1;layer.worldCamera=owner.worldCamera;
                var input=panel.GetComponent<GraphicRaycaster>();if(!input)input=panel.gameObject.AddComponent<GraphicRaycaster>();input.enabled=true;
            }
            var options = new UIPanelBase.Panels(scope.Token);
            foreach(string group in new[]{"enhance","weaken","general"})
                if(!effectPlates.ContainsKey(group))effectPlates.Add(group,panel.Require<GameButton>("show_"+group).image.sprite);
            void PaintEffectTrigger(string active)
            {
                if(!panel)return;
                var white=panel.Require<Image>("sort_"+sortKeys[0]+"_on").sprite;
                foreach(string group in new[]{"enhance","weaken","general"})
                {
                    bool selected=group==active;
                    var button=panel.Require<GameButton>("show_"+group);
                    button.image.sprite=selected?white:effectPlates[group];
                    button.image.overrideSprite=null;
                    panel.Require<GameText>("effectName_"+group).color=selected?Color.black:NativeIdleInk;
                    panel.Require<Image>("effectBadge_"+group).color=selected?Color.black:Color.white;
                    panel.Require<GameText>("count_"+group).color=selected?Color.white:new Color32(21,36,45,255);
                }
            }
            PaintEffectTrigger(null);
            scope.Add(()=>PaintEffectTrigger(null));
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
                    if(!item.Require<GameButton>("button").interactable)continue;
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
            var abilityList=panel.Require<GameObject>("abilityList");
            var abilityToggle=panel.Require<GameButton>("showAbility");
            bool inlineAbility=!abilityToggle.gameObject.activeSelf && abilityList.activeSelf;
            if(!inlineAbility) abilityList.SetActive(false);
            Listen(scope,abilityToggle,()=>
            {
                _ = options.SetVisibleAsync(effectList,false);
                _ = options.SetVisibleAsync(setList,false);
                PaintEffectTrigger(null);
                bool visible=!options.IsOpen(abilityList);
                if(visible&&!inlineAbility)HideMainForAbility(abilityList.transform);
                else RestoreAbilityMain();
                _ = options.SetVisibleAsync(abilityList,visible);
            });
            RosterSetChoices choices = null;
            void SelectSet(string id)
            {
                if (id == null) equippedSets.Clear();
                else if (!equippedSets.Add(id)) equippedSets.Remove(id);
                DrawSet();
                Refresh();
            }
            void DrawSet()
            {
                panel.Require<GameText>("setCaption").text=equippedSets.Count==0?locale.Resolve(LabelPrefix+"chooseSet"):
                    choices!=null && equippedSets.Count>1 ? GameText.Format(locale,LabelPrefix+"set.selectedCount",equippedSets.Count) :
                    string.Join(", ",equippedSets.Select(key=>locale.Resolve(LabelPrefix+"set."+key)));
                panel.Require<Image>("setBadge").enabled=equippedSets.Count==0;
                if (choices != null) { choices.Draw(equippedSets.Contains); return; }
                panel.Require<Image>("setAllSelected").enabled=equippedSets.Count==0;
                foreach(string key in new[]{"all"}.Concat(SetKeys))
                    panel.Require<Image>("setCheck."+key).enabled=key=="all"?equippedSets.Count==0:equippedSets.Contains(key);
            }
            Listen(scope,panel.Require<GameButton>("resetSet"),()=>SelectSet(null));
            if(panel.Require<GameButton>("chooseSet").gameObject.activeSelf)
            {
                Listen(scope,panel.Require<GameButton>("chooseSet"),()=>{PaintEffectTrigger(null);_ = options.SetVisibleAsync(effectList,false);if(!inlineAbility)_ = options.SetVisibleAsync(abilityList,false); _ = options.SetVisibleAsync(setList,!options.IsOpen(setList));});
                if (catalogSets != null)
                    choices = new RosterSetChoices(setList, scope, locale, catalogSets, setIcon, SelectSet);
                else
                {
                    foreach(string key in new[]{"all"}.Concat(SetKeys))
                    {
                        var button=panel.Require<GameButton>("set."+key);
                        button.interactable=key=="all" || enabledSets.Contains(key);
                        if(button.interactable) Listen(scope,button,()=>SelectSet(key=="all"?null:key));
                    }
                }
            }
            DrawSet();
            foreach (var group in new[] { "enhance", "weaken", "general" })
            {
                Listen(scope, panel.Require<GameButton>("show_" + group), () =>
                {
                    _ = options.SetVisibleAsync(setList,false);
                    if(!inlineAbility)_ = options.SetVisibleAsync(abilityList,false);
                    bool alreadyOpen = options.IsOpen(effectList) && panel.Require<BindingMap>(group).gameObject.activeSelf;
                    foreach (var item in new[] { "enhance", "weaken", "general" })
                        panel.Require<BindingMap>(item).gameObject.SetActive(item == group);
                    PaintEffectTrigger(alreadyOpen?null:group);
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
            void PaintCompact()
            {
                compactCheck.enabled=Compact;
                panel.Require<GameObject>("compactOff").SetActive(!Compact);
                panel.Require<GameObject>("compactOn").SetActive(Compact);
            }
            PaintCompact();
            Listen(scope, panel.Require<GameButton>("compact"), () =>
            {
                Compact = !Compact;
                PaintCompact();
                Refresh();
            });
            var supported=sortKeys.Select(key=>panel.Require<GameButton>("sort_"+key)).ToHashSet();
            foreach(var button in panel.Require<RectTransform>("sortOptions").GetComponentsInChildren<GameButton>(true))
            {
                if(button==abilityToggle)continue;
                button.interactable=supported.Contains(button);
                var label=button.GetComponentInChildren<GameText>(true);
                if(label && !button.interactable)label.color=new Color32(126,149,166,255);
                if(!button.interactable)
                    foreach(var image in button.GetComponentsInChildren<Image>(true))
                    {
                        var ink=image.color;
                        image.color=new Color(126f/255f,149f/255f,166f/255f,ink.a);
                    }
            }
            foreach (var key in sortKeys)
            {
                Listen(scope, panel.Require<GameButton>("sort_" + key), () =>
                {
                    ascending = key == sort ? !ascending : key == "name";
                    sort = key;
                    bool closeAbility=!inlineAbility&&options.IsOpen(abilityList);
                    if(!inlineAbility&&!closeAbility)_ = options.SetVisibleAsync(abilityList,false);
                    DrawSort();
                    Refresh();
                    if(closeAbility)Close();
                });
            }
            DrawSort();
        }

        private void HideMainForAbility(Transform ability)
        {
            RestoreAbilityMain();
            // Keep the saved popup anchors and the root's outside-dismiss surface.
            // Only branches outside its ancestry disappear; inline potion sorting never enters here.
            var branch=ability;
            for(var ancestor=branch.parent;ancestor&&ancestor!=panel.transform;ancestor=ancestor.parent)
            {
                foreach(Transform sibling in ancestor)
                {
                    if(sibling==branch)continue;
                    abilityHidden.Add((sibling.gameObject,sibling.gameObject.activeSelf));
                    sibling.gameObject.SetActive(false);
                }
                if(ancestor.TryGetComponent<Graphic>(out var graphic))
                {
                    abilityGraphics.Add((graphic,graphic.enabled));
                    graphic.enabled=false;
                }
                branch=ancestor;
            }
        }

        private void RestoreAbilityMain()
        {
            foreach(var item in abilityHidden)if(item.target)item.target.SetActive(item.active);
            foreach(var item in abilityGraphics)if(item.target)item.target.enabled=item.enabled;
            abilityHidden.Clear();abilityGraphics.Clear();
        }

        public bool Matches(string element, string role, int level, int stars, string[] effects, int levelCap=60)
        {
            return (!hideMax || level < levelCap) && Accept("element",element) && Accept("class",role) &&
                Accept("rarity", stars.ToString(System.Globalization.CultureInfo.InvariantCulture)) &&
                AcceptEffect("enhance",effects) && AcceptEffect("weaken",effects) && AcceptEffect("general",effects);
        }

        public bool AcceptSets(IEnumerable<string> activeSets) => equippedSets.Count==0 ||
            activeSets!=null && equippedSets.Overlaps(activeSets);

        private bool Accept(string group, string value) => !selections.TryGetValue(group, out var set) || set.Count == 0 || set.Contains(value);
        private bool AcceptEffect(string group, string[] values) => !selections.TryGetValue(group, out var set) || set.Count == 0 ||
            MatchesSelectedEffect(set, values);

        private static bool MatchesSelectedEffect(HashSet<string> selected, string[] values) =>
            values != null && (selected.Overlaps(values) ||
                // A computed shield grants Barrier. A counter buff enables counters, but a passive counter grants no buff.
                (selected.Contains("status_Barrier") && Array.IndexOf(values, "effect_barrier") >= 0) ||
                (selected.Contains("effect_counter") && Array.IndexOf(values, "status_Counter") >= 0));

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
                bool effect=group is "enhance" or "weaken" or "general";
                if(effect)item.Require<Image>("check").enabled=active;
                label.color = !item.Require<GameButton>("button").interactable?new Color32(126,149,166,255):
                    active&&!effect ? new Color32(25, 34, 43, 255) : Color.white;
                if(group=="rarity"&&key!="all")item.Require<Image>("icon").color=label.color;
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
            caption.text = sort=="power"?locale.Resolve(LabelPrefix+"ability")+":":locale.Resolve(LabelPrefix + sort);
            caption.color = selections.Values.Any(items => items.Count > 0) || hideMax || equippedSets.Count>0 ? Mist : IdleCaptionColor;
            if (toolbarPower)
            {
                toolbarPower.enabled = sort=="power";
                toolbarPower.color = caption.color;
                caption.alignment=sort=="power"?TMPro.TextAlignmentOptions.MidlineLeft:toolbarAlignment;
                if(toolbarPower.enabled)PlaceCaptionIcon(caption,toolbarPower);
            }
        }

        private static readonly Color Mist = new Color32(130, 210, 255, 255);
        private static readonly Color NativeIdleInk = new Color32(255,255,255,127);

        private static void PlaceCaptionIcon(GameText label,Image icon)
        {
            // filter_sorting.csb icon_cp: 40 source pixels at scale .65, design scale 1.5.
            const float side=39,gap=6;
            var rect=icon.rectTransform;var parent=(RectTransform)rect.parent;
            if(parent.TryGetComponent<CaptionIconLayout>(out var owner)&&owner.Owns(icon))
            {owner.Configure(label,icon);return;}
            // Open can run before the inactive label has generated its new mesh. Measure the
            // requested string instead of relying on the previous frame's textBounds.
            float width=label.GetPreferredValues(label.text,float.PositiveInfinity,float.PositiveInfinity).x;
            var end=parent.InverseTransformPoint(label.transform.TransformPoint(new Vector3(label.rectTransform.rect.xMin+label.margin.x+width,label.rectTransform.rect.center.y,0)));
            rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);rect.pivot=new Vector2(.5f,.5f);
            rect.sizeDelta=new Vector2(side,side);
            // Native icon_cp is a caption-following graphic, not clipped content. Clamping
            // its transparent quad inside the narrow toolbar moves it over the colon.
            rect.anchoredPosition=new Vector2(end.x+gap+side*.5f,end.y);
        }

        private void DrawSort()
        {
            var abilityKeys=new[]{"power","attack","defense","health","speed","critChance","critDamage","effectiveness","resistance"};
            bool ability=abilityKeys.Contains(sort);
            panel.Require<Image>("abilityOn").enabled=ability;
            var abilityCaption=panel.Require<GameText>("abilityCaption");
            abilityCaption.text=locale.Resolve(LabelPrefix+"ability")+(ability?":"+(sort=="power"?"":" "+locale.Resolve(LabelPrefix+sort)):"");
            abilityCaption.color=ability?new Color32(25,34,43,255):NativeIdleInk;
            var abilityPower=panel.Require<Image>("abilityPower");
            abilityPower.enabled=sort=="power";abilityPower.color=abilityCaption.color;
            if(abilityPower.enabled)PlaceCaptionIcon(abilityCaption,abilityPower);
            foreach (var key in sortKeys)
            {
                bool active = key == sort;
                panel.Require<Image>("sort_" + key + "_on").enabled = active;
                panel.Require<GameText>("sort_" + key + "_label").color = active ? new Color32(25, 34, 43, 255) :
                    abilityKeys.Contains(key)?Color.white:NativeIdleInk;
                if(key=="power") panel.Require<Image>("powerIcon").color=active?new Color32(25,34,43,255):Color.white;
                if(abilityKeys.Contains(key))panel.Require<Image>("sort_"+key+"_icon").color=active?new Color32(25,34,43,255):Color.white;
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
