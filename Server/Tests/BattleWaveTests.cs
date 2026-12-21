using System.Reflection;
using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleWaveTests
{
    [Fact]
    public void MonsterPresentationPreservesRegisteredNonSlimeIdentityAndPublicSkills()
    {
        var form=new BattleUnitForm("source-body","source-presentation",new[]{"npc.s1"});
        var definition=new MonsterDefinition("npc.registered","monster.registered.name",BattleElement.Dark,form);
        var unit=BattlePresentationWire.Monster("npc-wave-2",definition,10,MonsterRank.Boss,
            new BattleSlot(BattleSide.Enemy,1),new BattleStats(10,100,2,5),100,0,
            new Dictionary<string,int>(),Array.Empty<BattleStatusSnapshot>(),0,0);
        Assert.Equal(definition.Id,unit.DefinitionId);Assert.Null(unit.Resource);
        Assert.Equal(form.SkillIds,unit.Form.SkillIds);
        Assert.Equal(MonsterRank.Boss,unit.MonsterRank);
    }

    private const string Id="wave-fixture";
    private const uint Version=29;

    [Fact]
    public void IntermediateClearChangesWaveWithoutEndingAndPreservesAllyState()
    {
        var match=TwoWaves();
        var first=Act(match,"enemy-w1",target:"ally");
        int health=first.Snapshot.GetUnit("ally").CurrentHealth;
        // Compare the same cast against a non-cleared single wave: normal TurnEnd cooldown decrement is retained.
        var control=new BattleMatch(Id,Version,73,new BattleFormation([Unit("ally",BattleSide.Ally,1,250,1000),
            Unit("enemy-w1",BattleSide.Enemy,1,20,2000),Unit("spare",BattleSide.Enemy,2,20000,100)]),
            new FixedResolver(),new BattleFlowRules(initialAllySoul:20));
        Act(control,"enemy-w1",target:"ally");
        var sameCast=Act(control,"ally",skill:"burst",target:"enemy-w1");
        Assert.Equal(BattleOutcome.InProgress,sameCast.Snapshot.Outcome);
        Assert.Equal(2,sameCast.Snapshot.GetUnit("ally").Cooldowns["burst"]);
        var next=Act(match,"ally",skill:"burst",target:"enemy-w1");
        Assert.Equal(BattleOutcome.InProgress,next.Snapshot.Outcome);
        Assert.DoesNotContain(next.Events,e=>e.Kind==BattleFlowEventKind.BattleEnded);
        Assert.Equal(2,Wave(next.Snapshot,"Index"));Assert.Equal(2,Wave(next.Snapshot,"Count"));
        Assert.Equal(health,next.Snapshot.GetUnit("ally").CurrentHealth);
        Assert.Equal(sameCast.Snapshot.GetUnit("ally").Cooldowns["burst"],next.Snapshot.GetUnit("ally").Cooldowns["burst"]);
        Assert.Equal(30,next.Snapshot.AllySoul);
        Assert.NotNull(next.Snapshot.GetUnit("enemy-w2"));
        Assert.Null(next.Snapshot.GetUnit("enemy-w1"));
        var changed=Assert.Single(next.Events,e=>e.Kind.ToString()=="WaveStarted");
        Assert.NotNull(changed.GetType().GetProperty("WaveUnits")?.GetValue(changed));
    }

    [Fact]
    public void OnlyLastWaveEndsAndReplayingTheSameCommandsProducesIdenticalTape()
    {
        var original=TwoWaves();var replay=TwoWaves();
        var tape=new List<BattleFlowEvent>(original.OpeningEvents);var replayTape=new List<BattleFlowEvent>(replay.OpeningEvents);
        for(int i=0;i<8 && original.Snapshot.Outcome==BattleOutcome.InProgress;i++)
        {
            var state=original.Snapshot;
            string actor=state.CurrentActorId;
            string target=state.Units.First(u=>u.CurrentHealth>0 && u.Slot.Side!=state.GetUnit(actor).Slot.Side).InstanceId;
            string skill=actor=="ally" && state.LastCommandSequence==1?"burst":"hit";
            var command=Command(original,actor,skill,target);
            var one=original.Submit(command);var two=replay.Submit(command);
            Assert.Equal(BattleCommandStatus.Accepted,one.Status);Assert.Equal(one.Status,two.Status);
            tape.AddRange(one.Events);replayTape.AddRange(two.Events);
            Assert.Equal(JsonSerializer.Serialize(one.Snapshot),JsonSerializer.Serialize(two.Snapshot));
        }
        Assert.Equal(BattleOutcome.AllyVictory,original.Snapshot.Outcome);
        Assert.Equal(2,Wave(original.Snapshot,"Index"));
        Assert.Single(tape,e=>e.Kind==BattleFlowEventKind.BattleEnded);
        Assert.Single(tape,e=>e.Kind.ToString()=="WaveStarted" && e.Amount==2);
        Assert.Equal(JsonSerializer.Serialize(tape),JsonSerializer.Serialize(replayTape));
    }

    [Fact]
    public void BossDefeatClearsFinalWaveWithoutRequiringOrKillingTheEscort()
    {
        var ally = Unit("ally", BattleSide.Ally, 1, 500, 4000);
        var boss = BattleUnit.CreateMonster("boss", Definition(), new BattleSlot(BattleSide.Enemy, 2),
            1, MonsterRank.Boss, new BattleStats(10, 30, 0, 100));
        var escort = Unit("escort", BattleSide.Enemy, 1, 2000, 100);
        var match = Create(ally, new FixedResolver(), [[Unit("wave1", BattleSide.Enemy, 1, 30, 100)], [escort, boss]]);
        Assert.Equal(BattleOutcome.InProgress, Act(match, "ally", target:"wave1").Snapshot.Outcome);
        var command = Command(match, "ally", "hit", "boss");
        var result = match.Submit(command);
        Assert.Equal(BattleOutcome.AllyVictory, result.Snapshot.Outcome);
        Assert.Equal(2000, result.Snapshot.GetUnit("escort").CurrentHealth);
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.BattleEnded);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.TurnStarted);
        Assert.Equal(BattleCommandStatus.Duplicate, match.Submit(command).Status);
    }

    [Fact]
    public void LosingAnEarlierWaveDoesNotAdvanceOrExposeTheLaterBoss()
    {
        var ally=Unit("ally",BattleSide.Ally,1,1,1000);
        var match=Create(ally,new FixedResolver(),[[Unit("enemy-w1",BattleSide.Enemy,1,20,2000)],[Unit("enemy-w2",BattleSide.Enemy,1,20,2000)]]);
        var result=Act(match,"enemy-w1",target:"ally");
        Assert.Equal(BattleOutcome.EnemyVictory,result.Snapshot.Outcome);
        Assert.Equal(1,Wave(result.Snapshot,"Index"));
        Assert.Null(result.Snapshot.GetUnit("enemy-w2"));
        Assert.DoesNotContain(result.Events,e=>e.Kind.ToString()=="WaveStarted");
    }

    [Fact]
    public void SummonsUseFreeSlotsStableUniqueIdsAndDuplicateCommandsDoNotAddAgain()
    {
        var spawn=typeof(BattleChange).GetMethod("SpawnMonster",BindingFlags.Public|BindingFlags.Static);
        Assert.NotNull(spawn);
        var ally=Unit("ally",BattleSide.Ally,1,250,1000);
        var boss=Unit("boss",BattleSide.Enemy,1,2000,2000);
        var occupied=Unit("guard",BattleSide.Enemy,3,20,1000);
        var match=new BattleMatch(Id,Version,73,new BattleFormation([ally,boss,occupied]),new SpawnResolver(spawn!),new BattleFlowRules());
        var command=Command(match,"boss","hit","ally");var result=match.Submit(command);
        Assert.Equal(BattleCommandStatus.Accepted,result.Status);
        var units=result.Snapshot.Units.Where(u=>u.Slot.Side==BattleSide.Enemy).ToArray();
        Assert.Equal(4,units.Length);Assert.Equal(new[]{1,2,3,4},units.Select(u=>u.Slot.Position).Order().ToArray());
        var added=result.Events.Where(e=>e.Kind.ToString()=="UnitAdded").ToArray();Assert.Equal(2,added.Length);
        foreach(var e in added)Assert.NotNull(e.GetType().GetProperty("AddedUnit")?.GetValue(e));
        Assert.Equal(BattleCommandStatus.Duplicate,match.Submit(command).Status);
        Assert.Equal(4,match.Snapshot.Units.Count(u=>u.Slot.Side==BattleSide.Enemy));
        var duplicate=match.Submit(command);Assert.Equal(JsonSerializer.Serialize(result.Snapshot),JsonSerializer.Serialize(duplicate.Snapshot));
    }

    private static BattleMatch TwoWaves()=>Create(Unit("ally",BattleSide.Ally,1,250,1000),new FixedResolver(),
        [[Unit("enemy-w1",BattleSide.Enemy,1,20,2000)],[Unit("enemy-w2",BattleSide.Enemy,1,20,2000)]]);
    private static BattleMatch Create(BattleUnit ally,IBattleActionResolver resolver,BattleUnit[][] groups)
    {
        var waveType=typeof(BattleMatch).Assembly.GetType("AstralOath.Shared.Battle.BattleWaveDefinition");
        Assert.NotNull(waveType);
        var waves=Array.CreateInstance(waveType!,groups.Length);
        for(int i=0;i<groups.Length;i++)waves.SetValue(Activator.CreateInstance(waveType!,new object[]{"wave-"+(i+1),groups[i],i==groups.Length-1}),i);
        var ctor=typeof(BattleMatch).GetConstructors().SingleOrDefault(c=>c.GetParameters().Last().Name=="waves");
        Assert.NotNull(ctor);
        return (BattleMatch)ctor!.Invoke([Id,Version,73UL,new BattleFormation(new[]{ally}.Concat(groups[0])),resolver,new BattleFlowRules(initialAllySoul:20),waves]);
    }
    private static int Wave(BattleSnapshot snapshot,string property)
    {
        var value=snapshot.GetType().GetProperty("Wave")?.GetValue(snapshot);Assert.NotNull(value);
        return (int)value!.GetType().GetProperty(property)!.GetValue(value)!;
    }
    private static BattleUnit Unit(string id,BattleSide side,int slot,int health,int speed)=>BattleUnit.CreateMonster(id,
        Definition(),new BattleSlot(side,slot),1,MonsterRank.Normal,new BattleStats(10,health,0,speed));
    private static MonsterDefinition Definition()=>new("fixture.monster","fixture.monster",BattleElement.Dark,new BattleUnitForm("base","fixture",["hit","burst"]));
    private static BattleSkillCommand Command(BattleMatch match,string actor,string skill,string target)=>new(Id,Version,
        match.Snapshot.LastCommandSequence+1,"command-"+(match.Snapshot.LastCommandSequence+1),actor,skill,target);
    private static BattleCommandResult Act(BattleMatch match,string actor,string skill="hit",string? target=null)=>match.Submit(Command(match,actor,skill,target!));
    private sealed class FixedResolver:IBattleActionResolver
    {
        public bool TryResolve(BattleActionContext context,BattleSkillCommand command,BattleRandom random,out BattleActionResolution resolution)
        {
            var changes=new List<BattleChange>{BattleChange.Damage(command.ActorId,command.TargetId,command.ActorId=="ally"?999:17)};
            if(command.SkillId=="burst")changes.AddRange([BattleChange.Cooldown(command.ActorId,command.ActorId,"burst",3),BattleChange.Soul(command.ActorId,BattleSide.Ally,10)]);
            resolution=new(changes);return true;
        }
    }
    private sealed class SpawnResolver(MethodInfo spawn):IBattleActionResolver
    {
        public bool TryResolve(BattleActionContext context,BattleSkillCommand command,BattleRandom random,out BattleActionResolution resolution)
        {
            var changes=Enumerable.Range(0,4).Select(_=>(BattleChange)spawn.Invoke(null,[command.ActorId,Definition(),1,MonsterRank.Normal,new BattleStats(10,20,0,100),false])!).ToArray();
            resolution=new(changes);return true;
        }
    }
}
