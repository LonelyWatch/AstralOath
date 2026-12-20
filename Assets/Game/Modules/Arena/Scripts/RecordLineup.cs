using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace AstralOath.Client.Arena
{
    public readonly struct RecordSlot
    {
        public string HeroId { get; }
        public bool Banned { get; }
        public JObject Unit { get; }
        public int Level { get; }
        public int Stars { get; }
        public int Awakenings { get; }

        internal RecordSlot(string heroId, JObject unit, JObject profile)
        {
            HeroId = heroId;
            Unit = unit;
            Banned = heroId != null && unit == null;
            Level = (int?)unit?["level"] ?? (int?)profile?["level"] ?? 0;
            Stars = (int?)profile?["stars"] ?? 0;
            Awakenings = (int?)profile?["awakenings"] ?? 0;
        }
    }

    public static class RecordLineup
    {
        private const int ActiveCount = 4;
        private const int PickCount = ActiveCount + 1;

        private static string Seat(int side) => side switch
        {
            0 => "host",
            1 => "guest",
            _ => throw new ArgumentOutOfRangeException(nameof(side))
        };

        private static JObject Draft(JObject detail) => (string)detail["record"]["mode"] == "arena"
            ? detail["configuration"]?["formation"] as JObject : null;

        public static int? FirstPick(JObject detail) => (string)Draft(detail)?["firstPick"] switch
        {
            "host" => 0,
            "guest" => 1,
            _ => null
        };

        public static string[] Prebans(JObject detail, int side)
        {
            var seat = Seat(side);
            if (Draft(detail)?[seat + "Prebans"] is not JArray ids || ids.Count > 3)
                return Array.Empty<string>();
            return ids.Where(id => id.Type == JTokenType.String).Select(id => (string)id)
                .Where(id => !string.IsNullOrEmpty(id)).ToArray();
        }

        public static RecordSlot[] Read(JObject detail, int side)
        {
            var seat = Seat(side);
            var formation = Draft(detail);
            var active = new RecordSlot[PickCount];
            int ordinal = 0;
            foreach (var unit in ((JArray)detail["result"]["units"]).OfType<JObject>())
            {
                var slot = unit["slot"];
                if ((int)slot["side"] != side) continue;
                ordinal++;
                int position = (int?)slot["position"] ?? ordinal;
                if (position < 1 || position > ActiveCount) continue;
                string heroId = (string)unit["definitionId"];
                active[position - 1] = new RecordSlot(heroId, unit, Profile(detail, side, position, heroId));
            }

            // Resolve grades using each original combat slot before packing the display rows.
            int count = 0;
            for (int i = 0; i < ActiveCount; i++)
                if (active[i].Unit != null) active[count++] = active[i];
            Array.Clear(active, count, active.Length - count);

            // Never infer a ban from a missing unit. Old tapes and fixed defenses contain only combat slots.
            if (formation?[seat + "Picks"] is not JArray picks || picks.Count != PickCount ||
                formation[seat + "BannedHeroId"]?.Type != JTokenType.String) return active;
            var banned = (string)formation[seat + "BannedHeroId"];
            var ids = picks.Select(p => p.Type == JTokenType.String ? (string)p : null).ToArray();
            if (ids.Any(string.IsNullOrEmpty) || ids.Distinct(StringComparer.Ordinal).Count() != PickCount ||
                !ids.Contains(banned) || active.Any(s => s.HeroId == banned)) return active;

            var lineup = new RecordSlot[PickCount];
            for (int index = 0; index < PickCount; index++)
            {
                string id = ids[index];
                lineup[index] = id == banned ? new RecordSlot(id, null, Profile(detail, side, 0, id))
                    : active.FirstOrDefault(s => s.HeroId == id);
                if (lineup[index].HeroId == null) return active;
            }
            return lineup;
        }

        private static JObject Profile(JObject detail, int side, int position, string id)
        {
            var config = detail["configuration"] as JObject;
            if ((string)detail["record"]["mode"] == "arena")
                return (config?["catalog"]?["heroes"] as JArray)?.OfType<JObject>()
                    .FirstOrDefault(hero => (string)hero["id"] == id);

            // Owned copies can have different grades even when their template IDs are identical.
            var formation = config?["formation"] as JObject;
            if (side == 0)
                return (formation?["allies"] as JArray)?.OfType<JObject>()
                    .FirstOrDefault(hero => (int?)hero["slot"] == position && (string)hero["heroId"] == id);
            if ((string)detail["record"]["mode"] != "tower" ||
                formation?["defense"]?["defenders"] is not JArray defenders || position > defenders.Count)
                return null;
            var defender = defenders[position - 1] as JObject;
            return (string)defender?["heroId"] == id ? defender : null;
        }
    }
}
