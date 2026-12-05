#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class HeaderFontAuthor
    {
        const string Hud = "Assets/Game/Modules/BattleScene/Res/Prefab/BattleHud.prefab";
        const string FontPath = "Assets/Game/Common/Res/Fonts/EpicSeven.asset";
        const string CommonGuid = "f88001289c690f945b4d49e8b3f4f9c6";
        const string DemoGuid = "aa02108d73c0dba47b0f664f7c337c19";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        [MenuItem("AstralOath/QA/Repair Header Font")]
        public static void Generate()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_HEADER_FONT_AUTHOR");
            DirectoryInfo workspace = null;
            for (var folder = new DirectoryInfo(Application.dataPath).Parent; folder != null; folder = folder.Parent)
                if (File.Exists(Path.Combine(folder.FullName, "AGENTS.md"))) workspace = folder;
            if (workspace == null || string.IsNullOrEmpty(output) || !Path.IsPathRooted(output) ||
                !Path.GetFullPath(output).StartsWith(Path.Combine(workspace.FullName, ".artifacts") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Header font output must be a fresh absolute workspace .artifacts directory.");
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()) throw new InvalidDataException("Header font output is not empty.");

            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (!font || !font.material || !font.sourceFontFile) throw new InvalidDataException("Common daum font source/material is missing.");
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(font, out string fontGuid, out long fontId) || fontGuid != CommonGuid || fontId != 11400000 ||
                !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(font.material, out string materialGuid, out long materialId) || materialGuid != CommonGuid)
                throw new InvalidDataException("Unexpected Common font/material persistent identity.");
            string fontFile = AssetDatabase.GetAssetPath(font.sourceFontFile);
            if (fontFile != "Assets/Game/Common/Res/Fonts/EpicSeven.ttf" ||
                Hash(File.ReadAllBytes(Physical(fontFile))) != "2643979e008564e3b59455f7548aa6f844c155b21b3aa42d00dcba1903c3c1ab")
                throw new InvalidDataException("The original daum typeface source changed.");

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Hud);
            if (!prefab || AssetDatabase.AssetPathToGUID(Hud) != "e41ed01c0c58b6c4cb4b23c909245381") throw new InvalidDataException("Unexpected HUD asset identity.");
            var texts = new[] { prefab.GetComponent<BindingMap>().Require<GameText>("wave"),
                prefab.GetComponentsInChildren<GameText>(true).Single(t => t.name == "Caption") };
            long[] expectedIds = { 413544366095748888, 8232832647384389524 };
            for (int i = 0; i < texts.Length; i++)
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(texts[i], out string guid, out long id) || guid != AssetDatabase.AssetPathToGUID(Hud) || id != expectedIds[i])
                    throw new InvalidDataException("The existing HUD text component identity changed.");

            string file = Physical(Hud), meta = file + ".meta";
            byte[] before = File.ReadAllBytes(file), beforeMeta = File.ReadAllBytes(meta);
            string raw = Utf8.GetString(before), candidate = raw;
            var commands = new JArray(); int oldCount = 0, currentCount = 0;
            string nextFont = "  m_fontAsset: {fileID: " + fontId + ", guid: " + fontGuid + ", type: 2}";
            string nextMaterial = "  m_sharedMaterial: {fileID: " + materialId + ", guid: " + materialGuid + ", type: 2}";
            foreach (long id in expectedIds)
            {
                string pattern = @"(?ms)^--- !u!114 &" + id + @"\r?\n.*?(?=^--- !u!|\z)";
                Match doc = Regex.Match(raw, pattern);
                if (!doc.Success) throw new InvalidDataException("Existing HUD text document is missing: " + id);
                string oldFont = Line(doc.Value, "m_fontAsset"), oldMaterial = Line(doc.Value, "m_sharedMaterial");
                if (oldFont == nextFont && oldMaterial == nextMaterial) { currentCount++; continue; }
                if (oldFont != "  m_fontAsset: {fileID: 11400000, guid: " + DemoGuid + ", type: 2}" ||
                    oldMaterial != "  m_sharedMaterial: {fileID: -6473002146201775773, guid: " + DemoGuid + ", type: 2}")
                    throw new InvalidDataException("Unknown or partially changed font/material pair: " + id);
                oldCount++;
                string changed = doc.Value.Replace(oldFont, nextFont).Replace(oldMaterial, nextMaterial);
                candidate = Regex.Replace(candidate, pattern, _ => changed, RegexOptions.None);
                commands.Add(new JObject { ["component"] = id, ["fontBefore"] = oldFont, ["fontAfter"] = nextFont,
                    ["materialBefore"] = oldMaterial, ["materialAfter"] = nextMaterial });
            }
            if (oldCount != 2 && currentCount != 2) throw new InvalidDataException("Refuse partial header font migration.");
            Directory.CreateDirectory(output);
            File.WriteAllBytes(Path.Combine(output, "BeforeHud.prefab"), before);
            File.WriteAllBytes(Path.Combine(output, "BeforeHud.prefab.meta"), beforeMeta);
            if (oldCount == 2)
            {
                byte[] after = Utf8.GetBytes(candidate);
                File.WriteAllBytes(Path.Combine(output, "CandidateHud.prefab"), after);
                try
                {
                    File.WriteAllBytes(file, after);
                    AssetDatabase.ImportAsset(Hud, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    if (!File.ReadAllBytes(file).SequenceEqual(after) || !File.ReadAllBytes(meta).SequenceEqual(beforeMeta))
                        throw new InvalidDataException("Unexpected import rewrite outside the exact four font-reference lines.");
                }
                catch
                {
                    File.WriteAllBytes(file, before);
                    if (!File.ReadAllBytes(meta).SequenceEqual(beforeMeta)) File.WriteAllBytes(meta, beforeMeta);
                    AssetDatabase.ImportAsset(Hud, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    throw;
                }
            }
            File.WriteAllText(Path.Combine(output, "Applied.json"), new JObject { ["status"] = oldCount == 2 ? "AppliedFourReferenceLines" : "AlreadyCorrectNoAssetWriteOrImport",
                ["asset"] = Hud, ["beforeSHA256"] = Hash(before), ["afterSHA256"] = Hash(File.ReadAllBytes(file)),
                ["metaSHA256"] = Hash(beforeMeta), ["fontGUID"] = fontGuid, ["materialFileID"] = materialId,
                ["commands"] = commands, ["noFullSave"] = true, ["noGlobalFontMaterialMutation"] = true }.ToString(), Utf8);
        }

        static string Line(string doc, string key)
        {
            var matches = Regex.Matches(doc, @"(?m)^  " + key + @": [^\r\n]*");
            if (matches.Count != 1) throw new InvalidDataException("Expected one saved " + key + " reference.");
            return matches[0].Value;
        }
        static string Physical(string asset) => Path.Combine(Application.dataPath, asset.Substring("Assets/".Length));
        static string Hash(byte[] bytes) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    }
}
#endif
