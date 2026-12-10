#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed partial class HeroInventoryOnlineTests
    {
        [UnityTest]
        public IEnumerator ArtifactMaterialReviewCapturesTheOriginalSixStates()
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var template = art.Catalog.Templates.OrderByDescending(t => t.DescriptionAt(0).Length).First();
            var account = new HeroInventorySnapshot { heroes = new[] {
                new HeroInventoryItem { instanceId="hero-review", templateId="c1001", level=1, stars=3 } }, used=1, capacity=1000 };
            var inventory = new ArtifactInventorySnapshot { capacity=400, used=2,
                materials=new ArtifactInventoryMaterials { gold=148663236, epicCharm=8, greaterCharm=29, lesserCharm=182 },
                artifacts=new[] {
                    new ArtifactInventoryItem { instanceId="artifact-review", templateId=template.Id, heroInstanceId="hero-review" },
                    new ArtifactInventoryItem { instanceId="artifact-review-2", templateId=template.Id } } };
            using var scope = new BindingScope(CancellationToken.None);
            var url = new System.Uri("http://127.0.0.1:7728");
            Task<string> NoRequest(CancellationToken _) => throw new System.InvalidOperationException("Complete review snapshots must stay local.");
            using var artifacts = new ArtifactInventoryApi(url,NoRequest,scope.Token);
            var open = OpenArtifactMaterialReview(true,scope,artifacts,art,account,inventory);
            yield return new WaitUntil(() => open.IsCompleted);
            var page = open.GetAwaiter().GetResult();
            var popup = page.Require<BindingMap>("artifactHeroEquipment");
            Click(page,"artifactSlot");
            Assert.That(popup.Require<GameObject>("popup").activeInHierarchy,Is.True);
            var frame = popup.Require<GameObject>("popup").transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Details panel"));
            Assert.That(frame.Find(global::AstralOath.Client.Core.NodeLabel.Path("Detail lining")) == null,Is.True,"The source gradient must remain visible.");
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(frame.GetComponent<Image>().sprite),Is.EqualTo("_box_equip_0_linear"));
            yield return Capture("artifact-material-worn-skill",1478,720);
            Click(popup,"storyTab");
            yield return Capture("artifact-material-worn-story",1478,720);
            Click(popup,"popupZoom");
            Assert.That(popup.Require<GameObject>("painting").activeInHierarchy,Is.True);
            yield return Capture("artifact-material-painting",1478,720);
            Click(popup,"paintBack");
            Click(popup,"change");
            Assert.That(popup.Require<GameObject>("picker").activeInHierarchy,Is.True);
            yield return Capture("artifact-material-picker",1478,720);
            Click(popup,"capacityClick");
            Assert.That(page.Require<GameObject>("artifactCapacityNotice").activeInHierarchy,Is.True);
            yield return Capture("artifact-material-capacity",1478,720);
            Click(page,"artifactCapacityOk");
            Click(popup,"training");
            var enhancement = page.Require<BindingMap>("artifactEnhancement");
            Assert.That(enhancement.gameObject.activeInHierarchy,Is.True);
            yield return null;
            Click(VisibleRows(enhancement,"candidates")[0],"artifactCardButton");
            yield return Capture("artifact-material-enhancement",1478,720);
        }

        [UnityTest]
        public IEnumerator BagArtifactPaintingFadesOutAndReopensWithoutLosingTheNewOpening()
        {
            var art=AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var account=new HeroInventorySnapshot { heroes=new[] {
                new HeroInventoryItem { instanceId="hero",templateId="c1001",level=1,stars=3 } },used=1,capacity=100 };
            var inventory=new ArtifactInventorySnapshot { capacity=100,used=1,materials=new ArtifactInventoryMaterials(),
                artifacts=new[]{new ArtifactInventoryItem {instanceId="owned-artifact",templateId=art.Catalog.Templates.First().Id,level=1}} };
            using var scope=new BindingScope(CancellationToken.None);
            Task<string> NoRequest(CancellationToken _) => throw new System.InvalidOperationException("Expected local fixture.");
            using var api=new ArtifactInventoryApi(new System.Uri("http://127.0.0.1:7728"),NoRequest,scope.Token);
            var opening=OpenArtifactMaterialReview(false,scope,api,art,account,inventory);
            yield return new WaitUntil(()=>opening.IsCompleted);
            var bag=opening.GetAwaiter().GetResult();
            Click(bag,"tabArtifacts");
            var hero=bag.Require<BindingMap>("artifactHeroEquipment");
            var painting=hero.Require<GameObject>("painting");
            Click(bag,"artifactDetailZoom");
            var opacity=painting.GetComponent<CanvasGroup>();
            Assert.That(bag.Require<RectTransform>("artifactBrowser").gameObject.activeInHierarchy,
                "Opening the painting must retain the bag behind its entrance.");
            yield return Wait(()=>opacity.alpha==1f,"Painting never reached full opacity.");
            Click(hero,"paintBack");
            Assert.That(painting.activeInHierarchy && !opacity.interactable && opacity.blocksRaycasts,
                "The bag must render behind the still-visible, non-interactive closing painting.");
            yield return Wait(()=>!hero.gameObject.activeSelf,"The gallery host must hide after the painting exits.");
            Assert.That(painting.activeSelf,Is.False);
            Click(bag,"artifactDetailZoom");
            Assert.That(opacity.alpha,Is.Zero,"Reopening a closed gallery must start at zero opacity.");
            yield return Wait(()=>opacity.alpha==1f,"Reopened painting did not finish fading in.");
            Click(hero,"paintBack");
            Click(bag,"artifactDetailZoom");
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(painting.activeInHierarchy && opacity.interactable && opacity.alpha==1f,
                "A completed close from the previous opening must not hide the new gallery.");
        }

        [UnityTest]
        public IEnumerator ArtifactMaterialReviewCapturesTheSharedCardsInTheBag()
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var account = new HeroInventorySnapshot { heroes = new[] {
                new HeroInventoryItem { instanceId="hero-review", templateId="c1001", level=1, stars=3 } }, used=1, capacity=1000 };
            var inventory = new ArtifactInventorySnapshot { capacity=400, used=6,
                materials=new ArtifactInventoryMaterials(), artifacts=art.Catalog.Templates.Take(6).Select((template,index) =>
                    new ArtifactInventoryItem { instanceId="artifact-bag-review-"+index,templateId=template.Id,level=3 }).ToArray() };
            using var scope = new BindingScope(CancellationToken.None);
            var url = new System.Uri("http://127.0.0.1:7728");
            Task<string> NoRequest(CancellationToken _) => throw new System.InvalidOperationException("Complete review snapshots must stay local.");
            using var artifacts = new ArtifactInventoryApi(url,NoRequest,scope.Token);
            var open = OpenArtifactMaterialReview(false,scope,artifacts,art,account,inventory);
            yield return new WaitUntil(() => open.IsCompleted);
            var page = open.GetAwaiter().GetResult();
            Click(page,"tabArtifacts");
            yield return null;
            var rows=VisibleRows(page,"artifactItems");
            Assert.That(rows.Length,Is.GreaterThanOrEqualTo(3));
            foreach(var row in rows)
            {
                Assert.That(row.Require<GameText>("artifactCardName").fontSize,Is.EqualTo(30));
                Assert.That(row.Require<GameText>("artifactCardLimit").fontSize,Is.EqualTo(31));
            }
            yield return Capture("artifact-material-bag",1478,720);
            yield return Capture("artifact-material-bag-16x10",1536,960);
        }

        private async Task<BindingMap> OpenArtifactMaterialReview(bool roster,BindingScope scope,ArtifactInventoryApi api,
            ArtifactArtCatalog art,HeroInventorySnapshot account,ArtifactInventorySnapshot inventory)
        {
            priorScene=SceneManager.GetActiveScene();
            home=SceneManager.CreateScene("Artifact material review");
            SceneManager.SetActiveScene(home);
            new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Review camera"),typeof(Camera));
            var canvas=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Review canvas"),typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            scaler.matchWidthOrHeight=1;
            if(!EventSystem.current) new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Review events"),typeof(EventSystem));
            var assets=new InventoryPrefab();
            var registry=new UIViewRegistry();
            registry.Register<HeroInventory>();
            var view=await registry.CreateAsync<HeroInventory>(assets,canvas.transform,scope);
            var locale=await AstralOath.Client.Arena.ArenaLabels.LoadAsync(assets,scope,"zh-Hans","ja");
            var heroArt=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var binder=new HeroInventoryBinder(view, heroArt, global::AstralOath.Editor.TestCharacterArt.Open(view.Root),locale,_=>Task.FromResult(account),()=>Task.CompletedTask,
                art,api,fetchArtifacts:_=>Task.FromResult(inventory));
            await binder.OpenAsync(roster,scope,account,inventory);
            return view.Root.GetComponent<BindingMap>();
        }
    }
}
#endif
