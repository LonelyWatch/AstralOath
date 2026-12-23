using AstralOath.Shared.Battle;
using Xunit;

public sealed class MonsterSummonTests
{
    private const string Candle="undeadcd_d_n_mon1",Guard="skeleton_d_c",SkillId="ms_undead_c_d_daily_2";

    /// <summary>验证暗蜡烛的队友仍存活时，即使存在空位也不会召唤新单位。无参数。</summary>
    /// <returns>void，无返回值，由断言检查指令结果、召唤事件和敌方人数。</returns>
    [Fact]
    public void DarkCandleCannotReplaceALivingAllyBySummoningIntoAnUnoccupiedSlot()
    {
        // 日文技能说明要求友军已无法战斗，不能套用暗属性首领的双召唤条件。
        var match=Create(fallen:false);
        var result=Submit(match,SkillId,"ally");
        Assert.Equal(BattleCommandStatus.Accepted,result.Status);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.UnitAdded);
        Assert.Equal(2,result.Snapshot.Units.Count(u=>u.Slot.Side==BattleSide.Enemy));
    }

    [Fact]
    public void DarkCandleReplacesTheActualDefeatedSlotInsteadOfAnEarlierEmptySlot()
    {
        var match=Create(fallen:true);
        var killed=Submit(match,"probe","guard");
        Assert.Equal(0,killed.Snapshot.GetUnit("guard").CurrentHealth);
        Assert.Equal("candle",killed.Snapshot.CurrentActorId);
        var result=Submit(match,SkillId,"ally");
        var added=Assert.Single(result.Events,e=>e.Kind==BattleFlowEventKind.UnitAdded).AddedUnit;
        Assert.Equal(3,added.Slot.Position);
        Assert.Equal(Guard,added.DefinitionId);
        Assert.Null(result.Snapshot.GetUnit("guard"));
    }

    private static BattleCommandResult Submit(BattleMatch match,string skill,string target)=>match.Submit(new BattleSkillCommand(
        "candle-summon",29,match.Snapshot.LastCommandSequence+1,"cmd-"+(match.Snapshot.LastCommandSequence+1),match.Snapshot.CurrentActorId,skill,target));
    private static BattleMatch Create(bool fallen)
    {
        var registry=new BattleMonsterCatalog(new() {
            schemaVersion=1,definitions=[
                new() { id=Candle,nameKey="chrn_"+Candle,formId="ordinary",presentationId="undead_candle",element="dark",skillIds=[SkillId] },
                new() { id=Guard,nameKey="chrn_"+Guard,formId="ordinary",presentationId="skeleton_dark",element="dark",skillIds=["ms_skel_d_1"] }],
            skills=[Skill(SkillId,Candle,"all_enemies"),Skill("ms_skel_d_1",Guard,"one_enemy")],
            effects=[new() { skillId=SkillId,order=1,phase="after_attack",operation="monster_summon",recipient="self",status=Guard,chanceBp=10000,value=1 },
                new() { skillId="ms_skel_d_1",order=1,phase="impact",operation="damage",recipient="targets",status="none",chanceBp=10000 }],
            summons=[new() { id=Guard,definitionId=Guard,rank="Normal",statProfileId="normal" }],
            statProfiles=[new() { id="normal",levelPolicy="clamp",anchors=[new() { level=1,attack=10,maxHealth=1000,speed=90,critDamageBp=15000 }] }]
        });
        var probe=new BattleCatalogData { schemaVersion=2,skills=[Skill("probe","probe","one_enemy")],
            effects=[new() { skillId="probe",order=1,phase="impact",operation="damage",recipient="targets",status="none",chanceBp=10000 }],enhancements=[] };
        var ally=BattleUnit.CreateMonster("ally",new MonsterDefinition("probe","probe",BattleElement.Dark,
            new BattleUnitForm("ordinary","probe",["probe"])),new BattleSlot(BattleSide.Ally,1),1,MonsterRank.Normal,new BattleStats(10000,100000000,0,fallen?10001:1));
        var candle=BattleUnit.CreateMonster("candle",registry.GetDefinition(Candle),new BattleSlot(BattleSide.Enemy,1),1,MonsterRank.Normal,new BattleStats(10,100000000,0,10000));
        var guard=BattleUnit.CreateMonster("guard",registry.GetDefinition(Guard),new BattleSlot(BattleSide.Enemy,3),1,MonsterRank.Normal,new BattleStats(1,10,0,1));
        return new BattleMatch("candle-summon",29,75,new BattleFormation([ally,candle,guard]),new BattleSkillResolver(probe,randomDualChanceBp:0,monsters:registry));
    }
    private static BattleCatalogData.SkillRow Skill(string id,string owner,string target)=>new() {
        id=id,heroId=owner,nameKey=id,presentationId=id,slot=1,target=target,soulBurnKind="none",attackRateBp=10000,powerBp=10000 };
}
