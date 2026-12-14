using System.Linq;

namespace AstralOath.Shared.Battle
{
    // Validates explicit targets. Recipients of area attacks and reactions are resolved by the skill executor.
    internal static class BattleTargeting
    {
        internal static string PrimaryRule(BattleCatalogData.SkillRow skill, BattleUnitSnapshot actor, bool soulBurn) =>
            soulBurn && skill.soulBurnKind == "all_allies" ? "all_allies" :
            soulBurn && skill.soulBurnKind == "all_enemies" ||
            skill.alternatePresentationStatus == nameof(BattleStatusKind.Idol) && skill.target == "one_enemy" &&
                actor.GetStatus(BattleStatusKind.Idol) != null ||
            skill.aoeWhenBuffed && actor.Statuses.Any(status => status.Kind != BattleStatusKind.Idol && !BattleSkillResolver.IsExclusiveTimedStatus(status.Kind) && !BattleSkillResolver.IsHarmful(status.Kind))
                ? "all_enemies" : skill.target;

        internal static BattleUnitSnapshot ActiveProvoker(BattleSnapshot snapshot, BattleUnitSnapshot actor)
        {
            if (actor.GetStatus(BattleStatusKind.RedirectedProvoke) != null)
                return snapshot.Units.Where(unit => unit.IsAlive && unit.Slot.Side != actor.Slot.Side)
                    .OrderByDescending(unit => unit.MaximumHealth).FirstOrDefault();
            var sourceId = actor.GetStatus(BattleStatusKind.Provoke)?.SourceId;
            var source = sourceId == null ? null : snapshot.GetUnit(sourceId);
            return source?.IsAlive == true && source.Slot.Side != actor.Slot.Side ? source : null;
        }

        internal static bool CanSelect(BattleSnapshot snapshot, BattleUnitSnapshot actor, string targetRule, string targetId)
        {
            var selected = string.IsNullOrEmpty(targetId) ? null : snapshot.GetUnit(targetId);
            if (selected == null && !string.IsNullOrEmpty(targetId)) return false;
            return CanSelectUnit(snapshot, actor, targetRule, selected);
        }

        internal static bool CanSelectUnit(BattleSnapshot snapshot, BattleUnitSnapshot actor, string targetRule,
            BattleUnitSnapshot selected)
        {
            var provoker = ActiveProvoker(snapshot, actor);
            if (provoker != null && selected != provoker) return false;

            if (targetRule == "self") return selected == null || selected == actor;

            bool allies = targetRule == "one_ally" || targetRule == "all_allies" ||
                targetRule == "one_other_ally" || targetRule == "one_ally_including_dead";
            bool area = targetRule == "all_enemies" || targetRule == "all_allies";
            if (selected == null) return area;
            if ((!selected.IsAlive && (targetRule != "one_ally_including_dead" || selected.IsExtinct)) ||
                (selected.Slot.Side == actor.Slot.Side) != allies ||
                (targetRule == "one_other_ally" && selected == actor)) return false;
            if (area || allies || provoker != null) return true;
            if (targetRule != "one_enemy" && targetRule != "two_enemies") return false;
            if (!HasPrimaryProtection(selected)) return true;

            // Phantom and Stealth share one protection priority. Protection blocks an explicit
            // target only while a living ally outside that shared class can be selected.
            return !snapshot.Units.Any(unit => unit.IsAlive && unit.Slot.Side == selected.Slot.Side &&
                !HasPrimaryProtection(unit));
        }

        private static bool HasPrimaryProtection(BattleUnitSnapshot unit) =>
            unit.GetStatus(BattleStatusKind.Stealth) != null ||
            (unit.GetStatus(BattleStatusKind.Phantom) != null && unit.GetStatus(BattleStatusKind.Seal) == null);
    }
}
