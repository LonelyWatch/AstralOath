using System.Reflection;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class FrenzyWireTests
{
    static MethodInfo Required(string name,Type last,Type? owner=null)
    {
        var methods=(owner??typeof(BattlePresentationWire)).GetMethods().Where(method=>method.Name==name);
        return (name=="Snapshot" ? methods.SingleOrDefault(method=>method.GetParameters().Any(parameter=>parameter.Name=="frenzy"&&parameter.ParameterType==last)) :
            methods.FirstOrDefault(method=>method.GetParameters().LastOrDefault()?.ParameterType==last))??throw new Xunit.Sdk.XunitException("Missing frenzy hydration: "+name);
    }
    static object? InvokeSnapshot(MethodInfo method,params object?[] supplied)
    {
        var parameters=method.GetParameters();
        if(supplied.Length>parameters.Length)throw new Xunit.Sdk.XunitException("Too many snapshot hydration arguments.");
        var arguments=new object?[parameters.Length];Array.Copy(supplied,arguments,supplied.Length);
        for(int i=supplied.Length;i<parameters.Length;i++)
        {
            if(!parameters[i].HasDefaultValue)throw new Xunit.Sdk.XunitException("Missing non-optional snapshot parameter: "+parameters[i].Name);
            arguments[i]=parameters[i].DefaultValue;
        }
        return method.Invoke(null,arguments);
    }
    /// <summary>无参数，返回 void。验证狂热阶段和受修正生命上限在组装战斗快照后保持一致。</summary>
    [Fact] public void WirePreservesFrenzyStateAndMaximumHealth()
    {
        var stage=new BattleFrenzyStage(3,26,1000,1000,500,1000,1000);var next=new BattleFrenzyStage(4,34,3000,3000,1000,2000,2000);
        var state=(BattleFrenzySnapshot)Required("Frenzy",typeof(BattleFrenzyStage)).Invoke(null,new object?[]{"test.profile",27,stage,next})!;
        var unit = BattlePresentationWire.Unit("ally", new BattleCatalogData.HeroRow { id = "c1001", nameKey = "hero" },
            1, BattleElement.Fire, new BattleSlot(BattleSide.Ally, 1), new BattleUnitForm("base", "c1001", new[] { "skill" }),
            new BattleStats(100, 1000, 100, 100, 0, 15000, 0, 0), 950, 0, new Dictionary<string, int>(),
            Array.Empty<BattleStatusSnapshot>(), 0, 0, 0, false, false, frenzy: stage);
        Assert.Equal(950,unit.MaximumHealth);
        var snapshot=(BattleSnapshot)InvokeSnapshot(Required("Snapshot",typeof(BattleFrenzySnapshot)),"battle",BattlePreviewFactory.RulesVersion,0UL,0UL,28,"ally",BattleOutcome.InProgress,0,0,new[]{unit},state)!;
        Assert.Same(state,snapshot.Frenzy);Assert.Equal(7,state.TurnsUntilNextStage);Assert.Equal(3,state.Stage.Stage);Assert.Equal(4,state.NextStage.Stage);
    }
    [Theory]
    [InlineData(-1,3,26,4,34)]
    [InlineData(25,3,26,4,34)]
    [InlineData(34,3,26,4,34)]
    [InlineData(27,3,26,5,40)]
    public void MalformedStageRelationshipsAreRejected(int completed,int stage,int threshold,int next,int nextThreshold)
    {
        var method=Required("Frenzy",typeof(BattleFrenzyStage));var current=new BattleFrenzyStage(stage,threshold,0,0,0,0,0);var upcoming=new BattleFrenzyStage(next,nextThreshold,0,0,0,0,0);
        var error=Assert.Throws<TargetInvocationException>(()=>method.Invoke(null,new object?[]{"test",completed,current,upcoming}));Assert.IsAssignableFrom<ArgumentException>(error.InnerException);
    }
    [Fact] public void InactiveWireStageMustHaveNoModifiers()
    {
        var method=Required("FrenzyStage",typeof(int));var stage=(BattleFrenzyStage)method.Invoke(null,new object[]{0,0,0,0,0,0,0})!;Assert.Equal(0,stage.Stage);
        var error=Assert.Throws<TargetInvocationException>(()=>method.Invoke(null,new object[]{0,0,1,0,0,0,0}));Assert.IsAssignableFrom<ArgumentException>(error.InnerException);
    }
    [Fact] public void SnapshotHydrationSupportsAnAppendedOptionalMode()
    {
        var method=Required("Snapshot",typeof(BattleFrenzySnapshot),typeof(FutureOptionalWire));
        Assert.Equal("declared-default",InvokeSnapshot(method,"battle",null));
    }
    [Fact] public void SnapshotHydrationRejectsUnknownRequiredTailParameters()
    {
        var error=Assert.Throws<Xunit.Sdk.XunitException>(()=>InvokeSnapshot(Required("Snapshot",typeof(BattleFrenzySnapshot),typeof(FutureRequiredWire)),"battle",null));
        Assert.Contains("non-optional",error.Message);
    }
    static class FutureOptionalWire
    {
        public static string Snapshot(string battleId,BattleFrenzySnapshot? frenzy=null,string mode="declared-default")=>mode;
    }
    static class FutureRequiredWire
    {
        public static string Snapshot(string battleId,BattleFrenzySnapshot? frenzy,string mode)=>mode;
    }
}
