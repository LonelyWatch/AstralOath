using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch05PrimitivesTests;

public sealed class BattleBatch06PrimitivesTests
{
    [Theory]
    [InlineData(false,20000,2994)] [InlineData(true,20000,5089)]
    [InlineData(false,40000,4490)] [InlineData(true,40000,7634)]
    public void NemunasBurnAddsTargetHealthOnceAndReceivesSoulBurnFact(bool burn,int maximum,int expected)
    {
        var skill=S("hero.s1",1,"one_enemy",true);skill.powerBp=8000;
        skill.burnAttackRateBp=17000;skill.soulBurnCost=10;skill.soulBurnKind="increase_damage";
        var bonus=E(skill.id,4,"impact","target_health_rate_bonus","self",350);bonus.condition="soul_burn";
        var data=D([skill],[E(skill.id,1,"impact","damage"),E(skill.id,2,"impact","normal_hit_only","self",1),
            E(skill.id,3,"impact","target_health_rate_bonus","self",500),bonus]);
        var result=Act(F(data,enemyMaximum:maximum),skill.id,"enemy",burn);
        Assert.Equal(expected,Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.Damage&&e.TargetId=="enemy").Amount);
    }

    internal static BattleMatch F(BattleCatalogData data,int heroHealth=10000,int enemyMaximum=20000,int enemyHealth=-1,
        int rank=0,ulong seed=17,int otherEnemies=0,int allies=0,string first="hero",int defense=0,int heroSpeed=0,int enemySpeed=0,int otherSpeed=0,int? awakening=null)
    {
        BattleUnit U(string id,BattleSide side,int slot)
        {
            var ids=data.skills.Where(s=>s.heroId==id).Select(s=>s.id).ToArray();if(ids.Length==0)ids=[data.skills[0].id];
            int maximum=side==BattleSide.Enemy?enemyMaximum:10000;
            int speed=id=="hero"&&heroSpeed>0?heroSpeed:id=="enemy"&&enemySpeed>0?enemySpeed:id.StartsWith("other")&&otherSpeed>0?otherSpeed:id==first?501:1;
            var unit=id=="hero"&&awakening.HasValue?BattleUnit.CreateHero(id,
                new HeroDefinition(id,id,BattleElement.Dark,"mage","aries",new BattleUnitForm("normal",id,ids),
                    new HeroGrowthPreset("b06fixture",3,60000,900000,60000,501000),Enumerable.Range(1,6).Select(i=>new HeroAwakeningStep(i,0,0))),
                new BattleSlot(side,slot),60,6,awakening.Value):BattleUnit.CreateMonster(id,new MonsterDefinition(id,id,BattleElement.Dark,new BattleUnitForm("normal",id,ids)),
                new BattleSlot(side,slot),60,MonsterRank.Normal,new BattleStats(1000,maximum,defense,speed,0,15000));
            int health=id=="hero"?heroHealth:id=="enemy"&&enemyHealth>=0?enemyHealth:maximum;
            unit.ApplyDamage(unit.Stats.MaxHealth-Math.Min(unit.Stats.MaxHealth,health));return unit;
        }
        var units=new List<BattleUnit>{U("hero",BattleSide.Ally,1),U("enemy",BattleSide.Enemy,1)};
        for(int i=0;i<otherEnemies;i++)units.Add(U("other"+i,BattleSide.Enemy,i+2));
        for(int i=0;i<allies;i++)units.Add(U("ally"+i,BattleSide.Ally,i+2));
        return new BattleMatch("b06-primitives",BattlePreviewFactory.RulesVersion,seed,new BattleFormation(units),
            new BattleSkillResolver(data,enhancementRank:(_,skill)=>Math.Min(rank,data.enhancements.Count(e=>e.skillId==skill)),randomDualChanceBp:0),
            new BattleFlowRules(openingReadinessMaxBp:0,initialAllySoul:80,initialEnemySoul:80));
    }
    internal static BattleCommandResult Act(BattleMatch match,string skill,string? target=null,bool burn=false)
    {
        var s=match.Snapshot;ulong q=s.LastCommandSequence+1;
        var r=match.Submit(new BattleSkillCommand(s.BattleId,s.RulesVersion,q,"b06-"+q,s.CurrentActorId,skill,target!,burn));
        Assert.Equal(BattleCommandStatus.Accepted,r.Status);return r;
    }
}
