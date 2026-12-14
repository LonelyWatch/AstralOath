using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch02Tests
{
    [Theory]
    [InlineData("c2017")][InlineData("c2018")][InlineData("c2020")][InlineData("c2031")][InlineData("c2032")]
    [InlineData("c2033")][InlineData("c2035")][InlineData("c2037")][InlineData("c2047")][InlineData("c2050")]
    public void BatchContainsThreeSourceSkillSlots(string hero)
    {
        var data=Catalog();
        Assert.Contains(data.heroes,h=>h.id==hero);
        var skills=data.skills.Where(s=>s.heroId==hero).OrderBy(s=>s.slot).ToArray();
        Assert.Equal(new[]{1,2,3},skills.Select(s=>s.slot));
        foreach(var row in skills) Assert.Contains(data.effects,e=>e.skillId==row.id);
    }

    [Theory]
    [InlineData("c2017")][InlineData("c2018")][InlineData("c2020")][InlineData("c2031")][InlineData("c2032")]
    [InlineData("c2033")][InlineData("c2035")][InlineData("c2037")][InlineData("c2047")][InlineData("c2050")]
    public void ActiveSlotsAcceptNormalEnhancedAndSoulBurnCommands(string hero)
    {
        var data=Catalog();
        var slots=data.skills.Where(s=>s.heroId==hero).OrderBy(s=>s.slot).ToArray();
        Assert.Equal(3,slots.Length);
        foreach(var row in slots)
        foreach(int rank in new[]{0,data.enhancements.Count(e=>e.skillId==row.id)})
        {
            var match=Encounter(hero,rank:rank);
            if(row.target=="passive")
            {
                var before=match.Snapshot;
                var rejected=match.Submit(new BattleSkillCommand(before.BattleId,before.RulesVersion,1,"passive",before.CurrentActorId,row.id,null));
                Assert.NotEqual(BattleCommandStatus.Accepted,rejected.Status);
                continue;
            }
            var target=row.target=="one_enemy" || row.target=="two_enemies" ? "enemy1" :
                row.target=="one_ally" || row.target=="one_other_ally" || row.target=="one_ally_including_dead" ? "ally" : null;
            Assert.Contains(Use(match,row.id,target).Events,e=>e.Kind==BattleFlowEventKind.Action);
            if(row.soulBurnCost>0)
                Assert.Contains(Use(Encounter(hero,rank:rank),row.id,target,burn:true).Events,
                    e=>e.Kind==BattleFlowEventKind.Action && e.UseSoulBurn);
        }
    }

    internal const int ExpectedRosterSize = 180;

    internal static BattleCatalogData Catalog()
    {
        using var input=typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        return JsonSerializer.Deserialize<BattleCatalogData>(input,new JsonSerializerOptions {IncludeFields=true})!;
    }

    internal static BattleMatch Encounter(string hero,int awakening=3,int rank=0,ulong seed=17,
        Action<BattleCatalogData>? tune=null,Action<BattleUnit>? actorSetup=null,Action<BattleUnit>? allySetup=null,int allySpeed=1)
    {
        var data=Catalog();tune?.Invoke(data);
        var ids=data.skills.Where(s=>s.heroId==hero).OrderBy(s=>s.slot).Select(s=>s.id).ToArray();
        Assert.Equal(3,ids.Length);
        var form=new BattleUnitForm("normal",hero,ids);
        var actor=BattleUnit.CreateHero("hero",new HeroDefinition(hero,hero,BattleElement.Fire,"warrior","lion",form,
            new HeroGrowthPreset("fixture",5,60000,300000,60000,500000),
            Enumerable.Range(1,6).Select(n=>new HeroAwakeningStep(n,0,0))),new BattleSlot(BattleSide.Ally,1),60,6,awakening);
        BattleUnit Other(string id,BattleSide side,int slot) => BattleUnit.CreateMonster(id,
            new MonsterDefinition(id,id,BattleElement.Dark,new BattleUnitForm("normal",id,new[]{"c1001.s1"})),
            new BattleSlot(side,slot),60,MonsterRank.Normal,new BattleStats(10,5000000,300,id=="ally"?allySpeed:1));
        var ally=Other("ally",BattleSide.Ally,2);actorSetup?.Invoke(actor);allySetup?.Invoke(ally);
        return new BattleMatch("batch02",BattlePreviewFactory.RulesVersion,seed,
            new BattleFormation(new[]{actor,ally,Other("enemy1",BattleSide.Enemy,1),Other("enemy2",BattleSide.Enemy,2)}),
            new BattleSkillResolver(data,enhancementRank:(_,skill)=>Math.Min(rank,data.enhancements.Count(e=>e.skillId==skill)),randomDualChanceBp:0),
            new BattleFlowRules(initialAllySoul:50,openingReadinessMaxBp:0));
    }

    internal static BattleCommandResult Use(BattleMatch match,string skill,string? target=null,bool burn=false)
    {
        var state=match.Snapshot;
        var sequence=state.LastCommandSequence+1;
        var result=match.Submit(new BattleSkillCommand(state.BattleId,state.RulesVersion,sequence,"cmd"+sequence,state.CurrentActorId,skill,target,burn));
        Assert.Equal(BattleCommandStatus.Accepted,result.Status);
        return result;
    }
}
