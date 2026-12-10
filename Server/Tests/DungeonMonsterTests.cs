using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using AstralOath.Shared.Battle;
using Xunit;
using Xunit.Abstractions;

public sealed class DungeonMonsterTests(ITestOutputHelper output)
{
    private static readonly Lazy<BattleCatalogData> Catalog = new(() =>
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        return JsonSerializer.Deserialize<BattleCatalogData>(stream, new JsonSerializerOptions { IncludeFields = true })!;
    });
    private static readonly BattleOwnedHero[] Allies = [new("c1001", 60, 6, 0), new("c1005", 40, 4, 0)];

    [Theory]
    [InlineData(BattleElement.Fire)] [InlineData(BattleElement.Ice)] [InlineData(BattleElement.Wind)]
    [InlineData(BattleElement.Light)] [InlineData(BattleElement.Dark)]
    public void RealMonsterKeepsConfiguredIdentityStatsLevelRankAndElement(BattleElement element)
    {
        var enemy = Slime("configured-3", 3, element, MonsterRank.Boss);
        var match = BattlePreviewFactory.CreateOwnedEncounter("configured", 37, Catalog.Value, Allies, [enemy], [4, 2]);
        var actual = Assert.Single(match.Snapshot.Units, u => u.Slot.Side == BattleSide.Enemy);
        Assert.Equal("configured-3", actual.InstanceId);
        Assert.Equal("preview.slime", actual.DefinitionId);
        Assert.Equal("battle.preview.slime", actual.NameKey);
        Assert.Equal("preview", actual.Form.Id);
        Assert.Equal("slime", actual.Form.PresentationId);
        Assert.Equal(new[] { BattlePreviewFactory.SlimeSkillId }, actual.Form.SkillIds);
        Assert.Equal(17, actual.Level);
        Assert.Equal(element, actual.Element);
        Assert.Equal(new BattleSlot(BattleSide.Enemy, 3), actual.Slot);
        Assert.Same(enemy.Stats, actual.Stats);
        Assert.Equal(enemy.Stats.MaxHealth, actual.CurrentHealth);
        Assert.Equal(MonsterRank.Boss, actual.MonsterRank);
        Assert.Equal(false, typeof(BattleUnitSnapshot).GetProperty("IsHero", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(actual));
        Assert.Equal(BattleMode.Pve, match.Snapshot.Mode);
        Assert.Equal(0, match.Snapshot.GetSoul(BattleSide.Ally));
        foreach (int slot in new[] { 4, 2 }) Assert.NotNull(match.Snapshot.GetUnit("ally-" + slot));
        var baseline = BattlePreviewFactory.CreateOwned("baseline", 37, Catalog.Value, Allies);
        Assert.Equal(baseline.Snapshot.GetUnit("ally-1").Stats.Attack, match.Snapshot.GetUnit("ally-4").Stats.Attack);
        Assert.Equal(baseline.Snapshot.GetUnit("ally-2").Stats.MaxHealth, match.Snapshot.GetUnit("ally-2").Stats.MaxHealth);
    }

    [Fact]
    public void FourConfiguredEnemiesKeepTheirUnsortedSlotsAndDoNotCreateExtraDefenders()
    {
        var enemies = new[] { Slime("e4", 4), Slime("e1", 1), Slime("e3", 3), Slime("e2", 2) };
        var match = BattlePreviewFactory.CreateOwnedEncounter("four", 9, Catalog.Value, [Allies[0]], enemies);
        Assert.Equal(5, match.Snapshot.Units.Count);
        foreach (var enemy in enemies)
            Assert.Equal(enemy.Slot, match.Snapshot.GetUnit(enemy.InstanceId).Slot);
    }

    [Fact]
    public void ConfiguredSlimeUsesTheRealSkillProgramAndItsActualAttackStat()
    {
        int Hit(int attack)
        {
            var enemy = Slime("slime", 2, BattleElement.Light, attack: attack);
            var match = BattlePreviewFactory.CreateOwnedEncounter("hit", 11, Catalog.Value, [Allies[0]], [enemy]);
            Assert.Equal("slime", match.Snapshot.CurrentActorId);
            int before = match.Snapshot.GetUnit("ally-1").CurrentHealth;
            var result = match.Submit(new BattleSkillCommand("hit", BattlePreviewFactory.RulesVersion, 1,
                "slime-s1", "slime", BattlePreviewFactory.SlimeSkillId, "ally-1", false));
            Assert.Equal(BattleCommandStatus.Accepted, result.Status);
            Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.SourceId == "slime" && e.TargetId == "ally-1" && e.Amount > 0);
            return before - result.Snapshot.GetUnit("ally-1").CurrentHealth;
        }
        int low = Hit(77), high = Hit(777);
        Assert.True(high > low);
    }

    [Theory]
    [InlineData("id")] [InlineData("name")] [InlineData("form")] [InlineData("presentation")]
    [InlineData("skill")] [InlineData("extra")] [InlineData("empty")] [InlineData("hidden")]
    public void UnsupportedMonsterIdentityOrSkillsAreRejected(string invalid)
    {
        var form = new BattleUnitForm(invalid == "form" ? "fake" : "preview",
            invalid == "presentation" ? "fake" : "slime", invalid switch
            {
                "skill" => new[] { "c1001.s1" }, "extra" => new[] { BattlePreviewFactory.SlimeSkillId, "fake.s2" },
                "empty" => Array.Empty<string>(), _ => new[] { BattlePreviewFactory.SlimeSkillId }
            });
        if (invalid == "hidden")
            form = (BattleUnitForm)typeof(BattleUnitForm).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)
                .Single(c => c.GetParameters().Length == 4).Invoke(["preview", "slime", new[] { BattlePreviewFactory.SlimeSkillId }, new[] { "fake.passive" }]);
        var definition = new MonsterDefinition(invalid == "id" ? "fake.monster" : "preview.slime",
            invalid == "name" ? "fake.name" : "battle.preview.slime", BattleElement.Light, form);
        var monster = BattleUnit.CreateMonster("enemy", definition, new BattleSlot(BattleSide.Enemy, 1), 17,
            MonsterRank.Normal, new BattleStats(77, 4000, 250, 1000));
        Assert.Throws<ArgumentException>(() => BattlePreviewFactory.CreateOwnedEncounter("invalid", 3, Catalog.Value, Allies, [monster]));
    }

    [Theory]
    [InlineData("none")] [InlineData("null-list")] [InlineData("five")] [InlineData("null-unit")]
    [InlineData("ally-side")] [InlineData("duplicate-slot")] [InlineData("duplicate-id")] [InlineData("hero")]
    public void InvalidEnemyFormationsAreRejected(string invalid)
    {
        IReadOnlyList<BattleUnit> enemies = invalid switch
        {
            "none" => [], "null-list" => null!, "five" => Enumerable.Range(0, 5).Select(i => Slime("e" + i, i % 4 + 1)).ToArray(),
            "null-unit" => [null!], "ally-side" => [Slime("e", 1, side: BattleSide.Ally)],
            "duplicate-slot" => [Slime("a", 2), Slime("b", 2)], "duplicate-id" => [Slime("a", 1), Slime("a", 2)],
            "hero" => [BattleUnit.CreateHero("e", new HeroDefinition("preview.slime", "battle.preview.slime", BattleElement.Light,
                "knight", "aries", new BattleUnitForm("preview", "slime", [BattlePreviewFactory.SlimeSkillId]),
                new HeroGrowthPreset("fixture", 3, 1000, 1000, 1000, 100000), []), new BattleSlot(BattleSide.Enemy, 1), 1, 3, 0)],
            _ => throw new ArgumentOutOfRangeException(nameof(invalid))
        };
        Assert.Throws<ArgumentException>(() => BattlePreviewFactory.CreateOwnedEncounter("invalid", 3, Catalog.Value, Allies, enemies));
    }

    [Theory]
    [InlineData("none")] [InlineData("null")] [InlineData("five")] [InlineData("null-unit")]
    [InlineData("slots-count")] [InlineData("slots-repeat")] [InlineData("slots-range")]
    public void InvalidOwnedFormationsAndPositionsAreRejected(string invalid)
    {
        IReadOnlyList<BattleOwnedHero> allies = invalid switch
        {
            "none" => [], "null" => null!, "five" => Enumerable.Repeat(Allies[0], 5).ToArray(),
            "null-unit" => [null!], _ => Allies
        };
        int[]? slots = invalid switch { "slots-count" => [1], "slots-repeat" => [1, 1], "slots-range" => [1, 5], _ => null };
        Assert.Throws<ArgumentException>(() => BattlePreviewFactory.CreateOwnedEncounter("invalid", 3, Catalog.Value, allies, [Slime("e", 1)], slots));
    }

    [Theory]
    [InlineData("Create")] [InlineData("CreateOwned")] [InlineData("CreateOwnedDuel")]
    public void ExistingEntryPointsHaveRepeatableSameSeedSnapshotsAndActions(string kind)
    {
        string Trace()
        {
            var match = kind switch
            {
                "Create" => BattlePreviewFactory.Create("legacy", 29, Catalog.Value),
                "CreateOwned" => BattlePreviewFactory.CreateOwned("legacy", 29, Catalog.Value, Allies),
                _ => BattlePreviewFactory.CreateOwnedDuel("legacy", 29, Catalog.Value, Allies, [Allies[1]], [4, 2])
            };
            var frames = new List<object> { new { match.Snapshot, match.OpeningEvents } };
            for (ulong sequence = 1; sequence <= 4 && match.Snapshot.Outcome == BattleOutcome.InProgress; sequence++)
            {
                var actor = match.Snapshot.GetUnit(match.Snapshot.CurrentActorId);
                var target = match.Snapshot.Units.First(u => u.IsAlive && u.Slot.Side != actor.Slot.Side);
                var result = match.Submit(new BattleSkillCommand("legacy", BattlePreviewFactory.RulesVersion, sequence,
                    "legacy-" + sequence, actor.InstanceId, actor.Form.SkillIds[0], target.InstanceId, false));
                Assert.Equal(BattleCommandStatus.Accepted, result.Status);
                frames.Add(new { result.Snapshot, result.Events });
            }
            output.WriteLine("LegacyRawTrace " + kind + " " + JsonSerializer.Serialize(frames));
            var metadata = new DefaultJsonTypeInfoResolver();
            metadata.Modifiers.Add(info =>
            {
                if (info.Type == typeof(BattleUnitSnapshot))
                    info.Properties.Remove(info.Properties.Single(property => property.Name == nameof(BattleUnitSnapshot.MonsterRank)));
            });
            return JsonSerializer.Serialize(frames, new JsonSerializerOptions { TypeInfoResolver = metadata });
        }
        string trace = Trace();
        Assert.Equal(trace, Trace());
        output.WriteLine("LegacyHash " + kind + " " + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(trace))));
        output.WriteLine("LegacyTrace " + kind + " " + trace);
    }

    private static BattleUnit Slime(string id, int slot, BattleElement element = BattleElement.Ice,
        MonsterRank rank = MonsterRank.Normal, BattleSide side = BattleSide.Enemy, int attack = 77) =>
        BattleUnit.CreateMonster(id, new MonsterDefinition("preview.slime", "battle.preview.slime", element,
            new BattleUnitForm("preview", "slime", [BattlePreviewFactory.SlimeSkillId])), new BattleSlot(side, slot),
            17, rank, new BattleStats(attack, 4321, 333, 1000, 0, 15000, 600, 800));
}
