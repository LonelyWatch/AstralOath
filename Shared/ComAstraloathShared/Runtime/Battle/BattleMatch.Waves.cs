using System;
using System.Collections.Generic;
using System.Linq;

namespace AstralOath.Shared.Battle
{
    public sealed partial class BattleMatch
    {
        private BattleWaveDefinition[] waves;
        private int waveIndex;
        private ulong spawnOrdinal;
        private bool HasNextWave => waves != null && waveIndex + 1 < waves.Length;

        // Only the authored bosses decide a boss wave. An escort or a summoned
        // replacement must not force another turn or produce a fictitious kill.
        private bool DefeatedWaveBosses()
        {
            if (waves == null || !waves[waveIndex].IsBoss) return false;
            bool found = false;
            foreach (var enemy in waves[waveIndex].Enemies)
            {
                if (enemy.MonsterRank != MonsterRank.Boss) continue;
                if (byId[enemy.InstanceId].Health > 0) return false;
                found = true;
            }
            return found;
        }

        private void InitializeWaves(IReadOnlyList<BattleWaveDefinition> definitions)
        {
            if (definitions == null) return;
            if (rules.Mode != BattleMode.Pve || definitions.Count < 1 || definitions.Count > BattleWaveDefinition.MaximumWaves ||
                definitions.Any(wave => wave == null) || definitions.Select(wave => wave.Id).Distinct(StringComparer.Ordinal).Count() != definitions.Count)
                throw new ArgumentException("Only a bounded PvE encounter may define ordered waves.", nameof(definitions));
            waves = definitions.Select(wave => new BattleWaveDefinition(wave.Id, wave.Enemies, wave.IsBoss)).ToArray();
            var first = units.Where(unit => unit.Unit.Slot.Side == BattleSide.Enemy).Select(unit => unit.Unit).ToArray();
            if (first.Length != waves[0].Enemies.Count || first.Any(unit =>
                !waves[0].Enemies.Any(enemy => SameInitialMonster(unit, enemy))))
                throw new ArgumentException("The initial formation must match the first wave.", nameof(definitions));
            var identities = new HashSet<string>(units.Where(unit => unit.Unit.Slot.Side == BattleSide.Ally).Select(unit => unit.Id), StringComparer.Ordinal);
            foreach (var enemy in waves.SelectMany(wave => wave.Enemies))
                if (!identities.Add(enemy.InstanceId)) throw new ArgumentException("Wave unit identities must be unique for the encounter.", nameof(definitions));
        }

        private static bool SameInitialMonster(BattleUnit one, BattleUnit two) =>
            one.InstanceId == two.InstanceId && one.Slot.Equals(two.Slot) && one.Definition.Id == two.Definition.Id &&
            one.Definition.NameKey == two.Definition.NameKey && one.Definition.Element == two.Definition.Element &&
            one.Form.Id == two.Form.Id && one.Form.PresentationId == two.Form.PresentationId &&
            one.Form.SkillIds.SequenceEqual(two.Form.SkillIds) && one.Form.HiddenSkillIds.SequenceEqual(two.Form.HiddenSkillIds) &&
            one.Level == two.Level && one.MonsterRank == two.MonsterRank && one.CurrentHealth == two.CurrentHealth &&
            one.Stats.Attack == two.Stats.Attack && one.Stats.MaxHealth == two.Stats.MaxHealth &&
            one.Stats.Defense == two.Stats.Defense && one.Stats.Speed == two.Stats.Speed &&
            one.Stats.CritChanceBp == two.Stats.CritChanceBp && one.Stats.CritDamageBp == two.Stats.CritDamageBp &&
            one.Stats.EffectivenessBp == two.Stats.EffectivenessBp && one.Stats.EffectResistanceBp == two.Stats.EffectResistanceBp;

        private BattleWaveSnapshot CaptureWave() => waves == null ? null :
            new BattleWaveSnapshot(waveIndex + 1, waves.Length, waves[waveIndex].Id, waves[waveIndex].IsBoss);

