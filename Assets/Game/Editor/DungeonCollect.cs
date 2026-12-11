using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using YooAsset.Editor;
using AstralOath.Client.Bootstrap;

namespace AstralOath.Editor
{
    public static class DungeonCollect
    {
        public static void Synchronize()
        {
            var setting=AssetBundleCollectorSettingData.Setting;
            var package=setting.Packages.Single(p=>p.PackageName==YooAssetService.PackageName);
            var group=package.Groups.SingleOrDefault(g=>g.GroupName=="Dungeons")??AssetBundleCollectorSettingData.CreateGroup(package,"Dungeons");
            string root="Assets/Game/Modules/Dungeons/";
            foreach(var suffix in new[]{"Res/Prefab/DungeonMenu.prefab","Res/Prefab/DungeonReady.prefab","Res/Prefab/DungeonReward.prefab","Res/DungeonArt.asset","Configs/Labels.json"})
            {
                string path=root+suffix;
                string guid=AssetDatabase.AssetPathToGUID(path);
                if(string.IsNullOrEmpty(guid))throw new InvalidOperationException("Missing dungeon asset: "+path);
                if(group.Collectors.Any(c=>c.CollectPath==path))continue;
                AssetBundleCollectorSettingData.CreateCollector(group,new AssetBundleCollector{CollectPath=path,CollectorGUID=guid,
                    AddressRuleName=nameof(HomeArenaAddressRule)});
            }
            var common=package.Groups.SingleOrDefault(g=>g.GroupName=="CommonFormation")??AssetBundleCollectorSettingData.CreateGroup(package,"CommonFormation");
            // UiAtlasPackRule owns both this atlas and its sprites. A second static
            // collector here makes YooAsset reject the real Foundation build map.
            const string atlas="Assets/Game/Common/Res/Atlas/FormationCtrl.spriteatlasv2";
            string atlasGuid=AssetDatabase.AssetPathToGUID(atlas);
            common.Collectors.RemoveAll(c=>c.CollectPath==atlas || (!string.IsNullOrEmpty(atlasGuid) && c.CollectorGUID==atlasGuid));
            foreach(var path in new[]{"Assets/Game/Common/Res/Prefab/TeamFormation.prefab"})
            {
                string guid=AssetDatabase.AssetPathToGUID(path);
                if(string.IsNullOrEmpty(guid))throw new InvalidOperationException("Missing shared formation asset: "+path);
                if(common.Collectors.Any(c=>c.CollectPath==path))continue;
                AssetBundleCollectorSettingData.CreateCollector(common,new AssetBundleCollector{CollectPath=path,CollectorGUID=guid,
                    AddressRuleName=nameof(HomeArenaAddressRule)});
            }
            EditorUtility.SetDirty(setting);AssetDatabase.SaveAssets();
        }
    }
}
