using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class GmControlAuthor
    {
        const string Gm = "Assets/Game/Modules/FoundationDemo/Res/Prefab/DevelopmentGmWindow.prefab";
        const string Folder = "Assets/Game/Common/Res/Prefab/";
        static readonly string[] Choices = { "forgeSlot", "forgeTier", "forgeGrade", "forgeSet", "forgeMain", "forgeSub0", "forgeSub1", "forgeSub2", "forgeSub3", "mailType", "mailSender", "mailCategory" };
        static readonly string[] Numbers = { "amount", "forgeEnhance", "forgeCount", "forgeRolls0", "forgeRolls1", "forgeRolls2", "forgeRolls3", "forgeValue0", "forgeValue1", "forgeValue2", "forgeValue3", "mailExpiry", "mailQuantity" };

        [MenuItem("Tools/游戏主页/更新 GM 通用选择控件")]
        public static void Generate()
        {
            var original = File.ReadAllBytes(Gm); var meta = File.ReadAllBytes(Gm + ".meta");
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Gm).GetComponent<BindingMap>();
            GenerateTemplates(source.Require<GameButton>("forgeSlot"));
            const string draft = Folder + "GmControlDraft.prefab";
            if (File.Exists(draft)) throw new InvalidOperationException("Reserved GM draft already exists.");
            try
            {
                File.WriteAllBytes(draft, original); AssetDatabase.ImportAsset(draft, ImportAssetOptions.ForceSynchronousImport);
                var root = PrefabUtility.LoadPrefabContents(draft);
                try { Configure(root.GetComponent<BindingMap>()); PrefabUtility.SaveAsPrefabAsset(root, draft); }
                finally { PrefabUtility.UnloadPrefabContents(root); }
                var merged = Merge(Encoding.UTF8.GetString(original), File.ReadAllText(draft));
                File.WriteAllText(Gm, merged, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(Gm, ImportAssetOptions.ForceSynchronousImport);
                if (!meta.SequenceEqual(File.ReadAllBytes(Gm + ".meta"))) throw new InvalidOperationException("GM GUID changed.");
            }
            catch { File.WriteAllBytes(Gm, original); throw; }
            finally { AssetDatabase.DeleteAsset(draft); }
        }

        public static void Configure(BindingMap map)
        {
            var serialized = new SerializedObject(map); var entries = serialized.FindProperty("entries");
            void Add(string key, Component host, string prefab)
            {
                string binding = key + "Control";
                for (int i = 0; i < entries.arraySize; i++)
                    if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == binding) return;
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Folder + prefab + ".prefab"), host.transform);
                instance.name = prefab;
                var entry = entries.GetArrayElementAtIndex(entries.arraySize++);
                entry.FindPropertyRelative("key").stringValue = binding;
                entry.FindPropertyRelative("component").objectReferenceValue = instance.GetComponent<BindingMap>();
            }
            foreach (string key in Choices) Add(key, map.Require<GameButton>(key), "OptionDropdown");
            foreach (string key in Numbers) Add(key, map.Require<TMP_InputField>(key), "NumberStepper");
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static GameObject Root(string name, Transform parent = null)
        {
            var root = new GameObject(name, typeof(RectTransform)); root.transform.SetParent(parent, false);
            Fill((RectTransform)root.transform); return root;
        }
        static void Fill(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
        static void Bind(GameObject root, params (string key, Object value)[] pairs)
        {
            var map = root.GetComponent<BindingMap>() ?? root.AddComponent<BindingMap>();
            var serialized = new SerializedObject(map); var entries = serialized.FindProperty("entries"); entries.arraySize = pairs.Length;
            for (int i = 0; i < pairs.Length; i++)
            {
                entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue = pairs[i].key;
                entries.GetArrayElementAtIndex(i).FindPropertyRelative("component").objectReferenceValue = pairs[i].value;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        static GameButton Copy(GameButton style, Transform parent, string name, string caption)
        {
            var button = Object.Instantiate(style, parent, false); button.name = name;
            foreach (Transform child in button.transform.Cast<Transform>().ToArray())
                if (child.name == "OptionDropdown" || child.name == "NumberStepper") Object.DestroyImmediate(child.gameObject);
            button.onClick = new Button.ButtonClickedEvent(); button.interactable = true;
            var label = button.GetComponentInChildren<GameText>(true); label.text = caption; label.fontSize = 24;
            label.enableAutoSizing = false; label.alignment = TextAlignmentOptions.Center;
            Fill((RectTransform)button.transform); Fill(label.rectTransform);
            return button;
        }
        static void GenerateTemplates(GameButton style)
        {
            var number = Root("NumberStepper");
            try
            {
                var minus = Copy(style, number.transform, "Decrease", "−");
                var plus = Copy(style, number.transform, "Increase", "+");
                foreach (var pair in new[] { (minus, 0f), (plus, 1f) })
                {
                    var r = (RectTransform)pair.Item1.transform;
                    r.anchorMin = new Vector2(pair.Item2, 0); r.anchorMax = new Vector2(pair.Item2, 1);
                    r.pivot = new Vector2(pair.Item2, .5f); r.anchoredPosition = Vector2.zero; r.sizeDelta = new Vector2(26, 0);
                }
                Bind(number, ("decrease", minus), ("increase", plus));
                PrefabUtility.SaveAsPrefabAsset(number, Folder + "NumberStepper.prefab");
            }
            finally { Object.DestroyImmediate(number); }
            var dropdown = Root("OptionDropdown");
            try
            {
                // A native UGUI chevron avoids depending on a font's symbol coverage.
                var arrow = Root("Arrow", dropdown.transform);
                var arrowRect = (RectTransform)arrow.transform;
                arrowRect.anchorMin = arrowRect.anchorMax = new Vector2(1, .5f);
                arrowRect.anchoredPosition = new Vector2(-15, 0); arrowRect.sizeDelta = new Vector2(14, 8);
                for (int index = 0; index < 2; index++)
                {
                    var arm = Root(index == 0 ? "Left" : "Right", arrow.transform);
                    var armRect = (RectTransform)arm.transform;
                    armRect.anchorMin = armRect.anchorMax = new Vector2(.5f, .5f);
                    armRect.anchoredPosition = new Vector2(index == 0 ? -3 : 3, 0); armRect.sizeDelta = new Vector2(9, 2);
                    armRect.localRotation = Quaternion.Euler(0, 0, index == 0 ? -45 : 45);
                    arm.AddComponent<Image>().raycastTarget = false;
                }
                var popup = Root("DropdownOverlay", dropdown.transform);
                var background = popup.AddComponent<Image>(); background.color = Color.clear;
                var dismiss = popup.AddComponent<GameButton>(); dismiss.targetGraphic = background; dismiss.KeepBrightnessOnPress = true;
                var list = Root("Options", popup.transform); list.AddComponent<Image>().color = new Color32(23, 31, 42, 255);
                var scroll = list.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.scrollSensitivity = 40;
                var viewport = Root("Viewport", list.transform); viewport.AddComponent<RectMask2D>();
                var content = Root("Content", viewport.transform);
                var r = (RectTransform)content.transform; r.anchorMin = new Vector2(0, 1); r.anchorMax = Vector2.one; r.pivot = new Vector2(.5f, 1);
                var layout = content.AddComponent<VerticalLayoutGroup>(); layout.childControlWidth = true; layout.childControlHeight = true;
                layout.childForceExpandWidth = true; layout.childForceExpandHeight = false; layout.padding = new RectOffset(4, 4, 4, 4);
                content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                var row = Copy(style, content.transform, "Option", ""); row.gameObject.AddComponent<LayoutElement>().preferredHeight = 52;
                row.gameObject.SetActive(false); scroll.viewport = (RectTransform)viewport.transform; scroll.content = r;
                Bind(popup, ("dismiss", dismiss), ("list", scroll), ("option", row));
                Bind(dropdown, ("popup", popup.GetComponent<BindingMap>())); popup.SetActive(false);
                PrefabUtility.SaveAsPrefabAsset(dropdown, Folder + "OptionDropdown.prefab");
            }
            finally { Object.DestroyImmediate(dropdown); }
        }

        // Preserve every existing document byte. Only child references, new map entries,
        // and the new nested instance documents are taken from Unity's serialization.
        static string Merge(string before, string candidate)
        {
            var pattern = new Regex(@"(?m)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?\n");
            Dictionary<string, string> Docs(string text)
            {
                var headers = pattern.Matches(text).Cast<Match>().ToArray();
                return headers.Select((h, i) => (id: h.Groups[1].Value, text: text.Substring(h.Index, (i + 1 < headers.Length ? headers[i + 1].Index : text.Length) - h.Index))).ToDictionary(x => x.id, x => x.text);
            }
            var old = Docs(before); var fresh = Docs(candidate); var output = new StringBuilder(before.Substring(0, pattern.Match(before).Index));
            var children = new Regex(@"(?m)^  m_Children:(?: \[\])?\r?\n(?:  - \{fileID: -?\d+\}\r?\n)*");
            var binding = new Regex(@"(?m)^  - key: (\w+Control)\r?\n    component: \{fileID: (-?\d+)\}\r?\n");
            foreach (var pair in old)
            {
                if (!fresh.TryGetValue(pair.Key, out var updated)) throw new InvalidOperationException("GM removed an original object.");
                string kept = pair.Value;
                var a = children.Match(kept); var b = children.Match(updated);
                if (a.Success && b.Success)
                {
                    var oldIds = Regex.Matches(a.Value, @"fileID: (-?\d+)").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
                    var newIds = Regex.Matches(b.Value, @"fileID: (-?\d+)").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
                    if (!oldIds.SequenceEqual(newIds.Where(id => old.ContainsKey(id)))) throw new InvalidOperationException("GM moved an original child.");
                    if (newIds.Except(oldIds).Any()) kept = kept.Substring(0, a.Index) + b.Value.Replace("\r\n", "\n").Replace("\n", before.Contains("\r\n") ? "\r\n" : "\n") + kept.Substring(a.Index + a.Length);
                }
                foreach (Match addition in binding.Matches(updated))
                    if (!kept.Contains("  - key: " + addition.Groups[1].Value + "\n") && !kept.Contains("  - key: " + addition.Groups[1].Value + "\r\n")) kept += addition.Value;
                output.Append(kept);
            }
            foreach (var pair in fresh) if (!old.ContainsKey(pair.Key)) output.Append(pair.Value);
            return output.ToString();
        }
    }
}
