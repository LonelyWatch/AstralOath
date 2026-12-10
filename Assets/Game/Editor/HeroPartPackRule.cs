using System;
using System.IO;
using YooAsset.Editor;

namespace AstralOath.Editor
{
    public sealed class HeroPartPackRule : IPackRule
    {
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
            return new PackRuleResult(data.CollectPath + "/" + segments[0] + "/" + part, DefaultPackRule.AssetBundleFileExtension);
        }
    }
}
