using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using YooAsset.Editor;

namespace AstralOath.Editor
{
    public static class BattleRosterCollect
    {
        public const string IndexPath = "Assets/Game/Modules/BattleScene/Configs/BattleRoster.json";
        internal static Dictionary<string, string> Addresses()
        {
            if (!NameFiles.Exists(IndexPath)) throw new InvalidOperationException("Generate the battle roster before configuring collectors.");
            var root = JObject.Parse(NameFiles.ReadAllText(IndexPath));
            var result = root["heroes"].ToDictionary(row => AssetNamePaths.Resolve((string)row["path"]), row => (string)row["address"], StringComparer.Ordinal);
            result.Add(AssetNamePaths.Resolve((string)root["sharedPath"]), (string)root["sharedAddress"]);
            result.Add(IndexPath, "battle/roster/index");
            return result;
        }
        public static void Configure(AssetBundleCollectorPackage package)
        {
            var entries = Addresses();
            var group = package.Groups.SingleOrDefault(row => row.GroupName == "BattleRoster")
                ?? AssetBundleCollectorSettingData.CreateGroup(package, "BattleRoster");
            group.Collectors.Clear();
            foreach (var row in entries.OrderBy(row => row.Key, StringComparer.Ordinal))
                AssetBundleCollectorSettingData.CreateCollector(group, new AssetBundleCollector
                {
                    CollectPath = row.Key, CollectorGUID = NameAssetDb.AssetPathToGUID(row.Key),
                    AddressRuleName = nameof(BattleRosterRule), PackRuleName = nameof(PackSeparately)
                });
        }
    }
    public sealed class BattleRosterRule : IAddressRule
    {
        private Dictionary<string, string> addresses;
        public string GetAssetAddress(AddressRuleData data)
        {
            addresses ??= BattleRosterCollect.Addresses();
            return addresses.TryGetValue(AssetNamePaths.Resolve(data.AssetPath), out string address)
                ? address : throw new InvalidOperationException("Unregistered battle roster asset: " + data.AssetPath);
        }
    }
}
