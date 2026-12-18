using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Mail;
using AstralOath.Server.Summon;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

internal sealed record RookieChoice(string ItemId, string Kind, int Quantity, string[] TemplateIds);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record RookieChoiceRequest(string? RequestId, string? TemplateId);

internal sealed record RookieChoiceReceipt(string RequestId, string ItemId, string Kind, string TemplateId, int Stars);

internal sealed partial class InventoryStore
{
    private static string ChoiceKind(string itemId) => itemId switch
    {
        "rookie_hero_choice" => "hero",
        "rookie_artifact_choice" => "artifact",
        _ => throw new EntryProblem(404, "choice_not_found")
    };

    // Candidates span all eligible covenant wishes, not just the account's seven selections.
    // The current banner also lists Seaside Bellona, a limited hero excluded from this box.
    private static string[] ChoiceTemplates(SummonCatalog catalog, string kind) => kind == "hero"
        ? catalog.WishHeroCandidates.Where(id => id != "c5071").ToArray()
        : catalog.WishArtifactCandidates;

    private static async Task<int> ChoiceBalance(MySqlConnection db, MySqlTransaction tx, string player,
        string itemId, CancellationToken ct)
    {
        using var query = Command(db, tx, """
            SELECT COALESCE(m.balance,0) FROM hero_growth_item_config i
            LEFT JOIN inventory_artifact_material m
              ON m.material_id=i.item_id AND m.player_id=@player AND m.realm_id=@realm
            WHERE i.item_id=@item AND i.action_id='choice' AND i.category='tool';
            """, player);
        query.Parameters.AddWithValue("@item", itemId);
        var balance = await query.ExecuteScalarAsync(ct) ?? throw new EntryProblem(404, "choice_not_found");
        return Convert.ToInt32(balance);
    }

    internal Task<RookieChoice> ReadChoice(string player, string itemId, SummonCatalog catalog, CancellationToken ct)
    {
        var kind = ChoiceKind(itemId);
        return InGrowthTransaction(player, async (db, tx) =>
            new RookieChoice(itemId, kind, await ChoiceBalance(db, tx, player, itemId, ct),
                ChoiceTemplates(catalog, kind)), ct);
    }

    internal Task<RookieChoiceReceipt> RedeemChoice(string player, string itemId, RookieChoiceRequest input,
        SummonCatalog catalog, SummonStore summon, CancellationToken ct)
    {
        var kind = ChoiceKind(itemId);
        if (!Guid.TryParseExact(input.RequestId, "N", out var id) || id == Guid.Empty)
            throw new EntryProblem(400, "invalid_request_id");
        if (string.IsNullOrWhiteSpace(input.TemplateId) || input.TemplateId.Length > 24)
            throw new EntryProblem(400, "invalid_choice");

        var request = id.ToString("N");
        var receipt = new RookieChoiceReceipt(request, itemId, kind, input.TemplateId, 5);
        var digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { action = "inventory.choice", receipt }));
        return InGrowthTransaction(player, async (db, tx) =>
        {
            // An earlier successful request remains recoverable after the box or catalog changes.
            if (await BeginOperation(db, tx, player, request, digest, ct)) return receipt;
            if (!ChoiceTemplates(catalog, kind).Contains(input.TemplateId, StringComparer.Ordinal))
                throw new EntryProblem(400, "invalid_choice");
            if (await ChoiceBalance(db, tx, player, itemId, ct) < 1)
                throw new EntryProblem(409, "choice_empty");

            MailReward[] reward = [new(kind, input.TemplateId, 1, "", "", [], Stars: receipt.Stars)];
            await summon.CheckMailRewards(db, tx, player, reward, ct);
            await PostMaterial(db, tx, player, request, itemId, -1, ct);
            await summon.PostMailRewards(db, tx, player, reward, request, "rookie-choice", ct);
            await OperationAudit.Record(db, tx, "inventory.choice.redeem", "arena_player", player,
                "inventory_request", request, null, ct);
            return receipt;
        }, ct);
    }
}
