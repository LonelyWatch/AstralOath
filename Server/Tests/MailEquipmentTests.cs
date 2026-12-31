using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Inventory;
using AstralOath.Server.Mail;
using Xunit;

[Collection("Daily quest accounts")]
public sealed class MailEquipmentTests
{
    private const string Weapon = """
        {"kind":"equipment","key":"custom","quantity":1,"equipment":{
            "itemLevel":85,"enhanceLevel":15,"grade":"epic","slot":"weapon","setId":"speed","mainKind":"attack",
            "icon":"icon_eq_weapon_complete003","name":"晨星之刃","description":"晨星初现。",
            "substats":[{"kind":"speed","value":9,"enhancementCount":2},
                {"kind":"attackPct","value":1200,"enhancementCount":1},
                {"kind":"critChanceBp","value":800,"enhancementCount":1},
                {"kind":"critDamageBp","value":1200,"enhancementCount":1}]}}
        """;
    private static readonly Dictionary<(string Kind,string Key),MailReward> Registry = new();

    /// <summary>string json 是单个待发附件的操作端输入。返回 MailAttachmentInput，包含所有输入校验前字段。</summary>
    private static MailAttachmentInput Parse(string json) =>
        JsonSerializer.Deserialize<MailAttachmentInput>(json, MailCatalog.Json)!;

    /// <summary>无参数，返回 void。核对管理目录、固定装备与定制装备权限边界。</summary>
    [Fact]
    public void OnlyOperatorsMaySpecifyEquipment()
    {
        var catalog = MailCatalog.Load();
        var view = JsonSerializer.SerializeToElement(catalog.OperatorView(Registry),MailCatalog.Json);
        Assert.Contains(view.GetProperty("resources").EnumerateArray(), row =>
            row.GetProperty("kind").GetString() == "equipment" && row.GetProperty("key").GetString() == "custom");
        var rules = view.GetProperty("equipmentRules");
        Assert.Contains(rules.GetProperty("icons").EnumerateArray(), row =>
            row.GetProperty("slot").GetString() == "weapon" && row.GetProperty("icon").GetString() == "icon_eq_weapon_complete003");
        Assert.Contains(rules.GetProperty("icons").EnumerateArray(), row =>
            row.GetProperty("slot").GetString() == "boots" && row.GetProperty("icon").GetString() == "IconEqBootArena026");
        Assert.False(JsonSerializer.SerializeToElement(catalog.SafeCatalog(), MailCatalog.Json).TryGetProperty("equipmentRules", out _));
        var input = Parse(Weapon);
        Assert.Throws<EntryProblem>(() => catalog.Freeze(new(Title:"自定义", Attachments:[input])));
        Assert.Throws<EntryProblem>(() => catalog.Freeze(new(Title:"未配置", Attachments:[new("equipment","custom",1)]), Registry));
        Assert.Throws<EntryProblem>(() => catalog.Freeze(new(Title:"覆盖", Attachments:[input with { Kind="currency", Key="gold" }]),
            new Dictionary<(string,string),MailReward>{[("currency","gold")]=new("currency","gold",1,"金币","gold",[])}));
        Assert.Throws<JsonException>(() => Parse(Weapon.Replace("\"itemLevel\":85", "\"mainValue\":999,\"itemLevel\":85")));
    }

