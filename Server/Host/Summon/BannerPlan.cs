using System.Text.Json;
using System.Text.RegularExpressions;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using MySqlConnector;
using static AstralOath.Server.Summon.SummonCatalog;

namespace AstralOath.Server.Summon;

internal sealed record BannerEdit(string Id, string Kind, string Title, DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc, string[] Heroes, string? Artifact, GroupCandidate[] Pairs,
    int Cost = 0, int Pity = 0, int FourPity = 0, int BonusAfter = 0);
internal sealed record BannerRequest(long Version, BannerEdit Banner, bool Create);

// 仅保存运营修改过的行。概率组、费用、预览技能、保底规则始终取服务器模板。
internal sealed class BannerPlan
{
    private readonly BannerEdit[] overrides;
    internal BannerEdit[] Banners { get; }
    internal SummonCatalog Catalog { get; }
    private readonly Hero[] heroes;
    private readonly Dictionary<string,string> artifacts;
    private sealed record Hero(string Id, string NameKey, int BaseStars, string Element);
    private sealed record Roster(Hero[] Heroes);

    // 从内置模板和数据库覆盖行构建不可变排期。string? json 为空时使用内置排期，返回 BannerPlan。
    internal static BannerPlan Load(string? json) => new(json == null ? [] :
        JsonSerializer.Deserialize<BannerEdit[]>(json,JsonOptions) ?? throw new InvalidDataException("卡池数据不完整。"));

    // 参数 changes 是完整覆盖行数组。构造时统一校验真实抽卡目录，构造函数无返回值。
    private BannerPlan(BannerEdit[] changes)
    {
        overrides = changes;
        var raw = ReadResource("AstralOath.SummonBanners");
        var source = JsonSerializer.Deserialize<SummonConfiguration>(raw,JsonOptions)!;
        var battle = ReadResource("AstralOath.BattleCatalog");
        var templates = source.Banners.ToList();
        foreach (var row in changes)
        {
            int index = templates.FindIndex(x => x.Id == row.Id);
            var model = index < 0 ? source.Banners.First(x=>Kind(x)==row.Kind) : templates[index];
            var featured = row.Heroes.Select(id => model.FeaturedHeroes?.FirstOrDefault(x => x.HeroId == id)
                ?? new SummonFeature(id, Background: row.Kind == "mystic" ? "arena" : "forest")).ToArray();
            var updated = model with
            {
                Id=row.Id, Title=row.Title, StartUtc=row.StartUtc, EndUtc=row.EndUtc, FeaturedHero=null,
                FeaturedHeroes=featured.Length == 0 ? null : featured, FeaturedArtifact=row.Artifact,
                GroupCandidates=row.Kind == "group" ? row.Pairs : null
            };
            if (index < 0) templates.Add(updated);
            else templates[index] = updated;
        }
        var config = changes.Length == 0 ? raw : JsonSerializer.Serialize(source with { Banners=templates.ToArray() },JsonOptions);
        Catalog = new SummonCatalog(config,battle,ArtifactCatalogReader.Load());
        var allowed=source.Heroes.Concat(source.LimitedHeroes ?? []).ToHashSet(StringComparer.Ordinal);
        heroes=JsonSerializer.Deserialize<Roster>(battle,JsonOptions)!.Heroes.Where(h => allowed.Contains(h.Id)
            && h.BaseStars is 4 or 5 && HeroLaunchPolicy.Current.Allows(h.Id)).ToArray();
        using var items = JsonDocument.Parse(ReadResource("AstralOath.ArtifactCatalog"));
        artifacts=items.RootElement.GetProperty("templates").EnumerateArray()
            .Where(x=>Catalog.WishArtifactCandidates.Contains(x.GetProperty("id").GetString()))
            .ToDictionary(x=>x.GetProperty("id").GetString()!, x=>x.GetProperty("name").GetString()!);
        Banners=templates.Select(x=>new BannerEdit(x.Id,Kind(x),x.Title,x.StartUtc,x.EndUtc,
            x.FeaturedHeroes?.Select(h=>h.HeroId).ToArray() ?? [],x.FeaturedArtifact,x.GroupCandidates ?? [],
            x.BookmarksPerDraw,x.PityMisses,x.FourPityMisses,x.BonusAfter)).ToArray();
    }

    // 参数 x 为服务器模板，返回 string 供管理页面区分可编辑字段。
    private static string Kind(SummonBanner x) => x.GroupCandidates != null ? "group" :
        x.SelectByStars ? "mystic" : x.BonusAfter>0 ? "galaxy" : x.UsesWishlist ? "covenant" : "pickup";

