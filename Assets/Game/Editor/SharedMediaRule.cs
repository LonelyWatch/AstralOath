using System;
using YooAsset.Editor;

namespace AstralOath.Editor
{
    public sealed class SharedMediaRule : IPackRule
    {
        // data 提供角色共享目录下的实际资源路径。语音、音效按独立音频库打包，其余资源沿用目录归组。
        public PackRuleResult GetPackRuleResult(PackRuleData data)
        {
            IPackRule rule = data.AssetPath.EndsWith(".bytes", StringComparison.OrdinalIgnoreCase) &&
                data.AssetPath.Contains("/Sounds/") ? (IPackRule)new PackSeparately() : new PackDirectory();
            return rule.GetPackRuleResult(data);
        }
    }
}
