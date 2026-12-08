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
        public long Quantity { get; }
        public string Kind { get; }
        public string Name { get; }

        internal ShopGrant(ShopReceiptDto receipt, ShopOfferDto quote, Sprite icon, ILocaleService locale)
        {
            Receipt = receipt;
            Icon = icon;
            Resource = quote.material;
            OfferId = quote.id;
            Quantity = (long)quote.quantity * receipt.quantity;
            Kind = locale.Resolve(ShopPurchaseBinder.KindKey(quote.material));
            Name = quote.material == "energy" || quote.material == "flags"
                ? locale.Resolve("commerce.item." + quote.material) : quote.name;
        }
    }
}
