using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Home;
using UnityEditor;
using UnityEngine;
using YooAsset.Editor;

namespace AstralOath.Editor
{
    public sealed class HelpImageRule : IAddressRule
    {
        const string Folder="Assets/Game/Modules/Home/Res/Help/Pages";
        const string Catalog="Assets/Game/Modules/Home/Configs/HelpCatalog.json";
        Dictionary<string,string> addresses;
        public string GetAssetAddress(AddressRuleData data)
        {
            if(addresses==null)
            {
                var source=AssetDatabase.LoadAssetAtPath<TextAsset>(Catalog);
                if(!source)throw new InvalidOperationException("The original help image catalog is missing.");
                addresses=HelpCatalog.Parse(source.text).images.ToDictionary(
                    row=>AssetNamePaths.Resolve(row.assetPath),row=>row.address,StringComparer.Ordinal);
            }
            return addresses.TryGetValue(AssetNamePaths.Resolve(data.AssetPath),out string value)
                ? value : throw new InvalidOperationException("Unregistered original help image: "+data.AssetPath);
        }
        internal static void Configure(AssetBundleCollectorPackage package)
        {
            var group=package.Groups.SingleOrDefault(item=>item.GroupName=="HelpPages")
                ?? AssetBundleCollectorSettingData.CreateGroup(package,"HelpPages");
            group.Collectors.Clear();
            AssetBundleCollectorSettingData.CreateCollector(group,new AssetBundleCollector
            {
                CollectPath=Folder,CollectorGUID=AssetDatabase.AssetPathToGUID(Folder),
                AddressRuleName=nameof(HelpImageRule),PackRuleName=nameof(PackSeparately)
            });
        }
    }
}
