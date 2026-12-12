using System.IO;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;

namespace AstralOath.Client.BattleScene.Editor
{
    public static partial class BattleSceneBuilder
    {
        // Official STOVE images show the resource one row below and slightly left of the active HP strip.
        // This is a measured image calibration, not a claimed original Lua/CSB transform.
        private static void ConfigureActiveResource(BindingMap map)
        {
            var hp = map.Require<Image>("activeHpFill").rectTransform;
            var hpText = map.Require<GameText>("activeHp");
            var parent = hp.parent;
            var existing = parent.Find(NodeLabel.Path("ActiveResource"));
            RectTransform root;
            if (existing) root = (RectTransform)existing;
            else
            {
                root = new GameObject(NodeLabel.Format("ActiveResource"), typeof(RectTransform)).GetComponent<RectTransform>();
                root.SetParent(parent, false);
            }
            root.anchorMin = root.anchorMax = hp.anchorMin;
            root.pivot = Vector2.one * .5f;
            root.anchoredPosition3D = hp.anchoredPosition3D + new Vector3(-5f, -15f, 0) * PixelScale;
            root.sizeDelta = hp.sizeDelta; root.localScale = Vector3.one; root.localRotation = Quaternion.identity;

            T Graphic<T>(string label) where T : Graphic
            {
                var node = root.Find(NodeLabel.Path(label));
                T graphic;
                if (node)
                {
                    graphic = node.GetComponent<T>();
                    if (!graphic) throw new InvalidDataException("Unexpected active-resource graphic type.");
                }
                else
                {
                    var item = new GameObject(NodeLabel.Format(label), typeof(RectTransform)); item.transform.SetParent(root, false);
                    graphic = item.AddComponent<T>();
                }
                var rect = graphic.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
                rect.anchoredPosition3D = Vector3.zero; rect.sizeDelta = hp.sizeDelta;
                rect.localScale = Vector3.one; rect.localRotation = Quaternion.identity;
                graphic.color = Color.white; graphic.raycastTarget = false; graphic.gameObject.SetActive(true);
                return graphic;
            }
            // Reuse the existing HP track/frame geometry. No new frame PNG has been found or invented.
            var frame = Graphic<BattleActiveHealthBar>("ResourceFrame"); frame.fillAmount = 0;
            var fill = Graphic<BattleActiveResBar>("ResourceFill"); fill.fillAmount = 0; fill.sprite = null;
            var marks = Graphic<BattleActiveResBar>("ResourceMarks"); marks.DividerMode = true; marks.SectionCount = 1;
            marks.sprite = Asset<Sprite>(HudTextures + "game_hud_bar_split.png");
            if (!marks.sprite) throw new InvalidDataException("The original resource split sprite is required.");
            GameText count;
            var prior = root.Find(NodeLabel.Path("ResourceCount"));
            if (prior)
            {
                count = prior.GetComponent<GameText>();
                if (!count) throw new InvalidDataException("ResourceCount must remain a GameText.");
            }
            else
            {
                count = Object.Instantiate(hpText, root, false); count.name = NodeLabel.Format("ResourceCount");
            }
            var number = count.rectTransform;
            number.anchorMin = number.anchorMax = number.pivot = Vector2.one * .5f;
            number.anchoredPosition3D = hpText.rectTransform.anchoredPosition3D - hp.anchoredPosition3D;
            number.sizeDelta = hpText.rectTransform.sizeDelta; number.localScale = hpText.rectTransform.localScale;
            number.localRotation = hpText.rectTransform.localRotation;
            count.font = hpText.font; count.fontSharedMaterial = hpText.fontSharedMaterial; count.fontSize = hpText.fontSize;
            count.fontStyle = hpText.fontStyle; count.alignment = hpText.alignment; count.margin = hpText.margin;
            count.richText = false; count.raycastTarget = false; count.text = string.Empty;
            ActiveResBinding(map, "activeResource", root.gameObject);
            ActiveResBinding(map, "activeResourceFrame", frame);
            ActiveResBinding(map, "activeResourceFill", fill);
            ActiveResBinding(map, "activeResourceMarks", marks);
            ActiveResBinding(map, "activeResourceCount", count);
            root.gameObject.SetActive(false);
        }

        private static void ActiveResBinding(BindingMap map, string key, Object component)
        {
            var serialized = new SerializedObject(map); var entries = serialized.FindProperty("entries");
            SerializedProperty entry = null;
            for (int i = 0; i < entries.arraySize; i++)
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == key)
                { entry = entries.GetArrayElementAtIndex(i); break; }
            if (entry == null) { entries.arraySize++; entry = entries.GetArrayElementAtIndex(entries.arraySize - 1); }
            entry.FindPropertyRelative("key").stringValue = key;
            entry.FindPropertyRelative("component").objectReferenceValue = component;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // Narrow update: existing BattleHud prefab only. No scene save, roster rebuild or unrelated regeneration.
        public static void InstallActiveResource()
        {
            string path = Prefabs + "BattleHud.prefab";
            var prefab = PrefabUtility.LoadPrefabContents(path);
            try
            {
                ConfigureActiveResource(prefab.GetComponent<BindingMap>());
                if (!PrefabUtility.SaveAsPrefabAsset(prefab, path)) throw new IOException("Unable to save active-resource HUD.");
            }
            finally { PrefabUtility.UnloadPrefabContents(prefab); }
            AssetDatabase.SaveAssets();
        }
    }
}
