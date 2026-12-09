using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using AssetDatabase = AstralOath.Editor.NameAssetDb;
using PrefabUtility = AstralOath.Editor.NamePrefabs;

namespace AstralOath.Editor
{
    public static class GrowthNumberAuthor
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";

        [MenuItem("Tools/游戏主页/同步养成数字样式")]
        public static void Generate()
        {
            string path = AssetNamePaths.ResolveAsset(Page);
            string before = File.ReadAllText(path);
            string generated;
            var root = PrefabUtility.LoadPrefabContents(Page);
            try
            {
                Configure(root.GetComponent<BindingMap>().Require<BindingMap>("growth"));
                PrefabUtility.SaveAsPrefabAsset(root, Page);
                generated = File.ReadAllText(path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            // Loading a prefab also invokes its existing layout behaviours.
            // Project only the authored number fields and new node documents,
            // retaining every old rectangle and all unrelated serialized bytes.
            string projected;
            try { projected = ProjectFields(before, generated); }
            catch
            {
                File.WriteAllText(path, before, new UTF8Encoding(false));
                AssetDatabase.ImportAsset(Page, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                throw;
            }
            File.WriteAllText(path, projected, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(Page, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }

        static Dictionary<string, string> Documents(string raw)
        {
            var result = new Dictionary<string, string>();
            var headers = Regex.Matches(raw, @"(?m)^--- !u!\d+ &(-?\d+).*\r?\n");
            for (int i = 0; i < headers.Count; i++)
            {
                int end = i + 1 < headers.Count ? headers[i + 1].Index : raw.Length;
                result.Add(headers[i].Groups[1].Value, raw.Substring(headers[i].Index, end - headers[i].Index));
            }
            return result;
        }

        static string ProjectFields(string before, string generated)
        {
            var old = Documents(before);
            var next = Documents(generated);
            string map = null;
            foreach (string doc in old.Values)
                if (doc.Contains("key: resultRank\n") && doc.Contains("key: capAfter\n") ||
                    doc.Contains("key: resultRank\r\n") && doc.Contains("key: capAfter\r\n")) map = doc;
            if (map == null) throw new InvalidDataException("The original growth bindings are missing.");
            string Bound(string key)
            {
                var match = Regex.Match(map, @"key: " + Regex.Escape(key) + @"\r?\n\s+component: \{fileID: (-?\d+)\}");
                if (!match.Success) throw new InvalidDataException("Missing growth field " + key);
                return match.Groups[1].Value;
            }
            var edits = new Dictionary<string, string>();
            void Field(string id, string name)
            {
                string pattern = @"(?ms)^  " + Regex.Escape(name) + @":.*?(?=^  [A-Za-z_][A-Za-z0-9_]*:|\z)";
                var source = Regex.Match(old[id], pattern);
                var value = Regex.Match(next[id], pattern);
                if (!source.Success || !value.Success) throw new InvalidDataException("Missing serialized number field " + name);
                string doc = edits.TryGetValue(id, out var prior) ? prior : old[id];
                edits[id] = Regex.Replace(doc, pattern, _ => value.Value, RegexOptions.None);
            }
            foreach (string key in new[] { "level", "levelAfter", "cap", "capAfter", "resultRankGain" })
                foreach (string field in new[] { "m_fontAsset", "m_sharedMaterial", "m_fontStyle", "m_fontSize", "m_fontSizeBase",
                    "m_fontColor32", "m_fontColor", "m_isRichText", "m_enableAutoSizing", "m_enableWordWrapping", "m_overflowMode", "m_characterSpacing", "m_margin", "m_text" })
                    Field(Bound(key), field);
            foreach (string field in new[] { "m_fontAsset", "m_sharedMaterial" }) Field(Bound("resultLevelBefore"), field);
            for (int i = 1; i <= 9; i++)
                foreach (string key in new[] { "statBefore", "statAfter" }) Field(Bound(key + i), "m_sharedMaterial");
            for (int i = 0; i < 4; i++)
                foreach (string field in new[] { "m_enableAutoSizing", "m_fontSizeMin", "m_fontSizeMax" })
                    Field(Bound("resultAfter" + i), field);
            string RectOf(string gameObject)
            {
                var match = Regex.Match(old[gameObject], @"component: \{fileID: (-?\d+)\}");
                if (!match.Success) throw new InvalidDataException("Missing original transform.");
                return match.Groups[1].Value;
            }
            foreach (string key in new[] { "level", "levelAfter" })
            {
                var match = Regex.Match(old[Bound(key)], @"m_GameObject: \{fileID: (-?\d+)\}");
                if (!match.Success) throw new InvalidDataException("Missing original number owner.");
                Field(RectOf(match.Groups[1].Value), "m_Children");
            }
            Field(RectOf(Bound("training")), "m_Children");
            var output = new StringBuilder(before.Length + 20000);
            output.Append(before.Substring(0, before.IndexOf("--- !u!", System.StringComparison.Ordinal)));
            foreach (Match header in Regex.Matches(before, @"(?m)^--- !u!\d+ &(-?\d+).*\r?\n"))
            {
                string id = header.Groups[1].Value;
                output.Append(edits.TryGetValue(id, out var edit) ? edit : old[id]);
            }
            foreach (Match header in Regex.Matches(generated, @"(?m)^--- !u!\d+ &(-?\d+).*\r?\n"))
                if (!old.ContainsKey(header.Groups[1].Value)) output.Append(next[header.Groups[1].Value]);
            return output.ToString();
        }

        internal static void Configure(BindingMap growth)
        {
            var digits = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/HeroLevelDigits.asset");
            var whiteDigits = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/WhiteDigits.asset");
            var stroke = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Modules/Home/Res/Materials/GrowthResultBody.mat");
            var prefix = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Draft/TeamBadges/hero_lv.png");
            if (!digits || !whiteDigits || !stroke || !prefix) throw new System.IO.InvalidDataException("Existing growth number resources are required.");
            foreach (string key in new[] { "level", "levelAfter", "cap", "capAfter", "resultRankGain" })
            {
                var label = growth.Require<GameText>(key);
                label.font = digits;
                label.fontSharedMaterial = digits.material;
                label.fontStyle = FontStyles.Normal;
                label.fontSize = 36;
                label.color = Color.white;
                label.richText = false;
                label.enableAutoSizing = false;
                label.enableWordWrapping = false;
                label.overflowMode = TextOverflowModes.Overflow;
                label.characterSpacing = 0;
                if (key != "level" && key != "levelAfter") continue;
                label.text = (label.text ?? "").Replace("Lv.", "");
                const float width = 43 * 1.2f;
                label.margin = new Vector4(width, 0, 0, 0);
                var tag = label.transform.Find("LevelPrefix");
                var image = tag ? tag.GetComponent<Image>() : new GameObject("LevelPrefix", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                image.transform.SetParent(label.transform, false);
                image.sprite = prefix;
                image.color = Color.white;
                image.raycastTarget = false;
                image.preserveAspect = true;
                image.enabled = !string.IsNullOrEmpty(label.text);
                var rect = image.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
                rect.pivot = new Vector2(0, .5f);
                rect.sizeDelta = new Vector2(width, 36);
                rect.anchoredPosition = Vector2.zero;
            }
            // unit_level_up.csb: ordinary attribute values use RGB26, 1px
            // outline. Keep the result's new orange values unoutlined.
            for (int i = 1; i <= 9; i++)
                foreach (string key in new[] { "statBefore", "statAfter" })
                    growth.Require<GameText>(key + i).fontSharedMaterial = stroke;
            var previous = growth.Require<GameText>("resultLevelBefore");
            previous.font = whiteDigits;
            previous.fontSharedMaterial = whiteDigits.material;
            for (int i = 0; i < 4; i++)
            {
                var value = growth.Require<GameText>("resultAfter" + i);
                value.fontSizeMin = 20;
                value.fontSizeMax = 29;
                value.enableAutoSizing = true;
            }
            // unit_level_up/CENTER/grow: the original translucent black
            // gradient sits after the portrait and before slots and text.
            var training = growth.Require<GameObject>("training").transform;
            var shade = training.Find("TrainingShade");
            var backing = shade ? shade.GetComponent<Image>() : new GameObject("TrainingShade", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            backing.transform.SetParent(training, false);
            backing.transform.SetAsFirstSibling();
            backing.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/Hud/Grow.png");
            backing.material = AssetDatabase.LoadAssetAtPath<Material>(SourceOverlay.MaterialPath);
            backing.color = new Color(1, 1, 1, 178f / 255f);
            backing.raycastTarget = false;
            var bounds = backing.rectTransform;
            bounds.anchorMin = bounds.anchorMax = new Vector2(.5f, 0);
            bounds.pivot = Vector2.one * .5f;
            bounds.sizeDelta = new Vector2(164 * 3.94f, 167 * 3.42f) * 1.5f;
            bounds.anchoredPosition = new Vector2(-3, 175) * 1.5f;
        }
    }
}
