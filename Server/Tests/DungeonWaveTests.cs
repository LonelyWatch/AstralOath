using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Battle;
using AstralOath.Server.Dungeons;
using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class DungeonWaveTests
{
    /// <summary>无参数。返回 Task，验证无效摘要在连接数据库前被拒绝，新旧局合法指令均可进入存档校验阶段。</summary>
    [Fact]
    public async Task OnlyKnownRuleHashesPassCommandValidationBeforeOpeningDatabase()
    {
        var battle = new DungeonBattle();
        var store = new DungeonStore(new ConfigurationBuilder().Build(), null!, battle, null!);
        var command = new BattlePreviewCommand(BattlePreviewFactory.RulesVersion, 1, "resume", "ally-1",
            "c1001.s1", "enemy-1", false, "unknown") { BattleId = "tie" };
        foreach (var hash in new[] { "unknown", battle.RulesHash, PreviousRulesHash(battle) })
        {
            var error = await Assert.ThrowsAsync<EntryProblem>(() => store.Submit("test", "tie",
                command with { ContentHash = hash }, CancellationToken.None));
            Assert.Equal(hash == "unknown" ? "invalid_dungeon_command" : "database_unavailable", error.Code);
        }
    }

    /// <summary>无参数。返回 void，核对新版选技与上一代副本存档使用独立摘要。</summary>
    [Fact]
    public void NewDungeonRulesDifferFromThePreviousTargetingVersion()
    {
        var battle = new DungeonBattle();
        Assert.Equal("targeting.v5", BattleAiPolicy.TargetingVersion);
        var v4 = PreviousRulesHash(battle, "targeting.v4.dungeon.weighted.v1", 40u);
        Assert.NotEqual(battle.RulesHash, v4);
        Assert.True(battle.SupportsRules(v4));
        Assert.NotEqual(PreviousRulesHash(battle), battle.RulesHash);
    }

    /// <summary>用正式目录 battle、选敌版本 targeting 和战斗规则 version 独立重算旧局摘要，返回 string。</summary>
    private static string PreviousRulesHash(DungeonBattle battle, string targeting = "targeting.v3", uint version = 39u)
    {
        using var artifacts = typeof(DungeonBattle).Assembly.GetManifestResourceStream("AstralOath.ArtifactCatalog")!;
        using var monsters = typeof(DungeonBattle).Assembly.GetManifestResourceStream("AstralOath.MonsterCatalog")!;
        var rules = string.Join("|", "dungeon.v2.waves", battle.BattleHash, version,
            targeting, EquipmentStatCalculator.RulesVersion, Convert.ToHexString(SHA256.HashData(artifacts)),
            Convert.ToHexString(SHA256.HashData(monsters)));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rules)));
    }

    /// <summary>version 是 uint 战斗版本，targeting 是可空 string 选敌版本，空值表示新局。返回 void，核对恢复后选敌和续战。</summary>
    [Theory]
    [InlineData(48u, null)]
    [InlineData(47u, "targeting.v5.dungeon.weighted.v1")]
    [InlineData(46u, "targeting.v5.dungeon.weighted.v1")]
    [InlineData(45u, "targeting.v5.dungeon.weighted.v1")]
    [InlineData(44u, "targeting.v5.dungeon.weighted.v1")]
    [InlineData(43u, "targeting.v5.dungeon.weighted.v1")]
    [InlineData(42u, "targeting.v5.dungeon.weighted.v1")]
    [InlineData(41u, "targeting.v5.dungeon.weighted.v1")]
    [InlineData(40u, "targeting.v5.dungeon.weighted.v1")]
    [InlineData(40u, "targeting.v4.dungeon.weighted.v1")]
    [InlineData(40u, "targeting.v3.dungeon.weighted.v1")]
    [InlineData(39u, "targeting.v3.dungeon.weighted.v1")]
    [InlineData(39u, "targeting.v3")]
    public void MonsterOpeningRestoresItsTargetingPolicyAndAcceptsTheNextCommand(uint version, string? targeting)
    {
        var battle = new DungeonBattle();
        bool restore = targeting != null;
        bool legacy = targeting == "targeting.v3";
        var source = Source();
        source["definitions"]![0]!["element"] = "Fire";
        source["templates"]![0]!["stats"]!["speed"] = 180;
        var formation = Assert.Single(battle.ParseEnemies(source.ToJsonString()));
        var allies = new[] { 3, 1 }.Select(slot => battle.Freeze("owned-" + slot, slot,
            new BattleOwnedHero(slot == 1 ? "c1001" : "c1004", 60, 6, 6))).ToArray();
        var ordered = allies.OrderBy(hero => hero.Slot).ToArray();
        var frozen = battle.FreezeMonsters();
        var hash = targeting != null ? PreviousRulesHash(battle, targeting, version) : battle.RulesHash;
        Assert.Equal(restore, hash != battle.RulesHash);
        var ai = new BattleAiPolicy(battle.Catalog);
        var slots = new HashSet<int>();
        for (ulong seed = 0; seed < 12; seed++)
        {
            var room = battle.Create("tie", seed, allies, formation, frozen, restore ? hash : null);
            var opening = room.Read(0);
            Assert.Equal(version, opening.Snapshot.RulesVersion);
            Assert.Equal(hash, opening.ContentHash);
            var target = opening.Events.First(e => e.Kind == BattleFlowEventKind.Action).TargetId;
            slots.Add(opening.Snapshot.GetUnit(target).Slot.Position);
            var restored = battle.Create("tie", seed, ordered, formation, frozen, hash);
            Assert.Equal(target, restored.Read(0).Events.First(e => e.Kind == BattleFlowEventKind.Action).TargetId);
            var snapshot = opening.Snapshot;
            var choice = ai.ChooseAction(snapshot);
            var command = new BattlePreviewCommand(snapshot.RulesVersion, snapshot.LastCommandSequence + 1,
                "resume", snapshot.CurrentActorId, choice.SkillId, choice.TargetId, choice.UseSoulBurn, hash) { BattleId = "tie" };
            var expected = room.Submit(BattleSide.Ally, command)!;
            var actual = restored.Submit(BattleSide.Ally, command)!;
            Assert.Equal(BattleCommandStatus.Accepted, actual.Status);
            Assert.Equal(JsonSerializer.Serialize(expected.Snapshot, DungeonCatalog.Json),
                JsonSerializer.Serialize(actual.Snapshot, DungeonCatalog.Json));
        }
        // 火属性怪物在规则 48 起优先选择自然属性的三号位。旧版混合属性加权仍可选两个位置。
        Assert.Equal(legacy || version >= 48 ? new[] { 3 } : new[] { 1, 3 }, slots.Order());
        var error = Assert.Throws<EntryProblem>(() => battle.Create("tie", 1, allies, formation, frozen, "unknown"));
        Assert.Equal("battle_content_mismatch", error.Code);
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
