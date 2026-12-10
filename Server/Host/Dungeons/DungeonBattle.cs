using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;

namespace AstralOath.Server.Dungeons;

internal sealed record DungeonHero(string InstanceId, int Slot, string HeroId, int Level, int Stars, int Awakenings,
    string? ArtifactId, int ArtifactLevel, EquipmentPiece[] Equipment, Dictionary<string,int> SkillRanks)
{
    internal static DungeonHero Freeze(string id,int slot,BattleOwnedHero hero) => new(id,slot,hero.HeroId,hero.Level,
        hero.Stars,hero.Awakenings,hero.Artifact?.Id,hero.ArtifactLevel,hero.Equipment.ToArray(),
        hero.SkillRanks?.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal) ?? []);
}
internal sealed record DungeonEnemy(int Slot, string HeroId, int Level, int Stars, int Awakenings,
    string? ArtifactId, int ArtifactLevel, EquipmentPiece[] Equipment, Dictionary<string,int> SkillRanks,DungeonMonster? Monster=null);
internal sealed record DungeonFormation(string Id, DungeonEnemy[] Units);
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
    private sealed record MonsterFormationRow(string Id,MonsterUnitRow[] Units);
    private sealed record MonsterTable(int Schema,MonsterDefinitionRow[] Definitions,MonsterTemplateRow[] Templates,MonsterFormationRow[] Formations);
    private readonly ArtifactCatalog artifacts=ArtifactCatalogReader.Load();
    private readonly BattleAiPolicy ai;
    internal string RulesHash { get; }
    internal string BattleHash { get; }
    internal BattleCatalogData Catalog { get; }

    internal DungeonBattle()
    {
        (Catalog,BattleHash)=ArenaBattleCatalog.ReadEmbeddedCatalog();
        ai=new BattleAiPolicy(Catalog);
        using var source=typeof(DungeonBattle).Assembly.GetManifestResourceStream("AstralOath.ArtifactCatalog")
            ?? throw new InvalidDataException("Missing artifact configuration.");
        var rules=string.Join("|","dungeon.v1",BattleHash,BattlePreviewFactory.RulesVersion,
            EquipmentStatCalculator.RulesVersion,Convert.ToHexString(SHA256.HashData(source)));
        RulesHash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rules)));
    }

    internal DungeonFormation[] ParseEnemies(string source)
    {
        try
        {
            using var json=JsonDocument.Parse(source);
            if(json.RootElement.TryGetProperty("definitions",out _) || json.RootElement.TryGetProperty("templates",out _))
                return ResolveMonsters(json.RootElement,source);
            foreach(var formation in json.RootElement.GetProperty("formations").EnumerateArray())
            foreach(var unit in formation.GetProperty("units").EnumerateArray())
                foreach(var key in new[]{"slot","heroId","level","stars","awakenings","artifactId","artifactLevel","equipment","skillRanks"})
                    if(!unit.TryGetProperty(key,out _)) throw Invalid();
            var table=JsonSerializer.Deserialize<Table>(source,DungeonCatalog.Json) ?? throw Invalid();
            if(table.Schema!=1 || table.Formations is not {Length:>0 and <=49} ||
                table.Formations.Any(f=>f==null || !DungeonCatalog.Key(f.Id)) ||
                table.Formations.Select(f=>f.Id).Distinct().Count()!=table.Formations.Length) throw Invalid();
            foreach(var formation in table.Formations) Validate(formation);
            return table.Formations;
        }
        catch(Exception e) when(e is JsonException or ArgumentException or KeyNotFoundException or InvalidOperationException or FormatException)
        { throw new InvalidDataException("Invalid dungeon enemy configuration.",e); }
    }

    private void Validate(DungeonFormation formation)
    {
        if(formation.Units is not {Length:>=1 and <=4} || formation.Units.Any(u=>u==null) ||
            !formation.Units.Select(u=>u.Slot).SequenceEqual(Enumerable.Range(1,formation.Units.Length))) throw Invalid();
        bool monsters=formation.Units[0].Monster!=null;
        if(formation.Units.Any(u=>(u.Monster!=null)!=monsters))throw Invalid();
        foreach(var unit in formation.Units)
            if(unit.Monster!=null)
            {
                if(unit.HeroId!=unit.Monster.DefinitionId || unit.Level!=unit.Monster.Level || unit.Stars!=0 || unit.Awakenings!=0 ||
                    unit.ArtifactId!=null || unit.ArtifactLevel!=0 || unit.Equipment is not {Length:0} || unit.SkillRanks is not {Count:0})throw Invalid();
                _=Monster(unit);
            }
            else _=Owned(unit.HeroId,unit.Level,unit.Stars,unit.Awakenings,unit.ArtifactId,unit.ArtifactLevel,unit.Equipment,unit.SkillRanks);
    }

    private DungeonFormation[] ResolveMonsters(JsonElement root,string source)
    {
        if(root.GetProperty("schema").GetInt32()!=1)throw Invalid();
        foreach(var definition in root.GetProperty("definitions").EnumerateArray())
            Fields(definition,"id","definitionId","nameKey","formId","presentationId","element","skillIds");
        foreach(var template in root.GetProperty("templates").EnumerateArray())
        {
            Fields(template,"id","level","rank","stats");
            Fields(template.GetProperty("stats"),"attack","maxHealth","defense","speed","critChanceBp","critDamageBp","effectivenessBp","effectResistanceBp");
        }
        foreach(var formation in root.GetProperty("formations").EnumerateArray())
        {
            Fields(formation,"id","units");
            foreach(var unit in formation.GetProperty("units").EnumerateArray())Fields(unit,"slot","definitionRef","templateRef");
        }
        var table=JsonSerializer.Deserialize<MonsterTable>(source,DungeonCatalog.Json) ?? throw Invalid();
        var definitions=Rows(table.Definitions,d=>d.Id);var templates=Rows(table.Templates,t=>t.Id);
        var formations=Rows(table.Formations,f=>f.Id);
        foreach(var definition in definitions.Values)ValidateDefinition(definition.DefinitionId,definition.NameKey,
            definition.FormId,definition.PresentationId,definition.Element,definition.SkillIds);
        foreach(var template in templates.Values)ValidateTemplate(template.Level,template.Rank,template.Stats);
        return formations.Values.Select(f=>
        {
            if(f.Units is not {Length:>=1 and <=4} || f.Units.Any(u=>u==null))throw Invalid();
            var units=f.Units.Select(u=>
            {
                if(!definitions.TryGetValue(u.DefinitionRef,out var d) || !templates.TryGetValue(u.TemplateRef,out var t))throw Invalid();
                var monster=new DungeonMonster(d.Id,t.Id,d.DefinitionId,d.NameKey,d.FormId,d.PresentationId,d.Element,d.SkillIds.ToArray(),t.Level,t.Rank,t.Stats);
                return new DungeonEnemy(u.Slot,d.DefinitionId,t.Level,0,0,null,0,[],[],monster);
            }).ToArray();
            var result=new DungeonFormation(f.Id,units);Validate(result);return result;
        }).ToArray();
    }

    private static void Fields(JsonElement value,params string[] fields)
    {
        if(value.ValueKind!=JsonValueKind.Object)throw Invalid();
        var names=value.EnumerateObject().Select(p=>p.Name).ToArray();
        if(names.Length!=fields.Length || !names.Order().SequenceEqual(fields.Order()))throw Invalid();
    }

    private static Dictionary<string,T> Rows<T>(T[] rows,Func<T,string> id) where T:class
    {
        if(rows is not {Length:>=1 and <=100} || rows.Any(r=>r==null || !DungeonCatalog.Key(id(r))) ||
            rows.Select(id).Distinct(StringComparer.Ordinal).Count()!=rows.Length)throw Invalid();
        return rows.ToDictionary(id,StringComparer.Ordinal);
    }

    private static void ValidateDefinition(string id,string name,string form,string presentation,string element,string[] skills)
    {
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

    private static BattleUnit Monster(DungeonEnemy enemy)
    {
        var m=enemy.Monster ?? throw Invalid();
        if(!DungeonCatalog.Key(m.DefinitionRef) || !DungeonCatalog.Key(m.TemplateRef))throw Invalid();
        ValidateDefinition(m.DefinitionId,m.NameKey,m.FormId,m.PresentationId,m.Element,m.SkillIds);ValidateTemplate(m.Level,m.Rank,m.Stats);
        var definition=new MonsterDefinition(m.DefinitionId,m.NameKey,Enum.Parse<BattleElement>(m.Element),
            new BattleUnitForm(m.FormId,m.PresentationId,m.SkillIds));
        var s=m.Stats;
        return BattleUnit.CreateMonster("enemy-"+enemy.Slot,definition,new(BattleSide.Enemy,enemy.Slot),m.Level,
            Enum.Parse<MonsterRank>(m.Rank),new(s.Attack,s.MaxHealth,s.Defense,s.Speed,s.CritChanceBp,s.CritDamageBp,s.EffectivenessBp,s.EffectResistanceBp));
    }

    private BattleOwnedHero Owned(string heroId,int level,int stars,int awakenings,string? artifactId,int artifactLevel,
        EquipmentPiece[] equipment,Dictionary<string,int> skills)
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
        return new BattleOwnedHero(heroId,level,stars,awakenings,artifact,artifactLevel,equipment,skills);
    }

    internal DungeonHero Freeze(string id,int slot,BattleOwnedHero hero)
    {
        var skills=Catalog.skills.Where(s=>s.heroId==hero.HeroId && !s.hidden && s.slot is >=1 and <=3)
            .ToDictionary(s=>s.id,s=>hero.SkillRanks?.GetValueOrDefault(s.id) ?? 0,StringComparer.Ordinal);
        return DungeonHero.Freeze(id,slot,hero) with{SkillRanks=skills};
    }

    internal BattlePreviewRoom Create(string id,ulong seed,DungeonHero[] allies,DungeonFormation enemies)
    {
        Validate(enemies);
        if(allies is not {Length:>=1 and <=4} || allies.Any(h=>h==null || h.Slot is <1 or >4) ||
            allies.Select(h=>h.Slot).Distinct().Count()!=allies.Length) throw Invalid();
        var attackers=allies.Select(h=>Owned(h.HeroId,h.Level,h.Stars,h.Awakenings,h.ArtifactId,h.ArtifactLevel,h.Equipment,h.SkillRanks)).ToArray();
        var slots=allies.Select(h=>h.Slot).ToArray();
        var match=enemies.Units[0].Monster!=null
            ? BattlePreviewFactory.CreateOwnedEncounter(id,seed,Catalog,attackers,enemies.Units.Select(Monster).ToArray(),slots)
            : BattlePreviewFactory.CreateOwnedDuel(id,seed,Catalog,attackers,enemies.Units.Select(h=>Owned(h.HeroId,h.Level,h.Stars,h.Awakenings,h.ArtifactId,h.ArtifactLevel,h.Equipment,h.SkillRanks)).ToArray(),slots,mode:BattleMode.Pve);
        return new BattlePreviewRoom(match,"","",DateTimeOffset.MaxValue,RulesHash,ai,automaticEnemy:true);
    }

    private static InvalidDataException Invalid()=>new("Invalid dungeon enemy configuration.");
}
