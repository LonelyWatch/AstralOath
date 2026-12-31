using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Mail;
using MySqlConnector;
using Xunit;

[Collection("Daily quest accounts")]
public sealed class MailRegistryTests
{
    /// <summary>无参数，返回 Task。核对后台目录与背包、商店、开放英雄及神器模板同源，分批投递并领取全部合法附件。</summary>
    [MySqlFact]
    public async Task CatalogCoversRegisteredItemsAndIssuedTemplates()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        var connection = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        await using var fixture = await SocialFixture.Create();
        using var client = fixture.Factory.CreateClient();
        await using var account = await DailyQuestTests.Register(fixture.Factory, client);
        await DailyQuestTests.Enter(client);
        var store = new MailStore(connection, MailCatalog.Load());
        var catalog = JsonSerializer.SerializeToElement(await store.OperatorCatalog(ct), JsonSerializerOptions.Web);
        Assert.Equal("undying-memory",catalog.GetProperty("realmId").GetString());
        Assert.Contains(catalog.GetProperty("templates").EnumerateArray(), x => x.GetProperty("id").GetString() == "maintenance");
        var rows = catalog.GetProperty("resources").EnumerateArray().ToArray();
        var resources = rows.ToDictionary(r => (Kind:r.GetProperty("kind").GetString()!,Key:r.GetProperty("key").GetString()!));
        Assert.Equal("5★月光英雄自选箱",resources[("material","moonlight_hero_choice")].GetProperty("name").GetString());
        Assert.Equal("星辉熔晶",resources[("material","reforge_crystal")].GetProperty("name").GetString());
        Assert.Contains(("currency","freeCovenant"),resources.Keys);
        Assert.Contains(("bundle","gm_gift"),resources.Keys);
        Assert.All(resources, x => Assert.Equal(x.Key.Kind is "hero" or "artifact" or "equipment" ? 10 : 1_000_000,
            x.Value.GetProperty("maxQuantity").GetInt32()));
        var summon = AstralOath.Server.Summon.SummonCatalog.Load(AstralOath.Server.Battle.ArtifactCatalogReader.Load());
        Assert.Equal(summon.HeroGrades.Keys.Where(HeroLaunchPolicy.Current.Allows).Order(),
            resources.Keys.Where(x => x.Kind == "hero").Select(x => x.Key).Order());
        Assert.Equal(summon.ArtifactGrades.Keys.Order(),resources.Keys.Where(x => x.Kind == "artifact").Select(x => x.Key).Order());
        foreach (var material in AstralOath.Server.Inventory.EquipmentEnhancementCatalog.Rules.Materials)
            Assert.Contains(("material",material.Id),resources.Keys);
        foreach (var item in AstralOath.Server.Shop.ShopCatalog.Arena)
            Assert.Contains(resources.Keys,k => k.Key == item.Material);
        await using var db = new MySqlConnection(connection);
        await db.OpenAsync(ct);
        using var query = new MySqlCommand("SELECT item_id FROM hero_growth_item_config",db);
        await using (var reader = await query.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct))
                Assert.Single(resources.Keys,k => k.Key == reader.GetString(0));

        Assert.Contains(("equipment","custom"),resources.Keys);
        foreach (var batch in resources.Keys.Where(k => k != ("equipment","custom")).Chunk(20))
        {
            var attachments = batch.Select(x => new MailAttachmentInput(x.Kind,x.Key,1)).ToArray();
            var preview = await store.PreviewOperator(new("undying-memory","qa-registry","ids",[account.Id],[],
                new(Title:"目录核对", Attachments:attachments)),ct);
            Assert.Equal(batch,preview.Mail.Attachments.Select(x => (x.Kind,x.Key)));
            Assert.All(preview.Mail.Attachments, item =>
            {
                Assert.False(string.IsNullOrWhiteSpace(item.Icon));
                if (item.Kind == "equipment") Assert.Equal(item.Key,item.Equipment?.TemplateId);
                if (item.Kind is "hero" or "artifact") Assert.InRange(item.Stars,1,6);
            });
            var sent = await store.ConfirmOperator(preview.PreviewId, "qa-registry", ct);
            Assert.Equal(1, sent.DeliveredCount);
            var letter = Assert.Single((await store.ReadPage(account.Id, false, null, 20, ct)).Items,
                item => item.Title == preview.Mail.Title);
            var receipt = await store.Claim(account.Id, new(Guid.NewGuid().ToString("N"), letter.DeliveryId), ct);
            Assert.Equal(letter.DeliveryId, Assert.Single(receipt.Claimed));
            Assert.Equal(preview.Mail.Rewards.Select(x => (x.Kind, x.Key, x.Quantity)).Order(),
                receipt.Rewards.Select(x => (x.Kind, x.Key, x.Quantity)).Order());
        }
    }

    /// <summary>无参数，返回 Task。演练运营邮件和活动使用同一批新附件，核对领取、重试、实例、钱包及错误输入。</summary>
    [MySqlFact]
    public async Task OperatorAndCampaignDeliverRegisteredItemsOnlyOnce()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = deadline.Token;
        var connection = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        await using var fixture = await SocialFixture.Create();
        using var client = fixture.Factory.CreateClient();
        await using var account = await DailyQuestTests.Register(fixture.Factory, client);
        await DailyQuestTests.Enter(client);
        var store = new MailStore(connection, MailCatalog.Load());
        var before = await store.ReadSummary(account.Id, ct);
        await using var db = new MySqlConnection(connection);
        await db.OpenAsync(ct);

        // 无参数，返回 Task<long>，汇总本次应新增的背包余额与实例数量，独立于回执核对实际入账。
        async Task<long> Holdings()
        {
            using var cmd = new MySqlCommand("""
                SELECT COALESCE(SUM(balance),0)
                  + (SELECT COUNT(*) FROM inventory_hero WHERE player_id=@id AND template_id='c1112')
                  + (SELECT COUNT(*) FROM inventory_artifact WHERE player_id=@id AND template_id='ef302')
                  + (SELECT COUNT(*) FROM inventory_equipment WHERE player_id=@id AND template_id IN ('eah31w','training_critical_boots'))
                FROM inventory_artifact_material WHERE player_id=@id AND material_id IN
                  ('ma_m8011','ma_gradejump_1','ma_elemental_3','ma_est6j','friendship','silverTransmitStones','rookie_hero_choice','reforge_crystal')
                """, db);
            cmd.Parameters.AddWithValue("@id", account.Id);
            return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
        }

        var initial = await Holdings();
        var draft = new MailDraft(Title: "测试物品", Attachments: [
            new("material","ma_m8011",3), new("material","ma_gradejump_1",1), new("material","ma_elemental_3",2),
            new("material","ma_est6j",1), new("material","friendship",50), new("material","silverTransmitStones",8),
            new("material","rookie_hero_choice",1), new("currency","flags",4), new("currency","conquest",73),
            new("hero","c1112",1), new("artifact","ef302",1), new("equipment","eah31w",1),
            new("equipment","training_critical_boots",1), new("material","reforge_crystal",200)]);
        var input = new MailOperatorPreviewRequest("undying-memory","qa-registry","ids",[account.Id],[],draft);
        var preview = await store.PreviewOperator(input, ct);
        var rewards = preview.Mail.Rewards;
        Assert.Equal("佛里蒂丝", Assert.Single(rewards, x => x.Key == "c1112").Name);
        Assert.Equal(88, Assert.Single(rewards, x => x.Key == "eah31w").Equipment!.ItemLevel);
        var crystal = Assert.Single(rewards, x => x.Key == "reforge_crystal");
        Assert.Equal("星辉熔晶", crystal.Name);
        Assert.Equal("reforge_crystal", crystal.Icon);
        Assert.Equal(200, crystal.Quantity);
        var start = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddDays(1);
        var edit = new MailCampaignEdit(Guid.NewGuid().ToString("N"), 0, "活动", "once", start, null, false, draft);
        var campaign = Assert.IsType<MailCampaignView>(await store.Campaign("preview",
            JsonSerializer.Serialize(edit, MailCatalog.Json), input.OperatorId, ct));
        Assert.Equal(JsonSerializer.Serialize(rewards), JsonSerializer.Serialize(campaign.Frozen.Rewards));
        var sent = await store.ConfirmOperator(preview.PreviewId,input.OperatorId,ct);
        Assert.Equal(1, sent.DeliveredCount);
        var item = Assert.Single((await store.ReadPage(account.Id, false, null, 20, ct)).Items, i => i.Title == draft.Title);
        var request = new MailClaimInput(Guid.NewGuid().ToString("N"), item.DeliveryId);
        var receipt = await store.Claim(account.Id, request, ct);
        Assert.Equal(receipt.Claimed, (await store.Claim(account.Id, request, ct)).Claimed);
        Assert.Equal(before.Balances!.Flags + 4, receipt.Summary.Balances!.Flags);
        Assert.Equal(before.Balances.ConquestPoints + 73, receipt.Summary.Balances.ConquestPoints);
        Assert.Equal(initial + 270, await Holdings());
        foreach (var invalid in new MailAttachmentInput[] {
            new("material", "no_such_item", 1), new("hero","c1034",1), new("artifact","ef302",11),
            new("material","bookmarks",1), new("material","flags",1), new("material","ef302",1),
            new("material","ma_m8011",0), new("buff","dailyGoldBoost",1) })
        {
            var error = await Assert.ThrowsAsync<EntryProblem>(() =>
                store.PreviewOperator(input with { Draft = draft with { Attachments = [invalid] } }, ct));
            Assert.Equal("invalid_mail_spec", error.Code);
        }
    }
}
