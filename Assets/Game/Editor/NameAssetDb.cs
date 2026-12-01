using System;
using UnityEditor;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    /// <summary>Physical project paths enter Unity here; returned paths and GUIDs stay physical.</summary>
    public static class NameAssetDb
    {
        private static string Path(string value) => AssetNamePaths.ResolveAsset(value);
        public static T LoadAssetAtPath<T>(string path) where T : Object => UnityEditor.AssetDatabase.LoadAssetAtPath<T>(Path(path));
        public static Object LoadAssetAtPath(string path, Type type) => UnityEditor.AssetDatabase.LoadAssetAtPath(Path(path), type);
        public static Object[] LoadAllAssetsAtPath(string path) => UnityEditor.AssetDatabase.LoadAllAssetsAtPath(Path(path));
        public static string AssetPathToGUID(string path) => UnityEditor.AssetDatabase.AssetPathToGUID(Path(path));
        public static string GUIDToAssetPath(string guid) => UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
        public static string GetAssetPath(Object value) => UnityEditor.AssetDatabase.GetAssetPath(value);
        public static Type GetMainAssetTypeAtPath(string path) => UnityEditor.AssetDatabase.GetMainAssetTypeAtPath(Path(path));
        public static void CreateAsset(Object asset, string path) => UnityEditor.AssetDatabase.CreateAsset(asset, Path(path));
        public static void AddObjectToAsset(Object asset, Object owner) => UnityEditor.AssetDatabase.AddObjectToAsset(asset, owner);
        public static void AddObjectToAsset(Object asset, string path) => UnityEditor.AssetDatabase.AddObjectToAsset(asset, Path(path));
        public static void ImportAsset(string path, ImportAssetOptions options = ImportAssetOptions.Default) => UnityEditor.AssetDatabase.ImportAsset(Path(path), options);
        public static bool DeleteAsset(string path) => UnityEditor.AssetDatabase.DeleteAsset(Path(path));
        public static bool CopyAsset(string from, string to) => UnityEditor.AssetDatabase.CopyAsset(Path(from), Path(to));
        public static bool IsValidFolder(string path) => UnityEditor.AssetDatabase.IsValidFolder(Path(path));
        public static string GenerateUniqueAssetPath(string path) => UnityEditor.AssetDatabase.GenerateUniqueAssetPath(Path(path));
        public static string CreateFolder(string parentFolder, string newFolderName)
        {
            string target = Path(parentFolder.TrimEnd('/', '\\') + "/" + newFolderName);
            return UnityEditor.AssetDatabase.CreateFolder(System.IO.Path.GetDirectoryName(target).Replace('\\', '/'), System.IO.Path.GetFileName(target));
        }
        public static string[] GetDependencies(string path, bool recursive = true) => UnityEditor.AssetDatabase.GetDependencies(Path(path), recursive);
        public static string[] GetDependencies(string[] paths, bool recursive = true) => UnityEditor.AssetDatabase.GetDependencies(Array.ConvertAll(paths, Path), recursive);
        public static bool TryGetGUIDAndLocalFileIdentifier(Object asset, out string guid, out long localId) =>
            UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out guid, out localId);
        public static void Refresh(ImportAssetOptions options = ImportAssetOptions.Default) => UnityEditor.AssetDatabase.Refresh(options);
        public static void SaveAssets() => UnityEditor.AssetDatabase.SaveAssets();
        public static void SaveAssetIfDirty(Object asset) => UnityEditor.AssetDatabase.SaveAssetIfDirty(asset);
        public static T GetBuiltinExtraResource<T>(string path) where T : Object => UnityEditor.AssetDatabase.GetBuiltinExtraResource<T>(path);
        public static void ImportPackage(string path, bool interactive) => UnityEditor.AssetDatabase.ImportPackage(AssetNamePaths.ResolveNative(path), interactive);
        public static string[] FindAssets(string filter) => UnityEditor.AssetDatabase.FindAssets(filter);
        public static string[] FindAssets(string filter, string[] searchInFolders)
        {
            if (searchInFolders == null) return UnityEditor.AssetDatabase.FindAssets(filter);
            return UnityEditor.AssetDatabase.FindAssets(filter, Array.ConvertAll(searchInFolders, Path));
        }
    }
}
