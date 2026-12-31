using System;
using System.Collections.Generic;

namespace AstralOath.Client.Dungeons
{
    public static class DungeonSelection
    {
        public static string[] Categories => new[] { "equipment", "stone", "gold", "penguin", "spirit_flower" };
        // category 为 string 副本分类。返回 string[]，按目录显示顺序列出分类内的独立副本。
        public static string[] Types(string category) => category switch
        {
            "equipment" => new[] { "equipment", "accessory" },
            "stone" => new[] { "equipment_stone", "accessory_stone", "artifact_stone" },
            "gold" => new[] { "gold" }, "penguin" => new[] { "penguin" },
            "spirit_flower" => new[] { "spirit_flower" },
            _ => throw new ArgumentException("Unknown dungeon category.", nameof(category))
        };
        public static bool CanEnter(DungeonStageDto stage, int rank) => stage != null &&
            stage.unlocked && rank >= stage.unlockRank && stage.battleAvailable &&
            (stage.typeId != "equipment" && stage.typeId != "accessory" || stage.equipmentAvailable);
        public static string[] CopySlots(IReadOnlyList<string> slots)
        {
            if (slots == null || slots.Count > 4) throw new ArgumentException("A dungeon squad has four positions.", nameof(slots));
            var copy = new string[4];
            for (int i = 0; i < 4; i++) copy[i] = i < slots.Count ? slots[i] ?? "" : "";
            return copy;
        }
        public static bool IsValid(IReadOnlyList<string> slots, IReadOnlyList<DungeonHeroDto> owned, bool requireAny = true)
        {
            if (slots == null || slots.Count > 4 || owned == null) return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in slots)
            {
                if (string.IsNullOrEmpty(id)) continue;
                DungeonHeroDto hero = null;
                foreach (var candidate in owned) if (candidate.instanceId == id) { hero = candidate; break; }
                if (hero == null || string.IsNullOrEmpty(hero.templateId) || !seen.Add(hero.templateId)) return false;
            }
            return !requireAny || seen.Count > 0;
        }
        public static string[] Assign(IReadOnlyList<string> slots, int position, string instanceId, IReadOnlyList<DungeonHeroDto> owned)
        {
            if (position < 1 || position > 4) throw new ArgumentException("Invalid squad position.", nameof(position));
            var next = AstralOath.Client.Common.FormationSelection.Assign(slots,position,instanceId,id=>
            {
                foreach(var hero in owned)if(hero.instanceId==id)return hero.templateId;
                return null;
            });
            if (!IsValid(next, owned, false)) throw new ArgumentException("Squad heroes must be owned and have distinct templates.", nameof(instanceId));
            return next;
        }
    }
}
