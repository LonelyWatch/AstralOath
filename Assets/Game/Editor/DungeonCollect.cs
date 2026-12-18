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
            var home=package.Groups.SingleOrDefault(g=>g.GroupName=="HomeArena")??AssetBundleCollectorSettingData.CreateGroup(package,"HomeArena");
            void Addressed(string path,string address)
            {
                string guid=AssetDatabase.AssetPathToGUID(path);
                if(string.IsNullOrEmpty(guid))throw new InvalidOperationException("Missing required UI asset: "+path);
                var owners=package.Groups.SelectMany(g=>g.Collectors).Where(c=>c.CollectPath==path||c.CollectorGUID==guid).ToArray();
                if(owners.Length>1)throw new InvalidOperationException("Duplicate UI collectors: "+path);
                var entry=owners.SingleOrDefault();
                if(entry!=null&&!home.Collectors.Contains(entry))throw new InvalidOperationException("Addressed UI asset must belong to HomeArena: "+path);
                if(entry==null){entry=new AssetBundleCollector();AssetBundleCollectorSettingData.CreateCollector(home,entry);}
                entry.CollectPath=path;entry.CollectorGUID=guid;entry.CollectorType=ECollectorType.MainAssetCollector;
                entry.AddressRuleName=nameof(HeroUiCollect);entry.UserData=address;
                entry.PackRuleName=nameof(PackSeparately);entry.FilterRuleName=nameof(CollectAll);
            }
            Addressed(MonsterAssets.IndexPath,AstralOath.Client.CharacterPresentation.MonsterArtIndex.Address);
            Addressed(MonsterUiAuthor.IndexPath,AstralOath.Client.Dungeons.DungeonUiArt.EnemyAddress);
            Addressed("Assets/Game/Common/Res/Prefab/ItemTooltip.prefab","common/item-tooltip");
            // HomeArena is rebuilt from the public address catalog, which includes
            // assets with dedicated collectors. Move only matching catalog entries.
            void ReleaseHomeEntry(string path,string guid)
            {
                var previous=home.Collectors.SingleOrDefault(c=>c.CollectPath==path || c.CollectorGUID==guid);
                if(previous==null) return;
                if(previous.CollectPath!=path || previous.CollectorGUID!=guid ||
                    previous.AddressRuleName!=nameof(HomeArenaAddressRule))
                    throw new InvalidOperationException("Conflicting HomeArena collector: "+path);
                home.Collectors.Remove(previous);
            }
            var group=package.Groups.SingleOrDefault(g=>g.GroupName=="Dungeons")??AssetBundleCollectorSettingData.CreateGroup(package,"Dungeons");
            string root="Assets/Game/Modules/Dungeons/";
            foreach(var suffix in new[]{"Res/Prefab/DungeonMenu.prefab","Res/Prefab/DungeonReady.prefab","Res/Prefab/DungeonReward.prefab","Res/DungeonArt.asset","Configs/Labels.json"})
            {
                string path=root+suffix;
                string guid=AssetDatabase.AssetPathToGUID(path);
                if(string.IsNullOrEmpty(guid))throw new InvalidOperationException("Missing dungeon asset: "+path);
                ReleaseHomeEntry(path,guid);
                if(group.Collectors.Any(c=>c.CollectPath==path))continue;
                AssetBundleCollectorSettingData.CreateCollector(group,new AssetBundleCollector{CollectPath=path,CollectorGUID=guid,
                    AddressRuleName=nameof(HomeArenaAddressRule)});
            }
            var common=package.Groups.SingleOrDefault(g=>g.GroupName=="CommonFormation")??AssetBundleCollectorSettingData.CreateGroup(package,"CommonFormation");
            const string atlas="Assets/Game/Common/Res/Atlas/FormationCtrl.spriteatlasv2";
            string atlasGuid=AssetDatabase.AssetPathToGUID(atlas);
            if(string.IsNullOrEmpty(atlasGuid))throw new InvalidOperationException("Missing shared formation atlas: "+atlas);
            ReleaseHomeEntry(atlas,atlasGuid);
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
                ReleaseHomeEntry(path,guid);
                if(common.Collectors.Any(c=>c.CollectPath==path))continue;
                AssetBundleCollectorSettingData.CreateCollector(common,new AssetBundleCollector{CollectPath=path,CollectorGUID=guid,
                    AddressRuleName=nameof(HomeArenaAddressRule)});
            }
            EditorUtility.SetDirty(setting);AssetDatabase.SaveAssets();
        }
    }
}
