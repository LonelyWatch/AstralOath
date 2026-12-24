using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Collections.Generic;
using System.IO;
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
        private const string AttendanceFolder = Home + "Res/Attendance/";
        private const string AttendancePath = Home + "Res/Prefab/MerurinAttendance.prefab";
        private const string AttendanceDayPath = Home + "Res/Prefab/MerurinAttendanceDay.prefab";
        private const string AttendanceArtPath = AttendanceFolder + "MerurinAttendanceArt.asset";

        [MenuItem("Tools/游戏主页/生成梅露铃签到")]
        public static void GenerateMerurinAttendance()
        {
            GenerateMerurinAttendancePresentation();
            Save(BuildMailWindow().gameObject, MailWindowPath);
            Save(BuildHome(), Assets[0].Path);
            ConfigureCollectors();
        }

        public static void GenerateMerurinAttendancePresentation()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            labels = JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows.ToDictionary(row => row.key, row => row.text);
            BuildAttendanceAssets();
        }

        private static void BuildAttendanceAssets()
        {
            var art = AssetDatabase.LoadAssetAtPath<MerurinAttendanceArt>(AttendanceArtPath);
            if (!art) { art = ScriptableObject.CreateInstance<MerurinAttendanceArt>(); AssetDatabase.CreateAsset(art, AttendanceArtPath); }
            art.courier = new MerurinAttendanceArt.Courier { id = "npc1004", skeleton = Load<TextAsset>(AttendanceFolder + "npc1004.spine.json"),
                atlas = Load<TextAsset>(AttendanceFolder + "npc1004.atlas.txt"), page = Load<Texture2D>(AttendanceFolder + "npc1004.png") };
            art.fallbackIcon=MailArt("supply_box");
            // Client art catalog. The server supplies the chosen icon, item and amount for each day.
            art.icons = new[] { "token_light", "token_gold", "icon_eq_stone_equip_2", "token_ticket_rare",
                "ma_moragora1", "token_crystal", "ma_elemental_2", "token_ticket_special", "sp_artibox_3",
                "sp_herobox_3", "token_ticket_moon" }.Select(FindRewardIcon).ToArray();
            art.itemBackgrounds = Enumerable.Range(1,5).Select(InventoryFrame).ToArray();
            const string audioFolder = Home + "Res/Sounds/Attendance/";
            art.claimCues = Enumerable.Range(1,4).Select(n => Load<AudioClip>(audioFolder+"CalendarClaim"+n+".wav")).ToArray();
            art.courierVoices = Enumerable.Range(1,4).Select(n => Load<AudioClip>(audioFolder+"MerurinVoice"+n+".wav")).ToArray();
            art.voiceLocale = "ja";
            EditorUtility.SetDirty(art);

            BuildAttendanceDayCard(art);

            var root=Root("MerurinAttendance");
            var audio = root.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0;
            Paint(Area(root,"Lobby shade",0,0,1,1),null,Black(1-Mathf.GammaToLinearSpace(.29f)),true);
            var dim=Paint(Area(root,"Source dim",0,0,1,1),Load<Sprite>(Common+"Textures/FeatureNotice/_dim.png"),Color.white,sliced:true);
            dim.pixelsPerUnitMultiplier=1f/HomeDesignScale;
            var body=Area(root,"Calendar composition",0,0,1,1);
            var fit=body.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent; fit.aspectRatio=16f/9f;
            var map=new List<(string Key,Object Target)>();
            map.Add(("audio",audio));
            // 00:14 holds on the courier's upper body. Her face is one quarter down the
            // screen and her skirt continues behind Confirm, below the lower crop.
            var portrait=Area(body,"Courier",.385f,-.082f,.904f,1.61f).gameObject.AddComponent<RawImage>();
            portrait.raycastTarget=false;
            map.Add(("portrait",portrait));
            // calendar.csb places this vignette above the courier and below the paper.
            // The lower dress and bag stay visible behind the reward count.
            Paint(Area(body,"Courier lower shade",.523f,.578f,.737f,.719f),
                Load<Sprite>(Arena+"Res/Textures/_grow.png"),
                new Color(1,1,1,1-Mathf.GammaToLinearSpace(1-178f/255f)));
            var board=Area(body,"Original calendar paper",21f/1280f,18f/720f,860f/1280f,691f/720f);
            Paint(board,Load<Sprite>(AttendanceFolder+"z_merurin_bg.png"),Color.white);
            var title=Text(board,"Title","attendance.title",69,.07f,.027f,.86f,.101f,Color.white,TextAlignmentOptions.Center);
            title.fontStyle=FontStyles.Bold; title.enableVertexGradient=true;
            var blue=new Color32(18,145,181,255);var indigo=new Color32(52,62,150,255);
            title.colorGradient=new VertexGradient(blue,indigo,blue,indigo);
            Text(board,"Daily rule","attendance.daily",26,.08f,.122f,.84f,.038f,new Color32(91,91,124,255),TextAlignmentOptions.Center);
            for(int i=0;i<28;i++)
            {
                var cell=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(AttendanceDayPath),board);
                cell.name=global::AstralOath.Client.Core.NodeLabel.Format("Day "+(i+1));
                Place((RectTransform)cell.transform,.053f+(i%7)*112f/860f,.198f+(i/7)*130f/691f,.106f,.172f);
                map.Add(("day"+(i+1),cell.GetComponent<BindingMap>()));
            }
            Paint(Area(body,"Summary separator",.737f,.805f,.207f,.014f),Load<Sprite>(Common+"Textures/_bar_2.png"),new Color32(146,109,62,178),sliced:true);
            map.Add(("streak",Text(body,"Consecutive logins",null,31,.70f,.748f,.28f,.061f,
                new Color32(194,159,108,255),TextAlignmentOptions.Center)));
            map.Add(("collected",Text(body,"Rewards received",null,32,.70f,.805f,.28f,.061f,Color.white,TextAlignmentOptions.Center)));
            var confirm=CommonButton(body,"Styles/Blue/ConfirmButton","arena.confirm",939f/1280f,633f/720f,271f/1280f,71f/720f);
            map.Add(("confirm",confirm));
            var effect = Area(root,"Calendar claim light",0,0,1,1).gameObject.AddComponent<MerurinClaimEffect>();
            effect.Configure(Load<Texture2D>(AttendanceFolder+"ui_calendar_eff.png"),
                Load<TextAsset>(AttendanceFolder+"ui_calendar_eff.bytes"));
            string lightPath=AttendanceFolder+"MerurinClaimLight.mat";
            var light=AssetDatabase.LoadAssetAtPath<Material>(lightPath);
            if(!light)
            {
                light=new Material(Load<Material>(Common+"Materials/SourceAdditive.mat"));
                AssetDatabase.CreateAsset(light,lightPath);
            }
            // The original additive pass blends in display space over the light calendar paper.
            SetAttendanceItemStyle(light);
            effect.material=light;
            effect.enabled = false;
            map.Add(("claimEffect",effect));
            var tip=NestItemTooltip(root);
            // A held tooltip must not intercept the pointer that opened it.
            var tipGroup = tip.gameObject.AddComponent<CanvasGroup>();
            tipGroup.blocksRaycasts = tipGroup.interactable = false;
            var card = tip.Require<RectTransform>("tooltipPanel");
            var frame = card.GetComponentInChildren<Image>(true);
            var underlay = Object.Instantiate(frame,frame.transform.parent,false);
            underlay.name = global::AstralOath.Client.Core.NodeLabel.Format("Calendar paper occlusion");
            underlay.transform.SetAsFirstSibling();
            underlay.color = new Color32(16,24,33,220);
            underlay.raycastTarget = false;
            map.Add(("itemTooltip",tip));
            tip.gameObject.SetActive(false);
            Bind(root,map.ToArray());
            AttendancePageAuthor.ConfigureNew(root.GetComponent<BindingMap>());
            CoreButtonAuthor.ConfigureAttendance(root.GetComponent<BindingMap>());
            Save(root.gameObject,AttendancePath);
            AssetDatabase.SaveAssets();
        }

        // 校准签到数量的字面与领取星芒的柔光范围。参数 light 为签到专属发光材质。返回 void，保存材质参数。
        private static void SetAttendanceItemStyle(Material light)
        {
            var quantity=Load<Material>(AttendanceFolder+"MerurinQuantity.mat");
            quantity.SetFloat("_FaceDilate",.23f);
            light.SetFloat("_BackdropGamma",.65f);
            light.SetFloat("_HaloTrim",.48f);
            EditorUtility.SetDirty(quantity);
            EditorUtility.SetDirty(light);
            AssetDatabase.SaveAssetIfDirty(quantity);
            AssetDatabase.SaveAssetIfDirty(light);
        }

        private static void BuildAttendanceDayCard(MerurinAttendanceArt art)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(AttendanceDayPath))
            {
                AttendanceDayAuthor.Generate();
                return;
            }
            var day = Root("MerurinAttendanceDay");
            var dayLabel = Area(day, "Date pill", -.024f,-.014f,1.048f,.248f);
            var pillSprite=Load<Sprite>(AttendanceFolder+"_box_r_g.png");
            var backing=Paint(dayLabel,pillSprite,new Color32(117,143,228,167),sliced:true);
            backing.pixelsPerUnitMultiplier=1f/HomeDesignScale;
            var pill=Paint(Area(dayLabel,"Source face",0,0,1,1),pillSprite,new Color32(117,143,228,255),sliced:true);
            pill.pixelsPerUnitMultiplier=1f/HomeDesignScale;
            var date = Text(dayLabel, "Day", null, 26, 0,0,1,1, Color.white, TextAlignmentOptions.Center);
            var item = Area(day,"Reward",.015f,.249f,.97f,.75f);
            var inspect = Button(item,art.itemBackgrounds[0],Color.white);
            var icon = Picture(item,"Icon",art.icons[0],.04f,.025f,.92f,.92f,true);
            var quantity = Text(item,"Quantity",null,34,-.13f,.72f,1.26f,.32f,Color.white,TextAlignmentOptions.Center);
            quantity.enableWordWrapping=false;
            quantity.fontSharedMaterial=Load<Material>(AttendanceFolder+"MerurinQuantity.mat");
            var stamp = Area(item,"Claimed",0,0,1,1);
            Paint(stamp,null,new Color32(210,198,162,158));
            Picture(stamp,"Check",Load<Sprite>(Common+"Textures/HeroRoster/cm_icon_check_b.png"),.30f,.30f,.40f,.40f,true).color=new Color32(107,193,27,255);
            Bind(day,("inspect",inspect),("rewardIcon",icon),("background",(Image)inspect.targetGraphic),
                ("quantity",quantity),("day",date),("stamp",stamp.gameObject));
            AttendanceDayAuthor.Configure(day.GetComponent<BindingMap>());
            Save(day.gameObject,AttendanceDayPath);
        }

        private static Sprite FindRewardIcon(string name)
        {
            if(string.IsNullOrWhiteSpace(name)) return null;
            var paths=AssetDatabase.FindAssets(SourceAssetKey.LabelFor(name)+" t:Sprite",new[]{"Assets/Game"})
                .Select(AssetDatabase.GUIDToAssetPath).Where(path=>Path.GetFileNameWithoutExtension(AssetNamePaths.OriginalNative(path))==name)
                .OrderBy(path=>path.StartsWith(Common+"Textures/ItemIcon/",System.StringComparison.Ordinal)?0:1)
                .ThenBy(path=>path,System.StringComparer.Ordinal);
            return paths.Select(AssetDatabase.LoadAssetAtPath<Sprite>).FirstOrDefault(sprite=>sprite);
        }

    }
}
