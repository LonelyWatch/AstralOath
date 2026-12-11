using System;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleSkillResolver
    {
        private sealed partial class Execution
        {
            private void SummonOriginalMonster(Unit actor, BattleCatalogData.EffectRow effect)
            {
                if (owner.monsters == null) throw new InvalidOperationException("Monster summon requires a frozen original-monster catalog.");
                if(effect.value!=0&&effect.value!=1)throw new InvalidOperationException("Invalid original monster summon slot policy.");
                var spawn=owner.monsters.CreateSummon(effect.status,actor.Source.Level);
                // Allocation, corpse replacement and deterministic instance identity belong to BattleMatch.
                // The resolver emits the same typed change used by wave creation and replay projection.
                Changes.Add(BattleChange.SpawnMonster(actor.Id,spawn.Definition,spawn.Level,spawn.Rank,spawn.Stats,
                    requiresDefeatedSlot:effect.value==1));
            }
        }
    }
}
