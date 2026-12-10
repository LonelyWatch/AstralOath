using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using YooAsset.Editor;

namespace AstralOath.Editor
{
    public sealed class HeroUiCollect : IAddressRule
    {
        // Atlas owners reserve UserData for the pack rule. Sprite addresses come from immutable asset GUIDs.
        public string GetAssetAddress(AddressRuleData data) => data.AssetPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            ? "character/ui/sprite/" + AssetDatabase.AssetPathToGUID(data.AssetPath) : data.UserData;

        internal static HashSet<string> SpriteGuids(HeroUiAuthor.Index index) =>
            index.heroes.SelectMany(hero => new[] {hero.detailAddress, hero.wideAddress, hero.cardAddress}
                .Concat(hero.skills.Select(skill => skill.address)))
                .Select(address => address.Substring("character/ui/sprite/".Length)).ToHashSet(StringComparer.Ordinal);

        internal static void Synchronize()
        {
            var index = HeroUiAuthor.ReadIndex();
            var atlas = UiAtlasPackRule.CreateGroup();
            var packed = atlas.Collectors.Select(c => c.CollectorGUID).ToHashSet(StringComparer.Ordinal);
            var group = new AssetBundleCollectorGroup { GroupName = "HeroUi" };
            var byAddress = new Dictionary<string,string>(StringComparer.Ordinal);
            void Add(string path, string address)
            {
                string guid = AssetDatabase.AssetPathToGUID(path);
                if (string.IsNullOrEmpty(guid)) throw new InvalidDataException("Missing asset: " + path);
                if (byAddress.TryGetValue(address, out var prior))
                {
                    if (guid != prior) throw new InvalidDataException("Ambiguous character UI address: " + address);
                    return;
                }
                byAddress.Add(address,guid);
                group.Collectors.Add(new AssetBundleCollector {
                    CollectPath = AssetDatabase.GUIDToAssetPath(guid), CollectorGUID = guid,
                    CollectorType = ECollectorType.MainAssetCollector, AddressRuleName = nameof(HeroUiCollect),
                    PackRuleName = nameof(PackSeparately), UserData = address
                });
            }
            Add(HeroUiAuthor.IndexPath,"character/ui/index");
            foreach (string guid in SpriteGuids(index).OrderBy(g=>g,StringComparer.Ordinal))
                if (!packed.Contains(guid)) Add(AssetDatabase.GUIDToAssetPath(guid), "character/ui/sprite/" + guid);
            foreach (var hero in index.heroes)
            {
                string root = HeroUiAuthor.Characters + hero.id.ToUpperInvariant() + "/Ui/";
                Add(root + "Model.asset",hero.modelAddress);
                Add(root + "Portrait.asset",hero.portraitAddress);
                string name = Path.GetFileName(hero.thumbnailGroupAddress).ToUpperInvariant();
                Add(HeroUiAuthor.Res + "Ui/Thumbs/" + name + ".asset",hero.thumbnailGroupAddress);
            }
            var setting = AssetBundleCollectorSettingData.Setting;
            var package = setting.Packages.Single(p=>p.PackageName=="Foundation");
            foreach (var owned in new[] {group, atlas, HotUpdateBuilder.CreateBattleCharacterDependencies()})
            {
                int slot = package.Groups.FindIndex(g=>g.GroupName==owned.GroupName);
                if (slot < 0) package.Groups.Add(owned);
                else package.Groups[slot] = owned;
            }
            EditorUtility.SetDirty(setting);
            AssetDatabase.SaveAssetIfDirty(setting);
        }
    }
}