    /// <summary>无参数，返回 void。核对同配置合并，不同配置分别冻结，主属性由服务端计算，重铸使用原副属性历史。</summary>
    [Fact]
    public void LegalRollsHaveStableIdentityAndAuthoritativeValues()
    {
        var catalog = MailCatalog.Load();
        var forged = Weapon.Replace("Level\":85","Level\":90").Replace("value\":9","value\":11")
            .Replace("value\":800","value\":1000").Replace("value\":1200","value\":1500")
            .Replace("\"critDamageBp\",\"value\":1500","\"critDamageBp\",\"value\":1400");
        var first = Parse(Weapon);
        var second = Parse(Weapon.Replace("晨星之刃","晨曦之刃"));
        var draft = new MailDraft(Title:"装备",Attachments:[first,second,first,Parse(forged)]);
        var mail = catalog.Freeze(draft, Registry);
        Assert.Equal(3,mail.Rewards.Length);
        Assert.Equal(2,Assert.Single(mail.Rewards,x => x.Key == mail.Attachments[0].Key).Quantity);
        Assert.Equal(mail.Attachments.Select(x => x.Key),catalog.Freeze(draft,Registry).Attachments.Select(x => x.Key));
        var original = mail.Attachments[0];
        Assert.Equal(original.Key,original.Equipment!.TemplateId);
        Assert.Equal("晨星之刃",original.Name);
        Assert.Equal("icon_eq_weapon_complete003",original.Icon);
        Assert.Equal(new OwnedEquipmentStat("attack",500),original.Equipment.MainStat);
        Assert.Equal(525,mail.Attachments[^1].Equipment!.MainStat.Value);
        var gear = JsonSerializer.SerializeToElement(original.Equipment,MailCatalog.Json);
        Assert.Equal("晨星初现。",gear.GetProperty("displayDescription").GetString());
        Assert.Equal("icon_eq_weapon_complete003",gear.GetProperty("displayIcon").GetString());
        Assert.Equal("晨星之刃",gear.GetProperty("displayName").GetString());
    }

    /// <summary>无参数，返回 void。拒绝越界等级、非本部位主副词条和图标、伪造强化次数、非法文字与资源路径。</summary>
    [Fact]
    public void InvalidCombinationsAndUnreachableRollsAreRejected()
    {
        var catalog = MailCatalog.Load();
        foreach (var (from, to) in new (string,string)[]
        {
            ("quantity\":1","quantity\":11"), ("Level\":85","Level\":88"), ("Level\":85,\"enhanceLevel\":15","Level\":90,\"enhanceLevel\":14"),
            ("Level\":15","Level\":16"), ("Level\":15","Level\":14"), ("epic","super"),
            ("setId\":\"speed","setId\":\"unknown"), ("weapon\"","fake\""), ("mainKind\":\"attack","mainKind\":\"speed"),
            ("attackPct","defensePct"), ("attackPct","attack"), ("critDamageBp","critChanceBp"),
            ("value\":9","value\":16"), ("value\":800","value\":801"), ("Count\":2","Count\":1"),
            ("Count\":2","Count\":-1"), ("icon_eq_weapon_complete003","icon_eq_ring_complete003"),
            ("icon_eq_weapon_complete003","https://example.invalid/test.png"), ("晨星之刃","<b>无效</b>"),
            ("晨星之刃",new string('a',41)), ("晨星初现。",new string('b',241))
        })
        {
            var json = Weapon.Replace(from,to);
            Assert.NotEqual(Weapon,json);
            var invalid = Parse(json);
            Assert.Equal("invalid_mail_spec",Assert.Throws<EntryProblem>(() => catalog.Freeze(
                new(Title:"无效",Attachments:[invalid]),Registry)).Message);
        }
        var mismatched = Weapon.Replace("Level\":85","Level\":90").Replace("value\":9","value\":6");
        Assert.Throws<EntryProblem>(() => catalog.Freeze(new(Title:"重铸增量不足",Attachments:[Parse(mismatched)]),Registry));
        // +12 的英雄品质第四条刚解锁，前三次强化不能分配给它，即使合计次数吻合。
        var late = Weapon.Replace("epic","heroic").Replace("Level\":15","Level\":12")
            .Replace("value\":9,\"enhancementCount\":2","value\":3,\"enhancementCount\":0");
        Assert.Throws<EntryProblem>(() => catalog.Freeze(new(Title:"无效历史",Attachments:[Parse(late)]),Registry));
    }

