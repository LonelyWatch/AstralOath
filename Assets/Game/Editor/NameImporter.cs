using UnityEditor;

namespace AstralOath.Editor
{
    public static class NameImporter
    {
        public static AssetImporter GetAtPath(string path) => AssetImporter.GetAtPath(AssetNamePaths.ResolveAsset(path));
    }
}
