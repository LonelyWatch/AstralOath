using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Shared.Battle;

namespace AstralOath.Client.BattleScene
{
    // Authority may publish the final snapshot before its preceding skill/death animation finishes.
    // Active units change only at their presented event; historical identities remain usable as status sources.
    internal sealed class BattlePresentationRoster
    {
        readonly Dictionary<string,BattleUnitSnapshot> known=new Dictionary<string,BattleUnitSnapshot>(StringComparer.Ordinal);
        BattleUnitSnapshot[] active;
        internal IReadOnlyList<BattleUnitSnapshot> ActiveUnits=>active;
        // source 为施法方，present 查询当前演出中的存活状态。返回当前波次敌方编号，包含抵抗和免疫者。
        internal IEnumerable<string> AreaDebuffTargets(BattleSide source, Func<string, bool> present)
        {
            foreach (var unit in active)
                if (unit.Slot.Side != source && present(unit.InstanceId))
                    yield return unit.InstanceId;
        }
        internal BattlePresentationRoster(BattleSnapshot opening)=>Reset(opening);
        internal void Observe(BattleSnapshot snapshot)
        {
            if(snapshot==null)throw new ArgumentNullException(nameof(snapshot));
            foreach(var unit in snapshot.Units)known[unit.InstanceId]=unit;
        }
        internal BattleUnitSnapshot Find(string instanceId)=>instanceId!=null && known.TryGetValue(instanceId,out var unit)?unit:null;
        internal void Reset(BattleSnapshot snapshot)
        {
            Observe(snapshot);active=snapshot.Units.ToArray();
        }
        internal void StartWave(BattleFlowEvent item)
        {
            if(item?.Kind!=BattleFlowEventKind.WaveStarted || item.Wave==null || item.WaveUnits==null)
                throw new ArgumentException("A complete presented wave event is required.",nameof(item));
            active=item.WaveUnits.ToArray();foreach(var unit in active)known[unit.InstanceId]=unit;
        }
        internal void AddUnit(BattleFlowEvent item)
        {
            if(item?.Kind!=BattleFlowEventKind.UnitAdded || item.AddedUnit==null)
                throw new ArgumentException("A complete joined unit event is required.",nameof(item));
            var added=item.AddedUnit;known[added.InstanceId]=added;
            active=active.Where(unit=>!unit.Slot.Equals(added.Slot)).Concat(new[]{added}).ToArray();
        }
    }
}
