using System;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;

namespace AstralOath.Client.Shop
{
    public sealed class ShopWindow : UIBaseView
    {
        public const string Address = "shop/window";
        public override string PrefabPath => Address;
        internal T Get<T>(string key) where T : UnityEngine.Object => Bindings.Require<T>(key);

        public Sprite ArtFor(ShopOfferDto offer) => ArtFor(Bindings,offer);

        public static Sprite ArtFor(BindingMap map,ShopOfferDto offer)
        {
            // Catalog artwork is keyed by icon. Legacy arena, wallet and crystal
            // offers have individual product images distinct from their tokens.
            if(!string.IsNullOrEmpty(offer.icon))
            {
                var image=map.Require<GameObject>("catalogArt").transform.Find(NodeLabel.Format(offer.icon));
                if(image)return image.GetComponent<Image>().sprite;
            }
            return map.Require<Image>("art."+offer.id).sprite;
        }
        public override void Validate()
        {
            _ = Get<GameButton>("back");
            _ = Get<ScrollRect>("list");
            _ = Get<BindingMap>("item");
            _ = Get<BindingMap>("confirmation");
        }
    }

    [Serializable, Preserve] public sealed class ShopPageDto
    {
        public long balance;
        public int rank;
        public string revision, category, serverTimeUtc;
        public ShopCurrencyDto[] currencies;
        public ShopOfferDto[] offers;
    }
    [Serializable, Preserve] public sealed class ShopOfferDto
    {
        public string id, name, material, period;
        public string currency, description, icon, payment, displayPrice;
        public string artifactId, endsAtUtc;
        public ShopRewardDto[] extraRewards;
        public int requiredRank, durationDays;
        public bool rankLocked;
        public string[] entries;
        public int quantity, price, limit, remaining, owned, maxQuantity, bonusQuantity;
    }
}
