#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using AstralOath.Shared.Battle;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonRosterTests
    {
        const BindingFlags Members=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        static Type Runtime=>Assembly.Load("AstralOath.Client.BattleScene").GetType("AstralOath.Client.BattleScene.BattlePresentationRoster");
        static object New(BattleSnapshot snapshot)
        {
            Assert.That(Runtime,Is.Not.Null,"A queued skill must retain its old combatants until the wave event is presented.");
            return Activator.CreateInstance(Runtime,Members,null,new object[]{snapshot},null);
        }
        static object Call(object target,string name,params object[] args)=>Runtime.GetMethod(name,Members).Invoke(target,args);
        static BattleUnitSnapshot[] Active(object target)=>((System.Collections.Generic.IEnumerable<BattleUnitSnapshot>)Runtime.GetProperty("ActiveUnits",Members).GetValue(target)).ToArray();
        static BattleUnitSnapshot Monster(string id,int slot)=>BattlePresentationWire.Monster(id,
            new MonsterDefinition("preview.slime","battle.preview.slime",BattleElement.Dark,new BattleUnitForm("preview","slime",new[]{BattlePreviewFactory.SlimeSkillId})),
            1,MonsterRank.Normal,new BattleSlot(BattleSide.Enemy,slot),new BattleStats(1,10,0,1,0,15000,0,0),10,0,
            new System.Collections.Generic.Dictionary<string,int>(),Array.Empty<BattleStatusSnapshot>(),0,0,false,false,default);
        static BattleUnitSnapshot Ally()=>BattlePresentationWire.Unit("ally",new BattleCatalogData.HeroRow{id="c1001",nameKey="hero.ras",heroClass="knight"},
            1,BattleElement.Fire,new BattleSlot(BattleSide.Ally,1),new BattleUnitForm("normal","c1001",new[]{"c1001.s1"}),
            new BattleStats(1,10,0,1,0,15000,0,0),10,0,new System.Collections.Generic.Dictionary<string,int>(),Array.Empty<BattleStatusSnapshot>(),0,0,0,false,false,default);
        static BattleSnapshot Frame(int index,string enemy)=>BattlePresentationWire.Snapshot("waves",BattlePreviewFactory.RulesVersion,
            (ulong)index,(ulong)index,index,"ally",BattleOutcome.InProgress,0,0,new[]{Ally(),Monster(enemy,1)},mode:BattleMode.Pve,
            wave:new BattleWaveSnapshot(index,2,index==1?"guards":"boss",index==2));
        static BattleFlowEvent Wave(BattleSnapshot snapshot)=>BattlePresentationWire.Event(2,2,BattleFlowEventKind.WaveStarted,
            null,null,2,null,null,BattleActionOrigin.Primary,null,null,null,null,BattleHitKind.None,null,false,null,null,
            wave:snapshot.Wave,waveUnits:snapshot.Units.ToArray());

        [Test]
        public void PublishingTheNextSnapshotKeepsTheOldCastAvailableUntilItsWaveEvent()
        {
            var first=Frame(1,"guard");var second=Frame(2,"boss");var state=New(first);
            Call(state,"Observe",second);
            Assert.That(((BattleUnitSnapshot)Call(state,"Find","guard")).InstanceId,Is.EqualTo("guard"));
            Assert.That(Active(state).Select(u=>u.InstanceId),Is.EqualTo(new[]{"ally","guard"}));
            Call(state,"StartWave",Wave(second));
            Assert.That(Active(state).Select(u=>u.InstanceId),Is.EqualTo(new[]{"ally","boss"}));
            Assert.That(Call(state,"Find","guard"),Is.Not.Null,"A carried poison source may still refer to a retired enemy.");
        }

        [Test]
        public void AreaDebuffVisualsIncludeResistedEnemiesButExcludeDefeatedAndFutureUnits()
        {
            var first = BattlePresentationWire.Snapshot("waves", BattlePreviewFactory.RulesVersion,
                1, 1, 1, "ally", BattleOutcome.InProgress, 0, 0,
                new[] { Ally(), Monster("affected", 1), Monster("resisted", 2), Monster("dead", 3) },
                mode: BattleMode.Pve, wave: new BattleWaveSnapshot(1, 2, "guards", false));
            var state = New(first);
            Call(state, "Observe", Frame(2, "next-boss"));
            Func<string, bool> present = id => id != "dead";
            var targets = Call(state, "AreaDebuffTargets", BattleSide.Ally, present);
            Assert.That(targets, Is.EquivalentTo(new[] { "affected", "resisted" }));
            Assert.That(Call(state, "AreaDebuffTargets", BattleSide.Enemy, present), Is.EquivalentTo(new[] { "ally" }));
        }

        [Test]
        public void SummonedUnitReplacesOnlyTheOccupiedSlotAndRetainsTheRetiredIdentity()
        {
            var state=New(Frame(1,"guard"));var summoned=Monster("spawn-7-1",1);
            var added=BattlePresentationWire.Event(3,3,BattleFlowEventKind.UnitAdded,"boss",summoned.InstanceId,0,
                null,null,BattleActionOrigin.Primary,null,null,null,null,BattleHitKind.None,null,false,null,null,addedUnit:summoned);
            Call(state,"AddUnit",added);
            Assert.That(Active(state).Select(u=>u.InstanceId),Is.EqualTo(new[]{"ally","spawn-7-1"}));
            Assert.That(Call(state,"Find","guard"),Is.Not.Null);
            Assert.That(Active(state).Select(u=>u.Slot).Distinct().Count(),Is.EqualTo(2));
        }

        [Test]
        public void ReplaySeekRestoresTheSelectedWaveRosterInBothDirections()
        {
            var first=Frame(1,"guard");var second=Frame(2,"boss");var state=New(first);
            Call(state,"Reset",second);Assert.That(Active(state).Select(u=>u.InstanceId),Does.Contain("boss"));
            Call(state,"Reset",first);Assert.That(Active(state).Select(u=>u.InstanceId),Is.EqualTo(new[]{"ally","guard"}));
            Call(state,"Reset",second);Assert.That(Active(state).Select(u=>u.InstanceId),Is.EqualTo(new[]{"ally","boss"}));
        }
    }
}
#endif
