using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;

namespace AstralOath.Server.Dungeons;

internal sealed record DungeonHero(string InstanceId, int Slot, string HeroId, int Level, int Stars, int Awakenings,
    string? ArtifactId, int ArtifactLevel, EquipmentPiece[] Equipment, Dictionary<string,int> SkillRanks, BattleImprint? Imprint=null)
{
    internal static DungeonHero Freeze(string id,int slot,BattleOwnedHero hero) => new(id,slot,hero.HeroId,hero.Level,
        hero.Stars,hero.Awakenings,hero.Artifact?.Id,hero.ArtifactLevel,hero.Equipment.ToArray(),
        hero.SkillRanks?.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal) ?? [],hero.Imprint);
}
internal sealed record DungeonEnemy(int Slot, string HeroId, int Level, int Stars, int Awakenings,
    string? ArtifactId, int ArtifactLevel, EquipmentPiece[] Equipment, Dictionary<string,int> SkillRanks,DungeonMonster? Monster=null);
internal sealed record DungeonWave(string Id,bool IsBoss,DungeonEnemy[] Units);
internal sealed record DungeonFormation(string Id, DungeonEnemy[] Units,DungeonWave[]? Waves=null);
internal sealed record DungeonMonsterStats(int Attack,int MaxHealth,int Defense,int Speed,int CritChanceBp,
    int CritDamageBp,int EffectivenessBp,int EffectResistanceBp);
internal sealed record DungeonMonster(string DefinitionRef,string TemplateRef,string DefinitionId,string NameKey,
    string FormId,string PresentationId,string Element,string[] SkillIds,int Level,string Rank,DungeonMonsterStats Stats);

internal sealed class DungeonBattle
{
    private sealed record Table(int Schema,DungeonFormation[] Formations);
    private sealed record MonsterDefinitionRow(string Id,string DefinitionId,string NameKey,string FormId,string PresentationId,string Element,string[] SkillIds);
    private sealed record MonsterTemplateRow(string Id,int Level,string Rank,DungeonMonsterStats Stats);
    private sealed record MonsterUnitRow(int Slot,string DefinitionRef,string TemplateRef);
    private sealed record MonsterWaveRow(string Id,bool IsBoss,MonsterUnitRow[] Units);
    private sealed record MonsterFormationRow(string Id,MonsterUnitRow[]? Units,MonsterWaveRow[]? Waves);
    private sealed record MonsterTable(int Schema,MonsterDefinitionRow[] Definitions,MonsterTemplateRow[] Templates,MonsterFormationRow[] Formations);
    private readonly ArtifactCatalog artifacts=ArtifactCatalogReader.Load();
    private readonly BattleAiPolicy ai;
    private readonly BattleMonsterCatalog? monsters;
    private static readonly JsonSerializerOptions MonsterJson=new(DungeonCatalog.Json){IncludeFields=true};
    internal string RulesHash { get; }
    private readonly Dictionary<string,uint> currentTargetingRules;
    private readonly string previousRulesHash;
    private readonly string previousTargetingHash;
    private readonly string legacyTargetingHash;
    private readonly string legacyRulesHash;
    internal string BattleHash { get; }
    internal BattleCatalogData Catalog { get; }

