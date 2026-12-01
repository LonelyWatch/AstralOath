using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class NameDirs
    {
        public static DirectoryInfo CreateDirectory(string path) => Directory.CreateDirectory(AssetNamePaths.ResolveNative(path));
        public static bool Exists(string path) => Directory.Exists(AssetNamePaths.ResolveNative(path));
        public static void Delete(string path, bool recursive = false) => Directory.Delete(AssetNamePaths.ResolveNative(path), recursive);
        public static DirectoryInfo GetParent(string path) => Directory.GetParent(AssetNamePaths.ResolveNative(path));
        public static string[] GetFiles(string path) => GetFiles(path, "*");
        public static string[] GetFiles(string path, string searchPattern) => GetFiles(path, searchPattern, SearchOption.TopDirectoryOnly);
        public static string[] GetFiles(string path, string searchPattern, SearchOption searchOption) => EnumerateFiles(path, searchPattern, searchOption).ToArray();
        public static IEnumerable<string> EnumerateFiles(string path, string searchPattern, SearchOption searchOption = SearchOption.TopDirectoryOnly)
        {
            string physical = AssetNamePaths.ResolveNative(path);
            if (!AssetNamePaths.Owns(path)) return Directory.EnumerateFiles(physical, searchPattern, searchOption);
            var options = Application.platform == RuntimePlatform.WindowsEditor ? RegexOptions.IgnoreCase | RegexOptions.CultureInvariant : RegexOptions.CultureInvariant;
            var pattern = new Regex("\\A" + Regex.Escape(searchPattern).Replace("\\*", ".*").Replace("\\?", ".") + "\\z", options);
            // Importers select original source families, even after physical stems are canonical.
            return Directory.EnumerateFiles(physical, "*", searchOption)
                .Where(file => pattern.IsMatch(Path.GetFileName(AssetNamePaths.OriginalNative(file))));
        }
    }
}
