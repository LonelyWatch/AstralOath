using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.BattleScene.Editor
{
    public static class MockResultAssets
    {
        const string Module = "Assets/Game/Modules/BattleScene/";
        const string Common = "Assets/Game/Common/Res/";
        const string Art = Module + "Res/Online/AstralOathBattleResult/";
        public static void Generate()
        {
            var font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            var overlay = Load<Material>(Common + "Materials/SourceOverlay.mat");
            global::AstralOath.Editor.NameDirs.CreateDirectory(Module + "Res/Materials");
            var root = new GameObject("MockResult", typeof(RectTransform), typeof(BindingMap), typeof(Canvas), typeof(GraphicRaycaster), typeof(AudioSource));
            try
            {
                var goldInk = Ink("WinnerGoldInk", new Color32(26, 26, 26, 255), 24);
                var nameInk = Ink("WinnerNameInk", Color.white, 50);
                Stretch((RectTransform)root.transform);
                root.GetComponent<AudioSource>().playOnAwake = false;
                var refs = new Dictionary<string, Object>();
                var shade = Picture((RectTransform)root.transform, "Shade", null, 640, 360, 1280, 720);
                Stretch(shade.rectTransform); shade.color = new Color32(0, 0, 0, 76); shade.raycastTarget = true; shade.material = overlay;
                var dim = Picture((RectTransform)root.transform, "Vignette", Art + "_dim.png", 640, 360, 1280, 720);
                Stretch(dim.rectTransform); dim.material = overlay;
                var layout = Rect((RectTransform)root.transform, "Layout", 640, 360, 1280, 720);
                refs["layout"] = layout;
                // The native emblem keeps root+1. The original winner gradient
                // and identity visuals render above it without a second input surface.
                var winnerLayer = Rect(layout, "WinnerLayer", 640, 360, 1280, 720);
                Stretch(winnerLayer);
                var winnerCanvas = winnerLayer.gameObject.AddComponent<Canvas>();
                winnerCanvas.overrideSorting = true;
                refs["winnerLayer"] = winnerCanvas;
                // result_base.csb n_pvplive_watch/n_common/bg_back: native central gradient.
                var backdrop = Picture(winnerLayer, "WinnerBackdrop", "Assets/Game/Modules/Arena/Res/Textures/_grow.png",
                    628, 190, 164 * 5.34f, 167 * 2.95f);
                backdrop.color = new Color32(255, 255, 255, 178); backdrop.material = overlay;
                refs["winnerBackdrop"] = backdrop;
                refs["emblem"] = Rect(layout, "Emblem", 640, 460, 0, 0);
                var gold = new Color32(171, 135, 89, 255);
                refs["winnerLabel"] = Text(winnerLayer, "WinnerLabel", 639, 309, 220, 30, 24 * .89f, gold);
                refs["winnerName"] = Text(winnerLayer, "WinnerName", 640, 117, 650, 52, 50 * .52f, Color.white);
                refs["realmName"] = Text(winnerLayer, "RealmName", 655, 80, 300, 26, 24 * .8f, gold);
                refs["realmIcon"] = Picture(winnerLayer, "RealmIcon", "Assets/Game/Modules/Arena/Res/Textures/icon_menu_global.png", 593, 80, 42, 42);
                var avatar = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(Common + "Prefab/PlayerAvatar.prefab"), winnerLayer);
                avatar.name = "WinnerAvatar";
                var avatarRect = (RectTransform)avatar.transform;
                Point(avatarRect, 607, 217, 126 * .7f * 1.28f, 126 * .7f * 1.28f);
                var avatarLayout = avatar.GetComponent<PlayerAvatarLayout>();
                avatarLayout.SetFrame(Vector2.one * 126, Vector2.zero);
                avatarLayout.SetFaceSizes(112 * .69f / (126 * .7f) * 126, 112 * .69f / (126 * .7f) * 126);
                UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(avatarLayout);
                UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(avatarRect);
                var avatarMap = avatar.GetComponent<BindingMap>();
                refs["avatarRoot"] = avatarRect; refs["avatarMap"] = avatarMap; refs["avatar"] = avatarMap.Require<Image>("portrait");
                var rank = Picture(winnerLayer, "Rank", null, 690, 201, 100, 90); rank.preserveAspect = true; rank.gameObject.SetActive(false); refs["rank"] = rank;
                var left = Picture(winnerLayer, "RuleLeft", Common + "Textures/_bar_1.png", 560.5f, 143, 159, 14);
                var right = Picture(winnerLayer, "RuleRight", Common + "Textures/_bar_1.png", 718.5f, 145, 159, 14);
                right.rectTransform.localRotation = Quaternion.Euler(0, 0, 180);
                left.color = right.color = new Color32(146, 109, 62, 255);
                var confirmImage = Picture(layout, "Confirm", Common + "Textures/_btn_green.png", 1169, 55, 178, 72);
                confirmImage.type = Image.Type.Sliced; confirmImage.pixelsPerUnitMultiplier = 1 / 1.5f; confirmImage.raycastTarget = true;
                var button = confirmImage.gameObject.AddComponent<GameButton>(); button.targetGraphic = confirmImage;
                button.transition = Selectable.Transition.SpriteSwap;
                button.spriteState = new SpriteState { pressedSprite = Load<Sprite>(Common + "Textures/_btn_green_p.png") };
                confirmImage.rectTransform.anchorMin = confirmImage.rectTransform.anchorMax = new Vector2(1, 0); confirmImage.rectTransform.anchoredPosition = new Vector2(-111, 55) * 1.5f; refs["confirm"] = button;
                refs["confirmLabel"] = Text(layout, "ConfirmLabel", 1169, 60, 170, 50, 22, Color.white);
                ((GameText)refs["confirmLabel"]).rectTransform.anchorMin = ((GameText)refs["confirmLabel"]).rectTransform.anchorMax = new Vector2(1, 0); ((GameText)refs["confirmLabel"]).rectTransform.anchoredPosition = new Vector2(-111, 60) * 1.5f; refs["drawTitle"] = Text(winnerLayer, "DrawTitle", 640, 500, 500, 100, 52, gold);
                ((GameText)refs["drawTitle"]).gameObject.SetActive(false);
                var data = new SerializedObject(root.GetComponent<BindingMap>());
                var entries = data.FindProperty("entries"); entries.arraySize = refs.Count; int index = 0;
                foreach (var pair in refs) { var row = entries.GetArrayElementAtIndex(index++); row.FindPropertyRelative("key").stringValue = pair.Key; row.FindPropertyRelative("component").objectReferenceValue = pair.Value; }
                data.ApplyModifiedPropertiesWithoutUndo();
                UIViewRegistry.ValidatePrefab<MockResult>(root);
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, Module + "Res/Prefab/MockResult.prefab");
                if (!prefab) throw new InvalidOperationException("Cannot save MockResult.");
                var config = new SerializedObject(Load<BattleOnlineTransitionAssets>(Module + "Configs/AstralOathOnlineTransition.asset"));
                config.FindProperty("mockResultPrefab").objectReferenceValue = prefab;
                config.ApplyModifiedPropertiesWithoutUndo();
                UnityEditor.AssetDatabase.SaveAssetIfDirty(config.targetObject);

                GameText Text(RectTransform parent, string name, float x, float y, float width, float height, float size, Color color)
                {
                    var text = Rect(parent, name, x, y, width, height).gameObject.AddComponent<GameText>();
                    text.font = font; text.fontSharedMaterial = name == "WinnerName" ? nameInk :
                        name == "WinnerLabel" || name == "RealmName" ? goldInk : font.material;
                    text.fontStyle = FontStyles.Normal;
                    text.fontSize = size * 1.5f; text.color = color; text.alignment = TextAlignmentOptions.Center;
                    text.richText = false; text.enableWordWrapping = false; text.raycastTarget = false; return text;
                }
                Material Ink(string name, Color color, float sourceFontSize)
                {
                    string path = Module + "Res/Materials/" + name + ".mat";
                    var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                    bool existing = material;
                    if (!material) material = new Material(font.material);
                    material.name = name;
                    material.EnableKeyword("OUTLINE_ON");
                    material.DisableKeyword("UNDERLAY_ON"); material.DisableKeyword("UNDERLAY_INNER");
                    material.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
                    material.SetColor(ShaderUtilities.ID_OutlineColor, color.linear);
                    // CSB: Regular daum.ttf, one source-pixel stroke before local scale.
                    // This SDF conversion remains a visual candidate until the actual frame comparison.
                    float gradient = Mathf.Max(.01f, material.GetFloat(ShaderUtilities.ID_GradientScale));
                    float ratio = Mathf.Max(.01f, material.GetFloat(ShaderUtilities.ID_ScaleRatio_A));
                    float outline = Mathf.Clamp01(font.faceInfo.pointSize / (sourceFontSize * gradient * ratio));
                    material.SetFloat(ShaderUtilities.ID_OutlineWidth, outline);
                    material.SetFloat(ShaderUtilities.ID_FaceDilate, outline);
                    if (!existing) AssetDatabase.CreateAsset(material, path);
                    else UnityEditor.EditorUtility.SetDirty(material);
                    UnityEditor.AssetDatabase.SaveAssetIfDirty(material);
                    return material;
                }
            }
            finally { Object.DestroyImmediate(root); }
        }
        static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path) ?
            AssetDatabase.LoadAssetAtPath<T>(path) : throw new InvalidOperationException("Missing winner asset: " + path);
        static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        static void Point(RectTransform rect, float x, float y, float width, float height)
        { rect.anchorMin = rect.anchorMax = Vector2.one * .5f; rect.pivot = Vector2.one * .5f; rect.sizeDelta = new Vector2(width, height) * 1.5f; rect.anchoredPosition = new Vector2(x - 640, y - 360) * 1.5f; }
        static RectTransform Rect(RectTransform parent, string name, float x, float y, float width, float height)
        { var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform; rect.SetParent(parent, false); Point(rect, x, y, width, height); return rect; }
        static Image Picture(RectTransform parent, string name, string path, float x, float y, float width, float height)
        { var image = Rect(parent, name, x, y, width, height).gameObject.AddComponent<Image>(); if (path != null) image.sprite = Load<Sprite>(path); image.raycastTarget = false; return image; }
    }
}
