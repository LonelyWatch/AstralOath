using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class SkillEffectPanel : UIBaseView
    {
        public override string PrefabPath => "common/skill-effect-panel";
        internal RectTransform Frame => (RectTransform)Root.transform;
        internal Image Background => Bindings.Require<Image>("background");
        internal Image Icon => Bindings.Require<Image>("icon");
        internal GameText Title => Bindings.Require<GameText>("title");
        internal GameText Description => Bindings.Require<GameText>("description");
        public override void Validate() => _ = (Background, Icon, Title, Description);
    }
}
