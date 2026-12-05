using System.Collections.Generic;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleMatch
    {
        private int frenzyCompletedTurns;

        private void InitializeFrenzy()
        {
            if (rules.Frenzy == null) return;
            foreach (State unit in units) unit.Frenzy = rules.Frenzy.GetStage(0);
        }

        // Project policy counts completed actor opportunities, including granted and skipped turns.
        // Follow-up attacks stay inside one resolution and do not call this hook.
        private void CompleteFrenzyTurn(List<BattleFlowEvent> events)
        {
            if (rules.Frenzy == null) return;
            int previous = rules.Frenzy.GetStage(frenzyCompletedTurns).Stage;
            frenzyCompletedTurns++;
            BattleFrenzyStage current = rules.Frenzy.GetStage(frenzyCompletedTurns);
            if (current.Stage != previous)
            {
                foreach (State unit in units)
                {
                    unit.Frenzy = current;
                    unit.Health = System.Math.Min(unit.Health, unit.MaximumHealth);
                }
                Emit(events, BattleFlowEventKind.FrenzyChanged, amount: current.Stage);
            }
        }

        private BattleFrenzySnapshot CaptureFrenzy() => rules.Frenzy == null ? null :
            new BattleFrenzySnapshot(rules.Frenzy, frenzyCompletedTurns);
    }
}
