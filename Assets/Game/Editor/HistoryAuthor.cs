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
        public static void UpgradeRecordBadges()
        {
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            var root = PrefabUtility.LoadPrefabContents(BattleRecordsPath);
            try
            {
                var map = root.GetComponent<BindingMap>();
                var row = map.Require<GameObject>("row").GetComponent<BindingMap>();
                var entries = new SerializedObject(row).FindProperty("entries");
                var keys = new List<(string, Object)>();
                for (int i = 0; i < entries.arraySize; i++)
                {
                    var item = entries.GetArrayElementAtIndex(i);
                    var key = item.FindPropertyRelative("key").stringValue;
                    if (key == "versus") return;
                    keys.Add((key, item.FindPropertyRelative("component").objectReferenceValue));
                }
                var rect = (RectTransform)row.transform;
                AddRecordBadges(rect, keys);
                Bind(rect, keys.ToArray());
                RecordsAnchorAuthor.Configure(map);
                if (!PrefabUtility.SaveAsPrefabAsset(root, BattleRecordsPath))
                    throw new System.IO.IOException(BattleRecordsPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static void AddRecordBadges(RectTransform row, List<(string key, Object target)> keys)
        {
            const string icons = Arena + "Res/Textures/LobbyIcons/BattlePvpIcon";
            var replay = (GameText)keys.Find(entry => entry.key == "replayLabel").target;
            replay.alignment = TextAlignmentOptions.Center;
            PrefabUtility.RecordPrefabInstancePropertyModifications(replay);
            var versus = Picture(row, "Versus", Load<Sprite>(icons + "Vs.png"), 0, 0, 1, 1, true);
            keys.Add(("versus", versus));
            foreach (var (key, target) in keys)
            {
                if (target is not GameText text || key is not ("ally" or "enemy" or "metadata" or "number" or "outcome")) continue;
                bool player = key is "ally" or "enemy";
                text.alignment = player ? TextAlignmentOptions.Midline : TextAlignmentOptions.MidlineLeft;
                text.enableAutoSizing = true;
                text.fontSizeMax = player ? 29 : 23;
                text.fontSizeMin = player ? 19 : 16;
            }
            Badge("allyWin");
            Badge("enemyWin");

            void Badge(string key)
            {
                var badge = Area(row, key, 0, 0, 1, 1);
                Paint(badge, CommonArt("_btn_small_black"), new Color32(255, 241, 204, 255), false, true);
                var icon = Picture(badge, "Trophy", Load<Sprite>(icons + "Win.png"), 0, 0, 1, 1, true).rectTransform;
                icon.anchorMin = icon.anchorMax = new Vector2(0, .5f);
                icon.sizeDelta = new Vector2(30, 30);
                icon.anchoredPosition = new Vector2(20, 0);
                var label = Text(badge, "Win", null, 27, 0, 0, 1, 1,
                    new Color32(255, 214, 101, 255), TextAlignmentOptions.Midline);
                label.rectTransform.offsetMin = new Vector2(36, 0);
                label.rectTransform.offsetMax = new Vector2(-5, 0);
                label.fontStyle = FontStyles.Bold | FontStyles.Italic;
                label.enableAutoSizing = true;
                label.fontSizeMin = 16;
                label.fontSizeMax = 27;
                keys.Add((key, badge.gameObject));
                keys.Add((key + "Text", label));
                badge.gameObject.SetActive(false);
            }
        }

        // Update only the detail in the existing asset. Preserve row, pager and nested popup identities.
        public static void UpgradeRecordTeams()
        {
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            var root = PrefabUtility.LoadPrefabContents(BattleRecordsPath);
            try
            {
                var map = root.GetComponent<BindingMap>();
                var source = new SerializedObject(map);
                var entries = source.FindProperty("entries");
                var keys = new List<(string, Object)>();
                for (int i = 0; i < entries.arraySize; i++)
                {
                    var item = entries.GetArrayElementAtIndex(i);
                    var key = item.FindPropertyRelative("key").stringValue;
                    if (key == "lineup") return;
                    keys.Add((key, item.FindPropertyRelative("component").objectReferenceValue));
                }
                var popup = map.Require<GameObject>("detail").GetComponent<BindingMap>();
                keys.Add(("lineup", BuildHistoryTeams(popup, map.Require<GameText>("detailTitle"),
                    map.Require<GameButton>("detailReplay"))));
                Bind((RectTransform)map.transform, keys.ToArray());
                RecordsAnchorAuthor.Configure(map);
                if (!PrefabUtility.SaveAsPrefabAsset(root, BattleRecordsPath))
                    throw new System.IO.IOException(BattleRecordsPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // Coordinates are local to pvplive_battle_history_info's 1280 x 720 artboard.
        private static BindingMap BuildHistoryTeams(BindingMap popup, GameText title, GameButton replay)
        {
            var body = popup.Require<RectTransform>("body");
            var bindings = new List<(string, Object)>();
            var layer = Area(body, "MatchHistory", 0, 0, 1, 1);
            var board = Fixed(layer, "Teams", 0, -21.75f, 935, 703);
            board.localScale = Vector3.one * 1.5f;
            bindings.Add(("teams", board.gameObject));

            RectTransform Fixed(RectTransform parent, string name, float x, float y, float w, float h)
            {
                var rect = Area(parent, name, 0, 0, 1, 1);
                rect.anchorMin = rect.anchorMax = new Vector2(.5f,.5f);
                rect.anchoredPosition = new Vector2(x, y);
                rect.sizeDelta = new Vector2(w,h);
                return rect;
            }
            GameText Label(RectTransform parent, string key, float x, float y, float w, float h, float size, Color color)
            {
                var holder = Fixed(parent, key, x, y, w, h);
                var label = Text(holder, "Text", null, size, 0, 0, 1, 1, color, TextAlignmentOptions.Center);
                bindings.Add((key, label));
                return label;
            }
            Image Player(RectTransform parent, string key, float x, float y, float size)
            {
                var box = Fixed(parent, key, x, y, size, size);
                var avatar = Prefab(box, "PlayerAvatar", 0, 0, 1, 1).GetComponent<BindingMap>();
                avatar.Require<Image>("owner").gameObject.SetActive(false);
                var face = avatar.Require<Image>("portrait");
                bindings.Add((key, face));
                return face;
            }

            // Keep the shared popup and its close handler. The dimmer must cover the underlying history list.
            var dim = (Image)popup.Require<GameButton>("dismiss").targetGraphic;
            dim.sprite = Art("_dim");
            dim.color = Color.white;
            dim.type = Image.Type.Simple;
            PrefabUtility.RecordPrefabInstancePropertyModifications(dim);
            title.alignment = TextAlignmentOptions.MidlineLeft;
            title.fontSize = 40;
            var rule = body.Find(global::AstralOath.Client.Core.NodeLabel.Path("TitleRule")).GetComponent<Image>();
            rule.sprite = Art("_bar_23");
            rule.type = Image.Type.Sliced;
            rule.pixelsPerUnitMultiplier = 2f/3f;
            rule.color = new Color(1,1,1,.28f);
            var close = Label(layer,"closeHint",14,-521,186,38,26,new Color(1,1,1,.55f));
            var cross = Paint(Fixed(close.rectTransform.parent as RectTransform,"CloseIcon",-76,0,21,21),
                Art("cm_icon_etcclose"),new Color(1,1,1,.55f));
            cross.preserveAspect = true;
            var normal = CommonArt("_btn_small_black");
            var pressed = CommonArt("_btn_small_black_p");
            PressSprites(replay,normal,pressed);
            PrefabUtility.RecordPrefabInstancePropertyModifications(replay);
            PrefabUtility.RecordPrefabInstancePropertyModifications(replay.targetGraphic);
            var caption = replay.GetComponent<BindingMap>().Require<GameText>("label");
            caption.fontSize = 29;
            caption.margin = new Vector4(49,0,0,0);
            PrefabUtility.RecordPrefabInstancePropertyModifications(caption);
            var watch = Paint(Fixed((RectTransform)replay.transform,"ReplayGlyph",-96,0,55,55),
                Art("History/WatchReplay"),new Color(1,1,1,.8f));
            watch.preserveAspect = true;

            var railMask = Fixed(board, "Rails", 0, -78, 838, 496);
            railMask.gameObject.AddComponent<RectMask2D>();
            for (int side = 0; side < 2; side++)
            {
                bool enemy = side == 1;
                int sign = enemy ? 1 : -1;
                var rail = Paint(Fixed(railMask, "Rail"+side, sign*275, -31, 575*.85f, 750*.85f),
                    Art("History/HistoryRail"), Color.white);
                if (enemy) rail.rectTransform.localScale = new Vector3(-1,1,1);
                Player(board, "avatar"+side, sign*309, 202, 83);
                var name = Label(board, "player"+side, sign*163, 218, 202, 32, 22,
                    enemy ? new Color32(255,83,76,255) : new Color32(68,148,255,255));
                name.alignment = enemy ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
                var mode = Label(board,"mode"+side,sign*163,187,202,28,19,Mist);
                mode.alignment = name.alignment;
                var badge = Fixed(board,"First"+side, sign*309, 254, 141, 38);
                bindings.Add(("firstBadge"+side,badge.gameObject));
                Paint(Fixed(badge,"Pointer",0,-19,22,13),Art("History/FirstArrow"),Color.white);
                Paint(Fixed(badge,"Bubble",0,0,141,40),Art("History/FirstBalloon"),Color.white,false,true);
                var ink = new Color32(33,108,207,255);
                Paint(Fixed(badge,"PickHand",-46,0,39,39),Art("icon_menu_pick"),ink);
                Label(badge,"first"+side,13,0,108,34,17,ink);
                for (int i=0; i<5; i++)
                {
                    string key=(enemy?"red":"blue")+i;
                    float width=NativeSlotWidths[i];
                    var rect=Fixed(board,key,sign*(409-width*.425f),107.5f-i*85,width,85);
                    rect.localScale=Vector3.one*.85f;
                    var card=NativeTeamCard(rect,i,enemy,history:true);
                    // The BP author uses proportional source coordinates. Freeze these at the native card size.
                    foreach(var child in rect.GetComponentsInChildren<RectTransform>(true))
                    {
                        if(child==rect || child.anchorMin==Vector2.zero && child.anchorMax==Vector2.one) continue;
                        var size=child.rect.size;
                        var position=child.localPosition;
                        child.anchorMin=child.anchorMax=new Vector2(.5f,.5f);
                        child.sizeDelta=size;
                        child.localPosition=position;
                    }
                    bindings.Add((key,card));
                }
            }
            Paint(Fixed(board,"Versus",0,210,83,83),Art("_battle_pvp_icon_vs"),Color.white).preserveAspect=true;
            Label(board,"matchNumber",0,168,236,27,20,new Color(1,1,1,.62f));
            Label(board,"resultTitle",0,123,272,38,24,Mist);
            Label(board,"outcome",0,51,276,40,30,Color.white);
            var result = Paint(Fixed(board,"Result",0,-14,109,106), Art("battle_pvp_icon_win"),Color.white);
            result.preserveAspect = true;
            bindings.Add(("resultIcon", result));
            var draw = Paint(Fixed(board,"Draw",0,-14,108,108),Art("battle_pvp_icon_draw"),Color.white);
            bindings.Add(("drawIcon",draw));
            Label(board,"summary",0,-72,280,29,21,Color.white);
            Label(board,"time",0,-100,300,29,21,Mist);
            var tray=Fixed(board,"Prebans",0,-204,382,52);
            bindings.Add(("prebans",tray.gameObject));
            Paint(Fixed(tray,"BanSymbol",-53,0,41,35),DraftSprite("cm_icon_st_banned"),Color.white);
            Label(tray,"banLabel",17,0,140,35,20,new Color32(255,185,185,255));
            var divider=Paint(Fixed(tray,"Divider",0,-49,50,4),Art("z_tile_bar"),new Color(1,1,1,.5f));
            divider.rectTransform.localRotation=Quaternion.Euler(0,0,90);
            bindings.Add(("divider",divider));
            for(int i=0;i<6;i++) Player(tray,"preban"+i,(i<3?-1:1)*(37+58*(i%3)),-49,56);
            var toggle=Fixed(layer,"Statistics",144,-242,110,75);
            var button=Button(toggle,normal,Color.white);
            PressSprites(button,normal,pressed);
            bindings.Add(("stats",button));
            Label(toggle,"statsLabel",0,0,100,60,26,Color.white);
            Bind(layer,bindings.ToArray());
            return layer.GetComponent<BindingMap>();
        }
    }
}
