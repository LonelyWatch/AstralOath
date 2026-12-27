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
        internal const string FormationRoot = "Assets/Game/Modules/BattleScene/Res/Formation";

        // 无参数、无返回值。仅同步 Foundation 编队挂件采集组，不重建其他组或 UI。
        public static void SyncFormation()
        {
            var setting = AssetBundleCollectorSettingData.Setting;
            ConfigureFormation(setting.Packages.Single(package => package.PackageName == "Foundation"));
            EditorUtility.SetDirty(setting);
            AssetDatabase.SaveAssetIfDirty(setting);
        }

        // package 为 Foundation 资源包，按角色独立采集待机特效，返回 void。
        private static void ConfigureFormation(AssetBundleCollectorPackage package)
        {
            var group = package.Groups.SingleOrDefault(row => row.GroupName == "FormationEffects")
                ?? AssetBundleCollectorSettingData.CreateGroup(package, "FormationEffects");
            group.Collectors.Clear();
            AssetBundleCollectorSettingData.CreateCollector(group, new AssetBundleCollector
            {
                CollectPath = FormationRoot, CollectorGUID = NameAssetDb.AssetPathToGUID(FormationRoot),
                AddressRuleName = nameof(BattleRosterRule), PackRuleName = nameof(PackSeparately)
            });
        }

        public static void Configure(AssetBundleCollectorPackage package)
        {
            ConfigureFormation(package);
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
        public string GetAssetAddress(AddressRuleData data)
        {
            if (data.AssetPath.StartsWith(BattleRosterCollect.FormationRoot + "/", StringComparison.Ordinal))
                return "battle/formation/" + System.IO.Path.GetFileNameWithoutExtension(data.AssetPath).ToLowerInvariant();
            var addresses = BattleRosterCollect.Addresses();
            return addresses.TryGetValue(AssetNamePaths.Resolve(data.AssetPath), out string address)
                ? address : throw new InvalidOperationException("Unregistered battle roster asset: " + data.AssetPath);
        }
    }
}
