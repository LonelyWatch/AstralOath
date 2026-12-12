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
            const string monsterPath=MonsterAssets.IndexPath;
            string monsterGuid=AssetDatabase.AssetPathToGUID(monsterPath);
            if(string.IsNullOrEmpty(monsterGuid))throw new InvalidOperationException("Missing monster index: "+monsterPath);
            var home=package.Groups.SingleOrDefault(g=>g.GroupName=="HomeArena")??AssetBundleCollectorSettingData.CreateGroup(package,"HomeArena");
            var owners=package.Groups.SelectMany(g=>g.Collectors).Where(c=>c.CollectPath==monsterPath || c.CollectorGUID==monsterGuid).ToArray();
            if(owners.Length>1)throw new InvalidOperationException("Duplicate monster index collectors: "+monsterPath);
            var monster=owners.SingleOrDefault();
            if(monster!=null && !home.Collectors.Contains(monster))
                throw new InvalidOperationException("Monster index must belong to HomeArena: "+monsterPath);
            if(monster==null)
            {
                monster=new AssetBundleCollector();
                AssetBundleCollectorSettingData.CreateCollector(home,monster);
            }
            monster.CollectPath=monsterPath;monster.CollectorGUID=monsterGuid;
            monster.CollectorType=ECollectorType.MainAssetCollector;
            // Existing non-sprite rule reads the explicit stable address from UserData.
            monster.AddressRuleName=nameof(HeroUiCollect);
            monster.UserData=AstralOath.Client.CharacterPresentation.MonsterArtIndex.Address;
            monster.PackRuleName=nameof(PackSeparately);monster.FilterRuleName=nameof(CollectAll);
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
            const string atlas="Assets/Game/Common/Res/Atlas/FormationCtrl.spriteatlasv2";
            string atlasGuid=AssetDatabase.AssetPathToGUID(atlas);
            if(string.IsNullOrEmpty(atlasGuid))throw new InvalidOperationException("Missing shared formation atlas: "+atlas);
            var atlasOwner=common.Collectors.SingleOrDefault(c=>c.CollectPath==atlas || c.CollectorGUID==atlasGuid);
            if(atlasOwner==null)
            {
                atlasOwner=new AssetBundleCollector();
                AssetBundleCollectorSettingData.CreateCollector(common,atlasOwner);
            }
            // Keep the public atlas address; its sprites use the same explicit bundle.
            atlasOwner.CollectPath=atlas;atlasOwner.CollectorGUID=atlasGuid;
            atlasOwner.CollectorType=ECollectorType.MainAssetCollector;
            atlasOwner.AddressRuleName=nameof(HomeArenaAddressRule);
            atlasOwner.PackRuleName=nameof(UiAtlasPackRule);atlasOwner.FilterRuleName=nameof(CollectAll);
            atlasOwner.UserData=System.IO.Path.ChangeExtension(atlas,null);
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
