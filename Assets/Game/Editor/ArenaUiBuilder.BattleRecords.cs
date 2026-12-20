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
            Cover(root,"Season",Art("pvp_rta_ss21_d"), referenceBackdrop: true);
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
            RecordAction(rowKeys,"result",result);RecordAction(rowKeys,"replay",replay);
            AddRecordBadges(row,rowKeys);
            Bind(row,rowKeys.ToArray());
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
            var title=Text(body,"Title",null,40,.045f,.08f,.91f,.08f,Color.white,TextAlignmentOptions.MidlineLeft);
            keys.Add(("detailTitle",title));
            Picture(body,"TitleRule",Art("_bar_2"),.045f,.18f,.91f,.008f);
            keys.Add(("detailAlly",Text(body,"AllyResult",null,26,.045f,.215f,.43f,.52f,Color.white,TextAlignmentOptions.TopLeft,true)));
            keys.Add(("detailEnemy",Text(body,"EnemyResult",null,26,.525f,.215f,.43f,.52f,Color.white,TextAlignmentOptions.TopLeft,true)));
            keys.Add(("detailStatus",Text(body,"Status",null,23,.045f,.75f,.91f,.075f,Mist,TextAlignmentOptions.Center,true)));
            var replay=CommonButton(body,"Styles/Green/ConfirmButton","record.replay",.39f,.84f,.22f,.085f);
            RecordAction(keys,"detailReplay",replay);
            keys.Add(("lineup",BuildHistoryTeams(map,title,replay)));
            detail.gameObject.SetActive(false);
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
            const float design=1.5f;
            var white=ReplayArt("ReplayWhite");
            var blank=ReplayArt("ReplayBlank");
            var gradient=ReplayArt("ReplayGradient");
            var stripe=ReplayArt("ReplayBar");
            var orange=new Color32(255,120,0,255);

            // The original match frame remains undimmed above the two lower gradients.
            var nearGradient=DrawGradient("NearGradient",640,83,1.6f,204);
            var farGradient=DrawGradient("FarGradient",650,108,2.4f,153);
            var bar=Area(root,"Controls",0,0,1,1);
            BottomStrip(bar,0,120);
            // Align the authored footer to the effective pixels of the 2022-12-22 match image.
            bar.anchoredPosition=new Vector2(0,-4.5f);
            SourceOverlay.Apply(Paint(bar,white,new Color32(0,0,0,63)));
            DrawStrip("TurnFrame",68,53,new Color32(0,0,0,204));
            var turnBar=DrawStrip("TurnBar",69,51,Color.white);
            turnBar.rectTransform.sizeDelta+=new Vector2(-90,0);
            turnBar.rectTransform.anchoredPosition+=new Vector2(-1.8f,0);
            turnBar.enabled=false;

            var progress=Text(bar,"Progress",null,50*.5f*design,0,0,1,1,orange,TextAlignmentOptions.Center);
            BottomFixed(progress.rectTransform,new Vector2(15,117)*design,new Vector2(231,26)*design);
            progress.overflowMode=TextOverflowModes.Ellipsis;
            var emblem=Picture(bar,"ReplayIcon",ReplayArt("ReplayIcon"),0,0,1,1,true);
            emblem.color=orange;
            BottomFixed(emblem.rectTransform,new Vector2(-108,117)*design,Vector2.one*38*design);
            var note=Text(bar,"TurnInfo","record.replay.stepHint",24*.71f*design,0,0,1,1,
                new Color32(255,255,255,76),TextAlignmentOptions.MidlineLeft);
            BottomFixed(note.rectTransform,new Vector2(67,44)*design,new Vector2(420,80)*(.71f*design),0);
            note.rectTransform.pivot=new Vector2(0,.5f);
            var info=Picture(bar,"InfoIcon",ReplayArt("ReplayInfo"),0,0,1,1,true);
            info.color=new Color32(255,255,255,76);
            BottomFixed(info.rectTransform,new Vector2(45.7f,44.71f)*design,Vector2.one*(27*1.16f*.71f*design),0);

            var previousTurn=Control("PreviousTurn",453,87);
            var previous=Control("Previous",543,87);
            var pause=Control("Pause",640,92);
            var next=Control("Next",738,87);
            var nextTurn=Control("NextTurn",825,87);
            previousTurn.interactable=nextTurn.interactable=false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(previousTurn);
            PrefabUtility.RecordPrefabInstancePropertyModifications(nextTurn);
            Arrow(previousTurn,"OuterArrow",-5,true);Arrow(previousTurn,"InnerArrow",6,true);
            Arrow(previous,"StepIcon",0,true);
            Arrow(next,"StepIcon",0,false);
            Arrow(nextTurn,"InnerArrow",-5,false);Arrow(nextTurn,"OuterArrow",6,false);
            var pauseIcon=Icon(pause,"PauseIcon",ReplayArt("PauseIcon"),0,Vector2.one*45);
            var playIcon=Icon(pause,"PlayIcon",ReplayArt("PlayIcon"),0,Vector2.one*45);
            playIcon.SetActive(false);

            // Controls belong to the current client. Archived battle scenes may predate DungeonPause.
            var options=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(DungeonPauseAuthor.Path),root);
            var keys=new List<(string,Object)>{("controls",bar.gameObject),("nearGradient",nearGradient),("farGradient",farGradient),
                ("options",options.GetComponent<BindingMap>()),("progress",progress),("progressIcon",emblem.rectTransform),("stepHint",note),
                ("previous",previous),("next",next),("previousTurn",previousTurn),("nextTurn",nextTurn),
                ("pauseIcon",pauseIcon),("playIcon",playIcon),("turnBar",turnBar)};
            RecordAction(keys,"pause",pause);
            Bind(root,keys.ToArray());
            return root.gameObject;

            Image DrawStrip(string name,float bottom,float height,Color tint)
            {
                var rect=Area(bar,name,0,0,1,1);
                BottomStrip(rect,bottom,height);
                var image=Paint(rect,stripe,tint);
                SourceOverlay.Apply(image);
                return image;
            }

            GameObject DrawGradient(string name,float x,float y,float heightScale,byte opacity)
            {
                var image=Picture(root,name,gradient,0,0,1,1);
                var rect=image.rectTransform;
                BottomStrip(rect,y,113*heightScale);
                rect.pivot=new Vector2(.5f,.5f);
                rect.anchoredPosition=new Vector2(x-640,y)*design;
                rect.sizeDelta=new Vector2((20*69.6f-1280)*design,rect.sizeDelta.y);
                rect.localScale=new Vector3(1,-1,1);
                image.color=new Color32(255,255,255,opacity);
                SourceOverlay.Apply(image);
                return image.gameObject;
            }

            void Arrow(GameButton button,string name,float x,bool left) =>
                Icon(button,name,ReplayArt("ReplayArrow"),x,new Vector2(15,24)).transform.localScale=
                    left?new Vector3(-1,-1,1):Vector3.one;

            GameObject Icon(GameButton button,string name,Sprite sprite,float x,Vector2 size)
            {
                var image=Picture((RectTransform)button.transform,name,sprite,0,0,1,1,true);
                var rect=image.rectTransform;
                rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);
                rect.sizeDelta=size*design;
                rect.anchoredPosition=new Vector2(x*design,0);
                return image.gameObject;
            }

            GameButton Control(string name,float x,float width)
            {
                var button=CommonButton(bar,"Styles/Gold/CancelButton","record.pause",0,0,1,1);
                button.name=name;
                var rect=(RectTransform)button.transform;
                BottomFixed(rect,new Vector2(x-640,40)*design,new Vector2(width,76)*design);
                PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
                PrefabUtility.RecordPrefabInstancePropertyModifications(button.gameObject);
                CommonButtonAuthor.ExcludeDefault(button);
                var image=(Image)button.targetGraphic;image.sprite=blank;image.color=Color.white;
                button.transition=Selectable.Transition.None;
                button.DimOnPress=false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(image);PrefabUtility.RecordPrefabInstancePropertyModifications(button);
                var caption=button.GetComponent<BindingMap>().Require<GameText>("label");
                caption.gameObject.SetActive(false);
                PrefabUtility.RecordPrefabInstancePropertyModifications(caption.gameObject);
                return button;
            }

            static void BottomStrip(RectTransform rect,float bottom,float height)
            {
                rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.right;
                rect.pivot=new Vector2(.5f,0);
                rect.anchoredPosition=new Vector2(0,bottom*design);
                rect.sizeDelta=new Vector2(0,height*design);
            }

            static void BottomFixed(RectTransform rect,Vector2 position,Vector2 size,float anchor=.5f)
            {
                rect.anchorMin=rect.anchorMax=new Vector2(anchor,0);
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
