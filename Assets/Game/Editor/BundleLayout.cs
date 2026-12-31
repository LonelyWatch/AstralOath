using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using YooAsset.Editor;

namespace AstralOath.Editor
{
    // 只在 Foundation 原生构建期间整理非寻址依赖，不写回作者配置、图集或地址。
    internal sealed class BundleLayout : IDisposable
    {
        private readonly AssetBundleCollectorPackage package;
        private readonly AssetBundleCollectorGroup dependencies = new AssetBundleCollectorGroup { GroupName = "FoundationSharedInputs" };
        private readonly List<AssetBundleCollector> changed = new List<AssetBundleCollector>();

        // package 为本次构建使用的资源包对象，创建尚未安装的临时布局。
        private BundleLayout(AssetBundleCollectorPackage package) => this.package = package;

        // package 为 Foundation 的实际收集配置，返回离开构建作用域时必须释放的临时布局。
        internal static BundleLayout Apply(AssetBundleCollectorPackage package)
        {
            if (package.PackageName != "Foundation") throw new ArgumentException("Expected Foundation.", nameof(package));
            var layout = new BundleLayout(package);
            try
            {
                layout.Install();
                return layout;
            }
            catch
            {
                layout.Dispose();
                throw;
            }
        }

        // 以收集器本身给出的依赖图为准。既有图集、角色立绘和主地址保留唯一归属。无参数、无返回值。
        private void Install()
        {
            foreach (var collector in package.Groups.SelectMany(g => g.Collectors))
            {
                if (collector.CollectorType == ECollectorType.DependAssetCollector &&
                    collector.CollectPath.EndsWith("/CharacterPresentation/Res/Shared", StringComparison.Ordinal) &&
                    collector.PackRuleName == nameof(PackDirectory))
                {
                    changed.Add(collector);
                    collector.PackRuleName = nameof(SharedMediaRule);
                    continue;
                }
                if (collector.CollectorType != ECollectorType.MainAssetCollector ||
                    collector.PackRuleName != nameof(PackDirectory)) continue;
                string path = collector.CollectPath;
                if (!path.EndsWith(".prefab", StringComparison.Ordinal) && !path.EndsWith(".json", StringComparison.Ordinal) &&
                    !path.EndsWith(".asset", StringComparison.Ordinal) &&
                    !path.EndsWith("/Summon/Res/Presentation", StringComparison.Ordinal)) continue;
                changed.Add(collector);
                collector.PackRuleName = nameof(PackSeparately);
            }

            var assets = AssetBundleCollectorSettingData.Setting.BeginCollect(package.PackageName, false, false).CollectAssets;
            var owned = new HashSet<string>(assets.Select(x => x.AssetInfo.AssetPath), StringComparer.Ordinal);
            var paths = assets.Where(x => x.CollectorType != ECollectorType.DependAssetCollector)
                .SelectMany(x => x.DependAssets).Select(x => x.AssetPath).Where(x => !owned.Contains(x))
                .Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal);
            foreach (string path in paths)
            {
                string group = DependencyName(path);
                if (group == null) continue;
                dependencies.Collectors.Add(new AssetBundleCollector
                {
                    CollectPath = path, CollectorGUID = AssetDatabase.AssetPathToGUID(path),
                    CollectorType = ECollectorType.DependAssetCollector, PackRuleName = nameof(UiAtlasPackRule),
                    UserData = "foundation/" + group
                });
            }
            package.Groups.Add(dependencies);
        }

        // path 为 Unity 依赖路径，返回跨窗口稳定的分组名；未命中的资源继续由原主包管理。
        private static string DependencyName(string path)
        {
            const string game = "Assets/Game/";
            const string modules = game + "Modules/";
            if (path.StartsWith(game + "Common/Res/Fonts/", StringComparison.Ordinal) ||
                path.StartsWith("Assets/ThirdParty/Fonts/", StringComparison.Ordinal) ||
                path.StartsWith("Assets/TextMesh Pro/", StringComparison.Ordinal) ||
                path.StartsWith(modules + "Mail/Res/Fonts/", StringComparison.Ordinal))
                return "fonts";
            if (!path.StartsWith(game, StringComparison.Ordinal)) return null;
            string relative = path.Substring(path.StartsWith(modules, StringComparison.Ordinal) ? modules.Length : game.Length);
            string ext = Path.GetExtension(relative);
            string folder = relative.Substring(0, relative.LastIndexOf('/'));
            if (folder.EndsWith("/Configs", StringComparison.Ordinal) && ext == ".json")
                return folder + "/" + Path.GetFileNameWithoutExtension(path);
            if (relative.StartsWith("CharacterPresentation/Res/Monsters/", StringComparison.Ordinal))
            {
                if (relative.Contains("/Graphs/") || relative.Contains("/Effects/") || relative.Contains("/Skeletons/Camera/"))
                    return "monsters/scripts";
                return relative.Contains("/Model/") ? "monsters/actors" : "monsters/effects";
            }
            if (relative.StartsWith("CharacterPresentation/", StringComparison.Ordinal)) return null;
            if (folder == "Home/Res/Textures/Artifacts/Full")
            {
                // 固定分桶，不因增加一张立绘改变其余立绘的分组。
                int bucket = 0;
                foreach (char c in relative) bucket = (bucket * 31 + c) & 15;
                return "artifacts/art" + bucket.ToString("x");
            }
            if (ext == ".prefab") return folder + "/" + Path.GetFileNameWithoutExtension(path);
            if (ext == ".png" || ext == ".jpg" || ext == ".psd" || ext == ".tga") return folder + "/art";
            if (ext == ".json" || ext == ".txt") return folder + "/data";
            if (ext == ".mat" || ext == ".asset" && folder.EndsWith("/Fonts", StringComparison.Ordinal))
                return folder + "/style";
            return null;
        }

        // 无参数和返回值。即使收集或构建失败，也恢复作者配置及先前的图集所有权。
        public void Dispose()
        {
            package.Groups.Remove(dependencies);
            foreach (var collector in changed) collector.PackRuleName = nameof(PackDirectory);
            changed.Clear();
        }
    }
}
