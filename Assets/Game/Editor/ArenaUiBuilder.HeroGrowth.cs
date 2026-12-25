using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        // 无参数，返回 void。升级英雄标记与传送入口，刷新已有锁图，保留背包和装备锚点。
        public static void InstallHeroActions()
        {
            PrepareTransferArt();
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            labels=JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows.ToDictionary(r=>r.key,r=>r.text);
            var root=PrefabUtility.LoadPrefabContents(HeroInventoryPrefabPath);
            try
            {
                var map=root.GetComponent<BindingMap>();
                var growth=map.Require<BindingMap>("growth");
                var extra=new List<(string Key,Object Target)>();
                var overview=(RectTransform)map.Require<GameObject>("growthOverview").transform;
                if(!overview.Find("HeroAction0/Symbol"))
                {
                    for(int i=0;i<3;i++)
                    {
                        var old=overview.Find("HeroAction"+i);
                        var glyph=old.GetComponent<Image>().sprite;
                        Object.DestroyImmediate(old.gameObject);
                        BuildHeroMark(overview,extra,i,glyph);
                    }
                    var controls=root.GetComponentsInChildren<RectTransform>(true);
                    var transfer=controls.Single(r=>r.name=="TransferHero");
                    var button=transfer.gameObject.AddComponent<GameButton>();
                    button.targetGraphic=transfer.GetComponent<Image>();
                    button.targetGraphic.raycastTarget=true;
                    extra.Add(("openTransfer",button));
                    var stage=controls.Single(r=>r.name=="HeroComposition");
                    BuildTransferPage(stage,extra);
                    stage.Find("TransferPage").SetSiblingIndex(1);
                    BuildTransferPrompt((RectTransform)root.transform,extra);
                    Picture(map.Require<BindingMap>("bagGrowth").Require<RectTransform>("icons"),
                        "token_hero1",GrowthArt("TokenHero1"),0,0,1,1);
                    Append(map,extra);
                }
                var current=growth.Require<Image>("currentIcon");
                if(!current.GetComponentInChildren<BindingMap>(true))
                {
                    var rank=Prefab(current.rectTransform,"NotificationBadge",.65f,.015f,.37f,.285f);
                    extra.Clear();
                    extra.Add(("currentRank",rank.GetComponent<BindingMap>()));
                    Append(growth,extra);
                }
                growth.Require<BindingMap>("currentRank");
                map.Require<BindingMap>("transfer");
                SetHeroLockMark(map.Require<Image>("heroOn2"));
                if(!PrefabUtility.SaveAsPrefabAsset(root,HeroInventoryPrefabPath))throw new System.IO.IOException(HeroInventoryPrefabPath);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}

            static void Append(BindingMap target,List<(string Key,Object Target)> additions)
            {
                var data=new SerializedObject(target);
                var rows=data.FindProperty("entries");
                int index=rows.arraySize;
                rows.arraySize+=additions.Count;
                foreach(var pair in additions)
                {
                    var row=rows.GetArrayElementAtIndex(index++);
                    row.FindPropertyRelative("key").stringValue=pair.Key;
                    row.FindPropertyRelative("component").objectReferenceValue=pair.Target;
                }
                data.ApplyModifiedPropertiesWithoutUndo();
                target.Validate();
            }
        }

        public static void InstallGrowthShades()
        {
            var root=PrefabUtility.LoadPrefabContents(HeroInventoryPrefabPath);
            try
            {
                var growth=root.GetComponent<BindingMap>().Require<BindingMap>("growth");
                var page=growth.Require<GameObject>("page").transform;
                var left=page.Find("SourceVignettes/LeftNativeStage/LeftSourceShade").GetComponent<Image>();
                var materials=growth.Require<GameObject>("training").transform.Find(
                    global::AstralOath.Client.Core.NodeLabel.Path("Growth materials/Item list backing"));
                ApplyLeftShade(left);
                SourceOverlay.Apply(materials.GetComponent<Image>());
                var column=growth.Require<GameObject>("skillPage").transform.Find(
                    global::AstralOath.Client.Core.NodeLabel.Path("Right skill column"));
                ShadeSkillRim((RectTransform)column.Find("SkillBackdrop"));
                if(!PrefabUtility.SaveAsPrefabAsset(root,HeroInventoryPrefabPath))throw new System.IO.IOException(HeroInventoryPrefabPath);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }

        // The nine-slice fades to zero at its right edge. Match the additional
        // falloff in the 03:01 and 03:14 captures without dimming icons or text.
        static void ShadeSkillRim(RectTransform panel)
        {
            var column=(RectTransform)panel.parent;
            var child=column.Find("SkillRim");
            var shade=child ? child.GetComponent<Image>() :
                Picture(column,"SkillRim",GrowthArt("_grow_s_white_ccw"),0,0,1,1);
            var rect=shade.rectTransform;
            rect.anchorMin=panel.anchorMin;
            rect.anchorMax=panel.anchorMax;
            rect.pivot=panel.pivot;
            rect.sizeDelta=panel.sizeDelta;
            rect.anchoredPosition=panel.anchoredPosition+Vector2.right*(3f*HomeDesignScale);
            rect.localScale=new Vector3(-1,1,1);
            rect.SetSiblingIndex(panel.GetSiblingIndex()+1);
            shade.color=new Color32(19,27,40,146);
            SourceOverlay.Apply(shade);
        }

        static void ApplyLeftShade(Image left)
        {
            // Both recordings retain blue 64–68 against this edge. The authored 178/255
            // vignette blends in linear light here. Applying the popup conversion reduced
            // it to 31 and obscured the starfield on both training and skill pages.
            left.color=new Color32(255,255,255,178);
            left.material=null;
        }

        const string GrowthText = "home.growth.";
        const string PromotionOfferingPath=Home+"Res/Prefab/PromotionOffering.prefab";
        static Sprite GrowthArt(string key) => InventoryArt("Growth/" + key);

        // unit_up.csb/CENTER/n_item_slot. One original unit maps to the same length
        // on both axes, regardless of the aspect ratio of the surrounding page.
        static GameObject BuildPromotionOffering()
        {
            var root=Root("PromotionOffering");
            root.anchorMin=root.anchorMax=new Vector2(.5f,.5f);
            root.sizeDelta=new Vector2(520,275);
            // AspectRatioFitter.Reset reads the current rect in the editor. Give
            // it the real authored dimensions before adding or serializing it.
            var fitter=root.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectRatio=520f/275f;
            fitter.aspectMode=AspectRatioFitter.AspectMode.HeightControlsWidth;
            Image ArtAt(string name,Sprite art,float x,float y,float width,float height)
            {
                float left=(269+x-width*.5f)/520f;
                float top=(440.5f-y-height*.5f)/275f;
                return Picture(root,name,art,left,top,width/520f,height/275f,true);
            }
            ArtAt("Halo",GrowthArt("upgrade_halo"),0,303,273,275);
            // The runtime flower in 02:38 measures 173 px at 1200 px viewport
            // height. The 97.5-unit placeholder in the CSB is replaced on load.
            var item=ArtAt("Item",null,0,306,104,104);
            ArtAt("Star frame",GrowthArt("upgrade_star"),0,311,170,161);
            ArtAt("Left ornament",GrowthArt("upgrade_bar_deco"),-163.5f,303,175,30);
            ArtAt("Right ornament",GrowthArt("upgrade_bar_deco"),163.5f,303,175,30).rectTransform.localScale=new Vector3(-1,1,1);
            var jewels=new[]{(13,395,0),(72,360,45),(89,293,90),(54,233,135),
                (-14,220,180),(-53,378,-45),(-89,320,-90),(-72,253,-135)};
            foreach(var (x,y,rotation) in jewels)
                ArtAt("Jewel "+(rotation+180),GrowthArt("upgrade_jewel"),x,y,16,23)
                    .rectTransform.localRotation=Quaternion.Euler(0,0,-rotation);
            var shadow=ArtAt("Caption shadow",Art("_grow"),0,213,164*2.24f,167*.55f);
            shadow.preserveAspect=false;
            float shadowOpacity=127f/255f;
            if(PlayerSettings.colorSpace==ColorSpace.Linear)
                shadowOpacity=1-Mathf.GammaToLinearSpace(1-shadowOpacity);
            shadow.color=new Color(1,1,1,shadowOpacity);
            // n_eff_star is drawn after n_item_slot. Keep its native CFX above
            // the item, star frame, jewels and caption shadow in the Canvas.
            var lightRect=Area(root,"Source foreground light",(269f-300)/520f,(440.5f-306-300)/275f,600f/520f,600f/275f);
            var light=lightRect.gameObject.AddComponent<RawImage>();
            light.raycastTarget=false;
            light.enabled=false;
            Bind(root,("item",item),("light",light));
            OfferingAuthor.ConfigureNew(root.GetComponent<BindingMap>());
            UIViewRegistry.ValidatePrefab<PromotionOffering>(root.gameObject);
            Save(root.gameObject,PromotionOfferingPath);
            return Load<GameObject>(PromotionOfferingPath);
        }

        static BindingMap PlacePromotionOffering(GameObject prefab,RectTransform parent,float parentTop,float parentHeight)
        {
            var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);
            var rect=(RectTransform)go.transform;
            float top=(1-440.5f/720f-parentTop)/parentHeight;
            Place(rect,0,top,1,275f/720f/parentHeight);
            PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
            return go.GetComponent<BindingMap>();
        }

        static void BuildHeroGrowth(RectTransform root, List<(string Key,Object Target)> outer)
        {
            var offering=BuildPromotionOffering();
            var detail = (RectTransform)outer.First(x=>x.Key=="rosterDetail").Target;
            var heroTab = Button(Area(detail,"Open hero growth overview",0,.091f,.058f,.101f),null,Color.clear);
            var equipmentTab = Button(Area(detail,"Open equipment overview",0,.194f,.058f,.101f),null,Color.clear);
            outer.Add(("growthHeroTab",heroTab));
            outer.Add(("growthEquipmentTab",equipmentTab));
            outer.Add(("growthEquipmentHighlight",detail.Find(global::AstralOath.Client.Core.NodeLabel.Path("Equipment tab highlight")).gameObject));
            var overview = Area(detail,"Hero growth overview",0,0,1,1);
            outer.Add(("growthOverview",overview.gameObject));
            foreach(var item in detail.Cast<Transform>().ToArray())
            {
                string n=AstralOath.Client.Core.NodeLabel.Original(item.name);
                if(n=="Hero equipment slots" || n=="Active equipment sets" || n=="Inspect equipment"
                    || n.StartsWith("roster_") || n.StartsWith("Stat ") || n.StartsWith("Total bonus"))
                    if (!item.GetComponent<CanvasGroup>()) item.gameObject.AddComponent<CanvasGroup>();
            }
            BuildRoundActionButton();
            BuildHeroSkillButton();
            outer.Add(("overviewLevel",BuildOverviewLevel(detail)));
            Picture(overview,"Selected hero category",InventoryArt("_tap_select_blue"),0,.094f,.078f,.087f);
            Picture(overview,"Hero",RosterArt("icon_menu_hero"),.010f,.102f,.038f,.066f,true);
            var xp = Picture(detail,"XP rail",GrowthArt("_progress_bg"),.071f,.323f,.17f,.014f);
            var fill = Picture(xp.rectTransform,"Fill",GrowthArt("_progress_bar"),0,0,1,1);
            fill.color=new Color32(146,109,62,255);
            fill.type=Image.Type.Filled;
            fill.fillMethod=Image.FillMethod.Horizontal;
            outer.Add(("heroGrowthXpFill",fill));
            outer.Add(("heroGrowthXp",Text(detail,"Experience",null,22,.07f,.307f,.171f,.048f,Color.white,TextAlignmentOptions.Center)));
            var imprint=Picture(detail,"Imprint formation",null,.071f,.371f,.043f,.070f,true);
            imprint.color=new Color32(87,87,87,255);
            outer.Add(("growthImprintIcon",imprint));
            Picture(detail,"Imprint locked",Art("cm_icon_etclock"),.099f,.408f,.013f,.036f,true);
            Text(detail,"Imprint state","home.catalog.imprint.locked",25,.125f,.350f,.105f,.044f,new Color32(173,173,173,255));
            outer.Add(("growthImprintTitle",Text(detail,"Imprint effects",null,23,.125f,.387f,.086f,.065f,
                new Color32(136,136,136,255),TextAlignmentOptions.TopLeft,true)));
            var inspect=Button(Area(detail,"Inspect imprint",.214f,.367f,.034f,.066f),CommonArt("_btn_small_black"),Color.white);
            Picture((RectTransform)inspect.transform,"Inspect",Art("cm_icon_etczoomer"),.16f,.16f,.68f,.68f,true).color=new Color32(144,144,144,255);
            outer.Add(("growthInspectImprint",inspect));
            // The source's left-side coordinates scale with its 720-unit
            // height, independently of the window's additional horizontal room.
            var skillReference=Area(overview,"Hero skills reference",0,0,1,1);
            skillReference.anchorMin=skillReference.anchorMax=new Vector2(0,.5f);
            skillReference.pivot=new Vector2(0,.5f);
            skillReference.sizeDelta=new Vector2(1280,720);
            skillReference.anchoredPosition=Vector2.zero;
            var skillReferenceFit=skillReference.gameObject.AddComponent<AspectRatioFitter>();
            skillReferenceFit.aspectRatio=1280f/720f;
            skillReferenceFit.aspectMode=AspectRatioFitter.AspectMode.HeightControlsWidth;
            skillReference.anchorMin=Vector2.zero;
            skillReference.anchorMax=Vector2.up;
            skillReference.sizeDelta=new Vector2(skillReference.sizeDelta.x,0);
            for(int i=0;i<3;i++)
            {
                // unit_detail: .95 skill line, 88-unit attachment spacing;
                // skill_icon: 80-unit root, 82x84 art at (43,35). The third
                // attachment scales both axes by 1.07, the others only X.
                float xScale=.95f*1.07f/1280f;
                float yScale=.95f*(i==2?1.07f:1f)/720f;
                float width=80*xScale,height=80*yScale;
                float centerX=(74+2+(80+i*88)*.95f)/1280f;
                // The 01:54 recorded painted centers share Y=646.7/1200;
                // the runtime attachment's Y is not fully stored in the CSB.
                float top=646.7f/1200f-yScale-height*.5f;
                var skill=Prefab(skillReference,"HeroSkillButton",centerX-width*.5f,top,width,height).GetComponent<BindingMap>();
                skill.name=global::AstralOath.Client.Core.NodeLabel.Format("Hero skill "+i);
                PlaceSourceSkillArt(skill.Require<Image>("icon"),80,43,35,82,84);
                // skill_icon.csb soul1: anchor(.33,.49), pos(69,13), scale .65.
                PlaceSourceSkillArt(skill.Require<Image>("soul"),80,
                    69+(.5f-.33f)*28*.65f,13+(.5f-.49f)*39*.65f,28*.65f,39*.65f);
                outer.Add(("heroGrowthSkill"+i,skill.Require<GameButton>("button")));
                outer.Add(("heroGrowthSkillArt"+i,skill.Require<Image>("icon")));
                outer.Add(("heroGrowthSkillSoul"+i,skill.Require<Image>("soul")));
            }
            var shelter=Area(overview,"Growth sanctuary",.071f,.612f,.172f,.074f);
            var shelterInk=new Color32(166,204,210,255);
            Picture(shelter,"Sanctuary",GrowthArt("icon_quick_blessing"),-.092f,-.135f,.32f,1.48f,true).color=shelterInk;
            Text(shelter,"Caption",GrowthText+"goToShelter",24,.20f,.05f,.61f,.90f,shelterInk,TextAlignmentOptions.Center);
            Picture(shelter,"Right arrow",Art("cm_icon_etcarrow2"),.90f,.30f,.073f,.39f,true).color=shelterInk;
            var disabledInk=new Color32(128,128,128,255);
            Picture(overview,"Hero background collection",Art("icon_menu_bgpack"),.070f,.824f,.030f,.057f,true).color=disabledInk;
            var utilityIcons=new[]{CommonArt("cm_icon_etcleader"),GrowthArt("icon_menu_favorite"),InventoryArt("Bag/cm_icon_etclockun"),GrowthArt("icon_menu_share_chat")};
            for(int i=0;i<utilityIcons.Length;i++)
            {
                if(i<3) BuildHeroMark(overview,outer,i,utilityIcons[i]);
                else Picture(overview,"Hero action "+i,utilityIcons[i],.071f+i*.050f,.916f,.025f,.052f,true).color=disabledInk;
                if(i>0) Paint(Area(overview,"Action divider "+i,.056f+i*.050f,.923f,.00065f,.036f),null,new Color32(120,120,120,25));
            }
            string[] keys={"skill","level","imprint","awakening"};
            var icons=new[]{GrowthArt("icon_menu_mura"),GrowthArt("icon_menu_heroup"),InventoryArt("Catalog/hero_dedi_p_1234"),GrowthArt("icon_menu_awake")};
            for(int i=0;i<keys.Length;i++)
                outer.Add(("growthOpen"+keys[i],PlaceRoundAction(overview,.387f+i*.073f,icons[i],keys[i])));
            overview.gameObject.SetActive(false);
            var tooltip=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(CommonUiPrefabs.PanelPath),root);
            tooltip.SetActive(false);
            outer.Add(("growthTooltip",tooltip));

            var host=Area(root,"Hero growth",0,0,1,1);
            var rows=new List<(string Key,Object Target)>();
            var audio=host.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake=false;
            rows.Add(("growthAudio",audio));
            foreach(var cue in new[]{("levelSuccessSound",Home+"Res/Sounds/Growth/HeroLevelUp"),("growthEnterSound",Home+"Res/Sounds/Growth/UpgradeEnter"),("skillSuccessSound",Common+"Sounds/UiAccept")})
            {
                var settings=Area(host,cue.Item1,0,0,0,0).gameObject.AddComponent<AudioSource>();
                settings.playOnAwake=false;
                settings.clip=Load<AudioClip>(cue.Item2+".wav");
                rows.Add((cue.Item1,settings));
            }
            var page=Area(host,"Growth page",0,0,1,1);
            Cover(page,"Night sky",RosterArt("base_unit_blue"), referenceBackdrop: true);
            var bg=page.GetComponentInChildren<Image>();
            bg.raycastTarget=true;
            BuildGrowthSourceVignettes(page);
            rows.Add(("page",page.gameObject));
            void Obj(string key,RectTransform rect)=>rows.Add((key,rect.gameObject));
            GameText Label(RectTransform parent,string key,float x,float y,float w,float h,float size,
                TextAlignmentOptions alignment=TextAlignmentOptions.MidlineLeft, Color? ink=null,bool wrap=false)
            {
                var label=Text(parent,key,null,size,x,y,w,h,ink,alignment,wrap);
                rows.Add((key,label));
                return label;
            }
            Image Icon(RectTransform parent,string key,float x,float y,float w,float h,Sprite sprite=null)
            {
                var image=Picture(parent,key,sprite,x,y,w,h,true);
                rows.Add((key,image));
                return image;
            }
            void ActionButton(RectTransform parent,string key,string prefab,float x,float y,float w,float h,string caption)
            {
                var action=CommonButton(parent,prefab,GrowthText+caption,x,y,w,h);
                rows.Add((key,action));
                rows.Add((key+"Label",action.GetComponentInParent<BindingMap>().Require<GameText>("label")));
            }
            Image Rule(RectTransform parent,float x,float y,float w)
            {
                var divider=Picture(parent,"Section divider",Art("_bar_5"),x,y,w,.006f);
                divider.color=new Color32(184,174,155,102);
                return divider;
            }
            var artLayer=Area(page,"Hero portrait",.245f,.087f,.51f,.91f);
            rows.Add(("artLayer",artLayer));
            Icon(artLayer,"portrait",0,0,1,1);
            var live=Area(artLayer,"Animated portrait",0,0,1,1).gameObject.AddComponent<RawImage>();
            live.raycastTarget=false;
            rows.Add(("live",live));
            // hero_detail_base/_grow_s_bottom: 20x113 at (640,0),
            // scale(90,-1.67), alpha204. This foreground is confined to the
            // feet; adding the growth circle never recolors the actor mesh.
            var footShade=Picture(page,"FootShade",Art("_grow_s"),
                -260f/1280f,1f-188.71f/720f,1800f/1280f,188.71f/720f);
            footShade.rectTransform.localScale=new Vector3(1,-1,1);
            footShade.color=new Color(1,1,1,204f/255f);
            SourceOverlay.Apply(footShade);
            var level=Area(page,"Level and promotion",0,.09f,1,.91f);
            Obj("training",level);
            rows.Add(("trainingControls",level.gameObject.AddComponent<CanvasGroup>()));
            // At half-resolution the footage is 1232 x 600. Keep both stat columns anchored
            // to the left edge at every aspect ratio, sharing the CSB's 720-unit height.
            var statPanel=BagArea(level,"Growth comparison",0,0,380,655);
            var increaseArt=InventoryArt("Equipment/Management/cm_icon_etcarrow");
            var orange=new Color32(255,141,15,255);
            var statInk=new Color32(181,183,186,255);
            var trainingRuleColor=new Color32(168,119,66,175);
            const float panelW=316.6667f,panelH=545.8333f;
            GameText StatLabel(string key,float x,float y,float w,float h,float size,TextAlignmentOptions align,Color tint)
                =>Label(statPanel,key,x/panelW,(y-54f)/panelH,w/panelW,h/panelH,size,align,tint);
            Image StatArrow(string key,float x,float y,float w,float h)
            {
                var icon=Icon(statPanel,key,(x+(w-h)*.5f)/panelW,(y+(h-w)*.5f-54f)/panelH,h/panelW,w/panelH,increaseArt);
                icon.rectTransform.localRotation=Quaternion.Euler(0,0,90);
                icon.color=new Color32(255,120,0,255);
                return icon;
            }
            void StatLine(string name,float y)
            {
                var line=Picture(statPanel,name,CommonArt("_bar_1"),21/panelW,(y-54f-4)/panelH,277/panelW,8/panelH);
                line.type=Image.Type.Sliced;
                line.color=trainingRuleColor;
            }
            var sideRule=Picture(statPanel,"Stats divider",Art("_bar_4"),.99f,.028f,.011f,.94f);
            var sideRect=sideRule.rectTransform;
            sideRect.anchorMin=sideRect.anchorMax=new Vector2(1,.505f);
            sideRect.sizeDelta=new Vector2(924,16);
            sideRect.localRotation=Quaternion.Euler(0,0,90);
            sideRule.type=Image.Type.Sliced;
            sideRule.color=trainingRuleColor;
            Icon(statPanel,"trainingElement",.089f,.032f,.071f,.046f);
            StatLabel("identity",54,68,69,30,27,TextAlignmentOptions.MidlineLeft,statInk);
            Icon(statPanel,"trainingRole",.380f,.033f,.069f,.044f);
            StatLabel("trainingRoleName",146,68,95,30,27,TextAlignmentOptions.MidlineLeft,statInk);
            StatLabel("name",27,96,257,44,56,TextAlignmentOptions.MidlineLeft,Color.white).fontStyle=FontStyles.Bold;
            StatLine("Name divider",146);
            rows.Add(("currentGrade", GradeRow(level,"Current grade",.021f,.180f,.085f,.06f)));
            Icon(level,"gradeArrow",.123f,.185f,.012f,.05f,Art("cm_icon_etcarrow2")).color=RosterLevelColor;
            rows.Add(("nextGrade", GradeRow(level,"Promoted grade",.154f,.180f,.085f,.06f)));
            StatLabel("level",26,182,117,36,44,TextAlignmentOptions.MidlineLeft,orange).fontStyle=FontStyles.Bold;
            StatArrow("levelArrow",150,193,15,17);
            StatLabel("levelAfter",223,182,88,36,44,TextAlignmentOptions.MidlineLeft,orange).fontStyle=FontStyles.Bold;
            StatLine("Level divider",229);
            Picture(statPanel,"Combat power",RosterArt("cm_icon_etcbp"),28/panelW,185/panelH,24/panelW,24/panelH,true);
            StatLabel("powerLabel",54,236,88,33,32,TextAlignmentOptions.MidlineLeft,Color.white);
            var trainingNumberFont=FormationPowerFont();
            var trainingNumberInk=CombatPowerInk(trainingNumberFont);
            foreach(bool projected in new[]{false,true})
            {
                var power=StatLabel(projected?"powerAfter":"powerValues",projected?241:118,234,projected?99:97,39,
                    40,projected?TextAlignmentOptions.MidlineLeft:TextAlignmentOptions.MidlineRight,projected?orange:Color.white);
                power.font=trainingNumberFont;
                power.fontSharedMaterial=trainingNumberInk;
                power.overflowMode=TextOverflowModes.Overflow;
            }
            StatArrow("powerArrow",223,247,11,13);
            for(int stat=1;stat<=9;stat++)
            {
                float y=271+(stat-1)*19.5f;
                StatLabel("statName"+stat,27,y,107,23,25,TextAlignmentOptions.MidlineLeft,statInk);
                StatLabel("statBefore"+stat,127,y,88,23,26,TextAlignmentOptions.MidlineRight,statInk);
                StatArrow("statArrow"+stat,224,y+6,9,11);
                StatLabel("statAfter"+stat,241,y,70,23,26,TextAlignmentOptions.MidlineLeft,orange);
            }
            StatLine("Stat divider",462);
            StatLabel("capLabel",27,470,83,35,29,TextAlignmentOptions.MidlineLeft,orange).fontStyle=FontStyles.Bold;
            StatLabel("cap",111,469,37,35,39,TextAlignmentOptions.MidlineLeft,orange).fontStyle=FontStyles.Bold;
            StatArrow("capArrow",150,480,15,16);
            StatLabel("capAfterLabel",177,470,83,35,29,TextAlignmentOptions.MidlineLeft,orange).fontStyle=FontStyles.Bold;
            StatLabel("capAfter",267,469,45,35,39,TextAlignmentOptions.MidlineLeft,orange).fontStyle=FontStyles.Bold;
            Icon(statPanel,"trainingImprint",.187f,.825f,.148f,.085f).color=new Color32(100,100,100,255);
            Picture(statPanel,"Memory imprint lock",Art("cm_icon_etclock"),.294f,.855f,.056f,.044f,true);
            StatLabel("trainingImprintStat",21,546,124,38,25,TextAlignmentOptions.Center,statInk);
            var materialsPanel=BagRightArea(level,"Growth materials",0,0,364,655);
            SourceOverlay.Apply(Paint(Area(materialsPanel,"Item list backing",0,0,1,1),null,Black(.76f)));
            foreach(bool previous in new[]{true,false})
            {
                string name=previous?"previousTrainingHero":"nextTrainingHero";
                // On the recorded canvas the arrows sit 40/42 px inside the space between
                // the sidebars. Anchoring to each inner edge keeps the hit areas clear at 4:3.
                float sidebarWidth=previous?panelW:364f/1.2f;
                float center=previous?sidebarWidth+40f:-42f;
                var rect=Area(previous?statPanel:materialsPanel,name,(center-48f)/sidebarWidth,.252f,96f/sidebarWidth,.225f);
                rows.Add((name,Button(rect,null,Color.clear)));
                var arrow=Picture(rect,"Arrow",GrowthArt("_cm_arrow_big"),0,0,1,1,true);
                if(previous)arrow.rectTransform.localScale=new Vector3(-1,1,1);
            }
            Picture(level,"Information",Art("cm_icon_etcinfor"),.490f,.734f,.022f,.041f,true).color=new Color32(164,169,174,185);
            Label(level,"trainingHint",.290f,.764f,.43f,.057f,24,TextAlignmentOptions.Center,new Color32(180,183,185,208));
            Label(materialsPanel,"itemHeading",.055f,.009f,.90f,.060f,27,ink:new Color32(179,147,98,255));
            var materialRule=Picture(materialsPanel,"Material list divider",CommonArt("_bar_1"),.05f,.066f,.90f,.019f);
            materialRule.type=Image.Type.Sliced;
            materialRule.color=trainingRuleColor;
            for (int i=0;i<4;i++)
            {
                float y=.104f+i*.183f;
                var row=Area(materialsPanel,"Material "+i,.049f,y,.908f,.171f);
                var choose=Button(row,CommonArt("_btn_small_black"),Color.white);
                choose.transition=Selectable.Transition.None;
                rows.Add(("row"+i,choose));
                rows.Add(("stockGroup"+i,row.gameObject.AddComponent<CanvasGroup>()));
                var itemArea=Area(row,"Item",.055f,.148f,.224f,.682f);
                Icon(itemArea,"materialFrame"+i,0,0,1,1);
                Icon(itemArea,"materialIcon"+i,.055f,.055f,.89f,.89f);
                var penguin=Prefab(itemArea,"PlayerAvatar",0,0,1,1).GetComponent<BindingMap>();
                rows.Add(("materialFace"+i,penguin));
                Label(row,"materialName"+i,.314f,.125f,.337f,.432f,26,wrap:true);
                Label(row,"materialExp"+i,.314f,.442f,.382f,.347f,32);
                if(i<3)
                {
                    var flowerRule=Picture(row,"Bloom row divider",CommonArt("_bar_2"),0,.97f,.98f,.072f);
                    flowerRule.type=Image.Type.Sliced;
                    flowerRule.color=new Color32(146,109,62,76);
                    rows.Add(("bloomRowRule"+i,flowerRule));
                }
                var sep=Picture(row,"Stock divider",CommonArt("_bar_2"),.720f,.49f,0,0);
                sep.type=Image.Type.Sliced;
                sep.rectTransform.sizeDelta=new Vector2(120,9);
                sep.rectTransform.localRotation=Quaternion.Euler(0,0,90);
                sep.color=new Color32(146,109,62,127);
                Label(row,"stockCaption"+i,.766f,.175f,.222f,.37f,24,ink:statInk);
                Label(row,"stock"+i,.766f,.441f,.225f,.36f,29).overflowMode=TextOverflowModes.Overflow;
            }
            var penguins=BagArea(level,"Selected penguins",-222,196,480,290,.5f);
            Obj("penguins",penguins);
            Label(penguins,"gainedExperience",0,.025f,.93f,.161f,37,TextAlignmentOptions.Center,orange).fontStyle=FontStyles.Bold;
            Picture(penguins,"Experience rail",GrowthArt("_progress_bg"),.013f,.374f,.928f,.041f);
            var projectedExperience=Picture(penguins,"Projected experience",GrowthArt("_progress_bar"),.016f,.378f,.925f,.033f);
            projectedExperience.type=Image.Type.Filled;
            projectedExperience.fillMethod=Image.FillMethod.Horizontal;
            rows.Add(("progressRail",projectedExperience));
            Label(penguins,"progress",.098f,.328f,.71f,.135f,24,TextAlignmentOptions.Center);
            var badge=Picture(penguins,"Level gain badge",GrowthArt("_upgrade_num_orange2"),.868f,.325f,.130f,.128f);
            rows.Add(("gainBadge",badge.gameObject));
            var bonus=Label(penguins,"levelGain",.868f,.325f,.130f,.128f,26,TextAlignmentOptions.Center,Color.white);
            bonus.fontStyle=FontStyles.Bold;
            for(int i=0;i<3;i++)
            {
                var slot=Area(penguins,"Remove ingredient "+i,.151f+i*.230f,.505f,.202f,.422f);
                var remove=Button(slot,GrowthArt("cm_material_slot"),Color.white);
                remove.transition=Selectable.Transition.None;
                rows.Add(("remove"+i,remove));
                var face=Prefab(slot,"PlayerAvatar",.06f,.027f,.88f,.673f).GetComponent<BindingMap>();
                AvatarPlaceAuthor.CenterFixed((RectTransform)face.transform);
                PrefabUtility.RecordPrefabInstancePropertyModifications(face.transform);
                rows.Add(("chosenFace"+i,face));
                rows.Add(("chosenIcon"+i,face.Require<Image>("portrait")));
                Label(slot,"chosenCount"+i,0,.711f,1,.268f,25,TextAlignmentOptions.Center);
            }
            var promotion=Area(level,"Selected bloom",.365f,.365f,.27f,.409f);
            Obj("promote",promotion);
            var bloomSocket=PlacePromotionOffering(offering,promotion,.09f+.91f*.365f,.91f*.409f);
            rows.Add(("promotionIcon",bloomSocket.Require<Image>("item")));
            rows.Add(("promotionLight",bloomSocket.Require<RawImage>("light")));
            Label(promotion,"promotionCost",0,.59f,1,.40f,26,TextAlignmentOptions.Center,wrap:true);
            ActionButton(level,"clear","CancelButton",.337f,.86f,.13f,.10f,"clear");
            ActionButton(level,"autofill","Styles/Blue/ConfirmButton",.773f,.86f,.205f,.10f,"auto");
            var submit=CommonButton(level,"Styles/GreenCost/ConfirmButton",GrowthText+"level",.475f,.86f,.205f,.10f);
            var price=submit.GetComponent<BindingMap>();
            rows.Add(("submit",submit));
            rows.Add(("submitLabel",price.Require<GameText>("label")));
            rows.Add(("submitCost",price.Require<GameText>("cost")));

            var skills=Area(page,"Enhance skills",0,.09f,1,.91f);
            Obj("skillPage",skills);
            // unit_skill_renewal.csb anchors this group to the right and scales it with viewport height.
            var skillColumn=Area(skills,"Right skill column",0,0,1,1);
            skillColumn.anchorMin=skillColumn.anchorMax=new Vector2(1,.5f);
            skillColumn.pivot=new Vector2(1,.5f);
            skillColumn.sizeDelta=new Vector2(864,1092);
            skillColumn.anchoredPosition=Vector2.zero;
            var fit=skillColumn.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectRatio=864f/1092f;
            fit.aspectMode=AspectRatioFitter.AspectMode.HeightControlsWidth;
            skillColumn.anchorMin=new Vector2(1,0);
            skillColumn.anchorMax=Vector2.one;
            skillColumn.sizeDelta=new Vector2(skillColumn.sizeDelta.x,0);
            // unit_skill_renewal RIGHT sits 30 units inside the viewport's right edge.
            // Keep the source ramps behind the controls; their alpha is painted artwork.
            const float sourceColumnWidth=518.4f;
            Image SkillBacking(string name,string sprite,float x,float width,float height,Color32 tint)
            {
                var image=Picture(skillColumn,name,GrowthArt(sprite),
                    (sourceColumnWidth+x)/sourceColumnWidth,1-height/655f,width/sourceColumnWidth,height/655f);
                image.color=tint;
                return image;
            }
            var skillGradient=SkillBacking("SkillGradient","SkillPanelGradient",-403,450,654,new Color32(0,0,0,76));
            SourceOverlay.Apply(skillGradient);
            var skillBacking=SkillBacking("SkillBackdrop","SkillPanelRamp",-403,400,655,new Color32(8,14,23,153));
            SourceOverlay.Apply(skillBacking);
            skillBacking.type=Image.Type.Sliced;
            skillBacking.pixelsPerUnitMultiplier=1f/HomeDesignScale;
            ShadeSkillRim(skillBacking.rectTransform);
            var skillEdge=SkillBacking("SkillEdge","SkillPanelEdge",-404,1,655,new Color32(255,255,255,127));
            skillEdge.rectTransform.localScale=new Vector3(-1,1,1);

            BuildHeroSkillButton();
            const string hudArt="Assets/Game/Modules/BattleScene/Res/Textures/Hud/";
            var copperRim=Load<Sprite>(hudArt+"_cm_skill_frm.png");
            var selectionArt=Load<Sprite>(hudArt+"cm_select_skill.png");
            for(int i=0;i<3;i++)
            {
                var slot=Prefab(skillColumn,"HeroSkillButton",.044f,.044f+i*.153f,.155f,.124f);
                slot.name=global::AstralOath.Client.Core.NodeLabel.Format("Choose skill "+i);
                var shared=slot.GetComponent<BindingMap>();
                rows.Add(("skill"+i,shared.Require<GameButton>("button")));
                var icon=shared.Require<Image>("icon");
                // hud_skill.csb's 100-unit root deliberately offsets the art
                // and each frame so their painted centers, not PNG boxes, align.
                PlaceSourceSkillArt(icon,100,54,45,82*1.25f,84*1.25f);
                rows.Add(("skillIcon"+i,icon));
                var rim=Icon(slot,"skillRim"+i,0,0,1,1,copperRim);
                PlaceSourceSkillArt(rim,100,50.5f,47.5f,104,107);
                var selection=Icon(slot,"skillSelection"+i,0,0,1,1,selectionArt);
                PlaceSourceSkillArt(selection,100,51,49,114,120);
                selection.enabled=i==0;
                var soul=shared.Require<Image>("soul");
                rows.Add(("skillBurn"+i,soul));
            }
            var current=Icon(skillColumn,"currentIcon",.249f,.033f,.150f,.108f);
            var currentBadge=Prefab(current.rectTransform,"NotificationBadge",.65f,.015f,.37f,.285f);
            rows.Add(("currentRank",currentBadge.GetComponent<BindingMap>()));
            Label(skillColumn,"skillName",.404f,.025f,.455f,.073f,32);
            Label(skillColumn,"skillSoul",.404f,.110f,.288f,.055f,24,ink:new Color32(82,164,228,255));
            Label(skillColumn,"skillCooldown",.654f,.110f,.282f,.055f,24,TextAlignmentOptions.MidlineRight);
            Icon(skillColumn,"skillClock",.932f,.110f,.041f,.054f,CommonArt("cm_icon_etctime_b"));
            Image SkillRule(string name,float y)
            {
                var line=Picture(skillColumn,name,CommonArt("_bar_2"),.248f,y,.739f,.014f);
                line.type=Image.Type.Sliced;
                line.color=new Color32(203,199,193,135);
                return line;
            }
            rows.Add(("skillHeadDivider",SkillRule("Skill header divider",.176f)));
            rows.Add(("skillFooterRule",SkillRule("Skill footer divider",.626f).rectTransform));
            var description=Label(skillColumn,"skillText",.261f,.198f,.708f,.423f,26,
                TextAlignmentOptions.TopLeft,new Color32(164,164,164,255),true);
            description.richText=true;
            var next=Area(skillColumn,"Next enhancement",.243f,.653f,.72f,.077f);
            Obj("nextRank",next);
            Icon(next,"nextRankBadge",0,.07f,.107f,.82f,GrowthArt("_skillup_bg_un"));
            Label(next,"nextRankNumber",0,.05f,.107f,.82f,24,TextAlignmentOptions.Center,new Color32(180,179,178,255));
            Label(next,"skillRanks",.135f,0,.86f,.94f,24,TextAlignmentOptions.MidlineLeft,new Color32(169,168,168,255),true);
            var details=Button(Area(skillColumn,"Switch skill information",.880f,.023f,.092f,.074f),
                CommonArt("_btn_small_black"),Color.white);
            PressSprites(details,CommonArt("_btn_small_black"),CommonArt("_btn_small_black_p"));
            rows.Add(("skillDetails",details));
            Picture((RectTransform)details.transform,"Switch",GrowthArt("change_icon"),.17f,.21f,.66f,.56f,true)
                .color=new Color32(184,183,184,255);
            var skillGold=FindRewardIcon("token_gold");
            if(!skillGold)throw new System.InvalidOperationException("Missing original skill cost gold icon.");
            for(int i=0;i<7;i++)
            {
                var cost=Area(skillColumn,"Enhancement cost "+(i+1),.248f,.19f+i*.08f,.74f,.076f);
                Obj("costRow"+i,cost);
                Icon(cost,"costBadge"+i,0,.05f,.100f,.69f,GrowthArt("_skillup_bg_un"));
                Label(cost,"costRank"+i,0,.06f,.100f,.66f,22,TextAlignmentOptions.Center);
                Label(cost,"costEffect"+i,.12f,0,.42f,.89f,22,ink:RosterMuted,wrap:true);
                Icon(cost,"costMolaIcon"+i,.58f,.015f,.091f,.60f);
                Label(cost,"costMola"+i,.55f,.52f,.15f,.42f,21,TextAlignmentOptions.Center);
                Icon(cost,"costGoldIcon"+i,.77f,.02f,.09f,.59f,skillGold);
                Label(cost,"costGold"+i,.706f,.52f,.222f,.42f,21,TextAlignmentOptions.Center);
            }
            Icon(skillColumn,"molaIcon",.482f,.718f,.122f,.097f);
            Icon(skillColumn,"goldIcon",.646f,.720f,.117f,.092f,skillGold);
            Label(skillColumn,"molaCost",.443f,.787f,.20f,.064f,28,TextAlignmentOptions.Center);
            Label(skillColumn,"skillGold",.605f,.787f,.20f,.064f,28,TextAlignmentOptions.Center);
            ActionButton(skillColumn,"skillSubmit","ConfirmButton",.322f,.855f,.594f,.108f,"skill");
            var skillFx=Area(skills,"Skill enhancement light",0,0,1,1).gameObject.AddComponent<MerurinClaimEffect>();
            string skillFxPath=InventoryTextures+"Growth/ui_skill_enchant_eff";
            skillFx.Configure(Load<Texture2D>(skillFxPath+".png"),Load<TextAsset>(skillFxPath+".bytes"));
            skillFx.material=Load<Material>("Assets/Game/Common/Res/Materials/SourceAdditive.mat");
            skillFx.enabled=false;
            rows.Add(("skillLight",skillFx));

            var awaken=Area(page,"Awakening constellation",0,.09f,1,.91f);
            Obj("awakeningPage",awaken);
            var sky=Area(awaken,"Zodiac starfield",0,0,1,1).gameObject.AddComponent<RawImage>();
            sky.raycastTarget=false;
            sky.color=new Color(1,1,1,.91f);
            rows.Add(("zodiacSky",sky));
            Icon(awaken,"awakeningFace",.014f,.030f,.064f,.151f);
            Label(awaken,"awakeningIdentity",.085f,.043f,.19f,.058f,24,ink:RosterMuted);
            var awakeningName=Label(awaken,"awakeningTitle",.084f,.094f,.223f,.083f,41);
            var awakeningStars=GradeRow(awakeningName.rectTransform,"Awakening grade",0,0,.36f,1);
            rows.Add(("awakeningGrade",awakeningStars));
            Rule(awaken,.014f,.195f,.215f);
            Icon(awaken,"awakeningSign",.014f,.221f,.035f,.072f);
            Label(awaken,"awakeningSignName",.056f,.222f,.12f,.064f,33);
            var charts=JsonUtility.FromJson<HomeHeroArt.Constellations>(global::AstralOath.Editor.NameFiles.ReadAllText(InventoryTextures+"Growth/constellations.json"));
            for(int i=0;i<charts.signs.Max(s=>s.edges.Length);i++)
            {
                var line=Area(awaken,"Constellation path "+i,0,0,0,0);
                line.pivot=new Vector2(.5f,0);
                Paint(line,GrowthArt("cm_select_lineoff"),Color.white);
                rows.Add(("constellationEdge"+i,line));
            }
            var stoneCatalog=Area(awaken,"Stone source sprites",0,0,0,0);
            foreach(var color in new[]{"green","red","blue","yellow","purple"})
                Icon(stoneCatalog,"stone"+color,0,0,0,0,GrowthArt("hero_jodiac_stone_"+color));
            stoneCatalog.gameObject.SetActive(false);
            for(int i=0;i<12;i++)
            {
                if(i>=6)
                {
                    var minor=Picture(awaken,"Path star "+i,GrowthArt("hero_jodiac_stone_none"),0,0,.018f,.04f,true);
                    rows.Add(("constellationMinor"+(i-6),minor.rectTransform));
                    continue;
                }
                var node=Area(awaken,"Awakening "+(i+1),0,0,.044f,.100f);
                var action=Button(node,GrowthArt("hero_jodiac_stone_green"),Color.white);
                ((Image)action.targetGraphic).preserveAspect=true;
                rows.Add(("node"+i,action));
                Icon(node,"nodeLock"+i,-.02f,.57f,.36f,.34f,Art("cm_icon_etclock"));
                if (i==2)Icon(node,"nodeSkill",.60f,.55f,.60f,.52f);
            }
            Label(awaken,"awakeningText",.016f,.335f,.183f,.42f,25,TextAlignmentOptions.TopLeft,RosterMuted,true);
            ActionButton(awaken,"awakenSubmit","ConfirmButton",.766f,.748f,.206f,.097f,"usePotion");
            Icon(awaken,"awakeningPotionIcon",.774f,.753f,.042f,.085f);
            Label(awaken,"awakeningPotionStock",.809f,.762f,.052f,.061f,26,TextAlignmentOptions.Center,RosterLevelColor);
            var nativeAwaken=CommonButton(awaken,"ConfirmButton",GrowthText+"awakening",.766f,.86f,.206f,.10f);
            nativeAwaken.interactable=false;
            var back=SharedHeaderBack(Area(page,"Growth header back",0,0,1,.092f));
            rows.Add(("back",back));
            rows.Add(("title",AccountPageTitle(page,"title")));
            PlaceAccountHeader(page,AccountHeaderPage.Growth);
            Label(page,"status",.30f,.905f,.41f,.06f,25,TextAlignmentOptions.Center);
            var prelude=Area(host,"Promotion item light",0,0,1,1);
            Obj("potionPrelude",prelude);
            Paint(prelude,null,Color.black,true);
            Cover(prelude,"Night sky",RosterArt("base_unit_blue"), referenceBackdrop: true);
            var potionActor=Area(prelude,"Promotion portrait",0,0,1,1).gameObject.AddComponent<RawImage>();
            potionActor.raycastTarget=false;
            rows.Add(("potionLive",potionActor));
            var potionSocket=PlacePromotionOffering(offering,prelude,0,1);
            rows.Add(("potionItem",potionSocket.Require<Image>("item")));
            rows.Add(("potionLight",potionSocket.Require<RawImage>("light")));
            prelude.gameObject.SetActive(false);
            var resultBackdrop=Area(host,"Darkened previous page",0,0,1,1);
            Paint(resultBackdrop,null,new Color32(12,13,16,255));
            resultBackdrop.gameObject.AddComponent<CanvasGroup>();
            Obj("resultBackdrop",resultBackdrop);
            resultBackdrop.gameObject.SetActive(false);
            var result=Area(host,"Growth result",0,0,1,1);
            Obj("result",result);
            var dismiss=Button(result,null,Color.clear); dismiss.KeepBrightnessOnPress=true;
            rows.Add(("closeResult",dismiss));
            const float stripHeight=491f/720f;
            const float stripTop=(1f-stripHeight)*.5f;
            var strip=Paint(Area(result,"Result strip",0,stripTop,1,stripHeight),null,Color.white,false,true);
            ResultBannerArt.Apply(strip);
            // dlg_promote_levelup/content/clipping_deco: the second original
            // 491-unit banner (alpha242, shifted down1) is clipped to y9..482.
            var inset=Area(strip.rectTransform,"SourceInset",0,9f/491f,1,473f/491f);
            inset.gameObject.AddComponent<RectMask2D>();
            var inner=Paint(Area(inset,"InsetBanner",0,0,1,1),null,Color.white,false,true);
            inner.rectTransform.offsetMin=new Vector2(0,-10*ResultBannerArt.SourceScale);
            inner.rectTransform.offsetMax=new Vector2(0,8*ResultBannerArt.SourceScale);
            ResultBannerArt.Apply(inner,242);
            var deco=Picture(result,"Portrait stars",GrowthArt("dlg_promote_deco1"),.0f,.18f,.32f,.65f);
            deco.color=new Color32(255,255,255,125);
            var corner=Picture(result,"Bottom stars",GrowthArt("renew_glow_quick_deco_2"),.58f,.51f,.405f,.30f);
            corner.color=new Color32(187,195,210,44);
            var mask=Area(result,"Portrait bounds",0,.012f,.349f,.821f);
            mask.gameObject.AddComponent<RectMask2D>();
            Icon(mask,"resultFace",0,0,1,1);
            var portraitFeather=PotionPortraitMaterial();
            mask.GetComponentInChildren<Image>().material=portraitFeather;
            var resultLive=Area(mask,"Animated result portrait",0,0,1,1).gameObject.AddComponent<RawImage>();
            resultLive.material=portraitFeather;
            resultLive.raycastTarget=false;
            rows.Add(("resultLive",resultLive));
            var title=Label(result,"resultTitle",.350f,.185f,.51f,.102f,46);
            var titleStroke=FontOutlinePreset(Home+"Res/Materials/GrowthResultEmphasis.mat",font,Color.white,.18f);
            var bodyStroke=FontOutlinePreset(Home+"Res/Materials/GrowthResultBody.mat",font,new Color32(26,26,26,255),.17f);
            title.fontSharedMaterial=titleStroke;
            Rule(result,.345f,.275f,.42f);
            Label(result,"resultDescription",.35f,.299f,.49f,.066f,25,ink:RosterMuted).fontSharedMaterial=bodyStroke;
            Paint(Area(result,"Level highlight",.283f,.385f,.558f,.085f),
                InventoryArt("Equipment/Management/_gradient_side"),new Color32(49,85,120,150));
            Label(result,"resultRankCaption",.349f,.391f,.145f,.072f,34).fontSharedMaterial=titleStroke;
            var resultRank=Label(result,"resultRank",.462f,.390f,.135f,.077f,44,TextAlignmentOptions.MidlineRight,RosterLevelColor);
            resultRank.richText=true;
            resultRank.fontStyle=FontStyles.Bold;
            resultRank.characterSpacing=-4;
            // dlg_promote_levelup/n_bonus_stat0: retain the original .8 scale,
            // two 43x30 prefix sprites and one bitmap text per level. A single
            // proportional "Lv.14 > Lv.17" label shifts both source positions.
            var levelArt=Area(result,"ResultLevelArt",0,0,1,1);
            Obj("resultLevelArt",levelArt);
            const float levelTop=296.5f/720f;
            foreach(var entry in new[]{("resultLevelBefore",650f),("resultLevelAfter",746f)})
            {
                Picture(levelArt,entry.Item1+"Tag",InventoryArt("Catalog/hero_lv_artiskill"),
                    entry.Item2/1280f,levelTop,43*.8f/1280f,24f/720f,true);
                BitmapNumeralLabel(Label(levelArt,entry.Item1,(entry.Item2+43*.8f)/1280f,
                    levelTop,64f/1280f,24f/720f,36,TextAlignmentOptions.MidlineLeft,Color.white),HeroLevelBitmapDigits(),10);
            }
            Picture(levelArt,"ResultLevelArrow",Art("cm_icon_etcarrow2"),
                (731f-15*.51f*.5f)/1280f,(720f-412.5f-24*.51f*.5f)/720f,
                15*.51f/1280f,24*.51f/720f,true).color=new Color32(255,120,0,255);
            levelArt.gameObject.SetActive(false);
            var gainColor=new Color32(197,143,66,255);
            var gainSprite=RosterArt("cm_icon_etccompu");
            Icon(result,"resultRankArrow",.630f,.412f,.009f,.025f,gainSprite);
            Label(result,"resultRankGain",.646f,.390f,.093f,.077f,40,ink:gainColor).fontStyle=FontStyles.Bold;
            var statIcons=new[]{RosterArt("cm_icon_etcbp"),InventoryArt("Equipment/cm_icon_stat_att"),
                InventoryArt("Equipment/cm_icon_stat_def"),InventoryArt("Equipment/cm_icon_stat_max_hp")};
            for(int i=0;i<4;i++)
            {
                float top=.50f+i*.044f;
                Picture(result,"Stat icon "+i,statIcons[i],.349f,top,.016f,.036f,true).color=RosterMuted;
                Label(result,"resultName"+i,.368f,top,.099f,.04f,28,ink:RosterMuted).fontSharedMaterial=bodyStroke;
                Label(result,"resultBefore"+i,.469f,top,.078f,.04f,29,TextAlignmentOptions.MidlineRight,RosterMuted).fontSharedMaterial=bodyStroke;
                Label(result,"resultAfter"+i,.555f,top,.073f,.04f,29,ink:RosterLevelColor);
                Icon(result,"resultDeltaArrow"+i,.630f,top+.010f,.008f,.018f,gainSprite);
                Label(result,"resultBonus"+i,.646f,top,.083f,.04f,28,ink:gainColor).fontSharedMaterial=bodyStroke;
            }
            Text(result,"Close",GrowthText+"close",23,.3f,.936f,.4f,.055f,RosterMuted,TextAlignmentOptions.Center);
            // dlg_promote_levelup / CENTER / content / n_eff is at (640,374)
            // in the 1280x491 content panel centred on design pixel y=360.
            var lightOrigin=Area(result,"Title effect anchor",0,(720f-360f+245.5f-374f)/720f,1,0);
            rows.Add(("resultLightOrigin",lightOrigin));
            var resultFx=Area(host,"Growth result title light",0,0,1,1).gameObject.AddComponent<MerurinClaimEffect>();
            string resultFxPath=InventoryTextures+"Growth/uieff_msgbox_title";
            resultFx.Configure(Load<Texture2D>(resultFxPath+".png"),Load<TextAsset>(resultFxPath+".bytes"));
            resultFx.material=Load<Material>("Assets/Game/Common/Res/Materials/SourceAdditive.mat");
            resultFx.color=new Color32(169,224,255,142);
            resultFx.enabled=false;
            rows.Add(("resultLight",resultFx));
            var modal=Area(host,"Memory imprint",0,0,1,1);
            Obj("imprintModal",modal);
            // Match the source gray veil in the Linear canvas: white ink ~60/255,
            // dark floor ~14/255. A black .88 veil leaves white ink at ~98/255.
            var close=Button(modal,null,Color.white);
            close.image.material=SourceBackdropMaterial();
            close.KeepBrightnessOnPress=true;rows.Add(("closeImprint",close));
            var card=Area(modal,"Imprint effects",.247f,.079f,.506f,.838f);
            Paint(card,Art("renew_popup_bg_alpha"),Color.black,true,true);
            // A face handler consumes bubbling clicks before they reach the backdrop.
            // The shared panel controller suppresses brightness feedback on inset cards.
            var faceBlocker=card.gameObject.AddComponent<GameButton>();
            faceBlocker.targetGraphic=card.GetComponent<Image>();
            faceBlocker.image.raycastTarget=true;
            faceBlocker.transition=UnityEngine.UI.Selectable.Transition.None;
            faceBlocker.FeedbackSound=GameUiFeedback.Sound.Silent;
            card=Area(card,"Imprint face",0,0,1,1);
            Paint(card,Art("renew_popup_bg_alpha"),Color.white,true,true);
            Text(card,"Title",GrowthText+"imprintTitle",37,.04f,.032f,.92f,.085f,alignment:TextAlignmentOptions.Center);
            Text(card,"Explanation",GrowthText+"imprintIntro",24,.06f,.126f,.88f,.08f,RosterMuted,TextAlignmentOptions.Center);
            Rule(card,.045f,.211f,.91f);
            Text(card,"Select dedication",GrowthText+"imprintSelect",32,.061f,.203f,.85f,.072f);
            Label(card,"imprintSummary",.06f,.265f,.88f,.078f,25,ink:RosterMuted,wrap:true);
            var grades=InventoryScroll(card,"Imprint grades",.035f,.557f,.93f,.43f);
            rows.Add(("imprintScroll",grades));
            var samples=Area(card,"Imprint artwork",0,0,1,1);
            foreach(string rank in new[]{"D","C","B","A","S","SS","SSS"})
                Icon(samples,"rankArt"+rank,0,0,1,1,GrowthArt("hero_dedi_a_"+rank.ToLowerInvariant()));
            Icon(samples,"dualAttackArt",0,0,1,1,GrowthArt("cm_icon_stat_coop"));
            samples.gameObject.SetActive(false);
            for(int column=0;column<2;column++)
            {
                bool release=column==0;
                string key=release?"release":"focus";
                float x=release?.042f:.519f;
                var iconTint=new Color32(101,113,122,255);
                Icon(card,key+"Mark",x,.371f,.071f,.077f,release?null:GrowthArt("hero_dedi_type2")).color=iconTint;
                Icon(card,key+"Lock",x+.046f,.411f,.033f,.042f,Art("cm_icon_etclock")).color=iconTint;
                Text(card,key+" title",GrowthText+key,29,x+.080f,.371f,.34f,.075f,new Color32(110,119,128,255));
                Text(card,key+" description",GrowthText+key+"Description",25,x,.458f,.442f,.085f,new Color32(96,113,127,255),TextAlignmentOptions.TopLeft,true);
                for(int i=0;i<7;i++)
                {
                    var row=Area(grades.content,key+" grade "+i,release?0:.50f,0,.50f,0);
                    row.pivot=new Vector2(.5f,1);
                    row.sizeDelta=new Vector2(0,90);
                    row.anchoredPosition=new Vector2(0,-90*i);
                    Obj(key+"Row"+i,row);
                    Icon(row,key+"Rank"+i,.001f,.17f,.125f,.64f);
                    Icon(row,key+"Stat"+i,.139f,.22f,.062f,.54f);
                    Label(row,key+"Value"+i,.218f,.04f,.774f,.93f,28);
                }
            }
            Text(modal,"Close",GrowthText+"close",24,.3f,.936f,.4f,.055f,RosterMuted,TextAlignmentOptions.Center);
            Bind(host,rows.ToArray());
            GrowthRectAuthor.ConfigureTraining(host.GetComponent<BindingMap>());
            GrowthSkillAuthor.ConfigureNew(host.GetComponent<BindingMap>());
            GrowthResultAuthor.ConfigureNew(host.GetComponent<BindingMap>());
            GrowthImprintAuthor.ConfigureNew(host.GetComponent<BindingMap>());
            GrowthPageAuthor.ConfigureNew(host.GetComponent<BindingMap>());
            GrowthNumberAuthor.Configure(host.GetComponent<BindingMap>());
            outer.Add(("growth",host.GetComponent<BindingMap>()));
            page.gameObject.SetActive(false);result.gameObject.SetActive(false);modal.gameObject.SetActive(false);
            BuildHeroFormControls(root, shelter, outer);
            BuildTransferPrompt(root,outer);
        }
        private static void BuildGrowthSourceVignettes(RectTransform page)
        {
            // These are background layers. The portrait, circle and original feet-only
            // foreground are created afterwards, so actor mesh brightness stays native.
            var backdrop=Area(page,"SourceVignettes",0,0,1,1);
            RectTransform NativeStage(string name,bool right)
            {
                var stage=Area(backdrop,name,0,0,1,1);
                stage.anchorMin=new Vector2(right?1:0,0);
                stage.anchorMax=new Vector2(right?1:0,1);
                stage.pivot=new Vector2(right?1:0,.5f);
                stage.sizeDelta=new Vector2(1280*HomeDesignScale,0);
                var fit=stage.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode=AspectRatioFitter.AspectMode.HeightControlsWidth;
                fit.aspectRatio=1280f/720f;
                return stage;
            }
            // hero_detail_base/_grow_s: size20x113, scale(37.25,-3.53), rotation90.
            var left=Picture(NativeStage("LeftNativeStage",false),"LeftSourceShade",Art("_grow_s"),
                (135.997f-745f*.5f)/1280f,(360f-398.89f*.5f)/720f,745f/1280f,398.89f/720f);
            left.rectTransform.localScale=new Vector3(1,-1,1);
            left.rectTransform.localRotation=Quaternion.Euler(0,0,-90);
            ApplyLeftShade(left);
            // top_bar/glow_r: top-right overhang280, scale(-1.8,1.5), alpha191.
            var header=Picture(NativeStage("HeaderNativeStage",true),"GrowthHeaderGlow",GrowthArt("GrowthHeaderGlow"),
                192f/1280f,-.63f/720f,1368f/1280f,120f/720f);
            header.rectTransform.localScale=new Vector3(-1,1,1);
            header.color=new Color32(19,27,40,191);
            SourceOverlay.Apply(header);
        }

        private static Material SourceBackdropMaterial()
        {
            const string path="Assets/Game/Common/Res/Materials/SourceBackdrop.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material)
            {
                material=new Material(Shader.Find("UI/Default"));
                AssetDatabase.CreateAsset(material,path);
            }
            // A material uniform retains dark linear-light precision. Canvas vertex
            // Color32 quantization otherwise jumps between dark floors 12 and 21.
            material.SetVector("_Color",new Vector4(.064f,.064f,.064f,.9604f));
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }
    }
}
