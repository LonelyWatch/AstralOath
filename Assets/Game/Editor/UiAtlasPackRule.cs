using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using YooAsset.Editor;

namespace AstralOath.Editor
{
    public sealed class UiAtlasPackRule : IPackRule
    {
        public PackRuleResult GetPackRuleResult(PackRuleData data) =>
            new PackRuleResult(data.UserData, DefaultPackRule.AssetBundleFileExtension);

        internal static AssetBundleCollectorGroup CreateGroup()
        {
            var group = new AssetBundleCollectorGroup { GroupName = "UiAtlasDependencies" };
            var ownership = new Dictionary<string, string>(StringComparer.Ordinal);
            // The prior generated group remains installed until this replacement is ready.
            var explicitCollectors = AssetBundleCollectorSettingData.Setting.Packages.Single(package => package.PackageName == "Foundation")
                .Groups.Where(entry => entry.GroupName != group.GroupName).SelectMany(entry => entry.Collectors).ToArray();
            var heroGuids = File.Exists(HeroUiAuthor.IndexPath) ? HeroUiCollect.SpriteGuids(HeroUiAuthor.ReadIndex()) : new HashSet<string>();
            var paths = AssetDatabase.FindAssets("t:SpriteAtlas", new[] { "Assets/Game" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => (path.Contains("/Res/Atlas/") || (path.StartsWith(HeroUiAuthor.Res, StringComparison.Ordinal) && path.Contains("/Ui/Atlas/"))) && path.EndsWith(".spriteatlasv2", StringComparison.Ordinal))
                .OrderBy(path => path, StringComparer.Ordinal);

            foreach (string atlas in paths)
            {
                var sprites=SpriteInputs(atlas).ToArray();
                // A migrated purpose folder can leave a legacy empty atlas asset.
                // Preserve its identity, but do not emit an empty runtime bundle.
                if(sprites.Length==0)continue;
                string bundle = Path.ChangeExtension(atlas, null);
                string guid = AssetDatabase.AssetPathToGUID(atlas);
                var owners = explicitCollectors.Where(item => item.CollectPath == atlas || item.CollectorGUID == guid).ToArray();
                if (owners.Length > 1 || owners.Length == 1 &&
                    (owners[0].CollectPath != atlas || owners[0].CollectorGUID != guid ||
                     owners[0].CollectorType != ECollectorType.MainAssetCollector ||
                     owners[0].PackRuleName != nameof(UiAtlasPackRule) || owners[0].UserData != bundle))
                    throw new InvalidDataException("The explicit atlas owner must be unique and use its canonical atlas bundle: " + atlas);
                if (owners.Length == 0) group.Collectors.Add(Collector(atlas, bundle, ECollectorType.StaticAssetCollector));
                foreach (string source in sprites)
                {
                    if (!ownership.TryAdd(source, atlas))
                        throw new InvalidDataException($"Sprite {source} is packed in both {ownership[source]} and {atlas}.");
                    bool hero = heroGuids.Contains(AssetDatabase.AssetPathToGUID(source)) ||
                        source.StartsWith(HeroUiAuthor.Characters, StringComparison.OrdinalIgnoreCase) &&
                        source.IndexOf("/Ui/List/", StringComparison.OrdinalIgnoreCase) >= 0;
                    var item = Collector(source, bundle, hero ? ECollectorType.MainAssetCollector : ECollectorType.DependAssetCollector);
                    if (hero) item.AddressRuleName = nameof(HeroUiCollect);
                    group.Collectors.Add(item);
                }
            }
            return group;
        }

        private static IEnumerable<string> SpriteInputs(string path)
        {
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
            if (!atlas) throw new InvalidDataException("Missing imported atlas: " + path);
            // V2's direct dependency list may contain the directory rather than every child.
            // Expand its actual packable folders on every build so newly imported sprites get
            // the same atlas bundle as an ordinary view that references them.
            var sources = new HashSet<string>(StringComparer.Ordinal);
            foreach (var packable in atlas.GetPackables())
            {
                string input = AssetDatabase.GetAssetPath(packable);
                if (AssetDatabase.IsValidFolder(input))
                    foreach (string guid in AssetDatabase.FindAssets("t:Sprite", new[] { input })) sources.Add(AssetDatabase.GUIDToAssetPath(guid));
                else sources.Add(input);
            }
            foreach (string dependency in AssetDatabase.GetDependencies(path, false)) sources.Add(dependency);
            return sources.Where(source => AssetDatabase.LoadAssetAtPath<Sprite>(source)).OrderBy(source => source, StringComparer.Ordinal);
        }

        private static AssetBundleCollector Collector(string path, string bundle, ECollectorType type) =>
            new AssetBundleCollector
            {
                CollectPath = path, CollectorGUID = AssetDatabase.AssetPathToGUID(path), CollectorType = type,
                PackRuleName = nameof(UiAtlasPackRule), UserData = bundle
            };
    }
}
