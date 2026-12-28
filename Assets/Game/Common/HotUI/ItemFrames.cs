using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    // item_token / item_material grade selects the backing image, independently of stack size.
    // Resolve stable product IDs first. Some older presentations supply only the original icon.
    public static class ItemFrames
    {
        public static Sprite Resolve(BindingMap art, string id, Sprite icon = null) =>
            art.Require<Image>("rewardGrade" + Grade(string.IsNullOrEmpty(id) && icon ? icon.name : id)).sprite;

        // 根据物品、图标或精灵标识 id（string）匹配背景。返回 int 品质等级，未登记的物品使用 1 级背景。
        public static int Grade(string id) => id switch
        {
            "lesserCharm" or "ma_est2f" or "ma_est2e" or "ma_est2j" or "ma_elemental_1" or
                "ma_m8021" => 2,
            "skystones" or "to_crystal" or "to_paidcrystal" or "token_crystal" or "Skystones" or
                "TokenCrystal" or "ToCrystal" or "bookmarks" or "epicBookmarks" or "token_ticket_rare" or
                "to_ticketrare" or "TokenTicketRare" or "ToCovenant" or "ToEpic" or "leif" or "TokenLight" or
                "powder" or "silverTransmitStones" or "ma_moragora1" or "ma_elemental_2" or "ma_m8031" or "imprintIlyos" => 3,
            "mysticMedals" or "to_mystic" or "to_ticketspecial" or "token_ticket_special" or
                "ToMystic" or "TokenTicketSpecial" or "greaterCharm" or "ma_est4f" or "ma_est4e" or
                "ma_est4j" or "ma_elemental_3" or "heroTicket45" or "sp_herobox_3" or "sp_artibox_3" or "bottle" or "imprintWorld" => 4,
            "galaxyBookmarks" or "to_ticketmoon" or "token_ticket_moon" or "ToGalaxy" or "TokenTicketMoon" or
                "goldTransmitStones" or "ToGoldtransmit" or "TokenHero2" or "epicCharm" or "ma_est6f" or
                "ma_est6e" or "ma_est6j" or "heroTicket5" or "artifactTicket5" or "rookie_hero_choice" or
                "moonlight_hero_choice" or "sp_heromselect_3" or "SpHeromselect3" or
                "ma_gradejump_1" or "ma_awakenjump_1" or "reforge_crystal" or "ReforgeCrystal" or "imprintSlate" or
                "potentialShard" or "ma_devotion1" => 5,
            _ => 1
        };
    }
}
