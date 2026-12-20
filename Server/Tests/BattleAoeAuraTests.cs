using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleAoeAuraTests
{
    [Theory]
    [InlineData(false)][InlineData(true)]
    public void CrimsonArminsReductionSurvivesHerDeathForTheRestOfTheSameAttack(bool critical)
    {
        int Damage(bool lethal)
        {
            var result=Use(Encounter(lethal,critical:critical));
            return result.Events.Single(e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="victim").Amount;
        }
        Assert.Equal(Damage(false),Damage(true));
    }

    [Fact]
    public void AnAuriusDefenseAuraIsCapturedBeforeTheFirstTargetIsHit()
    {
        int Damage(bool lethal)
        {
            var result=Use(Encounter(lethal,aurius:true,ignoreShare:true));
            return result.Events.Single(e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="victim").Amount;
        }
        Assert.Equal(Damage(false),Damage(true));
    }

    [Fact]
    public void ChangingTheGuardiansSlotCannotChangeTheOtherTargetsDamage()
    {
        int Damage(int position)
        {
            var result=Use(Encounter(true,guardPosition:position));
            return result.Events.Single(e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="victim").Amount;
        }
        Assert.Equal(Damage(1),Damage(2));
    }

    [Fact]
    public void TheNextAttackReevaluatesTheTeamAfterTheGuardianHasDied()
    {
        var match=Encounter(true);
        int first=Use(match).Events.Single(e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="victim").Amount;
        int next=Use(match).Events.Single(e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="victim").Amount;
        Assert.True(next>first);
    }

    [Fact]
    public void ADeadShareHolderNeverReceivesAnotherDamageEvent()
    {
        var result=Use(Encounter(true,aurius:true));
        var defeat=result.Events.Single(e=>e.Kind==BattleFlowEventKind.UnitDefeated && e.TargetId=="guardian");
        Assert.DoesNotContain(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="guardian" && e.Sequence>defeat.Sequence);
    }


    [Fact]
    public void AShareHolderNeverSharesItsOwnDirectHitBackToItself()
    {
        var result=Use(Encounter(false,aurius:true));
        Assert.Equal(2,result.Events.Count(e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="guardian"));
        Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="victim");
    }

    [Fact]
    public void TheCommittedDeathAndLaterTargetDamageHaveConsistentHealthFields()
    {
        var match=Encounter(true);
        int maximum=match.Snapshot.GetUnit("guardian").MaximumHealth;
        var result=Use(match);
        var damage=result.Events.Single(e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="guardian");
        var death=result.Events.Single(e=>e.Kind==BattleFlowEventKind.UnitDefeated && e.TargetId=="guardian");
        var later=result.Events.Single(e=>e.Kind==BattleFlowEventKind.Damage && e.TargetId=="victim");
        Assert.True(damage.Amount > 1, "The reported strike includes overkill.");
        Assert.Equal(0,damage.RemainingHealth);
        Assert.Equal(maximum,damage.MaximumHealth);
        Assert.True(damage.Sequence<death.Sequence && death.Sequence<later.Sequence);
        Assert.Equal(500000,later.MaximumHealth);
        Assert.Equal(500000-later.Amount,later.RemainingHealth);
        Assert.Equal(later.RemainingHealth,result.Snapshot.GetUnit("victim").CurrentHealth);
    }

    private static BattleMatch Encounter(bool killGuardian,bool aurius=false,bool ignoreShare=false,int guardPosition=1,bool critical=false)
    {
        using var stream=typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        var data=JsonSerializer.Deserialize<BattleCatalogData>(stream,new JsonSerializerOptions {IncludeFields=true})!;
        const string attack="probe.attack";
        data.skills=data.skills.Append(new BattleCatalogData.SkillRow {id=attack,slot=1,target="all_enemies",attackRateBp=10000,powerBp=10000}).ToArray();
        var effects=new List<BattleCatalogData.EffectRow>
        {
            new(){id=attack+".1",skillId=attack,order=1,phase="impact",operation="damage",recipient="targets",status="none",chanceBp=10000,condition="none"}
        };
        if(ignoreShare) effects.Add(new(){id=attack+".2",skillId=attack,order=2,phase="impact",operation="ignore_damage_share",recipient="self",status="none",chanceBp=10000,value=1,condition="none"});
        data.effects=data.effects.Concat(effects).ToArray();
        ArtifactTemplate? artifact=null;
        if(aurius)
        {
            using var source=typeof(Program).Assembly.GetManifestResourceStream("AstralOath.ArtifactCatalog")!;
            var artifacts=JsonSerializer.Deserialize<ArtifactCatalogData>(source,new JsonSerializerOptions {IncludeFields=true})!;
            artifact=new ArtifactCatalog(artifacts).Templates.Single(a=>a.Effect=="aurius");
        }
        var form=new BattleUnitForm("normal","c2008",new[]{"c2008.s1","c2008.s2","c2008.s3"});
        var guardian=BattleUnit.CreateHero("guardian",new HeroDefinition("c2008","c2008",BattleElement.Dark,"knight","libra",form,
            new HeroGrowthPreset("fixture",4,60000,900000,60000,1000),Enumerable.Range(1,6).Select(n=>new HeroAwakeningStep(n,0,0))),
            new BattleSlot(BattleSide.Enemy,guardPosition),60,6,6,artifact);
        if(killGuardian) guardian.ApplyDamage(guardian.Stats.MaxHealth-1);
        BattleUnit Monster(string id,BattleSide side,int slot,int speed)=>BattleUnit.CreateMonster(id,
            new MonsterDefinition(id,id,BattleElement.Dark,new BattleUnitForm("normal",id,new[]{attack})),new BattleSlot(side,slot),
            60,MonsterRank.Normal,new BattleStats(1000,500000,300,speed,critical?10000:0));
        return new BattleMatch("aura",BattlePreviewFactory.RulesVersion,4,
            new BattleFormation(new[]{Monster("attacker",BattleSide.Ally,1,1000),guardian,Monster("victim",BattleSide.Enemy,guardPosition==1?2:1,1)}),
            new BattleSkillResolver(data,randomDualChanceBp:0),new BattleFlowRules(openingReadinessMaxBp:0));
    }

    private static BattleCommandResult Use(BattleMatch match)
    {
        var state=match.Snapshot;
        var seq=state.LastCommandSequence+1;
        var result=match.Submit(new BattleSkillCommand(state.BattleId,state.RulesVersion,seq,"hit"+seq,state.CurrentActorId,"probe.attack",null));
        Assert.Equal(BattleCommandStatus.Accepted,result.Status);
        return result;
    }
}