    // 无参数，返回 string 仅含覆盖行，未变更的模板随服务更新。
    internal string Serialize() => JsonSerializer.Serialize(overrides,JsonOptions);

    // row 是拟修改的一行，create 指示复制新期，now 为服务器时钟。返回 BannerPlan 新快照，原快照保持不变。
    internal BannerPlan Change(BannerEdit row, bool create, DateTimeOffset now)
    {
        if (row is not { Heroes:not null, Pairs:not null } || row.Kind is not ("pickup" or "mystic" or "group") ||
            !Regex.IsMatch(row.Id ?? "", @"\A[a-z0-9_]{3,40}\z") || string.IsNullOrWhiteSpace(row.Title)
            || row.Title.Length>40 || row.Title.Any(char.IsControl) || row.Title.IndexOfAny(['<','>'])>=0)
            throw new InvalidDataException("请检查卡池类型、编号和标题，标题最多 40 字。");
        var old = Banners.FirstOrDefault(b=>b.Id==row.Id);
        if (create != (old==null) || old!=null && old.Kind!=row.Kind)
            throw new InvalidDataException("期号已被占用、类型不一致或原期不存在。");
        if (old?.EndUtc<=now) throw new InvalidDataException("已经结束的卡池只能复制为新期。");
        bool live = old != null && (old.StartUtc==null || old.StartUtc<=now);
        row = row with { Title=row.Title.Trim(), StartUtc=row.StartUtc?.ToUniversalTime(),
            EndUtc=row.EndUtc?.ToUniversalTime(),Artifact=string.IsNullOrEmpty(row.Artifact)?null:row.Artifact };
        if ((!live && (row.StartUtc==null || row.StartUtc<now.AddMinutes(-5) || row.EndUtc==null)) ||
            row.EndUtc <= now || row.StartUtc >= row.EndUtc || row.Kind=="group" && row.EndUtc==null ||
            row.EndUtc>DateTimeOffset.MaxValue.AddDays(-21))
            throw new InvalidDataException("请填写有效的起止时间，新期开始时间不能早于当前时间 5 分钟以上。");
        if (live && (old!.StartUtc!=row.StartUtc || row.Kind=="pickup" && !old.Heroes.SequenceEqual(row.Heroes) ||
            row.Kind=="group" && !old.Pairs.SequenceEqual(row.Pairs)))
            throw new InvalidDataException("进行中的起点、普通 UP 英雄和组合配对不能改动，请另排新期。");
        var ids = row.Kind=="group" ? row.Pairs.Select(p=>p?.HeroId).ToArray() : row.Heroes;
        bool moon=row.Kind=="mystic";
        if (ids.Length is <1 or >16 || ids.Distinct().Count()!=ids.Length ||
            ids.Any(id=>!heroes.Any(h=>h.Id==id && (moon ? h.Element is "light" or "dark" :
                h.Element is not ("light" or "dark") && h.BaseStars==5))) ||
            moon && !new[]{4,5}.All(n=>heroes.Any(h=>h.BaseStars==n && ids.Contains(h.Id))))
            throw new InvalidDataException("请选不重复的可用英雄。神秘池需同时有四、五星光暗英雄，其他池需非光暗五星。");
        if (row.Kind=="group" ? row.Pairs.Length<3 || row.Heroes.Length!=0 || row.Artifact!=null ||
                row.Pairs.Any(p=>!artifacts.ContainsKey(p.ArtifactId??"")) ||
                row.Pairs.DistinctBy(p=>p.ArtifactId).Count()!=row.Pairs.Length :
            row.Pairs.Length!=0 || (moon ? row.Artifact!=null : !artifacts.ContainsKey(row.Artifact??"")))
            throw new InvalidDataException("请核对五星神器和组合配对，至少三组且不能重复。");
        if (Banners.Any(b=>b.Kind==row.Kind && b.Id!=row.Id && (row.Kind!="pickup" || b.Heroes.Intersect(row.Heroes).Any())
            && (row.StartUtc??DateTimeOffset.MinValue)<(b.EndUtc??DateTimeOffset.MaxValue)
            && (b.StartUtc??DateTimeOffset.MinValue)<(row.EndUtc??DateTimeOffset.MaxValue)))
            throw new InvalidDataException("与已有排期冲突，请先为上一期设置结束时间。");
        return new BannerPlan(overrides.Where(x=>x.Id!=row.Id).Append(row).ToArray());
    }

