using AstralOath.Shared.Battle;
using Xunit;

public sealed class MonsterBoundaryTests
{
    [Fact]
    public void CheckedOriginalProgramFixtureIsValidBeforeAnyMutation()=>Assert.NotNull(new BattleMonsterCatalog(Rows()));
    [Theory]
    [InlineData("operation","unknown_monster_spell")]
    [InlineData("phase","after_typo")]
    [InlineData("condition","unknown_condition")]
    [InlineData("status","unknown_status")]
    [InlineData("recipient","unknown_recipient")]
    [InlineData("chance","-1")]
    [InlineData("chance","10001")]
    public void InvalidFrozenProgramsAreRejectedBeforeAnEncounterCanChargeResources(string field,string value)
    {
        var data=Rows();var effect=data.effects[0];
        switch(field)
        {
            case "operation":effect.operation=value;break;
            case "phase":effect.phase=value;break;
            case "condition":effect.condition=value;break;
            case "status":effect.operation="apply_status";effect.status=value;effect.turns=1;break;
            case "recipient":effect.recipient=value;break;
            case "chance":effect.chanceBp=int.Parse(value);break;
        }
        Assert.Throws<ArgumentException>(()=>new BattleMonsterCatalog(data));
    }
    [Theory]
    [InlineData("apply_status",60,true)]
    [InlineData("apply_status",61,false)]
    [InlineData("apply_status_unresistable",60,true)]
    [InlineData("apply_status_unresistable",61,false)]
    public void FrozenStatusDurationMatchesTheExecutionLimitBeforeAnEncounterCanChargeResources(string operation,int turns,bool valid)
    {
        var data=Rows();var effect=data.effects[0];
        effect.operation=operation;effect.phase="after_hit";effect.status="DefenseDown";effect.turns=turns;
        if(valid)Assert.NotNull(new BattleMonsterCatalog(data));
        else Assert.Throws<ArgumentException>(()=>new BattleMonsterCatalog(data));
    }
    [Fact]
    public void UndefinedNumericSummonRankIsRejectedBeforeAnEncounterCanChargeResources()
    {
        var data=Rows();
        data.summons=[new(){id="source.summon",definitionId="source.monster",rank="999",statProfileId="normal"}];
        data.statProfiles=[new(){id="normal",levelPolicy="clamp",anchors=[new(){level=1,attack=10,maxHealth=100,defense=0,speed=100}]}];
        Assert.Throws<ArgumentException>(()=>new BattleMonsterCatalog(data));
    }
    private static BattleMonsterCatalog.Data Rows()=>new() {
        schemaVersion=1,definitions=[new() { id="source.monster",nameKey="source.name",formId="ordinary",presentationId="source.body",element="dark",skillIds=["source.skill"] }],
        skills=[new() { id="source.skill",heroId="source.monster",slot=1,target="one_enemy",soulBurnKind="none",attackRateBp=10000,powerBp=10000 }],
        effects=[new() { skillId="source.skill",order=1,phase="impact",operation="damage",recipient="targets",status="none",chanceBp=10000 }],summons=[]
    };
}
