using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Battle;
using AstralOath.Server.Dungeons;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class DungeonWaveTests
{
    [Fact]
    public void MonsterOpeningCanHitEitherTiedSlotAndRestoresTheSameTarget()
    {
        var battle = new DungeonBattle();
        var source = Source();
        source["templates"]![0]!["stats"]!["speed"] = 180;
        var formation = Assert.Single(battle.ParseEnemies(source.ToJsonString()));
        var allies = new[] { 3, 1 }.Select(slot => battle.Freeze("owned-" + slot, slot,
            new BattleOwnedHero("c1001", 60, 6, 6))).ToArray();
        var frozen = battle.FreezeMonsters();
        var slots = new HashSet<int>();
        for (ulong seed = 0; seed < 12; seed++)
        {
            var opening = battle.Create("tie", seed, allies, formation).Read(0);
            var target = opening.Events.First(e => e.Kind == BattleFlowEventKind.Action).TargetId;
            slots.Add(opening.Snapshot.GetUnit(target).Slot.Position);
            var restored = battle.Create("tie", seed, allies, formation, frozen).Read(0);
            Assert.Equal(target, restored.Events.First(e => e.Kind == BattleFlowEventKind.Action).TargetId);
        }
        Assert.Equal(new[] { 1, 3 }, slots.Order());
    }

    [Fact]
    public void FrozenExplicitWavePlanSurvivesSourceEditsAndReplaysOneContinuousEncounter()
    {
        var battle=new DungeonBattle();var author=Source();
        var formation=Assert.Single(battle.ParseEnemies(author.ToJsonString()));
        string frozen=JsonSerializer.Serialize(formation,DungeonCatalog.Json);
        Assert.Equal(2,JsonNode.Parse(frozen)!["waves"]!.AsArray().Count);
        author["templates"]![0]!["stats"]!["maxHealth"]=99999;
        Assert.Equal(frozen,JsonSerializer.Serialize(formation,DungeonCatalog.Json));
        var restored=JsonSerializer.Deserialize<DungeonFormation>(frozen,DungeonCatalog.Json)!;
        var ally=battle.Freeze("owned",1,new BattleOwnedHero("c1001",60,6,6));
        var room=battle.Create("frozen-waves",31,[ally],formation);
        Assert.Equal(1,room.Read(0).Snapshot.Wave?.Index);
        var commands=new List<BattlePreviewCommand>();var events=new List<BattleFlowEvent>();
        var ai=new BattleAiPolicy(battle.Catalog);var snapshot=room.Read(0).Snapshot;
        for(int i=0;i<20 && snapshot.Outcome==BattleOutcome.InProgress;i++)
        {
            var choice=ai.ChooseAction(snapshot);Assert.NotNull(choice);
            var command=new BattlePreviewCommand(snapshot.RulesVersion,snapshot.LastCommandSequence+1,"wave-"+i,snapshot.CurrentActorId,
                choice.SkillId,choice.TargetId,choice.UseSoulBurn,battle.RulesHash){BattleId=snapshot.BattleId};
            var reply=room.Submit(BattleSide.Ally,command)!;Assert.Equal(BattleCommandStatus.Accepted,reply.Status);
            commands.Add(command);events.AddRange(reply.Events);snapshot=reply.Snapshot;
        }
        Assert.Equal(BattleOutcome.AllyVictory,snapshot.Outcome);
        Assert.Single(events,e=>e.Kind.ToString()=="WaveStarted" && e.Amount==2);
        Assert.Single(events,e=>e.Kind==BattleFlowEventKind.BattleEnded);
        var replay=battle.Create("frozen-waves",31,[ally],restored);
        foreach(var command in commands)Assert.Equal(BattleCommandStatus.Accepted,replay.Submit(BattleSide.Ally,command)!.Status);
        Assert.Equal(JsonSerializer.Serialize(snapshot,DungeonCatalog.Json),JsonSerializer.Serialize(replay.Read(0).Snapshot,DungeonCatalog.Json));
    }

    private static JsonObject Source()=>JsonSerializer.SerializeToNode(new
    {
        schema=2,
        definitions=new[]{new{id="fixture_slime",definitionId="preview.slime",nameKey="battle.preview.slime",formId="preview",presentationId="slime",element="Dark",skillIds=new[]{BattlePreviewFactory.SlimeSkillId}}},
        templates=new[]{
            new{id="normal",level=1,rank="Normal",stats=new{attack=1,maxHealth=1,defense=0,speed=1,critChanceBp=0,critDamageBp=15000,effectivenessBp=0,effectResistanceBp=0}},
            new{id="boss",level=1,rank="Boss",stats=new{attack=1,maxHealth=1,defense=0,speed=1,critChanceBp=0,critDamageBp=15000,effectivenessBp=0,effectResistanceBp=0}}},
        formations=new[]{new{id="two_waves",waves=new[]{
            new{id="guards",isBoss=false,units=new[]{new{slot=1,definitionRef="fixture_slime",templateRef="normal"}}},
            new{id="boss",isBoss=true,units=new[]{new{slot=1,definitionRef="fixture_slime",templateRef="boss"}}}}}}
    },DungeonCatalog.Json)!.AsObject();
}
