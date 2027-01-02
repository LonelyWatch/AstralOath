using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Dungeons;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;
using AstralOath.Server.Entry;
using Xunit;

public sealed class DungeonTests
{
    private static string Source(string name="Catalog.json")
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "Config", "Dungeons", "Catalog.json")))
            folder = folder.Parent;
        return File.ReadAllText(Path.Combine(folder?.FullName ?? throw new InvalidOperationException("Repository root not found."),
            "Config", "Dungeons", name));
    }

    // 无参数。概率材料只能出自装备本最高两档，不能与保底重复，也不能配置为零概率或必掉。
    [Fact]
    public void ReforgeChanceCannotLeakAcrossTiersOrPayTwice()
    {
        foreach (var (stage, id, qty, bp, fixedToo) in new[]
        {
            ("equipment_50","gold",3,2000,false), ("equipment_50","reforge_crystal",3,2000,true),
            ("equipment_50","reforge_crystal",0,2000,false), ("equipment_50","reforge_crystal",3,0,false),
            ("equipment_60","reforge_crystal",4,10000,false), ("equipment_40","reforge_crystal",4,3000,false),
            ("accessory_60","reforge_crystal",4,3000,false)
        })
        {
            var source = Candidate();
            var row = source["stages"]!.AsArray().Single(x => (string?)x!["id"] == stage)!;
            row["fixedRewards"] = fixedToo ? JsonNode.Parse("""[{"id":"reforge_crystal","quantity":4}]""") : new JsonArray();
            row["chanceRewards"] = new JsonArray(new JsonObject { ["id"] = id, ["quantity"] = qty, ["probabilityBp"] = bp });
            Assert.Throws<InvalidDataException>(() => DungeonCatalog.Parse(Encode(source)));
        }
    }

    // 无参数，核对装备本每次单独抽取。命中区间左闭右开，扫荡只累计命中次数。
    [Fact]
    public void ReforgeChanceRollsPerClearWithoutChangingOrdinaryRewards()
    {
        var catalog = DungeonCatalog.Parse(Source());
        foreach (var stage in catalog.Stages)
        {
            if (stage.Id is not ("equipment_50" or "equipment_60"))
            {
                Assert.Null(stage.ChanceRewards);
                var rewards = DungeonStore.RollMaterials(stage, 2, _ => throw new InvalidOperationException());
                Assert.Equal(stage.FixedRewards.Select(x => x with { Quantity = 2 * x.Quantity }), rewards);
                continue;
            }
            int bp = stage.Difficulty == 6 ? 2000 : 3000;
            int quantity = stage.Difficulty == 6 ? 3 : 4;
            Assert.Empty(stage.FixedRewards);
            Assert.Equal(new DungeonChanceReward("reforge_crystal", quantity, bp), Assert.Single(stage.ChanceRewards!));
            Assert.Empty(DungeonStore.RollMaterials(stage, 1, _ => bp));
            Assert.Equal(quantity, Assert.Single(DungeonStore.RollMaterials(stage, 1, _ => bp-1)).Quantity);
            var draws = new Queue<int>([0, bp, 9999, bp-1]);
            var batch = DungeonStore.RollMaterials(stage, 4, bound => { Assert.Equal(10000, bound); return draws.Dequeue(); });
            Assert.Empty(draws);
            Assert.Equal(new DungeonReward("reforge_crystal", quantity * 2), Assert.Single(batch));
            Assert.Empty(DungeonStore.RollMaterials(stage, 100, _ => 9999));
            Assert.Equal(quantity * 100, Assert.Single(DungeonStore.RollMaterials(stage, 100, _ => 0)).Quantity);
        }
    }

    /// <summary>无参数。核对饰品固定奖励，兼容旧服装备保底配置，拒绝夹带其他道具。</summary>
    [Fact]
    public void ReforgeCrystalsFollowOnlyTheTwoHighestGearTiers()
    {
        var catalog = DungeonCatalog.Parse(Source());
        foreach (var stage in catalog.Stages)
        {
            int count = stage.TypeId == "accessory" ? stage.Difficulty switch { 7 => 8, 6 => 4, _ => 0 } : 0;
            Assert.Equal(count, stage.FixedRewards.SingleOrDefault(x => x.Id == "reforge_crystal")?.Quantity ?? 0);
        }
        foreach (var pair in new[] { ("equipment_40","reforge_crystal"), ("accessory_60","gold"), ("gold_60","reforge_crystal") })
        {
            var source = Candidate();
            var row = source["stages"]!.AsArray().Single(x => x!["id"]!.GetValue<string>() == pair.Item1)!;
            row["fixedRewards"] = new JsonArray(new JsonObject { ["id"] = pair.Item2, ["quantity"] = 8 });
            Assert.Throws<InvalidDataException>(() => DungeonCatalog.Parse(Encode(source)));
        }
    }

    private static JsonObject Candidate() => JsonNode.Parse(Source())!.AsObject();
    private static string Encode(JsonObject value) => value.ToJsonString();

    // 无参数，检查八种副本各有独立入门关及原有难度。返回 void。
    [Fact]
    public void EightTypesIncludeAnIndependentStarterBeforeTheOriginalTiers()
    {
        var catalog = DungeonCatalog.Parse(Source());
        Assert.Equal(8, catalog.Types.Length);
        Assert.Equal(64, catalog.Stages.Length);
        Assert.All(catalog.Types, t => Assert.Equal(Enumerable.Range(0,8), catalog.Stages.Where(s => s.TypeId == t.Id).Select(s => s.Difficulty)));
    }

    // 无参数，检查解锁后旧难度仍然可选。返回 void。
    [Fact]
    public void ImmediateUnlockKeepsLowerDifficultiesAvailable()
    {
        var catalog = DungeonCatalog.Parse(Source());
        Assert.Equal(32, catalog.Available(27).Length);
        Assert.Equal([1,1,10,20], catalog.Available(27).Where(s => s.TypeId == "gold").Select(s => s.UnlockRank));
    }

    [Theory]
    [InlineData("schema", 2)]
    [InlineData("schema", 0)]
    public void UnsupportedSchemaRejected(string field, int value)
    {
        var source = Candidate(); source[field] = value;
        Assert.Throws<InvalidDataException>(() => DungeonCatalog.Parse(Encode(source)));
    }

    // 无参数，确保历史来源标记不影响运行时副本目录。返回 void。
    [Fact]
    public void RuntimeIgnoresHistoricalSourcePins()
    {
        var source = Candidate();
        source["provenance"]!["sourcePins"]![0]!["sha256"] = "changed-by-unrelated-code";
        source["references"]!["rankExperience"] = "not-a-server-file-input.json";
        var catalog = DungeonCatalog.Parse(Encode(source));
        Assert.Equal(64, catalog.Stages.Length);
    }

    [Theory]
    [InlineData("energyCost", 0)]
    [InlineData("accountExperience", -1)]
    [InlineData("unlockRank", 0)]
    [InlineData("difficulty", 8)]
    public void InvalidStageNumbersRejected(string field, int value)
    {
        var source = Candidate(); source["stages"]![0]![field] = value;
        Assert.Throws<InvalidDataException>(() => DungeonCatalog.Parse(Encode(source)));
    }

    [Fact]
    public void DuplicateStageAndMissingDifficultyRejected()
    {
        var source = Candidate(); source["stages"]![1] = source["stages"]![0]!.DeepClone();
        Assert.Throws<InvalidDataException>(() => DungeonCatalog.Parse(Encode(source)));
    }

    [Fact]
    public void OperatorCanChangePositiveRewardsWithoutRestartOrSourceHashChange()
    {
        var source = Candidate(); source["stages"]![34]!["fixedRewards"]![0]!["quantity"] = 48001;
        var changed = DungeonCatalog.Parse(Encode(source));
        var original = DungeonCatalog.Parse(Source());
        Assert.Equal(48001, changed.Stage("gold_60").FixedRewards.Single().Quantity);
        Assert.NotEqual(original.Hash, changed.Hash);
    }

    [Fact]
    public void EquipmentProbabilitiesRemainIntegerAndTotalTenThousand()
    {
        var source = Candidate(); source["equipmentDropTables"]![0]!["rows"]![0]!["probabilityBp"] = 3619;
        Assert.Throws<InvalidDataException>(() => DungeonCatalog.Parse(Encode(source)));
    }

    [Fact]
    public void UnknownRewardAndWrongFamilyRejected()
    {
        foreach (var id in new[] {"unknown", "ma_awakenjump_1", "ma_est2j"})
        {
            var source = Candidate(); source["stages"]![14]!["fixedRewards"]![0]!["id"] = id;
            Assert.Throws<InvalidDataException>(() => DungeonCatalog.Parse(Encode(source)));
        }
    }

    [Fact]
    public void SlotAndSetWeightsRejectUnsupportedIdentities()
    {
        foreach (var pool in new[] {"slots", "sets"})
        {
            var source = Candidate(); source["types"]![0]!["equipmentSelection"]![pool]![0]!["id"] = "unknown";
            Assert.Throws<InvalidDataException>(() => DungeonCatalog.Parse(Encode(source)));
        }
    }

    [Fact]
    public void WeightedChoiceUsesExactInclusiveLowerExclusiveUpperBoundaries()
    {
        DungeonWeight[] rows = [new("first",2500),new("second",7500)];
        Assert.Equal(0, DungeonCatalog.Roll(rows, n => { Assert.Equal(10000,n); return 2499; }));
        Assert.Equal(1, DungeonCatalog.Roll(rows, _ => 2500));
        Assert.Equal(1, DungeonCatalog.Roll(rows, _ => 9999));
        Assert.Throws<InvalidDataException>(() => DungeonCatalog.Roll(rows, _ => 10000));
    }

    private static Dictionary<string,int> Skills(DungeonBattle battle,string hero) => battle.Catalog.skills
        .Where(s=>s.heroId==hero && !s.hidden && s.slot is >=1 and <=3).ToDictionary(s=>s.id,_=>0);
    private static DungeonFormation Enemy(DungeonBattle battle) => new("test_enemy",[
        new(1,"c1001",1,3,0,null,0,[],Skills(battle,"c1001"))]);
    private static string Enemies(DungeonFormation formation) => JsonSerializer.Serialize(new{schema=1,formations=new[]{formation}},DungeonCatalog.Json);

    [Fact]
    public void ExplicitEnemyFormationIsRequiredAndValidatedAgainstRealCatalog()
    {
        var battle=new DungeonBattle(); var expected=Enemy(battle);
        var actual=Assert.Single(battle.ParseEnemies(Enemies(expected)));
        Assert.Equal(expected.Id,actual.Id);
        Assert.Equal("c1001",Assert.Single(actual.Units).HeroId);
        Assert.Throws<InvalidDataException>(()=>battle.ParseEnemies("{\"schema\":1,\"formations\":[]}"));
    }

    [Theory]
    [InlineData("heroId","unknown")]
    [InlineData("slot","3")]
    [InlineData("level","61")]
    [InlineData("stars","2")]
    [InlineData("awakenings","4")]
    public void InvalidEnemyIdentityOrGrowthNeverFallsBackToDefaultRoster(string field,string value)
    {
        var battle=new DungeonBattle();var node=JsonNode.Parse(Enemies(Enemy(battle)))!;
        node["formations"]![0]!["units"]![0]![field]=field=="heroId"?JsonValue.Create(value):JsonValue.Create(int.Parse(value));
        Assert.Throws<InvalidDataException>(()=>battle.ParseEnemies(node.ToJsonString()));
    }

    [Fact]
    public void EnemySkillRanksMustBeExplicitAndOwned()
    {
        var battle=new DungeonBattle();var enemy=Enemy(battle);
        Assert.Throws<InvalidDataException>(()=>battle.ParseEnemies(Enemies(enemy with{Units=[enemy.Units[0] with{SkillRanks=[]}]})));
        Assert.Throws<InvalidDataException>(()=>battle.ParseEnemies(Enemies(enemy with{Units=[enemy.Units[0] with{SkillRanks=new(){["foreign_skill"]=0}}]})));
    }

    [Fact]
    public void LegalPveBattleUsesFrozenFormationAndEngineVictoryAndCanReplayCommands()
    {
        var battle=new DungeonBattle();var enemy=Enemy(battle);
        DungeonHero[] allies=[new("owned",3,"c1005",60,6,6,null,0,[],Skills(battle,"c1005"))];
        var room=battle.Create("dungeon-test",87,allies,enemy);
        var opening=room.Read(0).Snapshot;
        Assert.Equal(3,opening.Units.Single(u=>u.Slot.Side==BattleSide.Ally).Slot.Position);
        Assert.Equal(BattleMode.Pve,opening.Mode);
        var commands=new List<BattlePreviewCommand>();
        var policy=new BattleAiPolicy(battle.Catalog);var snapshot=opening;
        for(int n=0;n<60 && snapshot.Outcome==BattleOutcome.InProgress;n++)
        {
            var choice=policy.ChooseAction(snapshot);Assert.NotNull(choice);
            var command=new BattlePreviewCommand(snapshot.RulesVersion,snapshot.LastCommandSequence+1,"test-"+n,
                snapshot.CurrentActorId,choice.SkillId,choice.TargetId,choice.UseSoulBurn,battle.RulesHash){BattleId=snapshot.BattleId};
            var reply=room.Submit(BattleSide.Ally,command);Assert.NotNull(reply);
            Assert.Equal(BattleCommandStatus.Accepted,reply.Status);commands.Add(command);snapshot=reply.Snapshot;
        }
        Assert.Equal(BattleOutcome.AllyVictory,snapshot.Outcome);
        var restored=battle.Create("dungeon-test",87,allies,enemy);
        foreach(var command in commands) Assert.Equal(BattleCommandStatus.Accepted,restored.Submit(BattleSide.Ally,command)!.Status);
        Assert.Equal(JsonSerializer.Serialize(snapshot,DungeonCatalog.Json),JsonSerializer.Serialize(restored.Read(0).Snapshot,DungeonCatalog.Json));
    }

    [Fact]
    public void RequestCanonicalizationKeepsEmptyPositionsAndNormalizesGuidCase()
    {
        var value=DungeonStore.Canonical(new("AABBCCDD00112233445566778899AABB",["FFEEDDCC00112233445566778899AABB","","00112233445566778899AABBCCDDEEFF"]));
        Assert.Equal("aabbccdd00112233445566778899aabb",value.RequestId);
        Assert.Equal(["ffeeddcc00112233445566778899aabb","","00112233445566778899aabbccddeeff"],value.HeroInstanceIds);
    }

    [Fact]
    public void RequestHashFreezesStageAndPositionsAndExcludesRequestIdentity()
    {
        var input=new DungeonStart(Guid.NewGuid().ToString("N"),[Guid.NewGuid().ToString("N"),"",Guid.NewGuid().ToString("N")]);
        var original=DungeonStore.RequestHash("gold_1",input);
        Assert.Equal(32,original.Length);
        Assert.Equal(original,DungeonStore.RequestHash("gold_1",input with{RequestId=Guid.NewGuid().ToString("N")}));
        Assert.NotEqual(original,DungeonStore.RequestHash("gold_10",input));
        Assert.NotEqual(original,DungeonStore.RequestHash("gold_1",input with{HeroInstanceIds=input.HeroInstanceIds.Where(s=>s!="").ToArray()}));
    }

    [Theory]
    [InlineData("not-guid",false)]
    [InlineData("00000000000000000000000000000000",false)]
    [InlineData("00112233445566778899aabbccddeeff",true)]
    public void InvalidRequestsRejectBeforeOpeningDatabase(string request,bool duplicate)
    {
        string hero=Guid.NewGuid().ToString("N");
        Assert.Throws<EntryProblem>(()=>DungeonStore.Canonical(new(request,duplicate?[hero,hero]:[hero])));
        Assert.Throws<EntryProblem>(()=>DungeonStore.Canonical(new(Guid.NewGuid().ToString("N"),["","",""])));
        Assert.Throws<EntryProblem>(()=>DungeonStore.Canonical(null));
    }

    [Fact]
    public void OperatorCanChangeUnlockRankWithoutChangingHistoricalStageIdentity()
    {
        var node=Candidate();node["stages"]![1]!["unlockRank"]=8;
        var catalog=DungeonCatalog.Parse(Encode(node));
        Assert.Equal(8,catalog.Stage("equipment_10").UnlockRank);
        Assert.Equal(["equipment_starter","equipment_1","equipment_10"],catalog.Available(8).Where(s=>s.TypeId=="equipment").Select(s=>s.Id));
    }

    [Fact]
    public void StageIdentityIsUniqueAsciiRatherThanDerivedFromUnlockGate()
    {
        var node=Candidate();node["stages"]![0]!["id"]="equipment_intro";
        Assert.Equal(1,DungeonCatalog.Parse(Encode(node)).Stage("equipment_intro").Difficulty);
        node["stages"]![0]!["id"]="bad/identity";
        Assert.Throws<InvalidDataException>(()=>DungeonCatalog.Parse(Encode(node)));
    }

    [Theory]
    [InlineData("unlockRank",10001)]
    [InlineData("unlockRank",20)]
    [InlineData("difficulty",1)]
    public void DifficultiesMustHaveUniqueOrderAndIncreasingFiniteRankGates(string key,int value)
    {
        var node=Candidate();node["stages"]![1]![key]=value;
        Assert.Throws<InvalidDataException>(()=>DungeonCatalog.Parse(Encode(node)));
    }

    private static JsonObject MonsterSource()
    {
        var definitions=new[]{"Fire","Ice","Wind","Dark"}.Select(element=>new
        {
            id="slime_"+element.ToLowerInvariant(),definitionId="preview.slime",nameKey="battle.preview.slime",
            formId="preview",presentationId="slime",element,skillIds=new[]{BattlePreviewFactory.SlimeSkillId}
        }).ToArray();
        var templates=new[]{new{id="tier_1_normal",level=1,rank="Normal",stats=new
        {attack=22,maxHealth=220,defense=35,speed=76,critChanceBp=0,critDamageBp=15000,effectivenessBp=0,effectResistanceBp=0}},
            new{id="tier_1_boss",level=1,rank="Boss",stats=new
        {attack=33,maxHealth=330,defense=45,speed=86,critChanceBp=0,critDamageBp=15000,effectivenessBp=0,effectResistanceBp=0}}};
        var formations=new[]{new{id="difficulty_1",units=new[]{
            new{slot=1,definitionRef="slime_fire",templateRef="tier_1_normal"},
            new{slot=2,definitionRef="slime_ice",templateRef="tier_1_normal"},
            new{slot=3,definitionRef="slime_dark",templateRef="tier_1_boss"}}}};
        return JsonSerializer.SerializeToNode(new{schema=1,definitions,templates,formations},DungeonCatalog.Json)!.AsObject();
    }

    [Fact]
    public void NewMonsterTemplatesPermitLevel120AndReject121()
    {
        var source=MonsterSource();
        source["templates"]![1]!["level"]=120;
        var battle=new DungeonBattle();
        Assert.Equal(120,Assert.Single(battle.ParseEnemies(source.ToJsonString())).Units.Last().Level);
        source["templates"]![1]!["level"]=121;
        Assert.Throws<InvalidDataException>(()=>battle.ParseEnemies(source.ToJsonString()));
    }

    [Fact]
    public void MonsterReferencesResolveIntoSelfContainedFrozenFormation()
    {
        var battle=new DungeonBattle();var source=MonsterSource();
        var formation=Assert.Single(battle.ParseEnemies(source.ToJsonString()));
        var frozen=JsonSerializer.SerializeToElement(formation,DungeonCatalog.Json);
        var monster=frozen.GetProperty("units")[0].GetProperty("monster");
        Assert.Equal("preview.slime",monster.GetProperty("definitionId").GetString());
        Assert.Equal("Fire",monster.GetProperty("element").GetString());
        Assert.Equal(220,monster.GetProperty("stats").GetProperty("maxHealth").GetInt32());
        source["templates"]![0]!["stats"]!["maxHealth"]=999;
        Assert.Equal(220,JsonSerializer.SerializeToElement(formation,DungeonCatalog.Json).GetProperty("units")[0].GetProperty("monster").GetProperty("stats").GetProperty("maxHealth").GetInt32());
        var restored=JsonSerializer.Deserialize<DungeonFormation>(frozen.GetRawText(),DungeonCatalog.Json)!;
        Assert.Equal(frozen.GetRawText(),JsonSerializer.SerializeToElement(restored,DungeonCatalog.Json).GetRawText());
    }

    [Theory]
    [InlineData("definitions",0,"definitionId","other.monster")]
    [InlineData("definitions",0,"element","Light")]
    [InlineData("definitions",0,"element","0")]
    [InlineData("definitions",0,"element","fire")]
    [InlineData("definitions",0,"presentationId","unknown")]
    [InlineData("templates",0,"rank","0")]
    [InlineData("templates",0,"rank","boss")]
    public void UnsupportedMonsterIdentityOrEnumIsRejected(string section,int index,string key,string value)
    {
        var node=MonsterSource();node[section]![index]![key]=value;
        Assert.Throws<InvalidDataException>(()=>new DungeonBattle().ParseEnemies(node.ToJsonString()));
    }

    [Theory]
    [InlineData("attack",-1)]
    [InlineData("maxHealth",0)]
    [InlineData("maxHealth",1000000001)]
    [InlineData("speed",0)]
    [InlineData("critChanceBp",10001)]
    [InlineData("effectResistanceBp",-1)]
    public void MonsterStatsMustHaveFiniteValidConfiguredBounds(string key,int value)
    {
        var node=MonsterSource();node["templates"]![0]!["stats"]![key]=value;
        Assert.Throws<InvalidDataException>(()=>new DungeonBattle().ParseEnemies(node.ToJsonString()));
    }

    [Fact]
    public void MonsterDuplicateReferencesUnknownSkillsAndMissingStatsAreRejected()
    {
        Action<JsonObject>[] mutate=[
            n=>n["definitions"]![1]!["id"]="slime_fire",
            n=>n["templates"]![1]!["id"]="tier_1_normal",
            n=>n["formations"]![0]!["units"]![0]!["definitionRef"]="unknown",
            n=>n["formations"]![0]!["units"]![0]!["templateRef"]="unknown",
            n=>n["formations"]![0]!["units"]![1]!["slot"]=1,
            n=>n["definitions"]![0]!["skillIds"]![0]="unknown",
            n=>n["templates"]![0]!["stats"]!.AsObject().Remove("defense"),
            n=>n.Remove("templates")];
        foreach(var change in mutate)
        {var node=MonsterSource();change(node);Assert.Throws<InvalidDataException>(()=>new DungeonBattle().ParseEnemies(node.ToJsonString()));}
    }

    [Fact]
    public void ResolvedMonsterBattleUsesConfiguredStatsSkillsAndStableReplay()
    {
        var battle=new DungeonBattle();var source=MonsterSource();
        // Make the real automatic enemy path observable before the strong ally can end this small encounter.
        source["templates"]![0]!["stats"]!["speed"]=200;source["templates"]![1]!["stats"]!["speed"]=200;
        var formation=Assert.Single(battle.ParseEnemies(source.ToJsonString()));
        DungeonHero[] allies=[new("owned",2,"c1005",60,6,6,null,0,[],Skills(battle,"c1005"))];
        var room=battle.Create("monster-live",912,allies,formation);var opening=room.Read(0).Snapshot;
        var monsters=opening.Units.Where(u=>u.Slot.Side==BattleSide.Enemy).OrderBy(u=>u.Slot.Position).ToArray();
        Assert.Equal(3,monsters.Length);Assert.All(monsters,u=>Assert.Equal("preview.slime",u.DefinitionId));
        Assert.Equal([220,220,330],monsters.Select(u=>u.MaximumHealth));
        Assert.Equal([22,22,33],monsters.Select(u=>u.Stats.Attack));
        Assert.Equal([BattleElement.Fire,BattleElement.Ice,BattleElement.Dark],monsters.Select(u=>u.Element));
        Assert.Equal("Boss",JsonSerializer.SerializeToElement(formation,DungeonCatalog.Json).GetProperty("units")[2].GetProperty("monster").GetProperty("rank").GetString());
        Assert.Contains(room.Read(0).Events,e=>e.SourceId?.StartsWith("enemy-",StringComparison.Ordinal)==true && e.SkillId==BattlePreviewFactory.SlimeSkillId);
        var commands=new List<BattlePreviewCommand>();var ai=new BattleAiPolicy(battle.Catalog);var snapshot=opening;
        for(int n=0;n<100 && snapshot.Outcome==BattleOutcome.InProgress;n++)
        {
            var choice=ai.ChooseAction(snapshot);Assert.NotNull(choice);
            var command=new BattlePreviewCommand(snapshot.RulesVersion,snapshot.LastCommandSequence+1,"monster-"+n,
                snapshot.CurrentActorId,choice.SkillId,choice.TargetId,choice.UseSoulBurn,battle.RulesHash){BattleId=snapshot.BattleId};
            var reply=room.Submit(BattleSide.Ally,command)!;Assert.Equal(BattleCommandStatus.Accepted,reply.Status);
            commands.Add(command);snapshot=reply.Snapshot;
        }
        Assert.Equal(BattleOutcome.AllyVictory,snapshot.Outcome);
        var restored=battle.Create("monster-live",912,allies,JsonSerializer.Deserialize<DungeonFormation>(JsonSerializer.Serialize(formation,DungeonCatalog.Json),DungeonCatalog.Json)!);
        foreach(var command in commands)Assert.Equal(BattleCommandStatus.Accepted,restored.Submit(BattleSide.Ally,command)!.Status);
        Assert.Equal(JsonSerializer.Serialize(snapshot,DungeonCatalog.Json),JsonSerializer.Serialize(restored.Read(0).Snapshot,DungeonCatalog.Json));
    }

    [Fact]
    public void MonsterSchemaOverflowReturnsConfigurationError()
    {
        var node=MonsterSource();node["schema"]=1e40;
        Assert.Throws<InvalidDataException>(()=>new DungeonBattle().ParseEnemies(node.ToJsonString()));
    }

    /// <summary>无参数，返回 void。逐关核验开放等级、真实首领、波次和冻结后重新创建的单位。</summary>
    [Fact]
    public void AuthorFormationsUseUnlockRankForWavesAndRealFinalBosses()
    {
        var battle=new DungeonBattle();var source=Source("Enemies.json");var formations=battle.ParseEnemies(source);
        var catalog=DungeonCatalog.Parse(Source());
        using var author=JsonDocument.Parse(source);
        var definitions=author.RootElement.GetProperty("definitions").EnumerateArray().ToDictionary(d=>d.GetProperty("id").GetString()!);
        var templates=author.RootElement.GetProperty("templates").EnumerateArray().ToDictionary(t=>t.GetProperty("id").GetString()!);
        var plans=author.RootElement.GetProperty("formations").EnumerateArray().ToDictionary(f=>f.GetProperty("id").GetString()!);
        Assert.Equal(64,formations.Length);
        Assert.Equal(catalog.Stages.Select(s=>s.EnemyRef).Order(),formations.Select(f=>f.Id).Order());
        DungeonHero[] allies=[new("owned",4,"c1005",60,6,6,null,0,[],Skills(battle,"c1005"))];
        var frozenMonsters=battle.FreezeMonsters();
        foreach(var formation in formations)
        {
            var stage=catalog.Stages.Single(s=>s.EnemyRef==formation.Id);
            int waveCount=stage.UnlockRank>=40?3:2;
            Assert.NotNull(formation.Waves);Assert.Equal(waveCount,formation.Waves.Length);
            Assert.Equal(3,formation.Units.Length);
            var frozen=JsonSerializer.Serialize(formation,DungeonCatalog.Json);
            var restored=JsonSerializer.Deserialize<DungeonFormation>(frozen,DungeonCatalog.Json)!;
            Assert.Equal(frozen,JsonSerializer.Serialize(restored,DungeonCatalog.Json));
            var opening=battle.Create("author-"+formation.Id,139,allies,restored,frozenMonsters).Read(0);
            var first=opening.OpeningSnapshot??opening.Snapshot;
            Assert.Equal(1,first.Wave!.Index);Assert.Equal(waveCount,first.Wave.Count);
            Assert.False(first.Wave.IsBoss);
            int difficulty=stage.Difficulty;
            int[] levels=[20,35,50,65,80,95,110];
            var sourceWaves=plans[formation.Id].GetProperty("waves").EnumerateArray().ToArray();
            for(int waveIndex=0;waveIndex<restored.Waves!.Length;waveIndex++)
            {
                var wave=restored.Waves[waveIndex];var sourceWave=sourceWaves[waveIndex];
                Assert.Equal(sourceWave.GetProperty("id").GetString(),wave.Id);
                Assert.Equal(waveIndex==waveCount-1,wave.IsBoss);Assert.Equal(wave.IsBoss?1:3,wave.Units.Length);
                if(wave.IsBoss)
                {
                    var boss=Assert.Single(wave.Units).Monster!;
                    Assert.Equal("Boss",boss.Rank);
                    Assert.Contains(boss.DefinitionId,new[]{"spirit_d_b_mon1","spirit_f_b_tue1","spirit_i_b_web1","spirit_w_b_thu1","spirit_l_b_fri1"});
                }
                var update=waveIndex==0?opening:battle.Create("author-"+formation.Id+"-boss",139,allies,
                    new DungeonFormation(formation.Id+"-boss",wave.Units),frozenMonsters).Read(0);
                var snapshot=update.OpeningSnapshot??update.Snapshot;
                Assert.Equal(BattleMode.Pve,snapshot.Mode);
                Assert.Equal(wave.Units.Length,snapshot.Units.Count(u=>u.Slot.Side==BattleSide.Enemy));
                foreach(var enemy in wave.Units)
                {
                    Assert.NotNull(enemy.Monster);Assert.Equal(0,enemy.Stars);Assert.Equal(0,enemy.Awakenings);
                    var reference=sourceWave.GetProperty("units").EnumerateArray().Single(u=>u.GetProperty("slot").GetInt32()==enemy.Slot);
                    var definition=definitions[reference.GetProperty("definitionRef").GetString()!];
                    var template=templates[reference.GetProperty("templateRef").GetString()!];
                    var actual=Assert.Single(snapshot.Units,u=>u.Slot.Side==BattleSide.Enemy && u.Slot.Position==enemy.Slot);
                    Assert.Equal(definition.GetProperty("definitionId").GetString(),actual.DefinitionId);
                    Assert.NotEqual("preview.slime",actual.DefinitionId);
                    Assert.Equal(definition.GetProperty("nameKey").GetString(),actual.NameKey);
                    Assert.Equal(definition.GetProperty("formId").GetString(),actual.Form.Id);
                    Assert.Equal(definition.GetProperty("presentationId").GetString(),actual.Form.PresentationId);
                    Assert.Equal(definition.GetProperty("skillIds").EnumerateArray().Select(s=>s.GetString()),actual.Form.SkillIds);
                    Assert.Equal(definition.GetProperty("element").GetString(),actual.Element.ToString());
                    Assert.Equal(template.GetProperty("level").GetInt32(),actual.Level);
                    Assert.Equal(difficulty==0 ? 1 : levels[difficulty-1]+(wave.IsBoss?10:0),actual.Level);
                    Assert.Equal(Enum.Parse<MonsterRank>(template.GetProperty("rank").GetString()!),actual.MonsterRank);
                    var stats=template.GetProperty("stats");
                    Assert.Equal(new[]{"attack","maxHealth","defense","speed","critChanceBp","critDamageBp","effectivenessBp","effectResistanceBp"}.Select(k=>stats.GetProperty(k).GetInt32()),
                        new[]{actual.Stats.Attack,actual.Stats.MaxHealth,actual.Stats.Defense,actual.Stats.Speed,actual.Stats.CritChanceBp,actual.Stats.CritDamageBp,actual.Stats.EffectivenessBp,actual.Stats.EffectResistanceBp});
                }
            }
        }
    }
}
