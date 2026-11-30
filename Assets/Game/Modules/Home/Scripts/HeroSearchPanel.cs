using AstralOath.Client.Common;
using TMPro;

namespace AstralOath.Client.Home
{
    public sealed class HeroSearchPanel : UIPanelBase
    {
        public override string PrefabPath => "home/hero-search-panel";
        public override void Validate()
        {
            Bindings.Require<TMP_InputField>("input");
            foreach(var key in new[] {"dismiss","clear","submit"}) Bindings.Require<GameButton>(key);
        }
    }
}
