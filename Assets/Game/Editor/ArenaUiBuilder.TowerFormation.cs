using System.Collections.Generic;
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
        // Cocos hit areas and square badges use the same height-based design units as the source.
        private static RectTransform TowerPoint(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var rect = Area(parent, name, x, y, 0, 0);
            rect.anchorMin = rect.anchorMax = new Vector2(x, 1f-y);
            rect.pivot = new Vector2(.5f,.5f);
            rect.sizeDelta = new Vector2(w,h);
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        private static Image TowerBadge(RectTransform parent, string name, float x, float y, float size, bool details, bool stars)
        {
            var anchor=TowerPoint(parent,name,x,y,size,size);
            var go=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(HeroAvatarPath),anchor);
            Place((RectTransform)go.transform,0,0,1,1);
            var map=go.GetComponent<BindingMap>();
            var roleObject=map.Require<Image>("role").gameObject;
            var starObject=map.Require<GameObject>("stars");
            roleObject.SetActive(details);
            starObject.SetActive(stars);
            var level=map.Require<BindingMap>("level");
            SetTowerBadgeFrame(level);
            level.gameObject.SetActive(stars);
            PrefabUtility.RecordPrefabInstancePropertyModifications(roleObject);
            PrefabUtility.RecordPrefabInstancePropertyModifications(starObject);
            PrefabUtility.RecordPrefabInstancePropertyModifications(level.gameObject);
            RecordInventoryButton(go);
            return map.Require<Image>("face");
        }

        private static GameObject BuildTowerTeamOverlay(RectTransform root)
        {
            var overlay=Area(root,"Challenge and first clear",0,0,1,1);
            var keys=new List<(string,Object)>();
            var scene=Area(overlay,"Challenge formation",0,0,1,1);
            keys.Add(("scene",scene.gameObject));
            Cover(scene,"Original arena backdrop",TowerArt("base_pvp"));
            var header=Area(scene,"Formation header",0,0,1,.092f);
            Paint(header,null,Black(.62f));
            keys.Add(("back",SharedHeaderBack(header)));
            var (more,bag,bell)=BuildNativeTopBarIcons(header);
            keys.Add(("more",more)); keys.Add(("bag",bag)); keys.Add(("notifications",bell));
            var help=Button(TowerPoint(header,"Arena help",.148f,.50f,54,54),Art("cm_hud_top_btn_help"),Color.white);
            keys.Add(("help",help));
            var currencies=HomeRightRect(header,"Wallet",-312,33,0,55,new Vector2(1,.5f));
            var tokens=currencies.gameObject.AddComponent<HorizontalLayoutGroup>();
            tokens.childAlignment=TextAnchor.MiddleRight; tokens.childForceExpandWidth=false; tokens.childForceExpandHeight=false;
            tokens.childControlWidth=true; tokens.childControlHeight=true; tokens.spacing=4f*HomeDesignScale;
            currencies.gameObject.AddComponent<ContentSizeFitter>().horizontalFit=ContentSizeFitter.FitMode.PreferredSize;
            foreach(var token in new[]{("flags",TowerArt("token_pvpkey")),("conquestPoints",ShopArt("token_pvpgold")),
                ("gold",InventoryButtonArt("token_gold")),("crystals",SummonArt("token_crystal"))})
            {
                var go=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(HeaderTokenPrefab),currencies);
                var map=go.GetComponent<BindingMap>();
                map.Require<Image>("icon").sprite=token.Item2;
                map.Require<GameObject>("plus").SetActive(false);
                keys.Add((token.Item1,map.Require<GameText>("value")));
                RecordInventoryButton(go);
            }
            Text(header,"Arena","tower.title",37,.049f,.09f,.35f,.82f);
            DirectoryRule(header,"Header edge",.995f,100);
            var squad=Area(scene,"Squad navigation",0,.092f,.096f,.908f);
            Paint(squad,null,new Color32(10,24,42,234));
            var squads=Scroll(squad,"Squads",0,0,1,.827f);
            squads.content.GetComponent<VerticalLayoutGroup>().spacing=0;
            keys.Add(("squads",squads));
            var squadRow=Area(squad,"Squad template",0,0,1,.092f);
            squadRow.gameObject.AddComponent<LayoutElement>().preferredHeight=90;
            var squadButton=Button(squadRow,null,Color.clear);
            var selected=Picture(squadRow,"Selected squad",TowerArt("_tap_select_blue3"),0,0,1,1);
            var squadLabel=Text(squadRow,"Squad name",null,27,.035f,0,.93f,1,Mist,TextAlignmentOptions.Center);
            Bind(squadRow,("choose",squadButton),("selection",selected),("name",squadLabel));
            squadRow.gameObject.SetActive(false);keys.Add(("squadRow",squadRow.gameObject));
            DirectoryRule(squad,"List end",.834f,97);
            var add=Area(squad,"Add squad",0,.838f,1,.159f);
            keys.Add(("addSquad",Button(add,null,Color.clear)));
            Picture(add,"Add",RosterArt("_plus"),.35f,.11f,.30f,.38f,true);
            Text(add,"Add squad","tower.add_squad",25,.02f,.53f,.96f,.35f,Color.white,TextAlignmentOptions.Center);
            var pen=TowerPoint(scene,"Rename selected squad",.118f,.157f,68,68);
            pen.gameObject.AddComponent<CanvasGroup>();
            keys.Add(("rename",Button(pen,CommonArt("_btn_small_black"),Color.white)));
            Picture(pen,"Quill",TowerArt("icon_menu_name_set"),.10f,.10f,.80f,.80f,true);
            var rename=Input(scene,"Edit squad name","tower.squad_name",25,.006f,.103f,.089f,.070f);
            rename.characterLimit=24;
            rename.gameObject.SetActive(false);
            keys.Add(("renameInput",rename));
            var x=new[]{.329f,.253f,.244f,.174f};
            var foot=new[]{.528f,.618f,.442f,.534f};
            foreach(bool enemy in new[]{false,true})
            {
                string team=enemy?"enemy":"ally";
                foreach(int i in new[]{2,3,0,1})
                {
                    float center=enemy?.915f-x[i]:x[i];
                    var pad=TowerPoint(scene,team+" position "+(i+1),center,foot[i],268,110);
                    string floor=i==0?"hero_config_panelleader":i==3?"hero_config_panelback":"hero_config_bg";
                    var ring=Picture(pad,"Floor",DraftSprite(floor),0,0,1,1,true);
                    if(!enemy)
                    {
                        var slot=Area(pad,"Choose position",.10f,-1.35f,.80f,2.32f);
                        keys.Add(("position"+i,Button(slot,null,Color.clear)));
                        keys.Add(("floor"+i,ring));
                    }
                    ring.color=enemy?new Color32(222,23,22,255):new Color32(54,159,235,255);
                    if(enemy) ring.rectTransform.localScale=new Vector3(-1,1,1);
                    const float seatHeight=2.81f;
                    const float floorFromBottom=50f/240f;
                    var modelSeat=Area(pad,"Actor",-.04f,.5f-seatHeight*(1-floorFromBottom),1.08f,seatHeight);
                    keys.Add((team+"Face"+i,Picture(modelSeat,"Hero face fallback",null,.27f,.03f,.46f,.54f,true)));
                    var model=Raw(modelSeat,"Original hero battle model",0,0,1,1);
                    if(enemy) model.uvRect=new Rect(1,0,-1,1);
                    keys.Add((team+"Model"+i,model));
                    var tag=Area(pad,"Unit info",.22f,-2.3346f,.57f,.43f);
                    keys.Add((team+"Tag"+i,tag.gameObject));
                    keys.Add((team+"Class"+i,Picture(tag,"Class",null,0,0,.38f,1,true)));
                    var levelBadge=PlaceLevelBadge(tag,.352f,.13f,.276f,.74f);
                    SetTowerBadgeFrame(levelBadge);
                    keys.Add((team+"Level"+i,levelBadge));
                }
            }
            // pvp_team_formation.csb sizes the VS image itself (including its transparent border) at 207 square.
            Paint(TowerPoint(scene,"Versus",.466f,.56f,310.5f,310.5f),Art("_battle_pvp_icon_vs"),Color.white).preserveAspect=true;
            var directory=Area(scene,"Owned heroes",.817f,.092f,.183f,.908f);
            Paint(directory,null,Black(.55f));
            VerticalRule(directory,"Roster edge",0,.017f,.027f,.95f,new Color32(129,101,64,190));
            var order=Area(directory,"Sort owned heroes",.053f,.012f,.417f,.061f);
            keys.Add(("sort",Button(order,Art("_box_r_op80"),Color.white)));
            keys.Add(("order",Text(order,"Sort label","tower.power_order",23,.035f,0,.93f,1,Mist,TextAlignmentOptions.Center)));
            var search=Input(directory,"Search heroes","arena.search",24,.52f,.01f,.46f,.072f);
            ((Image)search.targetGraphic).sprite=Art("_box_r_op80");
            search.textComponent.color=Color.white;
            search.placeholder.color=Mist;
            Place(search.textViewport,.29f,.04f,.69f,.92f);
            Picture((RectTransform)search.transform,"Magnifier",Art("cm_icon_etczoomer"),.037f,.13f,.21f,.74f,true);
            keys.Add(("query",search));
            var list=InventoryScroll(directory,"Owned hero list",0,.074f,1,.926f);
            list.gameObject.AddComponent<FocusedRosterScroll>().enabled=false;
            keys.Add(("list",list));keys.Add(("row",NestedHeroRosterCard(directory)));
            var action=TowerPoint(scene,"Focused hero action",.772f,.387f,115,106);
            var actionButton=Button(action,TowerArt("hero_config_btn_add2"),Color.white);
            actionButton.transition=Selectable.Transition.None;
            keys.Add(("rosterAction",actionButton));
            var powerDigits=Area(directory,"Hero combat power digits",0,0,0,0);
            powerDigits.gameObject.SetActive(false);
            keys.Add(("addIcon",Picture(powerDigits,"Add",TowerArt("hero_config_btn_add2"),0,0,0,0)));
            keys.Add(("removeIcon",Picture(powerDigits,"Remove",TowerArt("hero_config_btn_remove"),0,0,0,0)));
            var footer=Area(scene,"Formation information",.109f,.693f,.701f,.297f);
            var orange=new Color32(255,157,29,255);
            keys.Add(("playerRank",Text(footer,"Player rank",null,36,.008f,.024f,.22f,.17f,orange)));
            keys.Add(("playerName",Text(footer,"Player name",null,29,.008f,.186f,.233f,.14f,Color.white)));
            keys.Add(("playerTier",Text(footer,"Player tier",null,26,.008f,.33f,.23f,.14f,Gold)));
            var swap=Area(footer,"Change positions",.239f,.125f,.072f,.316f);
            keys.Add(("swap",Button(swap,CommonArt("_btn_small_black"),Color.white)));
            keys.Add(("swapIcon",Picture(swap,"Formation",TowerArt("hero_dedi_p_1"),.13f,.13f,.74f,.74f,true)));
            Text(footer,"Combat power","tower.team_power",26,.345f,.10f,.31f,.16f,new Color32(100,171,222,255));
            Picture(footer,"Team symbol",TowerArt("cm_icon_etcbp"),.319f,.098f,.025f,.13f,true);
            keys.Add(("teamSize",Text(footer,"Team combat power",null,49,.318f,.245f,.40f,.21f,Color.white)));
            keys.Add(("opponentRank",Text(footer,"Opponent rank",null,36,.73f,.024f,.26f,.17f,orange,TextAlignmentOptions.MidlineRight)));
            keys.Add(("title",Text(footer,"Opponent stage",null,29,.72f,.186f,.27f,.14f,Color.white,TextAlignmentOptions.MidlineRight)));
            keys.Add(("enemyInfo",Text(footer,"Opponent tier",null,26,.71f,.33f,.28f,.14f,Gold,TextAlignmentOptions.MidlineRight)));
            DirectoryRule(footer,"Footer divider",.511f,135);
            keys.Add(("streak",Text(footer,"Win streak",null,24,.061f,.573f,.25f,.15f,Gold)));
            Picture(footer,"Win streak plus",RosterArt("_plus"),.013f,.632f,.035f,.18f,true);
            keys.Add(("reward",Text(footer,"First clear reward",null,23,.061f,.724f,.30f,.16f,Color.white)));
            keys.Add(("feedback",Text(footer,"Formation feedback",null,22,.335f,.565f,.34f,.27f,Mist,TextAlignmentOptions.Center)));
            var start=InventoryAction(scene,"Battle start","tower.start",31,.589f,.873f,.164f,.091f,out var startText,"GreenCost");
            Place(startText.rectTransform,.515f,0,.467f,1);
            startText.enableWordWrapping=false;
            startText.enableAutoSizing=true; startText.fontSizeMax=31; startText.fontSizeMin=22;
            var cost=start.GetComponent<BindingMap>();
            cost.Require<Image>("costIcon").sprite=TowerArt("token_pvpkey");
            RecordInventoryButton(start.gameObject);
            keys.Add(("confirm",start));keys.Add(("startLabel",cost.Require<GameText>("label")));
            keys.Add(("flagCost",cost.Require<GameText>("cost")));
            var quick=Area(scene,"Quick battle mode",.760f,.876f,.042f,.087f);
            keys.Add(("quick",Button(quick,CommonArt("_btn_small_black"),Color.white)));
            var quickSelected=Picture(quick,"Quick mode selected",CommonArt("_btn_small_white"),0,0,1,1);
            quickSelected.type=Image.Type.Sliced;
            quickSelected.enabled=false;keys.Add(("quickSelected",quickSelected));
            keys.Add(("quickIcon",Picture(quick,"Quick battle",TowerArt("icon_menu_quick"),.11f,.11f,.78f,.78f,true)));

            var history=Area(overlay,"First clear",0,0,1,1);
            keys.Add(("history",history.gameObject));
            var close=Button(Area(history,"Dismiss backdrop",0,0,1,1),null,Black(.70f));
            close.transition=Selectable.Transition.None;
            keys.Add(("historyBack",close));
            var info=TowerPoint(history,"First clear overview",.5f,.505f,1200f,867f);
            var panelArt=Art("renew_popup_bg_alpha");
            Paint(info,panelArt,Color.black,true,true);
            Picture(info,"Native blue gradient",panelArt,0,0,1,1).type=Image.Type.Sliced;
            keys.Add(("historyTitle",Text(info,"First clear title",null,36,.05f,.034f,.90f,.101f,Color.white,TextAlignmentOptions.Center)));
            NativeRule(info,"Rule",.033f,.134f,.934f,.023f,new Color32(202,209,221,148));
            Picture(info,"Shield",TowerArt("icon_filter_knight"),.049f,.174f,.033f,.053f,true);
            Text(info,"Defenders","tower.defending",24,.088f,.164f,.6f,.071f);
            var defense=Area(info,"Defense strip",.036f,.242f,.928f,.181f);
            Paint(defense,TowerArt("_btn_white"),new Color32(104,160,208,14),sliced:true);
            for(int i=0;i<4;i++) keys.Add(("historyEnemy"+i,TowerBadge(defense,"Defending hero "+i,.25f+i*.165f,.5f,129,true,false)));
            Text(info,"Winning formation","tower.winning",24,.049f,.452f,.80f,.065f,Mist);
            var attack=Area(info,"Winning formation strip",.037f,.557f,.926f,.119f);
            Paint(attack,TowerArt("_btn_white"),new Color32(108,158,207,19),sliced:true);
            for(int i=0;i<4;i++) keys.Add(("historyAlly"+i,TowerBadge(attack,"Winning hero "+i,.066f+i*.095f,.5f,84,true,false)));
            Picture(attack,"Win",Art("battle_pvp_icon_win"),.426f,.21f,.076f,.59f,true);
            Text(attack,"Clear result","tower.cleared",25,.511f,.06f,.45f,.88f,Mist);
            Picture(history,"Close cross",Art("cm_icon_etcclose"),.47f,.953f,.018f,.025f,true);
            Text(history,"Tap to close","tower.tap_close",22,.488f,.938f,.16f,.05f,Mist);
            Bind(overlay,keys.ToArray());
            overlay.gameObject.SetActive(false);
            return overlay.gameObject;
        }
    }
}
