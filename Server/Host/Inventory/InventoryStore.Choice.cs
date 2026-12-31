using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Mail;
using AstralOath.Server.Summon;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

internal sealed record RookieChoice(string ItemId, string Kind, int Quantity, string[] TemplateIds,
    double[]? Probabilities = null, int[]? Stars = null);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record RookieChoiceRequest(string? RequestId, string? TemplateId);

internal sealed record RookieChoiceReceipt(string RequestId, string ItemId, string Kind, string TemplateId, int Stars);

internal sealed partial class InventoryStore
{
    internal const string MoonlightChoiceBox = "moonlight_hero_choice";

    // string itemId 为背包物品键。返回 string，表示发放英雄还是神器，未登记的自选物品拒绝使用。
    private static string ChoiceKind(string itemId) => itemId switch
    {
        MoonlightChoiceBox or "rookie_hero_choice" or "heroTicket45" or "heroTicket5" or "sp_herobox_3" => "hero",
        "rookie_artifact_choice" or "artifactTicket5" or "sp_artibox_3" => "artifact",
        _ => throw new EntryProblem(404, "choice_not_found")
    };

    // SummonCatalog catalog 为已核对开放范围的目录，string itemId 为道具键。
    // 返回 string[] 供预览和兑换共用，固定六人名单不完整时拒绝兑换，防止发错角色。
    private static string[] ChoiceTemplates(SummonCatalog catalog, string itemId) => itemId switch
    {
        MoonlightChoiceBox => catalog.MoonlightChoiceCandidates.Length == 6
            ? catalog.MoonlightChoiceCandidates : throw new EntryProblem(503, "invalid_ticket_pool"),
        "heroTicket45" or "sp_herobox_3" => catalog.HeroTicketCandidates(),
        "sp_artibox_3" => catalog.Artifacts.Templates.Where(item => item.CanSummon && item.Stars is 4 or 5)
            .Select(item => item.Id).Order(StringComparer.Ordinal).ToArray(),
        "rookie_hero_choice" or "heroTicket5" => catalog.WishHeroCandidates,
        _ => catalog.WishArtifactCandidates
    };

    private static async Task<(int Balance, int FiveStarPercent)> ChoiceBalance(MySqlConnection db, MySqlTransaction tx, string player,
        string itemId, CancellationToken ct)
    {
        using var query = Command(db, tx, """
            SELECT COALESCE(m.balance,0), i.effect_value FROM hero_growth_item_config i
            LEFT JOIN inventory_artifact_material m
              ON m.material_id=i.item_id AND m.player_id=@player AND m.realm_id=@realm
            WHERE i.item_id=@item AND i.action_id='choice' AND i.category='tool';
            """, player);
        query.Parameters.AddWithValue("@item", itemId);
        using var reader = await query.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new EntryProblem(404, "choice_not_found");
        return (reader.GetInt32(0), reader.GetInt32(1));
    }

    // 参数 itemId 为物品编号。返回 bool，随机券拒绝客户端指定模板。
    private static bool IsRandomTicket(string itemId) =>
        itemId is "heroTicket45" or "heroTicket5" or "artifactTicket5" or "sp_herobox_3" or "sp_artibox_3";

    // 参数 catalog 是召唤目录，kind 为类型，candidates 为候选编号，fiveStarPercent 为配置的五星概率百分数。
    // 返回 int[]，按候选顺序提供真实星级。概率预览和实际发放共用。
    private static int[] TicketGrades(SummonCatalog catalog, string kind, string[] candidates, int fiveStarPercent)
    {
        var levels = kind == "hero" ? catalog.HeroGrades : catalog.ArtifactGrades;
        var grades = candidates.Select(id => levels[id]).ToArray();
        if (fiveStarPercent is < 0 or > 100 || grades.Any(x => x is not (4 or 5)) ||
            (fiveStarPercent > 0 && !grades.Contains(5)) || (fiveStarPercent < 100 && !grades.Contains(4)))
            throw new EntryProblem(503, "invalid_ticket_pool");
        return grades;
    }

    // 参数 itemId 为物品编号，balance 为库存，percent 为配置中的五星概率百分数，catalog 为可召唤目录。
    // 返回 RookieChoice，自选箱只列候选，随机券按各星级的实际候选数平分该星级概率。
    internal static RookieChoice PreviewChoice(string itemId, int balance, int percent, SummonCatalog catalog)
    {
        var kind = ChoiceKind(itemId);
        var templates = ChoiceTemplates(catalog, itemId);
        if (!IsRandomTicket(itemId)) return new RookieChoice(itemId, kind, balance, templates);
        var grades = TicketGrades(catalog, kind, templates, percent);
        int five = grades.Count(x => x == 5), four = grades.Length - five;
        var rates = grades.Select(x => x == 5 ? percent / 100d / five : (100 - percent) / 100d / four).ToArray();
        return new RookieChoice(itemId, kind, balance, templates, rates, grades);
    }

