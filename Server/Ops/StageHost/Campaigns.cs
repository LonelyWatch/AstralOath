using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AstralOath.Ops;

internal static partial class Program
{
    private const string CampaignDigest = "C3D087CF4C4EECD6999E1CD1D0F92C882B4029DEDC2A707D4918FC14C8EA4B18";
    private static readonly string[] DefaultCampaignIds = ["dailyQuest", "8a43249b43a7404f8e289781593ac163"];
    private static string CampaignInput => Path.Combine(State, "Campaigns.Fresh.json");
    private static string CampaignPending => Path.Combine(State, "Campaigns.Pending");

    // 仅全新正式实例可开始导入。失败重试必须持有同一数据库的待处理标记，普通重启不会重新套用配置。
    private static bool PrepareCampaigns(bool live, bool hold, bool fresh, string uuid)
    {
        if (!live && hold) return false;
        if (live && fresh && File.Exists(CampaignInput))
        {
            using var file = File.Open(CampaignPending, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(System.Text.Encoding.ASCII.GetBytes(uuid));
            file.Flush(true);
        }
        if (!File.Exists(CampaignPending)) return false;
        if (File.ReadAllText(CampaignPending) != uuid) throw new InvalidDataException();
        return true;
    }

    // web 为已在回环登录的后台，mail 为当前活动快照。只保存首次创建的纯配置，禁止对已有版本执行保存。
    private static async Task<int> InstallCampaigns(HttpClient web, JsonElement mail, string csrf, CancellationToken ct)
    {
        step = "核对开服邮件配置摘要和空库活动";
        using var source = File.OpenRead(CampaignInput);
        if (source.Length != 4290 || Convert.ToHexString(await SHA256.HashDataAsync(source, ct)) != CampaignDigest)
            throw new InvalidDataException();
        source.Position = 0;
        using var json = await JsonDocument.ParseAsync(source, cancellationToken: ct);
        var drafts = json.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("id").GetString()!, StringComparer.Ordinal);
        var current = mail.EnumerateArray().ToDictionary(x => x.GetProperty("id").GetString()!, StringComparer.Ordinal);
        if (drafts.Count != 5 || DefaultCampaignIds.Any(id => !current.ContainsKey(id)) ||
            current.Keys.Except(DefaultCampaignIds).Except(drafts.Keys).Any()) throw new InvalidDataException();
        foreach (var item in current.Values) CheckEmptyCampaign(item, 1);

        web.DefaultRequestHeaders.Add("X-Admin-CSRF", csrf);
        var previews = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var (id, draft) in drafts)
        {
            step = $"预览开服邮件配置 {previews.Count + 1}/5";
            var input = JsonNode.Parse(draft.GetRawText())!;
            bool exists = current.TryGetValue(id, out var old);
            if (exists) input["version"] = 1; // 现有活动仅预览以比较配置，绝不提交此版本。
            using var response = await web.PostAsJsonAsync("/api/mail/campaigns/preview", input, ct);
            var preview = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
            CheckEmptyCampaign(preview, exists ? 1 : 0);
            if (exists) CompareCampaign(old, preview);
            previews.Add(id, preview);
        }

        int added = 0;
        foreach (var (id, draft) in drafts)
        {
            if (current.ContainsKey(id)) continue;
            step = $"保存新开服邮件配置 {added + 1}/{drafts.Count - current.Count + DefaultCampaignIds.Length}";
            // 白名单原件 version 固定为 0。预览后如有人新建同编号活动，后台版本校验将拒绝覆盖。
            using var response = await web.PostAsJsonAsync("/api/mail/campaigns/save", draft, ct);
            var saved = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
            CompareCampaign(saved, previews[id]);
            added++;
        }
        step = "回读开服邮件活动和投递计数";
        var list = (await web.GetFromJsonAsync<JsonElement>("/api/mail/campaigns", ct)).GetProperty("items");
        var actual = list.EnumerateArray().ToDictionary(x => x.GetProperty("id").GetString()!, StringComparer.Ordinal);
        if (actual.Count != DefaultCampaignIds.Length + drafts.Count) throw new InvalidDataException();
        foreach (var id in DefaultCampaignIds) CompareCampaign(actual[id], current[id]);
        foreach (var (id, preview) in previews) CompareCampaign(actual[id], preview);
        File.Delete(CampaignPending);
        Console.WriteLine($"开服邮件配置已核对，本次新增 {added} 项，未向任何账号投递。");
        return added;
    }

    private static void CheckEmptyCampaign(JsonElement row, int version)
    {
        if (!row.GetProperty("enabled").GetBoolean() || row.GetProperty("version").GetInt32() != version ||
            row.GetProperty("eligibleCount").GetInt64() != 0 || row.GetProperty("deliveredCount").GetInt64() != 0 ||
            row.GetProperty("pendingCount").GetInt64() != 0) throw new InvalidDataException();
    }

    private static void CompareCampaign(JsonElement actual, JsonElement preview)
    {
        CheckEmptyCampaign(actual, 1);
        foreach (var field in new[] { "id", "name", "trigger", "startUtc", "endUtc", "registeredBeforeUtc",
                     "registrationFromUtc", "registrationDays", "draft", "frozen" })
            if (!JsonElement.DeepEquals(actual.GetProperty(field), preview.GetProperty(field)))
                throw new InvalidDataException();
    }
}
