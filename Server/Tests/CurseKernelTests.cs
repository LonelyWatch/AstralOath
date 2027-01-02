using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;

public sealed class CurseKernelTests
{
    private static BattleStatusKind Curse => Enum.Parse<BattleStatusKind>("Curse");
    private static BattleChange Status(string source,string target,BattleStatusKind kind,int strength=0) =>
        BattleChange.ApplyStatus(source,target,kind,5,strength);
    private static BattleChange Mark(string target="bearer",int rate=4500) => Status("source",target,Curse,rate);
    private static int Scale(int value,int rate) => (int)Math.Round((decimal)value*rate/10000,MidpointRounding.AwayFromZero);
    private static BattleFlowEvent[] Damage(BattleCommandResult r,string target,string source) =>
        r.Events.Where(e=>e.Kind==BattleFlowEventKind.Damage && e.SourceId==source && e.TargetId==target).ToArray();
    private static int Received(BattleCommandResult r,string target,string source) => r.Events.Where(e=>
        (e.Kind==BattleFlowEventKind.Damage || e.Kind==BattleFlowEventKind.BarrierAbsorbed) &&
        e.TargetId==target && e.SourceId==source).Sum(e=>e.Amount);

    // A separate opening command arranges the scenario. Every measured command runs the production skill resolver.
    private sealed class Arrange(BattleSkillResolver production,IReadOnlyList<BattleChange> setup) : IBattleActionResolver
    {
        public bool TryResolve(BattleActionContext context,BattleSkillCommand command,BattleRandom random,out BattleActionResolution resolution)
        {
            if(command.SkillId!="fixture.setup") return production.TryResolve(context,command,random,out resolution);
            resolution=new BattleActionResolution(setup);
            return true;
        }
    }

    private static BattleMatch Make(BattleChange[] setup,string operation="damage",bool area=false,bool guard=false,
        bool sourceDead=false,int bearerHealth=10000,int effectSteps=1)
    {
        var skills=new[]{S("striker.hit",1,area?"all_enemies":"one_enemy",true),S("striker.guard",2,"passive"),
            S("bearer.guard",2,"passive"),S("idle",1,"self"),S("clean",2,"self"),
            S("surge",3,"self")};
        var effects=new List<BattleCatalogData.EffectRow>{
            E("idle",1,"impact","readiness","self"),E("clean",1,"impact","cleanse","self",1),
            E("striker.guard",1,"after_enemy_defeated","apply_status","self",1000,"SpeedUp",2),
            E("surge",1,"impact","spend_current_health","self",2500)
        };
        for(int step=1;step<=effectSteps;step++)
            effects.Add(E("striker.hit",step,"impact",operation,value:operation=="fixed_damage"?999:0));
        if(guard) effects.Add(E("bearer.guard",1,"damage_guard","additional_damage_reduction","self",5000));
        var data=D(skills,effects.ToArray());
        BattleUnit M(string id,BattleSide side,int slot,int speed,params string[] form) => BattleUnit.CreateMonster(id,
            new MonsterDefinition(id,id,BattleElement.Fire,new BattleUnitForm("normal",id,form)),new BattleSlot(side,slot),
            60,MonsterRank.Normal,new BattleStats(1500,10000,300,speed,critChanceBp:0));
        var source=BattleUnit.CreateHero("source",new HeroDefinition("source","source",BattleElement.Fire,"warrior","test",
            new BattleUnitForm("base","source",["idle"]),new HeroGrowthPreset("fixture",3,10000,10000,10000,20000),[]),
            new BattleSlot(BattleSide.Ally,3),60,6,0);
        var bearer=M("bearer",BattleSide.Enemy,2,580,"idle","bearer.guard","clean");
        bearer.ApplyDamage(10000-bearerHealth);
        var all=new[]{M("opener",BattleSide.Ally,1,600,"fixture.setup"),M("striker",BattleSide.Ally,2,590,"striker.hit","striker.guard","surge"),
            source,M("peer",BattleSide.Enemy,1,570,"idle"),bearer,M("other",BattleSide.Enemy,3,560,"idle")};
        var staged=setup.ToList();
        if(sourceDead) staged.Add(BattleChange.Damage("peer","source",source.CurrentHealth));
        var match=new BattleMatch("curse-test",BattlePreviewFactory.RulesVersion,47,new BattleFormation(all),
            new Arrange(new BattleSkillResolver(data,randomDualChanceBp:0),staged),new BattleFlowRules(mode:BattleMode.Pvp));
        Assert.Equal("opener",match.Snapshot.CurrentActorId);
        Use(match,"fixture.setup");
        Assert.Equal("striker",match.Snapshot.CurrentActorId);
        return match;
    }

