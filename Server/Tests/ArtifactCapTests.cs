using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

public sealed class ArtifactCapTests
{
    private const string Path="/api/inventory/artifacts";

    [MySqlFact]
    public async Task ExtraQuantityAfterTheLastUsefulCharmRejectsWithoutWritesAndDoesNotReserveTheRequest()
    {
        await using var f=await Fixture.Create(-1,0);
        string request=SocialFixture.Id();
        await f.Rejected(request,[Charm(2)]);
        var accepted=await f.Enhance(request,[Charm(1)]);
        Assert.Equal(f.Catalog.ExperienceForLevel(15),f.Target(accepted).GetProperty("experience").GetInt32());
        Assert.Equal(20-1,accepted.GetProperty("materials").GetProperty("lesserCharm").GetInt32());
        Assert.Equal(10000000-f.Catalog.EnhancementCost(f.Catalog.CharmExperience("lesserCharm")),
            accepted.GetProperty("materials").GetProperty("gold").GetInt32());
        Assert.Equal(accepted.GetRawText(),(await f.Enhance(request,[Charm(1)])).GetRawText());
        Assert.Equal(1,await f.Count("game_operation_audit","actor_id"," AND operation='inventory.artifact.enhance'"));
    }

    [MySqlFact]
    public async Task ReachingTheCapThenAddingAForeignArtifactRejectsWithoutConsumingEitherInput()
    {
        await using var f=await Fixture.Create(-1,0);
        await f.Rejected(SocialFixture.Id(),[Charm(1),new {kind="artifact",instanceId=f.Foreign,quantity=1}]);
    }

    [MySqlFact]
    public async Task OrdinaryXpAtFullCapMustFollowTheBottleRatherThanPrecedeIt()
    {
        await using var f=await Fixture.Create(15,0);
        string request=SocialFixture.Id();
        await f.Rejected(request,[Charm(1),Bottle()]);
        var accepted=await f.Enhance(request,[Bottle(),Charm(1)]);
        Assert.Equal(1,f.Target(accepted).GetProperty("limitBreaks").GetInt32());
        Assert.Equal(f.Catalog.ExperienceForLevel(15)+f.Catalog.CharmExperience("lesserCharm"),
            f.Target(accepted).GetProperty("experience").GetInt32());
        Assert.Equal(2,accepted.GetProperty("materials").GetProperty("bottle").GetInt32());
    }

    [MySqlFact]
    public async Task BottleCreatesRoomButDoesNotPermitExcessGroupedXpAfterThatNewCap()
    {
        await using var f=await Fixture.Create(15,0);
        await f.Rejected(SocialFixture.Id(),[Bottle(),Charm(10)]);
        var accepted=await f.Enhance(SocialFixture.Id(),[Bottle(),Charm(9)]);
        Assert.Equal(f.Catalog.ExperienceForLevel(18),f.Target(accepted).GetProperty("experience").GetInt32());
        Assert.Equal(11,accepted.GetProperty("materials").GetProperty("lesserCharm").GetInt32());
        Assert.Equal(1,f.Target(accepted).GetProperty("limitBreaks").GetInt32());
    }

    [MySqlFact]
    public async Task SameTemplateAtFullExperienceRaisesTheLimitBeforeItsXpAndAllowsTheNextUsefulCharm()
    {
        await using var f=await Fixture.Create(15,0);
        var accepted=await f.Enhance(SocialFixture.Id(),
            [new {kind="artifact",instanceId=f.Copy,quantity=1},Charm(1)]);
        Assert.Equal(1,f.Target(accepted).GetProperty("limitBreaks").GetInt32());
        Assert.Equal(f.Catalog.ExperienceForLevel(15)+f.Catalog.MaterialExperience(5,0)+f.Catalog.CharmExperience("lesserCharm"),
            f.Target(accepted).GetProperty("experience").GetInt32());
        Assert.DoesNotContain(accepted.GetProperty("artifacts").EnumerateArray(),a=>a.GetProperty("instanceId").GetString()==f.Copy);
    }

    [MySqlFact]
    public async Task FullyBrokenLevelThirtyCannotConsumeAnyMorePureXp()
    {
        await using var f=await Fixture.Create(30,5);
        await f.Rejected(SocialFixture.Id(),[Charm(1)]);
    }

