#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed partial class HeroInventoryOnlineTests
    {
        // 无参数，返回 void。使用实装英雄图集中的星图，核查每根连线的两端和每颗星都有接点。
        [Test]
        public void AwakeningConstellationsConnectBothEndsToStars()
        {
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var signs = art.constellations.signs;
            Assert.That(signs.Length, Is.EqualTo(12));
            foreach (var sign in signs)
            {
                var stars = sign.points.Select(p => new Vector2(p.x, p.y)).ToArray();
                var tips = sign.edges.SelectMany(e => new[] { new Vector2(e.x, e.y), new Vector2(e.x + e.dx, e.y + e.dy) }).ToArray();
                Assert.That(stars.Length, Is.EqualTo(12), sign.sign);
                // 小星直径 28，导出坐标保留三位小数，端点允许 1 个源像素的贴边余量。
                foreach (var tip in tips)
                    Assert.That(stars.Min(p => Vector2.Distance(p, tip)), Is.LessThanOrEqualTo(15f), sign.sign + " end " + tip);
                foreach (var star in stars)
                    Assert.That(tips.Min(p => Vector2.Distance(p, star)), Is.LessThanOrEqualTo(15f), sign.sign + " star " + star);
            }
        }

        sealed class TrainingAudio : Core.IAssetService
        {
            public Task<T> LoadAsync<T>(string address,Core.BindingScope owner) where T : UnityEngine.Object
            {
                owner.Token.ThrowIfCancellationRequested();
                Assert.That(address,Is.EqualTo("ui/audio/leveljac1095"));
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(
                    "Assets/Game/Modules/Home/Res/Sounds/LevelVoices/LevelJaC1095.ogg"));
            }
        }

        sealed class TrainingReply : HttpMessageHandler
        {
            public readonly TaskCompletionSource<bool> PageRead = new();
            public readonly TaskCompletionSource<bool> LevelReply = new();
            public int Reads, Writes;
            public HeroGrowthCommand LastCommand;
            public readonly HeroGrowthState State = new HeroGrowthState
            {
                instanceId="training", heroId="c1095", level=49, stars=5, levelCap=50, gold=700000,
                starLevelCaps=new[]{15,20,30,40,50,60},
                levels=new[]{new HeroGrowthLevel{ level=49,xp=5500 }},
                promotion=new HeroGrowthPromotion{ itemId="ma_elemental_3",quantity=20,gold=200000 },
                items=new[]{
                    new HeroGrowthItem{ itemId="ma_m8011",action="level",icon="icon_ma_m8011",quantity=1,value=5500,gold=600 },
                    new HeroGrowthItem{ itemId="ma_elemental_3",action="promote",icon="ma_elemental_3",quantity=20,rarity=4 }},
                awakeningSteps=Array.Empty<HeroGrowthAwakening>(), skills=Array.Empty<HeroGrowthSkill>()
            };

            // request（HttpRequestMessage）为养成读写，token（CancellationToken）管理取消。
            // 返回 Task<HttpResponseMessage>，完成时给出测试快照，保留最后一次提交供核对。
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                if(request.Method==HttpMethod.Post)
                {
                    var command=JsonUtility.FromJson<HeroGrowthCommand>(await request.Content.ReadAsStringAsync());
                    LastCommand=command;
                    if(++Writes==1 && command.action=="level"){await LevelReply.Task;State.level=50;}
                    else if(State.level==State.levelCap && command.action=="promote"){State.stars=6;State.levelCap=60;}
                    else return new HttpResponseMessage(HttpStatusCode.Conflict);
                }
                else if(++Reads==2)await PageRead.Task;
                token.ThrowIfCancellationRequested();
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonUtility.ToJson(State))};
            }
        }

        // 无参数。返回 IEnumerator，检查五星升星预览的混合抵扣和实际发出的材料清单。
        [UnityTest,Timeout(30000)]
        public IEnumerator PromotionUsesOnlyTheMissingBlooms()
        {
            using var scope=new Core.BindingScope(CancellationToken.None);
            using var api=new HeroInventoryApi(new Uri("http://127.0.0.1:1"),_=>Task.FromResult("test"),scope.Token);
            var wire=new TrainingReply();
            wire.PageRead.TrySetResult(true);
            var state=wire.State;
            state.level=50;
            state.promotion.gold=150000;
            state.items=new[]
            {
                new HeroGrowthItem{itemId="ma_elemental_1",name="下级精灵之花",icon="ma_elemental_1",action="promote",rarity=2,quantity=17},
                new HeroGrowthItem{itemId="ma_elemental_2",name="上级精灵之花",icon="ma_elemental_2",action="promote",rarity=3,quantity=7},
                new HeroGrowthItem{itemId="ma_elemental_3",name="最上级精灵之花",icon="ma_elemental_3",action="promote",rarity=4,quantity=18}
            };
            var field=typeof(HeroInventoryApi).GetField("http",BindingFlags.Instance|BindingFlags.NonPublic);
            ((HttpClient)field.GetValue(api)).Dispose();
            field.SetValue(api,new HttpClient(wire));
            var owned=new HeroInventoryItem{instanceId=state.instanceId,templateId=state.heroId,level=50,stars=5};
            var open=OpenArtifactWindow(true,scope,api,null,null,
                initialHeroes:new HeroInventorySnapshot{heroes=new[]{owned},used=1,capacity=100});
            yield return Wait(()=>open.IsCompleted,"Hero window");
            var roster=open.GetAwaiter().GetResult();
            var growth=roster.Require<BindingMap>("growth");
            Click(roster,"growthHeroTab");
            yield return Wait(()=>roster.Require<GameText>("heroGrowthXp").text.Length>0,"Overview");
            Click(roster,"growthOpenlevel");
            yield return Wait(()=>growth.Require<GameObject>("promote").activeInHierarchy &&
                growth.Require<GameObject>("page").GetComponent<CanvasGroup>().alpha>=.999f,"Promotion");
            yield return new WaitForSecondsRealtime(.6f);
            yield return Capture("BloomOffer",2464,1200);
            Assert.That(wire.Writes,Is.Zero);
            Assert.That(growth.Require<GameButton>("submit").IsInteractable(),Is.True,"18 朵最上级、7 朵上级和 15 朵下级足够升星");
            Assert.That(growth.Require<GameText>("promotionCost").text,Does.EndWith("20/20"));
            Assert.That(growth.Require<GameText>("stock0").text,Is.EqualTo("2(-15)"));
            Assert.That(growth.Require<GameText>("stock1").text,Is.EqualTo("0(-7)"));
            Assert.That(growth.Require<GameText>("stock2").text,Is.EqualTo("0(-18)"));
            Click(growth,"row0");
            Assert.That(growth.Require<GameText>("promotionCost").text,Does.EndWith("20/20"));
            Click(growth,"submit");
            yield return Wait(()=>wire.Writes==1,"Promotion request");
            Assert.That(wire.LastCommand.action,Is.EqualTo("promote"));
            Assert.That(wire.LastCommand.itemId,Is.EqualTo("ma_elemental_3"));
            Assert.That(wire.LastCommand.materials.Select(m=>m.itemId+"="+m.quantity),Is.EquivalentTo(
                new[]{"ma_elemental_1=15","ma_elemental_2=7","ma_elemental_3=18"}));
            yield return Wait(()=>owned.stars==6,"Promotion result");
        }

        [UnityTest,Timeout(30000)]
        public IEnumerator TrainingWaitsForContentThenOffersPromotionAndReturnsToTheRoster()
        {
            using var scope=new Core.BindingScope(CancellationToken.None);
            using var api=new HeroInventoryApi(new Uri("http://127.0.0.1:1"),_=>Task.FromResult("test"),scope.Token);
            var wire=new TrainingReply();
            var field=typeof(HeroInventoryApi).GetField("http",BindingFlags.Instance|BindingFlags.NonPublic);
            ((HttpClient)field.GetValue(api)).Dispose();
            field.SetValue(api,new HttpClient(wire));
            var owned=new HeroInventoryItem{instanceId=wire.State.instanceId,templateId=wire.State.heroId,level=49,stars=5};
            HeroInventoryBinder binder=null;
            var open=OpenArtifactWindow(true,scope,api,null,null,
                initialHeroes:new HeroInventorySnapshot{heroes=new[]{owned},used=1,capacity=100},
                onCreated:inventory=>{binder=inventory;binder.LevelVoiceAssets=new TrainingAudio();});
            UiAudioPlayback Voice()=>(UiAudioPlayback)typeof(HeroInventoryBinder)
                .GetField("levelPlayback",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(binder);
            yield return Wait(()=>open.IsCompleted,"Hero window");
            var roster=open.GetAwaiter().GetResult();
            var growth=roster.Require<BindingMap>("growth");
            GameObject Panel(string key)=>growth.Require<GameObject>(key);
            IEnumerator Settled(string key)=>Wait(()=>Panel(key).activeInHierarchy &&
                Panel(key).GetComponent<CanvasGroup>()?.alpha>=.999f,key);
            Click(roster,"growthHeroTab");
            yield return Wait(()=>roster.Require<GameText>("heroGrowthXp").text.Length>0,"Overview");
            Assert.That(growth.Require<GameButton>("back").FeedbackSound,Is.EqualTo(GameUiFeedback.Sound.PageBack));
            Assert.That(growth.Require<GameButton>("skillDetails").FeedbackSound,Is.EqualTo(GameUiFeedback.Sound.Confirm));
            Click(roster,"growthOpenlevel");
            yield return new WaitForSecondsRealtime(.09f);
            var page=Panel("page");
            float entering=page.activeSelf?page.GetComponent<CanvasGroup>()?.alpha??1:0;
            wire.PageRead.TrySetResult(true);
            Assert.That(entering,Is.Zero,"Do not fade in an empty stage while awaiting the quote.");
            yield return Settled("page");
            var face=growth.Require<BindingMap>("chosenFace0").Require<UnityEngine.UI.Image>("frame");
            int LightCount()=>face.GetComponentsInChildren<UnityEngine.UI.RawImage>(true).Count(x=>x.enabled);
            int idle=LightCount();
            Click(growth,"autofill");
            Assert.That(LightCount(),Is.GreaterThan(idle),"Auto-fill lights the chosen penguin.");
            yield return Wait(()=>LightCount()==idle,"Selection effect clears");
            Click(growth,"submit");
            Assert.That(LightCount(),Is.GreaterThan(idle),"Light the offering immediately while waiting for the receipt.");
            Assert.That(owned.level,Is.EqualTo(49));
            Assert.That(Panel("result").activeSelf,Is.False);
            Assert.That(Voice(),Is.Null);
            wire.LevelReply.TrySetResult(true);
            yield return Settled("result");
            Assert.That(LightCount(),Is.EqualTo(idle));
            Assert.That(Voice(),Is.Not.Null);
            Assert.That(Voice().GetComponent<AudioSource>().clip.name,Is.EqualTo("LevelJaC1095"));
            Click(growth,"closeResult");
            yield return Wait(()=>!Panel("result").activeSelf,"Close level result");
            Assert.That(Voice(),Is.Null);
            Assert.That(Panel("penguins").activeInHierarchy,Is.True);
            Assert.That(growth.Require<GameButton>("submit").gameObject.activeInHierarchy,Is.False);
            Click(growth,"autofill");
            yield return Wait(()=>Panel("promote").activeInHierarchy &&
                growth.Require<GameButton>("submit").IsInteractable(),"Promotion quote");
            Assert.That(wire.Writes,Is.EqualTo(1),"Opening promotion must not spend flowers.");
            Assert.That(Panel("training").transform.Find("TrainingShade").gameObject.activeInHierarchy,Is.True);
            Click(growth,"submit");
            Assert.That(growth.Require<GameButton>("submit").IsInteractable(),Is.False);
            yield return Settled("result");
            Assert.That(wire.Writes,Is.EqualTo(2));
            Assert.That(Voice(),Is.Null,"No level line for a flower promotion.");
            Assert.That(page.activeSelf,Is.False,"The roster sits behind the promotion result.");
            Click(growth,"closeResult");
            yield return Wait(()=>!Panel("result").activeSelf,"Close promotion result");
            Assert.That(owned.stars,Is.EqualTo(6));
            Assert.That(roster.Require<GameObject>("growthOverview").activeInHierarchy,Is.True);
        }
    }

    public sealed class HeroGrowthPresentationTests
    {
        // tier、required、covered（int）分别为目标档、需求量、预计可抵整朵数。low、mid、top（long）为三档持有量。
        // usedLow、usedMid、usedTop（int）为预期消耗。无返回值，验证预览只抵扣整朵，且不会反向兑换。
        [TestCase(3,20,19,4,4,19,0,0,19)]
        [TestCase(3,20,19,499,0,0,475,0,0)]
        [TestCase(3,20,20,500,0,0,500,0,0)]
        [TestCase(3,20,20,500,100,0,0,100,0)]
        [TestCase(3,20,20,500,100,long.MaxValue,0,0,20)]
        [TestCase(2,16,16,80,0,7,80,0,0)]
        [TestCase(1,12,11,11,100,30,11,0,0)]
        public void BloomPreviewKeepsRemainders(int tier,int required,int covered,long low,long mid,long top,
            int usedLow,int usedMid,int usedTop)
        {
            var state=new HeroGrowthState
            {
                promotion=new HeroGrowthPromotion{itemId="ma_elemental_"+tier,quantity=required},
                items=new[]{low,mid,top}.Select((count,i)=>new HeroGrowthItem
                    {itemId="ma_elemental_"+(i+1),action="promote",quantity=count}).ToArray()
            };
            Assert.That(HeroGrowthSelection.BloomOffer(state,out var costs),Is.EqualTo(covered));
            Assert.That(state.items.Select(item=>costs.TryGetValue(item.itemId,out var used)?used:0),
                Is.EqualTo(new[]{usedLow,usedMid,usedTop}));
        }

        [Test]
        public void GrowthSectionsAreAvailableOnTheOwnedHeroPrefab()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var owner=root.GetComponent<BindingMap>();
            foreach (var key in new[] { "growthHeroTab","growthEquipmentTab","growthOpenlevel","growthOpenawakening","growthOpenskill","growthOpenimprint" })
                Assert.That(owner.Require<GameButton>(key), Is.Not.Null, key);
            var bindings=owner.Require<BindingMap>("growth");
            Assert.That(bindings.Require<GameButton>("submit"),Is.Not.Null);
            Assert.That(bindings.Require<GameObject>("page").activeSelf, Is.False);
            Assert.That(bindings.Require<GameObject>("imprintModal").activeSelf, Is.False);
            Assert.That(bindings.Require<GameButton>("awakenSubmit"),Is.Not.Null);
            foreach(var key in new[]{"promote","potionPrelude"})
            {
                var socket=bindings.Require<GameObject>(key).GetComponentsInChildren<BindingMap>(true)
                    .Single(m=>global::AstralOath.Editor.AssetNamePaths.Original(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(m.gameObject)).EndsWith("/PromotionOffering.prefab"));
                var images=socket.GetComponentsInChildren<UnityEngine.UI.Image>(true);
                foreach(var rect in socket.GetComponentsInChildren<RectTransform>(true))
                    Assert.That(float.IsFinite(rect.anchoredPosition.x) && float.IsFinite(rect.sizeDelta.x),Is.True,rect.name);
                Assert.That(images.Count(i=>i.sprite && global::AstralOath.Client.Common.SourceAssetKey.Of(i.sprite)=="upgrade_jewel"),Is.EqualTo(8));
                Assert.That(images.Count(i=>i.sprite && global::AstralOath.Client.Common.SourceAssetKey.Of(i.sprite)=="upgrade_bar_deco"),Is.EqualTo(2));
                Assert.That(images.Any(i=>i.sprite && global::AstralOath.Client.Common.SourceAssetKey.Of(i.sprite)=="upgrade_halo"),Is.True);
                Assert.That(images.Any(i=>i.sprite && global::AstralOath.Client.Common.SourceAssetKey.Of(i.sprite)=="upgrade_star"),Is.True);
                Assert.That(socket.Require<UnityEngine.UI.Image>("item"),Is.SameAs(
                    bindings.Require<UnityEngine.UI.Image>(key=="promote"?"promotionIcon":"potionItem")));
                var light=socket.Require<UnityEngine.UI.RawImage>("light");
                Assert.That(light.transform.GetSiblingIndex(),Is.GreaterThan(
                    images.Single(i=>i.sprite && global::AstralOath.Client.Common.SourceAssetKey.Of(i.sprite)=="upgrade_star").transform.GetSiblingIndex()));
            }
            var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(AssetDatabase.GetAssetPath(art.growthCircle.promotionRingShader)),Does.StartWith("Assets/Game/Modules/Home/Res/"));
            Assert.That(art.growthCircle.zodiacEmitters.text,Does.Contain("particle/zodiac_star1.sct"));
            Assert.That(art.growthCircle.zodiacStar,Is.Not.Null);
            Assert.That(art.growthCircle.skeleton.text,Does.Contain("\"loop\""));
            Assert.That(art.growthCircle.page,Is.Not.Null);
            Assert.That(art.growthCircle.particleTexture,Is.Not.Null);
            Assert.That(art.constellations.signs.Select(s=>s.sign).Distinct().Count(),Is.EqualTo(12));
            foreach(var sign in art.constellations.signs)
            {
                Assert.That(sign.points.Length,Is.EqualTo(12),sign.sign);
                Assert.That(sign.points.Count(p=>p.major),Is.EqualTo(6),sign.sign);
                Assert.That(sign.edges.Length,Is.InRange(11,13),sign.sign);
            }
        }

        [Test]
        public void SpecialtyUsesOnlyTheSelectedInstancesQuoteAndNeverReusesAPaidRequest()
        {
            var hero = new HeroInventoryItem { instanceId = "one", templateId = "c1001" };
            var state = JsonUtility.FromJson<HeroGrowthState>(
                "{\"instanceId\":\"one\",\"heroId\":\"c1001\",\"specialty\":{\"targetHeroId\":\"c5001\",\"cost\":730,\"skyStones\":729}}");
            Assert.That(state.SpecialtyCommand(hero), Is.Null, "insufficient balance");
            state.specialty.skyStones = 730;
            var command = state.SpecialtyCommand(hero);
            Assert.That(command.action, Is.EqualTo("specialty"));
            Assert.That(command.expectedCost, Is.EqualTo(730));
            Assert.That(command.expectedHeroId, Is.EqualTo(hero.templateId));
            Assert.That(command.targetHeroId, Is.EqualTo("c5001"));
            Assert.That(System.Guid.TryParseExact(command.requestId, "N", out _), Is.True);
            hero.instanceId = "two";
            Assert.That(state.SpecialtyCommand(hero), Is.Null);
            hero.instanceId = "one";
            hero.templateId = "c5001";
            Assert.That(state.SpecialtyCommand(hero), Is.Null);
            state.heroId = hero.templateId;
            state.specialty = new HeroSpecialtyQuote { unlocked = true, specialized = true, targetHeroId = "c1001" };
            var free = state.SpecialtyCommand(hero);
            Assert.That(free.expectedCost, Is.Zero);
            Assert.That(free.requestId, Is.Not.EqualTo(command.requestId));
            state.specialty = null;
            Assert.That(state.SpecialtyCommand(hero), Is.Null);
        }

        sealed class SpecialtyReply : HttpMessageHandler
        {
            public HttpStatusCode Status;
            public int Posts, Reads;
            public bool Confirmed;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (request.Method == HttpMethod.Post)
                {
                    Posts++;
                    if (Status != HttpStatusCode.OK)
                        return Task.FromResult(new HttpResponseMessage(Status)
                        {
                            Content = new StringContent("{\"code\":\"specialty_quote_changed\"}")
                        });
                }
                else
                {
                    Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
                    Reads++;
                }
                Confirmed = true;
                var current = new HeroGrowthState { instanceId = "one", heroId = "c5001",
                    specialty = new HeroSpecialtyQuote { targetHeroId = "c1001", specialized = true, unlocked = true } };
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StringContent(JsonUtility.ToJson(current)) });
            }
        }

        static readonly HttpStatusCode[] SpecialtyResponses = { HttpStatusCode.OK, HttpStatusCode.RequestTimeout, HttpStatusCode.Conflict };

        [UnityTest]
        public IEnumerator SpecialtyRefreshesTheRosterAfterConfirmationWithoutRetryingPayment(
            [ValueSource(nameof(SpecialtyResponses))] HttpStatusCode status)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var wire = new SpecialtyReply { Status = status };
            using var api = new HeroInventoryApi(new Uri("http://127.0.0.1:1"), _ => Task.FromResult("test"), default);
            var client = typeof(HeroInventoryApi).GetField("http", flags);
            ((HttpClient)client.GetValue(api)).Dispose();
            client.SetValue(api, new HttpClient(wire));
            var binder = FormatterServices.GetUninitializedObject(typeof(HeroInventoryBinder));
            typeof(HeroInventoryBinder).GetField("growthApi", flags).SetValue(binder, api);
            var state = new HeroGrowthState { instanceId = "one", heroId = "c1001",
                specialty = new HeroSpecialtyQuote { targetHeroId = "c5001", cost = 1000, skyStones = 1000 } };
            var command = state.SpecialtyCommand(new HeroInventoryItem { instanceId = state.instanceId, templateId = state.heroId });
            // An early eviction alone can race the transaction and fetch the old team.
            int confirmedRefreshes = 0;
            api.GrowthChanged += () => { if (wire.Confirmed) confirmedRefreshes++; };
            var operation = (Task<HeroGrowthState>)typeof(HeroInventoryBinder).GetMethod("SubmitSpecialty", flags)
                .Invoke(binder, new object[] { state, command, CancellationToken.None });
            float deadline = Time.realtimeSinceStartup + 5f;
            while (!operation.IsCompleted)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Specialty readback did not finish.");
                yield return null;
            }
            var result = operation.GetAwaiter().GetResult();
            Assert.That(result.heroId, Is.EqualTo("c5001"));
            Assert.That(wire.Posts, Is.EqualTo(1));
            Assert.That(wire.Reads, Is.EqualTo(status == HttpStatusCode.OK ? 0 : 1));
            Assert.That(confirmedRefreshes, Is.EqualTo(1), "Refresh the roster once the committed form is known.");
        }

        [Test]
        public void PenguinPreviewUsesServerThresholdsAndNeverConsumesBeyondTheCap()
        {
            var state = new HeroGrowthState { level = 1, xp = 70, levelCap = 3,
                levels = new[]{new HeroGrowthLevel {level=1,xp=100},new HeroGrowthLevel {level=2,xp=250}} };
            Assert.That(HeroGrowthSelection.Preview(state, 40), Is.EqualTo((2,10)));
            Assert.That(HeroGrowthSelection.Preview(state, 900), Is.EqualTo((3,0)));
            var food = new[] { new HeroGrowthItem { itemId="p1",value=100,quantity=2 },
                new HeroGrowthItem { itemId="p2",value=300,quantity=1 } };
            Assert.That(HeroGrowthSelection.AutoFill(state,food).Select(x=>(x.itemId,x.quantity)),
                Is.EqualTo(new[]{("p2",1)}));
            foreach(long stock in new[]{50_000L,long.MaxValue})
            {
                var large=new[]{new HeroGrowthItem {itemId="penguin",value=49_500,quantity=stock}};
                Assert.That(HeroGrowthSelection.AutoFill(state,large).Single().quantity,Is.EqualTo(1));
            }
        }
    }
}
#endif
