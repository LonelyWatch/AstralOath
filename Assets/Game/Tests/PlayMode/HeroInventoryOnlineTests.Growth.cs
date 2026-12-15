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
    public sealed class HeroGrowthPresentationTests
    {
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
