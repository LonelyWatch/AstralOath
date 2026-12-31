using System.Text.Json;
using MySqlConnector;

namespace AstralOath.Admin;

internal static partial class AdminQueries
{
    private static readonly Dictionary<string,string> CatalogNames = LoadNames();

    // 无参数。返回 Dictionary<string,string>，按模板编号索引英雄和神器名称。查询期间不访问外部文件或网络。
    private static Dictionary<string,string> LoadNames()
    {
        var names = new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (var (resource, collection, field) in new[]
        {
            ("AstralOath.HeroRelease", "heroes", "nameZh"),
            ("AstralOath.ArtifactCatalog", "templates", "name")
        })
        {
            using var source = typeof(AdminQueries).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidDataException(resource);
            using var doc = JsonDocument.Parse(source);
            foreach (var item in doc.RootElement.GetProperty(collection).EnumerateArray())
                if (item.GetProperty(field).GetString() is { Length: > 0 } name)
                    names.Add(item.GetProperty("id").GetString()!, name);
        }
        return names;
    }

    // string id 为模板编号。返回 string 中文名称，未收录的标准编号保留以便排查。
    private static string CatalogName(string id) => CatalogNames.TryGetValue(id, out var name) ? name
        : id.Length is > 0 and <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ? id : "未知模板";

    // IEnumerable<string> ids 为成交时的模板序列。按原顺序汇总同模板结果，返回适用于表格的 string 摘要。
    private static string Summary(IEnumerable<string> ids) =>
        string.Join("、", ids.GroupBy(id => id).Select(g => g.Count() == 1 ? CatalogName(g.Key) : $"{CatalogName(g.Key)} ×{g.Count()}"));

    // string? json 仅来自回执的模板编号投影。返回 string 单抽或连抽结果，早期无结果的回执不推算。
    internal static string SummonNames(string? json)
    {
        if (json == null) return "未记录";
        try
        {
            var ids = JsonSerializer.Deserialize<string[]>(json);
            return ids is { Length: > 0 } && ids.All(id => id != null) ? Summary(ids) : "未记录";
        }
        catch (JsonException) { return "未记录"; }
    }

    // MySqlTransaction tx 是只读事务，CancellationToken ct 为请求取消令牌。返回 Task<bool>，完成时指示审计列是否已存在。
    private static async Task<bool> HasAuditResult(MySqlTransaction tx, CancellationToken ct)
    {
        using var query = Query(tx,"""
            SELECT COUNT(*) FROM information_schema.columns WHERE table_schema=DATABASE()
                AND table_name='game_operation_audit' AND column_name='result_json'
            """);
        return Convert.ToInt64(await query.ExecuteScalarAsync(ct)) > 0;
    }

    // Listing list 是后台白名单报表，string search 为规范化关键词，bool hasResult 表示审计新列可用。
    // 返回 (string Clause, string? Ids)，分别为要追加的固定 SQL 条件和命中的编号参数，数据库完成过滤与分页。
    private static (string Clause, string? Ids) NameFilter(Listing list, string search, bool hasResult)
    {
        if (search.Length == 0) return ("", null);
        string? column = list == Lists["heroes"] ? "JSON_ARRAY(x.template_id,a.template_id)"
            : list == Lists["equipment"] ? "JSON_ARRAY(h.template_id)"
            : list == Lists["artifacts"] ? "JSON_ARRAY(x.template_id,h.template_id)"
            : list == Lists["summons"] ? "x.receipt->'$.results[*].templateId'"
            : list == Lists["audit"] && hasResult
                ? "JSON_EXTRACT(x.result_json,'$.hero','$.fromHero','$.heroes[*]','$.artifact','$.artifacts[*]')" : null;
        if (column == null) return ("", null);
        var keys = CatalogNames.Where(n => n.Value.Contains(search, StringComparison.OrdinalIgnoreCase)
                || n.Key.Equals(search, StringComparison.Ordinal))
            .Select(n => n.Key).ToArray();
        return keys.Length == 0 ? ("", null)
            : ($" OR JSON_OVERLAPS({column},CAST(@catalog AS JSON))", JsonSerializer.Serialize(keys));
    }
}
