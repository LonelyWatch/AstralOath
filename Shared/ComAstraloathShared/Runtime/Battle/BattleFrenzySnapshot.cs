using System;

namespace AstralOath.Shared.Battle
{
    public sealed class BattleFrenzySnapshot
    {
        internal BattleFrenzySnapshot(BattleFrenzyRules rules, int completedTurns)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            ProfileId = rules.Id;
            CompletedTurns = completedTurns;
            Stage = rules.GetStage(completedTurns);
            NextStage = rules.GetNextStage(completedTurns);
        }

        internal BattleFrenzySnapshot(string profileId,int completedTurns,BattleFrenzyStage stage,BattleFrenzyStage next)
        {
            ProfileId=BattleUnitDefinition.RequireKey(profileId,nameof(profileId));
            if(completedTurns<0)throw new ArgumentOutOfRangeException(nameof(completedTurns));
            if(stage==null||stage.CompletedTurnThreshold>completedTurns)throw new ArgumentException("Frenzy stage is ahead of completed turns.",nameof(stage));
            if(next!=null&&(next.Stage!=stage.Stage+1||next.CompletedTurnThreshold<=completedTurns))throw new ArgumentException("Frenzy next stage is inconsistent.",nameof(next));
            CompletedTurns=completedTurns;Stage=stage;NextStage=next;
        }

        public string ProfileId { get; }
        public int CompletedTurns { get; }
        public BattleFrenzyStage Stage { get; }
        public BattleFrenzyStage NextStage { get; }
        public int? TurnsUntilNextStage => NextStage == null ? (int?)null :
            NextStage.CompletedTurnThreshold - CompletedTurns;
    }
}
