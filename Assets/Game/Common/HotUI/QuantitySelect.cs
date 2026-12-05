using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class QuantitySelect : UIBaseView
    {
        public override string PrefabPath => "common/quantity-select";
        public QuantitySelect() { }
        public QuantitySelect(BindingMap map) => BindTo(map.gameObject);
        internal T Get<T>(string key) where T : Object => Bindings.Require<T>(key);

        public override void Validate()
        {
            foreach (string key in new[] { "minimum", "minus", "plus", "maximum" })
            {
                Get<GameButton>(key);
                Get<GameText>(key + "Label");
            }
            Get<Slider>("slider");
            Get<GameText>("count");
        }
    }
}
