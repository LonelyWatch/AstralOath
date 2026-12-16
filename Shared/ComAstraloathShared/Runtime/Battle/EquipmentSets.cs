using System;
using System.Collections.Generic;

namespace AstralOath.Shared.Battle
{
    // Ordered by the item_set catalog. Random pools and placeholder records are not wearable sets.
    public static class EquipmentSets
    {
        private static readonly Dictionary<string, int> Required = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["attack"] = 4,
            ["health"] = 2,
            ["defense"] = 2,
            ["critical"] = 2,
            ["hit"] = 2,
            ["resistance"] = 2,
            ["speed"] = 4,
            ["destruction"] = 4,
            ["lifesteal"] = 4,
            ["counter"] = 4,
            ["unity"] = 2,
            ["immunity"] = 2,
            ["rage"] = 4,
            ["revenge"] = 4,
            ["injury"] = 4,
            ["penetration"] = 2,
            ["protection"] = 4,
            ["torrent"] = 2,
            ["revenant"] = 4,
            ["riposte"] = 4,
            ["opener"] = 4,
            ["chase"] = 2,
            ["weak"] = 4,
            ["might"] = 2,
        };

        public static IReadOnlyList<string> Ids { get; } = new List<string>(Required.Keys).AsReadOnly();
        internal static int RevengeBonus(bool equipped, int health, int maximum) =>
            equipped ? (int)(5000L * (maximum - health) / maximum) : 0;

        public static bool Contains(string id) => id != null && Required.ContainsKey(id);
        public static int Pieces(string id) => id != null && Required.TryGetValue(id, out int count)
            ? count : throw new ArgumentException("Unknown equipment set.", nameof(id));
    }
}
