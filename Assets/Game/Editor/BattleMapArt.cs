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
    public static class BattleMapArt
    {
        const string Transition = "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset";
        const string Garden = "Assets/Game/Modules/Arena/Res/Textures/RoomCourtyard.png";
        const string GardenGuid = "4ae79e4ca23151daad5b8bc6c9893852";
        const string GardenHash = "f9638bb927044443457f83074e1e9aef8499360f3bd58a9d357455498b05d765";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        [MenuItem("AstralOath/QA/Bind Mock Garden")]
        public static void Generate()
        {
            var asset = NameAssetDb.LoadAssetAtPath<BattleOnlineTransitionAssets>(Transition);
            var sprite = NameAssetDb.LoadAssetAtPath<Sprite>(Garden);
            if (!asset || !sprite || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out string guid, out long id) || guid != GardenGuid ||
                Hash(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite))) != GardenHash)
                throw new InvalidDataException("The existing source Garden identity changed.");
            string path = AssetDatabase.GetAssetPath(asset), meta = path + ".meta";
            byte[] before = File.ReadAllBytes(path), beforeMeta = File.ReadAllBytes(meta);
            string raw = Utf8.GetString(before);
            var arena = Regex.Matches(raw, @"(?m)^  arenaBackdrop: \{fileID: 21300000, guid: 93cd2d9c1d56554cb3a16c6468c3b411, type: 3\}\r?$");
            if (arena.Count != 1) throw new InvalidDataException("Refuse to alter the existing Arena/Tower backdrop.");
            string next = "  mockBackdrop: {fileID: " + id + ", guid: " + guid + ", type: 3}";
            var mock = Regex.Matches(raw, @"(?m)^  mockBackdrop: [^\r\n]*");
            if (mock.Count > 1 || mock.Count == 1 && mock[0].Value != next && mock[0].Value != "  mockBackdrop: {fileID: 0}")
                throw new InvalidDataException("Unknown or ambiguous optional Mock backdrop.");
            bool applied = mock.Count == 0 || mock[0].Value != next;
            string candidate = raw;
            if (mock.Count == 1) candidate = raw.Substring(0, mock[0].Index) + next + raw.Substring(mock[0].Index + mock[0].Length);
            else
            {
                int end = arena[0].Index + arena[0].Length;
                // Preserve the exact original line ending and all non-target bytes.
                if (end < raw.Length && raw[end] == '\n') end++;
                string newline = raw.Contains("\r\n") ? "\r\n" : "\n";
                candidate = raw.Substring(0, end) + next + newline + raw.Substring(end);
            }
            string output = Environment.GetEnvironmentVariable("ASTRAL_BATTLE_MAP_AUTHOR");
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
            byte[] after = applied ? Utf8.GetBytes(candidate) : before;
            File.WriteAllBytes(Path.Combine(output, "CandidateTransition.asset"), after);
            if (applied)
            {
                try
                {
                    File.WriteAllBytes(path, after);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    if (!File.ReadAllBytes(path).SequenceEqual(after) || !File.ReadAllBytes(meta).SequenceEqual(beforeMeta))
                        throw new InvalidDataException("The single Mock field import rewrote unrelated bytes.");
                }
                catch
                {
                    File.WriteAllBytes(path, before); File.WriteAllBytes(meta, beforeMeta);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    throw;
                }
            }
            File.WriteAllText(Path.Combine(output, "Applied.json"), new JObject {
                ["status"] = applied ? "OneOptionalSpriteReferenceOnly" : "AlreadyCorrectNoAssetWriteOrImport",
                ["asset"] = path, ["beforeSHA256"] = Hash(before), ["afterSHA256"] = Hash(after), ["metaSHA256"] = Hash(beforeMeta),
                ["spriteGUID"] = guid, ["spriteFileID"] = id, ["noFullSave"] = true,
                ["limits"] = "Existing manual Garden atlas composition; no claim of native parallax, weather, camera framing or battle acceptance." }.ToString(), Utf8);
        }


        [MenuItem("AstralOath/QA/Bind Native Mock Garden")]
        public static void GenerateNativeGarden()
        {
            const string pathOfSprite = "Assets/Game/Modules/BattleScene/Res/Textures/GardenDuel.png";
            const string nativeGuid = "08b5e77af902561cbc33da9ba00445b1";
            const string nativeHash = "ba3f25effe170ac8d1279c2b05c2fe3b755dcbd129260c77f0455f39d5127fa3";
            const string legacyInline = "  mockBackdropFrame: {x: 0.19921875, y: 0.20703125, width: 0.6015625, height: 0.5859375}";
            const string nativeFrame = "  mockBackdropFrame:\n    serializedVersion: 2\n    x: 0.19921875\n    y: 0.20703125\n    width: 0.6015625\n    height: 0.5859375";
            const string zeroFrame = "  mockBackdropFrame:\n    serializedVersion: 2\n    x: 0\n    y: 0\n    width: 0\n    height: 0";
            var asset = NameAssetDb.LoadAssetAtPath<BattleOnlineTransitionAssets>(Transition);
            var sprite = NameAssetDb.LoadAssetAtPath<Sprite>(pathOfSprite);
            if (!asset || !sprite || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out string guid, out long id) ||
                guid != nativeGuid || id != 21300000 || Hash(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite))) != nativeHash)
                throw new InvalidDataException("Native Garden source candidate identity changed.");
            string path = AssetDatabase.GetAssetPath(asset), meta = path + ".meta";
            byte[] before = File.ReadAllBytes(path), beforeMeta = File.ReadAllBytes(meta);
            string raw = Utf8.GetString(before);
            string newline = raw.Contains("\r\n") ? "\r\n" : "\n";
            string frame = nativeFrame.Replace("\n", newline);
            var arena = Regex.Matches(raw, @"(?m)^  arenaBackdrop: \{fileID: 21300000, guid: 93cd2d9c1d56554cb3a16c6468c3b411, type: 3\}\r?$");
            var mock = Regex.Matches(raw, @"(?m)^  mockBackdrop: [^\r\n]*");
            string next = "  mockBackdrop: {fileID: 21300000, guid: " + nativeGuid + ", type: 3}";
            string previous = "  mockBackdrop: {fileID: 21300000, guid: 4ae79e4ca23151daad5b8bc6c9893852, type: 3}";
            if (arena.Count != 1 || mock.Count != 1 || mock[0].Value != previous && mock[0].Value != next)
                throw new InvalidDataException("Unknown source backdrop; refuse changing Arena/Tower or an unreviewed Mock reference.");
            var frames = Regex.Matches(raw, @"(?m)^  mockBackdropFrame:[^\r\n]*(?:\r?\n    [^\r\n]*)*");
            string oldFrame = frames.Count == 1 ? frames[0].Value.Replace("\r\n", "\n") : null;
            if (frames.Count > 1 || frames.Count == 1 && oldFrame != nativeFrame && oldFrame != zeroFrame &&
                oldFrame != legacyInline && oldFrame != "  mockBackdropFrame: {x: 0, y: 0, width: 0, height: 0}")
                throw new InvalidDataException("Unknown Mock reference frame.");
            string candidate = raw.Substring(0, mock[0].Index) + next + raw.Substring(mock[0].Index + mock[0].Length);
            if (frames.Count == 1) candidate = candidate.Replace(frames[0].Value, frame);
            else
            {
                int end = mock[0].Index + next.Length;
                if (candidate.Length > end && candidate[end] == '\r') end++;
                if (candidate.Length > end && candidate[end] == '\n') end++;
                candidate = candidate.Substring(0, end) + frame + newline + candidate.Substring(end);
            }
            string output = Environment.GetEnvironmentVariable("ASTRAL_BATTLE_MAP_AUTHOR");
            DirectoryInfo workspace = null;
            for (var folder = new DirectoryInfo(Application.dataPath).Parent; folder != null; folder = folder.Parent)
                if (File.Exists(Path.Combine(folder.FullName, "AGENTS.md"))) workspace = folder;
            if (workspace == null || string.IsNullOrEmpty(output) || !Path.IsPathRooted(output) ||
                !Path.GetFullPath(output).StartsWith(Path.Combine(workspace.FullName, ".artifacts") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new InvalidDataException("A fresh absolute workspace .artifacts output is required.");
            Directory.CreateDirectory(output);
            byte[] after = Utf8.GetBytes(candidate);
            bool applied = !before.SequenceEqual(after);
            File.WriteAllBytes(Path.Combine(output, "BeforeTransition.asset"), before);
            File.WriteAllBytes(Path.Combine(output, "BeforeTransition.asset.meta"), beforeMeta);
            File.WriteAllBytes(Path.Combine(output, "CandidateTransition.asset"), after);
            Rect actualFrame = default;
            try
            {
                if (applied)
                {
                    File.WriteAllBytes(path, after);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    if (!File.ReadAllBytes(path).SequenceEqual(after) || !File.ReadAllBytes(meta).SequenceEqual(beforeMeta))
                        throw new InvalidDataException("Native Mock field import changed unrelated bytes.");
                }
                var imported = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>(path);
                var actual = new SerializedObject(imported);
                actual.Update();
                var frameProperty = actual.FindProperty("mockBackdropFrame");
                var mockProperty = actual.FindProperty("mockBackdrop");
                var arenaProperty = actual.FindProperty("arenaBackdrop");
                if (frameProperty == null || mockProperty == null || arenaProperty == null)
                    throw new InvalidDataException("Imported native Mock fields are missing.");
                actualFrame = frameProperty.rectValue;
                var actualMock = mockProperty.objectReferenceValue as Sprite;
                var actualArena = arenaProperty.objectReferenceValue as Sprite;
                if (actualFrame != new Rect(.19921875f, .20703125f, .6015625f, .5859375f) || actualMock != sprite ||
                    !actualArena || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(actualArena, out string arenaGuid, out long arenaId) ||
                    arenaGuid != "93cd2d9c1d56554cb3a16c6468c3b411" || arenaId != 21300000)
                    throw new InvalidDataException("Imported native Mock frame or either backdrop reference did not resolve.");
            }
            catch
            {
                if (applied)
                {
                    File.WriteAllBytes(path, before); File.WriteAllBytes(meta, beforeMeta);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                }
                throw;
            }
            File.WriteAllText(Path.Combine(output, "Applied.json"), new JObject {
                ["status"] = applied ? "NativeMockSpriteAndReferenceFrameOnly" : "AlreadyCorrectNoAssetWriteOrImport",
                ["asset"] = path, ["beforeSHA256"] = Hash(before), ["afterSHA256"] = Hash(after), ["metaSHA256"] = Hash(beforeMeta),
                ["spriteGUID"] = nativeGuid, ["noFullSave"] = true,
                ["actualFrame"] = new JObject { ["x"] = actualFrame.x, ["y"] = actualFrame.y,
                    ["width"] = actualFrame.width, ["height"] = actualFrame.height },
                ["importedBackdropsVerified"] = true,
                ["limits"] = "Native atlas source-art static phase fitted to actual reference; camera formula, Spine idle and CFX are not reconstructed. Other modes retain their old backdrop/layout." }.ToString(), Utf8);
        }

        static string Hash(byte[] bytes) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
    }
}
#endif
