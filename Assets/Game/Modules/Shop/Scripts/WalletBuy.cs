using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Shop
{
    public sealed class WalletBuy : UIBaseView
    {
        public const string Address = "shop/wallet-buy";
        public override string PrefabPath => Address;
        public WalletBuy() { }
        public WalletBuy(BindingMap map) => BindTo(map.gameObject);
        internal T Get<T>(string key) where T : Object => Bindings.Require<T>(key);
        public override void Validate()
        {
            foreach (string key in new[] { "cancel", "confirm", "option0", "option1" }) Get<GameButton>(key);
            foreach (string key in new[] { "title", "instruction", "footer", "status", "cancelLabel", "confirmLabel" }) Get<GameText>(key);
            for (int i = 0; i < 2; i++)
            {
                Get<GameObject>("selected" + i);
                foreach (string key in new[] { "cost", "grant", "owned" }) Get<GameText>(key + i);
                Get<Image>("costIcon" + i); Get<Image>("grantIcon" + i);
                Get<Image>("costFrame" + i); Get<Image>("grantFrame" + i);
            }
            foreach (string resource in new[] { "friendship", "skystones", "leaf", "flags", "energy" }) Get<Image>("frame." + resource);
        }
    }
}