    [Theory]
    [InlineData(4500)] [InlineData(1700)]
    public void EachDirectStepUsesItsResolvedDamageIncludingBarrierAbsorption(int rate)
    {
        var match=Make([Mark(rate:rate),Status("peer","peer",BattleStatusKind.Barrier,900)],effectSteps:2);
        var r=Use(match,"striker.hit","peer");
        var chunks=new List<int>();
        int absorbed=0;
        foreach(var e in r.Events.Where(e=>e.SourceId=="striker" && e.TargetId=="peer"))
        {
            if(e.Kind==BattleFlowEventKind.BarrierAbsorbed) absorbed+=e.Amount;
            if(e.Kind==BattleFlowEventKind.Damage) {chunks.Add(absorbed+e.Amount);absorbed=0;}
        }
        Assert.Equal(2,chunks.Count);
        Assert.Contains(r.Events,e=>e.Kind==BattleFlowEventKind.BarrierAbsorbed && e.Amount==900);
        Assert.Equal(chunks.Select(n=>Scale(n,rate)),Damage(r,"bearer","source").Select(e=>e.Amount));
        Assert.Single(r.Events,e=>e.Kind==BattleFlowEventKind.Action);
    }

    [Theory]
    [InlineData("Invincible")] [InlineData("SkillNullifier")]
    public void PrimaryTargetProtectionLeavesNoTrigger(string protection)
    {
        var match=Make([Mark(),Status("peer","peer",Enum.Parse<BattleStatusKind>(protection))]);
        var r=Use(match,"striker.hit","peer");
        Assert.Equal(0,Received(r,"peer","striker"));
        Assert.Empty(Damage(r,"bearer","source"));
    }

    [Fact]
    public void FullyAbsorbedAttackStillHasAResolvedDamageBasis()
    {
        var r=Use(Make([Mark(),Status("peer","peer",BattleStatusKind.Barrier,10000)]),"striker.hit","peer");
        Assert.Equal(0,Assert.Single(Damage(r,"peer","striker")).Amount);
        int absorbed=Assert.Single(r.Events,e=>e.Kind==BattleFlowEventKind.BarrierAbsorbed && e.TargetId=="peer").Amount;
        Assert.True(absorbed>0);
        Assert.Equal(Scale(absorbed,4500),Assert.Single(Damage(r,"bearer","source")).Amount);
    }

