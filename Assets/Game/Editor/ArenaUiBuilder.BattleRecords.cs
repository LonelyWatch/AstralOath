using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using Directory = global::AstralOath.Editor.NameDirs;
using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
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
        public const string BattleRecordsPath=Arena+"Res/Prefab/BattleRecords.prefab";
        public const string ReplayBarPath="Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab";
        public const string BattleRecordTextPath=Arena+"Configs/BattleRecordText.json";

        [MenuItem("Tools/游戏主页/生成战斗记录与回放")]
        public static void GenerateBattleRecords()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(BattleRecordsPath));
            Directory.CreateDirectory(Path.GetDirectoryName(ReplayBarPath));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            labels=JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows.ToDictionary(x=>x.key,x=>x.text);
            foreach(var row in JsonUtility.FromJson<LabelFile>(File.ReadAllText(BattleRecordTextPath)).rows)labels[row.key]=row.text;
            Save(BuildBattleRecords(),BattleRecordsPath);
            Save(BuildReplayBar(),ReplayBarPath);
            AssetDatabase.SaveAssets();
        }

        private static GameObject BuildBattleRecords()
        {
            var root=Root("BattleRecords");
            Paint(Area(root,"Background",0,0,1,1),null,new Color32(11,18,30,255));
            Cover(root,"Season",Art("pvp_rta_ss21_d"));
            Paint(Area(root,"Shade",0,0,1,1),null,Black(.65f));
            var top=Area(root,"Header",0,0,1,.092f);Paint(top,null,Black(.7f));
            var keys=new List<(string,Object)>{("back",SharedHeaderBack(top)),("title",AccountPageTitle(top,"Title","record.title"))};
            var body=Area(root,"Body",.10f,.115f,.80f,.85f);
            Picture(body,"HistoryIcon",TowerArt("icon_menu_pvplog"),0,0,.035f,.075f,true);
            var mine=RecordTab(body,"Mine","record.mine",.05f,out var mineLabel,out var mineSelected);
            var all=RecordTab(body,"All","record.all",.25f,out var allLabel,out var allSelected);
            keys.AddRange(new (string,Object)[]{("mine",mine),("all",all),("mineLabel",mineLabel),("allLabel",allLabel),("mineSelected",mineSelected),("allSelected",allSelected)});
            Picture(body,"Rule",Art("_bar_2"),0,.093f,1,.008f);
            var list=Scroll(body,"Records",0,.12f,1,.72f);keys.Add(("list",list));
            var row=Area(list.content,"RecordRow",0,0,1,1);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight=162f;
            // Native pvplive_history_item: avatar columns, outcome and a small gold info action.
            Paint(row,CommonArt("_btn_small_black"),new Color32(230,230,230,245),false,true);
            var rowKeys=new List<(string,Object)>();
            var ally=Avatar(row,"AllyAvatar",.018f,.13f,.088f,.74f);
            var enemy=Avatar(row,"EnemyAvatar",.49f,.13f,.088f,.74f);
            rowKeys.Add(("allyFace",ally.Require<Image>("portrait")));rowKeys.Add(("enemyFace",enemy.Require<Image>("portrait")));
            rowKeys.Add(("ally",Text(row,"AllyName",null,28,.12f,.15f,.30f,.26f)));
            rowKeys.Add(("enemy",Text(row,"EnemyName",null,28,.59f,.15f,.22f,.26f)));
            rowKeys.Add(("number",Text(row,"Number",null,23,.12f,.68f,.29f,.20f,Mist)));
            rowKeys.Add(("metadata",Text(row,"Metadata",null,22,.12f,.44f,.35f,.20f,Mist)));
            rowKeys.Add(("outcome",Text(row,"Outcome",null,25,.59f,.48f,.22f,.27f,Gold)));
            var result=CommonButton(row,"Styles/Gold/CancelButton","record.result",.825f,.10f,.16f,.36f);
            var replay=CommonButton(row,"Styles/Green/ConfirmButton","record.replay",.825f,.54f,.16f,.36f);
            RecordAction(rowKeys,"result",result);RecordAction(rowKeys,"replay",replay);Bind(row,rowKeys.ToArray());
            row.gameObject.SetActive(false);keys.Add(("row",row.gameObject));
            keys.Add(("status",Text(body,"Status",null,27,.12f,.4f,.76f,.09f,Mist,TextAlignmentOptions.Center,true)));
            var previous=CommonButton(body,"Styles/Gold/CancelButton","record.previous",.235f,.89f,.18f,.085f);
            var next=CommonButton(body,"Styles/Gold/CancelButton","record.next",.585f,.89f,.18f,.085f);
            RecordAction(keys,"previous",previous);RecordAction(keys,"next",next);
            keys.Add(("page",Text(body,"Page",null,26,.43f,.89f,.14f,.085f,Color.white,TextAlignmentOptions.Center)));
            BuildRecordDetail(root,keys);
            Bind(root,keys.ToArray());
            RecordsAnchorAuthor.Configure(root.GetComponent<BindingMap>());
            return root.gameObject;
        }

        private static GameButton RecordTab(RectTransform body,string name,string caption,float x,out GameText label,out GameObject selected)
        {
            var rect=Area(body,name,x,0,.19f,.085f);var button=Button(rect,null,Color.clear);
            button.transition=Selectable.Transition.None;
            selected=Picture(rect,"Selected",Art("Draft/_tap_select_blue2"),0,0,1,1).gameObject;
            label=Text(rect,"Label",caption,31,0,0,1,1,Color.white,TextAlignmentOptions.Center);
            return button;
        }

        private static void BuildRecordDetail(RectTransform root,List<(string,Object)> keys)
        {
            var detail=Prefab(root,"ChoicePopup",0,0,1,1);detail.name="ResultPanel";
            var map=detail.GetComponent<BindingMap>();var body=map.Require<RectTransform>("body");Place(body,.13f,.12f,.74f,.76f);
            var bg=map.Require<Image>("background");
            // history_info uses the same source image as ChoicePopup, but its cap rectangle
            // is (54,54,8,8). A 40px cap stretches the rounded white outline into the center.
            bg.sprite=RecordFrame();bg.type=Image.Type.Sliced;bg.pixelsPerUnitMultiplier=2f/3f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(bg);
            map.Require<GameButton>("choiceTemplate").gameObject.SetActive(false);
            keys.Add(("detail",detail.gameObject));keys.Add(("detailClose",map.Require<GameButton>("dismiss")));
            keys.Add(("detailTitle",Text(body,"Title",null,35,.045f,.08f,.91f,.08f)));
            Picture(body,"TitleRule",Art("_bar_2"),.045f,.18f,.91f,.008f);
            keys.Add(("detailAlly",Text(body,"AllyResult",null,26,.045f,.215f,.43f,.52f,Color.white,TextAlignmentOptions.TopLeft,true)));
            keys.Add(("detailEnemy",Text(body,"EnemyResult",null,26,.525f,.215f,.43f,.52f,Color.white,TextAlignmentOptions.TopLeft,true)));
            keys.Add(("detailStatus",Text(body,"Status",null,23,.045f,.75f,.91f,.075f,Mist,TextAlignmentOptions.Center,true)));
            var replay=CommonButton(body,"Styles/Green/ConfirmButton","record.replay",.39f,.84f,.22f,.085f);
            RecordAction(keys,"detailReplay",replay);detail.gameObject.SetActive(false);
        }

        private static Sprite RecordFrame()
        {
            const string path=Arena+"Res/Textures/RecordFrame.asset";
            var source=Load<Sprite>(Common+"Textures/_box_black_white.png");
            var pivot=new Vector2(source.pivot.x/source.rect.width,source.pivot.y/source.rect.height);
            var frame=Sprite.Create(source.texture,source.rect,pivot,
                source.pixelsPerUnit,0,SpriteMeshType.FullRect,new Vector4(54,54,54,54));
            frame.name="RecordFrame";
            var existing=AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if(!existing)
            {
                AssetDatabase.CreateAsset(frame,path);
                return frame;
            }
            // Repeated generation updates the same asset and keeps its GUID and references.
            EditorUtility.CopySerialized(frame,existing);
            Object.DestroyImmediate(frame);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static GameObject BuildReplayBar()
        {
            var root=Root("ReplayBar");
            // Native replay_bar is 1280x120, anchored to the bottom of the 1280x720 scene.
            var bar=Area(root,"Controls",0,1f-120f/720f,1,120f/720f);
            var art=Load<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Replay/ReplayBar.png");
            SourceOverlay.Apply(Paint(bar,null,new Color32(8,14,25,202),false));
            var frame=Picture(bar,"TurnFrame",art,0,-1f/120f,1,53f/120f);
            frame.color=Black(204f/255f);SourceOverlay.Apply(frame);
            Picture(bar,"TurnBar",art,0,0,1,51f/120f).color=new Color32(143,169,198,113);
            var progress=Text(bar,"Progress",null,23,0,0,1,1,new Color32(244,161,61,255),TextAlignmentOptions.Center);
            Fixed(progress.rectTransform,new Vector2(0,56),new Vector2(355,49));
            var keys=new List<(string,Object)>{("progress",progress)};
            var emblem=Picture(bar,"ReplayIcon",ReplayArt("ReplayIcon"),0,0,1,1,true);
            Fixed(emblem.rectTransform,new Vector2(-195,56),new Vector2(28,28));
            var previous=Control("Previous","record.pause",-119,103);
            var pause=Control("Pause","record.pause",0,103);
            var next=Control("Next","record.pause",119,103);
            var speed=Control("Speed","record.waitSpeed",285,144);
            var exit=Control("Exit","record.exit",-137,188,1);
            keys.Add(("previous",previous));keys.Add(("next",next));
            RecordAction(keys,"pause",pause);RecordAction(keys,"speed",speed);RecordAction(keys,"exit",exit);
            var previousIcon=Picture((RectTransform)previous.transform,"StepIcon",ReplayArt("ReplayArrow"),.26f,.20f,.48f,.58f,true);
            previousIcon.rectTransform.localScale=new Vector3(-1,1,1);
            Picture((RectTransform)next.transform,"StepIcon",ReplayArt("ReplayArrow"),.26f,.20f,.48f,.58f,true);
            var pauseRect=(RectTransform)pause.transform;
            keys.Add(("pauseIcon",Picture(pauseRect,"PauseIcon",ReplayArt("PauseIcon"),.26f,.20f,.48f,.58f,true).gameObject));
            var playIcon=Picture(pauseRect,"PlayIcon",ReplayArt("PlayIcon"),.26f,.20f,.48f,.58f,true);playIcon.gameObject.SetActive(false);keys.Add(("playIcon",playIcon.gameObject));
            foreach(var icon in new[]{previousIcon,((RectTransform)next.transform).Find("StepIcon").GetComponent<Image>(),
                ((RectTransform)pause.transform).Find("PauseIcon").GetComponent<Image>(),playIcon})
                Fixed(icon.rectTransform,Vector2.zero,new Vector2(34,34));
            pause.GetComponent<BindingMap>().Require<GameText>("label").gameObject.SetActive(false);
            foreach(var step in new[]{previous,next}) step.GetComponent<BindingMap>().Require<GameText>("label").gameObject.SetActive(false);
            Place(speed.GetComponent<BindingMap>().Require<GameText>("label").rectTransform,0,0,1,1);
            Place(exit.GetComponent<BindingMap>().Require<GameText>("label").rectTransform,0,0,1,1);
            foreach(var control in new[]{pause,speed,exit})
                PrefabUtility.RecordPrefabInstancePropertyModifications(control.GetComponent<BindingMap>().Require<GameText>("label").rectTransform);
            // The background follows the bottom edge. Fixed controls group around the center and exit follows the right edge.
            bar.anchorMin=Vector2.zero;bar.anchorMax=Vector2.right;
            bar.pivot=new Vector2(.5f,0);bar.sizeDelta=new Vector2(0,180);bar.anchoredPosition=Vector2.zero;
            foreach(var strip in new[]{frame.rectTransform,bar.Find("TurnBar").GetComponent<RectTransform>()})
            {
                strip.anchorMin=new Vector2(0,1);strip.anchorMax=Vector2.one;
                strip.pivot=new Vector2(.5f,1);strip.anchoredPosition=Vector2.zero;strip.sizeDelta=new Vector2(0,76.5f);
            }
            Bind(root,keys.ToArray());return root.gameObject;

            GameButton Control(string name,string label,float x,float width,float anchor=.5f)
            {
                // Reuse the common button lifecycle/feedback, with the icon-only native replay skin.
                var button=CommonButton(bar,"Styles/Gold/CancelButton",label,0,0,1,1);
                button.name=name;
                var rect=(RectTransform)button.transform;
                Fixed(rect,new Vector2(x,-33),new Vector2(width,85),anchor);
                PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
                PrefabUtility.RecordPrefabInstancePropertyModifications(button.gameObject);
                CommonButtonAuthor.ExcludeDefault(button);
                var image=(Image)button.targetGraphic;image.sprite=null;image.color=Color.clear;
                button.transition=Selectable.Transition.None;
                PrefabUtility.RecordPrefabInstancePropertyModifications(image);PrefabUtility.RecordPrefabInstancePropertyModifications(button);
                return button;
            }

            static void Fixed(RectTransform rect,Vector2 position,Vector2 size,float anchor=.5f)
            {
                rect.anchorMin=rect.anchorMax=new Vector2(anchor,.5f);
                rect.pivot=Vector2.one*.5f;rect.anchoredPosition=position;rect.sizeDelta=size;
            }
        }

        public static void GenerateReplayBar()
        {
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            labels=JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows.ToDictionary(x=>x.key,x=>x.text);
            foreach(var row in JsonUtility.FromJson<LabelFile>(File.ReadAllText(BattleRecordTextPath)).rows)labels[row.key]=row.text;
            Save(BuildReplayBar(),ReplayBarPath);
            AssetDatabase.SaveAssets();
        }
        private static Sprite ReplayArt(string name)=>Load<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Replay/"+name+".png");

        private static void RecordAction(List<(string,Object)> keys,string key,GameButton action)
        {
            keys.Add((key,action));var label=action.GetComponent<BindingMap>().Require<GameText>("label");
            label.fontSize=24;label.fontStyle=FontStyles.Normal;label.alignment=TextAlignmentOptions.Center;
            PrefabUtility.RecordPrefabInstancePropertyModifications(label);keys.Add((key+"Label",label));
        }
    }
}
