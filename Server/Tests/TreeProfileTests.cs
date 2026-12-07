using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class TreeProfileTests
{
    private const string Profiles = """
        [
            {"heroId":"c4003","attackPercentBp":0,"healthPercentBp":0,"defensePercentBp":500,"speedFlat":9},
            {"heroId":"c4013","attackPercentBp":0,"healthPercentBp":2000,"defensePercentBp":0,"speedFlat":9},
            {"heroId":"c4025","attackPercentBp":0,"healthPercentBp":2500,"defensePercentBp":1500,"speedFlat":0},
            {"heroId":"c4035","attackPercentBp":2000,"healthPercentBp":0,"defensePercentBp":0,"speedFlat":0},
            {"heroId":"c4041","attackPercentBp":0,"healthPercentBp":2000,"defensePercentBp":0,"speedFlat":10}
        ]
        """;

    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };

    [Theory]
    [InlineData("c4003", 703, 5914, 625, 114)]
    [InlineData("c4013", 1081, 5402, 494, 120)]
    [InlineData("c4025", 1144, 6013, 624, 101)]
    [InlineData("c4035", 1313, 4895, 543, 101)]
    [InlineData("c4041", 849, 5256, 662, 111)]
    public void OwnedHeroReceivesItsFullSpecialtyProfile(string id, int attack, int health, int defense, int speed)
    {
        var match = BattlePreviewFactory.CreateOwned("profile", 17, Catalog(Profiles), [new BattleOwnedHero(id, 60, 6, 6)]);
        var stats = match.Snapshot.GetUnit("ally-1").Stats;
        Assert.Equal((attack, health, defense, speed), (stats.Attack, stats.MaxHealth, stats.Defense, stats.Speed));
    }

    [Theory]
    [InlineData(0, 6, 60, 1011)]
    [InlineData(5, 5, 50, 1013)]
    [InlineData(6, 6, 60, 1313)]
    public void OwnedSpecialtyProfileUsesTheActualGrowthAndAwakeningRanks(int rank, int stars, int level, int expectedAttack)
    {
        var match = BattlePreviewFactory.CreateOwned("progress", 17, Catalog(Profiles), [new BattleOwnedHero("c4035", level, stars, rank)]);
        Assert.Equal(expectedAttack, match.Snapshot.GetUnit("ally-1").Stats.Attack);
    }

    [Fact]
    public void OwnedDuelAppliesTheProfileBeforeGearAndArtifactForBothFormations()
    {
        EquipmentPiece[] attackGear = [Piece("critical", "attack", 200, new EquipmentStat("attackPct", 4500))];
        EquipmentPiece[] speedGear = [Piece("speed", "speed", 30), Piece("speed", "health", 0),
            Piece("speed", "health", 0), Piece("speed", "health", 0)];
        var artifact = new ArtifactCatalog(new ArtifactCatalogData
        {
            templates = [new ArtifactCatalogData.Row { id = "profile-fixture", name = "Fixture", icon = "fixture",
                description = "Fixture", stars = 3, baseAttack = 40, baseHealth = 60 }],
            experienceByLevel = Enumerable.Range(0, 31).ToArray(),
            goldPerExperience = 1,
            materialExperience = [1, 1, 1],
            charmExperience = [1, 1, 1],
        }).Get("profile-fixture");
        var lorina = new BattleOwnedHero("c4035", 60, 6, 6, artifact, 0, attackGear);
        var hazel = new BattleOwnedHero("c4041", 60, 6, 6, null, 0, speedGear);
        var match = BattlePreviewFactory.CreateOwnedDuel("geared", 17, Catalog(Profiles), [lorina], [hazel], [3]);

        var ally = match.Snapshot.GetUnit("ally-3").Stats;
        var enemy = match.Snapshot.GetUnit("enemy-1").Stats;
        Assert.Equal((2143, 4955), (ally.Attack, ally.MaxHealth));
        Assert.Equal((168, 5256), (enemy.Speed, enemy.MaxHealth));
    }

    [Fact]
    public void DraftAndMockBothUseOneProfilePerUnitWhenTheyShareADefinition()
    {
        var formation = new[] { "c4035", "c4003", "c4013", "c4035" };
        var data = Catalog(Profiles);
        var mock = BattlePreviewFactory.Create("mock", 17, data, allyHeroIds: formation);
        var duel = BattlePreviewFactory.Create("draft", 17, data, formation, formation, duel: true, mode: BattleMode.Pvp);
        Assert.Equal(1313, mock.Snapshot.GetUnit("ally-1").Stats.Attack);
        Assert.Equal(1313, mock.Snapshot.GetUnit("ally-4").Stats.Attack);
        Assert.Equal(1313, duel.Snapshot.GetUnit("enemy-4").Stats.Attack);
        Assert.Equal(114, duel.Snapshot.GetUnit("enemy-2").Stats.Speed);
    }

    [Fact]
    public void LorinaRetainsHerSkillAttackStacksSeparatelyFromPermanentAttack()
    {
        var fast = new BattleOwnedHero("c4035", 60, 6, 6, null, 0, [Piece("critical", "speed", 300)]);
        var match = BattlePreviewFactory.CreateOwned("stack", 17, Catalog(Profiles), [fast]);
        Assert.Equal("ally-1", match.Snapshot.CurrentActorId);
        var before = match.Snapshot.GetUnit("ally-1");
        Assert.Null(before.GetStatus(BattleStatusKind.AttackMomentum));
        BattleBatch02Tests.Use(match, "c4035.s1", "enemy-1");

        var after = match.Snapshot.GetUnit("ally-1");
        Assert.Equal(1313, after.Stats.Attack);
        Assert.Equal(1000, after.GetStatus(BattleStatusKind.AttackMomentum)?.Strength);
    }

    [Theory]
    [InlineData("""[{"heroId":"c9999"}]""")]
    [InlineData("""[{"heroId":"C4035"}]""")]
    [InlineData("""[{"heroId":"c4035"},{"heroId":"c4035"}]""")]
    [InlineData("""[{"heroId":"c4035","speedFlat":1001}]""")]
    [InlineData("""[{"heroId":"c4035","attackPercentBp":-1}]""")]
    [InlineData("""[{"heroId":"c4035","healthPercentBp":10001}]""")]
    [InlineData("""[{"heroId":"c4035","defensePercentBp":-1}]""")]
    [InlineData("""[null]""")]
    [InlineData("""[{"heroId":" "}]""")]
    public void RejectsInvalidSpecialtyRowsEvenWhenTheHeroWasNotSelected(string profiles)
    {
        var data = Catalog(profiles);
        Assert.ThrowsAny<ArgumentException>(() => BattlePreviewFactory.Create("invalid", 17, data));
    }

    [Fact]
    public void MissingProfileFieldAndExplicitZeroPreserveLegacyPanels()
    {
        var noField = Catalog(null);
        var zero = Catalog("""[{"heroId":"c4035","attackPercentBp":0,"healthPercentBp":0,"defensePercentBp":0,"speedFlat":0}]""");
        var full = Catalog(Profiles);
        var originalRows = noField.heroes.Take(130).ToArray();
        Assert.Equal(130, originalRows.Length);
        Assert.Equal("c3075", originalRows[^1].id);
        foreach (var row in originalRows)
        {
            var hero = new BattleOwnedHero(row.id, row.level, row.stars, row.awakenings);
            Assert.Equal(Panel(noField, hero), Panel(full, hero));
        }

        var lorina = new BattleOwnedHero("c4035", 60, 6, 6);
        Assert.Equal(1144, Panel(noField, lorina)[0]);
        Assert.Equal(Panel(noField, lorina), Panel(zero, lorina));
    }

    private static int[] Panel(BattleCatalogData data, BattleOwnedHero hero)
    {
        var stats = BattlePreviewFactory.CreateOwned("legacy", 17, data, [hero]).Snapshot.GetUnit("ally-1").Stats;
        return [stats.Attack, stats.MaxHealth, stats.Defense, stats.Speed, stats.CritChanceBp, stats.CritDamageBp,
            stats.EffectivenessBp, stats.EffectResistanceBp];
    }

    private static EquipmentPiece Piece(string set, string kind, int value, params EquipmentStat[] substats) =>
        new(set, new EquipmentStat(kind, value), substats);

    private static BattleCatalogData Catalog(string? profiles)
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        var catalog = JsonNode.Parse(stream)!.AsObject();
        var heroes = catalog["heroes"]!.AsArray();
        foreach (string id in new[] { "c4003", "c4013", "c4025", "c4035", "c4041" })
        {
            if (heroes.Any(row => row!["id"]!.GetValue<string>() == id))
                continue;
            // The frozen source predecessor supplies the same growth and awakening rows before
            // the delivery catalog includes the independently selectable specialty form.
            string predecessor = "c3" + id[2..];
            heroes.Add(Clone(heroes.Single(row => row!["id"]!.GetValue<string>() == predecessor), predecessor, id));
            AppendClones("awakeningSteps", "heroId");
            AppendClones("skills", "heroId");
            AppendClones("effects", "skillId");
            AppendClones("enhancements", "skillId");

            void AppendClones(string table, string key)
            {
                var rows = catalog[table]!.AsArray();
                foreach (var row in rows.Where(row => row![key]!.GetValue<string>().Split('.')[0] == predecessor).ToArray())
                    rows.Add(Clone(row, predecessor, id));
            }
        }

        catalog.Remove("specialties");
        if (profiles != null)
            catalog["specialties"] = JsonNode.Parse(profiles);

        return catalog.Deserialize<BattleCatalogData>(Options)!;
    }

    private static JsonNode Clone(JsonNode? row, string predecessor, string id) =>
        JsonNode.Parse(row!.ToJsonString().Replace(predecessor, id, StringComparison.Ordinal))!;
}

