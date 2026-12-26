#if UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class ArtifactCapTests
    {
        [Test]
        public void LegacyPlayerCanReadArtifactSpritesWithoutNameMappingsButRejectsMismatchedArt()
        {
            const string folder = "Assets/Game/Modules/Home/Configs/";
            var source = AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "ArtifactCatalog.json");
            var rows = JsonUtility.FromJson<AstralOath.Shared.Battle.ArtifactCatalogData>(source.text).templates;
            var original = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>(folder + "ArtifactArtCatalog.asset");
            var entries = rows.Select(row => original.Find(row.id)).ToArray();
            var portraits = entries.Select(entry => entry.portrait).ToArray();
            var cards = entries.Select(entry => entry.card).ToArray();
            var icons = entries.Select(entry => entry.combatIcon).ToArray();
            var field = typeof(SourceAssetKey).GetField("names",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var saved = field.GetValue(null);
            var copy = ScriptableObject.CreateInstance<ArtifactArtCatalog>();
            try
            {
                // 模拟旧母包没有随热更发布的新贴图名称映射。
                field.SetValue(null, new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal));
                copy.Configure(source, portraits, cards, icons);
                Assert.That(copy.Catalog.Templates.Count, Is.GreaterThanOrEqualTo(156));
                foreach (var row in rows) Assert.That(copy.Find(row.id).template.Id, Is.EqualTo(row.id));
                foreach (var art in new[] { portraits, cards, icons })
                {
                    var first = art[0];
                    art[0] = art[1];
                    Assert.Throws<InvalidOperationException>(() => copy.Configure(source, portraits, cards, icons));
                    art[0] = first;
                }
            }
            finally
            {
                field.SetValue(null, saved);
                Object.DestroyImmediate(copy);
            }
        }

        [UnityTest]
        public IEnumerator PendingExperienceAtFifteenBlocksFurtherXpAndRemovalReopensIt() => Run(0,0, f=>
        {
            f.Add("epicCharm");f.Add("epicCharm");f.Add("lesserCharm");f.Add("lesserCharm");
            Assert.That(f.Selected,Is.EqualTo(4));
            Assert.That(f.Page.Require<GameText>("gain").text,Is.EqualTo("+15"));
            long cost=f.Cost;
            Assert.That(f.Row("lesserCharm").interactable,Is.False);
            Assert.That(f.Row("foreign").interactable,Is.False,"A different artifact is only XP and cannot bypass the cap.");
            f.Add("lesserCharm");Assert.That(f.Selected,Is.EqualTo(4));Assert.That(f.Cost,Is.EqualTo(cost));
            f.Click("remove3");Assert.That(f.Row("lesserCharm").interactable,Is.True);
        });

        [UnityTest]
        public IEnumerator OneIndivisibleFinalMaterialMayOverflowButAnotherCannotFollow() => Run(-1,0,f=>
        {
            f.Add("lesserCharm");
            Assert.That(f.Selected,Is.EqualTo(1));
            Assert.That(f.Cost,Is.EqualTo(f.Art.Catalog.EnhancementCost(f.Art.Catalog.CharmExperience("lesserCharm"))));
            Assert.That(f.Row("lesserCharm").interactable,Is.False);
            f.Add("lesserCharm");Assert.That(f.Selected,Is.EqualTo(1));
        });

        [UnityTest]
        public IEnumerator FullExperienceStillAllowsBottleAndRemovingItCannotSubmitWaste() => Run(15,0,f=>
        {
            Assert.That(f.Row("lesserCharm").interactable,Is.False);
            Assert.That(f.Row("bottle").interactable,Is.True);
            f.Add("bottle");f.AssertCapEighteen();
            Assert.That(f.Row("lesserCharm").interactable,Is.True);
            f.Add("lesserCharm");Assert.That(f.Selected,Is.EqualTo(2));
            f.Click("remove0");
            Assert.That(f.Page.Require<Image>("capArrow").enabled, Is.False);
            Assert.That(f.Page.Require<GameText>("capGain").text, Is.Empty);
            Assert.That(f.Page.Require<GameButton>("submit").interactable,Is.False,
                "Removing a preceding breakthrough cannot make an already-full pure-XP recipe submittable.");
            f.Click("submit");Assert.That(f.Requests,Is.Zero);
        });

        [UnityTest]
        public IEnumerator SameTemplateCopyAtFullExperienceStillRaisesTheCapAndCreatesRoom() => Run(15,0,f=>
        {
            Assert.That(f.Row("copy").interactable,Is.True);
            f.Add("copy");
            f.AssertCapEighteen();
            Assert.That(f.Row("lesserCharm").interactable,Is.True);
            f.Add("lesserCharm");Assert.That(f.Selected,Is.EqualTo(2));
        });

        [UnityTest]
        public IEnumerator FullThirtyWithFiveBreaksCannotSelectAnyMoreXp() => Run(30,5,f=>
        {
            Assert.That(f.Entry.interactable,Is.False,"The existing full+30 entry already blocks enhancement.");
            Assert.That(f.Page.gameObject.activeInHierarchy,Is.False);
            f.Entry.onClick.Invoke();
            Assert.That(f.Page.gameObject.activeInHierarchy,Is.False);
            Assert.That(f.Requests,Is.Zero);
        });

        private static IEnumerator Run(int experienceLevel,int breaks,Action<Fixture> exercise)
        {
            using var f=new Fixture();
            var open=f.Open(experienceLevel,breaks);
            while(!open.IsCompleted)yield return null;
            open.GetAwaiter().GetResult();
            yield return null;Canvas.ForceUpdateCanvases();
            exercise(f);
        }

        private sealed class Assets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope owner) where T:Object=>Task.FromResult(
                AssetDatabase.LoadAssetAtPath<T>(address==HeroInventory.Address
                    ? "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"
                    : "Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"));
        }

        private sealed class Fixture : IDisposable
        {
            private readonly BindingScope scope=new BindingScope(default);
            private readonly GameObject canvas=new GameObject("ArtifactCapFixture",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            private ArtifactInventoryApi api;
            public ArtifactArtCatalog Art;
            private ILocaleService locale;
            public BindingMap Page;
            public GameButton Entry;
            public int Requests;
            public int Selected=>Enumerable.Range(0,20).Count(i=>Page.Require<Image>("material"+i).enabled);
            public long Cost=>long.Parse(Page.Require<GameText>("cost").text,NumberStyles.AllowThousands,CultureInfo.InvariantCulture);
            public async Task Open(int experienceLevel,int breaks)
            {
                canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
                var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
                Art=AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
                var template=Art.Catalog.Templates.First(t=>t.CanUseBottle);
                var foreign=Art.Catalog.Templates.First(t=>t.Stars==3);
                int experience=experienceLevel<0?Art.Catalog.ExperienceForLevel(15)-1:Art.Catalog.ExperienceForLevel(experienceLevel);
                var account=new HeroInventorySnapshot {capacity=1000,used=1,heroes=new[]{new HeroInventoryItem
                    {instanceId="hero",templateId="c1001",level=1,stars=3}}};
                var inventory=new ArtifactInventorySnapshot {capacity=400,used=3,
                    materials=new ArtifactInventoryMaterials {gold=10000000,epicCharm=10,greaterCharm=10,lesserCharm=10,bottle=2},
                    artifacts=new[]{new ArtifactInventoryItem {instanceId="target",templateId=template.Id,experience=experience,
                        limitBreaks=breaks,level=Art.Catalog.LevelForExperience(experience,breaks)},
                        new ArtifactInventoryItem {instanceId="copy",templateId=template.Id},
                        new ArtifactInventoryItem {instanceId="foreign",templateId=foreign.Id}}};
                Task<string> NoNetwork(CancellationToken token)
                {Requests++;return Task.FromException<string>(new System.IO.IOException("Unexpected artifact request in a local UI cap fixture."));}
                api=new ArtifactInventoryApi(new Uri("http://artifact-cap.invalid"),NoNetwork,scope.Token);
                var assets=new Assets();var registry=new UIViewRegistry();registry.Register<HeroInventory>();
                var view=await registry.CreateAsync<HeroInventory>(assets,canvas.transform,scope);
                locale=await ArenaLabels.LoadAsync(assets,scope,"zh-Hans","ja");
                var heroArt=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                var binder=new HeroInventoryBinder(view, heroArt, global::AstralOath.Editor.TestCharacterArt.Open(view.Root),locale,_=>Task.FromResult(account),()=>Task.CompletedTask,
                    Art,api,fetchArtifacts:_=>Task.FromResult(inventory));
                await binder.OpenAsync(false,scope,account,inventory);
                var root=view.Root.GetComponent<BindingMap>();
                root.Require<GameButton>("tabArtifacts").onClick.Invoke();
                var rows=root.Require<ScrollRect>("artifactItems").content.Cast<Transform>()
                    .Where(t=>t.gameObject.activeSelf && t.name==NodeLabel.Format("target")).ToArray();
                Assert.That(rows,Has.Length.EqualTo(1));
                rows[0].GetComponent<BindingMap>().Require<GameButton>("artifactCardButton").onClick.Invoke();
                Entry=root.Require<GameButton>("artifactAction_enhance");
                Entry.onClick.Invoke();
                Page=root.Require<BindingMap>("artifactEnhancement");
                if(experienceLevel==30 && breaks==5)return;
                Assert.That(Page.gameObject.activeInHierarchy,Is.True);
                Canvas.ForceUpdateCanvases();
            }
            public GameButton Row(string id)=>Page.Require<ScrollRect>("candidates").content.Cast<Transform>()
                .Where(t=>t.gameObject.activeSelf && t.name==NodeLabel.Format(id)).Single()
                .GetComponent<BindingMap>().Require<GameButton>("artifactCardButton");
            public void Add(string id)=>Row(id).onClick.Invoke();
            public void Click(string key)=>Page.Require<GameButton>(key).onClick.Invoke();
            public void AssertCapEighteen()
            {
                Assert.That(Page.Require<GameText>("cap").text,Is.EqualTo("15"));
                // 增量箭头由独立图片显示，数字标签不应再带一个文本箭头。
                var arrow = Page.Require<Image>("capArrow");
                Assert.That(arrow.isActiveAndEnabled, Is.True);
                Assert.That(arrow.sprite, Is.Not.Null);
                Assert.That(Page.Require<GameText>("capGain").text, Is.EqualTo("3"));
            }
            public void Dispose(){scope.Dispose();api?.Dispose();Object.DestroyImmediate(canvas);}
        }
    }
}
#endif
