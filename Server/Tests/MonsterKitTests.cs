using AstralOath.Shared.Battle;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

public sealed class MonsterKitTests
{
    private const string Boss="spirit_d_b_mon1", Guard="skeleton_d_c_mon";

    [Fact]
    public void DarkAltarSecondSkillDamagesAllEnemiesAndSummonsTwoOriginalSkeletonsOnce()
    {
        var match=Create(bossFirst:true,allies:2);var command=Command(match,"sk_m9055_2_1","ally-1");
        BattleCommandResult? result=null;
        var error=Record.Exception(()=>result=match.Submit(command));
        Assert.Null(error);
        Assert.Equal(BattleCommandStatus.Accepted,result!.Status);
        Assert.Equal(2,result.Events.Count(e=>e.Kind==BattleFlowEventKind.Damage));
        var added=result.Events.Where(e=>e.Kind==BattleFlowEventKind.UnitAdded).ToArray();
        Assert.Equal(2,added.Length);
        Assert.All(added,e=>{Assert.Equal(Guard,e.AddedUnit.DefinitionId);Assert.Equal("skeleton_dark",e.AddedUnit.Form.PresentationId);});
        Assert.Equal(2,added.Select(e=>e.AddedUnit.InstanceId).Distinct().Count());
        Assert.Equal(BattleCommandStatus.Duplicate,match.Submit(command).Status);
        Assert.Equal(3,match.Snapshot.Units.Count(u=>u.Slot.Side==BattleSide.Enemy));
    }

    [Fact]
    public void OriginalBossInnateStunImmunityDoesNotBecomeBlanketDebuffImmunity()
    {
        var match=Create(bossFirst:false,allies:1);
        var result=match.Submit(Command(match,"probe","boss"));
        Assert.Equal(BattleCommandStatus.Accepted,result.Status);
        Assert.Null(result.Snapshot.GetUnit("boss").GetStatus(BattleStatusKind.Stun));
        Assert.NotNull(result.Snapshot.GetUnit("boss").GetStatus(BattleStatusKind.DefenseDown));
        Assert.Contains(result.Events,e=>e.Kind==BattleFlowEventKind.EffectRejected && e.StatusKind==BattleStatusKind.Stun);
    }

    [Fact]
    public void Source3031GrowsOnOwnTurnAndCapsAtTenStacks()
    {
        var match=Create(bossFirst:true,allies:2);
        for(int i=1;i<=12;i++)
        {
            var result=match.Submit(Command(match,"sk_m9055_1_1","ally-1"));
            Assert.Equal(BattleCommandStatus.Accepted,result.Status);
            Assert.Equal(Math.Min(10,i+1)*2000,result.Snapshot.GetUnit("boss").GetStatus(BattleStatusKind.AttackMomentum)!.Strength);
        }
    }

    [Fact]
    public void OriginalJapanese3031DescriptionStartsGrowthOnOwnTurnBeforeAnyAttack()
    {
        // Same frozen source text: ターン開始時、攻撃力がUPする。この効果は累積する。
        var match=Create(bossFirst:true,allies:1,nearSpeedAlly:true);
        Assert.Equal("boss",match.Snapshot.CurrentActorId);
        Assert.Equal(2000,match.Snapshot.GetUnit("boss").GetStatus(BattleStatusKind.AttackMomentum)?.Strength??0);
        var attack=match.Submit(Command(match,"sk_m9055_1_1","ally-1"));
        Assert.Equal("ally-1",attack.Snapshot.CurrentActorId);
        Assert.Equal(2000,attack.Snapshot.GetUnit("boss").GetStatus(BattleStatusKind.AttackMomentum)?.Strength??0);
        Assert.DoesNotContain(attack.Events,e=>e.Kind==BattleFlowEventKind.StatusApplied&&e.StatusKind==BattleStatusKind.AttackMomentum);
        var other=match.Submit(Command(match,"probe","boss"));
        Assert.Equal("boss",other.Snapshot.CurrentActorId);
        Assert.Equal(4000,other.Snapshot.GetUnit("boss").GetStatus(BattleStatusKind.AttackMomentum)?.Strength??0);
    }

    [Fact]
    public void RegistryFreezeRetainsOriginalImmunityIdentityAndRejectsMutableSourceEdits()
    {
        var original=Rows();var frozen=new BattleMonsterCatalog(original);
        original.definitions[0].immuneStatusIds[0]="243";
        var exported=frozen.Export();exported.definitions[0].skillIds[0]="changed";
        Assert.Equal(new[]{"205","243","1406"},frozen.ImmuneSourceStatuses(Boss));
        Assert.Equal("sk_m9055_1_1",frozen.GetDefinition(Boss).InitialForm.SkillIds[0]);
    }