        private State NewMonster(BattleUnit unit)
        {
            if (byId.ContainsKey(unit.InstanceId)) throw new InvalidOperationException("A unit identity cannot be reused in the same battle.");
            var state = new State(unit, 0) { Frenzy = CaptureFrenzy()?.Stage };
            byId.Add(state.Id, state);
            return state;
        }

        private void BeginNextWave(List<BattleFlowEvent> events)
        {
            foreach (var ally in units.Where(unit => unit.Unit.Slot.Side == BattleSide.Ally && unit.Health > 0))
                foreach (var status in ally.Statuses.ToArray())
                    if (status.RemainingTurns > 0 && (!BattleSkillResolver.IsIntrinsicStatus(status.Kind) ||
                        status.Kind == BattleStatusKind.CriticalCharge) &&
                        status.Kind != BattleStatusKind.SpiritlordProtection && status.Kind != BattleStatusKind.SkillNullifier &&
                        status.Kind != BattleStatusKind.MagicBarrier && status.Kind != BattleStatusKind.WeaknessExploit &&
                        status.Kind != BattleStatusKind.Torrent)
                        DecreaseStatusDuration(ally, status, events);
            waveIndex++;
            // Keep health, death, cooldowns, souls and contribution in one continuous encounter.
            // Retired enemies remain in byId for periodic status/event source attribution, never as active targets.
            units = units.Where(unit => unit.Unit.Slot.Side == BattleSide.Ally)
                .Concat(waves[waveIndex].Enemies.Select(NewMonster)).ToArray();
            actor = null;
            extraTurn = null;
            // A dedicated per-wave deterministic stream does not depend on wall time or old CR.
            var random = new BattleRandom(unchecked(seed ^ (ulong)waveIndex * 0xA24BAED4963EE407UL));
            foreach (var unit in units)
                unit.Readiness = unit.Health > 0 && rules.OpeningReadinessMaxBp > 0
                    ? (int)(random.NextUInt64() % (ulong)(rules.OpeningReadinessMaxBp + 1)) : 0;
            Emit(events, BattleFlowEventKind.WaveStarted, amount: waveIndex + 1, wave: CaptureWave(),
                waveUnits: units.Select(unit => unit.Snapshot()).ToArray());
            if (resolver is IBattleWaveLifecycleResolver lifecycle)
                ApplyLifecycle(lifecycle.WaveStart(Capture(), random), events);
        }

        private void AddSummonedMonster(BattleChange change, List<BattleFlowEvent> events)
        {
            var source = byId[change.SourceId];
            int slot = Enumerable.Range(1, BattleSlot.PositionsPerSide).FirstOrDefault(position =>
                !units.Any(unit => unit.Health > 0 && unit.Unit.Slot.Side == source.Unit.Slot.Side && unit.Unit.Slot.Position == position) &&
                (!change.RequiresDefeatedSlot || units.Any(unit=>unit.Health<=0 && unit.Unit.Slot.Side==source.Unit.Slot.Side && unit.Unit.Slot.Position==position)));
            if (slot == 0) return;
            string instance;
            do { instance = "spawn-" + commandSequence + "-" + (++spawnOrdinal); }
            while (byId.ContainsKey(instance));
            var spawned = NewMonster(BattleUnit.CreateMonster(instance, change.SpawnDefinition,
                new BattleSlot(source.Unit.Slot.Side, slot), change.SpawnLevel, change.SpawnRank, change.SpawnStats));
            units = units.Where(unit => unit.Unit.Slot.Side != source.Unit.Slot.Side || unit.Unit.Slot.Position != slot)
                .Concat(new[] { spawned }).ToArray();
            Emit(events, BattleFlowEventKind.UnitAdded, change.SourceId, instance, addedUnit: spawned.Snapshot());
        }
    }
}
