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
        const string GrowthText = "home.growth.";
        static Sprite GrowthArt(string key) => InventoryArt("Growth/" + key);

        static void BuildHeroGrowth(RectTransform root, List<(string Key,Object Target)> outer)
        {
            var detail = (RectTransform)outer.First(x=>x.Key=="rosterDetail").Target;
            var heroTab = Button(Area(detail,"Open hero growth overview",0,.091f,.058f,.101f),null,Color.clear);
            var equipmentTab = Button(Area(detail,"Open equipment overview",0,.194f,.058f,.101f),null,Color.clear);
            outer.Add(("growthHeroTab",heroTab));
            outer.Add(("growthEquipmentTab",equipmentTab));
            outer.Add(("growthEquipmentHighlight",detail.Find("Equipment tab highlight").gameObject));
            var overview = Area(detail,"Hero growth overview",0,0,1,1);
            outer.Add(("growthOverview",overview.gameObject));
            foreach(var item in detail.Cast<Transform>().ToArray())
            {
                string n=item.name;
                if(n=="Hero equipment slots" || n=="Active equipment sets" || n=="Inspect equipment"
                    || n.StartsWith("roster_") || n.StartsWith("Stat ") || n.StartsWith("Total bonus"))
                    if (!item.GetComponent<CanvasGroup>()) item.gameObject.AddComponent<CanvasGroup>();
            }
            Picture(overview,"Selected hero category",InventoryArt("_tap_select_blue"),0,.094f,.078f,.087f);
            Picture(overview,"Hero",RosterArt("icon_menu_hero"),.010f,.102f,.038f,.066f,true);
            var xp = Picture(overview,"XP rail",GrowthArt("_progress_bg"),.071f,.323f,.17f,.014f);
            var fill = Picture(xp.rectTransform,"Fill",GrowthArt("_progress_bar"),0,0,1,1);
            fill.type=Image.Type.Filled;
            fill.fillMethod=Image.FillMethod.Horizontal;
            outer.Add(("heroGrowthXpFill",fill));
            outer.Add(("heroGrowthXp",Text(overview,"Experience",null,20,.07f,.303f,.171f,.048f,Color.white,TextAlignmentOptions.Center)));
            outer.Add(("growthImprintIcon",Picture(detail,"Imprint formation",null,.072f,.366f,.045f,.078f,true)));
            outer.Add(("growthImprintTitle",Text(detail,"Imprint status",null,23,.119f,.36f,.094f,.094f,RosterMuted,wrap:true)));
            var inspect=Button(Area(detail,"Inspect imprint",.214f,.367f,.034f,.066f),CommonArt("_btn_small_black"),Color.white);
            Picture((RectTransform)inspect.transform,"Inspect",Art("cm_icon_etczoomer"),.16f,.16f,.68f,.68f,true);
            outer.Add(("growthInspectImprint",inspect));
            for(int i=0;i<3;i++)
            {
                var skill = Button(Area(overview,"Hero skill "+i,.073f+i*.057f,.486f,.051f,.105f),null,Color.clear);
                outer.Add(("heroGrowthSkill"+i,skill));
                outer.Add(("heroGrowthSkillArt"+i,Picture((RectTransform)skill.transform,"Skill",null,0,0,1,1,true)));
            }
            var shelter=Area(overview,"Growth sanctuary",.071f,.612f,.172f,.074f);
            Picture(shelter,"Sanctuary",GrowthArt("icon_quick_blessing"),.01f,.12f,.15f,.75f,true);
            Text(shelter,"Caption",GrowthText+"goToShelter",24,.20f,.05f,.61f,.90f,RosterMuted,TextAlignmentOptions.Center);
            Picture(shelter,"Right arrow",Art("cm_icon_etcarrow2"),.90f,.23f,.085f,.53f,true);
            var profile=Picture(overview,"Hero profile",RosterArt("icon_menu_profile"),.073f,.825f,.029f,.056f,true);
            profile.color=RosterMuted;
            var utilityIcons=new[]{CommonArt("cm_icon_etcleader"),GrowthArt("icon_menu_favorite"),InventoryArt("Bag/cm_icon_etclockun"),GrowthArt("icon_menu_share_chat")};
            for(int i=0;i<utilityIcons.Length;i++)
                Picture(overview,"Hero action "+i,utilityIcons[i],.071f+i*.040f,.924f,.025f,.052f,true).color=RosterMuted;
            string[] keys={"skill","level","imprint","awakening"};
            string[] icons={"icon_menu_mura","icon_menu_heroup","hero_dedi_type2","icon_menu_awake"};
            for(int i=0;i<keys.Length;i++)
            {
                var button=Button(Area(overview,"Open "+keys[i],.387f+i*.073f,.810f,.065f,.134f),RosterArt("_btn_blue_r"),Color.white);
                var buttonRect=(RectTransform)button.transform;
                ((Image)button.targetGraphic).preserveAspect=true;
                Picture(buttonRect,"Icon",GrowthArt(icons[i]),.22f,.16f,.56f,.59f,true);
                Text(buttonRect,"Caption",GrowthText+keys[i],23,-.21f,.91f,1.42f,.35f,alignment:TextAlignmentOptions.Center);
                outer.Add(("growthOpen"+keys[i],button));
            }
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
            Cover(page,"Night sky",RosterArt("base_unit_blue"));
            var bg=page.GetComponentInChildren<Image>();
            bg.raycastTarget=true;
            rows.Add(("page",page.gameObject));
            void Obj(string key,RectTransform rect)=>rows.Add((key,rect.gameObject));
            GameText Label(RectTransform parent,string key,float x,float y,float w,float h,float size,
                TextAlignmentOptions alignment=TextAlignmentOptions.MidlineLeft, Color? ink=null,bool wrap=false)
            {
                var label=Text(parent,key,null,size,x,y,w,h,ink,alignment,wrap);
                rows.Add((key,label));
                return label;
            }
            void Icon(RectTransform parent,string key,float x,float y,float w,float h,Sprite sprite=null)
                =>rows.Add((key,Picture(parent,key,sprite,x,y,w,h,true)));
            void Hit(RectTransform parent,string key,float x,float y,float w,float h)
                =>rows.Add((key,Button(Area(parent,key,x,y,w,h),null,Color.clear)));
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
            var level=Area(page,"Level and promotion",0,.09f,1,.91f);
            Obj("training",level);
            rows.Add(("trainingControls",level.gameObject.AddComponent<CanvasGroup>()));
            Paint(Area(level,"Item list backing",.754f,0,.246f,1),null,Black(.68f));
            Paint(Area(level,"Stats divider",.252f,.027f,.001f,.94f),null,new Color32(166,129,74,114));
            Label(level,"identity",.021f,.014f,.219f,.065f,25);
            Label(level,"name",.021f,.084f,.219f,.085f,49);
            Rule(level,.019f,.169f,.219f);
            Label(level,"stars",.021f,.180f,.215f,.06f,37,ink:new Color32(254,184,48,255));
            Label(level,"level",.021f,.243f,.21f,.08f,43,ink:RosterLevelColor);
            Rule(level,.019f,.318f,.219f);
            Picture(level,"Combat power",RosterArt("cm_icon_etcbp"),.022f,.342f,.020f,.046f,true);
            Label(level,"powerLabel",.047f,.331f,.076f,.070f,37);
            Label(level,"powerValues",.117f,.331f,.132f,.070f,37,TextAlignmentOptions.MidlineRight).richText=true;
            Label(level,"statsNames",.023f,.411f,.087f,.334f,30,TextAlignmentOptions.TopLeft,RosterMuted).lineSpacing=9;
            Label(level,"statsValues",.102f,.411f,.144f,.334f,30,TextAlignmentOptions.TopRight,Color.white).lineSpacing=9;
            Rule(level,.019f,.752f,.22f);
            Label(level,"cap",.021f,.765f,.219f,.078f,32,ink:RosterLevelColor);
            Icon(level,"trainingImprint",.022f,.861f,.049f,.078f);
            Label(level,"trainingImprintStat",.073f,.853f,.142f,.087f,26,TextAlignmentOptions.MidlineLeft,RosterMuted,true);
            foreach(bool previous in new[]{true,false})
            {
                string name=previous?"previousTrainingHero":"nextTrainingHero";
                var rect=Area(level,name,previous?.250f:.680f,.252f,.079f,.225f);
                rows.Add((name,Button(rect,null,Color.clear)));
                var arrow=Picture(rect,"Arrow",GrowthArt("_cm_arrow_big"),0,0,1,1,true);
                if(previous)arrow.rectTransform.localScale=new Vector3(-1,1,1);
            }
            Picture(level,"Information",Art("cm_icon_etcinfor"),.490f,.734f,.022f,.041f,true).color=new Color32(164,169,174,185);
            Label(level,"trainingHint",.290f,.764f,.43f,.057f,24,TextAlignmentOptions.Center,new Color32(180,183,185,208));
            Label(level,"itemHeading",.771f,.012f,.209f,.06f,28,ink:RosterLevelColor);
            Rule(level,.768f,.076f,.218f);
            for (int i=0;i<4;i++)
            {
                float y=.101f+i*.181f;
                var row=Area(level,"Material "+i,.766f,y,.221f,.164f);
                var choose=Button(row,CommonArt("_btn_small_black"),Color.white);
                rows.Add(("row"+i,choose));
                Icon(row,"materialIcon"+i,.036f,.106f,.238f,.77f);
                Label(row,"materialName"+i,.292f,.085f,.403f,.79f,31,wrap:true);
                Label(row,"stock"+i,.688f,.09f,.30f,.80f,24,TextAlignmentOptions.Center,wrap:true).richText=true;
            }
            var penguins=Area(level,"Selected penguins",.346f,.403f,.31f,.36f);
            Obj("penguins",penguins);
            Label(penguins,"gainedExperience",0,-.27f,1,.24f,39,TextAlignmentOptions.Center,RosterLevelColor);
            Picture(penguins,"Experience rail",GrowthArt("_progress_bg"),0,.13f,1,.066f);
            var projectedExperience=Picture(penguins,"Projected experience",GrowthArt("_progress_bar"),.006f,.145f,.988f,.034f);
            projectedExperience.type=Image.Type.Filled;
            projectedExperience.fillMethod=Image.FillMethod.Horizontal;
            rows.Add(("progressRail",projectedExperience));
            Label(penguins,"progress",.07f,-.013f,.81f,.14f,24,TextAlignmentOptions.Center);
            var badge=Picture(penguins,"Level gain badge",GrowthArt("_upgrade_num_orange2"),.905f,.061f,.143f,.17f);
            rows.Add(("gainBadge",badge.gameObject));
            var bonus=Label(penguins,"levelGain",.905f,.060f,.143f,.17f,26,TextAlignmentOptions.Center,Color.white);
            bonus.fontStyle=FontStyles.Bold;
            for(int i=0;i<3;i++)
            {
                var slot=Area(penguins,"Remove ingredient "+i,.17f+i*.218f,.23f,.209f,.70f);
                var remove=Button(slot,GrowthArt("cm_material_slot"),Color.white);
                rows.Add(("remove"+i,remove));
                Icon(slot,"chosenIcon"+i,.06f,0,.88f,.71f);
                Label(slot,"chosenCount"+i,0,.70f,1,.30f,27,TextAlignmentOptions.Center);
            }
            var promotion=Area(level,"Selected bloom",.365f,.365f,.27f,.409f);
            Obj("promote",promotion);
            Picture(promotion,"Bloom setting",GrowthArt("upgrade_star"),.22f,-.15f,.56f,1.0f,true);
            Icon(promotion,"promotionIcon",.32f,.03f,.36f,.64f);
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
            Paint(Area(skills,"Skill description backing",.723f,0,.277f,1),null,Black(.75f));
            for(int i=0;i<3;i++)
            {
                var button=Button(Area(skills,"Choose skill "+i,.659f,.026f+i*.159f,.062f,.142f),null,Color.clear);
                rows.Add(("skill"+i,button));
                Icon((RectTransform)button.transform,"skillIcon"+i,0,0,1,1);
            }
            Icon(skills,"currentIcon",.733f,.035f,.058f,.125f);
            Label(skills,"skillName",.792f,.019f,.16f,.090f,36);
            Label(skills,"skillSoul",.792f,.112f,.199f,.067f,23);
            Rule(skills,.732f,.18f,.255f);
            Label(skills,"skillText",.738f,.193f,.24f,.41f,25,TextAlignmentOptions.TopLeft,RosterMuted,true);
            rows.Add(("skillFooterRule",Rule(skills,.732f,.718f,.255f).rectTransform));
            Label(skills,"skillRanks",.738f,.639f,.243f,.16f,23,TextAlignmentOptions.TopLeft,Color.white,true);
            Hit(skills,"skillDetails",.952f,.026f,.041f,.092f);
            Picture(skills,"Switch skill backing",RosterArt("_btn_blue_r"),.957f,.032f,.030f,.065f,true).color=new Color32(62,65,66,245);
            Picture(skills,"Switch skill information",GrowthArt("change_icon"),.962f,.044f,.020f,.040f,true).color=new Color32(202,199,191,255);
            var skillGold=AssetDatabase.FindAssets("token_gold t:Sprite").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Sprite>).FirstOrDefault();
            for(int i=0;i<7;i++)
            {
                var cost=Area(skills,"Enhancement cost "+(i+1),.732f,.19f+i*.08f,.256f,.076f);
                Obj("costRow"+i,cost);
                Icon(cost,"costBadge"+i,.00f,.05f,.100f,.69f,GrowthArt("_skillup_bg_un"));
                Label(cost,"costRank"+i,0,.06f,.100f,.66f,22,TextAlignmentOptions.Center);
                Label(cost,"costEffect"+i,.12f,0,.42f,.89f,22,ink:RosterMuted,wrap:true);
                Icon(cost,"costMolaIcon"+i,.58f,.015f,.091f,.60f);
                Label(cost,"costMola"+i,.55f,.52f,.15f,.42f,21,TextAlignmentOptions.Center);
                Icon(cost,"costGoldIcon"+i,.77f,.02f,.09f,.59f,skillGold);
                Label(cost,"costGold"+i,.706f,.52f,.222f,.42f,21,TextAlignmentOptions.Center);
            }
            Icon(skills,"molaIcon",.793f,.733f,.034f,.088f);
            Icon(skills,"goldIcon",.849f,.733f,.034f,.088f,skillGold);
            Label(skills,"molaCost",.775f,.795f,.073f,.054f,24,TextAlignmentOptions.Center);
            Label(skills,"skillGold",.829f,.795f,.073f,.054f,24,TextAlignmentOptions.Center);
            ActionButton(skills,"skillSubmit","ConfirmButton",.762f,.86f,.204f,.10f,"skill");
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
            Label(awaken,"awakeningTitle",.084f,.094f,.223f,.083f,41);
            Rule(awaken,.014f,.195f,.215f);
            Icon(awaken,"awakeningSign",.014f,.221f,.035f,.072f);
            Label(awaken,"awakeningSignName",.056f,.222f,.12f,.064f,33);
            var charts=JsonUtility.FromJson<HomeHeroArt.Constellations>(System.IO.File.ReadAllText(InventoryTextures+"Growth/constellations.json"));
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
            Cover(prelude,"Night sky",RosterArt("base_unit_blue"));
            var potionActor=Area(prelude,"Promotion portrait",0,0,1,1).gameObject.AddComponent<RawImage>();
            potionActor.raycastTarget=false;
            rows.Add(("potionLive",potionActor));
            Picture(prelude,"Potion setting",GrowthArt("upgrade_star"),.424f,.419f,.152f,.295f,true);
            Icon(prelude,"potionItem",.451f,.472f,.098f,.189f);
            prelude.gameObject.SetActive(false);
            var result=Area(host,"Growth result",0,0,1,1);
            Obj("result",result);
            var dismiss=Button(result,null,Color.clear); dismiss.KeepBrightnessOnPress=true;
            rows.Add(("closeResult",dismiss));
            Paint(Area(result,"Darkened previous page",0,0,1,1),null,new Color32(12,13,16,254));
            Paint(Area(result,"Midnight underlay",0,.16f,1,.677f),null,new Color32(9,18,31,244));
            Paint(Area(result,"Result strip",0,.16f,1,.677f),Art("Draft/renew_popup_bg_2_alpha"),Color.white);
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
            Label(result,"resultTitle",.350f,.185f,.51f,.102f,48);
            Rule(result,.345f,.275f,.42f);
            Label(result,"resultDescription",.35f,.299f,.49f,.066f,25,ink:RosterMuted);
            Paint(Area(result,"Level highlight",.283f,.385f,.558f,.085f),
                InventoryArt("Equipment/Management/_gradient_side"),new Color32(49,85,120,150));
            Label(result,"resultRankCaption",.349f,.391f,.145f,.072f,34);
            Label(result,"resultRank",.486f,.390f,.135f,.077f,44,TextAlignmentOptions.MidlineRight,RosterLevelColor).richText=true;
            var gainColor=new Color32(197,143,66,255);
            var gainSprite=RosterArt("cm_icon_etccompu");
            Icon(result,"resultRankArrow",.630f,.412f,.009f,.025f,gainSprite);
            Label(result,"resultRankGain",.646f,.390f,.093f,.077f,40,ink:gainColor);
            var statIcons=new[]{RosterArt("cm_icon_etcbp"),InventoryArt("Equipment/cm_icon_stat_att"),
                InventoryArt("Equipment/cm_icon_stat_def"),InventoryArt("Equipment/cm_icon_stat_max_hp")};
            for(int i=0;i<4;i++)
            {
                float top=.50f+i*.044f;
                Picture(result,"Stat icon "+i,statIcons[i],.349f,top,.016f,.036f,true).color=RosterMuted;
                Label(result,"resultName"+i,.368f,top,.099f,.04f,28,ink:RosterMuted);
                Label(result,"resultBefore"+i,.469f,top,.078f,.04f,29,TextAlignmentOptions.MidlineRight,RosterMuted);
                Label(result,"resultAfter"+i,.555f,top,.073f,.04f,29,ink:RosterLevelColor);
                Icon(result,"resultDeltaArrow"+i,.630f,top+.010f,.008f,.018f,gainSprite);
                Label(result,"resultBonus"+i,.646f,top,.083f,.04f,28,ink:gainColor);
            }
            Text(result,"Close",GrowthText+"close",23,.3f,.936f,.4f,.055f,RosterMuted,TextAlignmentOptions.Center);
            var modal=Area(host,"Memory imprint",0,0,1,1);
            Obj("imprintModal",modal);
            var close=Button(modal,null,Black(.88f));close.KeepBrightnessOnPress=true;rows.Add(("closeImprint",close));
            var card=Area(modal,"Imprint effects",.247f,.079f,.506f,.838f);
            Paint(card,Art("renew_popup_bg_alpha"),Color.black,true,true);
            card=Area(card,"Imprint face",0,0,1,1);
            Paint(card,Art("renew_popup_bg_alpha"),Color.white,true,true);
            Text(card,"Title",GrowthText+"imprintTitle",37,.04f,.032f,.92f,.085f,alignment:TextAlignmentOptions.Center);
            Text(card,"Explanation",GrowthText+"imprintIntro",24,.06f,.126f,.88f,.08f,RosterMuted,TextAlignmentOptions.Center);
            Rule(card,.045f,.211f,.91f);
            Text(card,"Select dedication",GrowthText+"imprintSelect",32,.061f,.203f,.85f,.072f);
            Label(card,"imprintSummary",.06f,.265f,.88f,.078f,25,ink:RosterMuted,wrap:true);
            var grades=InventoryScroll(card,"Imprint grades",.035f,.557f,.93f,.43f);
            rows.Add(("imprintScroll",grades));
            for(int column=0;column<2;column++)
            {
                bool release=column==0;
                string key=release?"release":"focus";
                float x=release?.042f:.519f;
                Icon(card,key+"Mark",x,.371f,.071f,.077f,release?null:GrowthArt("hero_dedi_type2"));
                Icon(card,key+"Lock",x+.046f,.411f,.033f,.042f,Art("cm_icon_etclock"));
                Text(card,key+" title",GrowthText+key,29,x+.080f,.371f,.34f,.075f,RosterMuted);
                Text(card,key+" description",GrowthText+key+"Description",25,x,.458f,.442f,.085f,RosterMuted,TextAlignmentOptions.TopLeft,true);
                Label(grades.content,key,release?.014f:.525f,0,.465f,1,28,TextAlignmentOptions.TopLeft,wrap:true);
            }
            Text(modal,"Close",GrowthText+"close",24,.3f,.936f,.4f,.055f,RosterMuted,TextAlignmentOptions.Center);
            Bind(host,rows.ToArray());
            outer.Add(("growth",host.GetComponent<BindingMap>()));
            page.gameObject.SetActive(false);result.gameObject.SetActive(false);modal.gameObject.SetActive(false);
        }
    }
}
