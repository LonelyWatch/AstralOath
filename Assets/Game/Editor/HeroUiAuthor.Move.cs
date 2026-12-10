using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static partial class HeroUiAuthor
    {
        [Serializable] private sealed class MovePlan { public Move[] moves; }
        [Serializable] private sealed class Move
        {
            public string sourcePath, destinationPath, expectedGUID, expectedSourceSHA256, expectedSourceMetaSHA256;
        }

        // The one-time migration consumes the reviewed CAS list. All subsequent authoring uses source catalogs.
        public static void Migrate()
        {
            string plan = Environment.GetEnvironmentVariable("ASTRAL_HERO_UI_MOVES");
            if (string.IsNullOrEmpty(plan)) throw new InvalidDataException("Set ASTRAL_HERO_UI_MOVES to the reviewed migration plan.");
            MigrateReviewedPlan(plan);
        }

        [MenuItem("Tools/Characters/迁移角色 UI 资源（选择审计清单）")]
        private static void SelectMigrationPlan()
        {
            string plan = EditorUtility.OpenFilePanel("选择已核对 GUID 与 SHA-256 的迁移清单", "", "json");
            if (!string.IsNullOrEmpty(plan)) MigrateReviewedPlan(plan);
        }

        [MenuItem("Tools/Characters/迁移角色 UI 资源（选择审计清单）", true)]
        private static bool CanMigrate() => !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;

        public static void MigrateReviewedPlan(string plan)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode before migrating character UI assets.");
            var moves = JsonUtility.FromJson<MovePlan>(File.ReadAllText(plan)).moves;
            if (moves == null || moves.Length == 0 || moves.Select(m => m.expectedGUID).Distinct().Count() != moves.Length ||
                moves.Select(m => m.destinationPath).Distinct(StringComparer.OrdinalIgnoreCase).Count() != moves.Length)
                throw new InvalidDataException("Missing or duplicate hero UI migration inputs.");
            foreach (var move in moves)
            {
                if (!move.destinationPath.StartsWith(Characters, StringComparison.Ordinal) || !move.destinationPath.Contains("/Ui/") ||
                    !move.sourcePath.StartsWith("Assets/Game/Modules/", StringComparison.Ordinal) ||
                    (move.destinationPath + "/" + move.sourcePath).Split('/').Any(s => s == "." || s == ".." || s.Contains("\\")))
                    throw new InvalidDataException("Unexpected UI migration path: " + move.destinationPath);
                string path = AssetDatabase.GUIDToAssetPath(move.expectedGUID);
                bool done = Same(path, move.destinationPath);
                if (!done && (!Same(path, move.sourcePath) || File.Exists(move.destinationPath) || File.Exists(move.destinationPath + ".meta")))
                    throw new InvalidDataException("Source GUID or destination changed: " + move.sourcePath);
                if (Hash(path) != move.expectedSourceSHA256 || Hash(path + ".meta") != move.expectedSourceMetaSHA256)
                    throw new InvalidDataException("Source bytes or importer changed: " + path);
            }
            foreach (var move in moves) Folder(Parent(move.destinationPath));
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var move in moves)
                {
                    string path = AssetDatabase.GUIDToAssetPath(move.expectedGUID);
                    if (Same(path, move.destinationPath)) continue;
                    string error = AssetDatabase.MoveAsset(path, move.destinationPath);
                    if (error.Length != 0) throw new IOException(error);
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            Generate();
        }

        private static bool Same(string a,string b) => string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
        private static string Hash(string path)
        {
            using var stream = File.OpenRead(path);
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private static string Parent(string path) => path.Substring(0, path.LastIndexOf('/'));
        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Parent(path);
            Folder(parent);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(path))))
                throw new IOException("Cannot create hero UI directory: " + path);
        }
    }
}