    private static object Charm(int quantity)=>new {kind="lesserCharm",quantity};
    private static object Bottle()=>new {kind="bottle",quantity=1};

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly SocialFixture social;
        private readonly HttpClient client;
        private readonly string owner,target;
        public readonly string Copy,Foreign;
        public readonly ArtifactCatalog Catalog=ArtifactCatalogReader.Load();
        private Fixture(SocialFixture social,HttpClient client,string owner,string target,string copy,string foreign)
        {this.social=social;this.client=client;this.owner=owner;this.target=target;Copy=copy;Foreign=foreign;}
        public static async Task<Fixture> Create(int level,int breaks)
        {
            var social=await SocialFixture.Create();
            var (client,owner)=await social.Guest();
            await SocialFixture.Get(client,Path);
            var catalog=ArtifactCatalogReader.Load();
            string template=catalog.Templates.First(t=>t.CanUseBottle).Id;
            string foreign=catalog.Templates.First(t=>t.Stars==3).Id;
            string target=SocialFixture.Id(),copy=SocialFixture.Id(),other=SocialFixture.Id();
            await using var db=new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
            await db.OpenAsync();
            foreach(var (id,type,experience,limit) in new[] {
                (target,template,level<0?catalog.ExperienceForLevel(15)-1:catalog.ExperienceForLevel(level),breaks),
                (copy,template,0,0),(other,foreign,0,0)})
            {
                using var seed=new MySqlCommand("""
                    INSERT INTO inventory_artifact(instance_id,player_id,realm_id,template_id,experience,limit_breaks,source)
                    VALUES(@id,@owner,'undying-memory',@template,@experience,@breaks,'test')
                    """,db);
                seed.Parameters.AddWithValue("@id",id);seed.Parameters.AddWithValue("@owner",owner);
                seed.Parameters.AddWithValue("@template",type);seed.Parameters.AddWithValue("@experience",experience);
                seed.Parameters.AddWithValue("@breaks",limit);await seed.ExecuteNonQueryAsync();
            }
            foreach(var (kind,balance) in new[]{("gold",10000000),("lesserCharm",20),("bottle",3)})
            {
                using var seed=new MySqlCommand("""
                    INSERT INTO inventory_artifact_material(player_id,realm_id,material_id,balance)
                    VALUES(@owner,'undying-memory',@kind,@balance) AS seeded
                    ON DUPLICATE KEY UPDATE balance=seeded.balance
                    """,db);
                seed.Parameters.AddWithValue("@owner",owner);seed.Parameters.AddWithValue("@kind",kind);
                seed.Parameters.AddWithValue("@balance",balance);await seed.ExecuteNonQueryAsync();
            }
            return new Fixture(social,client,owner,target,copy,other);
        }
        public JsonElement Target(JsonElement value)=>Assert.Single(value.GetProperty("artifacts").EnumerateArray(),a=>a.GetProperty("instanceId").GetString()==target);
        public Task<long> Count(string table,string column,string suffix="")=>social.Count("SELECT COUNT(*) FROM "+table+" WHERE "+column+"=@p"+suffix,owner);
        public async Task<JsonElement> Enhance(string request,object[] materials)=>await SocialFixture.Post(client,Path+"/"+target+"/enhance",new {requestId=request,materials});
        public async Task Rejected(string request,object[] materials)
        {
            var before=await SocialFixture.Get(client,Path);
            long operations=await Count("inventory_artifact_operation","player_id");
            long ledger=await Count("inventory_artifact_material_entry","player_id");
            long audit=await Count("game_operation_audit","actor_id");
            using var response=await client.PostAsJsonAsync(Path+"/"+target+"/enhance",new {requestId=request,materials});
            Assert.Equal(HttpStatusCode.Conflict,response.StatusCode);
            var body=await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("artifact_enhancement_cap",body.GetProperty("code").GetString());
            Assert.Equal(before.GetRawText(),(await SocialFixture.Get(client,Path)).GetRawText());
            Assert.Equal(operations,await Count("inventory_artifact_operation","player_id"));
            Assert.Equal(ledger,await Count("inventory_artifact_material_entry","player_id"));
            Assert.Equal(audit,await Count("game_operation_audit","actor_id"));
        }
        public async ValueTask DisposeAsync(){client.Dispose();await social.DisposeAsync();}
    }
}
