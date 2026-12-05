using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class DraftWatchAuthor
    {
        const string Page = "Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab";
        const string Shared = "Assets/Game/Common/Res/Prefab/HeaderBackButton.prefab";
        const string PageGuid = "afdeac38d9e4a274fad0ab58301149e1";
        const string SharedGuid = "5dd9086a88a2bdc4e84b9300976c7703";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        internal static void ConfigureNew(BindingMap map)
        {
            var data = new SerializedObject(map); var entries = data.FindProperty("entries");
            for (int i = 0; i < entries.arraySize; i++)
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == "watchExit") return;
            var layout = map.Require<RectTransform>("layout");
            var source = Load<GameObject>(Shared);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(source, layout);
            instance.name = NodeLabel.Format("WatchExit");
            var rect = (RectTransform)instance.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = Vector2.one * .5f;
            // watching.csb LEFT(18,-69.001) + btn_esc(23,726), bottom-left72x51.
            rect.sizeDelta = new Vector2(72, 51) * 1.5f;
            rect.anchoredPosition = new Vector2(77, 682.499f - 720) * 1.5f;
            var button = instance.GetComponent<BindingMap>().Require<GameButton>("button");
            var icon = (Image)button.targetGraphic; var background = instance.GetComponent<Image>();
            var overlay = Load<Material>("Assets/Game/Common/Res/Materials/SourceOverlay.mat");
            background.sprite = Load<Sprite>("Assets/Game/Common/Res/Textures/_btn_small_black.png");
            background.color = Color.white; background.type = Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = 2f / 3f; background.material = overlay; background.raycastTarget = true;
            icon.sprite = Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/cm_hud_top_btn_esc.png");
            icon.color = new Color32(255, 255, 255, 127); icon.material = overlay; icon.raycastTarget = false;
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = icon.rectTransform.pivot = Vector2.one * .5f;
            icon.rectTransform.sizeDelta = new Vector2(59, 66) * 1.5f;
            icon.rectTransform.anchoredPosition = new Vector2(38.16f - 36, 26 - 25.5f) * 1.5f;
            button.targetGraphic = background; button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState { pressedSprite = Load<Sprite>("Assets/Game/Common/Res/Textures/_btn_small_black_p.png") };
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.FeedbackSound = GameUiFeedback.Sound.Back;
            foreach (var value in new Object[] { rect, background, icon, icon.rectTransform, button })
                PrefabUtility.RecordPrefabInstancePropertyModifications(value);
            instance.SetActive(false); PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            var row = entries.GetArrayElementAtIndex(entries.arraySize++);
            row.FindPropertyRelative("key").stringValue = "watchExit";
            row.FindPropertyRelative("component").objectReferenceValue = button;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Generate()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_DRAFT_WATCH_GEN");
            string expected = Environment.GetEnvironmentVariable("ASTRAL_DRAFT_WATCH_BASE_SHA256");
            if (!Path.IsPathRooted(output ?? "") || Directory.Exists(output) || !Regex.IsMatch(expected ?? "", "^[0-9a-f]{64}$"))
                throw new InvalidDataException("Use a fresh absolute ASTRAL_DRAFT_WATCH_GEN and exact ASTRAL_DRAFT_WATCH_BASE_SHA256.");
            if (NameAssetDb.AssetPathToGUID(Page) != PageGuid || NameAssetDb.AssetPathToGUID(Shared) != SharedGuid)
                throw new InvalidDataException("Original draft/shared back identities changed.");
            var dependencies = NameAssetDb.GetDependencies(Page).Concat(NameAssetDb.GetDependencies(Shared))
                .Where(path => path.StartsWith("Assets/Game/", StringComparison.Ordinal) && path.EndsWith(".prefab", StringComparison.Ordinal))
                .Append(AssetNamePaths.Resolve(Page)).Distinct().ToArray();
            var baseline = dependencies.SelectMany(path => new[] { path, path + ".meta" }).ToDictionary(path => path, NameFiles.ReadAllBytes);
            string page = AssetNamePaths.Resolve(Page); byte[] before = baseline[page];
            if (Sha(before) != expected) throw new InvalidDataException("Sync the approved Main draft before adding watchExit; do not use an old mirror.");
            Directory.CreateDirectory(output); System.IO.File.WriteAllBytes(Path.Combine(output, "Before.prefab"), before);
            System.IO.File.WriteAllBytes(Path.Combine(output, "Before.meta"), baseline[page + ".meta"]);
            byte[] merged = null; GameObject root = null;
            try
            {
                root = NamePrefabs.LoadPrefabContents(Page);
                ConfigureNew(root.GetComponent<BindingMap>());
                if (!NamePrefabs.SaveAsPrefabAsset(root, Page)) throw new InvalidOperationException("Cannot save observer exit candidate.");
                byte[] candidate = NameFiles.ReadAllBytes(page);
                System.IO.File.WriteAllBytes(Path.Combine(output, "UnityCandidate.prefab"), candidate);
                merged = Merge(before, candidate, out var receipt);
                receipt["beforeSha256"] = Sha(before); receipt["afterSha256"] = Sha(merged);
                System.IO.File.WriteAllText(Path.Combine(output, "Applied.json"), receipt.ToString(), Utf8);
            }
            finally
            {
                try { if (root) NamePrefabs.UnloadPrefabContents(root); }
                finally { foreach (var pair in baseline) NameFiles.WriteAllBytes(pair.Key, pair.Value); }
            }
            if (merged == null) throw new InvalidOperationException("No exact observer exit merge was produced.");
            NameFiles.WriteAllBytes(page, merged);
            System.IO.File.WriteAllBytes(Path.Combine(output, "Candidate.prefab"), merged);
            NameAssetDb.ImportAsset(Page);
        }

        // Preserve every old byte except these two original serialized arrays.
        // Unity save-time caches and unrelated aliases cannot enter the product.
        internal static byte[] Merge(byte[] before, byte[] candidate, out JObject receipt)
        {
            string original = Utf8.GetString(before), proposed = Utf8.GetString(candidate);
            var old = Docs(original); var newer = Docs(proposed);
            string mapId = old.Single(pair => pair.Value.Contains("  - key: layout\n") || pair.Value.Contains("  - key: layout\r\n")) .Key;
            string map = old[mapId];
            if (!map.Contains("  - key: action") || !map.Contains("  - key: timer")) throw new InvalidDataException("Original draft root map changed.");
            string layout = Regex.Match(map, @"(?m)^  - key: layout\r?\n    component: \{fileID: (-?\d+)\}\r?$").Groups[1].Value;
            var entry = Regex.Match(newer[mapId], @"(?m)^  - key: watchExit\r?\n    component: \{fileID: (-?\d+)\}\r?\n");
            if (!entry.Success || map.Contains("key: watchExit")) throw new InvalidDataException("One new watchExit binding is required.");
            string buttonAlias = entry.Groups[1].Value;
            string instance = Regex.Match(newer[buttonAlias], @"(?m)^  m_PrefabInstance: \{fileID: (-?\d+)\}\r?$").Groups[1].Value;
            string instanceDoc = newer[instance];
            if (!instanceDoc.StartsWith("--- !u!1001 &", StringComparison.Ordinal) || !instanceDoc.Contains("guid: " + SharedGuid) ||
                !instanceDoc.Contains("m_TransformParent: {fileID: " + layout + "}")) throw new InvalidDataException("Exit must be one original shared back instance under the existing layout.");
            var additions = newer.Keys.Where(id => !old.ContainsKey(id)).ToArray();
            if (!additions.Contains(buttonAlias) || !additions.Contains(instance)) throw new InvalidDataException("Exit aliases were not added.");
            foreach (string id in additions)
                if (id != instance && (!newer[id].Contains(" stripped\n") && !newer[id].Contains(" stripped\r\n") ||
                    !newer[id].Contains("m_PrefabInstance: {fileID: " + instance + "}") || !newer[id].Contains("guid: " + SharedGuid)))
                    throw new InvalidDataException("Unexpected new document outside the one shared exit: " + id);
            string childrenPattern = @"(?m)^  m_Children:\r?\n(?:  - \{fileID: -?\d+\}\r?\n)*";
            var children = Regex.Match(old[layout], childrenPattern);
            var candidateChildren = Regex.Match(newer[layout], childrenPattern);
            if (!children.Success || !candidateChildren.Success) throw new InvalidDataException("Original layout child list is missing.");
            string[] prior = Regex.Matches(children.Value, @"fileID: (-?\d+)").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            string[] current = Regex.Matches(candidateChildren.Value, @"fileID: (-?\d+)").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            if (current.Length != prior.Length + 1 || !current.Take(prior.Length).SequenceEqual(prior) || !additions.Contains(current.Last()))
                throw new InvalidDataException("Original layout children/order changed.");
            string child = current.Last();
            if (!newer[child].StartsWith("--- !u!224 &", StringComparison.Ordinal) ||
                !newer[child].Contains("m_PrefabInstance: {fileID: " + instance + "}")) throw new InvalidDataException("New layout child is not the shared exit transform alias.");
            string nl = children.Value.EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            string mapAfter = map + entry.Value.Replace("\r\n", "\n").Replace("\n", nl);
            string layoutAfter = old[layout].Remove(children.Index, children.Length).Insert(children.Index,
                children.Value + "  - {fileID: " + child + "}" + nl);
            string result = original.Replace(map, mapAfter).Replace(old[layout], layoutAfter);
            foreach (string id in additions) result += newer[id];
            var final = Docs(result);
            foreach (var pair in old) if (pair.Key != mapId && pair.Key != layout && final[pair.Key] != pair.Value)
                throw new InvalidDataException("An original draft document changed: " + pair.Key);
            receipt = new JObject { ["sourceGuid"] = PageGuid, ["sharedGuid"] = SharedGuid,
                ["map"] = mapId, ["layout"] = layout, ["instance"] = instance, ["buttonAlias"] = buttonAlias,
                ["addedIds"] = new JArray(additions), ["oldDocuments"] = old.Count,
                ["oldChangedDocuments"] = new JArray(mapId, layout),
                ["discardedUnityCacheDocIds"] = new JArray(old.Where(p => newer.ContainsKey(p.Key) && newer[p.Key] != p.Value && p.Key != mapId && p.Key != layout).Select(p => p.Key)),
                ["scope"] = "One shared nested instance, append watchExit, append one original layout child. All other original bytes/order and meta retained." };
            return Utf8.GetBytes(result);
        }
        static Dictionary<string, string> Docs(string raw) => Regex.Matches(raw, @"(?ms)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?\n.*?(?=^---|\z)")
            .Cast<Match>().ToDictionary(m => m.Groups[1].Value, m => m.Value);
        static string Sha(byte[] bytes) { using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        static T Load<T>(string path) where T : Object => NameAssetDb.LoadAssetAtPath<T>(path) ? NameAssetDb.LoadAssetAtPath<T>(path) :
            throw new FileNotFoundException("Missing original watch control resource: " + path);
    }
}