    /// <summary>无参数，返回 void。逐一核对可选主属性和全部强化阶段，测试每个部位与品质真实允许的词条数和默认展示。</summary>
    [Fact]
    public void EveryConfiguredProfileAcceptsItsOwnLegalMilestones()
    {
        var catalog = MailCatalog.Load();
        var view = JsonSerializer.SerializeToElement(catalog.OperatorView(Registry),MailCatalog.Json);
        var profiles = view.GetProperty("equipmentRules").GetProperty("profiles").EnumerateArray().ToArray();
        var rules = EquipmentEnhancementCatalog.Rules.Profiles.Where(p => p.ItemLevel == 90 ||
            p.Supported && EquipmentEnhancementSource.IsDungeonLevel(p.ItemLevel)).ToArray();
        Assert.Equal(rules.Length,profiles.Length);
        Assert.DoesNotContain(profiles,row => row.GetProperty("itemLevel").GetInt32() == 88);
        foreach (var profile in rules)
        {
            var quality = EquipmentEnhancementCatalog.Qualities.Single(q => q.Grade == profile.Grade);
            int source = profile.ItemLevel == 90 ? 85 : profile.ItemLevel;
            var kinds = EquipmentEnhancementEngine.LegalSubstats(profile.Slot,profile.MainKind).Take(4).ToArray();
            var bases = kinds.Select(k => EquipmentEnhancementEngine.RollValue(source,profile.Grade,k,_ => 0)).ToArray();
            for (int level = profile.ItemLevel == 90 ? 15 : 0; level <= 15; level++)
            {
                int added = quality.AddMilestones.Count(m => m <= level);
                var stats = new MailEquipmentStatInput[quality.InitialSubstats + added];
                for (int index = 0; index < stats.Length; index++)
                {
                    int count = index == 0 ? level / 3 - added : 0;
                    int gain = profile.ItemLevel == 90 ? EquipmentReforge.Increment(kinds[index],count) : 0;
                    stats[index] = new(kinds[index],bases[index] * (count + 1) + gain,count);
                }
                var input = new MailEquipmentInput(profile.Slot,"speed",profile.ItemLevel,level,profile.Grade,profile.MainKind,stats);
                var mail = catalog.Freeze(new(Title:"曲线",Attachments:[new("equipment","custom",1,input)]),Registry);
                var item = Assert.Single(mail.Rewards).Equipment!;
                Assert.Equal(profile.MainValues[level],item.MainStat.Value);
                Assert.Equal(profile.Id,item.EnhancementProfileId);
                Assert.Null(item.DisplayDescription);
                Assert.Null(item.DisplayName);
                Assert.Null(item.DisplayIcon);
            }
        }
    }