    [Fact]
    public void SummonStatsInterpolateTheFrozenProjectNormalAnchorsAndClampDeclaredBounds()
    {
        var options=new JsonSerializerOptions { IncludeFields=true };
        var node=JsonNode.Parse(JsonSerializer.Serialize(Rows(),options))!;
        node["summons"]![0]!["statProfileId"]="normal";
        node["statProfiles"]=JsonNode.Parse("""
            [{"id":"normal","levelPolicy":"clamp","anchors":[
            {"level":1,"attack":100,"maxHealth":1000,"defense":100,"speed":70,"critDamageBp":15000},
            {"level":15,"attack":300,"maxHealth":3000,"defense":200,"speed":90,"critDamageBp":15000}]}]
            """);
        var registry=new BattleMonsterCatalog(JsonSerializer.Deserialize<BattleMonsterCatalog.Data>(node.ToJsonString(),options)!);
        var middle=registry.CreateSummon(Guard,8);
        Assert.Equal((200,2000,150,80),(middle.Stats.Attack,middle.Stats.MaxHealth,middle.Stats.Defense,middle.Stats.Speed));
        Assert.Equal(1,registry.CreateSummon(Guard,0).Level);
        Assert.Equal(15,registry.CreateSummon(Guard,100).Level);
        node["statProfiles"]![0]!["anchors"]![0]!["attack"]=999;
        Assert.Equal(200,registry.CreateSummon(Guard,8).Stats.Attack);
    }

    private static BattleMatch Create(bool bossFirst,int allies,bool nearSpeedAlly=false)
    {
        var registry=new BattleMonsterCatalog(Rows());
        var heroCatalog=new BattleCatalogData { schemaVersion=2,skills=[Skill("probe",1,"one_enemy",10000)],
            effects=[Effect("probe",1,"apply_status_unresistable","Stun",turns:1),Effect("probe",2,"apply_status_unresistable","DefenseDown",turns:2)],
            enhancements=[] };
        var units=Enumerable.Range(1,allies).Select(i=>BattleUnit.CreateMonster("ally-"+i,
            new MonsterDefinition("probe.actor","probe.actor",BattleElement.Dark,new BattleUnitForm("ordinary","probe",["probe"])),
            new BattleSlot(BattleSide.Ally,i),10,MonsterRank.Normal,new BattleStats(1,100000000,0,bossFirst?(nearSpeedAlly?9999:1):10000))).ToList();
        units.Add(BattleUnit.CreateMonster("boss",registry.GetDefinition(Boss),new BattleSlot(BattleSide.Enemy,1),10,
            MonsterRank.Boss,new BattleStats(10,100000000,0,bossFirst?10000:1)));
        return new BattleMatch("monster-kit",29,75,new BattleFormation(units),
            new BattleSkillResolver(heroCatalog,randomDualChanceBp:0,monsters:registry));
    }
    private static BattleSkillCommand Command(BattleMatch match,string skill,string target)=>new("monster-kit",29,
        match.Snapshot.LastCommandSequence+1,"cmd-"+(match.Snapshot.LastCommandSequence+1),match.Snapshot.CurrentActorId,skill,target);
    private static BattleCatalogData.SkillRow Skill(string id,int slot,string target,int attack)=>new() {
        id=id,heroId=Boss,nameKey=id,presentationId=id,slot=slot,target=target,soulBurnKind="none",attackRateBp=attack,powerBp=10000 };
    private static BattleCatalogData.EffectRow Effect(string id,int order,string op,string status="none",string recipient="targets",int turns=0,int value=0,string phase="impact")=>new() {
        skillId=id,order=order,phase=phase,operation=op,status=status,recipient=recipient,chanceBp=10000,turns=turns,value=value };
    private static BattleMonsterCatalog.Data Rows()=>new() {
        schemaVersion=1,
        definitions=[new() { id=Boss,nameKey="chrn_spirit_d_b_mon1",formId="ordinary",presentationId="spirit_dark",element="dark",
            skillIds=["sk_m9055_1_1","sk_m9055_2_1","sk_m9055_3"],immuneStatusIds=["205","243","1406"] },
            new() { id=Guard,nameKey="chrn_skeleton_d_c_mon",formId="ordinary",presentationId="skeleton_dark",element="dark",
                skillIds=["ms_skel_d_daily_1"] }],
        skills=[Skill("sk_m9055_1_1",1,"one_enemy",10000),Skill("sk_m9055_2_1",2,"all_enemies",10000),
            Skill("sk_m9055_3",3,"passive",0),Skill("ms_skel_d_daily_1",1,"one_enemy",8000)],
        effects=[Effect("sk_m9055_1_1",1,"damage"),Effect("sk_m9055_2_1",1,"damage"),
            Effect("sk_m9055_2_1",2,"monster_summon",Guard,"self",phase:"after_attack"),
            Effect("sk_m9055_2_1",3,"monster_summon",Guard,"self",phase:"after_attack"),
            Effect("sk_m9055_3",1,"stack_attack_momentum","AttackMomentum","self",turns:10,value:2000,phase:"turn_start"),
            Effect("ms_skel_d_daily_1",1,"damage")],
        summons=[new() { id=Guard,definitionId=Guard,rank="Normal",statProfileId="normal" }],
        statProfiles=[new() { id="normal",levelPolicy="clamp",anchors=[
            new() { level=1,attack=10,maxHealth=1000,speed=90,critDamageBp=15000 },
            new() { level=10000,attack=10,maxHealth=1000,speed=90,critDamageBp=15000 }] }]
    };
}
