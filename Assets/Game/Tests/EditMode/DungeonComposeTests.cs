#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonComposeTests
    {
        [UnityTest]
        public IEnumerator AcceptedLaunchFailureClearsActiveRouteAndRetainsRetryRequest()
        {
            using var owner = new BindingScope(CancellationToken.None);
            var type = Assembly.Load("AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.StartupNavigation", true);
            var navigation = FormatterServices.GetUninitializedObject(type);
            void Set(string name, object value) => type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(navigation, value);
            object Get(string name) => type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(navigation);
            var artifactArt = ScriptableObject.CreateInstance<ArtifactArtCatalog>();
            owner.Add(() => UnityEngine.Object.DestroyImmediate(artifactArt));
            var assets = new CatalogAssets(artifactArt);
            var pagesType = type.Assembly.GetType("AstralOath.Client.FoundationDemo.HomePagePreparation", true);
            Set("pages", Activator.CreateInstance(pagesType, BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { null, assets, null, owner }, null));
            var feed = new AcceptedFeed(); using var http = new HttpClient(feed);
            Set("assets", assets); Set("exchangeHttp", http); Set("endpoint", new Uri("http://fixture.invalid/")); Set("token", owner.Token);
            int calls = 0;
            Set("socialBearer", new Func<CancellationToken, Task<string>>(_ => ++calls % 2 == 1
                ? Task.FromResult("fixture") : Task.FromException<string>(new IOException("fixture launch credential failure"))));
            var start = type.GetMethod("StartDungeon", BindingFlags.Instance | BindingFlags.NonPublic);
            string requestId = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var work = (Task)start.Invoke(navigation, new object[] { new DungeonStageDto { id = "gold_20" }, new[] { "hero-a", "", "", "" }, owner.Token });
                double until = UnityEditor.EditorApplication.timeSinceStartup + 5;
                while (!work.IsCompleted && UnityEditor.EditorApplication.timeSinceStartup < until) yield return null;
                Assert.That(work.IsFaulted, Is.True, "Fail only after the in-memory server has accepted the start.");
                Assert.That(work.Exception.GetBaseException(), Is.TypeOf<IOException>());
                var retained = (string)Get("dungeonRequestId");
                Assert.That(retained, Is.Not.Null.And.Not.Empty, "A retry must reuse the accepted request instead of charging again.");
                if (requestId == null) requestId = retained;
                Assert.That(retained, Is.EqualTo(requestId));
                Assert.That(Get("dungeonBattleId"), Is.Null, "Failed entry must not redirect a later Arena/replay return into this dungeon.");
                Assert.That(Get("startingDungeon"), Is.False);
            }
            Assert.That(feed.RequestIds, Is.EqualTo(new[] { requestId, requestId }));
        }

        [UnityTest]
        public IEnumerator ActualNavigationDelegatesComposeInspectionArtAndSquadWireShapes()
        {
            using var owner = new BindingScope(CancellationToken.None);
            var art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
            var labels = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Dungeons/Configs/Labels.json");
            Assert.That(art && labels, Is.True, "Use the real dungeon art and label assets.");
            var type = Assembly.Load("AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.StartupNavigation", true);
            var navigation = FormatterServices.GetUninitializedObject(type);
            void Set(string name, object value) => type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(navigation, value);
            var feed = new Feed(); using var http = new HttpClient(feed);
            Set("assets", new Assets(art, labels)); Set("locale", new MissingArenaCopy()); Set("exchangeHttp", http);
            Set("socialBearer", new Func<CancellationToken, Task<string>>(_ => Task.FromResult("fixture")));
            Set("endpoint", new Uri("http://fixture.invalid/")); Set("token", owner.Token);
            var opening = (Task<(DungeonUiServices Services, ILocaleService Copy)>)type.GetMethod("DungeonServices", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(navigation, new object[] { owner });
            yield return Await(opening);
            var services = opening.Result.Services;
            var enemies = services.ReadEnemies(new DungeonStageDto { id = "gold_20" }, owner); yield return Await(enemies);
            Assert.That(enemies.Result.Length, Is.EqualTo(2));
            Assert.That(enemies.Result[0].id, Is.EqualTo("preview.slime"));
            Assert.That(enemies.Result[0].name, Is.EqualTo("史莱姆"), "Must resolve the dungeon's actual copy, not a missing Arena battle key.");
            Assert.That(enemies.Result[0].level, Is.EqualTo(20)); Assert.That(enemies.Result[0].element, Is.EqualTo("Fire"));
            Assert.That(enemies.Result[0].face, Is.Not.Null); Assert.That(enemies.Result[0].face, Is.SameAs(art.MonsterFace("Fire")));
            Assert.That(enemies.Result[1].face, Is.SameAs(art.MonsterFace("Dark")));
            Assert.That(services.RewardIcon("ma_est2e"), Is.Not.Null);
            Assert.That(services.RewardFrame("ma_est2e"), Is.Not.Null); Assert.That(services.RewardFrame("ma_est2e"), Is.SameAs(art.Frame("quality2")));
            Assert.That(services.RewardFrame("ma_elemental_3"), Is.SameAs(art.Frame("quality4")));
            Assert.That(services.RewardFrame("gold"), Is.Null, "Currency has no inferred material quality.");
            var page = services.ReadPage(owner.Token); yield return Await(page);
            Assert.That(page.Result.rank, Is.EqualTo(23)); Assert.That(page.Result.energy, Is.EqualTo(77));
            Assert.That(page.Result.revision, Is.EqualTo(7UL)); Assert.That(page.Result.stages[0].energyCost, Is.EqualTo(8));
            Assert.That(page.Result.stages[0].fixedRewards[0].quantity, Is.EqualTo(48000));
            string[] slots = { "hero-a", "", "hero-c", "hero-d" };
            var saved = services.SaveSquad(2, slots, owner.Token); yield return Await(saved);
            Assert.That(saved.Result.selectedSquad, Is.EqualTo(2)); Assert.That(saved.Result.squads[0].heroInstanceIds, Is.EqualTo(slots));
            Assert.That(feed.Paths, Is.EqualTo(new[] { "GET /api/dungeons/stages/gold_20", "GET /api/dungeons", "PUT /api/dungeons/squads/2" }));
            Assert.That(JObject.Parse(feed.Body)["heroInstanceIds"].ToObject<string[]>(), Is.EqualTo(slots));
            Assert.That(feed.Bearers, Is.All.EqualTo("Bearer fixture"));
        }

        static IEnumerator Await(Task work)
        {
            double until = UnityEditor.EditorApplication.timeSinceStartup + 5;
            while (!work.IsCompleted && UnityEditor.EditorApplication.timeSinceStartup < until) yield return null;
            Assert.That(work.IsCompleted, Is.True, "Only the in-memory HTTP handler is used; no real service."); work.GetAwaiter().GetResult();
        }
        sealed class Assets : IAssetService
        {
            readonly DungeonUiArt art; readonly TextAsset labels;
            internal Assets(DungeonUiArt art, TextAsset labels) { this.art = art; this.labels = labels; }
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object
            { scope.Token.ThrowIfCancellationRequested(); return Task.FromResult((T)(UnityEngine.Object)(address == DungeonUiArt.Address ? art : address == "dungeons/text" ? labels : throw new ArgumentException(address))); }
        }
        sealed class CatalogAssets : IAssetService
        {
            readonly ArtifactArtCatalog art;
            internal CatalogAssets(ArtifactArtCatalog art) => this.art = art;
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object
            { scope.Token.ThrowIfCancellationRequested(); return Task.FromResult((T)(UnityEngine.Object)(address == ArtifactArtCatalog.Address ? art : throw new ArgumentException(address))); }
        }
        sealed class AcceptedFeed : HttpMessageHandler
        {
            internal readonly List<string> RequestIds = new List<string>();
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/api/dungeons/stages/gold_20/start"));
                RequestIds.Add((string)JObject.Parse(await request.Content.ReadAsStringAsync())["requestId"]);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"roomId\":\"accepted-room\",\"opening\":{\"snapshot\":{\"battleId\":\"accepted-battle\"}}}") };
            }
        }
        sealed class MissingArenaCopy : ILocaleService
        {
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => throw new KeyNotFoundException("No Arena copy for " + key);
        }
        sealed class Feed : HttpMessageHandler
        {
            internal readonly List<string> Paths = new List<string>(), Bearers = new List<string>(); internal string Body;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested(); Paths.Add(request.Method + " " + request.RequestUri.PathAndQuery); Bearers.Add(request.Headers.Authorization?.ToString());
                string json;
                if (request.Method == HttpMethod.Put) { Body = await request.Content.ReadAsStringAsync(); json = "{\"selectedSquad\":2,\"squads\":[{\"number\":2,\"name\":\"队伍2\",\"heroInstanceIds\":[\"hero-a\",\"\",\"hero-c\",\"hero-d\"]}]}"; }
                else if (request.RequestUri.AbsolutePath.EndsWith("gold_20", StringComparison.Ordinal)) json = "{\"revision\":7,\"stage\":{\"id\":\"gold_20\"},\"enemies\":[{\"slot\":1,\"definitionId\":\"preview.slime\",\"nameKey\":\"battle.preview.slime\",\"element\":\"Fire\",\"level\":20,\"rank\":\"Normal\",\"skillIds\":[\"preview.slime.s1\"]},{\"slot\":2,\"definitionId\":\"preview.slime\",\"nameKey\":\"battle.preview.slime\",\"element\":\"Dark\",\"level\":21,\"rank\":\"Boss\",\"skillIds\":[\"preview.slime.s1\"]}]}";
                else json = "{\"revision\":7,\"rank\":23,\"energy\":77,\"naturalEnergyCap\":60,\"stages\":[{\"id\":\"gold_20\",\"typeId\":\"gold\",\"difficulty\":3,\"unlockRank\":20,\"energyCost\":8,\"accountExperience\":6500,\"unlocked\":true,\"battleAvailable\":true,\"equipmentAvailable\":true,\"fixedRewards\":[{\"id\":\"gold\",\"quantity\":48000}]}]}";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
            }
        }
    }
}
#endif
