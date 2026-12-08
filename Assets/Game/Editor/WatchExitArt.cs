#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.BattleScene;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class WatchExitArt
    {
        const string Transition = "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset";
        const string NormalGuid = "e261ac9a82525e444981fbcf22fe8d97";
        const string PressedGuid = "0fd343ec70bac5e4180bad14b991b18f";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        [MenuItem("AstralOath/QA/Bind Observer Exit Art")]
        public static void Generate()
        {
            var normal = ReadSprite("Assets/Game/Common/Res/Textures/Hud/CmHudTopBtnEsc.png", NormalGuid,
                "fdfca32166e75a427776140ee17a3f022ff5c27017a1730a896f8d0562473c45");
            var pressed = ReadSprite("Assets/Game/Modules/BattleScene/Res/Textures/Hud/General/CmHudTopBtnEscP.png", PressedGuid,
                "22fb0059c2c7b2a64488049544341282866d87260f11334e78e32472900e49c5");
            var asset = NameAssetDb.LoadAssetAtPath<BattleOnlineTransitionAssets>(Transition);
            if (!asset) throw new InvalidDataException("The existing online transition is missing.");
            string path = AssetDatabase.GetAssetPath(asset), meta = path + ".meta";
            byte[] before = File.ReadAllBytes(path), beforeMeta = File.ReadAllBytes(meta);
            string raw = Utf8.GetString(before);
            var fields = Regex.Matches(raw, @"(?m)^  hudSprites:\r?\n(?:  - \{fileID: 21300000, guid: [0-9a-f]{32}, type: 3\}\r?\n)+");
            if (fields.Count != 1) throw new InvalidDataException("Unknown or ambiguous HUD sprite array.");
            string newline = raw.Contains("\r\n") ? "\r\n" : "\n";
            string additions = Entry(NormalGuid, newline) + Entry(PressedGuid, newline);
            bool hasNormal = fields[0].Value.Contains(Entry(NormalGuid, newline));
            bool hasPressed = fields[0].Value.Contains(Entry(PressedGuid, newline));
            if (hasNormal != hasPressed || Regex.Matches(raw, NormalGuid).Count != (hasNormal ? 1 : 0) ||
                Regex.Matches(raw, PressedGuid).Count != (hasPressed ? 1 : 0))
                throw new InvalidDataException("Partial or duplicate observer sprite references require review.");
            if (hasNormal && !fields[0].Value.EndsWith(additions, StringComparison.Ordinal))
                throw new InvalidDataException("The observer sprite pair is not the reviewed final array pair.");
            string candidate = hasNormal ? raw : raw.Insert(fields[0].Index + fields[0].Length, additions);
            byte[] after = Utf8.GetBytes(candidate);
            if (!hasNormal && !Utf8.GetBytes(candidate.Remove(fields[0].Index + fields[0].Length, additions.Length)).SequenceEqual(before))
                throw new InvalidDataException("Observer references changed unrelated bytes.");
            string output = Environment.GetEnvironmentVariable("ASTRAL_WATCH_EXIT_AUTHOR");
            DirectoryInfo workspace = null;
            for (var folder = new DirectoryInfo(Application.dataPath).Parent; folder != null; folder = folder.Parent)
                if (File.Exists(Path.Combine(folder.FullName, "AGENTS.md"))) workspace = folder;
            if (workspace == null || string.IsNullOrEmpty(output) || !Path.IsPathRooted(output) ||
                !Path.GetFullPath(output).StartsWith(Path.Combine(workspace.FullName, ".artifacts") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new InvalidDataException("A fresh absolute workspace .artifacts output is required.");
            Directory.CreateDirectory(output);
            File.WriteAllBytes(Path.Combine(output, "BeforeTransition.asset"), before);
            File.WriteAllBytes(Path.Combine(output, "BeforeTransition.asset.meta"), beforeMeta);
            File.WriteAllBytes(Path.Combine(output, "CandidateTransition.asset"), after);
            var original = new SerializedObject(asset).FindProperty("hudSprites");
            var oldSprites = Enumerable.Range(0, original.arraySize)
                .Select(i => original.GetArrayElementAtIndex(i).objectReferenceValue).ToArray();
            try
            {
                if (!hasNormal)
                {
                    File.WriteAllBytes(path, after);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                }
                if (!File.ReadAllBytes(path).SequenceEqual(after) || !File.ReadAllBytes(meta).SequenceEqual(beforeMeta))
                    throw new InvalidDataException("Import changed unrelated transition or meta bytes.");
                var saved = new SerializedObject(AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>(path));
                saved.Update();
                var sprites = saved.FindProperty("hudSprites");
                int oldCount = hasNormal ? oldSprites.Length - 2 : oldSprites.Length;
                if (sprites == null || sprites.arraySize != oldCount + 2 ||
                    sprites.GetArrayElementAtIndex(oldCount).objectReferenceValue != normal ||
                    sprites.GetArrayElementAtIndex(oldCount + 1).objectReferenceValue != pressed ||
                    Enumerable.Range(0, oldCount).Any(i => sprites.GetArrayElementAtIndex(i).objectReferenceValue != oldSprites[i]))
                    throw new InvalidDataException("Imported observer art or existing HUD sprite identity changed.");
            }
            catch
            {
                if (!hasNormal)
                {
                    File.WriteAllBytes(path, before); File.WriteAllBytes(meta, beforeMeta);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                }
                throw;
            }
            File.WriteAllText(Path.Combine(output, "Applied.json"), new JObject {
                ["status"] = hasNormal ? "AlreadyCorrectNoAssetWriteOrImport" : "TwoExistingHudSpriteReferencesOnly",
                ["asset"] = path, ["beforeSHA256"] = Hash(before), ["afterSHA256"] = Hash(after),
                ["metaSHA256"] = Hash(beforeMeta), ["normalGUID"] = NormalGuid, ["pressedGUID"] = PressedGuid,
                ["actualReferencesVerified"] = true, ["noFullSave"] = true }.ToString(), Utf8);
        }

        static string Entry(string guid, string newline) => "  - {fileID: 21300000, guid: " + guid + ", type: 3}" + newline;
        static Sprite ReadSprite(string path, string guid, string hash)
        {
            var sprite = NameAssetDb.LoadAssetAtPath<Sprite>(path);
            if (!sprite || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out string actualGuid, out long id) ||
                actualGuid != guid || id != 21300000 || Hash(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite))) != hash)
                throw new InvalidDataException("Observer exit source identity changed: " + path);
            return sprite;
        }
        static string Hash(byte[] bytes) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    }
}
#endif
