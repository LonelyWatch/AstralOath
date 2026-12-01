using File = global::AstralOath.Editor.NameFiles;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        [MenuItem("Tools/游戏主页/生成英雄交互修订")]
        public static void GenerateHeroInteractions()
        {
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            labels=JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows
                .ToDictionary(row=>row.key,row=>row.text);
            Save(BuildHeroInventory(),HeroInventoryPrefabPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(HeroInventoryPrefabPath,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            UIViewRegistry.ValidatePrefab<HeroInventory>(Load<GameObject>(HeroInventoryPrefabPath));
        }

        [MenuItem("Tools/游戏主页/生成单文本等级与战力")]
        public static void GenerateNumericTextPresentation()
        {
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            labels=JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows
                .ToDictionary(row=>row.key,row=>row.text);
            var white=EnhancementBitmapDigits();
            HeroLevelBitmapDigits();
            SourceTextVariants();
            BuildCommonInventoryButtons();
            BuildEquipmentSlotAssets();
            GenerateHeroAvatarControls();
            Save(BuildHeroRosterCard(),HeroRosterCardPath);
            Save(BuildDraft(),DraftPrefabPath);
            // Drop the obsolete serialized sprite-digit library without
            // rebuilding unrelated roster art or changing its asset GUID.
            EditorUtility.SetDirty(Load<AstralOath.Client.Arena.ArenaDraftArt>(DraftArtPath));
            GenerateGrowthEntryPages();
            BuildInformationPrefab(true);
            BuildInformationPrefab(false);
            Save(BuildChatEntry().gameObject,ChatEntryPath);
            Save(BuildChannelChat().gameObject,ChannelChatPath);
            var profile=Load<AstralOath.Client.BattleScene.BattleUnitPresentationProfile>(
                "Assets/Game/Modules/BattleScene/Res/Configs/UnitPresentation.asset");
            profile.LevelFont=white;
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            UIViewRegistry.ValidatePrefab<HeroInventory>(Load<GameObject>(HeroInventoryPrefabPath));
        }
    }
}
