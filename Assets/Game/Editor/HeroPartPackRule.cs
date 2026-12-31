using System;
using System.IO;
using YooAsset.Editor;

namespace AstralOath.Editor
{
    public sealed class HeroPartPackRule : IPackRule
    {
        // data 包含角色目录与实际资源路径。按角色和用途返回稳定包名，避免改动作时间轴连带大量图片。
        public PackRuleResult GetPackRuleResult(PackRuleData data)
        {
            string relative = data.AssetPath.Substring(data.CollectPath.Length + 1);
            var segments = relative.Split('/');
            if (segments.Length < 2) throw new InvalidDataException("Unexpected character source: " + relative);
            string part = "Effects";
            if (segments.Length >= 4 && (segments[1].Equals("Animations",StringComparison.OrdinalIgnoreCase) ||
                segments[1].Equals("Atlas",StringComparison.OrdinalIgnoreCase) || segments[1].Equals("Textures",StringComparison.OrdinalIgnoreCase)))
            {
                if (segments[2].Equals("Model",StringComparison.OrdinalIgnoreCase)) part = "Model";
                if (segments[2].Equals("Portrait",StringComparison.OrdinalIgnoreCase)) part = "Portrait";
            }
            if (segments.Length >= 3)
            {
                bool cut = segments[1] == "Effects" && segments[2] == "Cut";
                if (cut) part = "Cut";
                if (segments[1] == "Configs" ||
                    data.AssetPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                    (segments[1] == "Effects" || segments[1] == "Animations" && segments[2] == "Camera"))
                    part = "Timeline";
            }
            return new PackRuleResult(data.CollectPath + "/" + segments[0] + "/" + part, DefaultPackRule.AssetBundleFileExtension);
        }
    }
}
