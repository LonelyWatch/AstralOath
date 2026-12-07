using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.BattleScene.Editor
{
    public static class SummonBattlePreviewBuilder
    {
        private const string CatalogPath = "Assets/Game/Modules/Summon/Res/Presentation/SkillPreviews.json";
        private const string PreviewTarget = "Assets/Game/Modules/BattleScene/Res/Units/Slime/slime";

        [MenuItem("Tools/召唤/更新技能预览资源")]
        public static void Generate()
        {
            var recipes = JObject.Parse(Load<TextAsset>(CatalogPath).text)["entries"];
            var catalog = JObject.Parse(Load<TextAsset>("Assets/Game/Modules/CharacterLab/Configs/catalog.json").text);
            var addresses = BattleSkillPresentationAssets.AddressMap();
            foreach (var recipe in recipes)
            {
                string heroId = (string)recipe["heroId"], graphId = (string)recipe["graphId"], path = (string)recipe["definitionPath"];
                var directory = Path.GetDirectoryName(path).Replace('\\', '/');
                if (!AssetDatabase.IsValidFolder(directory))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(directory).Replace('\\', '/'), Path.GetFileName(directory));
                GenerateOne(heroId, graphId, path, catalog, addresses);
            }
            AssetDatabase.SaveAssets();
        }

        private static void GenerateOne(string heroId, string graphId, string path, JObject catalog,
            IReadOnlyDictionary<string, string> addresses)
        {
            var character = catalog["characters"].Single(row => (string)row["id"] == heroId);
            var skill = character["skills"].Single(row => (string)row["id"] == graphId);
            var definition = ScriptableObject.CreateInstance<BattleSkillPreviewDefinition>();
            try
            {
                definition.name = nameof(BattleSkillPreviewDefinition);
                definition.HeroId = heroId;
                definition.GraphId = graphId;
                definition.Graph = BattleSkillPresentationAssets.Load<TextAsset>((string)skill["graphAddress"], addresses);
                definition.TimelineOverrides = Load<TextAsset>(SkillTimelineOverrides.AssetPath);
                definition.Background = Load<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/Forest2Stage.prefab");
                definition.Shadow = Load<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Hud/UnitShadow.png");
                definition.CasterSkin = (string)character["battleSkin"];
                definition.CasterModel = new BattleSkillPresentationAsset();
                definition.TargetSkin = "ice";
                definition.TargetModel = new BattleSkillPresentationAsset
                {
                    source = "preview.slime",
                    document = Load<TextAsset>(PreviewTarget + ".spine.json"),
                    atlas = Load<TextAsset>(PreviewTarget + ".atlas.txt"),
                    pages = new[] { Load<Texture2D>(PreviewTarget + ".png") },
                    pageNames = new[] { "slime.sct" },
                    scale = .01f,
                    premultipliedAlpha = true
                };
                using (var serialized = new SerializedObject(definition))
                {
                    BattleSkillPresentationAssets.SetSkeleton(serialized.FindProperty(nameof(definition.CasterModel)),
                        (string)character["battleSkeletonAddress"], addresses);
                    BattleSkillPresentationAssets.Collect(serialized.FindProperty(nameof(definition.SkillAssets)),
                        new[] { definition.Graph });
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                var existing = AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(path);
                if (existing)
                {
                    EditorUtility.CopySerialized(definition, existing);
                    EditorUtility.SetDirty(existing);
                }
                else
                    AssetDatabase.CreateAsset(definition, path);
                Debug.Log($"ASTRAL_SUMMON_BATTLE_PREVIEW_READY {heroId} {graphId} {definition.SkillAssets.Length} assets");
            }
            finally
            {
                if (!EditorUtility.IsPersistent(definition))
                    UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        private static T Load<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new FileNotFoundException("Missing summon preview asset.", path);
    }
}
