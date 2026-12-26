#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Real views/binders/API/clock, recorded scratch JSON, and a disposable GET-only loopback peer.
    // This does not start the game backend, mutate SQL, simulate current battle rules, or validate native archive loading.
    public sealed class ReplayReviewTests
    {
        private const BindingFlags Members=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        private string dataRoot,output;
        private JObject detail;
        private JArray records,tape;
        private ILocaleService locale;

        [SetUp]
        public void LoadRecordedEvidence()
        {
            dataRoot=Environment.GetEnvironmentVariable("ASTRAL_RECORD_FIXTURE_ROOT");
            if(string.IsNullOrEmpty(dataRoot))dataRoot=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/battle-record-review/ClientReview/Data"));
            Assert.That(Directory.Exists(dataRoot),Is.True,"Copy the exported read-only scratch Data into this test workspace or set ASTRAL_RECORD_FIXTURE_ROOT; do not replace missing evidence with invented records.");
            detail=JObject.Parse(File.ReadAllText(Path.Combine(dataRoot,"ArenaDetail.json")));
            records=JArray.Parse(File.ReadAllText(Path.Combine(dataRoot,"Records.json")));
            tape=JArray.Parse(File.ReadAllText(Path.Combine(dataRoot,"ArenaTape.json")));
            Assert.That(records.Count,Is.GreaterThan(20),"Pagination needs the actual exported21 records.");
            Assert.That(tape.Count,Is.GreaterThan(2));
            Assert.That((string)detail["record"]["mode"],Is.EqualTo("arena"));
            Assert.That(((JArray)detail["result"]["units"]).Count,Is.EqualTo(8));
            var text=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/BattleRecordText.json");
            Assert.That(text,Is.Not.Null);
            var labels=((JArray)JObject.Parse(text.text)["rows"]).OfType<JObject>().ToDictionary(x=>(string)x["key"],x=>(string)x["text"]);
            locale=new LocaleService(new Dictionary<string,IReadOnlyDictionary<string,string>>{{"zh-Hans",labels}},"zh-Hans","ja","ja");
            output=Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
            if(string.IsNullOrEmpty(output))output=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/battle-record-review/ClientReview/Captures"));
            Directory.CreateDirectory(output);
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator OldDungeonAndOtherModesStayOutOfTheRecordPage()
        {
            var page = (JArray)records.DeepClone();
            page[1]["mode"] = "dungeon";
            page[2]["mode"] = "unknown";
            using var peer = new Peer(page, detail, tape);
            using var api = new BattleRecordApi(peer.Endpoint, "fixture-only-not-a-session");
            using var stage = new Stage();
            using var scope = new BindingScope(default);
            var view = BattleRecords.ForInstance(stage.Create("Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab"));
            var binder = Binder(view, api, () => Task.CompletedTask, (d,t,c) => Task.CompletedTask, _ => true);
            yield return Await(binder.OpenAsync(scope));
            Assert.That(Rows(view.Root.GetComponent<BindingMap>()).Length, Is.EqualTo(18));
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator AStaleDungeonDetailCannotOpenOrFetchReplayFrames()
        {
            var response = (JObject)detail.DeepClone();
            response["record"]["mode"] = "dungeon";
            using var peer = new Peer(records, response, tape);
            using var api = new BattleRecordApi(peer.Endpoint, "fixture-only-not-a-session");
            using var stage = new Stage();
            using var scope = new BindingScope(default);
            var view = BattleRecords.ForInstance(stage.Create("Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab"));
            var map = view.Root.GetComponent<BindingMap>();
            var binder = Binder(view, api, () => Task.CompletedTask, (d,t,c) => Task.CompletedTask, _ => true);
            yield return Await(binder.OpenAsync(scope));
            Click(RowFor(map, (string)detail["record"]["id"]), "replay");
            yield return Until(() => map.Require<GameText>("status").text == locale.Resolve("record.error"),
                "An ineligible record must be rejected before opening the detail panel.");
            Assert.That(map.Require<GameObject>("detail").activeInHierarchy, Is.False);
            Assert.That(peer.Requests.Any(x => x.Target.Contains("/replay?")), Is.False);
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator ActualPageRequestsMineAllAndCursorAndPreservesDisabledLastPage()
        {
            using var peer=new Peer(records,detail,tape);
            using var api=new BattleRecordApi(peer.Endpoint,"fixture-only-not-a-session");
            using var stage=new Stage();using var scope=new BindingScope(default);
            var view=BattleRecords.ForInstance(stage.Create("Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab"));
            var map=view.Root.GetComponent<BindingMap>();
            var binder=Binder(view,api,()=>Task.CompletedTask,(d,t,c)=>Task.CompletedTask,_=>true);
            yield return Await(binder.OpenAsync(scope));
            Assert.That(Rows(map).Length,Is.EqualTo(20));
            Assert.That(peer.Requests.First().Target,Is.EqualTo("/api/battle-records?scope=mine&limit=20"));
            Assert.That(map.Require<GameObject>("mineSelected").activeSelf,Is.True);
            yield return null;stage.Capture(output,"RecordsMine");
            foreach(var row in Rows(map))
            {
                var key = row.Require<GameText>("number");
                var source = records.OfType<JObject>().Single(r=>key.text.EndsWith((string)r["number"],StringComparison.Ordinal));
                int victor = (string)source["terminalReason"]=="abandoned" ? 0 : (int)source["outcome"];
                if(victor is 1 or 2) Assert.That(row.Require<GameText>("outcome").text, Is.Empty);
                Assert.That(row.Require<GameObject>("allyWin").activeSelf,Is.EqualTo(victor==1));
                Assert.That(row.Require<GameObject>("enemyWin").activeSelf,Is.EqualTo(victor==2));
                var vs = row.Require<Image>("versus");
                Assert.That(vs.sprite,Is.Not.Null);
                float X(Transform target)=>row.transform.InverseTransformPoint(target.position).x;
                Assert.That(X(key.transform),Is.LessThan(X(row.Require<Image>("allyFace").transform)));
                Assert.That(X(row.Require<Image>("allyFace").transform),Is.LessThan(X(vs.transform)));
                Assert.That(X(vs.transform),Is.LessThan(X(row.Require<Image>("enemyFace").transform)));
            }
            stage.Capture(output,"RecordsNarrow",1600,1200);
            Click(map,"next");yield return Until(()=>map.Require<GameText>("page").text.Contains("2"),"Second cursor page was not rendered.");
            yield return null;
            Assert.That(Rows(map).Length,Is.EqualTo(1));
            Assert.That(peer.Requests.Last().Target,Does.Contain("scope=mine&limit=20&before="+(string)records[19]["id"]));
            Assert.That(map.Require<GameButton>("next").IsInteractable(),Is.False,"The shared GameButton must not overwrite the binder's disabled last-page state after awaiting its handler.");
            stage.Capture(output,"RecordsLastPage");
            Click(map,"previous");yield return Until(()=>Rows(map).Length==20,"Previous page did not restore the first cursor.");
            Click(map,"all");yield return Until(()=>peer.Requests.Any(x=>x.Target=="/api/battle-records?scope=all&limit=20")&&map.Require<GameObject>("allSelected").activeSelf,"All-server scope was not requested/selected.");
            yield return Until(()=>map.Require<GameButton>("all").IsInteractable(),"All-server request never completed.");
            Assert.That(map.Require<GameText>("page").text,Does.Contain("1"));
            Assert.That(Rows(map).Length,Is.EqualTo(20));stage.Capture(output,"RecordsAll");
            AssertReadOnly(peer);
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator TeamDetailShowsBansInPlaceAndEmptyTowerPlates() =>
            TeamDetail(1, 3, "host", "");

        [UnityTest,Timeout(45000)]
        public IEnumerator HostFirstKeepsFourthAndFifthBans() =>
            TeamDetail(3, 4, "host", "ClipA");

        [UnityTest,Timeout(45000)]
        public IEnumerator GuestFirstKeepsFifthAndFirstBans() =>
            TeamDetail(4, 0, "guest", "ClipB");

        private IEnumerator TeamDetail(int blueBan, int redBan, string firstPick, string clip)
        {
            // Exercise the production request and switch the same popup between two modes.
            var sample = (JObject)detail.DeepClone();
            var host = new[] { "c1001", "c2049", "c1062", "c1005", "c1024" };
            var guest = new[] { "c1023", "c1003", "c1002", "c1019", "c1004" };
            var formation = new JObject {
                ["hostPicks"] = new JArray(host), ["guestPicks"] = new JArray(guest),
                ["hostBannedHeroId"] = host[blueBan], ["guestBannedHeroId"] = guest[redBan],
                ["hostPrebans"] = new JArray("c1006","c1007"), ["guestPrebans"] = new JArray("c1010","c1008"), ["firstPick"] = firstPick
            };
            sample["configuration"]["formation"] = formation;
            var units = sample["result"]["units"].OfType<JObject>().ToArray();
            var active = host.Where(x=>x!=host[blueBan]).Concat(guest.Where(x=>x!=guest[redBan])).ToArray();
            for (int i=0;i<units.Length;i++) units[i]["definitionId"] = active[i];
            using var peer=new Peer(records,sample,tape);
            using var api=new BattleRecordApi(peer.Endpoint,"fixture-only-not-a-session");
            using var stage=new Stage();using var scope=new BindingScope(default);
            var view=BattleRecords.ForInstance(stage.Create("Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab"));
            var map=view.Root.GetComponent<BindingMap>();
            var binder=Binder(view,api,()=>Task.CompletedTask,(d,t,c)=>Task.CompletedTask,_=>true);
            yield return Await(binder.OpenAsync(scope));
            foreach (var mode in clip.Length == 0 ? new[] { "arena", "tower" } : new[] { "arena" })
            {
                peer.SetMode(mode);
                var hasDraft = mode=="arena";
                Click(RowFor(map,(string)sample["record"]["id"]),"result");
                yield return Until(()=>map.Require<GameObject>("detail").activeInHierarchy,"Open record");
                yield return new WaitForSecondsRealtime(.5f);
                var title=mode=="arena"?"MockResult":"TowerResult";
                if (clip.Length == 0)
                {
                    stage.Capture(output,title,mock:true);
                    stage.Capture(output,title+"Native",1200,675,true);
                    stage.Capture(output,title+"Source",850,478,true);
                    stage.Capture(output,title+"Narrow",1600,1200,true);
                }
                else stage.Capture(output,clip,480,270,true);
                var teams=map.Require<BindingMap>("lineup");
                Assert.That(map.Require<GameText>("detailTitle").text,Does.StartWith("战斗信息"));
                Assert.That(teams.Require<UnityEngine.UI.Image>("resultIcon").sprite, Is.Not.Null);
                Assert.That(teams.Require<GameObject>("firstBadge0").activeSelf, Is.EqualTo(hasDraft && firstPick=="host"));
                Assert.That(teams.Require<GameObject>("firstBadge1").activeSelf, Is.EqualTo(hasDraft && firstPick=="guest"));
                Assert.That(teams.Require<GameText>("matchNumber").text,Does.Contain((string)sample["record"]["number"]));
                foreach (var side in new[] { "blue", "red" })
                    for (int i=0; i<5; i++)
                    {
                        var card=teams.Require<BindingMap>(side+i);
                        bool banned=mode=="arena" && i==(side=="blue"?blueBan:redBan);
                        Assert.That(card.Require<UnityEngine.UI.Image>("mark").enabled,Is.EqualTo(banned));
                        Assert.That(card.Require<UnityEngine.UI.Image>("portrait").enabled,Is.EqualTo(hasDraft||i<4));
                        var plate=card.Require<UnityEngine.UI.Image>("plate");
                        Assert.That(plate.sprite,Is.Not.Null);
                        if(mode=="tower" && i==4)
                            Assert.That(plate.overrideSprite,Is.EqualTo(plate.sprite));
                    }
                Assert.That(teams.Require<GameObject>("prebans").activeSelf,Is.EqualTo(hasDraft));
                Assert.That(teams.Require<GameText>("first1").gameObject.activeSelf,Is.EqualTo(hasDraft && firstPick=="guest"));
                Assert.That(teams.Require<BindingMap>("blue"+blueBan).Require<UnityEngine.UI.Image>("dim").gameObject.activeSelf,Is.EqualTo(hasDraft));
                Assert.That(teams.Require<GameText>("first0").gameObject.activeSelf,Is.EqualTo(hasDraft && firstPick=="host"));
                foreach(int i in new[]{0,1,3,4})
                    Assert.That(teams.Require<UnityEngine.UI.Image>("preban"+i).gameObject.activeInHierarchy,Is.EqualTo(hasDraft));
                Click(teams,"stats");
                yield return Until(()=>ResultPage(map),"Statistics should open the real battle result page.");
                var result=ResultPage(map);
                Assert.That(result.Require<GameObject>("statistics").activeInHierarchy,Is.True);
                Assert.That(result.Require<GameButton>("confirm").gameObject.activeInHierarchy,Is.False);
                Assert.That(result.Require<GameButton>("details").gameObject.activeInHierarchy,Is.False);
                Assert.That(map.Require<GameText>("detailAlly").gameObject.activeInHierarchy,Is.False);
                Assert.That(result.GetComponent<AudioSource>().clip,Is.Null);
                yield return new WaitForSecondsRealtime(.9f);
                if (clip.Length == 0) stage.Capture(output,mode=="arena"?"MockStats":"TowerStats",mock:true);
                Click(result,"close");
                yield return Until(()=>!ResultPage(map),"Close statistics without dismissing the underlying match.");
                Assert.That(teams.Require<GameObject>("teams").activeInHierarchy,Is.True);
                Click(map,"detailClose");
                yield return Until(()=>!map.Require<GameObject>("detail").activeSelf,"Close record");
            }
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator ActualResultAndReplayPassTheRecordedTapeAndContributions()
        {
            using var peer=new Peer(records,detail,tape);
            using var api=new BattleRecordApi(peer.Endpoint,"fixture-only-not-a-session");
            using var stage=new Stage();using var scope=new BindingScope(default);
            var view=BattleRecords.ForInstance(stage.Create("Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab"));var map=view.Root.GetComponent<BindingMap>();
            JObject played=null;string frames=null;CancellationToken playedToken=default;
            var binder=Binder(view,api,()=>Task.CompletedTask,(d,t,c)=>{played=d;frames=t;playedToken=c;return Task.CompletedTask;},id=>id==(string)detail["presentation"]["archiveId"]);
            yield return Await(binder.OpenAsync(scope));
            Click(RowFor(map,(string)detail["record"]["id"]),"result");
            yield return Until(()=>map.Require<GameObject>("detail").activeInHierarchy&&map.Require<GameButton>("detailReplay").IsInteractable(),"The real result popup did not finish opening.");
            yield return new WaitForSecondsRealtime(.5f);
            Assert.That(map.Require<BindingMap>("lineup").Require<GameText>("matchNumber").text,Does.Contain((string)detail["record"]["number"]));
            Click(map.Require<BindingMap>("lineup"),"stats");
            yield return Until(()=>ResultPage(map),"Battle statistics did not open.");
            var stats=ResultPage(map);
            yield return new WaitForSecondsRealtime(.9f);
            var units=detail["result"]["units"].OrderBy(u=>(int)u["slot"]["side"]).ThenBy(u=>(int)u["slot"]["position"]).ToArray();
            for(int tab=0;tab<3;tab++)
            {
                Click(stats,"tab"+tab);
                Assert.That(stats.Require<GameObject>("selected"+tab).activeSelf,Is.True);
                if(tab==0)continue;
                var keys=tab==1?new[]{"damage","damageTaken","healing"}:new[]{"debuffs","buffs","revives"};
                for(int i=0;i<units.Length;i++)
                {
                    var column=stats.Require<BindingMap>("unit"+i);
                    Assert.That(column.Require<Image>("face").sprite,Is.SameAs(global::AstralOath.Editor.TestCharacterArt.Thumb((string)units[i]["definitionId"])));
                    for(int j=0;j<keys.Length;j++)
                    {
                        long value=(long)units[i]["contribution"][keys[j]];
                        Assert.That(column.Require<GameText>("amount"+j).text,Is.EqualTo(value==0?"":value.ToString("N0",CultureInfo.InvariantCulture)));
                    }
                }
            }
            Click(stats,"close");
            yield return Until(()=>!ResultPage(map),"Statistics did not close.");
            Assert.That(peer.Requests.Any(r=>r.Target.Contains("/replay?")),Is.False);
            stage.Capture(output,"RecordResult");
            Click(map,"detailReplay");yield return Until(()=>played!=null,"Replay was not scheduled from the selected result.");
            Assert.That(JToken.DeepEquals(played,detail),Is.True,"Do not replace frozen presentation/rules/initial/final data with a current battle.");
            Assert.That(JToken.DeepEquals(JArray.Parse(frames),tape),Is.True,"API pagination must retain every recorded frame unchanged.");
            Assert.That(playedToken.IsCancellationRequested,Is.False);
            Assert.That(peer.Requests.Count(x=>x.Target.Contains("/replay?")),Is.GreaterThan(1),"The fixture deliberately paginates the real33-frame tape.");
            Click(map,"detailClose");yield return Until(()=>!map.Require<GameObject>("detail").activeSelf,"Result popup did not close.");
            AssertReadOnly(peer);
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator ExpiredReplayIsClickableFromRowAndDetailWithoutReadingTape()
        {
            using var peer=new Peer(records,detail,tape);
            using var api=new BattleRecordApi(peer.Endpoint,"fixture-only-not-a-session");
            using var stage=new Stage();using var scope=new BindingScope(default);
            var view=BattleRecords.ForInstance(stage.Create("Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab"));
            var toast=GameToast.ForInstance(stage.Create("Assets/Game/Common/Res/Prefab/GameToast.prefab"));
            toast.Hide();
            var map=view.Root.GetComponent<BindingMap>();int plays=0;
            yield return Await(Binder(view,api,()=>Task.CompletedTask,(d,t,c)=>{plays++;return Task.CompletedTask;},
                _=>false,new GameToastBinder(toast)).OpenAsync(scope));
            var row = RowFor(map,(string)detail["record"]["id"]);
            Click(row,"replay");
            yield return Until(()=>toast.Root.activeInHierarchy,"Expired list replay should show the common toast.");
            Assert.That(toast.Message.text,Is.EqualTo("回放已过期"));
            Assert.That(map.Require<GameObject>("detail").activeSelf,Is.False);
            yield return Until(()=>!toast.Root.activeSelf,"The toast must close automatically.");
            Click(row,"result");
            yield return Until(()=>map.Require<GameObject>("detail").activeInHierarchy,"Result should still open.");
            yield return new WaitForSecondsRealtime(.5f);
            Click(map,"detailReplay");
            yield return Until(()=>toast.Root.activeInHierarchy,"Expired detail replay should show the common toast.");
            Assert.That(toast.Message.text,Is.EqualTo("回放已过期"));
            Assert.That(plays,Is.Zero);
            Assert.That(peer.Requests.Any(x=>x.Target.Contains("/replay?")),Is.False);
            AssertReadOnly(peer);
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator ClosingResultCancelsCurrentReplayPreparationBeforeTheSceneOpens()
        {
            using var peer=new Peer(records,detail,tape);
            using var api=new BattleRecordApi(peer.Endpoint,"fixture-only-not-a-session");
            using var stage=new Stage();using var scope=new BindingScope(default);
            var view=BattleRecords.ForInstance(stage.Create("Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab"));
            var map=view.Root.GetComponent<BindingMap>();bool preparing=false;CancellationToken borrowed=default;
            yield return Await(Binder(view,api,()=>Task.CompletedTask,(d,t,c)=>
            {preparing=true;borrowed=c;return Task.Delay(Timeout.Infinite,c);},_=>true).OpenAsync(scope));
            Click(RowFor(map,(string)detail["record"]["id"]),"result");
            yield return Until(()=>map.Require<GameObject>("detail").activeInHierarchy&&map.Require<GameButton>("detailReplay").IsInteractable(),"Replay result did not finish opening.");
            Click(map,"detailReplay");yield return Until(()=>preparing,"The original archive owner did not start preparation.");
            Click(map,"detailClose");
            Assert.That(borrowed.IsCancellationRequested,Is.True,"Closing a result must cancel the in-progress replay preparation, not open a scene after the player dismissed it.");
            yield return Until(()=>!map.Require<GameObject>("detail").activeSelf,"Result did not close.");
            yield return Until(()=>map.Require<GameButton>("mine").IsInteractable(),"Cancellation did not restore the list controls.");
            AssertReadOnly(peer);
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator IncompleteServerArchiveCannotScheduleAndOverlongListFailsClosed()
        {
            var unavailable=(JObject)detail.DeepClone();unavailable["record"]["replayAvailable"]=false;
            using var peer=new Peer(records,unavailable,tape);
            using var api=new BattleRecordApi(peer.Endpoint,"fixture-only-not-a-session");
            using var stage=new Stage();using var scope=new BindingScope(default);
            var view=BattleRecords.ForInstance(stage.Create("Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab"));var map=view.Root.GetComponent<BindingMap>();int plays=0;
            yield return Await(Binder(view,api,()=>Task.CompletedTask,(d,t,c)=>{plays++;return Task.CompletedTask;},_=>false).OpenAsync(scope));
            Click(RowFor(map,(string)detail["record"]["id"]),"result");yield return Until(()=>map.Require<GameObject>("detail").activeInHierarchy,"Unavailable server archive should still show the real result.");
            yield return new WaitForSecondsRealtime(.5f);
            Assert.That(map.Require<GameButton>("detailReplay").IsInteractable(),Is.False);
            Assert.That(map.Require<GameText>("detailStatus").text,Is.EqualTo(locale.Resolve("record.replay.unavailable")));
            Assert.That(plays,Is.Zero);Assert.That(peer.Requests.Any(x=>x.Target.Contains("/replay?")),Is.False);
            stage.Capture(output,"RecordUnavailable");scope.Dispose();yield return null;
            peer.Overlong=true;using var second=new BindingScope(default);
            yield return Await(Binder(view,api,()=>Task.CompletedTask,null,_=>false).OpenAsync(second));
            Assert.That(map.Require<GameText>("status").text,Is.EqualTo(locale.Resolve("record.error")));
            Assert.That(Rows(map).Length,Is.Zero,"Unbounded data must not create a21st UI row or retain stale rows.");
            stage.Capture(output,"RecordRejectedPage");AssertReadOnly(peer);
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator ClosingOwnerCancelsTheInflightReadAndRemovesItsBindings()
        {
            using var peer=new Peer(records,detail,tape){Block=true};
            using var api=new BattleRecordApi(peer.Endpoint,"fixture-only-not-a-session");
            using var stage=new Stage();var scope=new BindingScope(default);
            var view=BattleRecords.ForInstance(stage.Create("Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab"));var map=view.Root.GetComponent<BindingMap>();
            var open=Binder(view,api,()=>Task.CompletedTask,null,_=>false).OpenAsync(scope);
            yield return Until(()=>peer.Requests.Count==1,"No real loopback request reached the controlled peer.");
            scope.Dispose();yield return Await(open);
            Assert.That(view.Root.activeSelf,Is.False);Assert.That(Rows(map).Length,Is.Zero);
            int before=peer.Requests.Count;map.Require<GameButton>("all").onClick.Invoke();peer.Unblock();yield return new WaitForSecondsRealtime(.2f);
            Assert.That(peer.Requests.Count,Is.EqualTo(before),"Disposed row/window bindings issued a late request.");
            Assert.That(view.Root.activeSelf,Is.False);AssertReadOnly(peer);
        }

        [UnityTest,Timeout(15000)]
        public IEnumerator DisposingLoopbackPeerDoesNotWaitOnTheUnityContext()
        {
            var peer=new Peer(records,detail,tape){Block=true};bool disposed=false;
            using var api=new BattleRecordApi(peer.Endpoint,"fixture-only-not-a-session");Task<JObject> read=null;
            try
            {
                read=api.ListAsync(false,null,default);yield return Until(()=>peer.Requests.Count==1,"Controlled request never reached the peer.");
                api.Dispose();double before=Time.realtimeSinceStartupAsDouble;peer.Dispose();disposed=true;
                Assert.That(Time.realtimeSinceStartupAsDouble-before,Is.LessThan(2.5d),"Fixture teardown depended on a blocked UnitySynchronizationContext continuation.");
                yield return Until(()=>read.IsCompleted,"Cancelled HTTP operation did not finish.");
                Assert.That(read.IsCanceled||read.IsFaulted,Is.True);if(read.IsFaulted){var observed=read.Exception;}
            }
            finally{if(!disposed)peer.Dispose();if(read?.IsFaulted==true){var observed=read.Exception;}}
        }

        // 只更换文案与图标的发行版回放应正常进入，改变技能消耗则仍需拒绝。无参数，无返回值。
        [Test]
        public void PublishedReplayAllowsTextAndIconChangesOnly()
        {
            var frozen = detail["configuration"]["catalog"];
            var current = frozen.ToObject<AstralOath.Shared.Battle.BattleCatalogData>();
            current.messages[0].zhCn += " 更新说明";
            current.skills[0].iconAsset = "updated_icon";
            var data = BattleReplayData.Parse(detail.ToString(Formatting.None), tape.ToString(Formatting.None),
                (string)detail["presentation"]["archiveId"]);
            var type = typeof(BattleReplayData).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession", true);
            var factory = type.GetMethod("ForReplay", BindingFlags.Static | BindingFlags.NonPublic);
            // 以当前测试表初始化正式回放。无参数，返回 void，若拒绝则保留原始异常供断言。
            void Open()
            {
                using var session = (IDisposable)factory.Invoke(null, new object[]{data});
                var asset = new TextAsset(JsonConvert.SerializeObject(current));
                try
                {
                    type.GetMethod("Open", Members).Invoke(session, new object[]{asset, current, (new JObject(), 0d, 0d)});
                    Assert.That(type.GetProperty("Snapshot", Members).GetValue(session), Is.Not.Null);
                }
                finally { Object.DestroyImmediate(asset); }
            }
            Assert.DoesNotThrow(Open);
            current.skills[0].resourceCost++;
            var error = Assert.Throws<TargetInvocationException>(Open);
            Assert.That(error.InnerException, Is.TypeOf<InvalidDataException>());
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator BothArrowPairsUseAdjacentRecordedOperations()
        {
            var data=BattleReplayData.Parse(detail.ToString(Formatting.None),tape.ToString(Formatting.None),(string)detail["presentation"]["archiveId"]);
            var type=typeof(BattleReplayData).Assembly.GetType("AstralOath.Client.BattleScene.ReplayBattleSession",true);
            var session=Activator.CreateInstance(type,Members,null,new object[]{data},CultureInfo.InvariantCulture);
            using var owned=(IDisposable)session;using var stage=new Stage();
            var clock=(ReplayClock)type.GetField("Clock",Members).GetValue(session);
            var tick=type.GetMethod("Tick",Members);var move=type.GetMethod("Step",Members);var canMove=type.GetMethod("CanStep",Members);
            var binder=type.Assembly.GetType("AstralOath.Client.BattleScene.ReplayBarBinder",true);
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab");
            Activator.CreateInstance(binder,Members,null,new object[]{stage.Root.transform,prefab,session,new Func<string,string>(locale.Resolve),
                new Action<bool>(_=>{}),new Func<int,bool>(d=>(bool)canMove.Invoke(session,new object[]{d,false})),
                new Action<int>(d=>move.Invoke(session,new object[]{d,false}))},CultureInfo.InvariantCulture);
            tick.Invoke(session,new object[]{0d,true,true});yield return null;Canvas.ForceUpdateCanvases();
            var bar=stage.Root.GetComponentsInChildren<BindingMap>(true).Single(m=>m.name=="ReplayBar");
            Assert.That(bar.Require<GameButton>("nextTurn").IsInteractable(),Is.True,"The forward double-arrow must execute the requested adjacent-step action.");
            Click(bar,"nextTurn");Assert.That(type.GetProperty("CurrentIndex",Members).GetValue(session),Is.EqualTo(2));
            Assert.That(clock.Paused,Is.True);
            Click(bar,"next");Assert.That(type.GetProperty("CurrentIndex",Members).GetValue(session),Is.EqualTo(3));
            Click(bar,"previousTurn");Assert.That(type.GetProperty("CurrentIndex",Members).GetValue(session),Is.EqualTo(2));
            Click(bar,"previous");Assert.That(type.GetProperty("CurrentIndex",Members).GetValue(session),Is.EqualTo(1));
            Assert.That(bar.Require<GameButton>("previousTurn").IsInteractable(),Is.False);
        }

        private Scene replayMenuScene;

        [UnityTearDown]
        public IEnumerator UnloadReplayMenuScene()
        {
            if(replayMenuScene.IsValid() && replayMenuScene.isLoaded)
                yield return SceneManager.UnloadSceneAsync(replayMenuScene);
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator TopPauseOpensTheDungeonMenuAndRestoresPriorPlaybackState()
        {
            replayMenuScene=BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var preview=replayMenuScene.GetRootGameObjects().Select(root=>root.GetComponent<BattleHudPreview>()).Single(item=>item);
            var hud=(BindingMap)typeof(BattleHudPreview).GetField("hud",Members).GetValue(preview);
            var hudBinder=typeof(BattleHudPreview).GetField("binder",Members).GetValue(preview);
            var data=BattleReplayData.Parse(detail.ToString(Formatting.None),tape.ToString(Formatting.None),(string)detail["presentation"]["archiveId"]);
            var type=typeof(BattleReplayData).Assembly.GetType("AstralOath.Client.BattleScene.ReplayBattleSession",true);
            using var session=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{data},CultureInfo.InvariantCulture);
            var clock=(ReplayClock)type.GetField("Clock",Members).GetValue(session);
            var binder=type.Assembly.GetType("AstralOath.Client.BattleScene.ReplayBarBinder",true);
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab");
            Func<string,string> label=locale.Resolve;
            var simulation=typeof(BattleHudPreview).GetField("simulation",Members).GetValue(preview);
            var setPaused=(Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>),simulation,"SetPaused");
            var bar=Activator.CreateInstance(binder,Members,null,new object[]{hud.transform,prefab,session,label,
                setPaused,new Func<int,bool>(_=>false),new Action<int>(_=>Assert.Fail("No seeking while testing the pause menu."))},CultureInfo.InvariantCulture);
            hudBinder.GetType().GetMethod("ConfigureReplayMenu",Members).Invoke(hudBinder,new object[]{session,label,bar});
            var map=hud.GetComponentsInChildren<BindingMap>(true).Single(m=>m.name=="ReplayBar");
            var options=map.Require<BindingMap>("options");
            var strip=map.Require<GameObject>("controls").GetComponent<CanvasGroup>();
            Assert.That(options.gameObject.activeSelf,Is.False);
            Assert.That(clock.Paused,Is.False);
            var events=UnityEngine.EventSystems.EventSystem.current;
            if(!events)
            {
                var input=new GameObject("ReplayInput",typeof(UnityEngine.EventSystems.EventSystem));
                SceneManager.MoveGameObjectToScene(input,replayMenuScene);
                events=input.GetComponent<UnityEngine.EventSystems.EventSystem>();
            }
            yield return null;
            Canvas.ForceUpdateCanvases();
            var center=new Vector2(Screen.width*.5f,Screen.height*.45f);
            var hits=new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
            events.RaycastAll(new UnityEngine.EventSystems.PointerEventData(events){position=center},hits);
            Assert.That(hits.Count,Is.Zero,"Blank battlefield should receive the tap: "+string.Join(", ",hits.Select(hit=>hit.gameObject.name)));
            var press=binder.GetMethod("HandlePress",Members);
            press.Invoke(bar,new object[]{center,hits.Count!=0});
            Assert.That(strip.blocksRaycasts,Is.False);
            BattleScenePreviewTests.Capture(preview.GetComponent<Canvas>().worldCamera,output,"ReplayStripHidden.png");
            press.Invoke(bar,new object[]{center,false});
            Assert.That(strip.blocksRaycasts,Is.True);
            BattleScenePreviewTests.Capture(preview.GetComponent<Canvas>().worldCamera,output,"ReplayStripShown.png");
            Click(hud,"pause");
            yield return null;
            Assert.That(options.gameObject.activeInHierarchy && clock.Paused && preview.IsPaused,Is.True);
            Assert.That(strip.blocksRaycasts,Is.False);
            Assert.That(strip.alpha,Is.Zero);
            Assert.That(options.Require<GameButton>("settings").gameObject.activeSelf,Is.False);
            string Caption(string key)=>options.Require<GameButton>(key).GetComponentInChildren<GameText>(true).text;
            Assert.That(Caption("abandon"),Is.EqualTo(label("record.exit")));
            Assert.That(Caption("resume"),Is.EqualTo(label("record.resume")));
            BattleScenePreviewTests.Capture(preview.GetComponent<Canvas>().worldCamera,output,"ReplayOptions.png");
            foreach(int multiplier in new[]{2,4,1})
            {
                Click(options,"restart");
                Assert.That(clock.Speed,Is.EqualTo(multiplier));
                Assert.That(Caption("restart"),Is.EqualTo(string.Format(label("record.waitSpeed"),multiplier)));
                Assert.That(clock.Paused && preview.IsPaused,Is.True);
            }
            Click(options,"resume");
            Assert.That(clock.Paused || preview.IsPaused || options.gameObject.activeSelf,Is.False);
            Assert.That(strip.blocksRaycasts,Is.True);
            Click(map,"pause");
            Assert.That(clock.Paused && preview.IsPaused,Is.True);
            Click(hud,"pause");
            yield return null;
            Assert.That(Caption("resume"),Is.EqualTo(label("record.replay.back")));
            Click(options,"close");
            Assert.That(clock.Paused && preview.IsPaused,Is.True);
            Assert.That(options.gameObject.activeSelf,Is.False);
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator ReplayControlsUseTheRealSessionClockAndReleaseWithItsScope()
        {
            var data=BattleReplayData.Parse(detail.ToString(Formatting.None),tape.ToString(Formatting.None),(string)detail["presentation"]["archiveId"]);
            var type=typeof(BattleReplayData).Assembly.GetType("AstralOath.Client.BattleScene.ReplayBattleSession",true);
            var session=Activator.CreateInstance(type,Members,null,new object[]{data},CultureInfo.InvariantCulture);
            using var owned=(IDisposable)session;using var stage=new Stage();
            var clock=(ReplayClock)type.GetField("Clock",Members).GetValue(session);var tick=type.GetMethod("Tick",Members);
            var binder=type.Assembly.GetType("AstralOath.Client.BattleScene.ReplayBarBinder",true);
            bool? paused=null;var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab");Assert.That(prefab,Is.Not.Null);
            var move=type.GetMethod("Step",Members);
            var canMove=type.GetMethod("CanStep",Members);
            var controls=Activator.CreateInstance(binder,Members,null,new object[]{stage.Root.transform,prefab,session,new Func<string,string>(locale.Resolve),
                new Action<bool>(p=>paused=p),new Func<int,bool>(d=>(bool)canMove.Invoke(session,new object[]{d,false})),
                new Action<int>(d=>move.Invoke(session,new object[]{d,false}))},CultureInfo.InvariantCulture);
            var bar=stage.Root.GetComponentsInChildren<BindingMap>(true).Single(m=>m.name=="ReplayBar");
            tick.Invoke(session,new object[]{0d,true,true});
            Assert.That((int)type.GetProperty("CurrentIndex",Members).GetValue(session),Is.EqualTo(1));
            yield return null;
            Assert.That(bar.Require<GameText>("progress").text,Is.EqualTo(string.Format(CultureInfo.InvariantCulture,
                locale.Resolve("record.replay.turn"),(int)detail["initial"]["turnNumber"],(int)detail["result"]["turnNumber"])));
            var strip=(RectTransform)bar.Require<GameObject>("controls").transform;
            var camera=strip.GetComponentInParent<Canvas>().worldCamera;
            var press=binder.GetMethod("HandlePress",Members);
            void Tap(Vector2 point,bool overUi=false)=>press.Invoke(controls,new object[]{point,overUi});
            var center=RectTransformUtility.WorldToScreenPoint(camera,bar.transform.position);
            void CheckVisible(bool visible)
            {
                Assert.That(strip.GetComponent<CanvasGroup>().blocksRaycasts,Is.EqualTo(visible));
                Assert.That(strip.GetComponent<CanvasGroup>().alpha,Is.EqualTo(visible?1f:0f));
                Assert.That(bar.Require<GameObject>("nearGradient").activeSelf,Is.EqualTo(visible));
                Assert.That(bar.Require<GameObject>("farGradient").activeSelf,Is.EqualTo(visible));
            }
            Tap(RectTransformUtility.WorldToScreenPoint(camera,strip.TransformPoint(strip.rect.center)));
            CheckVisible(true);
            Tap(center,true);CheckVisible(true);
            Tap(center);CheckVisible(false);
            Assert.That(bar.Require<GameButton>("pause").IsInteractable(),Is.False);
            Tap(center);CheckVisible(true);
            tick.Invoke(session,new object[]{0d,true,true});double remaining=clock.RemainingSeconds;
            Assert.That(remaining,Is.GreaterThan(0),"Use a real recorded decision delay, not a synthetic zero-wait tape.");
            Click(bar,"pause");Assert.That(clock.Paused,Is.True);Assert.That(paused,Is.True);
            Tap(center);CheckVisible(false);Tap(center);CheckVisible(true);Assert.That(clock.Paused,Is.True);
            Assert.That(tick.Invoke(session,new object[]{999d,true,true}),Is.Null);Assert.That(clock.RemainingSeconds,Is.EqualTo(remaining));
            yield return null;stage.Capture(output,"ReplayPaused");
            Click(bar,"pause");Assert.That(paused,Is.False);
            Assert.That(tick.Invoke(session,new object[]{999d,false,true}),Is.Null);Assert.That(clock.RemainingSeconds,Is.EqualTo(remaining));
            Click(bar,"pause");
            Click(bar,"next");
            Assert.That(type.GetProperty("CurrentIndex",Members).GetValue(session),Is.EqualTo(2));
            Assert.That(clock.Paused,Is.True);
            Click(bar,"previous");
            Assert.That(type.GetProperty("CurrentIndex",Members).GetValue(session),Is.EqualTo(1));
            Assert.That(bar.Require<GameButton>("previous").interactable,Is.False);
            yield return null;stage.Capture(output,"ReplayControls");
            owned.Dispose();yield return null;Assert.That(!bar,Is.True,"ReplayBar and render subscription must be owned by the playback scope.");
            Assert.That(clock.Tick(999,true),Is.False);
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator FailedReturnStillAwaitsSceneUnloadBeforeNotifyingReplayOwner()
        {
            Assert.That(BattleOnlineLaunch.IsActive,Is.False,"Lifecycle fixture must not take ownership of an actual battle.");
            const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
            var type=typeof(BattleOnlineLaunch);var returning=type.GetField("Returning",flags);var exited=type.GetField("Exited",flags);var handle=type.GetField("sceneHandle",flags);
            Assert.That(returning,Is.Not.Null);Assert.That(exited,Is.Not.Null);Assert.That(handle,Is.Not.Null);
            Assert.That(handle.GetValue(null),Is.Null);
            var previousReturning=returning.GetValue(null);var previousExited=exited.GetValue(null);
            var scene=new DeferredScene();int notifications=0;Task close=null;
            try
            {
                returning.SetValue(null,null);exited.SetValue(null,null);handle.SetValue(null,scene);
                BattleOnlineLaunch.Returning+=()=>Task.FromException(new InvalidOperationException("fixture destination failed"));
                BattleOnlineLaunch.Exited+=()=>{Assert.That(scene.Completed,Is.True,"A replay lease cannot close while its scene is unloading.");notifications++;};
                close=BattleOnlineLaunch.ExitAsync();yield return Until(()=>scene.Calls==1,"Exit did not reach its owned scene unload.");
                Assert.That(notifications,Is.Zero);Assert.That(close.IsCompleted,Is.False);
                scene.Complete();yield return Until(()=>close.IsCompleted,"Exit did not finish after scene unload.");
                Assert.That(close.IsFaulted,Is.True,"The original failed return must remain observable.");
                Assert.That(close.Exception.Flatten().InnerExceptions.Any(e=>e.Message=="fixture destination failed"),Is.True);
                Assert.That(notifications,Is.EqualTo(1),"A failed destination must still release the replay owner after unloading; otherwise the archive gate stays occupied on reopen.");
                Assert.That(BattleOnlineLaunch.IsActive,Is.False);
            }
            finally
            {
                scene.Complete();returning.SetValue(null,previousReturning);exited.SetValue(null,previousExited);handle.SetValue(null,null);
                if(close?.IsFaulted==true){var observed=close.Exception;}
            }
        }

        private sealed class DeferredScene:ILoadedScene
        {
            private readonly TaskCompletionSource<bool> completion=new TaskCompletionSource<bool>();
            internal int Calls;internal bool Completed;
            public Scene Scene=>default;
            public Task UnloadAsync(){Calls++;return completion.Task;}
            internal void Complete(){Completed=true;completion.TrySetResult(true);}
        }

        [UnityTest,Timeout(15000)]
        public IEnumerator FailedNativeUnloadKeepsItsOwnerAndOnlyNotifiesAfterSuccessfulRetry()
        {
            Assert.That(BattleOnlineLaunch.IsActive,Is.False);
            const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
            var type=typeof(BattleOnlineLaunch);var returning=type.GetField("Returning",flags);var exited=type.GetField("Exited",flags);var handle=type.GetField("sceneHandle",flags);
            var previousReturning=returning.GetValue(null);var previousExited=exited.GetValue(null);Assert.That(handle.GetValue(null),Is.Null);
            var scene=new RetryScene();int notifications=0;
            try
            {
                returning.SetValue(null,null);exited.SetValue(null,null);handle.SetValue(null,scene);BattleOnlineLaunch.Exited+=()=>notifications++;
                var failed=BattleOnlineLaunch.ExitAsync();yield return Until(()=>failed.IsCompleted,"First unload did not report its injected failure.");
                Assert.That(failed.IsFaulted,Is.True);Assert.That(failed.Exception.Flatten().InnerExceptions.Any(e=>e.Message=="fixture unload failed"),Is.True);
                Assert.That(handle.GetValue(null),Is.SameAs(scene),"A failed unload discarded its only retry handle.");
                Assert.That(notifications,Is.Zero,"Replay resources cannot close while their scene failed to unload.");
                yield return Await(BattleOnlineLaunch.ExitAsync());Assert.That(scene.Calls,Is.EqualTo(2));Assert.That(handle.GetValue(null),Is.Null);Assert.That(notifications,Is.EqualTo(1));
            }
            finally{returning.SetValue(null,previousReturning);exited.SetValue(null,previousExited);handle.SetValue(null,null);}
        }

        private sealed class RetryScene:ILoadedScene
        {
            internal int Calls;public Scene Scene=>default;
            public Task UnloadAsync()=>++Calls==1?Task.FromException(new InvalidOperationException("fixture unload failed")):Task.CompletedTask;
        }

        [UnityTest,Timeout(45000)]
        public IEnumerator AppShutdownWaitsForSceneThenScopeThenArchiveAndIsIdempotent()
        {
            var contract=typeof(BindingScope).Assembly.GetType("AstralOath.Client.Core.IAppShutdown");
            Assert.That(contract,Is.Not.Null,"Normal application exit needs an awaitable business teardown before content disposal.");
            var navigation=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("AstralOath.Client.FoundationDemo.StartupNavigation")).FirstOrDefault(t=>t!=null);
            Assert.That(navigation,Is.Not.Null);Assert.That(contract.IsAssignableFrom(navigation),Is.True);
            Assert.That(BattleOnlineLaunch.IsActive,Is.False);
            const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
            var launch=typeof(BattleOnlineLaunch);var returning=launch.GetField("Returning",flags);var exited=launch.GetField("Exited",flags);var handle=launch.GetField("sceneHandle",flags);
            var previousReturning=returning.GetValue(null);var previousExited=exited.GetValue(null);Assert.That(handle.GetValue(null),Is.Null);
            var owner=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(navigation);
            var scene=new DeferredScene();bool scopeReleased=false;using var scope=new BindingScope(default);using var work=new CancellationTokenSource();
            scope.Add(()=>{Assert.That(scene.Completed,Is.True,"Replay UI/portrait handles were released before scene unload.");scopeReleased=true;});
            var lease=new DeferredLease(()=>Assert.That(scopeReleased,Is.True,"Archive closed before its borrowed UI handles were released."));
            navigation.GetField("navigationWork",Members).SetValue(owner,work);
            navigation.GetField("replayScope",Members).SetValue(owner,scope);navigation.GetField("replayLease",Members).SetValue(owner,lease);
            var shutdown=contract.GetMethod("ShutdownAsync");Task close=null;
            try
            {
                returning.SetValue(null,null);exited.SetValue(null,null);handle.SetValue(null,scene);
                close=(Task)shutdown.Invoke(owner,null);Assert.That(work.IsCancellationRequested,Is.True);
                Assert.That(shutdown.Invoke(owner,null),Is.SameAs(close));
                yield return Until(()=>scene.Calls==1,"Shutdown did not reach its owned scene unload.");
                Assert.That(scopeReleased,Is.False);Assert.That(lease.Calls,Is.Zero);Assert.That(close.IsCompleted,Is.False);
                scene.Complete();yield return Until(()=>lease.Calls==1,"Archive cleanup did not follow scene/scope teardown.");
                Assert.That(scopeReleased,Is.True);Assert.That(close.IsCompleted,Is.False,"Normal quit raced ahead of archive cleanup.");
                lease.Complete();yield return Await(close);Assert.That(lease.Calls,Is.EqualTo(1));
            }
            finally{scene.Complete();lease.Complete();returning.SetValue(null,previousReturning);exited.SetValue(null,previousExited);handle.SetValue(null,null);if(close?.IsFaulted==true){var observed=close.Exception;}}
        }

        private sealed class DeferredLease:IReplayArchiveLease
        {
            private readonly Action closing;private readonly TaskCompletionSource<bool> completion=new TaskCompletionSource<bool>();
            internal DeferredLease(Action closing){this.closing=closing;}
            public string ArchiveId=>new string('a',32);public IAssetService Assets=>null;public ISceneAssetService Scenes=>null;
            internal int Calls;
            public Task CloseAsync(){Calls++;closing();return completion.Task;}
            internal void Complete()=>completion.TrySetResult(true);
        }

        [UnityTest,Timeout(15000)]
        public IEnumerator FailedAppShutdownRetainsMediaAndAllowsOneExplicitRetry()
        {
            var contract=typeof(IAppShutdown);
            var navigation=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("AstralOath.Client.FoundationDemo.StartupNavigation")).First(t=>t!=null);
            var owner=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(navigation);
            const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
            var type=typeof(BattleOnlineLaunch);var returning=type.GetField("Returning",flags);var exited=type.GetField("Exited",flags);var handle=type.GetField("sceneHandle",flags);
            Assert.That(handle.GetValue(null),Is.Null);Assert.That(BattleOnlineLaunch.IsActive,Is.False);
            var previousReturning=returning.GetValue(null);var previousExited=exited.GetValue(null);var scene=new RetryScene();bool released=false;
            using var work=new CancellationTokenSource();using var scope=new BindingScope(default);
            scope.Add(()=>{Assert.That(scene.Calls,Is.EqualTo(2));released=true;});var lease=new DeferredLease(()=>Assert.That(released,Is.True));
            navigation.GetField("navigationWork",Members).SetValue(owner,work);navigation.GetField("replayScope",Members).SetValue(owner,scope);navigation.GetField("replayLease",Members).SetValue(owner,lease);
            var shutdown=contract.GetMethod("ShutdownAsync");
            try
            {
                returning.SetValue(null,null);exited.SetValue(null,null);handle.SetValue(null,scene);
                var failed=(Task)shutdown.Invoke(owner,null);yield return Until(()=>failed.IsCompleted,"Failed unload did not reach the application owner.");
                Assert.That(failed.IsFaulted,Is.True);var observed=failed.Exception;Assert.That(released,Is.False);Assert.That(lease.Calls,Is.Zero);Assert.That(handle.GetValue(null),Is.SameAs(scene));
                var retry=(Task)shutdown.Invoke(owner,null);Assert.That(retry,Is.Not.SameAs(failed),"A faulted shutdown must not permanently poison the next explicit close request.");
                yield return Until(()=>lease.Calls==1,"Explicit retry did not reattempt the retained native unload.");
                lease.Complete();yield return Await(retry);Assert.That(scene.Calls,Is.EqualTo(2));Assert.That(released,Is.True);Assert.That(shutdown.Invoke(owner,null),Is.SameAs(retry));
            }
            finally{lease.Complete();returning.SetValue(null,previousReturning);exited.SetValue(null,previousExited);handle.SetValue(null,null);}
        }

        [UnityTest,Timeout(15000)]
        public IEnumerator FailedQuitRestoresTheVisibleRootWithoutDisposingItsContent()
        {
            var root=new GameObject("QuitReview");var visible=new GameObject("VisibleReview");using var services=new ServiceRegistry(default);
            services.AddBorrowed<IAppShutdown>(new FailedShutdown());
            var bootstrap=root.AddComponent<FoundationBootstrap>();bootstrap.enabled=false;
            typeof(FoundationBootstrap).GetField("viewRoot",Members).SetValue(bootstrap,visible.transform);
            typeof(FoundationBootstrap).GetField("sessionServices",Members).SetValue(bootstrap,services);
            try
            {
                LogAssert.Expect(LogType.Exception,new System.Text.RegularExpressions.Regex("fixture shutdown failed"));
                var quit=(Task)typeof(FoundationBootstrap).GetMethod("FinishQuitAsync",Members).Invoke(bootstrap,null);yield return Await(quit);
                Assert.That(visible.activeSelf,Is.True,"A failed quit left the game invisible even though its content owner was retained.");
                Assert.That(services.Get<IAppShutdown>(),Is.Not.Null);
            }
            finally{Object.Destroy(root);Object.Destroy(visible);}
            yield return null;
        }

        private sealed class FailedShutdown:IAppShutdown
        {
            public Task ShutdownAsync()=>Task.FromException(new InvalidOperationException("fixture shutdown failed"));
        }

        private BattleRecordsBinder Binder(BattleRecords view,BattleRecordApi api,Func<Task> back,Func<JObject,string,CancellationToken,Task> play,Func<string,bool> available,GameToastBinder toast=null)=>
            new BattleRecordsBinder(view,api,locale,null,(result,owner)=>
            {
                var assets=AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstrOaOnlTransit4EDB.asset");
                IDisposable panel=null;
                panel=BattlePartyStats.OpenRecord(view.Root.transform,assets,result,global::AstralOath.Editor.TestCharacterArt.Thumb,()=>panel.Dispose());
                owner.Add(panel.Dispose);
                return Task.CompletedTask;
            },back,play,available,global::AstralOath.Editor.TestCharacterArt.Open(view.Root),
                AssetDatabase.LoadAssetAtPath<ArenaDraftArt>("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset"),toast);
        private static BindingMap ResultPage(BindingMap map)=>map.GetComponentsInChildren<BindingMap>().SingleOrDefault(m=>m.name=="BattleResult");
        private static BindingMap[] Rows(BindingMap root)=>root.Require<ScrollRect>("list").content.Cast<Transform>().Where(t=>t.gameObject.activeSelf&&t.gameObject!=root.Require<GameObject>("row")).Select(t=>t.GetComponent<BindingMap>()).Where(m=>m).ToArray();
        private BindingMap RowFor(BindingMap root,string id)=>Rows(root).Single(m=>m.Require<GameText>("number").text.EndsWith(records.OfType<JObject>().Single(r=>(string)r["id"]==id)["number"].ToString(),StringComparison.Ordinal));
        private static void Click(BindingMap map,string key){var button=map.Require<GameButton>(key);Assert.That(button.isActiveAndEnabled&&button.IsInteractable(),Is.True,"Real button is not available: "+key);button.onClick.Invoke();}
        private static IEnumerator Await(Task task){yield return Until(()=>task.IsCompleted,"Async request/transition did not complete.");task.GetAwaiter().GetResult();}
        private static IEnumerator Until(Func<bool> predicate,string failure){double end=Time.realtimeSinceStartupAsDouble+12;while(!predicate()&&Time.realtimeSinceStartupAsDouble<end)yield return null;Assert.That(predicate(),Is.True,failure);}
        private static void AssertReadOnly(Peer peer){Assert.That(peer.Requests,Is.Not.Empty);Assert.That(peer.Requests.All(r=>r.Method=="GET"&&r.Authenticated),Is.True,"Every record request must be authenticated and read-only.");Assert.That(peer.Errors,Is.Empty);}

        private sealed class Stage:IDisposable
        {
            internal readonly GameObject Root;
            private readonly GameObject cameraRoot;
            private readonly Camera camera;
            private readonly Canvas canvas;
            internal Stage(){cameraRoot=new GameObject("RecordCamera",typeof(Camera));camera=cameraRoot.GetComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.015f,.025f,.04f);camera.cullingMask=1<<30;camera.orthographic=true;
                Root=new GameObject("RecordReview",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));Root.layer=30;canvas=Root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=2;canvas.scaleFactor=1200f/1080f;}
            internal GameObject Create(string path){var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);Assert.That(prefab,Is.Not.Null);var go=Object.Instantiate(prefab,Root.transform,false);foreach(var t in go.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;return go;}
            internal void Capture(string directory,string name,int width=2464,int height=1200,bool mock=false){
                float previousScale=canvas.scaleFactor;
                canvas.scaleFactor=height/1080f;var target=RenderTexture.GetTemporary(width,height,24);var image=new Texture2D(width,height,TextureFormat.RGB24,false);var old=camera.targetTexture;var active=RenderTexture.active;float aspect=camera.aspect;
                try{foreach(var node in Root.GetComponentsInChildren<Transform>(true))node.gameObject.layer=30;camera.targetTexture=target;camera.aspect=(float)width/height;Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply(false,false);File.WriteAllBytes(Path.Combine(directory,name+".png"),image.EncodeToPNG());File.WriteAllText(Path.Combine(directory,name+".json"),JsonConvert.SerializeObject(new{width,height,source=mock?"actual prefab/binder with controlled lineup over exported SQL record":"actual prefab/binder with exported SQL record data",nativeFullBattle=false,utc=DateTime.UtcNow}));}
                finally{camera.targetTexture=old;camera.aspect=aspect;canvas.scaleFactor=previousScale;RenderTexture.active=active;RenderTexture.ReleaseTemporary(target);Object.Destroy(image);}}
            public void Dispose(){if(camera)camera.targetTexture=null;if(Root)Object.Destroy(Root);if(cameraRoot)Object.Destroy(cameraRoot);}
        }

        private sealed class Request
        {
            internal string Method,Target;internal bool Authenticated;
        }
        private sealed class Peer:IDisposable
        {
            private readonly TcpListener listener;private readonly CancellationTokenSource lifetime=new CancellationTokenSource();private readonly Task accept;
            private readonly List<Task> clients=new List<Task>();private readonly JArray rows,frames;private readonly JObject result;
            private readonly TaskCompletionSource<bool> released=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal readonly ConcurrentQueue<Request> Requests=new ConcurrentQueue<Request>();internal readonly ConcurrentQueue<string> Errors=new ConcurrentQueue<string>();
            internal readonly Uri Endpoint;internal volatile bool Block,Overlong;
            internal void SetMode(string mode) => result["record"]["mode"]=mode;
            internal Peer(JArray rows,JObject detail,JArray frames){this.rows=(JArray)rows.DeepClone();this.result=(JObject)detail.DeepClone();this.frames=(JArray)frames.DeepClone();listener=new TcpListener(IPAddress.Loopback,0);listener.Start();Endpoint=new Uri("http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port);accept=Task.Run(Accept);}
            private async Task Accept(){try{while(!lifetime.IsCancellationRequested){var client=await listener.AcceptTcpClientAsync();lock(clients)clients.Add(Serve(client));}}catch(Exception e)when(lifetime.IsCancellationRequested&&(e is SocketException||e is ObjectDisposedException)){} }
            private async Task Serve(TcpClient client){using(client)try{using var stream=client.GetStream();using var reader=new StreamReader(stream,Encoding.ASCII,false,1024,true);string line=await reader.ReadLineAsync();if(line==null)return;var parts=line.Split(' ');bool auth=false;int headerSize=0;while(!string.IsNullOrEmpty(line=await reader.ReadLineAsync())){headerSize+=line.Length;if(headerSize>16384)throw new InvalidDataException("Fixture header too large.");if(line=="Authorization: Bearer fixture-only-not-a-session")auth=true;}
                    var request=new Request{Method=parts[0],Target=parts[1],Authenticated=auth};Requests.Enqueue(request);
                    if(Block){var delay=Task.Delay(Timeout.Infinite,lifetime.Token);await Task.WhenAny(released.Task,delay);lifetime.Token.ThrowIfCancellationRequested();}
                    var uri=new Uri(Endpoint,request.Target);JObject body;
                    if(uri.AbsolutePath.EndsWith("/replay",StringComparison.Ordinal)){int after=int.Parse(Query(uri,"after"),CultureInfo.InvariantCulture);var page=frames.OfType<JObject>().Where(f=>(int)f["index"]>after).Take(7).Select(f=>f.DeepClone()).ToArray();bool more=page.Length>0&&(int)page.Last()["index"]<(int)frames.Last()["index"];body=new JObject{["steps"]=new JArray(page),["nextCursor"]=more?page.Last()["index"].DeepClone():JValue.CreateNull()};}
                    else if(uri.AbsolutePath=="/api/battle-records"){string before=Query(uri,"before");var page=rows.OfType<JObject>().Where(r=>before==null||ulong.Parse((string)r["id"],CultureInfo.InvariantCulture)<ulong.Parse(before,CultureInfo.InvariantCulture)).Take(Overlong?21:20).Select(r=>r.DeepClone()).ToArray();bool more=page.Length==20&&rows.OfType<JObject>().Any(r=>ulong.Parse((string)r["id"],CultureInfo.InvariantCulture)<ulong.Parse((string)page.Last()["id"],CultureInfo.InvariantCulture));body=new JObject{["records"]=new JArray(page),["nextCursor"]=more?page.Last()["id"].DeepClone():JValue.CreateNull()};}
                    else body=(JObject)result.DeepClone();
                    byte[] payload=Encoding.UTF8.GetBytes(body.ToString(Formatting.None));string status=request.Method=="GET"&&auth?"200 OK":"405 Method Not Allowed";byte[] header=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: "+payload.Length+"\r\nConnection: close\r\n\r\n");await stream.WriteAsync(header,0,header.Length,lifetime.Token);await stream.WriteAsync(payload,0,payload.Length,lifetime.Token);
                }catch(Exception e)when(e is IOException||e is SocketException||e is OperationCanceledException||e is ObjectDisposedException){if(!Block&&!lifetime.IsCancellationRequested)Errors.Enqueue(e.GetType().Name);}
                catch(Exception e){Errors.Enqueue(e.GetType().Name+": "+e.Message);}}
            private static string Query(Uri uri,string key){foreach(string pair in uri.Query.TrimStart('?').Split('&')){var parts=pair.Split(new[]{'='},2);if(parts[0]==key)return parts.Length==2?Uri.UnescapeDataString(parts[1]):"";}return null;}
            internal void Unblock()=>released.TrySetResult(true);
            public void Dispose(){lifetime.Cancel();released.TrySetResult(true);listener.Stop();try{accept.GetAwaiter().GetResult();Task[] snapshot;lock(clients)snapshot=clients.ToArray();if(!Task.WaitAll(snapshot,2000))throw new TimeoutException("Loopback fixture did not release its owned clients.");}finally{lifetime.Dispose();}}
        }
    }
}
#endif
