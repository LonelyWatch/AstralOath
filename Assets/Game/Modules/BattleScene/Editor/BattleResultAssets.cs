using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Collections.Generic;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene.Editor
{
    public static class BattleResultAssets
    {
        private const string Module = "Assets/Game/Modules/BattleScene/";
        private const string Art = Module + "Res/Online/AstralOathBattleResult/";
        private const string Hud = Module + "Res/Textures/Hud/";
        private const string Common = "Assets/Game/Common/Res/Textures/";

        [MenuItem("Tools/战斗场景/生成竞技场结算界面")]
        public static void Generate()
        {
            var font = Load<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("BattleResult"), typeof(RectTransform), typeof(BindingMap), typeof(Canvas), typeof(GraphicRaycaster), typeof(AudioSource));
            try
            {
                var rect = (RectTransform)root.transform;
                Stretch(rect);
                root.GetComponent<AudioSource>().playOnAwake = false;
                var bindings = new Dictionary<string, Object>();
                var center = Vector2.one * .5f;
                var left = new Vector2(0, .5f);
                var rightBottom = new Vector2(1, 0);
                var shade = ImageAt(rect, "Shade", null, center, 0, 0, 0, 0);
                Stretch(shade.rectTransform);
                shade.color = new Color(0, 0, 0, .3f);
                shade.raycastTarget = true;
                var vignette = ImageAt(rect, "Vignette", Art + "_dim.png", center, 0, 0, 0, 0);
                Stretch(vignette.rectTransform);
                float emblemY=1080f*(520f/720f-.5f);
                var band = ImageAt(rect, "Emblem Band", null, center, 0, emblemY/1.5f, 0, 136);
                band.color = new Color(0, 0, 0, .32f);
                VerticalBand(band.rectTransform);
                bindings["emblem"] = Rect(rect, "Emblem", center, 0, emblemY/1.5f, 0, 0);

                // result_base/n_pvp/n_intimacy uses a single authored rail and four of its six positions.
                var rail = ImageAt(rect, "Friendship Rail", Art + "_gradient.png", left, -14.5f, 0, 301, 0);
                rail.color = Color.black;
                FullHeight(rail.rectTransform);
                FullHeight(ImageAt(rect, "Rail Border", Art + "_bar_6.png", left, 136, 0, 4, 0).rectTransform);
                for (int i = 0; i < 4; i++)
                {
                    var row = Rect(rect, "Hero " + i, left, 67, 150 - 108 * i, 100, 108);
                    bindings["hero" + i] = row.gameObject;
                    ImageAt(row, "Base", Hud + "_hero_s_bg_ally.png", center, 0, 0, 86.24f, 86.24f);
                    bindings["face" + i] = ImageAt(row, "Face", null, center, 0, 0, 80.2f, 80.2f);
                    ImageAt(row, "Frame", Hud + "_hero_s_frame_ally.png", center, .77f, -.77f, 91.2f, 91.2f);
                    ImageAt(row, "Heart", Art + "hero_love_icon_1.png", center, 0, 47, 48.6f, 48.6f);
                    bindings["friendship" + i] = Text(row, "Friendship", center, 0, 48.3f, 32, 35, 20);
                }
                Button(rect, "details", rightBottom, -273, 56, 152, 72, false);
                Button(rect, "confirm", rightBottom, -110, 56, 178, 72, true);

                var statistics = Rect(rect, "Statistics", center, 0, 0, 0, 0);
                Stretch(statistics);
                statistics.gameObject.AddComponent<Canvas>();
                statistics.gameObject.AddComponent<GraphicRaycaster>();
                bindings["statistics"] = statistics.gameObject;
                var shield = ImageAt(statistics, "Shield", null, center, 0, 0, 0, 0);
                Stretch(shield.rectTransform);
                shield.color = new Color(0, 0, 0, .865f);
                shield.raycastTarget = true;
                var outside = shield.gameObject.AddComponent<GameButton>();
                outside.targetGraphic = shield;
                outside.transition = Selectable.Transition.None;
                bindings["close"] = outside;
                var statisticsVignette = ImageAt(statistics,"Statistics Vignette",Art + "_dim.png",center,0,0,0,0);
                Stretch(statisticsVignette.rectTransform);
                var closeText = Text(statistics, "Close Label", center, 12, -333, 135, 32, 16);
                closeText.color = Color.gray;
                bindings["closeLabel"] = closeText;
                ImageAt(statistics, "Close Icon", "Assets/Game/Modules/Arena/Res/Textures/cm_icon_etcclose.png", center, -42, -333, 14, 14).color = Color.gray;
                var paper = ImageAt(statistics, "Panel", Art + "result_stat_panel_linear.png", center, 0, 10, 980, 622);
                paper.type = Image.Type.Sliced;
                paper.pixelsPerUnitMultiplier = 1f / 1.5f;
                paper.raycastTarget = true;
                var frame = paper.rectTransform;
                // result_stat/frame/_grow marks the transition between the graph and its portrait rail.
                var portraitShade = ImageAt(frame,"Portrait Rail Shade",Hud+"Readiness/_grow_s_white.png",
                    center,0,-214.3f,964.4f,177.4f);
                portraitShade.color = new Color32(8,14,23,118);
                var title = Text(frame, "Title", center, -344, 269, 198, 52, 26);
                global::AstralOath.Editor.SourceTextAuthor.Apply(title,50,.53f,1,Color.white,"StatTitleOutline");
                title.alignment = TextAlignmentOptions.MidlineLeft;
                bindings["title"] = title;
                for (int i = 0; i < 4; i++)
                {
                    ImageAt(frame, "Grid " + i, null, center, 0, -53 + i * 73, 904, 1).color = new Color(1, 1, 1, .008f);
                }
                var divider = ImageAt(frame, "Title Divider", Common + "FeatureNotice/_bar_23.png", center, 0, 240, 920, 12);
                divider.type = Image.Type.Sliced;
                divider.pixelsPerUnitMultiplier = 1f / 1.5f;
                for (int i = 0; i < 3; ++i)
                {
                    var tab = ImageAt(frame, "Tab " + i, null, center, 17 + i * 170, 267, 169, 54);
                    tab.color = Color.clear;
                    tab.raycastTarget = true;
                    var control = tab.gameObject.AddComponent<GameButton>();
                    control.transition = Selectable.Transition.None;
                    bindings["tab" + i] = control;
                    bindings["selected" + i] = ImageAt(tab.rectTransform, "Selected", "Assets/Game/Modules/Arena/Res/Textures/Draft/_tap_select_blue2.png",
                        center, 0, 0, 169, 54).gameObject;
                    bindings["tabLabel" + i] = Text(tab.rectTransform, "Label", center, 0, -2, 168, 50, 20);
                }
                var columnPrefab = ColumnPrefab();
                var clip = Rect(frame,"Statistics Clip",center,-5,-27.5f,948,529);
                clip.gameObject.AddComponent<RectMask2D>();
                for (int i = 0; i < 8; i++)
                {
                    var node = (GameObject)PrefabUtility.InstantiatePrefab(columnPrefab, clip);
                    node.name = global::AstralOath.Client.Core.NodeLabel.Format("Hero Statistics " + i);
                    ((RectTransform)node.transform).anchoredPosition = new Vector2(-384 + 110 * i, -206.5f) * 1.5f;
                    bindings["unit" + i] = node.GetComponent<BindingMap>();
                }
                statistics.gameObject.SetActive(false);
                SaveMap(root, bindings);
                UIViewRegistry.ValidatePrefab<BattleResult>(root);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, Module + "Res/Prefab/BattleResult.prefab");
                var config = new SerializedObject(Load<BattleOnlineTransitionAssets>(Module + "Configs/AstralOathOnlineTransition.asset"));
                config.FindProperty("resultPrefab").objectReferenceValue = prefab;
                var icons = new[] { "win_plus", "def_plus", "damage", "taken", "recovery", "weak", "strengthen", "rebirth" };
                var iconList = config.FindProperty("resultStatIcons");
                iconList.arraySize = icons.Length;
                for (int i = 0; i < icons.Length; i++) iconList.GetArrayElementAtIndex(i).objectReferenceValue = Load<Sprite>(Art + "battle_pvp_icon_" + icons[i] + ".png");
                var kills = config.FindProperty("resultKills");
                kills.arraySize = 6;
                for (int i = 0; i < 6; i++) kills.GetArrayElementAtIndex(i).objectReferenceValue = Load<Sprite>(Art + "_battle_pvp_" + (i + 1) + "kill.png");
                config.FindProperty("resultVictory").objectReferenceValue = Load<AudioClip>(Module + "Res/Sounds/PvpGate/ResultVictory.wav");
                config.FindProperty("resultDefeat").objectReferenceValue = Load<AudioClip>(Module + "Res/Sounds/PvpGate/ResultDefeat.wav");
                var emblem = config.FindProperty("resultEmblem");
                const string source = Art + "eff_pvp_outro_victory";
                emblem.FindPropertyRelative("skeleton").objectReferenceValue = Load<TextAsset>(source + ".spine.json");
                emblem.FindPropertyRelative("atlas").objectReferenceValue = Load<TextAsset>(source + ".atlas.txt");
                emblem.FindPropertyRelative("page").objectReferenceValue = Load<Texture2D>(source + ".png");
                config.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssetIfDirty(config.targetObject);

                GameObject ColumnPrefab()
                {
                    var column = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("BattleResultColumn"), typeof(RectTransform), typeof(BindingMap),typeof(CanvasGroup));
                    try
                    {
                        var columnMap = new Dictionary<string, Object>();
                        var body = (RectTransform)column.transform;
                        body.sizeDelta = new Vector2(110, 100) * 1.5f;
                        column.GetComponent<CanvasGroup>().blocksRaycasts = false;
                        ImageAt(body, "Base", Hud + "_hero_s_bg_ally.png", center, 0, 0, 94.08f, 94.08f);
                        columnMap["face"] = ImageAt(body, "Face", null, center, 0, 0, 94.08f, 94.08f);
                        columnMap["frame"] = ImageAt(body, "Frame", Hud + "cm_hero_circool1.png", center, 0, 0, 97.81f, 97.81f);
                        var percent = Text(body, "Percent", center, 0, 85, 83, 35, 22);
                        percent.fontStyle = FontStyles.Bold;
                        columnMap["percent"] = percent;
                        var hour = ImageAt(body, "Order", Art + "cm_icon_etctime3.png", center, -34, 85, 26, 33);
                        columnMap["turn"] = hour.gameObject;
                        var ordinal = Text(hour.rectTransform, "Ordinal", center, 0, 0, 22, 24, 16);
                        ordinal.color = Color.black;
                        columnMap["turnLabel"] = ordinal;
                        var mvp = ImageAt(body, "MVP", Common + "_btn_small_white.png", center, 0, -46, 41.16f, 24.01f);
                        // result_stat_item.csb authors an 84 x 49 scale-9 image at 0.49 scale.
                        mvp.type = Image.Type.Sliced;
                        mvp.pixelsPerUnitMultiplier = 1f / (.49f * 1.5f);
                        mvp.color = new Color32(208, 160, 99, 255);
                        columnMap["mvp"] = mvp.gameObject;
                        var mvpLabel = Text(mvp.rectTransform, "MVP Label", center, -1, 1, 40, 23, 16.08f);
                        mvpLabel.color = Color.black;
                        columnMap["mvpLabel"] = mvpLabel;
                        columnMap["kill"] = ImageAt(body, "Kills", null, center, 0, 52, 95, 28);
                        var overflow = Text(body, "Kills Overflow", center, 0, 52, 102, 26, 22);
                        overflow.color = new Color32(255, 182, 54, 255);
                        columnMap["killOverflow"] = overflow;
                        for (int i = 0; i < 3; ++i)
                        {
                            var track = Rect(body, "Metric " + i, center, 0, 106, 0, 0);
                            track.localRotation = Quaternion.Euler(0, 0, 90);
                            columnMap["track" + i] = track;
                            var bar = ImageAt(track, "Bar", Art + "_progress_bar2.png", center, 0, 0, 2, 7);
                            bar.rectTransform.pivot = new Vector2(0, .5f);
                            columnMap["bar" + i] = bar.rectTransform;
                            var icon = ImageAt(track, "Icon", null, center, 0, 0, 13.65f, 13.65f);
                            icon.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);
                            columnMap["icon" + i] = icon;
                            var amount = Text(track, "Amount", center, 0, 0, 120, 23, 17);
                            amount.alignment = TextAlignmentOptions.MidlineLeft;
                            amount.rectTransform.pivot = new Vector2(0, .5f);
                            columnMap["amount" + i] = amount;
                        }
                        SaveMap(column, columnMap);
                        return PrefabUtility.SaveAsPrefabAsset(column, Module + "Res/Prefab/BattleResultColumn.prefab");
                    }
                    finally { Object.DestroyImmediate(column); }
                }

                GameText Text(RectTransform parent, string name, Vector2 anchor, float x, float y, float w, float h, float size)
                {
                    var label = Rect(parent, name, anchor, x, y, w, h).gameObject.AddComponent<GameText>();
                    label.font = font;
                    label.fontSharedMaterial = font.material;
                    label.fontSize = size * 1.5f;
                    label.alignment = TextAlignmentOptions.Center;
                    label.richText = false;
                    label.enableWordWrapping = false;
                    label.raycastTarget = false;
                    return label;
                }
                void Button(RectTransform parent, string key, Vector2 anchor, float x, float y, float w, float h, bool green)
                {
                    string texture = Common + (green ? "_btn_green" : "_btn_gold");
                    var image = ImageAt(parent, key, texture + ".png", anchor, x, y, w, h);
                    image.type = Image.Type.Sliced;
                    image.pixelsPerUnitMultiplier = 1f / 1.5f;
                    image.raycastTarget = true;
                    var button = image.gameObject.AddComponent<GameButton>();
                    button.targetGraphic = image;
                    button.transition = Selectable.Transition.SpriteSwap;
                    button.spriteState = new SpriteState { pressedSprite = Load<Sprite>(texture + "_p.png") };
                    bindings[key] = button;
                    // result_base places its 0.41-scale button label five source pixels above center.
                    bindings[key + "Label"] = Text(image.rectTransform, "Label", center, 0, 5, w - 8, h, 22);
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void SaveMap(GameObject root, Dictionary<string, Object> bindings)
        {
            var data = new SerializedObject(root.GetComponent<BindingMap>());
            var entries = data.FindProperty("entries");
            entries.arraySize = bindings.Count;
            int index = 0;
            foreach (var binding in bindings)
            {
                var item = entries.GetArrayElementAtIndex(index++);
                item.FindPropertyRelative("key").stringValue = binding.Key;
                item.FindPropertyRelative("component").objectReferenceValue = binding.Value;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static RectTransform Rect(RectTransform parent, string name, Vector2 anchor, float x, float y, float w, float h)
        {
            var rect = (RectTransform)new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(name), typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.sizeDelta = new Vector2(w, h) * 1.5f;
            rect.anchoredPosition = new Vector2(x, y) * 1.5f;
            return rect;
        }

        private static Image ImageAt(RectTransform parent, string name, string path, Vector2 anchor, float x, float y, float w, float h)
        {
            var image = Rect(parent, name, anchor, x, y, w, h).gameObject.AddComponent<Image>();
            if (path != null) image.sprite = Load<Sprite>(path);
            image.raycastTarget = false;
            return image;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static void FullHeight(RectTransform rect)
        {
            rect.anchorMin = new Vector2(0, 0); rect.anchorMax = new Vector2(0, 1);
        }

        private static void VerticalBand(RectTransform rect)
        {
            float y = rect.anchorMin.y;
            rect.anchorMin = new Vector2(0, y); rect.anchorMax = new Vector2(1, y);
        }

        private static T Load<T>(string path) where T : Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new System.InvalidOperationException("Missing result asset " + path);
    }
}