    /// <summary>无参数。构造 DungeonBattle，载入权威战斗目录并计算当前和上一版副本选敌策略的规则摘要。</summary>
    internal DungeonBattle()
    {
        (Catalog,BattleHash)=ArenaBattleCatalog.ReadEmbeddedCatalog();
        using var monsterSource=typeof(DungeonBattle).Assembly.GetManifestResourceStream("AstralOath.MonsterCatalog");
        byte[]? monsterBytes=null;
        if(monsterSource!=null)
        {
            using var bytes=new MemoryStream();monsterSource.CopyTo(bytes);monsterBytes=bytes.ToArray();
            monsters=new BattleMonsterCatalog(JsonSerializer.Deserialize<BattleMonsterCatalog.Data>(monsterBytes,MonsterJson)
                ?? throw new InvalidDataException("Missing monster rules."));
        }
        ai=new BattleAiPolicy(Catalog,monsters:monsters);
        using var source=typeof(DungeonBattle).Assembly.GetManifestResourceStream("AstralOath.ArtifactCatalog")
            ?? throw new InvalidDataException("Missing artifact configuration.");
        var artifactHash=Convert.ToHexString(SHA256.HashData(source));
        var monsterHash=monsterBytes==null?"no-monster-catalog":Convert.ToHexString(SHA256.HashData(monsterBytes));
        RulesHash=HashRules(BattlePreviewFactory.RulesVersion,BattleAiPolicy.DungeonTargetingVersion);
        // 这些版本共用选敌策略，按原局摘要恢复各自的自动选技、挑衅、限伤与复活规则。
        currentTargetingRules=new[]
        {
            BattlePreviewFactory.RulesVersion, BattlePreviewFactory.CappedImmortalRulesVersion,
            BattlePreviewFactory.ModeBarrierRulesVersion,
            BattlePreviewFactory.LegacyReactionRulesVersion,
            BattlePreviewFactory.ResetRevivalReadinessRulesVersion,
            BattlePreviewFactory.SlotFirstRulesVersion, BattlePreviewFactory.RetainedProvokeRulesVersion,
            BattlePreviewFactory.SharedDamageLimitRulesVersion, BattlePreviewFactory.ImmediateRevivalRulesVersion
        }.ToDictionary(version=>HashRules(version,BattleAiPolicy.DungeonTargetingVersion),StringComparer.Ordinal);
        previousTargetingHash=HashRules(BattlePreviewFactory.ImmediateRevivalRulesVersion,BattleAiPolicy.PreviousDungeonTargetingVersion);
        legacyTargetingHash=HashRules(BattlePreviewFactory.ImmediateRevivalRulesVersion,BattleAiPolicy.LegacyDungeonTargetingVersion);
        previousRulesHash=HashRules(BattlePreviewFactory.PreviousRulesVersion,BattleAiPolicy.LegacyDungeonTargetingVersion);
        legacyRulesHash=HashRules(BattlePreviewFactory.PreviousRulesVersion,BattleAiPolicy.LegacyTargetingVersion);

        // 参数 version 为战斗规则，targetingVersion 为选敌策略。返回完整规则摘要，其他目录不一致时仍拒绝恢复。
        string HashRules(uint version,string targetingVersion)
        {
            var rules=string.Join("|","dungeon.v2.waves",BattleHash,version,targetingVersion,
                EquipmentStatCalculator.RulesVersion,artifactHash,monsterHash);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rules)));
        }
    }

    internal static BattleMonsterCatalog ParseMonsters(string source)
    {
        try{return new BattleMonsterCatalog(JsonSerializer.Deserialize<BattleMonsterCatalog.Data>(source,MonsterJson)??throw Invalid());}
        catch(Exception error)when(error is JsonException or ArgumentException or InvalidOperationException)
        {throw new InvalidDataException("Invalid dungeon monster catalog.",error);}
    }

    /// <summary>参数 source 为副本敌阵 JSON，registry 为可选怪物目录，返回 DungeonFormation[]，包含入门和正式关的可用阵容。</summary>
    internal DungeonFormation[] ParseEnemies(string source,BattleMonsterCatalog? registry=null)
    {
        try
        {
            using var json=JsonDocument.Parse(source);
            if(json.RootElement.TryGetProperty("definitions",out _) || json.RootElement.TryGetProperty("templates",out _))
                return ResolveMonsters(json.RootElement,source,registry);
            foreach(var formation in json.RootElement.GetProperty("formations").EnumerateArray())
            foreach(var unit in formation.GetProperty("units").EnumerateArray())
                foreach(var key in new[]{"slot","heroId","level","stars","awakenings","artifactId","artifactLevel","equipment","skillRanks"})
                    if(!unit.TryGetProperty(key,out _)) throw Invalid();
            var table=JsonSerializer.Deserialize<Table>(source,DungeonCatalog.Json) ?? throw Invalid();
            if(table.Schema!=1 || table.Formations is not {Length:>0 and <=56} ||
                table.Formations.Any(f=>f==null || !DungeonCatalog.Key(f.Id)) ||
                table.Formations.Select(f=>f.Id).Distinct().Count()!=table.Formations.Length) throw Invalid();
            foreach(var formation in table.Formations) Validate(formation,registry);
            return table.Formations;
        }
        catch(Exception e) when(e is JsonException or ArgumentException or KeyNotFoundException or InvalidOperationException or FormatException)
        { throw new InvalidDataException("Invalid dungeon enemy configuration.",e); }
    }

    private void Validate(DungeonFormation formation,BattleMonsterCatalog? registry=null)
    {
        if(formation==null || formation.Units==null)throw Invalid();
        if(formation.Waves!=null)
        {
            if(formation.Waves is not {Length:>=1 and <=BattleWaveDefinition.MaximumWaves} ||
                formation.Waves.Any(w=>w==null || !DungeonCatalog.Key(w.Id)) ||
                formation.Waves.Select(w=>w.Id).Distinct(StringComparer.Ordinal).Count()!=formation.Waves.Length ||
                formation.Units.Length!=formation.Waves[0].Units.Length ||
                JsonSerializer.Serialize(formation.Units,DungeonCatalog.Json)!=JsonSerializer.Serialize(formation.Waves[0].Units,DungeonCatalog.Json))throw Invalid();
            foreach(var wave in formation.Waves)
            {
                if(wave.Units is not {Length:>=1 and <=4} || wave.Units.Any(u=>u==null || u.Monster==null))throw Invalid();
                Validate(new DungeonFormation(wave.Id,wave.Units),registry);
            }
        }
        if(formation.Units is not {Length:>=1 and <=4} || formation.Units.Any(u=>u==null) ||
            !formation.Units.Select(u=>u.Slot).SequenceEqual(Enumerable.Range(1,formation.Units.Length))) throw Invalid();
        bool monsters=formation.Units[0].Monster!=null;
        if(formation.Units.Any(u=>(u.Monster!=null)!=monsters))throw Invalid();
        foreach(var unit in formation.Units)
            if(unit.Monster!=null)
            {
                if(unit.HeroId!=unit.Monster.DefinitionId || unit.Level!=unit.Monster.Level || unit.Stars!=0 || unit.Awakenings!=0 ||
                    unit.ArtifactId!=null || unit.ArtifactLevel!=0 || unit.Equipment is not {Length:0} || unit.SkillRanks is not {Count:0})throw Invalid();
                _=Monster(unit,frozenCatalog:registry);
            }
            else _=Owned(unit.HeroId,unit.Level,unit.Stars,unit.Awakenings,unit.ArtifactId,unit.ArtifactLevel,unit.Equipment,unit.SkillRanks);
    }

    // 解析怪物阵容。root 为 JsonElement 敌方配置，source 为 string 来源标识，registry 为可空 BattleMonsterCatalog 怪物目录。
    // 返回 DungeonFormation[]，按配置生成各关的防守阵容。
    private DungeonFormation[] ResolveMonsters(JsonElement root,string source,BattleMonsterCatalog? registry)
    {
        int schema=root.GetProperty("schema").GetInt32();
        if(schema is not(1 or 2))throw Invalid();
        foreach(var definition in root.GetProperty("definitions").EnumerateArray())
            Fields(definition,"id","definitionId","nameKey","formId","presentationId","element","skillIds");
        foreach(var template in root.GetProperty("templates").EnumerateArray())
        {
            Fields(template,"id","level","rank","stats");
            Fields(template.GetProperty("stats"),"attack","maxHealth","defense","speed","critChanceBp","critDamageBp","effectivenessBp","effectResistanceBp");
        }
        foreach(var formation in root.GetProperty("formations").EnumerateArray())
        {
            Fields(formation,"id",schema==1?"units":"waves");
            if(schema==1)
                foreach(var unit in formation.GetProperty("units").EnumerateArray())Fields(unit,"slot","definitionRef","templateRef");
            else foreach(var wave in formation.GetProperty("waves").EnumerateArray())
            {
                Fields(wave,"id","isBoss","units");
                if(wave.GetProperty("isBoss").ValueKind is not(JsonValueKind.True or JsonValueKind.False))throw Invalid();
                foreach(var unit in wave.GetProperty("units").EnumerateArray())Fields(unit,"slot","definitionRef","templateRef");
            }
        }
        var table=JsonSerializer.Deserialize<MonsterTable>(source,DungeonCatalog.Json) ?? throw Invalid();
        var definitions=Rows(table.Definitions,d=>d.Id);var templates=Rows(table.Templates,t=>t.Id,116);
        var formations=Rows(table.Formations,f=>f.Id);
        foreach(var definition in definitions.Values)ValidateDefinition(definition.DefinitionId,definition.NameKey,
            definition.FormId,definition.PresentationId,definition.Element,definition.SkillIds,registry);
        foreach(var template in templates.Values)
        {
            // New templates stop at 120. Older frozen battles must still hydrate at their original level.
            if(template.Level>120)throw Invalid();
            ValidateTemplate(template.Level,template.Rank,template.Stats);
        }
        return formations.Values.Select(f=>
        {
            DungeonEnemy[] Resolve(MonsterUnitRow[]? input)
            {
                if(input is not {Length:>=1 and <=4} || input.Any(u=>u==null))throw Invalid();
                return input.Select(u=>
                {
                    if(!definitions.TryGetValue(u.DefinitionRef,out var d) || !templates.TryGetValue(u.TemplateRef,out var t))throw Invalid();
                    var monster=new DungeonMonster(d.Id,t.Id,d.DefinitionId,d.NameKey,d.FormId,d.PresentationId,d.Element,d.SkillIds.ToArray(),t.Level,t.Rank,t.Stats);
                    return new DungeonEnemy(u.Slot,d.DefinitionId,t.Level,0,0,null,0,[],[],monster);
                }).ToArray();
            }
            DungeonFormation result;
            if(schema==1)result=new(f.Id,Resolve(f.Units));
            else
            {
                if(f.Waves is not {Length:>=1 and <=BattleWaveDefinition.MaximumWaves} || f.Waves.Any(w=>w==null))throw Invalid();
                var waves=f.Waves.Select(w=>new DungeonWave(w.Id,w.IsBoss,Resolve(w.Units))).ToArray();
                result=new(f.Id,waves[0].Units,waves);
            }
            Validate(result,registry);return result;
        }).ToArray();
    }

    private static void Fields(JsonElement value,params string[] fields)
    {
        if(value.ValueKind!=JsonValueKind.Object)throw Invalid();
        var names=value.EnumerateObject().Select(p=>p.Name).ToArray();
        if(names.Length!=fields.Length || !names.Order().SequenceEqual(fields.Order()))throw Invalid();
    }

    // 校验数量并按标识建索引。rows 为 T[] 数据，id 为 Func<T,string> 主键选择器，maximum 为 int 行数上限。返回 Dictionary<string,T>。
    private static Dictionary<string,T> Rows<T>(T[] rows,Func<T,string> id,int maximum=100) where T:class
    {
        if(rows is not {Length:>=1} || rows.Length>maximum || rows.Any(r=>r==null || !DungeonCatalog.Key(id(r))) ||
            rows.Select(id).Distinct(StringComparer.Ordinal).Count()!=rows.Length)throw Invalid();
        return rows.ToDictionary(id,StringComparer.Ordinal);
    }

    private void ValidateDefinition(string id,string name,string form,string presentation,string element,string[] skills,BattleMonsterCatalog? registry=null)
    {
        if(id!="preview.slime")
        {
            var definition=(registry??monsters)?.GetDefinition(id) ?? throw Invalid();
            if(name!=definition.NameKey || form!=definition.InitialForm.Id || presentation!=definition.InitialForm.PresentationId ||
                element!=definition.Element.ToString() || skills==null || !skills.SequenceEqual(definition.InitialForm.SkillIds))throw Invalid();
            return;
        }
        if(id!="preview.slime" || name!="battle.preview.slime" || form!="preview" || presentation!="slime" ||
            element is not("Fire" or "Ice" or "Wind" or "Dark") || skills is not {Length:1} || skills[0]!=BattlePreviewFactory.SlimeSkillId)throw Invalid();
    }

    private static void ValidateTemplate(int level,string rank,DungeonMonsterStats stats)
    {
        if(level is <1 or >10000 || rank is not("Normal" or "Elite" or "Boss") || stats==null ||
            stats.Attack is <0 or >1000000 || stats.MaxHealth is <1 or >1000000000 || stats.Defense is <0 or >1000000 ||
            stats.Speed is <1 or >10000 || stats.CritChanceBp is <0 or >10000 || stats.CritDamageBp is <0 or >1000000 ||
            stats.EffectivenessBp is <0 or >1000000 || stats.EffectResistanceBp is <0 or >1000000)throw Invalid();
    }

    private BattleUnit Monster(DungeonEnemy enemy,string prefix="enemy-",BattleMonsterCatalog? frozenCatalog=null)
    {
        var m=enemy.Monster ?? throw Invalid();
        if(!DungeonCatalog.Key(m.DefinitionRef) || !DungeonCatalog.Key(m.TemplateRef))throw Invalid();
        ValidateDefinition(m.DefinitionId,m.NameKey,m.FormId,m.PresentationId,m.Element,m.SkillIds,frozenCatalog);ValidateTemplate(m.Level,m.Rank,m.Stats);
        var definition=m.DefinitionId=="preview.slime"?new MonsterDefinition(m.DefinitionId,m.NameKey,Enum.Parse<BattleElement>(m.Element),
            new BattleUnitForm(m.FormId,m.PresentationId,m.SkillIds)):(frozenCatalog??monsters)?.GetDefinition(m.DefinitionId) ?? throw Invalid();
        var s=m.Stats;
        return BattleUnit.CreateMonster(prefix+enemy.Slot,definition,new(BattleSide.Enemy,enemy.Slot),m.Level,
            Enum.Parse<MonsterRank>(m.Rank),new(s.Attack,s.MaxHealth,s.Defense,s.Speed,s.CritChanceBp,s.CritDamageBp,s.EffectivenessBp,s.EffectResistanceBp));
    }

    private BattleOwnedHero Owned(string heroId,int level,int stars,int awakenings,string? artifactId,int artifactLevel,
        EquipmentPiece[] equipment,Dictionary<string,int> skills,BattleImprint? imprint=null)
    {
        var hero=Catalog.heroes.FirstOrDefault(h=>h.id==heroId) ?? throw Invalid();
        int native=Catalog.growthPresets.Single(p=>p.id==hero.growthPresetId).nativeStars;
        if(stars<native || stars>6 || level<1 || level>Math.Min(60,stars*10) || awakenings<0 || awakenings>stars ||
            equipment is not {Length:<=6} || equipment.Any(e=>e==null) || skills==null) throw Invalid();
        var expected=Catalog.skills.Where(s=>s.heroId==heroId && !s.hidden && s.slot is >=1 and <=3).Select(s=>s.id).ToArray();
        if(!skills.Keys.Order().SequenceEqual(expected.Order()) || skills.Any(s=>s.Value<0 ||
            s.Value>Catalog.enhancements.Where(e=>e.skillId==s.Key).Select(e=>e.step).DefaultIfEmpty(0).Max())) throw Invalid();
        ArtifactTemplate? artifact=null;
        if(artifactId==null ? artifactLevel!=0 : !artifacts.TryGet(artifactId,out artifact) || artifactLevel is <0 or >30) throw Invalid();
        return new BattleOwnedHero(heroId,level,stars,awakenings,artifact,artifactLevel,equipment,skills,imprint);
    }

    internal DungeonHero Freeze(string id,int slot,BattleOwnedHero hero)
    {
        var skills=Catalog.skills.Where(s=>s.heroId==hero.HeroId && !s.hidden && s.slot is >=1 and <=3)
            .ToDictionary(s=>s.id,s=>hero.SkillRanks?.GetValueOrDefault(s.id) ?? 0,StringComparer.Ordinal);
        return DungeonHero.Freeze(id,slot,hero) with{SkillRanks=skills};
    }

    internal JsonElement? FreezeMonsters(BattleMonsterCatalog? registry=null)=>(registry??monsters)==null?null:
        JsonSerializer.SerializeToElement((registry??monsters)!.Export(),MonsterJson);

    /// <summary>参数 hash 为副本规则摘要。返回 bool，表示服务端是否支持该摘要，指令还需匹配本局存档。</summary>
    internal bool SupportsRules(string? hash)=>hash!=null && (currentTargetingRules.ContainsKey(hash) ||
        hash==previousTargetingHash || hash==legacyTargetingHash || hash==previousRulesHash || hash==legacyRulesHash);

    /// <summary>按战斗编号 id、种子 seed、我方 allies、敌阵 enemies 和冻结怪物目录 frozenMonsters 创建 BattlePreviewRoom。
    /// restoredRulesHash 仅取自存档，未传时使用新局规则。无法匹配的旧局拒绝恢复。</summary>
    internal BattlePreviewRoom Create(string id,ulong seed,DungeonHero[] allies,DungeonFormation enemies,
        JsonElement? frozenMonsters=null,string? restoredRulesHash=null)
    {
        var rulesHash=restoredRulesHash??RulesHash;
        if(!SupportsRules(rulesHash))throw new EntryProblem(409,"battle_content_mismatch");
        var currentPolicy=currentTargetingRules.TryGetValue(rulesHash,out var version);
        var legacyRevival=!currentPolicy && rulesHash!=previousTargetingHash;
        if(!currentPolicy)
            version=rulesHash==previousRulesHash || rulesHash==legacyRulesHash
                ? BattlePreviewFactory.PreviousRulesVersion : BattlePreviewFactory.ImmediateRevivalRulesVersion;
        var frozenCatalog=frozenMonsters.HasValue?new BattleMonsterCatalog(frozenMonsters.Value.Deserialize<BattleMonsterCatalog.Data>(MonsterJson)
            ?? throw Invalid()):monsters;
        Validate(enemies,frozenCatalog);
        if(allies is not {Length:>=1 and <=4} || allies.Any(h=>h==null || h.Slot is <1 or >4) ||
            allies.Select(h=>h.Slot).Distinct().Count()!=allies.Length) throw Invalid();
        var attackers=allies.Select(h=>Owned(h.HeroId,h.Level,h.Stars,h.Awakenings,h.ArtifactId,h.ArtifactLevel,h.Equipment,h.SkillRanks,h.Imprint)).ToArray();
        var slots=allies.Select(h=>h.Slot).ToArray();
        BattleWaveDefinition[]? waves=enemies.Waves?.Select((w,index)=>new BattleWaveDefinition(w.Id,
            w.Units.Select(u=>Monster(u,"enemy-w"+(index+1)+"-",frozenCatalog)),w.IsBoss)).ToArray();
        bool monsterEncounter=enemies.Units[0].Monster!=null;
        var match=monsterEncounter
            ? BattlePreviewFactory.CreateOwnedEncounter(id,seed,Catalog,attackers,waves?[0].Enemies ?? enemies.Units.Select(u=>Monster(u,frozenCatalog:frozenCatalog)).ToArray(),
                slots,monsters:frozenCatalog,waves:waves,rulesVersion:version)
            : BattlePreviewFactory.CreateOwnedDuel(id,seed,Catalog,attackers,enemies.Units.Select(h=>Owned(h.HeroId,h.Level,h.Stars,h.Awakenings,h.ArtifactId,h.ArtifactLevel,h.Equipment,h.SkillRanks)).ToArray(),slots,mode:BattleMode.Pve,rulesVersion:version);
        var policy=monsterEncounter
            ? new BattleAiPolicy(Catalog,seed,frozenCatalog,legacyDungeonTargeting:rulesHash==legacyRulesHash,
                legacyRevival:legacyRevival,legacyReset:!currentPolicy)
            : currentPolicy ? ai : new BattleAiPolicy(Catalog,monsters:monsters,legacyRevival:legacyRevival,legacyReset:true);
        return new BattlePreviewRoom(match,"","",DateTimeOffset.MaxValue,rulesHash,policy,automaticEnemy:true);
    }

    private static InvalidDataException Invalid()=>new("Invalid dungeon enemy configuration.");
}
