#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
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
        // 无参数，返回 void。扫荡与常规奖励长按使用同一物品说明、原图及品质框，奖励数量来自收据。
        [Test]
        public void ArtifactStoneSweepHasTheSameCatalogDetailsAsOrdinaryRewards()
        {
            const string root="Assets/Game/Modules/Dungeons/";
            var art=AssetDatabase.LoadAssetAtPath<DungeonUiArt>(root+"Res/DungeonArt.asset");
            var labels=AssetDatabase.LoadAssetAtPath<TextAsset>(root+"Configs/Labels.json");
            var type=Assembly.Load("AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.StartupNavigation",true);
            var copy=(ILocaleService)Activator.CreateInstance(type.GetNestedType("DungeonCopy",BindingFlags.NonPublic),new MissingArenaCopy(),labels);
            var make=type.GetMethod("DungeonMaterialNotice",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.NotNull(make);
            foreach (var key in new[]{"lesserCharm","greaterCharm","epicCharm","gold","reforge_crystal"})
            {
                var grant=new DungeonItemDto{id=key,quantity=key=="gold"?96000:23};
                var item=(RewardNoticeBinder.Item)make.Invoke(null,new object[]{grant,art,copy});
                Assert.That(item.ItemId,Is.EqualTo(key));
                Assert.That(item.Name,Is.EqualTo(copy.Resolve("dungeon.item."+key)));
                Assert.That(item.Icon,Is.EqualTo(art.Material(key)));
                Assert.That(item.Frame,Is.EqualTo(art.FrameForItem(key)));
                Assert.That(item.Quantity,Is.EqualTo(key=="gold"?"96,000":"23"));
                if (key=="gold") continue;
                Assert.That(item.Kind,Is.EqualTo(RewardItemText.Kind(key)));
                Assert.That(item.Description,Is.EqualTo(RewardItemText.Description(key)));
                if (key == "reforge_crystal")
                {
                    Assert.That(item.Name, Is.EqualTo("星辉熔晶"));
                    Assert.That(item.Frame, Is.Not.Null.And.SameAs(art.Frame("quality5")));
                    Assert.That(item.Icon, Is.Not.Null);
                    StringAssert.Contains("重铸", item.Description);
                }
                else StringAssert.Contains("神器",item.Description);
            }
        }

        // 无参数，返回 IEnumerator。核对副本长按读取神器库存，刷新后使用新持有量，不误取同名装备材料。
        [UnityTest]
        public IEnumerator ArtifactStoneHoldUsesTheCurrentArtifactInventory()
        {
            var type=Assembly.Load("AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.StartupNavigation",true);
            var read=type.GetMethod("ReadDungeonCharmAsync",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.NotNull(read);
            var snapshot=new ArtifactInventorySnapshot {materials=new ArtifactInventoryMaterials {lesserCharm=12,greaterCharm=7,epicCharm=3}};
            int calls=0;
            Func<CancellationToken,Task<ArtifactInventorySnapshot>> fetch = ct =>
            {
                ct.ThrowIfCancellationRequested();
                calls++;
                return Task.FromResult(snapshot);
            };
            using var lifetime=new CancellationTokenSource();
            foreach (var pair in new[] { ("ma_est6j",(long?)null),("lesserCharm",12L),("greaterCharm",7L),("epicCharm",3L),("epicCharm",8L) })
            {
                if(calls==3)snapshot.materials.epicCharm=8;
                var pending=(Task<long?>)read.Invoke(null,new object[]{pair.Item1,fetch,lifetime.Token});
                while(!pending.IsCompleted)yield return null;
                Assert.That(pending.GetAwaiter().GetResult(),Is.EqualTo(pair.Item2),pair.Item1);
            }
            Assert.That(calls,Is.EqualTo(4));
            lifetime.Cancel();
            var canceled=(Task<long?>)read.Invoke(null,new object[]{"lesserCharm",fetch,lifetime.Token});
            while(!canceled.IsCompleted)yield return null;
            Assert.That(canceled.IsCanceled,Is.True);
            Assert.That(calls,Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator NoContentAbandonAllowsExitAndOnlyConfirmedAbandonAllowsPaidRestart()
        {
            using var owner=new BindingScope(CancellationToken.None);
            var type=Assembly.Load("AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.StartupNavigation",true);
            var navigation=FormatterServices.GetUninitializedObject(type);
            void Set(string name,object value)=>type.GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(navigation,value);
            var feed=new AcceptedAbandon();
            using var http=new HttpClient(feed);Set("exchangeHttp",http);Set("endpoint",new Uri("http://fixture.invalid/"));Set("token",owner.Token);
            Set("socialBearer",new Func<CancellationToken,Task<string>>(_=>Task.FromResult("fixture")));
            var abandon=type.GetMethod("AbandonDungeonForExit",BindingFlags.Instance|BindingFlags.NonPublic);
            Assert.That(abandon,Is.Not.Null,"The live endpoint returns 204 with no receipt. A restart requires a separate result check.");
            int exits=0;
            async Task<bool> Request(bool restart)
            {
                using var confirmation=CancellationTokenSource.CreateLinkedTokenSource(owner.Token);
                int reads=feed.Results;
                Task Exit()
                {
                    Assert.That(feed.Abandons,Is.EqualTo(++exits));
                    Assert.That(feed.Results,Is.EqualTo(reads),"Do not keep the closed scene alive for a second network call.");
                    confirmation.Cancel(); // The old scene destroys its buttons during unloading.
                    return Task.CompletedTask;
                }
                return await (Task<bool>)abandon.Invoke(navigation,new object[]{"retry-battle",restart,confirmation.Token,(Func<Task>)Exit});
            }
            var leave=Request(false);yield return Await(leave);
            Assert.That(leave.Result,Is.False);Assert.That(feed.Results,Is.Zero,"Leaving must not wait for a second request.");
            var retry=Request(true);yield return Await(retry);
            Assert.That(retry.Result,Is.True);
            feed.Receipt="{\"id\":\"retry-battle\",\"finished\":true,\"abandoned\":false,\"outcome\":1}";
            var settled=Request(true);yield return Await(settled);
            Assert.That(settled.Result,Is.False,"Winning the race with abandon cannot silently pay for another attempt.");
            feed.Receipt=null;
            var offline=Request(true);yield return Await(offline);
            Assert.That(offline.Result,Is.False,"A missing follow-up result must still let the player exit the closed room.");
            Assert.That(feed.Results,Is.EqualTo(3));Assert.That(feed.Abandons,Is.EqualTo(4));Assert.That(exits,Is.EqualTo(4));
            // Unloading reveals the old setup page before the new paid attempt is ready.
            Set("endingDungeon",true);
            var start=type.GetMethod("StartDungeon",BindingFlags.Instance|BindingFlags.NonPublic);
            var duplicate=(Task)start.Invoke(navigation,new object[]{new DungeonStageDto{id="gold_1"},new[]{"hero-a","","",""},owner.Token});
            yield return Await(duplicate);
            Assert.That(feed.Abandons,Is.EqualTo(4),"A second start from setup must be blocked while the previous battle is exiting.");
            Assert.That(type.GetField("dungeonRequestId",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(navigation),Is.Null);
        }

        sealed class AcceptedAbandon:HttpMessageHandler
        {
            public int Abandons,Results;
            public string Receipt="{\"id\":\"retry-battle\",\"finished\":true,\"abandoned\":true}";
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                const string path="/api/dungeons/battles/retry-battle/";
                if(request.Method==HttpMethod.Post)
                {
                    Assert.That(request.RequestUri.AbsolutePath,Is.EqualTo(path+"abandon"));Abandons++;
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent){Content=new ByteArrayContent(Array.Empty<byte>())});
                }
                Assert.That(request.Method,Is.EqualTo(HttpMethod.Get));
                Assert.That(request.RequestUri.AbsolutePath,Is.EqualTo(path+"result"));Results++;
                return Task.FromResult(new HttpResponseMessage(Receipt==null?HttpStatusCode.ServiceUnavailable:HttpStatusCode.OK)
                    {Content=new StringContent(Receipt??"{}")});
            }
        }

        [UnityTest]
        public IEnumerator FailedDungeonAbandonKeepsTheSceneRouteAndDoesNotBeginARestart()
        {
            using var owner=new BindingScope(CancellationToken.None);
            var type=Assembly.Load("AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.StartupNavigation",true);
            var navigation=FormatterServices.GetUninitializedObject(type);
            void Set(string name,object value)=>type.GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(navigation,value);
            object Get(string name)=>type.GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(navigation);
            using var http=new HttpClient(new RejectedAbandon());Set("exchangeHttp",http);Set("endpoint",new Uri("http://fixture.invalid/"));Set("token",owner.Token);
            Set("socialBearer",new Func<CancellationToken,Task<string>>(_=>Task.FromResult("fixture")));
            Set("dungeonBattleId","retry-battle");Set("dungeonStage",new DungeonStageDto{id="gold_1"});Set("dungeonHeroes",new[]{"hero-a","","",""});
            var end=type.GetMethod("EndDungeonForNavigation",BindingFlags.Instance|BindingFlags.NonPublic);
            Assert.That(end,Is.Not.Null,"The pause actions must wait for authoritative abandon before clearing the route or starting a new paid battle.");
            var work=(Task)end.Invoke(navigation,new object[]{true,owner.Token});
            while(!work.IsCompleted)yield return null;
            Assert.That(work.IsFaulted,Is.True);Assert.That(work.Exception.GetBaseException(),Is.TypeOf<IOException>());
            Assert.That(Get("dungeonBattleId"),Is.EqualTo("retry-battle"));
            Assert.That(Get("dungeonRequestId"),Is.Null,"A rejected abandon cannot enqueue another charge.");
        }

        sealed class RejectedAbandon:HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                Assert.That(request.RequestUri.AbsolutePath,Is.EqualTo("/api/dungeons/battles/retry-battle/abandon"));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable){Content=new StringContent("{\"code\":\"controlled_unavailable\"}")});
            }
        }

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
        public IEnumerator DungeonDirectoryPreservesAvailableHeaderShortcutsAndDimsDisabledActions()
        {
            using var owner = new BindingScope(default);
            var assets = ActualAssets();
            using var http = new HttpClient(new Feed(InspectionRows(assets.Index)));
            var opening = Compose(owner, assets, http);
            yield return Await(opening);
            var root = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Dungeons/Res/Prefab/DungeonMenu.prefab"));
            try
            {
                root.SetActive(true);
                var header = root.GetComponent<BindingMap>().Require<BindingMap>("header");
                opening.Result.Services.BindHeader(header, owner);
                foreach (var key in AccountHeader.ActionKeys)
                {
                    var group = header.Require<CanvasGroup>(key + "Group");
                    Assert.That(group.alpha, Is.EqualTo(1f), key);
                    Assert.That(group.interactable && group.blocksRaycasts, Is.True, key);
                }
                AccountHeader.ShowPage(header, AccountHeaderPage.Hero, actionsAvailable:false);
                foreach (var key in AccountHeader.ActionKeys)
                {
                    var group = header.Require<CanvasGroup>(key + "Group");
                    Assert.That(group.alpha, Is.EqualTo(.10f).Within(.01f), key);
                    Assert.That(group.interactable || group.blocksRaycasts, Is.False, key);
                }
                Assert.That(header.Require<GameObject>("energyToken").activeSelf, Is.True);
                Assert.That(header.Require<GameButton>("help").gameObject.activeSelf, Is.True);
                AccountHeader.ShowPage(header, AccountHeaderPage.Hero);
                Assert.That(header.Require<CanvasGroup>("moreGroup").alpha, Is.EqualTo(1f));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        // 无参数。返回 IEnumerator，验证真实副本导航、资源检查及编队请求后结束。
        [UnityTest]
        public IEnumerator ActualNavigationDelegatesComposeInspectionArtAndSquadWireShapes()
        {
            using var owner=new BindingScope(CancellationToken.None);
            var assets=ActualAssets();var index=assets.Index;var guard=index.Find("skeleton_d_n_mon1");var boss=index.Find("spirit_d_b_mon1");
            var feed=new Feed(InspectionRows(index));using var http=new HttpClient(feed);
            var opening=Compose(owner,assets,http);yield return Await(opening);
            var services=opening.Result.Services;
            var enemies=services.ReadEnemies(new DungeonStageDto{id="gold_20"},owner);yield return Await(enemies);
            Assert.That(enemies.Result.Length,Is.EqualTo(2),"Exact duplicate entries across waves share one enemy-catalog row.");
            AssertEnemy(enemies.Result[0],guard,index,20,"Normal");AssertEnemy(enemies.Result[1],boss,index,10,"Boss");
            Assert.That(enemies.Result[0].name,Is.EqualTo("阴影骸骨士兵"));
            Assert.That(enemies.Result[1].name,Is.EqualTo("暗之雷切尔"));
            Assert.That(assets.Requested,Does.Contain("monster/ui").And.Contain(HomeHeroArt.Address).And.Not.Contain(MonsterArtIndex.Address),
                "Actual HomePagePreparation must provide the real role/element glyph catalog.");
            Assert.That(services.RewardIcon("ma_est2e"),Is.Not.Null);
            Assert.That(services.RewardFrame("ma_est2e"),Is.SameAs(assets.Art.Frame("quality2")));
            Assert.That(services.RewardFrame("ma_elemental_3"),Is.SameAs(assets.Art.Frame("quality4")));
            Assert.That(services.RewardFrame("gold"),Is.Null);
            var page=services.ReadPage(owner.Token);yield return Await(page);
            Assert.That(page.Result.rank,Is.EqualTo(23));Assert.That(page.Result.energy,Is.EqualTo(77));
            Assert.That(page.Result.revision,Is.EqualTo(7UL));Assert.That(page.Result.stages[0].energyCost,Is.EqualTo(8));
            Assert.That(page.Result.stages[0].fixedRewards[0].quantity,Is.EqualTo(24000));
            var read=services.ReadSquads(owner.Token);yield return Await(read);
            Assert.That(read.Result.squads.Length,Is.EqualTo(5));Assert.That(read.Result.maximumSquads,Is.EqualTo(9),"The wire value must not be a hardcoded 20.");
            string[] slots={new string('a',32),"",new string('c',32),new string('d',32)};
            var row=new DungeonSquadDto{number=2,name="副本改名队",heroInstanceIds=slots};
            var saved=services.SaveSquad(row,owner.Token);yield return Await(saved);
            Assert.That(saved.Result.selectedSquad,Is.EqualTo(1),"Saving does not silently select a different squad.");
            var savedRow=saved.Result.squads.Single(s=>s.number==2);
            Assert.That(savedRow.name,Is.EqualTo(row.name));Assert.That(savedRow.heroInstanceIds,Is.EqualTo(slots));
            var selected=services.SelectSquad(2,owner.Token);yield return Await(selected);
            Assert.That(selected.Result.selectedSquad,Is.EqualTo(2));
            var added=services.AddSquad(owner.Token);yield return Await(added);
            Assert.That(added.Result.selectedSquad,Is.EqualTo(6));Assert.That(added.Result.squads.Length,Is.EqualTo(6));
            Assert.That(added.Result.maximumSquads,Is.EqualTo(9));Assert.That(feed.AddNumbers,Is.EqualTo(new[]{6}));
            Assert.That(feed.Paths,Is.EqualTo(new[]{"GET /api/dungeons/stages/gold_20","GET /api/dungeons","GET /api/dungeons/squads",
                "PUT /api/dungeons/squads/2","PUT /api/dungeons/squads/selected/2","POST /api/dungeons/squads"}));
            var body=JObject.Parse(feed.SaveBody);
            Assert.That((int)body["number"],Is.EqualTo(2));Assert.That((string)body["name"],Is.EqualTo(row.name));
            Assert.That(body["heroInstanceIds"].ToObject<string[]>(),Is.EqualTo(slots));Assert.That(feed.Bearers,Is.All.EqualTo("Bearer fixture"));
        }

        [UnityTest]
        public IEnumerator EnemyCatalogDeduplicatesExactRowsButKeepsFormRankLevelAndSkillDifferences()
        {
            using var owner=new BindingScope(CancellationToken.None);
            var assets=ActualAssets();var rows=InspectionRows(assets.Index);var original=(JObject)rows[0];
            // These DTO boundary markers perturb a real imported entry; they do not claim new source forms or mechanics.
            var form=(JObject)original.DeepClone();form["formId"]="fixture-form-two";rows.Add(form);
            var rank=(JObject)original.DeepClone();rank["rank"]="Elite";rows.Add(rank);
            var level=(JObject)original.DeepClone();level["level"]=21;rows.Add(level);
            var skills=(JObject)original.DeepClone();skills["skillIds"]=new JArray(original["skillIds"].Values<string>().Reverse());rows.Add(skills);
            var feed=new Feed(rows);using var http=new HttpClient(feed);
            var opening=Compose(owner,assets,http);yield return Await(opening);
            var read=opening.Result.Services.ReadEnemies(new DungeonStageDto{id="gold_20"},owner);yield return Await(read);
            Assert.That(read.Result.Length,Is.EqualTo(6));
            var guards=read.Result.Where(e=>e.id=="skeleton_d_n_mon1").ToArray();Assert.That(guards.Length,Is.EqualTo(5));
            Assert.That(guards.Count(e=>e.formId==(string)original["formId"] && e.rank=="Normal" && e.level==20 && e.skillIds.SequenceEqual(original["skillIds"].Values<string>())),Is.EqualTo(1));
            Assert.That(guards.Any(e=>e.formId=="fixture-form-two"),Is.True);Assert.That(guards.Any(e=>e.rank=="Elite"),Is.True);
            Assert.That(guards.Any(e=>e.level==21),Is.True);Assert.That(guards.All(e=>e.face==assets.Index.Find(e.id).face),Is.True);
        }

        [UnityTest]
        public IEnumerator LostAddResponseKeepsItsNumberAcrossAnAuthoritativeReadUntilSuccessfulRetry()
        {
            using var owner=new BindingScope(CancellationToken.None);
            var feed=new Feed(new JArray()){LoseNextAddResponse=true};using var http=new HttpClient(feed);
            var opening=Compose(owner,ActualAssets(),http);yield return Await(opening);var services=opening.Result.Services;
            var initial=services.ReadSquads(owner.Token);yield return Await(initial);
            Assert.That(initial.Result.maximumSquads,Is.EqualTo(9));
            var lost=services.AddSquad(owner.Token);yield return Completed(lost);
            Assert.That(lost.IsFaulted,Is.True,"The mock server accepted squad 6, but its response was lost.");
            Assert.That(feed.Count,Is.EqualTo(6));
            var reconcile=services.ReadSquads(owner.Token);yield return Await(reconcile);
            Assert.That(reconcile.Result.squads.Length,Is.EqualTo(6));
            var retry=services.AddSquad(owner.Token);yield return Await(retry);
            Assert.That(feed.AddNumbers,Is.EqualTo(new[]{6,6}),"A reconciliation read cannot turn a pending retry into a second new squad.");
            Assert.That(retry.Result.squads.Length,Is.EqualTo(6));Assert.That(retry.Result.maximumSquads,Is.EqualTo(9));
            var next=services.AddSquad(owner.Token);yield return Await(next);
            Assert.That(feed.AddNumbers,Is.EqualTo(new[]{6,6,7}));Assert.That(next.Result.squads.Length,Is.EqualTo(7));
        }

        static void AssertEnemy(DungeonEnemyDto enemy,MonsterArt art,MonsterArtIndex index,int level,string rank)
        {
            string Text(string key)=>JObject.Parse(index.texts.text)["messages"].Single(m=>(string)m["key"]==key).Value<string>("zhCn");
            Assert.That(enemy.id,Is.EqualTo(art.id));Assert.That(enemy.name,Is.EqualTo(Text(art.nameKey)));
            Assert.That(enemy.face,Is.SameAs(art.face));Assert.That(enemy.level,Is.EqualTo(level));Assert.That(enemy.rank,Is.EqualTo(rank));
            Assert.That(enemy.isBoss,Is.EqualTo(rank=="Boss"));Assert.That(enemy.roleIcon,Is.Not.Null);Assert.That(enemy.elementIcon,Is.Not.Null);
            foreach(var skill in art.skills){Assert.That(enemy.strategy,Does.Contain(Text(skill.nameKey)));Assert.That(enemy.strategy,Does.Contain(Text(skill.descriptionKey)));}
        }
        static JArray InspectionRows(MonsterArtIndex index)
        {
            JObject Row(string id,int level,string rank,int wave)
            {
                var source=JObject.Parse(index.catalog.text)["definitions"].Single(d=>(string)d["id"]==id);
                string element=(string)source["element"];element=char.ToUpperInvariant(element[0])+element.Substring(1).ToLowerInvariant();
                return new JObject{["definitionId"]=id,["nameKey"]=(string)source["nameKey"],["formId"]=(string)source["formId"],
                    ["presentationId"]=(string)source["presentationId"],["element"]=element,["level"]=level,["rank"]=rank,["waveIndex"]=wave,["skillIds"]=source["skillIds"].DeepClone()};
            }
            var guard=Row("skeleton_d_n_mon1",20,"Normal",1);var duplicate=(JObject)guard.DeepClone();duplicate["waveIndex"]=2;
            return new JArray(guard,duplicate,Row("spirit_d_b_mon1",10,"Boss",2));
        }
        static Assets ActualAssets()
        {
            var art=AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
            var labels=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Dungeons/Configs/Labels.json");
            var index=AssetDatabase.LoadAssetAtPath<MonsterArtIndex>("Assets/Game/Modules/CharacterPresentation/Res/Monsters/Prepared/MonsterArtIndex.asset");
            var glyphs=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            Assert.That(art && labels && glyphs,Is.True,"Use the real dungeon author output and Home glyph catalog.");
            Assert.That(index,Is.Not.Null,"Fixture prerequisite: generate MonsterArtIndex through MonsterAssets.Build before running; do not fabricate NPC presentation assets.");
            Assert.That(index.catalog && index.texts,Is.True);Assert.That(index.Find("skeleton_d_n_mon1").face,Is.Not.Null);
            return new Assets(art,labels,index,glyphs);
        }
        static Task<(DungeonUiServices Services,ILocaleService Copy)> Compose(BindingScope owner,Assets assets,HttpClient http)
        {
            var type=Assembly.Load("AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.StartupNavigation",true);
            var navigation=FormatterServices.GetUninitializedObject(type);
            void Set(string name,object value)=>type.GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(navigation,value);
            var pagesType=type.Assembly.GetType("AstralOath.Client.FoundationDemo.HomePagePreparation",true);
            Set("pages",Activator.CreateInstance(pagesType,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{null,assets,null,owner},null));
            Set("assets",assets);Set("locale",new MissingArenaCopy());Set("exchangeHttp",http);
            Set("socialBearer",new Func<CancellationToken,Task<string>>(_=>Task.FromResult("fixture")));
            Set("endpoint",new Uri("http://fixture.invalid/"));Set("token",owner.Token);
            return (Task<(DungeonUiServices Services,ILocaleService Copy)>)type.GetMethod("DungeonServices",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(navigation,new object[]{owner,false});
        }
        static IEnumerator Completed(Task work)
        {
            double until=UnityEditor.EditorApplication.timeSinceStartup+5;
            while(!work.IsCompleted && UnityEditor.EditorApplication.timeSinceStartup<until)yield return null;
            Assert.That(work.IsCompleted,Is.True,"Only in-memory HTTP is used.");
        }

        static IEnumerator Await(Task work)
        {
            double until = UnityEditor.EditorApplication.timeSinceStartup + 5;
            while (!work.IsCompleted && UnityEditor.EditorApplication.timeSinceStartup < until) yield return null;
            Assert.That(work.IsCompleted, Is.True, "Only the in-memory HTTP handler is used; no real service."); work.GetAwaiter().GetResult();
        }
        sealed class Assets : IAssetService
        {
            internal readonly DungeonUiArt Art;internal readonly MonsterArtIndex Index;
            readonly TextAsset labels;readonly HomeHeroArt glyphs;internal readonly List<string> Requested=new List<string>();
            internal Assets(DungeonUiArt art,TextAsset labels,MonsterArtIndex index,HomeHeroArt glyphs){Art=art;this.labels=labels;Index=index;this.glyphs=glyphs;}
            public Task<T> LoadAsync<T>(string address,BindingScope scope) where T:UnityEngine.Object
            {
                scope.Token.ThrowIfCancellationRequested();Requested.Add(address);
                UnityEngine.Object value=address==DungeonUiArt.Address?Art:address=="dungeons/text"?labels:address==MonsterArtIndex.Address||address==DungeonUiArt.EnemyAddress?Index:address==HomeHeroArt.Address?glyphs:throw new ArgumentException(address);
                return Task.FromResult((T)value);
            }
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
            internal readonly List<string> Paths=new List<string>(),Bearers=new List<string>();internal readonly List<int> AddNumbers=new List<int>();
            internal string SaveBody;internal bool LoseNextAddResponse;internal int Count=5;int selected=1;
            readonly JArray enemies;readonly Dictionary<int,JObject> squads=new Dictionary<int,JObject>();
            internal Feed(JArray enemies){this.enemies=enemies;}
            JObject List()
            {
                JObject Squad(int n)=>squads.TryGetValue(n,out var value)?(JObject)value.DeepClone():new JObject{["number"]=n,["name"]="队伍"+n,["heroInstanceIds"]=new JArray("","","","")};
                return new JObject{["selectedSquad"]=selected,["maximumSquads"]=9,["squads"]=new JArray(Enumerable.Range(1,Count).Select(Squad))};
            }
            // 响应副本界面测试请求。request 为 HttpRequestMessage 报文，token 为 CancellationToken 取消信号。返回 Task<HttpResponseMessage>，完成时提供模拟响应。
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                token.ThrowIfCancellationRequested();string path=request.RequestUri.AbsolutePath;
                Paths.Add(request.Method+" "+request.RequestUri.PathAndQuery);Bearers.Add(request.Headers.Authorization?.ToString());string json;
                if(path=="/api/dungeons/squads" && request.Method==HttpMethod.Post)
                {
                    int number=(int)JObject.Parse(await request.Content.ReadAsStringAsync())["number"];AddNumbers.Add(number);
                    Assert.That(number,Is.InRange(1,Count+1));if(number==Count+1){Count=number;selected=number;}
                    if(LoseNextAddResponse){LoseNextAddResponse=false;throw new IOException("Fixture response lost after server acceptance.");}
                    json=List().ToString();
                }
                else if(path=="/api/dungeons/squads")json=List().ToString();
                else if(path.StartsWith("/api/dungeons/squads/selected/",StringComparison.Ordinal))
                {selected=int.Parse(path.Substring(path.LastIndexOf('/')+1));json=List().ToString();}
                else if(request.Method==HttpMethod.Put)
                {SaveBody=await request.Content.ReadAsStringAsync();var row=JObject.Parse(SaveBody);squads[(int)row["number"]]=row;json=List().ToString();}
                else if(path.EndsWith("gold_20",StringComparison.Ordinal))json=new JObject{["revision"]=7,["stage"]=new JObject{["id"]="gold_20"},["enemies"]=enemies.DeepClone()}.ToString();
                else json="{\"revision\":7,\"rank\":23,\"energy\":77,\"naturalEnergyCap\":60,\"stages\":[{\"id\":\"gold_20\",\"typeId\":\"gold\",\"difficulty\":3,\"unlockRank\":20,\"energyCost\":8,\"accountExperience\":4200,\"unlocked\":true,\"battleAvailable\":true,\"equipmentAvailable\":true,\"fixedRewards\":[{\"id\":\"gold\",\"quantity\":24000}]}]}";
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json)};
            }
        }

    }
}
#endif
