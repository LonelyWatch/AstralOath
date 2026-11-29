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
            foreach(var group in new[] {"element","class","rarity","enhance","weaken","general"})
                Bindings.Require<BindingMap>(group);
        }
    }
}
