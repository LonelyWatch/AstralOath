using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.IO;
using System.Linq;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class ArtifactArtAuthor
    {
        private const string Home = "Assets/Game/Modules/Home/";
        private const string Art = Home + "Res/Textures/Artifacts/";
        public const string CatalogPath = Home + "Configs/ArtifactArtCatalog.asset";

        /// <summary>无参数。返回 void，按模板顺序重建神器图册，保留原资产 GUID，不生成其他召唤资源。</summary>
        public static void Generate()
        {
            var source = AssetDatabase.LoadAssetAtPath<TextAsset>(Home + "Configs/artifact-catalog.json");
            if (!source) throw new FileNotFoundException("缺少神器配置，请先生成客户端配表。");
            var rows = JsonUtility.FromJson<ArtifactCatalogData>(source.text).templates;
            var catalog = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>(CatalogPath);
            if (!catalog) catalog = ScriptableObject.CreateInstance<ArtifactArtCatalog>();
            catalog.Configure(source,
                rows.Select(row => AssetDatabase.LoadAssetAtPath<Sprite>(Art + row.id + ".jpg")).ToArray(),
                rows.Select(row => AssetDatabase.LoadAssetAtPath<Sprite>(Art + "Full/" + row.id + ".png")).ToArray(),
                rows.Select(row => AssetDatabase.LoadAssetAtPath<Sprite>(Art + "Combat/" + row.id + ".png")).ToArray());
            if (!EditorUtility.IsPersistent(catalog)) AssetDatabase.CreateAsset(catalog, CatalogPath);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }
    }
}
