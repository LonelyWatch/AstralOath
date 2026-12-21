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
        internal GameText SeasonLabel => Get<GameObject>("seasonLabel").GetComponentInChildren<GameText>(true);
        internal GameText SeasonNote => Get<GameObject>("seasonNote").GetComponentInChildren<GameText>(true);

        public Sprite ArtFor(ShopOfferDto offer) => ArtFor(Bindings,offer);

        public static Sprite ArtFor(BindingMap map,ShopOfferDto offer)
        {
            int slot=SeasonSlot(offer.id);
            if(slot>=0)return SpeedArt(map).Require<Image>("slot"+slot).sprite;
            if(offer.id==SeasonBox)return map.Require<Image>("art.season6").sprite;
            // Catalog artwork is keyed by icon. Legacy arena, wallet and crystal
            // offers have individual product images distinct from their tokens.
            if(!string.IsNullOrEmpty(offer.icon))
            {
                var image=map.Require<GameObject>("catalogArt").transform.Find(NodeLabel.Format(offer.icon));
                if(image)return image.GetComponent<Image>().sprite;
            }
            return map.Require<Image>("art."+offer.id).sprite;
        }
        // These are prefab library keys. The speed chest and Arena026 sprites
        // stay in their original bindings regardless of the live season number.
        internal const string SeasonBox = "s1_speed";
        internal BindingMap SpeedStock => SpeedArt(Bindings);
        static BindingMap SpeedArt(BindingMap map) =>
            map.Require<BindingMap>("seasonDirectory").Require<BindingMap>("season6");
        internal static int SeasonSlot(string id) => id switch
        {
            "s1_speed_w"=>0, "s1_speed_h"=>1, "s1_speed_a"=>2,
            "s1_speed_n"=>3, "s1_speed_r"=>4, "s1_speed_b"=>5, _=>-1
        };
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
    [Serializable, Preserve] public sealed class ShopEquipmentDto
    {
        public string templateId, slot, setId, grade;
        public int itemLevel, enhanceLevel;
        public Stat mainStat;
        public Stat[] substats;

        [Serializable, Preserve] public sealed class Stat
        {
            public string kind;
            public int value, enhancementCount;
            public bool enhancementCountKnown;
        }
    }

    public interface IShopEquipmentPreview
    {
        void Show(ShopEquipmentDto equipment, RectTransform origin, bool held);
        void Hide();
    }

    [Serializable, Preserve] public sealed class ShopOfferDto
    {
        public string id, name, material, period;
        public string currency, description, icon, payment, displayPrice;
        public string artifactId, endsAtUtc;
        public ShopEquipmentDto equipment;
        public ShopRewardDto[] extraRewards;
        public int requiredRank, durationDays;
        public bool rankLocked;
        public string[] entries;
        public int quantity, price, listPrice, limit, remaining, owned, maxQuantity, bonusQuantity;
    }
}
