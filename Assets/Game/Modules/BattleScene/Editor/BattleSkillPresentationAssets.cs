using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.BattleScene.Editor
{
    internal static class BattleSkillPresentationAssets
    {
        public static void Collect(SerializedProperty property, IReadOnlyList<TextAsset> graphs)
        {
            var rows = BattleRosterPolicy.Assets(graphs.Select(graph => JObject.Parse(graph.text)), AddressMap(), File.ReadAllText)
                .Concat(BattleRosterPolicy.CinematicRows()).ToArray();
            property.arraySize = rows.Length;
            for (int index = 0; index < rows.Length; index++) Apply(property.GetArrayElementAtIndex(index), rows[index]);
        }
        internal static Dictionary<string, string> AddressMap() => BattleRosterPolicy.AddressMap(File.ReadAllText);
        internal static T Load<T>(string address, IReadOnlyDictionary<string, string> paths) where T : UnityEngine.Object
        {
            if (!paths.TryGetValue(address, out string path)) throw new InvalidOperationException("Missing imported battle asset " + address);
            return Required<T>(path);
        }
        internal static void SetSkeleton(SerializedProperty row, string address, IReadOnlyDictionary<string, string> paths) =>
            Apply(row, BattleRosterPolicy.Skeleton(address, address, paths, File.ReadAllText));

        internal static BattleSkillPresentationAsset Materialize(BattleRosterPolicy.Row row) => new BattleSkillPresentationAsset
        {
            source = row.Source, document = Optional<TextAsset>(row.Document), atlas = Optional<TextAsset>(row.Atlas),
            pageNames = row.PageNames.ToArray(), pages = row.Pages.Select(Required<Texture2D>).ToArray(),
            texture = Optional<Texture2D>(row.Texture), blackCurtainShader = Optional<Shader>(row.Shader),
            premultipliedAlpha = row.Pma, scale = row.Scale
        };
        internal static void Apply(SerializedProperty row, BattleRosterPolicy.Row source)
        {
            var asset = Materialize(source);
            row.FindPropertyRelative("source").stringValue = asset.source;
            row.FindPropertyRelative("document").objectReferenceValue = asset.document;
            row.FindPropertyRelative("atlas").objectReferenceValue = asset.atlas;
            row.FindPropertyRelative("texture").objectReferenceValue = asset.texture;
            row.FindPropertyRelative("blackCurtainShader").objectReferenceValue = asset.blackCurtainShader;
            row.FindPropertyRelative("premultipliedAlpha").boolValue = asset.premultipliedAlpha;
            row.FindPropertyRelative("scale").floatValue = asset.scale;
            var names = row.FindPropertyRelative("pageNames"); var pages = row.FindPropertyRelative("pages");
            pages.arraySize = asset.pages.Length;
            for (int index = 0; index < pages.arraySize; index++) pages.GetArrayElementAtIndex(index).objectReferenceValue = asset.pages[index];
            // CUTIN frames intentionally have no atlas page names.
            names.arraySize = asset.pageNames.Length;
            for (int index = 0; index < names.arraySize; index++) names.GetArrayElementAtIndex(index).stringValue = asset.pageNames[index];
        }
        private static T Optional<T>(string path) where T : UnityEngine.Object => string.IsNullOrEmpty(path) ? null : Required<T>(path);
        private static T Required<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing battle asset at " + path);
    }
}
