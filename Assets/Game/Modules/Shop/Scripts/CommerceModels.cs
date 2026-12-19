using System;
using UnityEngine.Scripting;

namespace AstralOath.Client.Shop
{
    [Serializable, Preserve]
    public sealed class ShopCurrencyDto
    {
        public string id;
        public long balance, revision;
        public int naturalCap;
    }

    [Serializable, Preserve]
    public sealed class ShopExchangeDto
    {
        public string requestId, offerId, revision;
        public int quantity;
    }

    [Serializable, Preserve]
    public sealed class ShopRewardDto
    {
        public string id;
        public int quantity;
    }

    [Serializable, Preserve]
    public sealed class ShopReceiptDto
    {
        public string requestId, offerId, deliveryId;
        public int quantity;
        public ShopPageDto page;
        public ShopRewardDto[] rewards;
    }
}
