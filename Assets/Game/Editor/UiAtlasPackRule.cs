using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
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
            var paths = AssetDatabase.FindAssets("t:SpriteAtlas", new[] { "Assets/Game" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path.Contains("/Res/Atlas/") && path.EndsWith(".spriteatlasv2", StringComparison.Ordinal))
                .OrderBy(path => path, StringComparer.Ordinal);

            foreach (string atlas in paths)
            {
                string bundle = Path.ChangeExtension(atlas, null);
                group.Collectors.Add(Collector(atlas, bundle, ECollectorType.StaticAssetCollector));
                foreach (string source in AssetDatabase.GetDependencies(atlas, false).OrderBy(path => path, StringComparer.Ordinal))
                {
                    if (!AssetDatabase.LoadAssetAtPath<Sprite>(source)) continue;
                    if (!ownership.TryAdd(source, atlas))
                        throw new InvalidDataException($"Sprite {source} is packed in both {ownership[source]} and {atlas}.");
                    // A view already depends on the Sprite. Keeping it in the atlas bundle carries that
                    // dependency into YooAsset's asset-level manifest and binds the packed texture in Player.
                    group.Collectors.Add(Collector(source, bundle, ECollectorType.DependAssetCollector));
                }
            }

            return group;
        }

        private static AssetBundleCollector Collector(string path, string bundle, ECollectorType type) =>
            new AssetBundleCollector
            {
                CollectPath = path,
                CollectorGUID = AssetDatabase.AssetPathToGUID(path),
                CollectorType = type,
                PackRuleName = nameof(UiAtlasPackRule),
                UserData = bundle
            };
    }
}
