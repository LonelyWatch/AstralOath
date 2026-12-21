using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Shop
{
    public sealed class ShopGrant
    {
        public ShopReceiptDto Receipt { get; }
        public Sprite Icon { get; }
        public string Resource { get; }
        public string OfferId { get; }
        public string IconId { get; }
        public string ArtifactId { get; }
        public long Quantity { get; }
        public string Kind { get; }
        public string Name { get; }

        internal ShopGrant(ShopReceiptDto receipt, ShopOfferDto quote, Sprite icon, ILocaleService locale)
        {
            Receipt = receipt;
            Icon = icon;
            Resource = quote.material;
            OfferId = quote.id;
            IconId = quote.icon;
            ArtifactId = quote.artifactId;
            long granted = 0;
            if(receipt.rewards != null)
                foreach(var item in receipt.rewards)
                    if(item.id == Resource)granted += item.quantity;
            Quantity = granted > 0 ? granted : (long)quote.quantity * receipt.quantity + quote.bonusQuantity;
            Kind = locale.Resolve(ShopWindow.SeasonSlot(OfferId)>=0 ? "shop.season.gear" :
                string.IsNullOrEmpty(ArtifactId) ? ShopPurchaseBinder.KindKey(quote.material) : "commerce.kind.artifact");
            Name = quote.material == "energy" || quote.material == "flags"
                ? locale.Resolve("commerce.item." + quote.material) : quote.name;
        }
    }
}
