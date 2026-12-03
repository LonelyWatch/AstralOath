using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AstralOath.Editor;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.BattleScene.Editor
{
    // GUID/YAML generation only: never opens a scene or loads an entire hero pack into the GPU.
    public static class BattleRosterBuild
    {
        private const string Module = "Assets/Game/Modules/BattleScene";
        private static string Guid(string path)
        {
            string value = AssetDatabase.AssetPathToGUID(path);
            return !string.IsNullOrEmpty(value) ? value : throw new InvalidOperationException("Missing roster source GUID: " + path);
        }
        private static string Ref(string path, long id = 4900000) => string.IsNullOrEmpty(path) ? "{fileID: 0}" : "{fileID: " + id + ", guid: " + Guid(path) + ", type: 3}";
        private static string Field(string block, string name) => Regex.Match(block, @"^  " + name + @":[^\r\n]*(?:\r?\n(?!  [A-Za-z_]\w*:|---)[^\r\n]*)*", RegexOptions.Multiline).Value;
        private static string Set(string block, string name, string content)
        {
            string old = Field(block, name), replacement = "  " + name + ": " + content;
            return old.Length == 0 ? block.TrimEnd('\r', '\n') + "\n" + replacement + "\n" : block.Replace(old, replacement + (old.EndsWith("\n", StringComparison.Ordinal) ? "\n" : ""));
        }
        private static string Sha(byte[] value)
        { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(value)).Replace("-", "").ToLowerInvariant(); }

        public static void Generate()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Roster generation requires a stopped Editor.");
            string scenePath = BattleSceneBuilder.ScenePath;
            string beforeSha = Sha(File.ReadAllBytes(scenePath));
            string before = File.ReadAllText(scenePath);
            // The complete asset plan is a pure function of immutable source inputs.
            // The scene is read below only to preserve/patch its own allowed serialized fields.
            var plan = BattleRosterPolicy.BuildPlan(File.ReadAllText, AssetDatabase.AssetPathToGUID,
                (folder, pattern) => global::AstralOath.Editor.NameDirs.GetFiles(folder, pattern));
            string hostScript = Guid(Module + "/Scripts/BattleHudPreview.cs");
            string actorScript = Guid(Module + "/Scripts/BattlePreviewActor.cs");
            string actorPrefab = Guid(Module + "/Res/Prefab/BattleActor.prefab");
            string actorTemplate = Regex.Split(File.ReadAllText(Module + "/Res/Prefab/BattleActor.prefab"), @"(?=^--- !u!)", RegexOptions.Multiline)
                .Single(block => block.Contains("guid: " + actorScript));
            string actorComponent = Regex.Match(actorTemplate, @"^--- !u!114 &(-?\d+)").Groups[1].Value;
            foreach (string field in new[] { "skeleton", "atlas", "page" })
                if (!Regex.IsMatch(Field(actorTemplate, field), @": \{fileID: 0\}\s*$")) throw new InvalidOperationException("The generic actor prefab must not contain a model source: " + field);
            string[] blocks = Regex.Split(before, @"(?=^--- !u!)", RegexOptions.Multiline);
            if (blocks.Count(block => block.Contains("guid: " + hostScript)) != 1)
                throw new InvalidOperationException("The battle scene must contain exactly one roster host.");
            foreach (var document in plan.OrderBy(row => row.Key, StringComparer.Ordinal))
            {
                global::AstralOath.Editor.NameDirs.CreateDirectory(Path.GetDirectoryName(document.Key));
                Write(document.Key, document.Value);
            }
            var indexRows = (JArray)JObject.Parse(plan[BattleRosterCollect.IndexPath])["heroes"];
            string after = before;
            var changes = new JArray();
            for (int i = 0; i < blocks.Length; i++)
            {
                string block = blocks[i], changed = block;
                if (block.Contains("guid: " + hostScript))
                {
                    foreach (string field in new[] { "heroModels", "battleGraphs", "skillAssets", "battleSprites" }) changed = Set(changed, field, "[]");
                    changed = Set(changed, "rosterIndex", Ref(BattleRosterCollect.IndexPath));
                    changes.Add(new JObject { ["component"] = "BattleHudPreview", ["fields"] = new JArray("heroModels", "battleGraphs", "skillAssets", "battleSprites", "rosterIndex") });
                }
                else if (block.Contains("guid: " + actorScript))
                {
                    foreach (string field in new[] { "skeleton", "atlas", "page" }) changed = Set(changed, field, "{fileID: 0}");
                    changed = Set(changed, "pageName", "");
                    changes.Add(new JObject { ["component"] = Regex.Match(block, @"^--- !u!\d+ &(-?\d+)").Groups[1].Value, ["fields"] = new JArray("skeleton", "atlas", "page", "pageName") });
                }
                else if (block.StartsWith("--- !u!1001 ", StringComparison.Ordinal) && block.Contains("m_SourcePrefab: {fileID: 100100000, guid: " + actorPrefab + ","))
                {
                    // Actual authored actors are nested prefab instances. Match the exact prefab
                    // component identity, preserving every unrelated override and transform byte.
                    string pattern = @"(^    - target: \{fileID: " + actorComponent + ", guid: " + actorPrefab + @", type: 3\}\r?\n      propertyPath: (skeleton|atlas|page|pageName)\r?\n)      value:[^\r\n]*\r?\n      objectReference: [^\r\n]*";
                    int overrides = 0;
                    changed = Regex.Replace(block, pattern, match =>
                    {
                        overrides++;
                        return match.Groups[1].Value + "      value:\n      objectReference: {fileID: 0}";
                    }, RegexOptions.Multiline);
                    if (overrides > 0) changes.Add(new JObject { ["component"] = Regex.Match(block, @"^--- !u!1001 &(-?\d+)").Groups[1].Value,
                        ["kind"] = "BattleActor prefab overrides", ["targetComponent"] = actorComponent, ["fields"] = new JArray("skeleton", "atlas", "page", "pageName"), ["overrideCount"] = overrides });
                }
                blocks[i] = changed;
            }
            after = string.Concat(blocks);
            if (after != before) Write(scenePath, after);
            BattleRosterCollect.Configure(YooAsset.Editor.AssetBundleCollectorSettingData.Setting.Packages.Single(row => row.PackageName == "Foundation"));
            EditorUtility.SetDirty(YooAsset.Editor.AssetBundleCollectorSettingData.Setting);
            AssetDatabase.SaveAssets();
            string proof = ".artifacts/arena-editor-crash/RosterGenerate.json";
            global::AstralOath.Editor.NameDirs.CreateDirectory(Path.GetDirectoryName(proof));
            File.WriteAllText(proof, new JObject { ["scene"] = scenePath, ["beforeSha256"] = beforeSha, ["afterSha256"] = Sha(File.ReadAllBytes(scenePath)), ["heroes"] = indexRows.Count, ["changedFields"] = changes, ["method"] = "YAML field replacement only; no scene open or heavy asset LoadAssetAtPath" }.ToString());
            Debug.Log("ASTRAL_BATTLE_ROSTER_READY heroes=" + indexRows.Count + " changedComponents=" + changes.Count);

        }

        private static void Write(string path, string value)
        {
            if (File.Exists(path) && File.ReadAllText(path) == value) return;
            File.WriteAllText(path, value);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        }
    }
}
