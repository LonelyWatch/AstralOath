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
            GenerateStage();
            var recipes = JObject.Parse(Load<TextAsset>(CatalogPath).text)["entries"];
            var catalog = JObject.Parse(Load<TextAsset>("Assets/Game/Modules/CharacterLab/Configs/catalog.json").text);
            var addresses = BattleSkillPresentationAssets.AddressMap();
            foreach (var recipe in recipes)
            {
                string heroId = (string)recipe["heroId"], graphId = (string)recipe["graphId"], path = (string)recipe["definitionPath"];
                var directory = Path.GetDirectoryName(path).Replace('\\', '/');
                if (!AssetDatabase.IsValidFolder(directory))
                    AssetDatabase.CreateFolder(Path.GetDirectoryName(directory).Replace('\\', '/'), Path.GetFileName(directory));
                GenerateOne(heroId, graphId, path, catalog, addresses, (bool?)recipe["sourceAudio"] == true);
            }
        }

        [MenuItem("Tools/召唤/更新通用演出舞台")]
        public static void GenerateStage()
        {
            const string path = BattleSkillPreviewDefinition.StagePath;
            var stage = AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(path);
            if (!stage) stage = ScriptableObject.CreateInstance<BattleSkillPreviewDefinition>();
            try
            {
                stage.BattleCatalog = Load<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");
                stage.AudioCatalog = Load<TextAsset>("Assets/Game/Modules/CharacterLab/Configs/catalog.json");
                var addresses = BattleSkillPresentationAssets.AddressMap();
                stage.AudioBanks = JObject.Parse(stage.AudioCatalog.text)["sharedBanks"].Values<string>()
                    .Select(key => BattleSkillPresentationAssets.Load<TextAsset>(key, addresses)).ToArray();
                stage.TimelineOverrides = Load<TextAsset>(SkillTimelineOverrides.AssetPath);
                stage.Background = Load<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/Forest2Stage.prefab");
                stage.Shadow = Load<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Hud/General/UnitShadow.png");
                var scenes = Load<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
                using var props = new SerializedObject(scenes);
                stage.Arena = (Sprite)props.FindProperty("arenaBackdrop").objectReferenceValue;
                stage.Garden = (Sprite)props.FindProperty("mockBackdrop").objectReferenceValue;
                stage.GardenFrame = props.FindProperty("mockBackdropFrame").rectValue;
                if (!stage.Arena || !stage.Garden || stage.GardenFrame.height <= 0)
                    throw new InvalidDataException("Incomplete battle preview stages.");
                stage.TargetModel = Slime();
                if (!EditorUtility.IsPersistent(stage)) AssetDatabase.CreateAsset(stage, path);
                EditorUtility.SetDirty(stage);
                AssetDatabase.SaveAssetIfDirty(stage);
            }
            finally { if (!EditorUtility.IsPersistent(stage)) UnityEngine.Object.DestroyImmediate(stage); }
        }

        private static BattleSkillPresentationAsset Slime() => new BattleSkillPresentationAsset
        {
            source = "preview.slime",
            document = Load<TextAsset>(PreviewTarget + ".spine.json"),
            atlas = Load<TextAsset>(PreviewTarget + ".atlas.txt"),
            pages = new[] { Load<Texture2D>(PreviewTarget + ".png") },
            pageNames = new[] { "slime.sct" },
            scale = .01f,
            premultipliedAlpha = true
        };

        private static void GenerateOne(string heroId, string graphId, string path, JObject catalog,
            IReadOnlyDictionary<string, string> addresses, bool sourceAudio)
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
                definition.Shadow = Load<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Hud/General/UnitShadow.png");
                if (sourceAudio) ConfigureAudio(definition, path, catalog, character, addresses);
                definition.CasterSkin = (string)character["battleSkin"];
                definition.CasterModel = new BattleSkillPresentationAsset();
                definition.TargetSkin = "ice";
                definition.TargetModel = Slime();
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
                    AssetDatabase.SaveAssetIfDirty(existing);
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

        private static void ConfigureAudio(BattleSkillPreviewDefinition definition, string path, JObject catalog,
            JToken character, IReadOnlyDictionary<string, string> addresses)
        {
            // The preview owns the same original FMOD events as battle, with only this hero's
            // Japanese bank. It must not retain every hero's large voice bank for one banner.
            var subset = (JObject)catalog.DeepClone();
            var voiceBanks = catalog["characters"].Select(row => (string)row["voiceBankAddress"])
                .Where(value => !string.IsNullOrEmpty(value)).ToHashSet(StringComparer.Ordinal);
            string selected = (string)character["voiceBankAddress"];
            var banks = catalog["sharedBanks"].Values<string>()
                .Where(address => !voiceBanks.Contains(address) || address == selected).ToArray();
            subset["characters"] = new JArray(character.DeepClone());
            subset["sharedBanks"] = new JArray(banks);
            string audioPath = Path.GetDirectoryName(path).Replace('\\', '/') + "/SkillAudio.json";
            System.IO.File.WriteAllText(audioPath, subset.ToString());
            AssetDatabase.ImportAsset(audioPath, ImportAssetOptions.ForceSynchronousImport);
            definition.AudioCatalog = Load<TextAsset>(audioPath);
            definition.AudioBanks = banks.Select(address => BattleSkillPresentationAssets.Load<TextAsset>(address, addresses)).ToArray();
        }

        private static T Load<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new FileNotFoundException("Missing summon preview asset.", path);
    }
}
