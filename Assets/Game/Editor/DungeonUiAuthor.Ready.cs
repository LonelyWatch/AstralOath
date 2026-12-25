using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    public static partial class DungeonUiAuthor
    {
        static Sprite ReadyIcon(string name)=>Load<Sprite>(FormationArt+"Controls/"+name+".png");
        public static void InstallReadyLight()
        {
            ImportSources("TeamShade");
            const string path=Prefabs+"DungeonReady.prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                ConfigureReadyLight(root,root.GetComponent<BindingMap>().Require<BindingMap>("formation"));
                PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // The formation is letterboxed. Back and Help live on the full-screen header,
        // so the title shares their top-left origin instead of the formation's centre.
        public static void FitReadyTitle()
        {
            const string path=Prefabs+"DungeonReady.prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var map=root.GetComponent<BindingMap>();
                var title=map.Require<GameText>("title").rectTransform;
                if(title.parent!=root.transform&&title.parent!=map.Require<RectTransform>("layout"))
                    throw new System.InvalidOperationException("Unexpected dungeon title owner.");
                if(!PlaceReadyTitle(root,title))return;
                if(!PrefabUtility.SaveAsPrefabAsset(root,path))
                    throw new System.InvalidOperationException("Could not update the dungeon ready heading.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static bool PlaceReadyTitle(GameObject root,RectTransform title)
        {
            var size=new Vector2(220,60);
            var point=new Vector2(210,-49.5f);
            if(title.parent==root.transform&&title.anchorMin==Vector2.up&&title.anchorMax==Vector2.up&&
                title.sizeDelta==size&&title.anchoredPosition==point)return false;
            title.SetParent(root.transform,false);
            title.anchorMin=title.anchorMax=Vector2.up;
            title.sizeDelta=size;
            title.anchoredPosition=point;
            return true;
        }

        static void ConfigureReadyLight(GameObject root,BindingMap shared)
        {
            root.transform.Find("Backdrop").GetComponent<Image>().material =
                Load<Material>(Common + "Materials/ReferenceBackdrop.mat");

            // battle_ready/left_bg uses _black_s at 76/255. Keep the shared arena rail intact.
            var backing=shared.Require<ScrollRect>("squads").transform.parent.Find(NodeLabel.Format("Squad list backdrop")).GetComponent<Image>();
            backing.sprite=ReadyIcon("TeamShade");
            backing.color=new Color32(255,255,255,76);
            backing.material=Load<Material>(Common+"Materials/SourceOverlay.mat");
            backing.enabled=true;
            backing.rectTransform.offsetMin=Vector2.zero;
            backing.rectTransform.offsetMax=new Vector2(-12,4.5f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(backing);
            PrefabUtility.RecordPrefabInstancePropertyModifications(backing.rectTransform);
        }

        // 无参数，返回 void。仅迁移副本管理入口、空白点击和通用提示，保留共享编队实例及其覆盖。
        public static void InstallReadyManagement()
        {
            const string path=Prefabs+"DungeonReady.prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var map=root.GetComponent<BindingMap>();
                var body=map.Require<RectTransform>("layout");
                if(body.Find("ManageTeam"))return;
                var legacy=map.Require<GameButton>("rosterToggle").gameObject;
                if(legacy.name!="RosterToggle"||legacy.transform.parent!=body)
                    throw new System.InvalidOperationException("Unexpected dungeon roster control.");
                var links=new List<(string,Object)>();
                BuildReadyManagement(body,links);
                MergeReadyBindings(map,links);
                Object.DestroyImmediate(legacy);
                if(!PrefabUtility.SaveAsPrefabAsset(root,path))
                    throw new System.InvalidOperationException("Could not save dungeon management controls.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // RectTransform body 是备战设计面板，List<(string,Object)> keys 存放预制绑定。返回 void。
        // 09:34 的管理入口固定在队签下。空白点击复用背景上已有的透明遮层，不挡住角色和名册。
        static void BuildReadyManagement(RectTransform body,List<(string,Object)> keys)
        {
            var root=(RectTransform)body.parent;
            var shade=root.Find("Shade").GetComponent<Image>();
            var dismiss=shade.gameObject.AddComponent<GameButton>();
            shade.raycastTarget=true;
            dismiss.targetGraphic=shade;
            dismiss.transition=Selectable.Transition.None;
            dismiss.FeedbackSound=GameUiFeedback.Sound.Silent;
            keys.Add(("dismissRoster",dismiss));
            var control=Box(body,"ManageTeam",new Vector2(108,79),new Vector2(216,148));
            control.anchorMin=control.anchorMax=Vector2.zero;
            var target=control.gameObject.AddComponent<Image>();
            target.color=Color.clear;
            var toggle=control.gameObject.AddComponent<GameButton>();
            toggle.targetGraphic=target;
            toggle.transition=Selectable.Transition.None;
            var sprite=Load<Sprite>("Assets/Game/Modules/Summon/Res/Textures/Panels/IconMenuChange.png");
            Picture(control,"Change",sprite,new Vector2(0,37),new Vector2(75,75)).preserveAspect=true;
            var label=Text(control,"Caption",new Vector2(0,-26),new Vector2(204,47),26);
            label.color=Color.white;
            keys.Add(("rosterToggle",toggle));keys.Add(("toggleLabel",label));
            var toast=Nest(root,Common+"Prefab/GameToast.prefab","TeamNotice",Vector2.zero,Vector2.zero);
            Fill((RectTransform)toast.transform);
            toast.gameObject.SetActive(false);
            keys.Add(("teamNotice",toast.gameObject));
        }

        // DungeonUiArt art 是副本图集。返回 GameObject，含阵容、名册、敌情和弹板的备战预制根节点。
        static GameObject BuildReady(DungeonUiArt art)
        {
            var keys=new List<(string,Object)>();var root=Page("DungeonReady",art,true,out var body,keys);
            var shared=TeamFormAuthor.NestReady(body);shared.GetComponent<FormationLayout>().ConfigurePve();PrefabUtility.RecordPrefabInstancePropertyModifications(shared.GetComponent<FormationLayout>());
            var roster=(RectTransform)shared.Require<ScrollRect>("list").transform.parent;
            foreach(string name in new[]{"Upper roster edge","Lower roster edge"})
            {
                var edge=(RectTransform)roster.Find(NodeLabel.Path(name));
                var low=edge.anchorMin;var high=edge.anchorMax;var position=edge.anchoredPosition;
                low.x=high.x=position.x=0;
                edge.anchorMin=low;edge.anchorMax=high;edge.anchoredPosition=position;
                PrefabUtility.RecordPrefabInstancePropertyModifications(edge);
            }
            // formation.csb uses the same full-size blue floor for all four PvE positions.
            for(int i=0;i<4;i++){var floor=shared.Require<Image>("floor"+i);floor.sprite=ReadyIcon("HeroConfigBg");floor.color=new Color32(51,137,225,255);PrefabUtility.RecordPrefabInstancePropertyModifications(floor);}
            // hp_bar_norm_2/frame_1: preparation uses the single HP frame.
            // The double-slot frame_2 belongs to a separate personal-resource branch.
            var healthFrame=Load<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Hud/General/GameHudBarNormN.png");
            for(int i=0;i<4;i++)
            {
                var health=shared.Require<GameObject>("health"+i);var plate=health.GetComponent<Image>();
                plate.sprite=healthFrame;PrefabUtility.RecordPrefabInstancePropertyModifications(plate);
                var rect=(RectTransform)health.transform;rect.sizeDelta=new Vector2(62f*1.44f,16f*.9f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
            }
            ConfigureReadyLight(root,shared);
            shared.Require<GameButton>("confirm").GetComponent<BindingMap>().Require<Image>("costIcon").sprite=Load<Sprite>(Common+"Textures/ItemIcon/Energy.png");
            keys.Add(("formation",shared));
            var title=Text((RectTransform)root.transform,"Title",Vector2.zero,Vector2.zero,38,TextAlignmentOptions.MidlineLeft);
            PlaceReadyTitle(root,title.rectTransform);
            title.color=Color.white;title.fontStyle=FontStyles.Bold;keys.Add(("title",title));
            BuildReadyManagement(body,keys);
            var info=Box(body,"StageInfo",new Vector2(680,10),new Vector2(530,875));keys.Add(("infoPanel",info.gameObject));
            ReadySplitRule(info,"ColumnRule",new Vector2(-281,-61),951,true);
            keys.Add(("category",Text(info,"Category",new Vector2(0,390),new Vector2(500,45),31,TextAlignmentOptions.MidlineLeft)));
            var stage=Text(info,"StageName",new Vector2(0,332),new Vector2(500,58),29,TextAlignmentOptions.MidlineLeft);stage.color=Color.white;keys.Add(("stageName",stage));
            ReadySplitRule(info,"StageRule",new Vector2(5.25f,286),519);
            Picture(info,"MissionInfo",ReadyIcon("CmIconEtcinfor"),new Vector2(0,242),new Vector2(36.45f,36.45f)).color=new Color32(105,105,111,255);
            var mission=Text(info,"Mission",new Vector2(0,188),new Vector2(420,70),28);mission.fontSize=25.2f;mission.color=new Color32(105,105,111,255);keys.Add(("mission",mission));
            ReadyRule(info,"MissionRule",new Vector2(0,132),516,height:15);
            Picture(info,"EnemyIcon",ReadyIcon("EnemyIcon"),new Vector2(-229,97),new Vector2(38,38));
            keys.Add(("enemyTitle",Text(info,"EnemyTitle",new Vector2(28,97),new Vector2(440,45),30,TextAlignmentOptions.MidlineLeft)));
            var enemyScroll=Scroll(info,"Enemies",new Vector2(0,-3),new Vector2(510,145),true,out var enemies);keys.Add(("enemyScroll",enemyScroll));var horizontal=enemies.gameObject.AddComponent<HorizontalLayoutGroup>();enemies.gameObject.AddComponent<ContentSizeFitter>().horizontalFit=ContentSizeFitter.FitMode.PreferredSize;horizontal.spacing=10;horizontal.childControlWidth=horizontal.childControlHeight=false;horizontal.childForceExpandWidth=horizontal.childForceExpandHeight=false;
            var enemy=ReadyAvatar(enemies,"EnemyTemplate",Vector2.zero,new Vector2(130,130));keys.Add(("enemyTemplate",enemy));enemy.gameObject.SetActive(false);
            ReadyRule(info,"EnemyRule",new Vector2(0,-125),510);
            // battle_ready 的 getitem/icon 使用 36×33 原图，横纵缩放分别为 0.75 和 0.65。
            Picture(info,"RewardIcon",ReadyIcon("BagIcon"),new Vector2(-221,-170),new Vector2(40.5f,32.175f));
            keys.Add(("rewardTitle",Text(info,"RewardTitle",new Vector2(24.5f,-168.5f),new Vector2(440,45),30,TextAlignmentOptions.MidlineLeft)));
            var rewards=Box(info,"Rewards",new Vector2(0,-278),new Vector2(510,160));var grid=rewards.gameObject.AddComponent<GridLayoutGroup>();grid.cellSize=new Vector2(100,100);grid.spacing=new Vector2(12,5);grid.constraint=GridLayoutGroup.Constraint.FixedColumnCount;grid.constraintCount=4;keys.Add(("rewardTemplate",ReadyRewardItem(rewards)));
            ReadyRule(info,"RewardRule",new Vector2(0,-390),510);
            var footerRule=Picture(body,"FooterRule",ReadyIcon("Bar2"),new Vector2(-166.5f,-371.5f),new Vector2(1087,15));footerRule.type=Image.Type.Sliced;footerRule.pixelsPerUnitMultiplier=1/1.5f;footerRule.color=new Color32(146,109,62,127);
            var guide=Button(body,"BossGuide","Gold",new Vector2(255,-452),new Vector2(240,92));keys.Add(("bossGuide",guide.Require<GameButton>("button")));keys.Add(("bossGuideLabel",guide.Require<GameText>("label")));
            var guardian=Button(body,"Guardian","Black",new Vector2(238,86.5f),new Vector2(255,190));guardian.Require<GameButton>("button").interactable=false;
            var gi=Picture((RectTransform)guardian.transform,"GuardianAdd",ReadyIcon("GuardianAdd"),new Vector2(0,-18),new Vector2(117,117));gi.color=new Color32(255,255,255,76);
            var gl=guardian.Require<GameText>("label");guardian.GetComponent<ButtonDefaultLayout>()?.ReleaseDefault();var glLayout=gl.GetComponent<LayoutElement>()??gl.gameObject.AddComponent<LayoutElement>();glLayout.ignoreLayout=true;Place(gl.rectTransform,new Vector2(0,58),new Vector2(230,42));gl.fontSize=33;gl.color=new Color32(255,255,255,76);keys.Add(("guardian",guardian.Require<GameButton>("button")));keys.Add(("guardianLabel",gl));
            foreach(var choice in new[]{("support","Bonus","BonusIcon",175f),("blessing","Blessing","BlessingWing",310f)})
            {
                var area=Box(body,choice.Item2,new Vector2(choice.Item4,385),new Vector2(105,65));
                var button=area.gameObject.AddComponent<GameButton>();button.interactable=false;
                var icon=Picture(area,choice.Item2+"Icon",ReadyIcon(choice.Item3),new Vector2(-8,0),choice.Item1=="support"?new Vector2(66,55.5f):new Vector2(66.6f,67.32f));
                icon.raycastTarget=true;button.targetGraphic=icon;
                var arrow=Picture(area,"ChoiceArrow",ReadyIcon("ChoiceArrow"),new Vector2(47,0),new Vector2(37.5f,31.5f));arrow.color=choice.Item1=="support"?new Color32(110,110,115,255):new Color32(255,120,0,255);
                keys.Add((choice.Item1,button));
            }
            Picture(body,"AssistInfo",ReadyIcon("CmIconEtcinfor"),new Vector2(255,-138),new Vector2(36.45f,36.45f)).color=new Color32(255,255,255,76);
            var assist=Text(body,"AssistUnavailable",new Vector2(255,-186),new Vector2(265,70),29);assist.color=new Color32(155,155,160,255);assist.enableWordWrapping=true;keys.Add(("assistUnavailable",assist));
            BuildReadyGuide(body,keys);BuildReadyEffects(body,keys);BuildSweep(body,keys);Bind(root,keys.ToArray());return root;
        }
        // tile（BindingMap）是副本嵌套的通用物品格。返回 void，96 像素底图的每边留 6 像素阴影和 2 像素边线，
        // 让满幅头像落在 80 像素内框中。外层网格、点击范围和数量不参与缩放。
        static void FitRewardIcon(BindingMap tile)
        {
            var icon = tile.Require<Image>("icon").rectTransform;
            icon.sizeDelta = -tile.Require<Image>("frame").rectTransform.sizeDelta * (16f / 96f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(icon);
        }

        // parent（RectTransform）是奖励网格，edge（float）是实际方格边长。返回 BindingMap，外层接管长按，内层沿用通用物品的图标、数量和描边。
        static BindingMap ReadyRewardItem(RectTransform parent, float edge = 100f)
        {
            var wrapper = Box(parent, "ItemTemplate", Vector2.zero, Vector2.one * edge);
            var tile = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(Common + "Prefab/RewardItem.prefab"), wrapper);
            var item = tile.GetComponent<BindingMap>();
            FitRewardIcon(item);
            var frame = item.Require<Image>("frame");
            var rect = (RectTransform)tile.transform;
            // 通用格底部预留说明行。以实际底框为中心缩放，避免将说明行算入图标或点击区域。
            float scale = edge / frame.rectTransform.sizeDelta.x;
            rect.localScale = Vector3.one * scale;
            rect.anchoredPosition = -frame.rectTransform.anchoredPosition * scale;
            var caption = item.Require<GameText>("caption").gameObject;
            caption.SetActive(false);
            var quantity = item.Require<GameText>("quantity");
            quantity.rectTransform.sizeDelta = new Vector2(frame.rectTransform.sizeDelta.x - 4f, 43f);
            quantity.enableAutoSizing = true;
            quantity.fontSizeMax = quantity.fontSize;
            quantity.fontSizeMin = 12f;
            quantity.enableWordWrapping = false;
            frame.raycastTarget = true;
            foreach (var part in new Object[] { rect, caption, quantity, quantity.rectTransform, frame })
                PrefabUtility.RecordPrefabInstancePropertyModifications(part);
            var button = wrapper.gameObject.AddComponent<GameButton>();
            button.targetGraphic = frame;
            button.transition = Selectable.Transition.None;
            Bind(wrapper.gameObject, ("item", item), ("quantity", quantity), ("button", button));
            wrapper.gameObject.SetActive(false);
            return wrapper.GetComponent<BindingMap>();
        }

        // parent（RectTransform）是战斗结算网格。返回 BindingMap，保留装备专属的等级、套装、选中框与整理入口。
        static BindingMap EquipmentRewardItem(RectTransform parent)
        {
            var size = new Vector2(100, 100);
            var wrapper = Box(parent, "RewardTemplate", Vector2.zero, size);
            var item = Nest(wrapper, Common + "Prefab/EquipmentItemCard.prefab", "Item", Vector2.zero, size);
            var layout = item.GetComponent<EquipmentCardLayout>();
            layout.SetItemProfile(false);
            layout.SetSquareArtwork(true);
            PrefabUtility.RecordPrefabInstancePropertyModifications(layout);
            // A neutral reward backing is independent of an optional rarity frame (gold has no rarity).
            var shell = (Image)item.Require<GameButton>("select").targetGraphic;
            shell.sprite = Load<Sprite>(Common + "Textures/ItemCard/ItembgStuff1.png");
            shell.color = Color.white;
            PrefabUtility.RecordPrefabInstancePropertyModifications(shell);
            foreach (string key in new[] { "setIcon", "wearerIcon", "statIcon", "level", "enhancement", "selectedPlate", "highlight" })
            {
                var component = item.Require<Component>(key);
                component.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(component.gameObject);
            }
            foreach (string key in new[] { "wearer", "badge" })
            {
                var map = item.Require<BindingMap>(key);
                map.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(map.gameObject);
            }
            var frame = item.Require<Image>("gradeFrame");
            frame.sprite = Load<Sprite>(Common + "Textures/ItemCard/ItembgStuff1.png");
            PrefabUtility.RecordPrefabInstancePropertyModifications(frame);
            var quantity = item.Require<GameText>("stat");
            quantity.text = "";
            quantity.fontSize = 25;
            quantity.enableWordWrapping = false;
            quantity.enableAutoSizing = true;
            quantity.fontSizeMin = 12;
            quantity.fontSizeMax = 24;
            PrefabUtility.RecordPrefabInstancePropertyModifications(quantity);
            Bind(wrapper.gameObject, ("icon", item.Require<Image>("icon")), ("frame", frame), ("quantity", quantity),
                ("button", item.Require<GameButton>("select")), ("level", item.Require<GameText>("level")), ("setIcon", item.Require<Image>("setIcon")));
            wrapper.gameObject.SetActive(false);
            return wrapper.GetComponent<BindingMap>();
        }
        static BindingMap ReadyAvatar(RectTransform parent,string name,Vector2 at,Vector2 size)
        {
            var row=Box(parent,name,at,size);var avatar=Nest(row,Common+"Prefab/HeroAvatar.prefab","Avatar",Vector2.zero,size);
            avatar.Require<Image>("role").gameObject.SetActive(false);avatar.Require<GameObject>("stars").SetActive(false);
            avatar.Require<BindingMap>("level").gameObject.SetActive(true);
            var baseFrame=avatar.GetComponentsInChildren<Image>(true).Single(i=>i.name=="GoldFrame");baseFrame.sprite=Load<Sprite>(Common+"Textures/HeroRoster/HeroSFrameEnemy.png");
            var bossFrame=Picture(row,"BossFrame",ReadyIcon("BossFrame"),Vector2.zero,size*1.13f);bossFrame.preserveAspect=true;bossFrame.gameObject.SetActive(false);
            var hit=row.gameObject.AddComponent<GameButton>();hit.targetGraphic=avatar.Require<Image>("face");hit.targetGraphic.raycastTarget=true;
            var hidden=Text(row,"Name",Vector2.zero,Vector2.one,1);hidden.gameObject.SetActive(false);
            Bind(row.gameObject,("avatar",avatar),("face",avatar.Require<Image>("face")),("badge",avatar.Require<BindingMap>("level")),("name",hidden),("button",hit),("baseFrame",baseFrame),("bossFrame",bossFrame));return row.GetComponent<BindingMap>();
        }
        static void BuildReadyGuide(RectTransform body,List<(string,Object)> keys)
        {
            var panel=InfoModalAuthor.Nest(body,"BossGuidePanel",new Vector2(1190,885));var area=panel.Require<RectTransform>("content");var local=new List<(string,Object)>();
            Picture(area,"BossRibbon",ReadyIcon("TitleRibbon"),new Vector2(-320,298),new Vector2(410,65));var bossName=Text(area,"BossName",new Vector2(-320,298),new Vector2(390,60),30);bossName.color=Color.white;local.Add(("bossName",bossName));
            var boss=ReadyAvatar(area,"Boss",new Vector2(-320,80),new Vector2(220,220));boss.Require<BindingMap>("badge").gameObject.SetActive(false);local.Add(("boss",boss));
            local.Add(("element",Picture(area,"Element",null,new Vector2(-390,-90),new Vector2(38,38))));local.Add(("role",Picture(area,"Role",null,new Vector2(-350,-90),new Vector2(44,44))));
            var prefix=Picture(area,"LevelPrefix",Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Draft/TeamBadges/HeroLv.png"),new Vector2(-300,-90),new Vector2(45,40));
            var level=Text(area,"Level",new Vector2(-251,-90),new Vector2(58,44),40);level.font=Load<TMP_FontAsset>(Common+"Fonts/HeroLevelDigits.asset");level.fontSharedMaterial=level.font.material;level.color=Color.white;local.Add(("level",level));
            ReadyRule(area,"BodyRule",new Vector2(-80,95),450,true);
            local.Add(("otherTitle",Text(area,"OtherTitle",new Vector2(238,302),new Vector2(525,46),30,TextAlignmentOptions.MidlineLeft)));
            var others=Box(area,"OtherEnemies",new Vector2(238,200),new Vector2(525,145));var group=others.gameObject.AddComponent<HorizontalLayoutGroup>();group.spacing=12;group.childControlWidth=group.childControlHeight=false;group.childForceExpandWidth=group.childForceExpandHeight=false;var row=ReadyAvatar(others,"OtherTemplate",Vector2.zero,new Vector2(115,115));local.Add(("enemyTemplate",row));row.gameObject.SetActive(false);
            local.Add(("rewardTitle",Text(area,"RewardTitle",new Vector2(238,83),new Vector2(525,46),30,TextAlignmentOptions.MidlineLeft)));
            var rewards=Box(area,"Rewards",new Vector2(238,-15),new Vector2(525,135));var grid=rewards.gameObject.AddComponent<GridLayoutGroup>();grid.cellSize=new Vector2(100,100);grid.spacing=new Vector2(12,0);grid.constraint=GridLayoutGroup.Constraint.FixedColumnCount;grid.constraintCount=4;local.Add(("rewardTemplate",ReadyRewardItem(rewards)));
            local.Add(("strategyTitle",Text(area,"StrategyTitle",new Vector2(0,-214),new Vector2(1050,45),29,TextAlignmentOptions.MidlineLeft)));
            var strategyScroll=Scroll(area,"StrategyScroll",new Vector2(0,-298),new Vector2(1050,132),false,out var strategyBody);Vertical(strategyBody,0);var strategyGroup=strategyBody.GetComponent<VerticalLayoutGroup>();strategyGroup.childControlHeight=true;strategyGroup.childControlWidth=true;
            var strategy=Text(strategyBody,"Strategy",Vector2.zero,new Vector2(1050,132),27,TextAlignmentOptions.TopLeft);strategy.enableWordWrapping=true;strategy.color=new Color32(166,204,210,255);local.Add(("strategy",strategy));local.Add(("strategyScroll",strategyScroll));
            foreach(string key in new[]{"otherTitle","rewardTitle","strategyTitle"})((GameText)local.Find(entry=>entry.Item1==key).Item2).color=new Color32(166,204,210,255);
            foreach(var entry in new[]{("title",(Object)panel.Require<GameText>("title")),("close",panel.Require<GameButton>("close")),("closeHint",panel.Require<GameText>("closeHint"))})local.Add(entry);
            MergeReadyBindings(panel,local);keys.Add(("bossPanel",panel));keys.Add(("bossRoot",panel.gameObject));
        }
        static void BuildReadyEffects(RectTransform body,List<(string,Object)> keys)
        {
            // Original hero_config_dedication.csb:900x681 frame, four unchanged server slots.
            var modal=InfoModalAuthor.Nest(body,"FormationEffects",new Vector2(1350,1021.5f));modal.Require<RectTransform>("panel").anchoredPosition=new Vector2(-3,3.75f);
            var area=modal.Require<RectTransform>("content");var local=new List<(string,Object)>();
            Vector2[] points={new Vector2(217.5f,84.25f),new Vector2(10.5f,-32.75f),new Vector2(-1.5f,174.25f),new Vector2(-211.5f,63.25f)};
            Vector2[] floors={new Vector2(220.5f,45.25f),new Vector2(13.5f,-71.75f),new Vector2(0,133.75f),new Vector2(-207,24.25f)};
            Vector2[] lead={new Vector2(189.777f,187.626f),new Vector2(145.5f,-65.75f),new Vector2(-88.5f,177.25f),new Vector2(-196.5f,-53.75f)};
            Vector2[] captions={new Vector2(329.383f,220.627f),new Vector2(286.608f,-100.249f),new Vector2(-224.894f,210.25f),new Vector2(-335.894f,-88.25f)};
            for(int i=0;i<4;i++)
            {
                Picture(area,"Floor"+i,ReadyIcon("HeroSlot"),floors[i],new Vector2(288,126));
                var avatar=Nest(area,Common+"Prefab/HeroAvatar.prefab","Hero"+i,points[i],new Vector2(172,172));avatar.Require<Image>("role").gameObject.SetActive(false);avatar.Require<BindingMap>("level").gameObject.SetActive(false);avatar.Require<GameObject>("stars").SetActive(false);local.Add(("hero"+i,avatar));
                var marker=Picture(area,"ModePlate"+i,ReadyIcon("ImprintModePlate"),points[i]+new Vector2(79.5f,-45),new Vector2(87,136.5f));var button=marker.gameObject.AddComponent<GameButton>();button.targetGraphic=marker;marker.raycastTarget=true;button.interactable=false;local.Add(("modePanel"+i,marker.gameObject));
                var release=Picture(marker.rectTransform,"Release",null,new Vector2(0,33.75f),new Vector2(46.8f,38.25f));release.color=new Color32(190,190,190,255);local.Add(("mode"+i,release));
                var focus=Picture(marker.rectTransform,"Focus",ReadyIcon("HeroDediType2"),new Vector2(0,-17.25f),new Vector2(46.8f,47.7f));focus.color=release.color;
                var line=Picture(area,"EffectLead"+i,ReadyIcon("ImprintLead"),lead[i],new Vector2(247.5f,37.5f));line.rectTransform.pivot=new Vector2(0,.5f);line.rectTransform.localScale=new Vector3(i>=2?-1:1,i==1||i==3?-1:1,1);
                var effect=Text(area,"Effect"+i,captions[i],new Vector2(250,58),27);effect.enableWordWrapping=true;effect.color=new Color32(190,199,207,255);local.Add(("effect"+i,effect));
            }
            var description=Text(area,"Explanation",new Vector2(0,-375),new Vector2(1200,70),27);description.color=new Color32(166,204,210,255);description.enableWordWrapping=true;local.Add(("description",description));
            local.Add(("title",modal.Require<GameText>("title")));local.Add(("close",modal.Require<GameButton>("close")));local.Add(("closeHint",modal.Require<GameText>("closeHint")));MergeReadyBindings(modal,local);keys.Add(("effectPanel",modal));keys.Add(("effectRoot",modal.gameObject));
        }
        static void MergeReadyBindings(BindingMap map,List<(string,Object)> values)
        {
            var so=new SerializedObject(map);var entries=so.FindProperty("entries");var old=new Dictionary<string,Object>();for(int i=0;i<entries.arraySize;i++){var row=entries.GetArrayElementAtIndex(i);old.Add(row.FindPropertyRelative("key").stringValue,row.FindPropertyRelative("component").objectReferenceValue);}foreach(var value in values)old[value.Item1]=value.Item2;entries.arraySize=old.Count;int at=0;foreach(var value in old){var row=entries.GetArrayElementAtIndex(at++);row.FindPropertyRelative("key").stringValue=value.Key;row.FindPropertyRelative("component").objectReferenceValue=value.Value;}so.ApplyModifiedPropertiesWithoutUndo();map.Validate();
        }
        static void ReadyRule(RectTransform p,string n,Vector2 at,float length,bool vertical=false,float height=12)
        {var image=Picture(p,n,Load<Sprite>(Common+"Textures/Formation/Controls/Bar2.png"),at,new Vector2(length,height));image.type=Image.Type.Sliced;image.color=new Color32(137,105,58,200);if(vertical)image.rectTransform.localRotation=Quaternion.Euler(0,0,90);}
        static void ReadySplitRule(RectTransform parent,string name,Vector2 position,float length,bool vertical=false)
        {
            // battle_ready_renew uses _bar_4 for RIGHT/bar2 and _bar_1 for n_map_name/bar1.
            // Both original ImageViews enable scale9: preserve their end ornaments, stretch only the line.
            float height=vertical?25.5f:21;var sprite=vertical?ReadyIcon("Bar4"):Load<Sprite>(Common+"Textures/Popup/Bar1.png");
            var root=Box(parent,name,position,new Vector2(length,height));
            for(int i=0;i<2;i++)
            {var image=Picture(root,i==0?"Left":"Right",sprite,new Vector2((i==0?-1:1)*length*.25f,0),new Vector2(length*.5f,height));image.type=Image.Type.Sliced;image.pixelsPerUnitMultiplier=1/1.5f;image.color=new Color32(146,109,62,vertical?(byte)255:(byte)178);if(i==1)image.rectTransform.localRotation=Quaternion.Euler(0,0,180);}
            if(vertical)root.localRotation=Quaternion.Euler(0,0,90);
        }
    }
}
