using System;
using YooAsset.Editor;

namespace AstralOath.Editor
{
    public sealed class HeroUiFilter : IFilterRule
    {
        public string FindAssetType => EAssetSearchType.All.ToString();
        public bool IsCollectAsset(FilterRuleData data) =>
            data.AssetPath.IndexOf("/Ui/", StringComparison.OrdinalIgnoreCase) < 0;
    }
}
