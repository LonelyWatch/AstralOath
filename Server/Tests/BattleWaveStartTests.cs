#nullable enable
using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleWaveStartTests
{
    private const string Id="wave-start-rules";

    [Fact]
    public void WaveBoundaryDecreasesTimedBuffAndDebuffInstancesAndExpiresOneTurnOnce()
    {
        var match=StateFixture();var result=Clear(match);var wave=Transition(result);
        var ally=wave.WaveUnits!.Single(u=>u.InstanceId=="observer");
        Assert.Equal(1,ally.GetStatus(BattleStatusKind.AttackUp)!.RemainingTurns);
        Assert.Equal(1,ally.GetStatus(BattleStatusKind.DefenseDown)!.RemainingTurns);
        Assert.Null(ally.GetStatus(BattleStatusKind.Barrier));
        Assert.Equal(1,ally.GetStatus(BattleStatusKind.AttackGrowth)!.RemainingTurns);
        Assert.Equal(200,ally.GetStatus(BattleStatusKind.AttackGrowth)!.Strength);
        Assert.NotNull(ally.GetStatus(BattleStatusKind.SkillNullifier));
        Assert.NotNull(ally.GetStatus(BattleStatusKind.MagicBarrier));
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusDurationChanged && e.TargetId=="observer" && e.StatusKind==BattleStatusKind.AttackUp);
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.StatusRemoved && e.TargetId=="observer" && e.StatusKind==BattleStatusKind.Barrier);
    }

    [Fact]
    public void WaveDurationTickDoesNotRunPoisonDamageOrHealing()
    {
        var match=StateFixture();var result=Clear(match);var wave=Transition(result);
        var ally=wave.WaveUnits!.Single(u=>u.InstanceId=="observer");
        Assert.Equal(1000,ally.CurrentHealth);
        Assert.Equal(1,ally.GetStatus(BattleStatusKind.Poison)!.RemainingTurns);
        Assert.Equal(1,ally.GetStatus(BattleStatusKind.ContinuousHealing)!.RemainingTurns);
        Assert.DoesNotContain(result.Events.TakeWhile(e=>e.Sequence<=wave.Sequence),e=>e.TargetId=="observer" &&
            (e.Kind==BattleFlowEventKind.Damage || e.Kind==BattleFlowEventKind.Healing));
    }

    [Fact]
    public void WaveBoundaryTicksCriticalChargeDurationWithoutReducingStoredAttack()
    {
        var data=Catalog();AddProbeSkill(data);
        data.skills.Single(skill=>skill.id=="probe.hit").alwaysCritical=true;
        var killer=Hero("killer","probe.killer",1,1000,6,["probe.hit"]);
        var dominiel=Hero("charge","c2037",2,1,6,
            data.skills.Where(skill=>skill.heroId=="c2037" && !skill.hidden).OrderBy(skill=>skill.slot).Select(skill=>skill.id).ToArray());
        var effect=data.effects.Single(effect=>effect.skillId=="c2037.s2" && effect.operation=="critical_charge");
        Assert.Equal(99,effect.turns);
        var match=CatalogFixture(data,[killer,dominiel]);
        var result=Act(match,"probe.hit");var wave=Transition(result);
        var charge=wave.WaveUnits!.Single(unit=>unit.InstanceId=="charge").GetStatus(BattleStatusKind.CriticalCharge);
        Assert.NotNull(charge);
        Assert.Equal(98,charge.RemainingTurns);
        Assert.Equal(effect.value,charge.Strength);
        Assert.Single(result.Events,e=>e.Sequence<wave.Sequence && e.TargetId=="charge" &&
            e.Kind==BattleFlowEventKind.StatusDurationChanged && e.StatusKind==BattleStatusKind.CriticalCharge);
    }

    [Fact]
    public void WaveDoesNotAddACooldownTickOrResetHealthSoulAndContribution()
    {
        var match=StateFixture();var result=Clear(match);var wave=Transition(result);
        var killer=wave.WaveUnits!.Single(u=>u.InstanceId=="killer");
        var observer=wave.WaveUnits!.Single(u=>u.InstanceId=="observer");
        Assert.Equal(2,killer.GetCooldown("wait"));
        Assert.Equal(5,observer.GetCooldown("wait"));
        Assert.Equal(1000,killer.CurrentHealth);Assert.Equal(1000,observer.CurrentHealth);
        Assert.Equal(30,result.Snapshot.AllySoul);
        Assert.Equal(1UL,result.Snapshot.LastCommandSequence);
        Assert.True(killer.Contribution.Kills>0);
    }

    [Fact]
    public void EveryLivingUnitGetsFreshOpeningReadinessRatherThanOldAllyProgress()
    {
        var match=StateFixture();var result=Clear(match);var wave=Transition(result);
        Assert.All(wave.WaveUnits!.Where(u=>u.IsAlive),u=>Assert.InRange(u.ReadinessBp,0,500));
        Assert.Equal("killer",result.Snapshot.CurrentActorId);
    }

    [Fact]
    public void AnExtraTurnAwardedByTheClearDoesNotCarryIntoTheNewWave()
    {
        var match=StateFixture(extraTurn:true);var result=Clear(match);
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.ExtraTurnGranted && e.SourceId=="observer");
        Assert.Equal("killer",result.Snapshot.CurrentActorId);
    }

    [Fact]
    public void AwakeningBloodBladeKarinS3ClearTurnDoesNotOverrideTheFasterNextWaveEnemy()
    {
        var data=Catalog();
        var hero=Hero("blood","c2011",1,1000,6,
            data.skills.Where(s=>s.heroId=="c2011" && !s.hidden).OrderBy(s=>s.slot).Select(s=>s.id).ToArray());
        var match=CatalogFixture(data,[hero],nextEnemySpeed:2000);
        var result=Act(match,"c2011.s3");
        Assert.NotNull(Transition(result));
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.ExtraTurnGranted && e.SourceId=="blood");
        Assert.Equal("enemy-w2",result.Snapshot.CurrentActorId);
    }

    [Fact]
    public void OpeningReadinessUsesTheSeedRatherThanAConstantReset()
    {
        var rolls=Enumerable.Range(1,8).Select(seed=>
            string.Join(",",Transition(Clear(StateFixture(seed:(ulong)seed))).WaveUnits!.Select(u=>u.ReadinessBp))).Distinct().ToArray();
        Assert.True(rolls.Length>1);
    }

    [Theory]
    [InlineData(0,0)][InlineData(0,5)][InlineData(6,0)][InlineData(6,5)]
    public void CatalogBloodBladeKarinReacquiresOneTurnImmortalityAfterWaveEvent(int awakening,int skillRank)
    {
        var data=Catalog();
        var hero=Hero("blood", "c2011", 1,1000,awakening,
            data.skills.Where(s=>s.heroId=="c2011" && !s.hidden).OrderBy(s=>s.slot).Select(s=>s.id).ToArray());
        var match=CatalogFixture(data,[hero],(_,skill)=>skill=="c2011.s2"?skillRank:0);
        Assert.NotNull(match.Snapshot.GetUnit("blood").GetStatus(BattleStatusKind.Immortality));
        var result=Act(match,"c2011.s1");var wave=Transition(result);
        Assert.NotNull(result.Snapshot.GetUnit("blood").GetStatus(BattleStatusKind.Immortality));
        Assert.Equal(1,result.Snapshot.GetUnit("blood").GetStatus(BattleStatusKind.Immortality)!.RemainingTurns);
        Assert.Contains(result.Events,e=>e.Sequence>wave.Sequence && e.Kind==BattleFlowEventKind.StatusApplied &&
            e.TargetId=="blood" && e.StatusKind==BattleStatusKind.Immortality && e.Status!.RemainingTurns==1);
        Assert.Contains(result.Events,e=>e.Sequence<wave.Sequence && e.Kind==BattleFlowEventKind.StatusRemoved &&
            e.TargetId=="blood" && e.StatusKind==BattleStatusKind.Immortality);
    }

    [Theory]
    [InlineData("c1022",BattleStatusKind.SpiritlordProtection,0,30)]
    [InlineData("c1022",BattleStatusKind.SpiritlordProtection,6,30)]
    [InlineData("c2022",BattleStatusKind.SpiritBlessing,0,2)]
    [InlineData("c2022",BattleStatusKind.SpiritBlessing,6,2)]
    public void ExplicitFirstBattleStartProtectionsAreNotRegrantedAtTheNextWave(string heroId,BattleStatusKind kind,int awakening,int remaining)
    {
        var data=Catalog();AddProbeSkill(data);
        var killer=Hero("killer","probe.killer",1,1000,6,["probe.hit"]);
        var protectedHero=Hero("first-only",heroId,2,1,awakening,
            data.skills.Where(skill=>skill.heroId==heroId&&!skill.hidden).OrderBy(skill=>skill.slot).Select(skill=>skill.id).ToArray());
        var match=CatalogFixture(data,[killer,protectedHero]);
        Assert.NotNull(match.Snapshot.GetUnit("first-only").GetStatus(kind));
        var result=Act(match,"probe.hit");var wave=Transition(result);
        Assert.DoesNotContain(result.Events,e=>e.Sequence>wave.Sequence&&e.TargetId=="first-only"&&
            e.Kind==BattleFlowEventKind.StatusApplied&&e.StatusKind==kind);
        Assert.Equal(remaining,result.Snapshot.GetUnit("first-only").GetStatus(kind)!.RemainingTurns);
    }

    [Fact]
    public void FirstEncounterAttackBonusAndOpeningArtifactSoulDoNotRepeatAtWaveStart()
    {
        var data=Catalog();AddProbeSkill(data);
        var artifactData=JsonSerializer.Deserialize<ArtifactCatalogData>(File.ReadAllText(Path.Combine(Repository(),
            "Assets","Game","Modules","Home","Configs","ArtifactCatalog.json")),Json)!;
        var book=new ArtifactCatalog(artifactData).Templates.First(t=>t.Effect=="opening_soul");
        var killer=Hero("killer","probe.killer",1,1000,6,["probe.hit"],book,book.HeroClass);
        var permanent=Hero("permanent","c1019",2,1,6,
            data.skills.Where(s=>s.heroId=="c1019" && !s.hidden).OrderBy(s=>s.slot).Select(s=>s.id).ToArray());
        var match=CatalogFixture(data,[killer,permanent]);
        int bonus=match.Snapshot.GetUnit("permanent").OpeningAttackBonus;int soul=match.Snapshot.AllySoul;
        Assert.True(bonus>0);Assert.True(soul>0);
        var result=Act(match,"probe.hit");var wave=Transition(result);
        Assert.Equal(bonus,result.Snapshot.GetUnit("permanent").OpeningAttackBonus);
        Assert.Equal(soul,result.Snapshot.AllySoul);
        Assert.DoesNotContain(result.Events.Where(e=>e.Sequence>wave.Sequence),e=>e.Kind==BattleFlowEventKind.OpeningAttackBonusApplied || e.Kind==BattleFlowEventKind.SoulChanged);
    }

    [Fact]
    public void TheCompassBattleStartBuffReturnsAtTheNextWave()
    {
        var data=Catalog();AddProbeSkill(data);var artifact=Artifact("ef309");
        var hero=Hero("killer","probe.killer",1,1000,6,["probe.hit"],artifact,"mage");
        var match=CatalogFixture(data,[hero]);
        Assert.NotNull(match.Snapshot.GetUnit("killer").GetStatus(BattleStatusKind.EffectivenessUp));
        var result=Act(match,"probe.hit");var wave=Transition(result);
        Assert.Contains(result.Events,e=>e.Sequence>wave.Sequence && e.Kind==BattleFlowEventKind.StatusApplied && e.StatusKind==BattleStatusKind.EffectivenessUp);
        Assert.Equal(1,result.Snapshot.GetUnit("killer").GetStatus(BattleStatusKind.EffectivenessUp)!.RemainingTurns);
    }

    [Fact]
    public void ThePortalBattleStartCooldownChanceRunsAgainForEachSeededWave()
    {
        var data=Catalog();AddProbeSkill(data);data.skills.Single(s=>s.id=="probe.hit").cooldownTurns=4;
        var artifact=Artifact("ef306");int procs=0;
        for(ulong seed=1;seed<=64;seed++)
        {
            var hero=Hero("killer","probe.killer",1,1000,6,["probe.hit"],artifact,"mage");
            var match=CatalogFixture(data,[hero],seed:seed);
            var result=Act(match,"probe.hit");var wave=Transition(result);
            int cooldown=result.Snapshot.GetUnit("killer").GetCooldown("probe.hit");
            Assert.InRange(cooldown,2,3);
            if(cooldown==2)
            {
                procs++;
                Assert.Contains(result.Events,e=>e.Sequence>wave.Sequence && e.Kind==BattleFlowEventKind.CooldownChanged && e.TargetId=="killer" && e.SkillId=="probe.hit");
            }
        }
        Assert.InRange(procs,1,63);
    }

    [Fact]
    public void SameSeedAndCommandsReproduceWaveTicksReadinessAndCompleteEventTape()
    {
        var first=StateFixture();var replay=StateFixture();
        var one=Clear(first);var two=Clear(replay);
        Assert.Equal(JsonSerializer.Serialize(one.Snapshot),JsonSerializer.Serialize(two.Snapshot));
        Assert.Equal(JsonSerializer.Serialize(one.Events),JsonSerializer.Serialize(two.Events));
        Assert.All(Transition(one).WaveUnits!.Where(u=>u.IsAlive),u=>Assert.InRange(u.ReadinessBp,0,500));
        var before=JsonSerializer.Serialize(first.Snapshot);var duplicate=first.Submit(Command(first,"hit",sequence:1));
        Assert.Equal(BattleCommandStatus.Duplicate,duplicate.Status);
        Assert.Equal(before,JsonSerializer.Serialize(first.Snapshot));
        Assert.Equal(JsonSerializer.Serialize(one.Events),JsonSerializer.Serialize(duplicate.Events));
    }

    static BattleMatch StateFixture(bool extraTurn=false,ulong seed=73)
    {
        var killer=Monster("killer",BattleSide.Ally,1,1000,1000);
        var observer=Monster("observer",BattleSide.Ally,2,1000,1);
        return Match([killer,observer],new SetupAndKill(extraTurn),seed:seed);
    }

    sealed class SetupAndKill(bool extraTurn):IBattleActionResolver
    {
        public bool TryResolve(BattleActionContext context,BattleSkillCommand command,BattleRandom random,out BattleActionResolution resolution)
        {
            var source=command.ActorId;
            var changes=new List<BattleChange>{
                BattleChange.ApplyStatus(source,"observer",BattleStatusKind.AttackUp,2,5000),
                BattleChange.ApplyStatus(source,"observer",BattleStatusKind.DefenseDown,2,7000),
                BattleChange.ApplyStatus(source,"observer",BattleStatusKind.Poison,2,1000),
                BattleChange.ApplyStatus(source,"observer",BattleStatusKind.ContinuousHealing,2,1000),
                BattleChange.ApplyStatus(source,"observer",BattleStatusKind.Barrier,1,100),
                BattleChange.ApplyStatus(source,"observer",BattleStatusKind.AttackGrowth,1,200),
                BattleChange.ApplyStatus(source,"observer",BattleStatusKind.SkillNullifier,1),
                BattleChange.ApplyStatus(source,"observer",BattleStatusKind.MagicBarrier,1),
                BattleChange.Readiness(source,"observer",9500),
                BattleChange.Cooldown(source,"observer","wait",5),BattleChange.Cooldown(source,source,"wait",3),
                BattleChange.Soul(source,BattleSide.Ally,10),BattleChange.Damage(source,"enemy-w1",100000)};
            if(extraTurn)changes.Add(BattleChange.ExtraTurn("observer"));
            resolution=new(changes);return true;
        }
    }

    static BattleMatch CatalogFixture(BattleCatalogData data,BattleUnit[] allies,Func<string,string,int>? ranks=null,ulong seed=73,int nextEnemySpeed=10)
    {
        AddProbeSkill(data);
        return Match(allies,new BattleSkillResolver(data,enhancementRank:ranks,randomDualChanceBp:0),initialSoul:0,seed:seed,nextEnemySpeed:nextEnemySpeed);
    }

    static BattleMatch Match(BattleUnit[] allies,IBattleActionResolver resolver,int initialSoul=20,ulong seed=73,int nextEnemySpeed=10)
    {
        var first=Monster("enemy-w1",BattleSide.Enemy,1,1,1);
        var second=Monster("enemy-w2",BattleSide.Enemy,1,100000,nextEnemySpeed);
        var waves=new[]{new BattleWaveDefinition("first",[first],false),new BattleWaveDefinition("second",[second],true)};
        return new BattleMatch(Id,BattlePreviewFactory.RulesVersion,seed,new BattleFormation(allies.Concat([first])),resolver,
            new BattleFlowRules(openingReadinessMaxBp:500,initialAllySoul:initialSoul),waves);
    }

    static BattleUnit Monster(string id,BattleSide side,int slot,int health,int speed)=>BattleUnit.CreateMonster(id,
        new MonsterDefinition(id,id,BattleElement.Dark,new BattleUnitForm("base","fixture",["hit","wait","probe.hit"])),
        new BattleSlot(side,slot),1,MonsterRank.Normal,new BattleStats(1000,health,0,speed,critChanceBp:0));

    static BattleUnit Hero(string id,string definition,int slot,int speed,int awakening,string[] skills,ArtifactTemplate? artifact=null,string heroClass="thief")=>
        BattleUnit.CreateHero(id,new HeroDefinition(definition,definition,BattleElement.Dark,heroClass,"scorpio",
            new BattleUnitForm("normal",definition,skills),new HeroGrowthPreset("wave-fixture",4,1000,10000,0,speed*1000),
            Enumerable.Range(1,6).Select(n=>new HeroAwakeningStep(n,0,0))),new BattleSlot(BattleSide.Ally,slot),60,6,awakening,artifact,artifact==null?0:30);

    static BattleFlowEvent Transition(BattleCommandResult result)=>Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.WaveStarted);
    static BattleCommandResult Clear(BattleMatch match)=>Act(match,"hit");
    static BattleCommandResult Act(BattleMatch match,string skill)
    {var result=match.Submit(Command(match,skill));Assert.Equal(BattleCommandStatus.Accepted,result.Status);return result;}
    static BattleSkillCommand Command(BattleMatch match,string skill,ulong? sequence=null)
    {ulong n=sequence??match.Snapshot.LastCommandSequence+1;return new(Id,BattlePreviewFactory.RulesVersion,n,"wave-command-"+n,sequence.HasValue?"killer":match.Snapshot.CurrentActorId,skill,"enemy-w1");}
    static readonly JsonSerializerOptions Json=new(){IncludeFields=true};
    static ArtifactTemplate Artifact(string id)=>new ArtifactCatalog(JsonSerializer.Deserialize<ArtifactCatalogData>(File.ReadAllText(Path.Combine(Repository(),
        "Assets","Game","Modules","Home","Configs","ArtifactCatalog.json")),Json)!).Get(id);
    static BattleCatalogData Catalog()=>JsonSerializer.Deserialize<BattleCatalogData>(File.ReadAllText(Path.Combine(Repository(),
        "Assets","Game","Modules","BattleScene","Configs","BattleCatalog.json")),Json)!;
    static string Repository()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null){if(File.Exists(Path.Combine(directory.FullName,"Config","HotUpdate","assemblies.json")))return directory.FullName;directory=directory.Parent;}
        throw new DirectoryNotFoundException("The repository configuration root is required for source-catalog tests.");
    }

    [Fact]
    public void OpeningMaxHealthIsAppliedOnlyOnceAcrossWaves()
    {
        var data = BattleBatch04PrimitivesTests.D([BattleBatch04PrimitivesTests.S("boost", 2, "passive")],
            [BattleBatch04PrimitivesTests.E("boost", 1, "battle_start", "opening_max_health", "self", 2000)]);
        var hero = Hero("killer", "test.knight", 1, 300, 6, ["probe.hit", "boost"]);
        var match = CatalogFixture(data, [hero]);
        int boosted = hero.Stats.MaxHealth * 12 / 10;
        Assert.Equal(boosted, match.Snapshot.GetUnit("killer").MaximumHealth);
        var result = Act(match, "probe.hit");
        Assert.Equal(boosted, Transition(result).WaveUnits!.Single(u => u.InstanceId == "killer").MaximumHealth);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.OpeningMaxHealthApplied);
    }

    static void AddProbeSkill(BattleCatalogData data)
    {
        if(data.skills.Any(s=>s.id=="probe.hit"))return;
        data.skills=data.skills.Append(new BattleCatalogData.SkillRow{id="probe.hit",slot=1,target="one_enemy",attackRateBp=1000000,powerBp=10000}).ToArray();
        data.effects=data.effects.Append(new BattleCatalogData.EffectRow{id="probe.hit.damage",skillId="probe.hit",order=1,phase="impact",operation="damage",recipient="targets",status="none",chanceBp=10000,condition="none"}).ToArray();
    }
}
