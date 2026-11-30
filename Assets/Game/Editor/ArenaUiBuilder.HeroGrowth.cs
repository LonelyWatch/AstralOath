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
            void Rule(RectTransform parent,float x,float y,float w)=>Picture(parent,"Section divider",Art("_bar_2"),x,y,w,.012f);
            var artLayer=Area(page,"Hero portrait",.245f,.087f,.51f,.91f);
            rows.Add(("artLayer",artLayer));
            Icon(artLayer,"portrait",0,0,1,1);
            var live=Area(artLayer,"Animated portrait",0,0,1,1).gameObject.AddComponent<RawImage>();
            live.raycastTarget=false;
            rows.Add(("live",live));
            var level=Area(page,"Level and promotion",0,.09f,1,.91f);
            Obj("training",level);
            Paint(Area(level,"Item list backing",.754f,0,.246f,1),null,Black(.68f));
            Paint(Area(level,"Stats divider",.252f,.027f,.001f,.94f),null,new Color32(166,129,74,114));
            Label(level,"identity",.021f,.014f,.219f,.065f,25);
            Label(level,"name",.021f,.084f,.219f,.085f,49);
            Rule(level,.019f,.169f,.219f);
            Label(level,"stars",.021f,.180f,.215f,.06f,37,ink:new Color32(254,184,48,255));
            Label(level,"level",.021f,.243f,.21f,.08f,43,ink:RosterLevelColor);
            Rule(level,.019f,.318f,.219f);
            Label(level,"statsNames",.021f,.344f,.10f,.42f,24,TextAlignmentOptions.TopLeft,RosterMuted,true);
            Label(level,"statsValues",.114f,.344f,.13f,.42f,24,TextAlignmentOptions.TopRight,Color.white,true);
            Rule(level,.019f,.752f,.22f);
            Label(level,"cap",.021f,.765f,.219f,.078f,32,ink:RosterLevelColor);
            Label(level,"itemHeading",.771f,.012f,.209f,.06f,28,ink:RosterLevelColor);
            Rule(level,.768f,.076f,.218f);
            for (int i=0;i<4;i++)
            {
                float y=.101f+i*.181f;
                var row=Area(level,"Material "+i,.766f,y,.221f,.164f);
                var choose=Button(row,CommonArt("_btn_small_black"),Color.white);
                rows.Add(("row"+i,choose));
                Icon(row,"materialIcon"+i,.036f,.106f,.238f,.77f);
                Label(row,"materialName"+i,.302f,.11f,.46f,.73f,25,wrap:true);
                Label(row,"stock"+i,.737f,.11f,.240f,.74f,25,TextAlignmentOptions.Center,wrap:true);
            }
            var penguins=Area(level,"Selected penguins",.35f,.441f,.302f,.305f);
            Obj("penguins",penguins);
            Label(penguins,"progress",0,0,1,.24f,25,TextAlignmentOptions.Center);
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
            Icon(promotion,"promotionIcon",.32f,.03f,.36f,.64f);
            Label(promotion,"promotionCost",0,.59f,1,.40f,26,TextAlignmentOptions.Center,wrap:true);
            ActionButton(level,"clear","CancelButton",.337f,.86f,.13f,.10f,"clear");
            ActionButton(level,"autofill","Styles/Blue/ConfirmButton",.773f,.86f,.205f,.10f,"auto");
            ActionButton(level,"submit","ConfirmButton",.475f,.86f,.205f,.10f,"level");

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
            Rule(skills,.732f,.636f,.255f);
            Label(skills,"skillRanks",.738f,.639f,.243f,.16f,23,TextAlignmentOptions.TopLeft,Color.white,true);
            Hit(skills,"skillDetails",.952f,.026f,.041f,.092f);
            Picture(skills,"Switch skill information",GrowthArt("change_icon"),.953f,.035f,.036f,.064f,true);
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
            ActionButton(awaken,"awakenSubmit","ConfirmButton",.766f,.86f,.206f,.10f,"awakening");
            var back=SharedHeaderBack(Area(page,"Growth header back",0,0,1,.092f));
            rows.Add(("back",back));
            Label(page,"title",.052f,0,.26f,.091f,35);
            PlaceAccountHeader(page,AccountHeaderPage.Growth);
            Label(page,"status",.30f,.905f,.41f,.06f,25,TextAlignmentOptions.Center);
            var prelude=Area(host,"Promotion item light",0,0,1,1);
            Obj("potionPrelude",prelude);
            Paint(prelude,null,Color.black,true);
            Cover(prelude,"Night sky",RosterArt("base_unit_blue"));
            var potionActor=Area(prelude,"Promotion portrait",0,0,1,1).gameObject.AddComponent<RawImage>();
            potionActor.raycastTarget=false;
            rows.Add(("potionLive",potionActor));
            Icon(prelude,"potionItem",.451f,.472f,.098f,.189f);
            prelude.gameObject.SetActive(false);
            var result=Area(host,"Growth result",0,0,1,1);
            Obj("result",result);
            var dismiss=Button(result,null,Black(.88f)); dismiss.KeepBrightnessOnPress=true;
            rows.Add(("closeResult",dismiss));
            Paint(Area(result,"Result strip",0,.16f,1,.677f),Art("Draft/renew_popup_bg_2_alpha"),Color.white);
            var deco=Picture(result,"Portrait stars",GrowthArt("dlg_promote_deco1"),.0f,.18f,.32f,.65f);
            deco.color=new Color32(255,255,255,125);
            var corner=Picture(result,"Bottom stars",GrowthArt("renew_glow_quick_deco_2"),.58f,.51f,.405f,.30f);
            corner.color=new Color32(230,241,255,126);
            var mask=Area(result,"Portrait bounds",0,0,.35f,.833f);
            mask.gameObject.AddComponent<RectMask2D>();
            Icon(mask,"resultFace",-.10f,-.06f,1.21f,1.22f);
            var resultLive=Area(mask,"Animated result portrait",-.10f,-.06f,1.21f,1.22f).gameObject.AddComponent<RawImage>();
            resultLive.raycastTarget=false;
            rows.Add(("resultLive",resultLive));
            Label(result,"resultTitle",.350f,.185f,.51f,.102f,43);
            Rule(result,.345f,.275f,.42f);
            Label(result,"resultDescription",.35f,.299f,.49f,.066f,25,ink:RosterMuted);
            Paint(Area(result,"Level highlight",.343f,.389f,.43f,.082f),Art("_box_blue2"),new Color32(127,169,206,78));
            Label(result,"resultRankCaption",.349f,.394f,.115f,.067f,27);
            Label(result,"resultRank",.504f,.394f,.25f,.067f,34,ink:RosterLevelColor);
            var statIcons=new[]{RosterArt("cm_icon_etcbp"),InventoryArt("Equipment/cm_icon_stat_att"),
                InventoryArt("Equipment/cm_icon_stat_def"),InventoryArt("Equipment/cm_icon_stat_max_hp")};
            for(int i=0;i<4;i++)
            {
                float top=.50f+i*.044f;
                Picture(result,"Stat icon "+i,statIcons[i],.349f,top,.016f,.036f,true).color=RosterMuted;
                Label(result,"resultName"+i,.37f,top,.118f,.038f,24,ink:RosterMuted);
                Label(result,"resultBefore"+i,.471f,top,.074f,.038f,24,TextAlignmentOptions.MidlineRight,RosterMuted);
                Label(result,"resultAfter"+i,.556f,top,.089f,.038f,24,ink:RosterLevelColor);
                Label(result,"resultBonus"+i,.649f,top,.083f,.038f,23,ink:new Color32(179,133,66,255));
            }
            Text(result,"Close",GrowthText+"close",23,.3f,.936f,.4f,.055f,RosterMuted,TextAlignmentOptions.Center);
            var modal=Area(host,"Memory imprint",0,0,1,1);
            Obj("imprintModal",modal);
            var close=Button(modal,null,Black(.72f));close.KeepBrightnessOnPress=true;rows.Add(("closeImprint",close));
            var card=Area(modal,"Imprint effects",.247f,.079f,.506f,.838f);
            Paint(card,Art("renew_popup_bg_alpha"),new Color32(0,0,0,175),true,true);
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
