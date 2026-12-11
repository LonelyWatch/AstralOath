using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Dungeons;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class DungeonMonsterWire
{
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;
    private static BattleCatalogData Catalog()
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        return JsonSerializer.Deserialize<BattleCatalogData>(stream, new JsonSerializerOptions { IncludeFields = true })!;
    }
    private static MonsterDefinition Definition(string id = "preview.slime", string name = "battle.preview.slime",
        string form = "preview", string art = "slime", string skill = BattlePreviewFactory.SlimeSkillId) =>
        new(id, name, BattleElement.Dark, new BattleUnitForm(form, art, [skill]));

    [Fact]
    public void ServerJsonCarriesKnownMonsterRankAndNullForHeroes()
    {
        var snapshot = Encounter(MonsterRank.Boss).Snapshot;
        var rows = JsonSerializer.SerializeToElement(snapshot, Json).GetProperty("units").EnumerateArray().ToArray();
        var monster = rows.Single(u => u.GetProperty("definitionId").GetString() == "preview.slime");
        Assert.True(monster.TryGetProperty("monsterRank", out var rank));
        Assert.Equal((int)MonsterRank.Boss, rank.GetInt32());
        foreach (var hero in rows.Where(u => u.GetProperty("definitionId").GetString() != "preview.slime"))
            Assert.Equal(JsonValueKind.Null, hero.GetProperty("monsterRank").ValueKind);
    }

    [Theory]
    [InlineData(MonsterRank.Normal)] [InlineData(MonsterRank.Elite)] [InlineData(MonsterRank.Boss)]
    public void RealServerSlimeSnapshotRoundTripsEverySerializedField(MonsterRank rank)
    {
        var battle = Encounter(rank);
        var result = battle.Submit(new BattleSkillCommand("wire", BattlePreviewFactory.RulesVersion, 1,
            "slime-hit", "enemy", BattlePreviewFactory.SlimeSkillId, "ally-1", false));
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        var source = result.Snapshot.GetUnit("enemy");
        var row = JsonSerializer.SerializeToElement(source, Json);
        var hydrated = Hydrate(row, rank);
        Assert.Equal(JsonSerializer.Serialize(source, Json), JsonSerializer.Serialize(hydrated, Json));
        var units = result.Snapshot.Units.Select(u => u.InstanceId == "enemy" ? hydrated : u).ToArray();
        var snapshot = BattlePresentationWire.Snapshot(result.Snapshot.BattleId, result.Snapshot.RulesVersion,
            result.Snapshot.LastCommandSequence, result.Snapshot.LastEventSequence, result.Snapshot.TurnNumber,
            result.Snapshot.CurrentActorId, result.Snapshot.Outcome, result.Snapshot.AllySoul, result.Snapshot.EnemySoul,
            units, mode: result.Snapshot.Mode);
        Assert.Equal(JsonSerializer.Serialize(result.Snapshot, Json), JsonSerializer.Serialize(snapshot, Json));
        Assert.True(source.Contribution.Damage > 0);
    }

    [Fact]
    public void MissingRankRemainsUnknownRatherThanInventingNormal()
    {
        var row = JsonSerializer.SerializeToElement(Encounter(MonsterRank.Boss).Snapshot.GetUnit("enemy"), Json);
        var unknown = JsonSerializer.SerializeToElement(Hydrate(row, null), Json);
        Assert.True(unknown.TryGetProperty("monsterRank", out var rank));
        Assert.Equal(JsonValueKind.Null, rank.ValueKind);
        Assert.Equal("preview.slime", unknown.GetProperty("definitionId").GetString());
        Assert.Equal(JsonValueKind.Null, unknown.GetProperty("resource").ValueKind);
    }

    [Fact]
    public void DynamicStatusesCooldownsInjuryFlagsAndContributionArePreserved()
    {
        var contribution = new BattleContribution(125, 50, 72, 2, 3, 4, 1, 6);
        var statuses = new[] { BattlePresentationWire.Status(BattleStatusKind.DefenseUp, 2, 6000, "ally", 7) };
        var cooldowns = new Dictionary<string, int> { [BattlePreviewFactory.SlimeSkillId] = 2 };
        var monster = BattlePresentationWire.Monster("dynamic", Definition(), 17, MonsterRank.Elite,
            new BattleSlot(BattleSide.Enemy, 3), new BattleStats(77, 4321, 333, 1000), 2901, 6150,
            cooldowns, statuses, 321, 91, true, true, contribution);
        var row = JsonSerializer.SerializeToElement(monster, Json);
        Assert.Equal(2901, row.GetProperty("currentHealth").GetInt32());
        Assert.Equal(6150, row.GetProperty("readinessBp").GetInt32());
        Assert.Equal(321, row.GetProperty("injuryAmount").GetInt32());
        Assert.Equal(4000, row.GetProperty("maximumHealth").GetInt32());
        Assert.Equal(91, row.GetProperty("openingAttackBonus").GetInt32());
        Assert.True(row.GetProperty("isExtinct").GetBoolean());
        Assert.True(row.GetProperty("lethalProtectionConsumed").GetBoolean());
        Assert.Equal(JsonSerializer.Serialize(contribution, Json), row.GetProperty("contribution").GetRawText());
        Assert.Equal(JsonSerializer.Serialize(cooldowns, Json), row.GetProperty("cooldowns").GetRawText());
        Assert.Equal(JsonSerializer.Serialize(statuses, Json), row.GetProperty("statuses").GetRawText());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("resource").ValueKind);
        Assert.Equal((int)MonsterRank.Elite, row.GetProperty("monsterRank").GetInt32());
    }

    [Theory]
    [InlineData("id")] [InlineData("name")] [InlineData("form")] [InlineData("art")] [InlineData("skill")]
    public void UnsupportedMonsterIdentitiesAreRejected(string invalid)
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.DungeonEnemies")!;
        var source = JsonNode.Parse(stream)!.AsObject();
        var battle = new DungeonBattle();
        Assert.NotEmpty(battle.ParseEnemies(source.ToJsonString()));
        var definition = source["definitions"]![0]!;
        if (invalid == "skill") definition["skillIds"]![0] = "c1001.s1";
        else definition[invalid switch { "id" => "definitionId", "name" => "nameKey", "form" => "formId", _ => "presentationId" }] = "fake.monster";
        // Admission owns the selected catalog. The generic presentation bridge
        // must not reintroduce a preview.slime-only execution whitelist.
        Assert.Throws<InvalidDataException>(() => battle.ParseEnemies(source.ToJsonString()));
    }

    [Fact]
    public void PresentationHydrationPreservesAnAlreadyFrozenDefinitionWithoutAnEmbeddedWhitelist()
    {
        var definition = Definition("archived.monster", "archived.name", "archived.form", "archived.art", "archived.skill");
        var snapshot = BattlePresentationWire.Monster("archive-unit", definition, 17, MonsterRank.Elite,
            new BattleSlot(BattleSide.Enemy, 1), new BattleStats(1, 100, 1, 10), 79, 3210, [], [], 0, 0);
        Assert.Equal(definition.Id, snapshot.DefinitionId);
        Assert.Equal(definition.NameKey, snapshot.NameKey);
        Assert.Equal(definition.InitialForm.Id, snapshot.Form.Id);
        Assert.Equal(definition.InitialForm.PresentationId, snapshot.Form.PresentationId);
        Assert.Equal(definition.InitialForm.SkillIds, snapshot.Form.SkillIds);
        Assert.Equal(MonsterRank.Elite, snapshot.MonsterRank);
        Assert.Equal(79, snapshot.CurrentHealth);
        Assert.Equal(3210, snapshot.ReadinessBp);
        var row = JsonSerializer.SerializeToElement(snapshot, Json);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("resource").ValueKind);
    }

    [Theory]
    [InlineData("definition")] [InlineData("instance")] [InlineData("level")] [InlineData("rank")]
    [InlineData("slot")] [InlineData("stats")] [InlineData("cooldowns")] [InlineData("statuses")]
    public void PresentationHydrationStillRejectsMalformedState(string invalid)
    {
        Assert.ThrowsAny<ArgumentException>(() => BattlePresentationWire.Monster(invalid == "instance" ? "" : "invalid",
            invalid == "definition" ? null! : Definition(), invalid == "level" ? 0 : 17,
            invalid == "rank" ? (MonsterRank)99 : MonsterRank.Normal,
            new BattleSlot(BattleSide.Enemy, invalid == "slot" ? 0 : 1),
            invalid == "stats" ? null! : new BattleStats(1, 100, 1, 10), 100, 0,
            invalid == "cooldowns" ? null! : [], invalid == "statuses" ? null! : [], 0, 0));
    }

    [Fact]
    public void ExistingHeroUnitOverloadsKeepTheirFieldsAndHaveNoMonsterRank()
    {
        var data = Catalog(); var hero = data.heroes.Single(h => h.id == "c1001");
        var stats = new BattleStats(121, 4321, 222, 99);
        var form = new BattleUnitForm(hero.variant, hero.id, ["c1001.s1"]);
        var first = BattlePresentationWire.Unit("hero", hero, 60, BattleElement.Fire,
            new BattleSlot(BattleSide.Ally, 2), form, stats, 3000, 2000, [], [], 0, 123, 456);
        var second = BattlePresentationWire.Unit("hero", hero, 60, BattleElement.Fire,
            new BattleSlot(BattleSide.Ally, 2), form, stats, 3000, 2000, [], [], 0, 123, 456, false);
        var last = BattlePresentationWire.Unit("hero", hero, 60, BattleElement.Fire,
            new BattleSlot(BattleSide.Ally, 2), form, stats, 3000, 2000, [], [], 0, 123, 456, false, false);
        Assert.Equal(JsonSerializer.Serialize(first, Json), JsonSerializer.Serialize(second, Json));
        Assert.Equal(JsonSerializer.Serialize(first, Json), JsonSerializer.Serialize(last, Json));
        var row = JsonSerializer.SerializeToElement(last, Json);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("monsterRank").ValueKind);
        Assert.Equal(hero.id, row.GetProperty("definitionId").GetString());
        Assert.Equal(hero.nameKey, row.GetProperty("nameKey").GetString());
        Assert.Equal(3000, row.GetProperty("currentHealth").GetInt32());
        Assert.Equal(2000, row.GetProperty("readinessBp").GetInt32());
        Assert.Equal(123, row.GetProperty("injuryAmount").GetInt32());
        Assert.Equal(456, row.GetProperty("openingAttackBonus").GetInt32());
        Assert.Same(stats, last.Stats);
    }

    private static BattleMatch Encounter(MonsterRank rank) => BattlePreviewFactory.CreateOwnedEncounter("wire", 11, Catalog(),
        [new BattleOwnedHero("c1001", 60, 6, 0)],
        [BattleUnit.CreateMonster("enemy", Definition(), new BattleSlot(BattleSide.Enemy, 2), 17,
            rank, new BattleStats(777, 4321, 333, 1000, 0))]);

    private static BattleUnitSnapshot Hydrate(JsonElement row, MonsterRank? rank)
    {
        var form = row.GetProperty("form");var stats = row.GetProperty("stats");var slot = row.GetProperty("slot");
        var definition = new MonsterDefinition(row.GetProperty("definitionId").GetString()!, row.GetProperty("nameKey").GetString()!,
            (BattleElement)row.GetProperty("element").GetInt32(), new BattleUnitForm(form.GetProperty("id").GetString()!,
                form.GetProperty("presentationId").GetString()!, form.GetProperty("skillIds").EnumerateArray().Select(x => x.GetString()!)));
        var totals = row.GetProperty("contribution");
        return BattlePresentationWire.Monster(row.GetProperty("instanceId").GetString()!, definition, row.GetProperty("level").GetInt32(), rank,
            new BattleSlot((BattleSide)slot.GetProperty("side").GetInt32(), slot.GetProperty("position").GetInt32()),
            new BattleStats(stats.GetProperty("attack").GetInt32(), stats.GetProperty("maxHealth").GetInt32(),
                stats.GetProperty("defense").GetInt32(), stats.GetProperty("speed").GetInt32(), stats.GetProperty("critChanceBp").GetInt32(),
                stats.GetProperty("critDamageBp").GetInt32(), stats.GetProperty("effectivenessBp").GetInt32(), stats.GetProperty("effectResistanceBp").GetInt32()),
            row.GetProperty("currentHealth").GetInt32(), row.GetProperty("readinessBp").GetInt32(),
            row.GetProperty("cooldowns").EnumerateObject().ToDictionary(x => x.Name, x => x.Value.GetInt32()),
            row.GetProperty("statuses").EnumerateArray().Select(x => BattlePresentationWire.Status((BattleStatusKind)x.GetProperty("kind").GetInt32(),
                x.GetProperty("remainingTurns").GetInt32(), x.GetProperty("strength").GetInt32(), x.GetProperty("sourceId").GetString()!,
                x.GetProperty("instanceId").GetUInt64())).ToArray(), row.GetProperty("injuryAmount").GetInt32(), row.GetProperty("openingAttackBonus").GetInt32(),
            row.GetProperty("isExtinct").GetBoolean(), row.GetProperty("lethalProtectionConsumed").GetBoolean(),
            new BattleContribution(totals.GetProperty("damage").GetInt64(), totals.GetProperty("damageTaken").GetInt64(),
                totals.GetProperty("healing").GetInt64(), totals.GetProperty("kills").GetInt32(), totals.GetProperty("debuffs").GetInt32(),
                totals.GetProperty("buffs").GetInt32(), totals.GetProperty("revives").GetInt32(), totals.GetProperty("firstTurn").GetInt32()));
    }
}
