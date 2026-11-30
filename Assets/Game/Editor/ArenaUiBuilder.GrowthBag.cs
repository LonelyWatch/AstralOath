using System.Collections.Generic;
using System.Linq;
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
        private static void BuildGrowthBag(RectTransform root,RectTransform bag,List<(string Key,Object Target)> values)
        {
            var body=Area(bag,"Growth inventory",0,0,1,1);
            var keys=new List<(string,Object)>();
            var subtitle = new[]{"all","growth","enhance","craft","currency"};
            DrawBagToolbarLine(body,444);
            for(int i=0;i<subtitle.Length;i++)
            {
                string key=subtitle[i];
                var tab=PlaceBagFilterTab(body,"Material category "+key,i,BagArt("cm_icon_all"));
                var node=(RectTransform)tab.transform;
                if(i>0)
                {
                    float left=224+(i-1)*130;
                    node.offsetMin=new Vector2(left,-141)*BagDesignScale;
                    node.offsetMax=new Vector2(left+128,-83)*BagDesignScale;
                    foreach(string g in new[]{"icon","selectedIcon"})
                    {
                        var img=tab.Require<Image>(g);img.enabled=false;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(img);
                    }
                    Text(node,"Caption","bag.growth."+key,27,0,0,1,1,Mist,TextAlignmentOptions.Center);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(node);
                }
                keys.Add(("tab."+key,tab.Require<GameButton>("button")));keys.Add(("lit."+key,tab.Require<Image>("selected")));
            }
            var items=InventoryScroll(body,"Materials and supplies",.101f,.205f,.537f,.795f);
            var itemGrid=GrowthGrid(items,8,new Vector2(142,177),new Vector2(16,22));
            var template=Prefab(body,"EquipmentItemCard",0,0,.08f,.16f);
            template.gameObject.SetActive(false);
            keys.Add(("grid",itemGrid));keys.Add(("item",template.GetComponent<BindingMap>()));
            var info=Area(body,"Item information",.707f,.183f,.278f,.82f);
            BagImage(info,InventoryArt("Equipment/_box_equip_0b"),Color.white,true);
            var icon=TowerPoint(info,"Detail icon",.166f,.117f,118,118);
            keys.Add(("quality",Paint(icon,null,Color.white)));
            keys.Add(("icon",Picture(icon,"Item",null,.055f,.055f,.89f,.89f,true)));
            keys.Add(("category",Text(info,"Category",null,24,.324f,.043f,.64f,.052f,Mist)));
            keys.Add(("name",Text(info,"Item name",null,30,.323f,.092f,.65f,.058f)));
            keys.Add(("owned",Text(info,"Owned",null,26,.04f,.257f,.90f,.049f,Green,TextAlignmentOptions.MidlineRight)));
            DirectoryRule(info,"Description divider",.313f,85);
            var description=Text(info,"Description",null,26,.065f,.329f,.865f,.49f,Mist,TextAlignmentOptions.TopLeft);
            description.enableWordWrapping=true;
            keys.Add(("description",description));
            keys.Add(("detail",info.gameObject));
            keys.Add(("use",CommonButton(info,"Styles/Blue/ConfirmButton","bag.growth.use",.60f,.880f,.34f,.083f)));
            keys.Add(("status",Text(body,"Status",null,28,.14f,.44f,.52f,.075f,Mist,TextAlignmentOptions.Center)));
            keys.Add(("retry",CommonButton(body,"Styles/Blue/ConfirmButton",InventoryPrefix+"retry",.27f,.51f,.18f,.07f)));
            var art=Area(body,"Growth bag art",0,0,0,0);
            foreach(string stem in new[]{"icon_ma_m8011","icon_ma_m8021","icon_ma_m8031","ma_elemental_1","ma_elemental_3","icon_ma_gradejump_1","icon_ma_awakenjump_1"})
                Picture(art,stem,InventoryArt("Growth/"+stem),0,0,1,1);
            foreach(var iconAsset in Load<AstralOath.Client.Home.MerurinAttendanceArt>(AttendanceArtPath).icons)
                if(iconAsset && !art.Find(iconAsset.name)) Picture(art,iconAsset.name,iconAsset,0,0,1,1);
            for(int i=1;i<=5;i++) keys.Add(("quality"+i,Picture(art,"Grade"+i, InventoryArt("EquipmentEnhancement/_itembg_stuff_"+i),0,0,1,1)));
            for(int i=0;i<10;i++) keys.Add(("digit"+i,Picture(art,"Digit"+i,CommonArt("EnhancementDigits/itxt_num"+i+"_b"),0,0,1,1)));
            foreach(string element in new[]{"fire","ice","wind","dark","light"})
                keys.Add(("element."+element,Picture(art,element,TowerArt("game_hud_bar_"+element),0,0,1,1)));
            art.gameObject.SetActive(false);
            keys.Add(("icons",art));
            // The picker sits outside the active bag tab so it covers the header and category rail.
            Bind(body,keys.ToArray());values.Add(("bagGrowth",body.GetComponent<BindingMap>()));values.Add(("bagPotionPicker",BuildPotionPicker(root)));
            body.gameObject.SetActive(false);
        }

        private static GridLayoutGroup GrowthGrid(ScrollRect scroll,int columns,Vector2 cell,Vector2 gap)
        {
            var content=scroll.content;
            var layout=content.gameObject.AddComponent<GridLayoutGroup>();
            layout.constraint=GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount=columns;layout.cellSize=cell;layout.spacing=gap;
            layout.padding=new RectOffset(8,8,8,8);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            return layout;
        }

        private static BindingMap BuildPotionPicker(RectTransform root)
        {
            var overlay=Area(root,"Potion hero selection",0,0,1,1);
            var keys=new List<(string,Object)>();
            var shade=Button(overlay,null,Black(.78f));shade.KeepBrightnessOnPress=true;
            keys.Add(("dismiss",shade));
            var page=Area(overlay,"Panel",.132f,.036f,.737f,.902f);
            // Consume blank-panel clicks independently of the outer dismissal surface.
            var blocker=Button(page,InventoryArt("EquipmentEnhancement/renew_popup_bg"),Color.white);blocker.transition=Selectable.Transition.None;
            ((Image)blocker.targetGraphic).pixelsPerUnitMultiplier=2f;
            blocker.KeepBrightnessOnPress=true;
            keys.Add(("title",Text(page,"Potion",null,36,.043f,.034f,.35f,.060f)));
            keys.Add(("hint",Text(page,"Effect",null,24,.48f,.034f,.48f,.055f,Mist,TextAlignmentOptions.MidlineRight)));
            NativeRule(page,"Title rule",.03f,.111f,.935f,.017f,new Color32(166,178,186,77),"_bar_1");
            var hero=Area(page,"Hero",.006f,.121f,.623f,.721f);
            var backdrop=Picture(hero,"Hero backdrop",RosterArt("base_unit_blue"),0,0,1,1);
            backdrop.color=new Color32(216,202,228,204);
            keys.Add(("illustration",Picture(hero,"Illustration",null,.28f,0,.78f,1,true)));
            var mask=Area(hero,"Portrait viewport",.35f,0,.65f,1);
            mask.gameObject.AddComponent<RectMask2D>();
            var live=Area(mask,"Live portrait",-.26f,-.04f,1.51f,1.34f).gameObject.AddComponent<RawImage>();
            live.raycastTarget=false;live.enabled=false;
            keys.Add(("live",live));
            var traits=Area(hero,"Traits",.054f,.055f,.87f,.068f);
            var layout=traits.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment=TextAnchor.MiddleLeft;layout.childControlWidth=true;layout.childForceExpandWidth=false;
            layout.childControlHeight=true;layout.childForceExpandHeight=false;layout.spacing=3;
            foreach(string trait in new[]{"element","role","zodiac"})
            {
                var glyph=Picture(traits,trait,null,0,0,1,1,true);
                var sizing=glyph.gameObject.AddComponent<LayoutElement>();sizing.preferredWidth=sizing.preferredHeight=31;
                keys.Add((trait+"Icon",glyph));
                var caption=Text(traits,trait+" label",null,25,0,0,1,1,Mist);
                caption.enableWordWrapping=false;keys.Add((trait+"Text",caption));
            }
            var name=Text(hero,"Name",null,44,.054f,.122f,.92f,.102f);name.fontStyle=FontStyles.Bold;
            keys.Add(("name",name));
            var stars=Area(name.rectTransform,"Rarity",0,0,.30f,1);
            stars.anchorMin=stars.anchorMax=new Vector2(0,.5f);stars.sizeDelta=new Vector2(176,45);
            stars.pivot=new Vector2(0,.5f);keys.Add(("stars",stars));
            for(int n=0;n<6;n++)Picture(stars,"Star "+n,null,n*.142f,0,.203f,1,true);
            DirectoryRule(Area(hero,"Detail line",.047f,.234f,.38f,.035f),"Rule",.5f,63);
            keys.Add(("intro",Text(hero,"Introduction",null,25,.057f,.274f,.38f,.18f,Mist,TextAlignmentOptions.TopLeft)));
            for(int n=0;n<3;n++)
            {
                var skill=Picture(hero,"Skill "+n,null,.05f+n*.115f,.55f,.105f,.183f,true);
                skill.raycastTarget=true;
                keys.Add(("skill"+n,skill));
            }
            DirectoryRule(Area(hero,"Power divider",.043f,.85f,.355f,.036f),"Rule",.5f,72);
            Picture(hero,"Combat power icon",RosterArt("cm_icon_etcbp"),.217f,.91f,.052f,.052f,true);
            keys.Add(("power",Text(hero,"Combat power",null,39,.26f,.883f,.14f,.095f,Color.white,TextAlignmentOptions.MidlineLeft)));
            var sort=Action(page,"Sort","bag.growth.sortStars",25,.834f,.13f,.13f,.059f,out var sortText,CommonArt("_btn_small_black"),Color.white);
            keys.Add(("sort",sort)); keys.Add(("order",sortText));
            var rows=InventoryScroll(page,"Owned heroes",.644f,.198f,.339f,.644f);
            keys.Add(("grid",GrowthGrid(rows,3,new Vector2(145,145),new Vector2(15,19))));
            var tile=Area(overlay,"Hero choice template",0,0,.12f,.2f);
            var hit=Button(tile,null,Color.clear);
            var head=Prefab(tile,"HeroAvatar",.065f,.06f,.87f,.87f).GetComponent<BindingMap>();
            SetTowerBadgeFrame(head.Require<BindingMap>("level"));
            var focus=Picture(tile,"Selected",CommonArt("_select"),0,0,1,1);focus.type=Image.Type.Sliced;
            Bind(tile,("choose",hit),("avatar",head),("highlight",focus));
            tile.gameObject.SetActive(false);keys.Add(("tile",tile.GetComponent<BindingMap>()));
            keys.Add(("message",Text(page,"Feedback",null,25,.275f,.78f,.48f,.056f,Mist,TextAlignmentOptions.Center)));
            keys.Add(("cancel",CommonButton(page,"Styles/Gold/CancelButton","arena.cancel",.266f,.883f,.205f,.083f)));
            keys.Add(("confirm",CommonButton(page,"Styles/Green/ConfirmButton","arena.confirm",.48f,.883f,.25f,.083f)));
            Text(overlay,"Outside close hint","arena.touch_close",22,.408f,.947f,.19f,.045f,Mist,TextAlignmentOptions.Center);
            keys.Add(("filter",PotionFilter(overlay,false)));
            keys.Add(("awakeningFilter",PotionFilter(overlay,true)));
            Bind(overlay,keys.ToArray());overlay.gameObject.SetActive(false);return overlay.GetComponent<BindingMap>();
        }

        private static BindingMap PotionFilter(RectTransform overlay, bool awakening)
        {
            var filter=NestedRosterFilter(overlay,true);
            var filterPanel=filter.Require<RectTransform>("panel");
            if(awakening) Place(filterPanel,.303f,.224f,.539f,.342f);
            else Place(filterPanel,.073f,.224f,.769f,.50f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(filterPanel);
            foreach(var key in new[]{"chooseSet","compact","hideMax"})
            {
                var unused=filter.Require<GameButton>(key).gameObject;
                unused.SetActive(false);PrefabUtility.RecordPrefabInstancePropertyModifications(unused);
            }
            var headings=filterPanel.Cast<RectTransform>().Where(t=>t.name=="Filter group heading").ToArray();
            var shades=filterPanel.Cast<RectTransform>().Where(t=>t.name=="Heading shade").ToArray();
            void Visible(Transform target,bool active)
            {
                target.gameObject.SetActive(active);
                PrefabUtility.RecordPrefabInstancePropertyModifications(target.gameObject);
            }
            void Fit(Transform target,float x,float y,float width,float height)
            {
                var rect=(RectTransform)target;
                Place(rect,x,y,width,height);
                PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
            }
            Visible(headings[0],false);Visible(shades[0],false);
            Fit(headings[1],.025f,.054f,.265f,.114f);
            Fit(shades[1],.025f,.086f,.215f,.038f);
            Fit(filter.Require<GameButton>("resetEffects").transform,.258f,.061f,.045f,.093f);
            int groupIndex=0;
            foreach(string key in new[]{"enhance","weaken","general"})
                Fit(filter.Require<GameButton>("show_"+key).transform,.020f,.166f+groupIndex++*.145f,.28f,.119f);
            Fit(filterPanel.Find("Lock filter unavailable"),.027f,.867f,.249f,.079f);
            Visible(filterPanel.Find("Friendship filter unavailable"),false);
            Visible(filterPanel.Find("Unavailable account filters"),false);
            var categories=new[]{"element","class","rarity"};
            for(int i=0;i<categories.Length;i++)
                Fit(filter.Require<BindingMap>(categories[i]).transform,.318f,.035f+i*.265f,.43f,.235f);
            var sortKeys=new[]{"stars","level","name","acquired","power"};
            var sortRows=new[]{0,1,2,5,6};
            for(int i=0;i<sortKeys.Length;i++)
                Fit(filter.Require<GameButton>("sort_"+sortKeys[i]).transform,.752f,.031f+sortRows[i]*.126f,.236f,.118f);
            Fit(filterPanel.Find("Unavailable sort bond"),.766f,.413f,.216f,.113f);
            Fit(filterPanel.Find("Unavailable sort imprint"),.766f,.539f,.216f,.113f);
            Fit(filterPanel.Find("Options divider"),.018f,.83f,.72f,.014f);
            var rarity=filter.Require<BindingMap>("rarity");
            var heading=rarity.transform.Find("Filter group heading").GetComponent<GameText>();
            heading.text=labels["home.hero_inventory.bag_grade"];
            PrefabUtility.RecordPrefabInstancePropertyModifications(heading);
            if(!awakening)
            {
                var options=rarity.Require<RectTransform>("options");
                Visible(options.Find("6"),false);
                for(int i=0;i<4;i++) Fit(options.Find((5-i).ToString()),(i+1)*.144f,0,.135f,1);
                return filter;
            }

            // All eligible awakening targets are six-star. The recording uses the compact
            // attribute and class selector and orders these heroes by affinity by default.
            Visible(rarity.transform,false);
            Visible(headings[1],false);Visible(shades[1],false);
            foreach(string key in new[]{"resetEffects","show_enhance","show_weaken","show_general"})
                Visible(filter.Require<GameButton>(key).transform,false);
            foreach(string node in new[]{"Lock filter unavailable","Unavailable sort bond","Unavailable sort imprint","Options divider"})
                Visible(filterPanel.Find(node),false);
            Fit(filter.Require<BindingMap>("element").transform,.029f,.046f,.612f,.337f);
            Fit(filter.Require<BindingMap>("class").transform,.029f,.434f,.612f,.337f);
            Fit(filterPanel.Find("Sort column divider"),.648f,.05f,.001f,.90f);
            string[] slots={"stars","acquired","level","name","power"};
            for(int i=0;i<slots.Length;i++)
                Fit(filter.Require<GameButton>("sort_"+slots[i]).transform,.654f,.044f+i*.184f,.332f,.173f);

            var serialized=new SerializedObject(filter);
            var entries=serialized.FindProperty("entries");
            void RenameSort(string oldKey,string newKey)
            {
                var label=filter.Require<GameText>("sort_"+oldKey+"_label");
                label.text=labels[FilterLabelPrefix+newKey];
                PrefabUtility.RecordPrefabInstancePropertyModifications(label);
                string prefix="sort_"+oldKey;
                for(int i=0;i<entries.arraySize;i++)
                {
                    var key=entries.GetArrayElementAtIndex(i).FindPropertyRelative("key");
                    if(key.stringValue==prefix || key.stringValue.StartsWith(prefix+"_",System.StringComparison.Ordinal))
                        key.stringValue="sort_"+newKey+key.stringValue.Substring(prefix.Length);
                }
            }
            RenameSort("stars","element");RenameSort("level","class");
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
            return filter;
        }
    }
}
