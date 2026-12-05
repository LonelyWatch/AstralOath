using System;
using System.Collections.Generic;
using System.Linq;

namespace AstralOath.Shared.Battle
{
    // The authority supplies the frozen profile. Seasonal values are not implicit engine defaults.
    public sealed class BattleFrenzyRules
    {
        public BattleFrenzyRules(string id, IEnumerable<BattleFrenzyStage> stages)
        {
            Id = BattleUnitDefinition.RequireKey(id, nameof(id));
            if (stages == null) throw new ArgumentNullException(nameof(stages));
            BattleFrenzyStage[] copy = stages.ToArray();
            if (copy.Length == 0) throw new ArgumentException("Frenzy requires at least one stage.", nameof(stages));
            int previousThreshold = 0;
            for (int i = 0; i < copy.Length; i++)
            {
                BattleFrenzyStage stage = copy[i];
                if (stage == null || stage.Stage != i + 1 || stage.CompletedTurnThreshold <= previousThreshold)
                    throw new ArgumentException("Frenzy stages must be consecutive with increasing turn thresholds.", nameof(stages));
                previousThreshold = stage.CompletedTurnThreshold;
            }
            Stages = Array.AsReadOnly(copy);
        }

        public string Id { get; }
        public IReadOnlyList<BattleFrenzyStage> Stages { get; }

        public BattleFrenzyStage GetStage(int completedTurns)
        {
            if (completedTurns < 0) throw new ArgumentOutOfRangeException(nameof(completedTurns));
            BattleFrenzyStage current = BattleFrenzyStage.Inactive;
            foreach (BattleFrenzyStage stage in Stages)
            {
                if (completedTurns < stage.CompletedTurnThreshold) break;
                current = stage;
            }
            return current;
        }

        public BattleFrenzyStage GetNextStage(int completedTurns)
        {
            if (completedTurns < 0) throw new ArgumentOutOfRangeException(nameof(completedTurns));
            return Stages.FirstOrDefault(stage => stage.CompletedTurnThreshold > completedTurns);
        }
    }
}
