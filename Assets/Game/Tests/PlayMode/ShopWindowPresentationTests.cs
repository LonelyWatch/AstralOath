#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ShopWindowPresentationTests
    {
        sealed class ShopAssets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                Assert.That(address, Is.EqualTo(ShopWindow.Address));
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab"));
            }
        }

        sealed class Labels : ILocaleService
        {
            readonly System.Collections.Generic.Dictionary<string,string> labels =
                JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/arena-zh-hans.json"))["rows"]
                    .ToDictionary(x => (string)x["key"], x => (string)x["text"]);
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => labels[key];
        }

        [UnityTest]
        public IEnumerator RegularGoodsUpdateFromReceiptAndSeasonDirectoriesAreReadOnly()
        {
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Shop capture canvas"),typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            var camera = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Shop capture camera"),typeof(Camera)).GetComponent<Camera>();
            // Match the visible game area in the 2:13 reference, excluding its device gutter.
            var size=ArenaReferenceCapture.Size(1920,1080);
            var target = RenderTexture.GetTemporary(size.x,size.y,24);
            var owner = new BindingScope(default);
            var coordinator = new WindowCoordinator(owner.Token);
            try
            {
                camera.targetTexture=target;
                camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=Color.black;
                var surface=canvas.GetComponent<Canvas>();
                surface.renderMode=RenderMode.ScreenSpaceCamera;
                surface.worldCamera=camera;
                surface.planeDistance=1;
                var scaler=canvas.GetComponent<CanvasScaler>();
                scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution=new Vector2(1920,1080);
                scaler.matchWidthOrHeight=1;
                var registry=new UIViewRegistry();
                registry.Register<ShopWindow>();
                var created=registry.CreateAsync<ShopWindow>(new ShopAssets(),canvas.transform,owner);
                yield return Wait(created);
                var view=created.Result;
                var map=view.Root.GetComponent<BindingMap>();
                var offers=JsonConvert.DeserializeObject<ShopOfferDto[]>(File.ReadAllText("Config/Shop/arena.json"));
                foreach(var offer in offers) offer.remaining=offer.limit;
                var page=new ShopPageDto {balance=8186,offers=offers};
                int exchanges=0;
                Task<ShopPageDto> Exchange(string id,string request,CancellationToken token)
                {
                    exchanges++;
                    Assert.That(id,Is.EqualTo("molagora"));
                    Assert.That(Guid.TryParseExact(request,"N",out _),Is.True);
                    var nextOffers=JsonConvert.DeserializeObject<ShopOfferDto[]>(JsonConvert.SerializeObject(offers));
                    nextOffers[0].remaining=0;
                    nextOffers[0].owned=1;
                    nextOffers[1].owned=337;
                    nextOffers[1].maxQuantity=2;
                    return Task.FromResult(new ShopPageDto {balance=8036,offers=nextOffers});
                }
                var binder=new ShopWindowBinder(view,new Labels(),coordinator,new ShopExchangeRequests(),_=>Task.FromResult(page),Exchange,()=>Task.CompletedTask);
                binder.FadePanel=SocialPanelTests.PageFades(owner.Token);
                string navigated=null;
                binder.Navigate=(key,ct)=>{navigated=key;return Task.CompletedTask;};
                binder.ShowCurrencies(100000,21);
                yield return Wait(coordinator.ShowPageAsync(binder.OpenAsync));
                yield return null;
                var list=map.Require<ScrollRect>("list");
                BindingMap[] Items() => list.content.Cast<Transform>().Where(x=>x.gameObject.activeSelf)
                    .Select(x=>x.GetComponent<BindingMap>()).ToArray();
                var items=Items();
                Assert.That(items.Length,Is.EqualTo(17));
                Assert.That(list.horizontal,Is.True);
                Assert.That(list.content.rect.width,Is.GreaterThan(list.viewport.rect.width));
                for(int i=0;i<items.Length;i++)
                {
                    Assert.That(items[i].Require<GameText>("name").text,Is.EqualTo(offers[i].name));
                    Assert.That(items[i].Require<Image>("icon").sprite,Is.Not.Null);
                    var purchase=items[i].Require<GameButton>("action");
                    var directory=items[i].Require<GameButton>("directory");
                    Assert.That(purchase.gameObject.activeSelf,Is.EqualTo(i<6));
                    Assert.That(directory.gameObject.activeSelf,Is.EqualTo(i>=6));
                    var visible=i<6 ? purchase : directory;
                    Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(((Image)visible.targetGraphic).sprite),Is.EqualTo(i<6 ? "_btn_green" : "_btn_blue"));
                    Assert.That(visible.GetComponent<BindingMap>().Require<GameText>("label").text,
                        Is.EqualTo(i<6 ? offers[i].price.ToString("N0") : "确认目录"));
                }
                Assert.That(map.Require<GameText>("balance").text,Is.EqualTo(8186.ToString("N0",CultureInfo.CurrentCulture)));
                foreach(var key in new[]{"featured1","featured2"})
                    Assert.That(map.Require<GameButton>(key).gameObject.activeSelf,Is.False,"No featured feed is offered.");
                foreach(var key in new[]{"packages","charge","store","skin","events","glory","trials","constellation","refresh","bag","more","bell","goldShop","crystalsShop"})
                {
                    map.Require<GameButton>(key).onClick.Invoke();
                    Assert.That(navigated,Is.EqualTo(key));
                }
                Assert.That(map.Require<GameText>("gold").text,Is.EqualTo(100000.ToString("N0")));
                Assert.That(map.Require<GameText>("crystals").text,Is.EqualTo("21"));
                SaveFrame(camera,target,canvas,"shop-arena-reference-133");
                list.horizontalNormalizedPosition=1;
                yield return null;
                SaveFrame(camera,target,canvas,"shop-arena-reference-136");
                list.horizontalNormalizedPosition=0;
                var dialog=map.Require<BindingMap>("confirmation");
                var catalog=map.Require<BindingMap>("seasonDirectory");
                var equipment=catalog.Require<ScrollRect>("equipment");
                for(int i=6;i<items.Length;i++)
                {
                    items[i].Require<GameButton>("directory").onClick.Invoke();
                    Assert.That(coordinator.IsOverlayOpen("shop/season-directory"),Is.True);
                    Assert.That(dialog.gameObject.activeInHierarchy,Is.False);
                    Assert.That(catalog.Require<GameText>("title").text,Is.EqualTo("商品目录"));
                    Assert.That(catalog.Require<GameText>("balance").text,Is.EqualTo(8186.ToString("N0")));
                    Assert.That(offers[i].entries.Length,Is.EqualTo(6));
                    yield return new WaitForSecondsRealtime(.24f);
                    Assert.That(equipment.content.anchoredPosition.y,Is.EqualTo(0).Within(1));
                    Assert.That(equipment.content.rect.height/equipment.viewport.rect.height,Is.InRange(1.9f,2.3f));
                    var rows=equipment.content.Cast<Transform>().Select(t=>t.GetComponent<BindingMap>()).ToArray();
                    Assert.That(rows,Has.Length.EqualTo(6));
                    CollectionAssert.AreEquivalent(offers[i].entries,rows.Select(row=>row.Require<GameText>("name").text));
                    Assert.That(rows.Select(row=>row.Require<Image>("icon").sprite).Distinct().Count(),Is.EqualTo(6));
                    if(i==6) SaveFrame(camera,target,canvas,"shop-season-directory");
                    foreach(var row in rows)
                    {
                        var icon=row.Require<Image>("icon").sprite;
                        Assert.That(icon,Is.Not.Null);
                        Assert.That(row.Require<Image>("set").sprite,Is.Not.Null);
                        row.Require<GameButton>("inspect").onClick.Invoke();
                        Assert.That(catalog.Require<GameObject>("detail").activeInHierarchy,Is.True);
                        Assert.That(catalog.Require<Image>("detailIcon").sprite,Is.SameAs(icon));
                        Assert.That(catalog.Require<GameText>("detailName").text,Is.EqualTo(row.Require<GameText>("name").text));
                        Assert.That(catalog.Require<GameText>("effect").text,Is.Not.Empty);
                        if(i==6&&row==rows[1]) SaveFrame(camera,target,canvas,"shop-season-detail");
                        catalog.Require<GameButton>("hideDetail").onClick.Invoke();
                        Assert.That(catalog.Require<GameObject>("detail").activeSelf,Is.False);
                    }
                    equipment.verticalNormalizedPosition=0;
                    Assert.That(equipment.content.anchoredPosition.y,Is.GreaterThan(1));
                    catalog.Require<GameButton>("dismiss").onClick.Invoke();
                    Assert.That(coordinator.IsOverlayOpen("shop/season-directory"),Is.True);
                    yield return new WaitForSecondsRealtime(.23f);
                    Assert.That(coordinator.IsOverlayOpen("shop/season-directory"),Is.False);
                }
                Assert.That(exchanges,Is.Zero);
                items[0].Require<GameButton>("action").onClick.Invoke();
                Assert.That(dialog.Require<GameButton>("cancel").gameObject.activeSelf,Is.True);
                Assert.That(dialog.Require<GameText>("confirmLabel").text,Is.EqualTo("兑换"));
                dialog.Require<GameButton>("confirm").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.23f);
                Assert.That(exchanges,Is.EqualTo(1));
                Assert.That(map.Require<GameText>("balance").text,Is.EqualTo(8036.ToString("N0",CultureInfo.CurrentCulture)));
                Assert.That(map.Require<GameText>("status").text,Is.Empty);
                var toast = GameToast.ForInstance(map.Require<GameObject>("messageChrome"));
                Assert.That(toast.Root.activeInHierarchy,Is.True);
                Assert.That(toast.Message.text,Does.Contain("已兑换"));
                Assert.That(Items()[0].Require<GameButton>("action").interactable,Is.False);
                Assert.That(Items()[0].Require<GameText>("quota").text,Is.EqualTo("0/1"));
                var refreshed=Items();
                Assert.That(refreshed.Length, Is.EqualTo(items.Length));
                for(int i=1;i<items.Length;i++)
                    Assert.That(refreshed[i], Is.SameAs(items[i]), "Unchanged product "+i+" must retain its live artwork and animation.");
                SaveFrame(camera,target,canvas,"shop-exchange-receipt");
                refreshed[1].Require<GameButton>("action").onClick.Invoke();
                Assert.That(dialog.Require<GameText>("body").text, Does.Contain("337"), "Reused controls must read the latest inventory.");
                dialog.Require<GameButton>("cancel").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.23f);
            }
            finally
            {
                coordinator.Dispose();
                owner.Dispose();
                camera.targetTexture=null;
                Object.DestroyImmediate(canvas);
                Object.DestroyImmediate(camera.gameObject);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [Test]
        public void RegularPurchaseKeepsPriceLegibleAndBlocksAnUnaffordableOrder()
        {
            var root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab"));
            try
            {
                var map=root.GetComponent<BindingMap>();
                using var scope=new BindingScope(default);
                var item=new ShopOfferDto {id="flags.friendship",currency="friendship",material="flags",name="Flags",
                    quantity=5,limit=1,remaining=1,price=100,maxQuantity=0};
                var binder=new ShopPurchaseBinder(new ShopPurchase(map),new Labels(),new ShopIntents(),(_,__)=>throw new InvalidOperationException());
                binder.Open(scope,new ShopPageDto { offers=new[] {item} },item,null,null,()=>Task.CompletedTask,_=>Task.CompletedTask,null);
                var shade=map.Require<Image>("icon").transform.parent.Find("ProductShade").GetComponent<Image>();
                Assert.That(shade.material,Is.SameAs(root.GetComponent<Image>().material));
                Assert.That(shade.color.a,Is.InRange(.12f,.21f));
                var button=map.Require<GameButton>("confirm");
                Assert.That(button.interactable,Is.False);
                Assert.That(button.KeepBrightnessWhenDisabled,Is.True);
                var price=map.Require<GameText>("price");
                Assert.That(price.canvasRenderer.GetColor().r,Is.GreaterThan(.9f));
                Assert.That(price.text,Is.EqualTo("100"));
                Assert.That(price.rectTransform.anchoredPosition.x,Is.InRange(-67f,-58f));
                Assert.That(map.Require<GameText>("confirmLabel").rectTransform.anchoredPosition.x,Is.InRange(66f,72f));
                var plate=map.Require<Image>("costPlate");
                Assert.That(plate.rectTransform.sizeDelta.y,Is.InRange(33f,39f));
                Assert.That(plate.material,Is.SameAs(shade.material));
            }
            finally {Object.DestroyImmediate(root);}
        }

        [Test]
        public void SingleArtifactUsesASubduedStripAndRestoresRegularProductLayout()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab"));
            try
            {
                var map = root.GetComponent<BindingMap>();
                var view = new ShopPurchase(map);
                var shade = map.Require<Image>("icon").transform.parent.Find("ProductShade").GetComponent<Image>();
                var caption = map.Require<GameText>("name").rectTransform;
                var baseline = (shade.material, shade.color, caption.anchoredPosition);
                var offer = new ShopOfferDto { id = "powder.artifact", name = "Artifact", currency = "powder",
                    material = "efw01", artifactId = "efw01", price = 240, maxQuantity = 1, quantity = 1 };
                using (var scope = new BindingScope(default))
                {
                    var binder = new ShopPurchaseBinder(view, new Labels(), new ShopIntents(), (_, __) => throw new InvalidOperationException());
                    binder.Open(scope, new ShopPageDto { offers = new[] { offer } }, offer, null, null,
                        () => Task.CompletedTask, _ => Task.CompletedTask, null);
                    Assert.That(shade.material, Is.SameAs(root.GetComponent<Image>().material));
                    Assert.That(caption.anchoredPosition.y, Is.InRange(11f, 12f));
                    Assert.That(map.Require<GameText>("confirmLabel").rectTransform.anchoredPosition.x, Is.InRange(66f, 72f));
                }
                Assert.That((shade.material, shade.color, caption.anchoredPosition), Is.EqualTo(baseline));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ReopeningTheSamePurchaseSheetDoesNotAccumulateCashStyles()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab"));
            try
            {
                var map = root.GetComponent<BindingMap>();
                var cancel = map.Require<GameText>("cancelLabel");
                var price = map.Require<GameText>("price");
                var plate = map.Require<Image>("costPlate");
                var original = (cancel.margin, price.fontSize, plate.pixelsPerUnitMultiplier, plate.material);
                var offer = new ShopOfferDto { id = "skystones.60", name = "60", currency = "voucher", material = "skystones",
                    price = 6, maxQuantity = 1, quantity = 60, bonusQuantity = 60 };
                var labels = new Labels();
                for (int i = 0; i < 3; i++)
                {
                    using (var scope = new BindingScope(default))
                    {
                        var view = new ShopPurchase(map);
                        var binder = new ShopPurchaseBinder(view, labels, new ShopIntents(), (_, __) => throw new InvalidOperationException());
                        binder.Open(scope, new ShopPageDto { offers = new[] { offer } }, offer, null, null,
                            () => Task.CompletedTask, _ => Task.CompletedTask, null);
                        Assert.That(map.Require<GameText>("cashDescription").text, Is.EqualTo(labels.Resolve("shop.voucher.delivery")));
                        Assert.That(cancel.margin.y, Is.LessThan(original.margin.y));
                    }
                    Assert.That((cancel.margin, price.fontSize, plate.pixelsPerUnitMultiplier, plate.material), Is.EqualTo(original));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void RankBundleUsesTheSameCardSurfaceAsTheVoucherProduct()
        {
            var purchase = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab")
                .GetComponent<BindingMap>();
            var prototype = purchase.Require<BindingMap>("packPrototype");
            var background = prototype.GetComponent<Image>();
            var portrait = prototype.Require<Image>("portraitBase");
            var shell = prototype.Require<Image>("tile");
            Assert.That(portrait.rectTransform.sizeDelta.y, Is.EqualTo(portrait.rectTransform.sizeDelta.x));
            Assert.That(portrait.rectTransform.sizeDelta.x, Is.GreaterThan(prototype.Require<Image>("portrait").rectTransform.sizeDelta.x));
            Assert.That(shell.type, Is.EqualTo(Image.Type.Sliced));
            var crystal = purchase.Require<GameObject>("bonusRow").GetComponent<Image>();
            Assert.That(background.material, Is.SameAs(crystal.material));
            Assert.That(background.sprite, Is.SameAs(crystal.sprite));
            Assert.That(background.color.b, Is.GreaterThan(background.color.r));
            // Only 84 of the 96 source pixels carry visible grade ink.
            var visibleGrade = prototype.Require<Image>("grade").rectTransform.sizeDelta.x * (84f / 96);
            Assert.That(visibleGrade, Is.InRange(59f, 62f));
            Assert.That(prototype.Require<GameText>("name").fontSize, Is.InRange(18f, 19.5f));
            Assert.That(prototype.Require<GameText>("count").fontSize, Is.EqualTo(16f));
            Assert.That(purchase.Require<Image>("cashProduct").rectTransform.sizeDelta.x, Is.InRange(194f, 199f));
            Assert.That(purchase.Require<GameText>("cashDescription").rectTransform.anchoredPosition.y, Is.LessThan(-39f));
        }

        [Test]
        public void TicketOddsUseAnIndependentShadeAndScrollToTheFrameEdge()
        {
            var purchase = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab")
                .GetComponent<BindingMap>();
            var shade = (Image)purchase.Require<GameButton>("chanceClose").targetGraphic;
            Assert.That(shade.material, Is.SameAs(purchase.Require<GameObject>("bonusRow").GetComponent<Image>().material));
            Assert.That(shade.color.a, Is.InRange(.79f, .87f));
            Assert.That(purchase.Require<GameText>("chanceSummary").rectTransform.anchoredPosition.y, Is.InRange(218f, 222f));
            var list = purchase.Require<ScrollRect>("chances");
            Assert.That(list.viewport.sizeDelta.y, Is.InRange(461f, 466f));
            Assert.That(list.viewport.anchoredPosition.y - list.viewport.sizeDelta.y * .5f, Is.InRange(-317f, -313f));
            Assert.That(purchase.Require<Image>("chanceSeparator").transform.parent, Is.SameAs(list.content));
            var names = purchase.Require<GameText>("chanceNames");
            Assert.That(names.color.b, Is.LessThan(.62f));
            Assert.That(names.rectTransform.offsetMax.y, Is.InRange(-10.5f, -9f));
            Assert.That(names.rectTransform.offsetMax.y, Is.EqualTo(purchase.Require<GameText>("chanceAmounts").rectTransform.offsetMax.y));
        }

        [Test]
        public void CashSheetPriceAndCaptionAreCentredInTheirOwnColumns()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab"));
            try
            {
                var map = root.GetComponent<BindingMap>();
                var view = new ShopPurchase(map);
                var originalTitle = map.Require<GameText>("title").fontSharedMaterial;
                var originalPlate = map.Require<Image>("costPlate").material;
                var cancel = map.Require<GameText>("cancelLabel");
                var originalInset = cancel.margin;
                view.SetPresentation(true, false, true);
                Assert.That(cancel.margin.y, Is.LessThan(originalInset.y));
                Assert.That(map.Require<Image>("costPlate").material, Is.SameAs(map.Require<GameObject>("bonusRow").GetComponent<Image>().material));
                var plate = map.Require<Image>("costPlate").rectTransform;
                var price = map.Require<GameText>("price").rectTransform;
                var icon = map.Require<Image>("currencyIcon").rectTransform;
                Assert.That(plate.sizeDelta.x, Is.InRange(143f, 149f));
                Assert.That(plate.sizeDelta.y, Is.InRange(38f, 42f));
                Assert.That(map.Require<GameText>("confirmLabel").rectTransform.anchoredPosition.x, Is.InRange(73f, 80f));
                Assert.That(icon.anchoredPosition.x - icon.sizeDelta.x / 2, Is.GreaterThanOrEqualTo(plate.anchoredPosition.x - plate.sizeDelta.x / 2));
                Assert.That(price.anchoredPosition.x, Is.GreaterThan(plate.anchoredPosition.x));
                view.SetPresentation(true, false, false, true);
                Assert.That(icon.gameObject.activeSelf, Is.False);
                Assert.That(price.anchoredPosition.x, Is.EqualTo(plate.anchoredPosition.x).Within(2f));
                view.SetPresentation(false, true);
                Assert.That(map.Require<GameText>("title").fontSharedMaterial, Is.SameAs(originalTitle));
                Assert.That(map.Require<Image>("costPlate").material, Is.SameAs(originalPlate));
                Assert.That(cancel.margin, Is.EqualTo(originalInset));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ExchangeAfterLostReceiptReusesRequestUntilTheServerDecides()
        {
            var session = new ShopExchangeRequests();
            var keys = new System.Collections.Generic.List<string>();
            Task<ShopPageDto> Respond(string offer, string id, CancellationToken token)
            {
                keys.Add(id);
                if(keys.Count==1) throw new IOException("request_timeout");
                if(keys.Count==3) throw new IOException("insufficient_conquest");
                return Task.FromResult(new ShopPageDto { offers=Array.Empty<ShopOfferDto>() });
            }
            void Submit() => session.SubmitAsync("energy",Respond,default).GetAwaiter().GetResult();
            Assert.Throws<IOException>(Submit);
            Submit();
            Assert.Throws<IOException>(Submit);
            Submit();
            Assert.That(keys[1],Is.EqualTo(keys[0]));
            Assert.That(keys[2],Is.Not.EqualTo(keys[1]));
            Assert.That(keys[3],Is.Not.EqualTo(keys[2]));
        }

        static IEnumerator Wait(Task task)
        {
            while(!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        static void SaveFrame(Camera camera,RenderTexture target,GameObject canvas,string name)
        {
            var directory=Environment.GetEnvironmentVariable("ASTRAL_SHOP_CAPTURE_DIR");
            if(string.IsNullOrEmpty(directory)) return;
            Directory.CreateDirectory(directory);
            Canvas.ForceUpdateCanvases();
            camera.Render();
            ArenaReferenceCapture.Measure(directory,name,canvas.transform,camera,target);
            var previous=RenderTexture.active;
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=target;
                pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                pixels.Apply();
                if (name == "shop-season-directory" && target.width * 9 >= target.height * 15)
                {
                    // The 09:22 frame leaves a faint silhouette of the header behind the directory.
                    var peak = 0;
                    for (int y = target.height * 9 / 10; y < target.height; y += 2)
                    for (int x = 0; x < target.width / 10; x += 2)
                        peak = Math.Max(peak, (int)((Color32)pixels.GetPixel(x,y)).g);
                    Assert.That(peak, Is.InRange(5, 26), "The underlying shop must be barely visible.");
                }
                File.WriteAllBytes(Path.Combine(directory,name+".png"),pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=previous;
                Object.DestroyImmediate(pixels);
            }
        }
    }
}
#endif
