using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class RewardNotice : UIPanelBase
    {
        public const string Address = "common/reward-notice";
        public override string PrefabPath => Address;
        internal BindingMap Map => Bindings;

        public override void Validate()
        {
            Bindings.Require<GameButton>("dismiss").KeepBrightnessOnPress = true;
            Bindings.Require<Image>("banner");
            Bindings.Require<BindingMap>("avatar");
            Bindings.Require<BindingMap>("itemTemplate");
            Bindings.Require<AudioSource>("audio");
            foreach(string key in new[]{"title","message","quantity","progress","progressCaption","closeLabel"})
                Bindings.Require<GameText>(key);
        }
    }
}
