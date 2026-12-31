using System.Globalization;
using System.Text.Json;
using AstralOath.Server.Entry;
using MySqlConnector;

namespace AstralOath.Server.Mail;

internal sealed partial class MailStore
{
    private const string GoldTemplate = "dungeonGoldMakeup";
    private const int GoldInstallment = 50_000_000;
    private sealed record GoldLetter(string Title, string Body, int ExpiresInDays);

    // 无参数，返回 GoldLetter。只有服务端根据历史记录获得的金额可以使用这个系统模板。
    private static GoldLetter ReadGoldLetter()
    {
        using var input = typeof(MailStore).Assembly.GetManifestResourceStream("AstralOath.GoldMakeup")
            ?? throw new InvalidDataException("Missing dungeon gold notice.");
        return JsonSerializer.Deserialize<GoldLetter>(input, MailCatalog.Json)
            ?? throw new InvalidDataException("Invalid dungeon gold notice.");
    }

    // db、tx 是已锁定玩家及邮箱的事务，player 为档案编号，now 为数据库时间，catalog 为邮件目录，ct 控制取消。
    // 返回 Task。每个档案最多占用一个格子，满箱或信件过期都不扣额度。只在有了可领空间时缩小本封。
    private static async Task DeliverGoldPart(MySqlConnection db, MySqlTransaction tx, string player, DateTime now,
        MailCatalog catalog, CancellationToken ct)
    {
        decimal total, left;
        using (var read = OwnerSql(db, tx, player, """
            SELECT m.total_gold,m.unclaimed_gold FROM dungeon_gold_makeup m
            LEFT JOIN mail_delivery d ON d.delivery_id=m.delivery_id AND d.realm_id=m.realm_id AND d.player_id=m.player_id
            WHERE m.realm_id=@realm AND m.player_id=@player AND m.unclaimed_gold>0
              AND (m.delivery_id IS NULL OR d.outcome='expired')
            """))
        await using (var row = await read.ExecuteReaderAsync(ct))
        {
            if (!await row.ReadAsync(ct)) return;
            total = row.GetDecimal(0);
            left = row.GetDecimal(1);
        }
        if (await AvailableSlots(db, tx, player, ct) == 0) return;
        using var balance = OwnerSql(db, tx, player, """
            SELECT balance FROM inventory_artifact_material
            WHERE player_id=@player AND realm_id=@realm AND material_id='gold'
            """);
        int room = 1_000_000_000 - Convert.ToInt32(await balance.ExecuteScalarAsync(ct));
        int amount = (int)decimal.Min(left, room > 0 ? Math.Min(room, GoldInstallment) : GoldInstallment);
        var notice = ReadGoldLetter();
        var body = string.Format(CultureInfo.InvariantCulture, notice.Body, total, amount, left - amount);
        var letter = catalog.Freeze(new MailDraft(SenderId: "courier", Title: notice.Title, Body: body,
            ExpiresInDays: notice.ExpiresInDays, Attachments: [new("material", "gold", 1)]));
        // 复用目录的物品名称、图标与币种。大额额度只在受信路径拆分，运营及 GM 邮件的上限不变。
        var gold = letter.Rewards.Single() with { Quantity = amount };
        letter = letter with { TemplateId = GoldTemplate, Attachments = [gold], Rewards = [gold] };
        string id = await DeliverSystem(db, tx, player, "dungeon.gold", letter, now, ct);
        await Execute(OwnerSql(db, tx, player, """
            UPDATE dungeon_gold_makeup SET delivery_id=@id WHERE realm_id=@realm AND player_id=@player
            """, ("@id", id)), ct);
    }

    // db、tx 为当前领件事务，player 为档案编号，item 为已发放信件，ct 控制取消。
    // 返回 Task。领取与扣减剩余额度同事务，必须对应唯一在途信件，重放不新建下一封。
    private static async Task ClaimGoldPart(MySqlConnection db, MySqlTransaction tx, string player, MailItem item, CancellationToken ct)
    {
        if (item.TemplateId != GoldTemplate) return;
        if (item.Rewards is not [{ Kind: "material", Key: "gold", Quantity: > 0 and <= GoldInstallment }])
            throw new InvalidDataException("Invalid dungeon gold installment.");
        using var debit = OwnerSql(db, tx, player, """
            UPDATE dungeon_gold_makeup SET delivery_id=NULL,unclaimed_gold=unclaimed_gold-@amount
            WHERE realm_id=@realm AND player_id=@player AND delivery_id=@id AND unclaimed_gold>=@amount
            """, ("@id", item.DeliveryId), ("@amount", item.Rewards[0].Quantity));
        if (await debit.ExecuteNonQueryAsync(ct) != 1)
            throw new EntryProblem(409, "mail_already_claimed");
    }
}
