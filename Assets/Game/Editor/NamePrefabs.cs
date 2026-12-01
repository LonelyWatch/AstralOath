using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class NamePrefabs
    {
        public static GameObject SaveAsPrefabAsset(GameObject root, string path) => PrefabUtility.SaveAsPrefabAsset(root, AssetNamePaths.ResolveAsset(path));
        public static GameObject SaveAsPrefabAsset(GameObject root, string path, out bool success) => PrefabUtility.SaveAsPrefabAsset(root, AssetNamePaths.ResolveAsset(path), out success);
        public static GameObject LoadPrefabContents(string path) => PrefabUtility.LoadPrefabContents(AssetNamePaths.ResolveAsset(path));
        public static void UnloadPrefabContents(GameObject root) => PrefabUtility.UnloadPrefabContents(root);
        public static Object InstantiatePrefab(Object prefab, Transform parent) => PrefabUtility.InstantiatePrefab(prefab, parent);
        public static Object InstantiatePrefab(Object prefab, UnityEngine.SceneManagement.Scene destinationScene) => PrefabUtility.InstantiatePrefab(prefab, destinationScene);
        public static Object InstantiatePrefab(Object prefab) => PrefabUtility.InstantiatePrefab(prefab);
        public static void RecordPrefabInstancePropertyModifications(Object value) => PrefabUtility.RecordPrefabInstancePropertyModifications(value);
        public static bool IsPartOfPrefabInstance(Object value) => PrefabUtility.IsPartOfPrefabInstance(value);
        public static T GetCorrespondingObjectFromSource<T>(T value) where T : Object => PrefabUtility.GetCorrespondingObjectFromSource(value);
        public static T GetCorrespondingObjectFromOriginalSource<T>(T value) where T : Object => PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);
        public static bool HasPrefabInstanceAnyOverrides(GameObject instanceRoot, bool includeDefaultOverrides) => PrefabUtility.HasPrefabInstanceAnyOverrides(instanceRoot, includeDefaultOverrides);
        public static string GetPrefabAssetPathOfNearestInstanceRoot(Object value) => PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(value);
    }
}
