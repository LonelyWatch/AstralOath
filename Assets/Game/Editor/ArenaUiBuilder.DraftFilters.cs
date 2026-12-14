using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string FilterLabelPrefix = "arena.draft.filter.";
        private const string FilterCatalogPath = "Assets/Game/Modules/BattleScene/Configs/battle-catalog.json";
        private static readonly Color FilterMuted = new Color32(126, 149, 166, 255);
        private static Sprite FilterSprite(string name) => DraftSprite("Filters/" + name);
        private const string RosterFilterPath = Common + "Prefab/HeroRosterFilter.prefab";

        private static BindingMap NestedRosterFilter(RectTransform parent, bool formation, bool inlineAbility=false)
        {
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(RosterFilterPath)) Save(BuildRosterFilterPrefab(), RosterFilterPath);
            EnsureRosterSortSource();
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(RosterFilterPath),parent);
            var map=instance.GetComponent<BindingMap>();
            if (formation)
            {
                var panel=map.Require<RectTransform>("panel");
                Place(panel,.185f,.176f,.77f,.59f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(panel);
            }
            var unavailable=map.Require<GameObject>("draft.sets");
            unavailable.SetActive(!formation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(unavailable);
            foreach (var key in new[] {"chooseSet","resetSet"})
            {
                var item=map.Require<GameButton>(key).gameObject;
                item.SetActive(formation);
                PrefabUtility.RecordPrefabInstancePropertyModifications(item);
            }
            if(inlineAbility)
            {
                var abilities=map.Require<GameObject>("abilityList");
                Place((RectTransform)abilities.transform,0,0,1,1);
                abilities.SetActive(true);
                map.Require<Image>("abilityPlate").enabled=false;
                map.Require<GameButton>("showAbility").gameObject.SetActive(false);
                foreach(string key in new[]{"attack","defense","health","speed","critChance","critDamage","effectiveness","resistance"})
                {
                    var hidden=map.Require<GameButton>("sort_"+key).gameObject;
                    hidden.SetActive(false);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(hidden);
                }
                foreach(var item in new Object[]{abilities,abilities.transform,map.Require<Image>("abilityPlate"),map.Require<GameButton>("showAbility").gameObject})
                    PrefabUtility.RecordPrefabInstancePropertyModifications(item);
            }
            var panelLayout=ConfigureRosterPanel(map,RosterPanelLayout.PanelProfile.Default);
            panelLayout.SetFormation(formation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(panelLayout);
            instance.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            return map;
        }

        private static void BuildDraftFilters(RectTransform root, RectTransform pool, List<(string, Object)> refs)
        {
            var toggle = FilterButton(Area(pool, "Open roster filters", .042f, .071f, .465f, .062f));
            Picture((RectTransform)toggle.transform, "Filter icon", Art("_sorting2"), .052f, .18f, .18f, .64f, true);
            refs.Add(("openRosterFilters", toggle));
            refs.Add(("rosterFilterLabel", FilterText((RectTransform)toggle.transform, "Active sorting", "level", 21, .255f, 0, .69f, 1)));
            var empty = FilterText(pool, "No matching heroes", "empty", 25, .055f, .20f, .89f, .075f,
                FilterMuted, TextAlignmentOptions.Center);
            empty.gameObject.SetActive(false);
            refs.Add(("rosterEmpty", empty.gameObject));

            refs.Add(("rosterFilters",NestedRosterFilter(root,false).gameObject));
        }

        private static GameObject BuildRosterFilterPrefab()
        {
            var catalog=ReadDraftFilterCatalog();
            var statusIcons=RosterStatusIcons();
            var sourceChoices=RosterFilterChoices();
            var availableEffects=catalog.effects.Select(EffectFilterKey).Where(key=>key!=null).ToHashSet(StringComparer.Ordinal);
            var sourceEffectKeys=sourceChoices.Select(row=>row.key).ToHashSet(StringComparer.Ordinal);
            var overlay=Root("HeroRosterFilter");
            var outside = Button(Area(overlay, "Dismiss roster filters", 0, 0, 1, 1), null, Color.clear);
            outside.transition = Selectable.Transition.None;
            var panel = Area(overlay, "Native roster filter panel", .015f, .136f, .94f, .566f);
            PaintFilterPanel(panel);
            var controls = new List<(string, Object)> { ("close", outside), ("panel",panel) };

            FilterHeading(panel, "set", .021f, .034f, .276f);
            var unavailable=Area(panel,"Draft equipment unavailable",0,0,1,1);
            controls.Add(("draft.sets",unavailable.gameObject));
            var equipment = FilterText(unavailable, "Equipment availability", "unavailable", 23, .032f, .124f, .24f, .093f, FilterMuted);
            var equipmentPlate = Picture(unavailable, "Equipment filter disabled", FilterSprite("_btn_small_black"), .020f, .122f, .28f, .098f);
            equipmentPlate.type = Image.Type.Sliced;
            equipment.transform.SetAsLastSibling();
            var chooseSet=FilterButton(Area(panel,"Equipment sets",.020f,.122f,.28f,.098f));
            controls.Add(("chooseSet",chooseSet));
            controls.Add(("setBadge",Picture((RectTransform)chooseSet.transform,"All set symbol",Art("icon_menu_all"),.014f,0,.13f,1,true)));
            var setCaption=FilterText((RectTransform)chooseSet.transform,"Set selection","chooseSet",25,.142f,0,.81f,1);
            setCaption.color=new Color32(255,255,255,127);setCaption.fontStyle=FontStyles.Normal;
            controls.Add(("setCaption",setCaption));
            var resetSet=FilterButton(Area(panel,"Reset equipment sets",.255f,.026f,.044f,.078f));
            Picture((RectTransform)resetSet.transform,"Reset graphic",FilterSprite("icon_menu_reset"),.21f,.19f,.58f,.62f,true);
            controls.Add(("resetSet",resetSet));
            FilterHeading(panel, "effect", .021f, .266f, .276f);
            var reset = FilterButton(Area(panel, "Reset skill filters", .255f, .257f, .044f, .078f));
            Picture((RectTransform)reset.transform, "Reset graphic", FilterSprite("icon_menu_reset"), .21f, .19f, .58f, .62f, true);
            controls.Add(("resetEffects", reset));

            string[] groups = { "enhance", "weaken", "general" };
            for (int index = 0; index < groups.Length; index++)
            {
                string group = groups[index];
                var button = FilterButton(Area(panel, "Skill group " + group, .020f, .362f + index * .111f, .28f, .103f));
                var row = (RectTransform)button.transform;
                var badge = Picture(row, "Effect count plate", Art("_btn_small_white"), .035f, .19f, .082f, .62f);
                badge.type = Image.Type.Sliced;
                controls.Add(("effectBadge_"+group,badge));
                controls.Add(("show_" + group, button));
                controls.Add(("count_" + group, Text(row, "Effect count", null, 19, .034f, .08f, .085f, .84f,
                    new Color32(21, 36, 45, 255), TextAlignmentOptions.Center)));
                var effectName=FilterText(row,"Effect name",group,25,.142f,0,.79f,1,new Color32(255,255,255,127));
                effectName.fontStyle=FontStyles.Normal;
                controls.Add(("effectName_"+group,effectName));
            }

            BuildAttributeOptions("element", .037f, new[] { "fire", "ice", "wind", "light", "dark" },
                new[] { "cm_icon_profire", "cm_icon_proice", "cm_icon_prowind", "cm_icon_prolight", "cm_icon_prodark" });
            BuildAttributeOptions("class", .265f, new[] { "warrior", "knight", "thief", "ranger", "mage", "soul_weaver" },
                new[] { "icon_menu_warrior", "icon_menu_roleknight", "icon_menu_roleassassin", "icon_menu_ranger", "icon_menu_rolemage", "icon_menu_rolremanauser" });
            BuildAttributeOptions("rarity", .493f, new[] { "6", "5", "4", "3", "2" }, null);

            NativeRule(panel, "Options divider", .019f, .752f, .714f, .014f, new Color(1, 1, 1, .20f), "_bar_5");
            var max = Button(Area(panel, "Hide max level toggle", .028f, .795f, .224f, .063f), null, Color.clear);
            var maxRow = (RectTransform)max.transform;
            var maxMark = FilterCheckbox(maxRow, "hideMax", Color.white);
            controls.Add(("hideMax", max));
            controls.Add(("hideMaxCheck", maxMark));
            DisabledToggle("onlyLocked","Lock filter unavailable","owned",.269f,.795f,.226f);
            DisabledToggle("hideBond15","Friendship filter unavailable","bond15",.505f,.795f,.225f);
            DisabledToggle("sameGroup","Unavailable account filters","sameGroup",.028f,.895f,.42f);

            var sortDivider = Area(panel, "Sort column divider", .749f, .042f, 0, .917f);
            sortDivider.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 1.5f);
            Paint(sortDivider, null, new Color32(167, 190, 208, 75));
            var sortArea=Area(panel,"Sort choices",0,0,1,1);
            controls.Add(("sortOptions",sortArea));
            string[] sort = { "stars", "level", "name", "bond", "imprint", "acquired" };
            for (int index = 0; index < sort.Length; index++)
            {
                var key = sort[index];
                var choice=BuildSort(key,.765f,.033f+index*.108f,.217f,.095f,26,sortArea);
                if(key is "bond" or "imprint")
                {
                    choice.name=global::AstralOath.Client.Core.NodeLabel.Format("Unavailable sort "+key);
                    choice.interactable=false;
                    choice.GetComponentInChildren<GameText>().color=FilterMuted;
                }
            }
            var abilityToggle=Button(Area(sortArea,"Ability sort choices",.765f,.681f,.217f,.095f),null,Color.clear);
            abilityToggle.transition=Selectable.Transition.None;
            var abilityOn=Picture((RectTransform)abilityToggle.transform,"Selected ability",Art("_btn_small_white"),0,0,1,1);
            abilityOn.type=Image.Type.Sliced;abilityOn.enabled=false;
            var abilityCaption=FilterText((RectTransform)abilityToggle.transform,"Ability heading","ability",26,.05f,0,.84f,1);
            var abilityPower=Picture((RectTransform)abilityToggle.transform,"AbilityPowerIcon",FilterSprite("FilterCombat"),.45f,.12f,.15f,.76f,true);
            abilityPower.enabled=false;
            controls.Add(("showAbility",abilityToggle));
            controls.Add(("abilityOn",abilityOn));controls.Add(("abilityCaption",abilityCaption));
            controls.Add(("abilityPower",abilityPower));
            var abilities=Area(sortArea,"Attribute sorts",.747f,-.005f,.283f,1.085f);
            var abilityPlate=RosterPopupFrame(abilities,"Ability frame");
            controls.Add(("abilityPlate",abilityPlate));
            controls.Add(("abilityList",abilities.gameObject));
            string[] abilityKeys={"power","attack","defense","health","speed","critChance","critDamage","effectiveness","resistance"};
            for(int i=0;i<abilityKeys.Length;i++)
                BuildSort(abilityKeys[i],.035f,.028f+i*.1042f,.93f,.1042f,32,abilities);
            abilities.gameObject.SetActive(false);
            BuildCompactToggle(panel,controls);

            var effects = Area(panel, "Skill effect choices", .318f, .144f, .372f, .758f);
            RosterPopupFrame(effects,"Effects frame");
            controls.Add(("effectList", effects.gameObject));
            var effectLabels = catalog.messages.ToDictionary(row => row.key, row => row.zhCn, StringComparer.Ordinal);
            foreach (var group in groups)
            {
                var effectGroup = Area(effects, "Effect group " + group, 0, 0, 1, 1);
                var list = Scroll(effectGroup, "Effect list", .022f, .025f, .96f, .97f);
                var column = list.content.GetComponent<VerticalLayoutGroup>();
                Object.DestroyImmediate(column);
                var grid = list.content.gameObject.AddComponent<GridLayoutGroup>();
                grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                grid.constraintCount = group=="general"?2:4;
                grid.cellSize = group=="general"?new Vector2(300,82.5f):new Vector2(151.5f,84);
                grid.spacing = Vector2.zero;
                BuildRosterEffectChoice(list.content,"all",labels["arena.filter.all"],null,group=="general");
                foreach(var row in sourceChoices.Where(row=>row.group==group).OrderBy(row=>row.order))
                {
                    var icon=string.IsNullOrEmpty(row.icon)?null:FilterSprite("Effects/"+row.icon);
                    BuildRosterEffectChoice(list.content,row.key,labels[row.labelKey],icon,group=="general");
                    var choice=list.content.GetChild(list.content.childCount-1).GetComponent<BindingMap>();
                    RosterEffectAvailability(choice,!row.key.StartsWith("native_",StringComparison.Ordinal)&&availableEffects.Contains(row.key));
                }
                // Preserve already available project filters absent from this source release after all
                // native slots, rather than hiding controls used by existing real filtering flows.
                IEnumerable<string> visible=CollectEffectKeys(catalog,group).Where(key=>!sourceEffectKeys.Contains(key));
                foreach (string key in visible)
                {
                    string label;
                    if (key.StartsWith("status_", StringComparison.Ordinal))
                    {
                        string status = key.Substring(7);
                        label = effectLabels.TryGetValue("battle.status." + status.ToLowerInvariant() + ".name", out string translated)
                            ? translated : status;
                    }
                    else label = labels[FilterLabelPrefix + key];
                    statusIcons.TryGetValue(key,out var icon);
                    BuildRosterEffectChoice(list.content,key,label,icon,group=="general");
                    var choice=list.content.GetChild(list.content.childCount-1).GetComponent<BindingMap>();
                    RosterEffectAvailability(choice,true);
                }
                Bind(effectGroup, ("options", list.content));
                controls.Add((group, effectGroup.GetComponent<BindingMap>()));
                effectGroup.gameObject.SetActive(false);
            }
            effects.gameObject.SetActive(false);
            var sets=BuildRosterSetChoices(panel,controls);
            controls.Add(("sets",sets.gameObject));
            sets.gameObject.SetActive(false);
            Bind(overlay, controls.ToArray());
            ConfigureRosterPanel(overlay.GetComponent<BindingMap>(),RosterPanelLayout.PanelProfile.Default);
            return overlay.gameObject;

            void DisabledToggle(string key,string name,string label,float x,float y,float width)
            {
                var button=Button(Area(panel,name,x,y,width,.063f),null,Color.clear);
                button.interactable=false;
                FilterCheckbox((RectTransform)button.transform,label,FilterMuted).enabled=false;
                controls.Add((key,button));
            }

            void BuildAttributeOptions(string key, float y, string[] options, string[] icons)
            {
                var area = Area(panel, "Filter " + key, .318f, y, .412f, .208f);
                var shade=PaintRosterHeading(area,0,.10f,.53f);
                var heading=FilterText(area,"Filter group heading",key,24,0,0,.90f,.37f,new Color32(180,180,180,255));
                PlaceFilterHeading(heading,shade,9);
                var row = Area(area, "Options", 0, .435f, 1, .54f);
                const float cell = .135f, gap = .009f;
                BuildRosterTraitChoice(row, "all", labels["arena.filter.all"], null, 0, 0, cell, 1, key=="rarity");
                for (int i = 0; i < options.Length; i++)
                    BuildRosterTraitChoice(row, options[i], icons == null ? options[i] : null,
                        icons == null ? FilterSprite("FilterWhiteStar") : FilterSprite(icons[i]), (i + 1) * (cell + gap), 0, cell, 1, key=="rarity");
                Bind(area, ("options", row));
                controls.Add((key, area.GetComponent<BindingMap>()));
            }

            GameButton BuildSort(string key, float x, float y, float w, float h, int fontSize,RectTransform host)
            {
                var row = Area(host, "Sort " + key, x, y, w, h);
                string prefix = "sort_" + key;
                var button = Button(row, null, Color.clear);
                button.transition=Selectable.Transition.None;
                var selected = Picture(row, "Selected", Art("_btn_small_white"), 0, 0, 1, 1);
                selected.type = Image.Type.Sliced;
                selected.enabled=false;
                controls.Add((prefix, button));
                controls.Add((prefix + "_on", selected));
                string stat=key switch {"attack"=>"att","defense"=>"def","health"=>"max_hp","speed"=>"speed",
                    "critChance"=>"cri","critDamage"=>"cri_dmg","effectiveness"=>"acc","resistance"=>"res",_=>null};
                bool hasIcon=stat!=null || key=="power";
                string title=key switch {"power"=>"combatPower","attack"=>"attackValue","defense"=>"defenseValue","health"=>"healthValue",_=>key};
                var name=FilterText(row,"Sort name",title,fontSize,hasIcon ? .21f : .05f,0,hasIcon ? .47f : .67f,1);
                controls.Add((prefix + "_label",name));
                if(hasIcon)
                {
                    var icon=Picture(row,"Sort attribute icon",stat==null?FilterSprite("FilterCombat"):InventoryArt("Equipment/cm_icon_stat_"+stat),.045f,.16f,.13f,.68f,true);
                    controls.Add((prefix+"_icon",icon));
                    if(key=="power")controls.Add(("powerIcon",icon));
                }
                var up=Picture(row, "Ascending", Art("cm_btn_sorting_up"), .69f, .14f, .25f, .72f, true);
                var down=Picture(row, "Descending", Art("cm_btn_sorting_down"), .69f, .14f, .25f, .72f, true);
                up.enabled=down.enabled=false;
                controls.Add((prefix + "_up",up));controls.Add((prefix + "_down",down));
                PlaceRosterSortRow(row,key);
                return button;
            }
        }

        private static void PaintFilterPanel(RectTransform panel)
        {
            var hit = Paint(panel, null, Color.clear, true);
            hit.canvasRenderer.cullTransparentMesh = false;
            var background = Area(panel, "Native filter gradient and frame", 0, 0, 1, 1);
            // The CSB texture has a soft shadow beyond its visible frame: left/right 34,
            // bottom 37, top 31 native pixels. Keep those margins outside the control area.
            const float designScale = 1.5f;
            background.offsetMin = new Vector2(-34f, -37f) * designScale;
            background.offsetMax = new Vector2(34f, 31f) * designScale;
            var image = Paint(background, FilterSprite("filter_main_bg"), Color.white, sliced: true);
            image.pixelsPerUnitMultiplier = 1f / designScale;
        }

        private static GameButton FilterButton(RectTransform rect)
        {
            var button = Button(rect, FilterSprite("_btn_small_black"), Color.white);
            PressSprites(button, FilterSprite("_btn_small_black"), FilterSprite("_btn_small_black_p"));
            return button;
        }

        private static GameText FilterText(RectTransform parent, string name, string key, int size, float x, float y, float w, float h,
            Color? color = null, TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft) =>
            Text(parent, name, FilterLabelPrefix + key, size, x, y, w, h, color, alignment);

        private static void FilterHeading(RectTransform parent, string key, float x, float y, float w)
        {
            var shade=PaintRosterHeading(parent,x,y+.024f,w*.82f);
            var heading=FilterText(parent,"Filter group heading",key,24,x+.004f,y,w,.11f,new Color32(180,180,180,255));
            PlaceFilterHeading(heading,shade,key=="effect"?12:9);
        }

        // Equipment's separately authored compact filter keeps its existing proportions and ink.
        private static void PaintFilterHeadingShade(RectTransform parent,float x,float y,float w,float h)
        {
            Paint(Area(parent,"Heading shade",x,y,w,h),FilterSprite("filter_img_deco"),
                new Color32(255,255,255,25),sliced:true);
        }

        private static Image PaintRosterHeading(RectTransform parent,float x,float y,float w)
        {
            var rect=Area(parent,"Heading shade",x,y,w,0);
            rect.pivot=new Vector2(.5f,1);
            rect.sizeDelta=new Vector2(rect.sizeDelta.x,25.5f);
            rect.anchoredPosition=new Vector2(rect.anchoredPosition.x,0);
            var image=Paint(rect, FilterSprite("filter_img_deco"),
                new Color32(255, 255, 255, 25), sliced: true);
            SourceOverlay.Apply(image);
            return image;
        }

        private static void PlaceFilterHeading(GameText heading,Image shade,float above)
        {
            var rect=heading.rectTransform;
            float top=shade.rectTransform.anchorMax.y;
            rect.anchorMin=new Vector2(rect.anchorMin.x,top);
            rect.anchorMax=new Vector2(rect.anchorMax.x,top);
            rect.pivot=new Vector2(rect.pivot.x,.5f);
            rect.sizeDelta=new Vector2(rect.sizeDelta.x,26.13f);
            rect.anchoredPosition=new Vector2(rect.anchoredPosition.x,above-12.75f);
        }

        private static Image FilterCheckbox(RectTransform row, string key, Color color)
        {
            Picture(row, "Checkbox", FilterSprite("easy_setting_checkbg"), .02f, .10f, .093f, .80f, true);
            FilterText(row, "Checkbox label", key, 22, .135f, 0, .85f, 1, color);
            return Picture(row, "Checkmark", CommonArt("cm_checkicon2"), .02f, .10f, .093f, .80f, true);
        }

        private static void BuildCompactToggle(RectTransform panel,List<(string,Object)> controls)
        {
            // filter_toggle_item.csb: 266x62 root. Right/bottom anchored, not a checkbox.
            var row=Area(panel,"Compact roster toggle",.999f,1,0,0);
            row.pivot=new Vector2(1,0);row.sizeDelta=new Vector2(399,93);row.anchoredPosition=Vector2.zero;
            var button=Button(row,null,Color.clear);button.transition=Selectable.Transition.None;
            controls.Add(("compact",button));
            Image Source(RectTransform host,string name,Sprite sprite,Vector2 position,Vector2 size,Vector2 pivot,Color color)
            {
                var image=Picture(host,name,sprite,0,0,0,0);var rect=image.rectTransform;
                rect.anchorMin=rect.anchorMax=Vector2.zero;rect.pivot=pivot;
                rect.sizeDelta=size*1.5f;rect.anchoredPosition=position*1.5f;image.color=color;
                if(sprite.border!=Vector4.zero){image.type=Image.Type.Sliced;image.pixelsPerUnitMultiplier=2f/3f;}
                SourceOverlay.Apply(image);return image;
            }
            foreach(bool on in new[]{false,true})
            {
                var state=Area(row,on?"CompactOn":"CompactOff",0,0,1,1);
                Source(state,"ToggleBack",FilterSprite("FilterToggle"),new Vector2(181,27),new Vector2(85,40),new Vector2(0,.5f),
                    on?new Color32(107,193,27,255):new Color32(136,136,136,127));
                var mark=Source(state,"ToggleMark",FilterSprite(on?"FilterToggleOn":"FilterToggleOff"),
                    new Vector2(on?272:181,29),Vector2.one*(on?52:40),new Vector2(on?1:0,.5f),Color.white);
                controls.Add((on?"compactOn":"compactOff",state.gameObject));
                if(on)controls.Add(("compactCheck",mark));
                state.gameObject.SetActive(!on);
            }
            Source(row,"CompactShade",FilterSprite("filter_img_deco"),new Vector2(0,27),new Vector2(157,17),new Vector2(0,.5f),new Color32(255,255,255,25));
            var label=FilterText(row,"CompactCaption","compact",27,0,0,0,0,new Color32(166,204,210,255));
            label.rectTransform.anchorMin=label.rectTransform.anchorMax=Vector2.zero;label.rectTransform.pivot=new Vector2(0,.5f);
            label.rectTransform.sizeDelta=new Vector2(159,26)*1.5f;label.rectTransform.anchoredPosition=new Vector2(0,33)*1.5f;
            label.fontStyle=FontStyles.Normal;
        }

        private static void BuildFilterChoice(RectTransform group, string key, string name, Sprite icon,
            float x, float y, float w, float h)
        {
            var choice = Area(group, key, x, y, w, h);
            var button = FilterButton(choice);
            var selection = Picture(choice, "Selected filter state", Art("_btn_small_white"), 0, 0, 1, 1);
            selection.type = Image.Type.Sliced;
            bool numericGrade = icon && name != null;
            Image symbol=null;
            if (icon) symbol=Picture(choice, "Filter choice icon", icon, numericGrade ? .315f : .17f,
                numericGrade ? .34f : .13f,numericGrade ? .20f : .66f,numericGrade ? .32f : .74f,true);
            var label = Text(choice, "Filter option", null, 23, numericGrade ? .50f : .035f, 0, numericGrade ? .38f : .93f, 1,
                alignment: TextAlignmentOptions.Center);
            label.text = name ?? "";
            if(numericGrade)Bind(choice,("button",button),("on",selection),("label",label),("icon",symbol));
            else Bind(choice, ("button", button), ("on", selection), ("label", label));
        }

        private static RosterFilterCatalog ReadDraftFilterCatalog() => JsonUtility.FromJson<RosterFilterCatalog>(File.ReadAllText(FilterCatalogPath));

        // Update only the shared filter. Preserve all existing child identities and nested page overrides.
        public static void SyncRosterEffects()
        {
            var data = ReadDraftFilterCatalog();
            var available = data.effects.Select(EffectFilterKey).Where(key => key != null).ToHashSet(StringComparer.Ordinal);
            var source = RosterFilterChoices();
            var icons = RosterStatusIcons();
            var texts = data.messages.ToDictionary(row => row.key, row => row.zhCn, StringComparer.Ordinal);
            string Key(Transform child) => global::AstralOath.Client.Core.NodeLabel.Original(child.name);
            var root = PrefabUtility.LoadPrefabContents(RosterFilterPath);
            try
            {
                var map = root.GetComponent<BindingMap>();
                bool changed = false;
                foreach (string group in new[] { "enhance", "weaken", "general" })
                {
                    var content = map.Require<BindingMap>(group).Require<RectTransform>("options");
                    RequireRosterEffectGrid(content, group == "general");
                    var choices = content.Cast<Transform>().Where(child => Key(child) != "all").ToArray();
                    foreach (var row in source.Where(item => item.group == group))
                    {
                        var item = choices[row.order - 1];
                        if (Key(item) != row.key)
                        {
                            if (Key(item) != "native_" + row.id || !available.Contains(row.key))
                                throw new InvalidOperationException("Unexpected source filter slot: " + row.id);
                            item.name = global::AstralOath.Client.Core.NodeLabel.Format(row.key);
                            if (Key(item) != row.key) throw new InvalidOperationException("Missing node label: " + row.key);
                            changed = true;
                        }
                        var choice = item.GetComponent<BindingMap>();
                        if (!available.Contains(row.key) || choice.Require<GameButton>("button").interactable) continue;
                        RosterEffectAvailability(choice, true);
                        choice.Require<GameText>("label").color = Color.white;
                        var glyph = item.Find(global::AstralOath.Client.Core.NodeLabel.Path("Filter choice icon"));
                        if (glyph)
                        {
                            var image = glyph.GetComponent<Image>();
                            image.material = null;
                            image.color = Color.white;
                        }
                        changed = true;
                    }
                    // Keep the fixed source order. Only append new project-specific icons after it.
                    foreach (string key in new[] { "status_Laceration", "status_MindsEye", "status_BloodAura", "status_Torrent" })
                    {
                        if (!CollectEffectKeys(data, group).Contains(key) || choices.Any(item => Key(item) == key)) continue;
                        string label = texts["battle.status." + key.Substring(7).ToLowerInvariant() + ".name"];
                        font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
                        BuildRosterEffectChoice(content, key, label, icons[key], false);
                        if (Key(content.GetChild(content.childCount - 1)) != key)
                            throw new InvalidOperationException("Missing node label: " + key);
                        changed = true;
                    }
                }
                if (changed && !PrefabUtility.SaveAsPrefabAsset(root, RosterFilterPath))
                    throw new InvalidOperationException("Cannot save the roster effect choices.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static string[] HeroEffectKeys(IEnumerable<RosterFilterSkill> skills, ILookup<string, RosterFilterEffect> effects) =>
            skills.SelectMany(skill => effects[skill.id].Select(EffectFilterKey)
                    .Concat(effects[skill.id].Where(effect => effect.operation == "revive_all_on_kill" &&
                        !string.IsNullOrEmpty(effect.status) && effect.status != "none").Select(effect => "status_" + effect.status))
                    .Concat(skill.alwaysCritical ? new[] { "effect_critical" } : Array.Empty<string>()))
                // Append conditional outcomes after the existing skill-order tags.
                .Concat(skills.Where(skill => skill.soulBurnCost > 0 && skill.soulBurnKind == "extra_turn")
                    .Select(_ => "effect_extra_turn"))
                .Concat(skills.Where(skill => effects[skill.id].Any(effect => effect.operation == "readiness_if_dispelled"))
                    .Select(_ => "effect_raise"))
                .Where(key => key != null).Distinct(StringComparer.Ordinal).ToArray();

        private static void PopulateDraftFilterData(ArenaDraftArt target)
        {
            var data = ReadDraftFilterCatalog();
            var heroes = data.heroes.ToDictionary(hero => hero.id, StringComparer.Ordinal);
            var effects = data.effects.ToLookup(effect => effect.skillId, StringComparer.Ordinal);
            var skills = data.skills.ToLookup(skill => skill.heroId, StringComparer.Ordinal);
            foreach (var hero in target.Heroes)
            {
                var row = heroes[hero.Id];
                hero.BaseStars = row.baseStars;
                hero.Attack = row.attack;
                hero.Defense = row.defense;
                hero.Health = row.health;
                hero.Speed = row.speed;
                hero.FilterEffects = HeroEffectKeys(skills[hero.Id], effects);
            }
        }

        private static IEnumerable<string> CollectEffectKeys(RosterFilterCatalog catalog, string group) => catalog.effects
            .Where(effect => EffectGroup(effect) == group).Select(EffectFilterKey).Where(key => key != null)
            .Distinct(StringComparer.Ordinal).OrderBy(key => key, StringComparer.Ordinal);

        private static string EffectGroup(RosterFilterEffect effect)
        {
            if (effect.operation is "resource_nullifier" or "team_defense_after_dark" or "barrier_lowest_other_by_caster") return "enhance";
            if (effect.operation is "apply_status" or "initial_status" or "apply_status_fixed_chance" or "random_enemy_status" or "random_buff" or "random_buff_option" or "random_status_option")
            {
                return effect.status switch
                {
                    "AttackDown" or "DefenseDown" or "SpeedDown" or "Stun" or "Silence" or "Provoke" or "Burn" or "Bleed" or
                    "Poison" or "Unhealable" or "Unbuffable" or "HitChanceDown" or "Bomb" or "VampiricTouch" or
                    "MagicNail" or "Sleep" or "Restrict" or "Bind" or "Venom" or "Frostbite" or "Rupture" or
                    "Targeted" or "Laceration" or "Curse" or "Fear" or "RedirectedProvoke" or "Seal" => "weaken",
                    "Indomitable" or "Rage" or "SpiritlordProtection" or "DamageLimit" => "general",
                    _ => "enhance"
                };
            }
            return "general";
        }

        private static string EffectFilterKey(RosterFilterEffect effect) => effect.operation switch
        {
            "apply_status" or "initial_status" or "apply_status_fixed_chance" or "random_enemy_status" or "random_buff" or "random_buff_option" or "random_status_option" when !string.IsNullOrWhiteSpace(effect.status) && effect.status != "none" => "status_" + effect.status,
            "resource_nullifier" => "status_MagicBarrier",
            "team_defense_after_dark" or "barrier_lowest_other_by_caster" => "status_" + effect.status,
            "heal" or "heal_target_health" or "heal_target_health_fixed" or "lifesteal"
                or "reaction_team_heal" or "death_target_heal" or "heal_lowest_by_caster"
                or "team_heal_after_dark" or "heal_caster_attack" => "effect_heal",
            "trigger_skill" or "trigger_random_skill" when effect.phase == "after_enemy_non_attack_trigger" => "effect_cleanse",
            "cleanse" or "cleanse_all" or "cleanse_once_on_critical" or "transfer_debuff"
                or "cleanse_debuffed_ally_group" => "effect_cleanse",
            "dispel" or "dispel_all" => "effect_dispel",
            "readiness" or "readiness_bonus" or "readiness_per_critical" or "readiness_per_target" or "readiness_per_status_applied"
                or "readiness_per_target_status" or "readiness_fixed" or "off_turn_readiness" or "trigger_readiness"
                or "reaction_team_readiness" or "readiness_other_ally_attacked" or "readiness_per_health_gap_ppm" => "effect_raise",
            "reduce_readiness" or "reduce_readiness_double" or "reduce_readiness_random"
                or "reduce_readiness_fixed_chance" => "effect_reduce",
            "grant_extra_turn" => "effect_extra_turn",
            "revive" or "revive_random_ally_on_kill" or "revive_all_on_kill" => "effect_revive",
            "block_enemy_revive" or "block_all_revive" or "extinction" => "effect_no_revive",
            "attack_damage_limit" => "status_DamageLimit",
            "dual_attack" or "force_dual_exclusive" => "effect_dual_attack",
            "counterattack" or "counter_while_cooling" or "counter_any_ally" => "effect_counter",
            "shorten_buffs" => "effect_reduce_buff",
            "suppress_counter" or "suppress_other_hero_counters" => "effect_no_counter",
            "passive_damage_share" => "effect_share",
            "damage_reduction" or "chance_damage_reduction" or "dark_critical_reduction"
                or "critical_damage_reduction" => "effect_guard",
            "hit_chance_bonus" or "passive_hit_chance" => "effect_hit",
            "passive_evasion" or "passive_evasion_fixed" or "evasion_above_half" or "ally_evasion" => "effect_evasion",
            "ignore_damage_share" => "effect_ignore_damage_share",
            "weighted_critical_variant" or "guaranteed_critical" => "effect_critical",
            "target_health_barrier" or "caster_health_barrier" or "caster_attack_barrier" or "back_row_barrier_once"
                or "team_barrier_on_area" => "effect_barrier",
            "reduce_cooldown" or "reduce_own_cooldown" or "reduce_third_cooldown" or "reduce_third_on_mark" or "reset_cooldown"
                or "third_cooldown_response" or "reduce_second_cooldown_roll" => "effect_reduce_cd",
            "extend_cooldown" or "extend_cooldown_once" or "max_cooldowns" => "effect_extend_cd",
            "injury" => "effect_injury",
            "grant_soul" => "effect_soul",
            "reduce_enemy_soul" => "effect_reduce_soul",
            _ => null
        };

        [Serializable] private sealed class RosterFilterCatalog
        {
            public RosterFilterHero[] heroes;
            public RosterFilterSkill[] skills;
            public RosterFilterEffect[] effects;
            public DraftMessage[] messages;
        }

        [Serializable] private sealed class RosterFilterHero { public string id; public int baseStars, attack, defense, health, speed; }
        [Serializable] private sealed class RosterFilterSkill { public string id, heroId, soulBurnKind; public int soulBurnCost; public bool alwaysCritical; }
        [Serializable] private sealed class RosterFilterEffect { public string skillId, operation, status, phase; }
    }
}