    // 参数 player 为玩家，itemId 为物品编号，catalog 为召唤目录，ct 控制取消。返回 Task<RookieChoice>，读取实时数量与概率。
    internal Task<RookieChoice> ReadChoice(string player, string itemId, SummonCatalog catalog, CancellationToken ct) =>
        InGrowthTransaction(player, async (db, tx) =>
        {
            var (balance, percent) = await ChoiceBalance(db, tx, player, itemId, ct);
            return PreviewChoice(itemId, balance, percent, catalog);
        }, ct);

    // string player、itemId 为玩家与物品编号，RookieChoiceRequest input 指定领取项。SummonCatalog catalog 和
    // SummonStore summon 核验并发奖。CancellationToken ct 处理取消，返回 Task<RookieChoiceReceipt>，完成时给出实际领取回执。
    internal Task<RookieChoiceReceipt> RedeemChoice(string player, string itemId, RookieChoiceRequest input,
        SummonCatalog catalog, SummonStore summon, CancellationToken ct)
    {
        var kind = ChoiceKind(itemId);
        if (!Guid.TryParseExact(input.RequestId, "N", out var id) || id == Guid.Empty)
            throw new EntryProblem(400, "invalid_request_id");
        if (string.IsNullOrWhiteSpace(input.TemplateId) || input.TemplateId.Length > 24)
            throw new EntryProblem(400, "invalid_choice");

        var random = IsRandomTicket(itemId);
        if (random && input.TemplateId != "random") throw new EntryProblem(400, "invalid_choice");
        var request = id.ToString("N");
        var receipt = new RookieChoiceReceipt(request, itemId, kind, input.TemplateId, 5);
        var digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { action = "inventory.choice", receipt }));
        return InGrowthTransaction(player, async (db, tx) =>
        {
            // An earlier successful request remains recoverable after the box or catalog changes.
            if (await BeginOperation(db, tx, player, request, digest, ct))
            {
                if (!random) return receipt;
                using var previous = Command(db, tx, """
                    SELECT template_id,stars FROM inventory_ticket_receipt
                    WHERE player_id=@player AND realm_id=@realm AND request_id=@request;
                    """, player);
                previous.Parameters.AddWithValue("@request", request);
                using var reader = await previous.ExecuteReaderAsync(ct);
                if (!await reader.ReadAsync(ct)) throw new EntryProblem(503, "ticket_receipt_missing");
                return receipt with { TemplateId = reader.GetString(0), Stars = reader.GetInt32(1) };
            }
            var candidates = ChoiceTemplates(catalog, itemId);
            if (!random && !candidates.Contains(input.TemplateId, StringComparer.Ordinal))
                throw new EntryProblem(400, "invalid_choice");
            var (balance, fiveStarPercent) = await ChoiceBalance(db, tx, player, itemId, ct);
            if (balance < 1) throw new EntryProblem(409, "choice_empty");

            var awarded = receipt;
            if (random)
            {
                var grades = TicketGrades(catalog, kind, candidates, fiveStarPercent);
                int stars = RandomNumberGenerator.GetInt32(100) < fiveStarPercent ? 5 : 4;
                candidates = candidates.Where((_, index) => grades[index] == stars).ToArray();
                string selected = candidates[RandomNumberGenerator.GetInt32(candidates.Length)];
                awarded = receipt with { TemplateId = selected, Stars = stars };
                await RunArtifactSql(db, tx, player, """
                    INSERT INTO inventory_ticket_receipt(player_id,realm_id,request_id,template_id,stars)
                    VALUES (@player,@realm,@request,@template,@stars);
                    """, ct, ("@request", request), ("@template", selected), ("@stars", stars));
            }

            MailReward[] reward = [new(kind, awarded.TemplateId, 1, "", "", [], Stars: awarded.Stars)];
            await summon.CheckMailRewards(db, tx, player, reward, ct);
            await PostMaterial(db, tx, player, request, itemId, -1, ct);
            await summon.PostMailRewards(db, tx, player, reward, request, random ? "summon-ticket" : "rookie-choice", ct);
            await OperationAudit.Record(db, tx, "inventory.choice.redeem", "arena_player", player,
                "inventory_request", request, null, ct, kind == "hero"
                    ? new AuditResult(Hero: awarded.TemplateId)
                    : new AuditResult(Artifact: awarded.TemplateId));
            return awarded;
        }, ct);
    }
}