    // version 为并发版本，now 为服务器当前时间。返回 object 包含本次预览或已生效目录及可选角色、神器。
    internal object View(long version,DateTimeOffset now)
    {
        using var names=JsonDocument.Parse(ReadResource("AstralOath.BannerNames"));
        var text=names.RootElement.GetProperty("rows").EnumerateArray()
            .Where(n=>n.TryGetProperty("key",out _) && n.TryGetProperty("zhCn",out _))
            .GroupBy(n=>n.GetProperty("key").GetString()!).ToDictionary(g=>g.Key,g=>g.First().GetProperty("zhCn").GetString());
        return new { version, nowUtc=now, banners=Banners, heroes=heroes.Select(h=>new {
            h.Id, name=text.GetValueOrDefault(h.NameKey) ?? h.Id, stars=h.BaseStars,h.Element }),
            artifacts=artifacts.Select(x=>new { id=x.Key,name=x.Value }) };
    }

    // action 为读取、预览或保存，connection 为应用连接，ct 取消数据库访问。返回 Task<int> 进程退出码。
    internal static async Task<int> Run(string action,string connection,CancellationToken ct)
    {
        try
        {
            using var inputStream = new StreamReader(Console.OpenStandardInput(),new System.Text.UTF8Encoding(false,true));
            var raw=await inputStream.ReadToEndAsync(ct);
            if (action is not ("read" or "preview" or "save")) throw new InvalidDataException("未知的卡池操作。");
            await using var db=new MySqlConnection(connection);
            await db.OpenAsync(ct);
            await using var tx=await db.BeginTransactionAsync(ct);
            using var read=new MySqlCommand("SELECT version_no,config_json FROM summon_plan WHERE id=1"+
                (action=="save"?" FOR UPDATE":""),db,tx);
            long version;
            string? json;
            await using(var row=await read.ExecuteReaderAsync(ct))
            {
                if (!await row.ReadAsync(ct)) throw new InvalidOperationException("Missing summon_plan.");
                version=row.GetInt64(0);
                json=row.IsDBNull(1)?null:row.GetString(1);
            }
            var plan=Load(json);
            var now=DateTimeOffset.UtcNow;
            if (action!="read")
            {
                var input=JsonSerializer.Deserialize<BannerRequest>(raw,JsonOptions);
                if (input==null || input.Version!=version) throw new InvalidDataException("排期已变化，请刷新后重新预览。");
                plan=plan.Change(input.Banner,input.Create,now);
                if (action=="save")
                {
                    using var update=new MySqlCommand("""
                        UPDATE summon_plan SET config_json=@data,version_no=version_no+1 WHERE id=1;
                        INSERT INTO summon_plan_log(version_no,changed_utc,banner_id,config_json)
                            SELECT version_no,UTC_TIMESTAMP(6),@banner,config_json FROM summon_plan WHERE id=1;
                        """,db,tx);
                    update.Parameters.AddWithValue("@data",plan.Serialize());
                    update.Parameters.AddWithValue("@banner",input.Banner.Id);
                    await update.ExecuteNonQueryAsync(ct);
                    version++;
                }
            }
            var response=JsonSerializer.Serialize(plan.View(version,now),JsonOptions);
            await tx.CommitAsync(ct);
            Console.WriteLine(response);
            return 0;
        }
        catch(Exception error) when(error is InvalidDataException or JsonException)
        {
            string message=error is InvalidDataException && error.Message.Any(c=>c>127)
                ? error.Message : "请检查数据格式、英雄技能和概率组是否可用。";
            Console.Error.WriteLine(JsonSerializer.Serialize(new {error=message}));
            return 2;
        }
    }
}

internal sealed partial class SummonCatalog
{
    private sealed record Published(long Version, SummonCatalog Catalog);
    private Published? published;

    // db、tx 为玩家操作的连接和事务，ct 为取消令牌。返回 Task<SummonCatalog>，共享锁保持到交易结束。
    internal async Task<SummonCatalog> Scheduled(MySqlConnection db,MySqlTransaction tx,CancellationToken ct)
    {
        var cached=Volatile.Read(ref published);
        using var command=new MySqlCommand("""
            SELECT version_no,IF(version_no=@known,NULL,config_json) FROM summon_plan WHERE id=1 FOR SHARE
            """,db,tx);
        command.Parameters.AddWithValue("@known",cached?.Version ?? -1L);
        await using var row=await command.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct)) throw new InvalidOperationException("Missing summon_plan.");
        long version=row.GetInt64(0);
        if(version==0) return this;
        if(cached?.Version==version) return cached.Catalog;
        var active=BannerPlan.Load(row.GetString(1)).Catalog;
        Volatile.Write(ref published,new Published(version,active));
        return active;
    }
}
