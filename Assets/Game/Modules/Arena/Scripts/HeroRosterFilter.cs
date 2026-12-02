using AstralOath.Client.Common;
using UnityEngine;

namespace AstralOath.Client.Arena
{
    public sealed class HeroRosterFilter : UIBaseView
    {
        public override string PrefabPath => "arena/hero-roster-filter";
        public override void Validate()
        {
            Bindings.Require<GameButton>("close");
            Bindings.Require<RectTransform>("panel");
            Bindings.Require<UnityEngine.UI.Image>("setAllSelected");
            Bindings.Require<UnityEngine.UI.Image>("setBadge");
            Bindings.Require<UnityEngine.UI.Image>("abilityPower");
            Bindings.Require<GameObject>("compactOff");
            Bindings.Require<GameObject>("compactOn");
            foreach(var group in new[] {"element","class","rarity","enhance","weaken","general"})
                Bindings.Require<BindingMap>(group);
            foreach(var group in new[]{"enhance","weaken","general"})
            {
                Bindings.Require<GameText>("effectName_"+group);
                Bindings.Require<UnityEngine.UI.Image>("effectBadge_"+group);
            }
        }
    }
}
