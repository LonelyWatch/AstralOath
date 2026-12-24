using AstralOath.Server.Summon;
using Xunit;

public sealed class BannerPlanTests
{
    private static readonly DateTimeOffset Now = new(2026,12,25,0,0,0,TimeSpan.Zero);

    // 验证修改与新建不会通过更换期号绕过进行中的保底。无入参，返回 void，断言每个保护条件。
    [Fact]
    public void LivePeriodKeepsIdentity()
    {
        var plan = BannerPlan.Load(null);
        var current = plan.Banners.Single(x => x.Id == "ravi");
        Assert.Throws<InvalidDataException>(() => plan.Change(current with { Heroes = ["c1024"] }, false, Now));
        Assert.Throws<InvalidDataException>(() => plan.Change(current with { StartUtc = Now }, false, Now));
        var end = Now.AddDays(2);
        var closed = plan.Change(current with { EndUtc = end }, false, Now);
        var next = current with { Id="new_pickup", StartUtc = end, EndUtc=end.AddDays(3), Heroes=["c1024"], Artifact="efr02" };
        var result = closed.Change(next, true, Now);
        Assert.DoesNotContain(result.Catalog.Active(end), x => x.Id == "ravi");
        Assert.Equal("c1024",result.Catalog.Active(end).Single(x=>x.Id=="new_pickup").FeaturedHero);
        Assert.Throws<InvalidDataException>(() => result.Change(next, true, Now));
        Assert.Throws<InvalidDataException>(() => result.Change(next with { Heroes=["c2049"] }, false, Now));
    }

    // 验证组合锁定、神秘星级与排期冲突。无入参，返回 void，异常表示运营约束失效。
    [Fact]
    public void RosterAndDates()
    {
        var plan = BannerPlan.Load(null);
        var group=plan.Banners.Single(x=>x.Kind=="group");
        var mystic=plan.Banners.Single(x=>x.Kind=="mystic");
        Assert.Throws<InvalidDataException>(()=>plan.Change(group with { Pairs=group.Pairs[..3] },false,Now));
        Assert.Throws<InvalidDataException>(()=>plan.Change(mystic with { Heroes=["c2049"] },false,Now));
        Assert.Throws<InvalidDataException>(()=>plan.Change(mystic with { Id="other",StartUtc=Now,EndUtc=Now.AddDays(1) },true,Now));
        var edited=plan.Change(mystic with { Title="新标题" },false,Now);
        var saved=BannerPlan.Load(edited.Serialize());
        Assert.Equal("新标题",saved.Banners.Single(x=>x.Kind=="mystic").Title);
        Assert.Equal(SummonStore.PityKey(plan.Catalog.Active(Now).Single(x=>x.SelectByStars)),
            SummonStore.PityKey(saved.Catalog.Active(Now).Single(x=>x.SelectByStars)));
    }
}
