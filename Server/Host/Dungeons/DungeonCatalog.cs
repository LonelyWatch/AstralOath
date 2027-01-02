using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;

namespace AstralOath.Server.Dungeons;

internal sealed record DungeonReward(string Id, int Quantity);
internal sealed record DungeonChanceReward(string Id, int Quantity, int ProbabilityBp);
internal sealed record DungeonWeight(string Id, int WeightBp);
internal sealed record DungeonSelection(string Mode, DungeonWeight[] Slots, DungeonWeight[] Sets);
internal sealed record DungeonType(string Id, string DisplayName, DungeonSelection? EquipmentSelection);
internal sealed record DungeonDrop(int ItemLevel, string Grade, int ProbabilityBp);
internal sealed record DungeonDropTable(string Id, DungeonDrop[] Rows);
internal sealed record DungeonStage(string Id, string TypeId, int Difficulty, string DisplayName, int UnlockRank,
    int EnergyCost, long AccountExperience, DungeonReward[] FixedRewards, string? EquipmentDropTableId, string? EnemyRef,
    DungeonChanceReward[]? ChanceRewards = null);

internal sealed class DungeonCatalog
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record Table(int Schema, DungeonType[] Types, DungeonStage[] Stages, DungeonDropTable[] EquipmentDropTables);
    private static readonly string[] TypeIds = ["equipment", "accessory", "equipment_stone", "accessory_stone", "gold", "penguin", "spirit_flower", "artifact_stone"];
    private static readonly string[] Grades = ["normal","good","rare","heroic","epic"];
    private static readonly Dictionary<string,string[]> Families = new(StringComparer.Ordinal)
    {
        ["gold"] = ["gold"], ["equipment_stone"] = ["ma_est2e","ma_est4e","ma_est6e"],
        ["accessory_stone"] = ["ma_est2j","ma_est4j","ma_est6j"],
        ["artifact_stone"] = ["lesserCharm","greaterCharm","epicCharm"],
        ["penguin"] = ["ma_m8011","ma_m8021","ma_m8031"],
        ["spirit_flower"] = ["ma_elemental_1","ma_elemental_2","ma_elemental_3"]
    };
    internal DungeonType[] Types { get; private init; } = [];
    internal DungeonStage[] Stages { get; private init; } = [];
    internal DungeonDropTable[] EquipmentDropTables { get; private init; } = [];
    internal string Hash { get; private init; } = "";
    /// <summary>解析并检查每类入门和七档正式关。参数 source 是当前数据库的 JSON 字符串，返回 DungeonCatalog 供准入和发奖使用。</summary>
    internal static DungeonCatalog Parse(string source)
    {
        try
        {
            // Authoring provenance is historical evidence, never a live dependency or product-file pin.
            var table = JsonSerializer.Deserialize<Table>(source,Json) ?? throw Invalid();
            if(table.Schema != 1 || table.Types is not {Length:7 or 8} || table.Stages == null ||
                table.Stages.Length != table.Types.Length * 8 ||
                table.EquipmentDropTables is not {Length:8}) throw Invalid();
            var types = Unique(table.Types,t=>t.Id);
            // 旧目录仅允许完整的原七类，防止用另一套条目挤掉既有副本。
            if(!types.Keys.Order().SequenceEqual(TypeIds.Take(types.Count).Order())) throw Invalid();
            foreach(var type in table.Types)
            {
                if(string.IsNullOrWhiteSpace(type.DisplayName)) throw Invalid();
                string[] slots = type.Id == "equipment" ? ["weapon","helmet","armor","boots"] : ["necklace","ring"];
                if(type.Id is "equipment" or "accessory")
                {
                    var selection=type.EquipmentSelection;
                    if(selection?.Mode != "independent_weighted") throw Invalid();
                    CheckPool(selection.Slots,slots); CheckPool(selection.Sets,EquipmentSets.Ids);
                }
                else if(type.EquipmentSelection != null) throw Invalid();
            }
            var drops = Unique(table.EquipmentDropTables,t=>t.Id);
            foreach(var drop in drops.Values)
            {
                if(drop.Rows is not {Length:>0 and <=100} || drop.Rows.Any(r=>r==null || r.ItemLevel is <1 or >85 ||
                    !Grades.Contains(r.Grade) || r.ProbabilityBp is <1 or >10000) ||
                    drop.Rows.Sum(r=>(long)r.ProbabilityBp)!=10000 ||
                    drop.Rows.Select(r=>(r.ItemLevel,r.Grade)).Distinct().Count()!=drop.Rows.Length) throw Invalid();
            }
            var stages=Unique(table.Stages,s=>s.Id);
            if(stages.Values.Any(s=>!types.ContainsKey(s.TypeId)))throw Invalid();
            foreach(var type in types.Keys)
            {
                var difficulties=stages.Values.Where(s=>s.TypeId==type).OrderBy(s=>s.Difficulty).ToArray();
                if(!difficulties.Select(s=>s.Difficulty).SequenceEqual(Enumerable.Range(0,8)) || difficulties[0].UnlockRank!=1 ||
                    difficulties.Any(s=>s.UnlockRank is <1 or >10000) ||
                    !difficulties.Skip(1).Select(s=>s.UnlockRank).SequenceEqual(difficulties.Skip(1).Select(s=>s.UnlockRank).Distinct().Order()))throw Invalid();
                foreach(var stage in difficulties)
                {
                if(string.IsNullOrWhiteSpace(stage.DisplayName) ||
                    stage.EnergyCost is <1 or >1000000 || stage.AccountExperience is <1 or >1000000000 ||
                    stage.FixedRewards==null || (stage.EnemyRef!=null && !Key(stage.EnemyRef))) throw Invalid();
                if (stage.ChanceRewards != null &&
                    (type != "equipment" || (stage.Id, stage.Difficulty) is not (("equipment_50", 6) or ("equipment_60", 7)) ||
                     stage.FixedRewards.Length != 0 || stage.ChanceRewards is not
                         [{ Id: Inventory.EquipmentReforge.Material, Quantity: >= 1 and <= 10000000, ProbabilityBp: >= 1 and < 10000 }]))
                    throw Invalid();
                if(type is "equipment" or "accessory")
                {
                    if (stage.EquipmentDropTableId == null || !drops.TryGetValue(stage.EquipmentDropTableId, out var drop)) throw Invalid();
                    if (stage.FixedRewards.Length != 0 &&
                        stage.FixedRewards is not [{ Id: Inventory.EquipmentReforge.Material, Quantity: >= 1 and <= 1000000000 }]) throw Invalid();
                    if ((stage.FixedRewards.Length != 0 || stage.ChanceRewards != null) &&
                        !drop.Rows.Any(row => row.ItemLevel == 85 && row.ProbabilityBp > 0)) throw Invalid();
                }
                else if(stage.EquipmentDropTableId!=null || stage.FixedRewards.Length is <1 or >3 ||
                    stage.FixedRewards.Any(r=>r==null || !Families[type].Contains(r.Id) || r.Quantity is <1 or >1000000000) ||
                    stage.FixedRewards.Select(r=>r.Id).Distinct().Count()!=stage.FixedRewards.Length) throw Invalid();
                }
            }
            return new DungeonCatalog {Types=table.Types,Stages=table.Types.SelectMany(t=>table.Stages.Where(s=>s.TypeId==t.Id).OrderBy(s=>s.Difficulty)).ToArray(),EquipmentDropTables=table.EquipmentDropTables,
                Hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)))};
        }
        catch(JsonException e) { throw new InvalidDataException("Invalid dungeon configuration.",e); }
        catch(ArgumentException e) { throw new InvalidDataException("Invalid dungeon configuration.",e); }
    }

    internal DungeonStage Stage(string id) => Stages.FirstOrDefault(s=>s.Id==id) ?? throw new EntryProblem(404,"dungeon_stage_not_found");
    internal DungeonStage[] Available(int rank) => Stages.Where(s=>s.UnlockRank<=rank).ToArray();

    internal static int Roll(DungeonWeight[] rows, Func<int,int> random)
    {
        if(rows is not {Length:>0} || rows.Any(r=>r==null || r.WeightBp<=0) || rows.Sum(r=>(long)r.WeightBp)!=10000) throw Invalid();
        int value=random(10000);
        if(value is <0 or >=10000) throw new InvalidDataException("Random result outside its bound.");
        for(int i=0;i<rows.Length;i++) { if(value<rows[i].WeightBp)return i;value-=rows[i].WeightBp; }
        throw Invalid();
    }

    private static void CheckPool(DungeonWeight[] rows,IReadOnlyList<string> allowed)
    {
        if(rows==null || rows.Any(r=>r==null || !Key(r.Id)) || rows.Select(r=>r.Id).Distinct().Count()!=rows.Length ||
            !rows.Select(r=>r.Id).Order().SequenceEqual(allowed.Order())) throw Invalid();
        _=Roll(rows,_=>0);
    }

    private static Dictionary<string,T> Unique<T>(T[] rows,Func<T,string> key) where T:class
    {
        if(rows.Any(r=>r==null || !Key(key(r))) || rows.Select(key).Distinct().Count()!=rows.Length) throw Invalid();
        return rows.ToDictionary(key,StringComparer.Ordinal);
    }

    internal static bool Key(string? key) => key!=null && key.Length<=80 && Regex.IsMatch(key,"^[a-z][a-z0-9_]*$",RegexOptions.CultureInvariant);
    private static InvalidDataException Invalid() => new("Invalid dungeon configuration.");
}
