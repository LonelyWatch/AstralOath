using System.Collections.Generic;
using System.IO;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using Object = UnityEngine.Object;

namespace AstralOath.Client.BattleScene.Editor
{
    public static partial class BattleSceneBuilder
    {
        // Source map_title.csb and hud_auto.csb use the same 1280x720 design
        // domain as the existing HUD. Text uses the project's Chinese source font.
        private static void ConfigureDungeonIntro(BindingMap hud)
        {
            RectTransform Node(Transform parent, string name)
            {
                var old = parent.Find(NodeLabel.Path(name));
                if (old && !(old is RectTransform)) throw new InvalidDataException("Dungeon entry nodes must be RectTransforms.");
                if (old) return (RectTransform)old;
                var value = new GameObject(NodeLabel.Format(name), typeof(RectTransform));
                value.layer = parent.gameObject.layer;
                value.transform.SetParent(parent, false);
                return (RectTransform)value.transform;
            }
            void Stretch(RectTransform value)
            {
                value.anchorMin = Vector2.zero; value.anchorMax = Vector2.one;
                value.pivot = Vector2.one * .5f; value.offsetMin = value.offsetMax = Vector2.zero;
                value.localScale = Vector3.one;
            }
            void Fixed(RectTransform value, Vector2 point, Vector2 size, Vector2? anchor = null)
            {
                value.anchorMin = value.anchorMax = anchor ?? Vector2.one * .5f;
                value.pivot = Vector2.one * .5f; value.sizeDelta = size * PixelScale;
                value.anchoredPosition3D = new Vector3(point.x * PixelScale, point.y * PixelScale, 0);
                value.localScale = Vector3.one; value.localRotation = Quaternion.identity;
            }
            Image Sprite(Transform parent, string name, UnityEngine.Sprite sprite, Vector2 point, Vector2 size)
            {
                var rect = Node(parent, name); Fixed(rect, point, size);
                var image = rect.GetComponent<Image>();
                if(!image)image=rect.gameObject.AddComponent<Image>();
                image.sprite = sprite; image.color = Color.white; image.type = Image.Type.Simple;
                image.raycastTarget = false; return image;
            }
            CanvasGroup Group(RectTransform rect)
            {
                var group = rect.GetComponent<CanvasGroup>();
                if(!group)group=rect.gameObject.AddComponent<CanvasGroup>();
                group.alpha = 0; group.interactable = group.blocksRaycasts = false;
                return group;
            }
            var root = Node(hud.transform, "DungeonIntro"); Stretch(root);
            var map = root.GetComponent<BindingMap>();
            if(!map)map=root.gameObject.AddComponent<BindingMap>();
            var bindings = new Dictionary<string, Object>();
            var title = Node(root, "EntryTitle"); Stretch(title);
            bindings.Add("title", Group(title));
            var sourceFont = Asset<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            var outline = Asset<Material>("Assets/Game/Common/Res/Fonts/DungeonTabOutline.mat");
            GameText Title(string name, Vector2 point, Vector2 size, float scale, Color color)
            {
                var rect = Node(title, name); Fixed(rect, point, size); rect.localScale = Vector3.one * scale;
                var text = rect.GetComponent<GameText>();
                if(!text)text=rect.gameObject.AddComponent<GameText>();
                text.text = ""; text.font = sourceFont; text.fontSharedMaterial = outline;
                text.fontSize = 50 * PixelScale; text.fontStyle = FontStyles.Normal;
                text.alignment = TextAlignmentOptions.Center; text.color = color;
                text.enableWordWrapping = false; text.overflowMode = TextOverflowModes.Overflow;
                text.raycastTarget = false; text.richText = false;
                return text;
            }
            bindings.Add("field", Title("FieldTitle", new Vector2(-5, 91), new Vector2(236, 52), .59f, new Color32(197, 153, 95, 255)));
            bindings.Add("stage", Title("StageTitle", new Vector2(-1, 14), new Vector2(199, 52), .88f, Color.white));
            var rule = Asset<UnityEngine.Sprite>("Assets/Game/Common/Res/Textures/Popup/Bar1.png");
            foreach (var side in new[] { (name: "TitleRuleLeft", y: 56f, rotate: false), (name: "TitleRuleRight", y: 57f, rotate: true) })
            {
                var image = Sprite(title, side.name, rule, new Vector2(0, side.y), new Vector2(265, 14));
                image.type = Image.Type.Sliced; image.pixelsPerUnitMultiplier = 1f / PixelScale;
                image.color = new Color32(146, 109, 62, 204);
                image.rectTransform.pivot = new Vector2(1, .5f);
                image.rectTransform.localRotation = Quaternion.Euler(0, 0, side.rotate ? 180 : 0);
            }
            // map_title's upper cm_bar620 is hidden in the original authoring;
            // do not introduce an extra visible rule from an unused source node.
            var auto = Node(root, "AutoSkills"); Fixed(auto, Vector2.zero, Vector2.zero, new Vector2(1, 0));
            bindings.Add("auto", Group(auto));
            var on = Asset<UnityEngine.Sprite>(HudTextures + "game_hud_skillauto_on.png");
            var faceBase = Asset<UnityEngine.Sprite>(HudTextures + "_hero_s_bg_ally.png");
            var faceFrame = Asset<UnityEngine.Sprite>(HudTextures + "_hero_s_frame_ally.png");
            float[] positions = { -277, -199, -121, -42 };
            for (int i = 0; i < 4; i++)
            {
                var item = Node(auto, "AutoHero" + i); Fixed(item, new Vector2(positions[i], 57), new Vector2(75, 110));
                var background = Sprite(item, "State", on, Vector2.zero, new Vector2(79, 111));
                background.raycastTarget = true;
                var button = item.GetComponent<GameButton>();
                if(!button)button=item.gameObject.AddComponent<GameButton>();
                button.targetGraphic = background; button.transition = Selectable.Transition.None; button.interactable = false;
                var face = Node(item, "Face"); Fixed(face, new Vector2(1, 12), Vector2.zero); face.localScale = Vector3.one * .6f;
                Sprite(face, "Base", faceBase, Vector2.zero, new Vector2(112, 112));
                var portrait = Sprite(face, "Portrait", null, Vector2.zero, new Vector2(112, 112)); portrait.enabled = false;
                Sprite(face, "Frame", faceFrame, Vector2.zero, new Vector2(126, 126));
                bindings.Add("autoButton" + i, button); bindings.Add("autoFace" + i, portrait); bindings.Add("autoState" + i, background);
            }
            WriteBindings(map, bindings);
            // Append/update exactly one HUD binding. Existing battle bindings retain order and references.
            var serialized = new SerializedObject(hud); var entries = serialized.FindProperty("entries");
            SerializedProperty target = null;
            for (int i = 0; i < entries.arraySize; i++)
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == "dungeonIntro") target = entries.GetArrayElementAtIndex(i);
            if (target == null) { int at = entries.arraySize++; target = entries.GetArrayElementAtIndex(at); }
            target.FindPropertyRelative("key").stringValue = "dungeonIntro";
            target.FindPropertyRelative("component").objectReferenceValue = map;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WriteBindings(BindingMap map, Dictionary<string, Object> bindings)
        {
            var serialized = new SerializedObject(map); var entries = serialized.FindProperty("entries"); entries.arraySize = bindings.Count;
            int at = 0;
            foreach (var pair in bindings)
            {
                var entry = entries.GetArrayElementAtIndex(at++); entry.FindPropertyRelative("key").stringValue = pair.Key;
                entry.FindPropertyRelative("component").objectReferenceValue = pair.Value;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem("Tools/战斗场景/补齐副本入场控件")]
        public static void InstallDungeonIntro()
        {
            global::AstralOath.Editor.DungeonWaveAuthor.InstallEntryArt();
            string path = Prefabs + "BattleHud.prefab";
            var prefab = PrefabUtility.LoadPrefabContents(path);
            try
            {
                ConfigureDungeonIntro(prefab.GetComponent<BindingMap>());
                if (!PrefabUtility.SaveAsPrefabAsset(prefab, path)) throw new IOException("Unable to save " + path);
            }
            finally { PrefabUtility.UnloadPrefabContents(prefab); }
            AssetDatabase.SaveAssets(); Debug.Log("ASTRAL_DUNGEON_INTRO_READY");
        }
    }
}