    /// <summary>无参数，返回 Task。真实预览、发放、领取后，核实越权拦截、领取幂等、回执脱敏、审计及重铸后外观。</summary>
    [MySqlFact]
    public async Task CustomizedEquipmentSurvivesDeliveryAndClaim()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct = timeout.Token;
        var connection = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        await using var fixture = await SocialFixture.Create();
        using var client = fixture.Factory.CreateClient();
        await using var account = await DailyQuestTests.Register(fixture.Factory,client);
        await DailyQuestTests.Enter(client);
        var store = new MailStore(connection,MailCatalog.Load());
        var draft = new MailDraft(Title:"定制装备",Attachments:[Parse(Weapon),Parse(Weapon.Replace("晨星之刃","晨曦之刃")),
            new("material","gold",EquipmentReforge.Gold),new("material",EquipmentReforge.Material,EquipmentReforge.Cost)]);
        var preview = await store.PreviewOperator(new("undying-memory","qa-gear","ids",[account.Id],[],draft),ct);
        var sent = await store.ConfirmOperator(preview.PreviewId,"qa-gear",ct);
        Assert.Equal(1,sent.DeliveredCount);
        var letter = Assert.Single((await store.ReadPage(account.Id,false,null,20,ct)).Items,x => x.Title == draft.Title);
        var claim = new MailClaimInput(Guid.NewGuid().ToString("N"),letter.DeliveryId);
        using var other = fixture.Factory.CreateClient();
        await using var stranger = await DailyQuestTests.Register(fixture.Factory,other);
        await DailyQuestTests.Enter(other);
        using var denied = await other.PostAsJsonAsync("/api/mail/claim",claim,ct);
        Assert.Equal(HttpStatusCode.NotFound,denied.StatusCode);
        string error = await denied.Content.ReadAsStringAsync(ct);
        Assert.False(error.Contains(account.Id) || error.Contains(letter.DeliveryId) || error.Contains("displayName") || error.Contains(preview.Mail.Attachments[0].Key));
        var inbox = await client.GetStringAsync("/api/mail/inbox",ct);
        using var first = await client.PostAsJsonAsync("/api/mail/claim",claim,ct);
        first.EnsureSuccessStatusCode();
        string receipt = await first.Content.ReadAsStringAsync(ct);
        using var second = await client.PostAsJsonAsync("/api/mail/claim",claim,ct);
        second.EnsureSuccessStatusCode();
        Assert.Equal(receipt,await second.Content.ReadAsStringAsync(ct));
        using var repeated = await client.PostAsJsonAsync("/api/mail/claim",claim with { RequestId = SocialFixture.Id() },ct);
        Assert.Equal(HttpStatusCode.Conflict,repeated.StatusCode);
        foreach (var text in new[] { inbox, receipt, await client.GetStringAsync("/api/mail/history",ct) })
        {
            Assert.False(text.Contains("qa-gear") || text.Contains(stranger.Id) || text.Contains("@example.test") ||
                text.Contains(client.DefaultRequestHeaders.Authorization!.Parameter!) || text.Contains("operatorId") ||
                text.Contains("equipmentRules") || text.Contains("password",StringComparison.OrdinalIgnoreCase));
            Assert.Contains(letter.DeliveryId,text);
        }
        Assert.Equal(2,await fixture.Count("""
            SELECT COUNT(*) FROM game_operation_audit WHERE subject_id=@p AND subject_type='mail_delivery'
              AND actor_type='arena_player' AND operation IN ('mail.delivery','mail.claim')
              AND client_event_id IS NULL AND result_json IS NULL
            """,letter.DeliveryId));
        var inventory = new InventoryStore(connection);
        var snapshot = await inventory.ReadEquipment(account.Id,ct);
        foreach (var proposed in preview.Mail.Attachments.Where(x => x.Kind == "equipment"))
        {
            var item = Assert.Single(snapshot.Items, x => x.TemplateId == proposed.Key);
            Assert.Equal(525,EquipmentReforge.Preview(item)!.MainValue);
            var saved = JsonSerializer.SerializeToElement(item,MailCatalog.Json);
            Assert.Equal(proposed.Name,saved.GetProperty("displayName").GetString());
            Assert.Equal(proposed.Icon,saved.GetProperty("displayIcon").GetString());
            Assert.Equal("晨星初现。",saved.GetProperty("displayDescription").GetString());
        }
        var target = snapshot.Items.Single(item => item.TemplateId == preview.Mail.Attachments[0].Key);
        var result = await inventory.ChangeEquipment(account.Id,new(Guid.NewGuid().ToString("N"),"reforge",target.InstanceId,
            null,target.Slot,snapshot.Version),ct);
        var upgraded = Assert.Single(result.Items,x => x.InstanceId == target.InstanceId);
        Assert.Equal(90,upgraded.ItemLevel);
        Assert.Equal(525,upgraded.MainStat.Value);
        Assert.Equal(new[] {11,1500,1000,1400},upgraded.Substats.Select(stat => stat.Value));
        Assert.Equal("晨星之刃",upgraded.DisplayName);
        Assert.Equal("晨星初现。",upgraded.DisplayDescription);
        Assert.Equal("icon_eq_weapon_complete003",upgraded.DisplayIcon);
    }
}