    [Theory]
    [InlineData("Invincible",0,0)] [InlineData("Immortality",40,39)] [InlineData("Barrier",0,0)]
    public void CurseBearerUsesItsOwnProtection(string protection,int initial,int loss)
    {
        var match=Make([Mark(),Status("bearer","bearer",Enum.Parse<BattleStatusKind>(protection),10000)],
            bearerHealth:initial==0?10000:initial);
        var r=Use(match,"striker.hit","peer");
        var hit = Assert.Single(Damage(r,"bearer","source"));
        if (protection == "Immortality")
        {
            Assert.Equal(Scale(Received(r,"peer","striker"),4500), hit.Amount);
            Assert.Equal(initial - loss, hit.RemainingHealth);
        }
        else Assert.Equal(loss, hit.Amount);
        if(protection=="Barrier")
            Assert.Equal(Scale(Received(r,"peer","striker"),4500),Received(r,"bearer","source"));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void AdditionalDamageReductionStillAppliesToFrostbittenBearer(bool frostbite)
    {
        var marks=new List<BattleChange>{Mark()};
        if(frostbite)marks.Add(Status("source","bearer",BattleStatusKind.Frostbite));
        var r=Use(Make(marks.ToArray(),guard:true),"striker.hit","peer");
        Assert.Equal(Scale(Scale(Received(r,"peer","striker"),4500),5000),Assert.Single(Damage(r,"bearer","source")).Amount);
    }

    [Fact]
    public void ReflectedOrCurseDamageCannotChainAndTheOriginalTargetNeverCursesItself()
    {
        var r=Use(Make([Mark("peer"),Mark(),Mark("other"),Mark("opener"),Status("peer","peer",BattleStatusKind.Reflect,5000)]),"striker.hit","peer");
        Assert.Single(Damage(r,"striker","peer"));
        Assert.Single(Damage(r,"bearer","source"));Assert.Single(Damage(r,"other","source"));
        Assert.Empty(Damage(r,"peer","source"));Assert.Empty(Damage(r,"opener","source"));
    }

    [Fact]
    public void AreaAttacksTriggerOncePerOtherDirectTargetEvenWhenBearerIsAlsoSelected()
    {
        var r=Use(Make([Mark()],area:true),"striker.hit");
        Assert.Single(Damage(r,"bearer","striker"));
        Assert.Equal(new[]{"peer","other"}.Select(id=>Scale(Received(r,id,"striker"),4500)).Order(),
            Damage(r,"bearer","source").Select(e=>e.Amount).Order());
    }

    // 无参数。返回 void，群攻主击先作用于所有目标，诅咒和魔法钉随后逐次独立结算。
    [Fact]
    public void AreaDamageFinishesBeforeCurseAndNail()
    {
        var battle=Make([Mark(),Status("source","peer",BattleStatusKind.MagicNail,5000)],area:true);
        var result=Use(battle,"striker.hit");
        var hits=result.Events.Where(e=>e.Kind==BattleFlowEventKind.Damage).ToArray();
        Assert.Equal(new[]{false,false,false,true,true,true},hits.Select(e=>e.IsAdditionalDamage));
        Assert.Equal(2,Damage(result,"bearer","source").Length);
        Assert.Equal(2,Damage(result,"peer","striker").Length);
    }

    [Fact]
    public void AdditionalDamageHealthSpendingAndPeriodicDamageDoNotTriggerCurse()
    {
        var extra=Use(Make([Mark()],operation:"fixed_damage"),"striker.hit","peer");
        Assert.Equal(999,Assert.Single(Damage(extra,"peer","striker")).Amount);Assert.Empty(Damage(extra,"bearer","source"));
        var self=Use(Make([Mark("opener")]),"surge");
        Assert.Contains(self.Events,e=>e.Kind==BattleFlowEventKind.HealthSpent);Assert.Empty(Damage(self,"opener","source"));
        var periodic=Use(Make([Mark("peer"),Status("source","bearer",BattleStatusKind.Poison,1000)]),"surge");
        Assert.Contains(periodic.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.StatusKind==BattleStatusKind.Poison);
        Assert.Empty(Damage(periodic,"peer","source"));
    }

    [Theory]
    [InlineData(false,false)] [InlineData(true,false)] [InlineData(true,true)]
    public void LethalCurseCreditsItsOriginalSourceAndRunsOneDefeatCallback(bool deadSource,bool revive)
    {
        var setup=new List<BattleChange>{Mark()};
        if(revive) setup.Add(Status("bearer","bearer",BattleStatusKind.ReviveBuff,5000));
        var match=Make(setup.ToArray(),sourceDead:deadSource,bearerHealth:30);
        var r=Use(match,"striker.hit","peer");
        Assert.Single(r.Events,e=>e.Kind==BattleFlowEventKind.UnitDefeated && e.TargetId=="bearer" && e.SourceId=="source");
        Assert.Single(r.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied && e.TargetId=="striker" && e.StatusKind==BattleStatusKind.SpeedUp);
        Assert.Equal(1,r.Snapshot.GetUnit("source").Contribution.Kills);Assert.Equal(0,r.Snapshot.GetUnit("striker").Contribution.Kills);
        Assert.Single(r.Events,e=>e.Kind==BattleFlowEventKind.Action);
        Assert.Equal(revive?5000:0,r.Snapshot.GetUnit("bearer").CurrentHealth);
    }

    [Fact]
    public void CleanseRecognizesCurseAsAHarmfulStatus()
    {
        var match=Make([Mark()]);
        Assert.Equal(1,match.Snapshot.GetUnit("source").Contribution.Debuffs);
        Use(match,"surge");
        var r=Use(match,"clean");
        Assert.Null(r.Snapshot.GetUnit("bearer").GetStatus(Curse));
        Assert.Single(r.Events,e=>e.Kind==BattleFlowEventKind.StatusRemoved && e.StatusKind==Curse);
    }

    [Fact]
    public void ConfiguredCurseSurvivesAnAlliedPoisonTickUntilItsBearerCleanses()
    {
        var catalog=D([S("mark",1,"one_enemy"),S("toxin",1,"one_enemy"),S("wait",1,"self"),S("clean",1,"self")],
            [E("mark",1,"impact","apply_status_unresistable","targets",4500,"Curse",5),
             E("toxin",1,"impact","apply_status_unresistable","targets",1000,"Poison",2),
             E("wait",1,"impact","readiness","self"),E("clean",1,"impact","cleanse","self",1)]);
        BattleUnit Unit(string id,BattleSide side,int slot,int speed,string skill)=>BattleUnit.CreateMonster(id,
            new MonsterDefinition(id,id,BattleElement.Fire,new BattleUnitForm("base",id,[skill])),new BattleSlot(side,slot),
            60,MonsterRank.Normal,new BattleStats(100,10000,300,speed));
        var match=new BattleMatch("curse-dot",1,11,new BattleFormation([
            Unit("a",BattleSide.Ally,1,600,"mark"),Unit("b",BattleSide.Ally,2,590,"toxin"),
            Unit("patient",BattleSide.Enemy,1,580,"wait"),Unit("bearer",BattleSide.Enemy,2,570,"clean")]),
            new BattleSkillResolver(catalog,randomDualChanceBp:0));
        var applied=Use(match,"mark","bearer").Snapshot.GetUnit("bearer").GetStatus(Curse);
        Assert.NotNull(applied);
        Assert.Equal(("a",4500,5),(applied!.SourceId,applied.Strength,applied.RemainingTurns));
        var tick=Use(match,"toxin","patient");
        Assert.Contains(tick.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="patient" && e.StatusKind==BattleStatusKind.Poison && e.Amount>0);
        Assert.Equal(10000,tick.Snapshot.GetUnit("bearer").CurrentHealth);
        Assert.Empty(Damage(tick,"bearer","a"));
        Use(match,"wait");
        Assert.Null(Use(match,"clean").Snapshot.GetUnit("bearer").GetStatus(Curse));
    }
}
