using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch04ModeTests
{
    [Fact]
    public void ExistingPreviewAndOwnedFactoryCallsContinueToDefaultToPve()
    {
        var data=BattleBatch02Tests.Catalog();var owned=new[]{new BattleOwnedHero("c1001",60,6,3)};
        Assert.Equal(BattleMode.Pve,BattlePreviewFactory.Create("b04-preview",17,data).Snapshot.Mode);
        Assert.Equal(BattleMode.Pve,BattlePreviewFactory.CreateOwned("b04-owned",17,data,owned).Snapshot.Mode);
        Assert.Equal(BattleMode.Pve,BattlePreviewFactory.CreateOwnedDuel("b04-duel",17,data,owned,owned).Snapshot.Mode);
    }

    [Theory]
    [InlineData("Create", "Pvp")][InlineData("CreateOwned", "Pvp")]
    [InlineData("CreateOwnedDuel", "Pvp")][InlineData("CreateOwnedDuel", "Pve")]
    public void EveryFactoryRouteCanForwardAnExplicitModeWithoutInferringItFromDuel(string name,string mode)
    {
        var method=typeof(BattlePreviewFactory).GetMethods().Single(m=>m.Name==name &&
            (name!="Create" || m.GetParameters().Any(p=>p.Name=="enemyHeroIds")));
        Assert.Contains(method.GetParameters(),p=>p.Name=="mode" && p.ParameterType==typeof(BattleMode) && p.HasDefaultValue);
        var owned=new[]{new BattleOwnedHero("c1001",60,6,3)};
        var fields=new Dictionary<string,object?>{{"battleId","b04-mode-"+name+mode},{"seed",17UL},{"data",BattleBatch02Tests.Catalog()},
            {"allyHeroIds",BattlePreviewFactory.DefaultHeroIds},{"enemyHeroIds",BattlePreviewFactory.DefaultHeroIds},{"duel",true},
            {"allyHeroes",owned},{"allies",owned},{"defenders",owned},{"mode",Enum.Parse<BattleMode>(mode)}};
        var args=method.GetParameters().Select(p=>fields.TryGetValue(p.Name!,out var value)?value:p.DefaultValue).ToArray();
        var match=Assert.IsType<BattleMatch>(method.Invoke(null,args));
        Assert.Equal(mode,match.Snapshot.Mode.ToString());
    }
}