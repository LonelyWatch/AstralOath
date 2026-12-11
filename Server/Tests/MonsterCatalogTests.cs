using System.Reflection;
using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class MonsterCatalogTests
{
    [Fact]
    public void SourceSkeletonEntersAsAMonsterWithItsOwnOriginalSkillAndPresentation()
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        var data = JsonSerializer.Deserialize<BattleCatalogData>(stream, new JsonSerializerOptions { IncludeFields = true })!;
        var form = new BattleUnitForm("ordinary", "skeleton_dark", ["ms_skel_d_daily_1", "ms_skel_d_daily_2"]);
        var source = new MonsterDefinition("skeleton_d_n_mon1", "monster.skeleton_d_n_mon1", BattleElement.Dark, form);
        var enemy = BattleUnit.CreateMonster("source-skeleton", source, new(BattleSide.Enemy, 1), 10,
            MonsterRank.Normal, new BattleStats(120, 4000, 100, 90));
        var method = typeof(BattlePreviewFactory).GetMethod("CreateOwnedEncounter")!;
        var parameters = method.GetParameters();
        object?[] args = parameters.Select(p => p.DefaultValue is DBNull ? null : p.DefaultValue).ToArray();
        args[0] = "source-monster"; args[1] = 32UL; args[2] = data;
        args[3] = new BattleOwnedHero[] { new("c1001", 60, 6, 0) }; args[4] = new BattleUnit[] { enemy }; args[5] = null;
        // The old production entry point compiles and rejects the original monster.
        // Once the independent registry seam is present, exercise that same entry point with its real data.
        var registry = typeof(BattlePreviewFactory).Assembly.GetType("AstralOath.Shared.Battle.BattleMonsterCatalog");
        if (registry != null)
        {
            var rowType = registry.GetNestedType("Data")!;
            const string json = """
                {"schemaVersion":1,"definitions":[{"id":"skeleton_d_n_mon1","nameKey":"monster.skeleton_d_n_mon1","formId":"ordinary","presentationId":"skeleton_dark","element":"dark","skillIds":["ms_skel_d_daily_1","ms_skel_d_daily_2"]}],"skills":[{"id":"ms_skel_d_daily_1","heroId":"skeleton_d_n_mon1","slot":1,"nameKey":"monster.skeleton.s1","presentationId":"c_skeleton_d_skill_01","target":"one_enemy","soulBurnKind":"none","attackRateBp":8000,"powerBp":10000},{"id":"ms_skel_d_daily_2","heroId":"skeleton_d_n_mon1","slot":2,"nameKey":"monster.skeleton.s2","presentationId":"c_skeleton_d_skill_02","target":"one_enemy","soulBurnKind":"none","cooldownTurns":3,"attackRateBp":18500,"powerBp":10000}],"effects":[{"skillId":"ms_skel_d_daily_1","order":1,"phase":"impact","operation":"damage","recipient":"targets","status":"none","chanceBp":10000},{"skillId":"ms_skel_d_daily_2","order":1,"phase":"impact","operation":"damage","recipient":"targets","status":"none","chanceBp":10000}],"summons":[]}
                """;
            var rows = JsonSerializer.Deserialize(json, rowType, new JsonSerializerOptions { IncludeFields = true })!;
            args[Array.FindIndex(parameters, p => p.Name == "monsters")] = Activator.CreateInstance(registry, rows);
        }
        BattleMatch? match = null;
        var error = Record.Exception(() => match = (BattleMatch)method.Invoke(null, args)!);
        Assert.Null(error);
        var actual = Assert.Single(match!.Snapshot.Units, u => u.Slot.Side == BattleSide.Enemy);
        Assert.Equal(source.Id, actual.DefinitionId);
        Assert.Equal("skeleton_dark", actual.Form.PresentationId);
        Assert.Equal(form.SkillIds, actual.Form.SkillIds);
        Assert.Equal(MonsterRank.Normal, actual.MonsterRank);
        Assert.DoesNotContain(data.heroes, row => row.id == source.Id);
    }
}
