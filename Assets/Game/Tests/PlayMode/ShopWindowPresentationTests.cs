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
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.Home;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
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
        public IEnumerator RegularGoodsUpdateFromReceiptAndOneSeasonDirectoryPreviewsAllSlots()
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
                const string home="Assets/Game/Modules/Home/";
                var inventory=AssetDatabase.LoadAssetAtPath<GameObject>(home+"Res/Prefab/HeroInventory.prefab");
                var cards=AssetDatabase.LoadAssetAtPath<HomeHeroArt>(home+"Configs/HomeHeroArt.asset").gearCards;
                var browser=inventory.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
                int createdPreviews=0;
                binder.PrepareEquipment=(scope,layer,dismiss)=>
                {
                    createdPreviews++;
                    return Task.FromResult<IShopEquipmentPreview>(
                        new StartupNavigation.ShopGearPreview(scope,layer,dismiss,browser,cards,new Labels()));
                };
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
                var edition=map.Require<GameObject>("seasonLabel").GetComponentInChildren<GameText>(true);
                Assert.That(edition.text,Is.EqualTo("逐风赛季 第1期"));
                var note=map.Require<GameObject>("seasonNote").GetComponentInChildren<GameText>(true);
                note.ForceMeshUpdate();
                Assert.That(note.text,Does.Contain("每个部位"));
                Assert.That(note.isTextTruncated || note.isTextOverflowing,Is.False);
                Assert.That(note.textInfo.lineCount,Is.EqualTo(2));
                Assert.That(offers.Length,Is.EqualTo(12));
                Assert.That(items.Length,Is.EqualTo(7));
                Assert.That(items[6].Require<Image>("sale").enabled,Is.False);
                Assert.That(list.horizontal,Is.True);
                for(int i=0;i<items.Length;i++)
                {
                    Assert.That(items[i].Require<GameText>("name").text,Is.EqualTo(i<6?offers[i].name:"逐风赛季装备"));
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
                    yield return new WaitForSecondsRealtime(.24f);
                    Assert.That(equipment.content.anchoredPosition.y,Is.EqualTo(0).Within(1));
                    Assert.That(equipment.content.rect.height/equipment.viewport.rect.height,Is.InRange(1.9f,2.3f));
                    var rows=equipment.content.Cast<Transform>().Select(t=>t.GetComponent<BindingMap>()).ToArray();
                    Assert.That(rows,Has.Length.EqualTo(6));
                    CollectionAssert.AreEquivalent(offers.Skip(6).Select(x=>x.name),rows.Select(row=>row.Require<GameText>("name").text));
                    Assert.That(rows.Select(row=>row.Require<Image>("icon").sprite).Distinct().Count(),Is.EqualTo(6));
                    if(i==6) SaveFrame(camera,target,canvas,"shop-season-directory");
                    var frame=catalog.transform.Find("Surface/Frame").GetComponent<Image>();
                    Assert.That(frame.material.IsKeywordEnabled("REFERENCE_BLACK_LEVEL"),Is.True);
                    foreach(var row in rows)
                    {
                        var buyImage=row.Require<GameButton>("action").image;
                        Assert.That(buyImage.type,Is.EqualTo(Image.Type.Sliced));
                        Assert.That(buyImage.pixelsPerUnitMultiplier,Is.EqualTo(1f).Within(.01f));
                        var titleRect=row.Require<GameText>("name").rectTransform;
                        var kindRect=row.Require<GameText>("kind").rectTransform;
                        Assert.That(kindRect.anchoredPosition.x+kindRect.rect.xMin,
                            Is.EqualTo(titleRect.anchoredPosition.x+titleRect.rect.xMin).Within(2));
                        foreach(var key in new[]{"kind","name","season","price","stock","actionLabel"})
                        {
                            var ink=row.Require<GameText>(key).fontSharedMaterial;
                            Assert.That(ink.IsKeywordEnabled("OUTLINE_ON"),Is.True,key);
                            Assert.That(ink.GetFloat("_OutlineWidth"),Is.GreaterThan(.1f),key);
                            Assert.That(ink.GetColor("_OutlineColor").maxColorComponent,Is.LessThan(.15f),key);
                        }
                        var icon=row.Require<Image>("icon").sprite;
                        Assert.That(icon,Is.Not.Null);
                        Assert.That(row.Require<Image>("set").sprite,Is.Not.Null);
                        row.Require<GameButton>("inspect").onClick.Invoke();
                        var preview=catalog.transform.GetChild(catalog.transform.childCount-1).GetComponent<BindingMap>();
                        Assert.That(preview.gameObject.activeInHierarchy,Is.True);
                        var detail=preview.Require<BindingMap>("popupItem");
                        Assert.That(detail.Require<GameText>("name").text,Is.EqualTo(row.Require<GameText>("name").text));
                        Assert.That(detail.Require<BindingMap>("card").Require<Image>("icon").sprite,Is.Not.Null);
                        Assert.That(detail.Require<BindingMap>("score").Require<GameText>("value").text,Is.EqualTo("39"));
                        for(int n=0;n<4;n++)Assert.That(detail.Require<BindingMap>("sub"+n).gameObject.activeSelf,Is.True);
                        Assert.That(detail.Require<GameButton>("lock").gameObject.activeSelf,Is.False);
                        Assert.That(row.Require<GameText>("level").text,Is.EqualTo("88"));
                        Assert.That(detail.Require<GameText>("set").text,Does.Contain("速度套装"));
                        Assert.That(row.Require<GameText>("actionLabel").text,Is.EqualTo("购买"));
                        Assert.That(row.Require<GameText>("price").text,Is.EqualTo(1200.ToString("N0")));
                        Assert.That(row.Require<GameText>("stock").text,Is.EqualTo("1/1"));
                        Assert.That(row.Require<Image>("currency").sprite,Is.SameAs(catalog.Require<Image>("currency").sprite));
                        var buttonCaption=row.Require<GameText>("actionLabel");
                        var count=row.Require<GameText>("stock");
                        buttonCaption.ForceMeshUpdate();
                        count.ForceMeshUpdate();
                        Assert.That(buttonCaption.transform.TransformPoint(buttonCaption.textBounds.min).x,
                            Is.GreaterThan(count.transform.TransformPoint(count.textBounds.max).x));
                        Assert.That(row.Require<GameText>("kind").text,Is.EqualTo("装备"));
                        Assert.That(row.Require<Image>("sale").enabled,Is.False);
                        Canvas.ForceUpdateCanvases();
                        var panel=(RectTransform)detail.transform;
                        var layer=(RectTransform)catalog.transform;
                        float height=layer.InverseTransformVector(panel.TransformVector(Vector3.up*panel.rect.height)).y;
                        Assert.That(height/layer.rect.height,Is.InRange(.64f,.71f));
                        Assert.That(detail.Require<GameText>("description").isTextTruncated,Is.False);
                        if(row==rows[1]) SaveFrame(camera,target,canvas,"shop-season-detail");
                        preview.Require<GameButton>("dismiss").onClick.Invoke();
                        Assert.That(preview.gameObject.activeSelf,Is.False);
                    }
                    Assert.That(createdPreviews,Is.EqualTo(1));
                    equipment.content.anchoredPosition=new Vector2(0,299);
                    yield return null;
                    var hold=rows[2].Require<GameButton>("inspect").GetComponent<GameLongPress>();
                    var pointer=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                        {button=UnityEngine.EventSystems.PointerEventData.InputButton.Left,eligibleForClick=true};
                    hold.OnPointerDown(pointer);
                    yield return new WaitForSecondsRealtime(.22f);
                    var held=catalog.transform.GetChild(catalog.transform.childCount-1);
                    Assert.That(held.gameObject.activeInHierarchy,Is.True);
                    Assert.That(held.GetComponent<CanvasGroup>().blocksRaycasts,Is.False);
                    SaveFrame(camera,target,canvas,"shop-speed-helmet");
                    hold.OnPointerUp(pointer);
                    Assert.That(pointer.eligibleForClick,Is.False);
                    Assert.That(held.gameObject.activeSelf,Is.False);
                    rows[2].Require<GameButton>("inspect").onClick.Invoke();
                    Assert.That(held.GetComponent<CanvasGroup>().blocksRaycasts,Is.True);
                    equipment.onValueChanged.Invoke(Vector2.one);
                    Assert.That(held.gameObject.activeSelf,Is.False);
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
        public void FullEquipmentBagIsADefinitiveRejection()
        {
            var intents=new ShopIntents();
            try
            {
                intents.SubmitAsync("s1_speed_w",1,"current",(_,__)=>throw new IOException("equipment_inventory_full"),default).GetAwaiter().GetResult();
                Assert.Fail("Expected a rejected request");
            }
            catch(IOException ex) {Assert.That(ex.Message,Is.EqualTo("equipment_inventory_full"));}
            Assert.That(intents.Pending("s1_speed_w"),Is.Null);
        }

        /// <summary>无参数。返回 IEnumerator，按实际画布首个射线命中长按商品目录中的装备，验证查看详情不受余额限制且松手不购买。</summary>
        [UnityTest]
        public IEnumerator SeasonDirectoryHoldFromVisibleGearShowsCommonPreview()
        {
            using var render=new AnchorRenderScope(new Vector2Int(1920,1280));
            using var owner=new BindingScope(default);
            using var windows=new WindowCoordinator(owner.Token);
            var registry=new UIViewRegistry();
            registry.Register<ShopWindow>();
            var created=registry.CreateAsync<ShopWindow>(new ShopAssets(),render.Root.transform,owner);
            yield return Wait(created);
            var view=created.Result;
            var map=view.Root.GetComponent<BindingMap>();
            var locale=new Labels();
            var binder=new ShopWindowBinder(view,locale,windows,new ShopExchangeRequests(),
                _=>throw new InvalidOperationException(),(_,__,___)=>throw new InvalidOperationException(),()=>Task.CompletedTask);
            var page=JsonUtility.FromJson<ShopPageDto>("{\"category\":\"arena\",\"balance\":71,\"revision\":\"quoted\",\"offers\":"+
                File.ReadAllText("Config/Shop/Arena.json")+"}");
            page.currencies=new[]{new ShopCurrencyDto{id="conquest_point",balance=71}};
            foreach(var offer in page.offers)
            {
                offer.currency="conquest_point";
                offer.payment="exchange";
                offer.remaining=offer.limit;
                offer.maxQuantity=offer.price>page.balance?0:1;
            }
            int writes=0,preparations=0;
            binder.ConfigureCommerce(new ShopIntents(),(_,__)=>Task.FromResult(page),(_,__)=>
            {
                writes++;
                throw new InvalidOperationException("Preview submitted a purchase");
            },"arena");
            binder.FadePanel=WindowFade.ForPanels(owner.Token);
            const string home="Assets/Game/Modules/Home/";
            var inventory=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(home+"Res/Prefab/HeroInventory.prefab"),
                render.Root.transform,false);
            var browser=inventory.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            // 实机复用背包实例。先从已佩戴详情切到换装，通用面板淡出后同一模板仍由登录作用域保留。
            var source=browser.Require<BindingMap>("singleSlot").Require<GameObject>("popup");
            var fade=WindowFade.ForPanels(owner.Token);
            yield return Wait(fade(source,true));
            yield return Wait(fade(source,false));
            inventory.SetActive(false);
            Assert.That(source.GetComponent<CanvasGroup>().alpha,Is.Zero);
            var cards=AssetDatabase.LoadAssetAtPath<HomeHeroArt>(home+"Configs/HomeHeroArt.asset").gearCards;
            binder.PrepareEquipment=async (scope,layer,dismiss)=>
            {
                preparations++;
                await Task.Yield();
                scope.Token.ThrowIfCancellationRequested();
                return new StartupNavigation.ShopGearPreview(scope,layer,dismiss,browser,cards,locale);
            };
            yield return Wait(windows.ShowPageAsync(binder.OpenAsync));
            var book=map.Require<ScrollRect>("list").content.Cast<Transform>().Where(t=>t.gameObject.activeSelf)
                .Select(t=>t.GetComponent<BindingMap>().Require<GameButton>("directory")).Single(button=>button.gameObject.activeSelf);
            book.onClick.Invoke();
            yield return new WaitForSecondsRealtime(.30f);
            var catalog=map.Require<BindingMap>("seasonDirectory");
            Assert.That(windows.IsOverlayOpen("shop/season-directory"),Is.True);
            var raycaster=render.Root.AddComponent<GraphicRaycaster>();
            var hits=new System.Collections.Generic.List<RaycastResult>();
            foreach(var key in new[]{"piece0","piece1","piece2"})
            {
                render.Layer();
                Canvas.ForceUpdateCanvases();
                var row=catalog.Require<BindingMap>(key);
                var icon=row.Require<Image>("icon");
                Assert.That(row.Require<GameText>("level").text,Is.EqualTo("88"));
                var pointer=new PointerEventData(EventSystem.current)
                {
                    button=PointerEventData.InputButton.Left,eligibleForClick=true,
                    position=RectTransformUtility.WorldToScreenPoint(render.Camera,icon.transform.position)
                };
                pointer.pressPosition=pointer.position;
                hits.Clear();
                raycaster.Raycast(pointer,hits);
                Assert.That(hits,Is.Not.Empty,key);
                pointer.pointerPressRaycast=pointer.pointerCurrentRaycast=hits[0];
                var hit=hits[0].gameObject;
                pointer.pointerEnter=hit;
                pointer.pointerPress=ExecuteEvents.ExecuteHierarchy(hit,pointer,ExecuteEvents.pointerDownHandler);
                Assert.That(pointer.pointerPress,Is.SameAs(row.Require<GameButton>("inspect").gameObject),key+" hit "+hit.name);
                pointer.pointerDrag=ExecuteEvents.GetEventHandler<IDragHandler>(hit);
                if(pointer.pointerDrag)ExecuteEvents.Execute(pointer.pointerDrag,pointer,ExecuteEvents.initializePotentialDrag);
                yield return new WaitForSecondsRealtime(.25f);
                yield return null;
                Assert.That(preparations,Is.EqualTo(1),key);
                var preview=catalog.transform.GetChild(catalog.transform.childCount-1).GetComponent<BindingMap>();
                Assert.That(preview && preview.gameObject.activeInHierarchy,Is.True,key);
                var popup=preview.Require<GameObject>("popup");
                Assert.That(popup.activeInHierarchy,Is.True);
                render.Layer();
                Canvas.ForceUpdateCanvases();
                SaveFrame(render.Camera,render.Target,render.Root,"shop-hold-"+key);
                if(popup.TryGetComponent<CanvasGroup>(out var ink))
                    Assert.That(ink.alpha,Is.EqualTo(1f),"Shop inherited a faded inventory popup");
                Assert.That(source.GetComponent<CanvasGroup>().alpha,Is.Zero,"Preview mutated the shared inventory");
                var detail=preview.Require<BindingMap>("popupItem");
                Assert.That(detail.Require<GameText>("name").text,Is.EqualTo(row.Require<GameText>("name").text));
                Assert.That(detail.Require<GameText>("set").text,Does.Contain("速度套装"));
                Assert.That(detail.Require<BindingMap>("score").Require<GameText>("value").text,Is.EqualTo("39"));
                Assert.That(preview.GetComponent<CanvasGroup>().blocksRaycasts,Is.False);
                hits.Clear();
                raycaster.Raycast(pointer,hits);
                Assert.That(hits,Is.Not.Empty);
                Assert.That(ExecuteEvents.GetEventHandler<IPointerDownHandler>(hits[0].gameObject),Is.SameAs(pointer.pointerPress));
                ExecuteEvents.Execute(pointer.pointerPress,pointer,ExecuteEvents.pointerUpHandler);
                Assert.That(pointer.eligibleForClick,Is.False);
                Assert.That(preview.gameObject.activeSelf,Is.False);
                if(key!="piece2")continue;
                pointer.eligibleForClick=true;
                ExecuteEvents.Execute(pointer.pointerPress,pointer,ExecuteEvents.pointerDownHandler);
                ExecuteEvents.Execute(pointer.pointerPress,pointer,ExecuteEvents.pointerUpHandler);
                Assert.That(pointer.eligibleForClick,Is.True);
                ExecuteEvents.Execute(pointer.pointerPress,pointer,ExecuteEvents.pointerClickHandler);
                Assert.That(preview.gameObject.activeInHierarchy,Is.True);
                var dismiss=preview.Require<GameButton>("dismiss");
                Assert.That(dismiss.IsInteractable(),Is.True,"Click preview inherited an inactive inventory popup");
                dismiss.onClick.Invoke();
                Assert.That(preview.gameObject.activeSelf,Is.False);
            }
            Assert.That(writes,Is.Zero);
            Assert.That(windows.IsOverlayOpen("shop/season-directory"),Is.True);
        }

        [UnityTest]
        public IEnumerator SeasonPurchaseUsesLivePieceQuoteAndKeepsOtherSlotsAvailable()
        {
            using var render = new AnchorRenderScope(ArenaReferenceCapture.Size(1920,1080));
            using var owner = new BindingScope(default);
            using var windows = new WindowCoordinator(owner.Token);
            var registry = new UIViewRegistry();
            registry.Register<ShopWindow>();
            var created = registry.CreateAsync<ShopWindow>(new ShopAssets(),render.Root.transform,owner);
            yield return Wait(created);
            var view=created.Result;
            var map=view.Root.GetComponent<BindingMap>();
            var binder=new ShopWindowBinder(view,new Labels(),windows,new ShopExchangeRequests(),
                _=>throw new InvalidOperationException(),(_,__,___)=>throw new InvalidOperationException(),()=>Task.CompletedTask);
            const string home="Assets/Game/Modules/Home/";
            var inventory=AssetDatabase.LoadAssetAtPath<GameObject>(home+"Res/Prefab/HeroInventory.prefab");
            var cards=AssetDatabase.LoadAssetAtPath<HomeHeroArt>(home+"Configs/HomeHeroArt.asset").gearCards;
            var browser=inventory.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            binder.PrepareEquipment=(scope,layer,dismiss)=>Task.FromResult<IShopEquipmentPreview>(
                new StartupNavigation.ShopGearPreview(scope,layer,dismiss,browser,cards,new Labels()));
            int writes=0;
            bool full=true;
            ShopPageDto Page()
            {
                var offers=JsonConvert.DeserializeObject<ShopOfferDto[]>(File.ReadAllText("Config/Shop/Arena.json"));
                foreach (var item in offers)
                {
                    item.currency="conquest_point";
                    item.payment="exchange";
                    item.remaining=item.id=="s1_speed_w" && writes>0 ? 0 : item.limit;
                    item.maxQuantity=full?0:item.remaining;
                }
                int balance=4000-writes*1200;
                return new ShopPageDto { category="arena", revision="quoted", balance=balance, offers=offers.Reverse().ToArray(),
                    currencies=new[]{new ShopCurrencyDto{id="conquest_point",balance=balance,revision=writes}} };
            }
            ShopExchangeDto command=null;
            binder.ConfigureCommerce(new ShopIntents(),(_,__)=>Task.FromResult(Page()),(input,ct)=>
            {
                writes++;
                command=input;
                return Task.FromResult(new ShopReceiptDto {requestId=input.requestId,offerId=input.offerId,quantity=1,page=Page()});
            },"arena");
            yield return Wait(windows.ShowPageAsync(binder.OpenAsync));
            yield return null;
            var book=map.Require<ScrollRect>("list").content.Cast<Transform>().Where(o=>o.gameObject.activeSelf)
                .Select(o=>o.GetComponent<BindingMap>().Require<GameButton>("directory")).Single(x=>x.gameObject.activeSelf);
            var catalog=map.Require<BindingMap>("seasonDirectory");
            var weapon=catalog.Require<BindingMap>("piece0");
            var purchase=map.Require<BindingMap>("purchase");
            book.onClick.Invoke();
            weapon.Require<GameButton>("action").onClick.Invoke();
            Assert.That(windows.IsOverlayOpen("shop/season-directory"),Is.True);
            var toast=GameToast.ForInstance(map.Require<GameObject>("messageChrome"));
            Assert.That(toast.Message.text,Does.Contain("背包已满"));
            Assert.That(writes,Is.Zero);
            catalog.Require<GameButton>("dismiss").onClick.Invoke();
            full=false;
            yield return Wait(binder.ChangeCategoryAsync("arena",owner.Token));
            book.onClick.Invoke();
            weapon.Require<GameButton>("action").onClick.Invoke();
            yield return null;
            Assert.That(windows.IsOverlayOpen("shop/purchase"),Is.True);
            Assert.That(purchase.Require<GameText>("price").text,Is.EqualTo(1200.ToString("N0")));
            var product=purchase.Require<Image>("icon");
            Assert.That(product.enabled,Is.False,"The bare product should be replaced by the directory card.");
            var template=(RectTransform)weapon.transform.Find("Tile");
            foreach(var key in new[]{"Tile","Icon","Set","Level"})
            {
                var origin=(RectTransform)weapon.transform.Find(key);
                var visual=(RectTransform)product.transform.Find(key);
                Assert.That(visual,Is.Not.Null,key);
                Assert.That(visual.gameObject.activeInHierarchy,Is.True,key);
                Assert.That(visual.sizeDelta,Is.EqualTo(origin.sizeDelta),key);
                Assert.That(visual.anchoredPosition,Is.EqualTo(origin.anchoredPosition-template.anchoredPosition),key);
                if(key=="Level") Assert.That(visual.GetComponent<GameText>().text,Is.EqualTo("88"));
                else Assert.That(visual.GetComponent<Image>().sprite,Is.SameAs(origin.GetComponent<Image>().sprite),key);
            }
            render.Layer();
            SaveFrame(render.Camera,render.Target,render.Root,"shop-speed-confirm");
            Assert.That(product.transform.Find("Tile").GetComponent<Image>().raycastTarget,Is.True);
            var hold=product.GetComponent<GameLongPress>();
            var raycaster=render.Root.AddComponent<GraphicRaycaster>();
            var hits=new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
            var pointer=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                {button=UnityEngine.EventSystems.PointerEventData.InputButton.Left,eligibleForClick=true};
            pointer.position=RectTransformUtility.WorldToScreenPoint(render.Camera,product.transform.position);
            raycaster.Raycast(pointer,hits);
            Assert.That(hits,Is.Not.Empty);
            var pressed=UnityEngine.EventSystems.ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,pointer,
                UnityEngine.EventSystems.ExecuteEvents.pointerDownHandler);
            Assert.That(pressed,Is.SameAs(hold.gameObject));
            yield return new WaitForSecondsRealtime(.22f);
            var held=purchase.transform.GetChild(purchase.transform.childCount-1);
            Assert.That(held.gameObject.activeInHierarchy,Is.True);
            Assert.That(held.GetComponent<CanvasGroup>().blocksRaycasts,Is.False);
            var item=held.GetComponent<BindingMap>().Require<BindingMap>("popupItem");
            Assert.That(item.Require<GameText>("name").text,Is.EqualTo(weapon.Require<GameText>("name").text));
            Assert.That(item.Require<GameText>("set").text,Does.Contain("速度套装"));
            render.Layer();
            SaveFrame(render.Camera,render.Target,render.Root,"shop-speed-confirm-preview");
            hits.Clear();
            raycaster.Raycast(pointer,hits);
            Assert.That(hits[0].gameObject.GetComponentInParent<GameLongPress>(),Is.SameAs(hold));
            UnityEngine.EventSystems.ExecuteEvents.Execute(pressed,pointer,UnityEngine.EventSystems.ExecuteEvents.pointerUpHandler);
            Assert.That(pointer.eligibleForClick,Is.False);
            Assert.That(held.gameObject.activeSelf,Is.False);
            Assert.That(windows.IsOverlayOpen("shop/purchase"),Is.True);
            Assert.That(writes,Is.Zero);
            purchase.Require<GameButton>("cancel").onClick.Invoke();
            yield return null;
            Assert.That(product.enabled,Is.True);
            Assert.That(hold.Held,Is.Null);
            Assert.That(product.transform.Find("Tile")==null,Is.True);
            Assert.That(writes,Is.Zero);
            Assert.That(windows.IsOverlayOpen("shop/season-directory"),Is.True);
            // A cold load returning after release must not resurrect the previous tooltip.
            var pending=new TaskCompletionSource<IShopEquipmentPreview>();
            IShopEquipmentPreview late=null;
            binder.PrepareEquipment=(scope,layer,dismiss)=>
            {
                late=new StartupNavigation.ShopGearPreview(scope,layer,dismiss,browser,cards,new Labels());
                return pending.Task;
            };
            var helmet=catalog.Require<BindingMap>("piece2");
            helmet.Require<GameButton>("action").onClick.Invoke();
            Assert.That(product.transform.Find("Icon").GetComponent<Image>().sprite,Is.SameAs(helmet.Require<Image>("icon").sprite));
            hold.OnPointerDown(pointer);
            yield return new WaitForSecondsRealtime(.22f);
            Assert.That(late,Is.Not.Null);
            hold.OnPointerUp(pointer);
            pending.SetResult(late);
            yield return null;
            Assert.That(purchase.transform.GetChild(purchase.transform.childCount-1).gameObject.activeSelf,Is.False);
            Assert.That(windows.IsOverlayOpen("shop/purchase"),Is.True);
            purchase.Require<GameButton>("cancel").onClick.Invoke();
            yield return null;
            Assert.That(writes,Is.Zero);
            weapon.Require<GameButton>("action").onClick.Invoke();
            purchase.Require<GameButton>("confirm").onClick.Invoke();
            yield return null;
            Assert.That(writes,Is.EqualTo(1));
            Assert.That(command.offerId,Is.EqualTo("s1_speed_w"));
            Assert.That(command.quantity,Is.EqualTo(1));
            Assert.That(command.revision,Is.EqualTo("quoted"));
            Assert.That(windows.IsOverlayOpen("shop/season-directory"),Is.True);
            Assert.That(catalog.Require<GameText>("balance").text,Is.EqualTo(2800.ToString("N0")));
            Assert.That(weapon.Require<GameButton>("action").interactable,Is.False);
            Assert.That(weapon.Require<GameText>("stock").text,Is.EqualTo("0/1"));
            Assert.That(catalog.Require<BindingMap>("piece1").Require<GameButton>("action").interactable,Is.True);
            render.Layer();
            SaveFrame(render.Camera,render.Target,render.Root,"shop-speed-received");
            catalog.Require<GameButton>("dismiss").onClick.Invoke();
            var regular=map.Require<ScrollRect>("list").content.Cast<Transform>().Where(o=>o.gameObject.activeSelf)
                .Select(o=>o.GetComponent<BindingMap>()).First(row=>row.Require<GameButton>("action").gameObject.activeSelf);
            regular.Require<GameButton>("action").onClick.Invoke();
            Assert.That(windows.IsOverlayOpen("shop/purchase"),Is.True);
            Assert.That(product.enabled,Is.True);
            Assert.That(product.sprite,Is.SameAs(regular.Require<Image>("icon").sprite));
            Assert.That(hold.Held,Is.Null);
            Assert.That(product.transform.Find("Tile")==null,Is.True);
            purchase.Require<GameButton>("cancel").onClick.Invoke();
            Assert.That(writes,Is.EqualTo(1));
        }

        // 检查通用费用按钮。width（int）为按钮设计宽度，返回 void，验证布局重算后长金额仍在独立区域内。
        [TestCase(250)]
        [TestCase(310)]
        [TestCase(420)]
        public void DefaultPurchaseKeepsAmountsInsideThePlate(int width)
        {
            using var render = new AnchorRenderScope(new Vector2Int(1920,1080));
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Common/Res/Prefab/Styles/GreenCost/ConfirmButton.prefab"),render.Root.transform,false);
            var button = (RectTransform)root.transform;
            button.sizeDelta = new Vector2(width,68);
            var map = root.GetComponent<BindingMap>();
            var amount = map.Require<GameText>("cost");
            amount.text = "2,147,483,647";
            var plate = map.Require<Image>("costPlate").rectTransform;
            var icon = map.Require<Image>("costIcon").rectTransform;
            LayoutRebuilder.ForceRebuildLayoutImmediate(button);
            Canvas.ForceUpdateCanvases();
            amount.ForceMeshUpdate(true);
            Assert.That(plate.localPosition.x+plate.rect.xMin-button.rect.xMin, Is.GreaterThan(width*.04f));
            var rect = amount.rectTransform;
            Assert.That(rect.localPosition.x+rect.rect.xMin, Is.GreaterThan(icon.localPosition.x+icon.rect.xMax));
            Assert.That(rect.localPosition.x+rect.rect.xMax, Is.LessThan(plate.localPosition.x+plate.rect.xMax));
            Assert.That(amount.textInfo.lineCount,Is.EqualTo(1));
            Assert.That(amount.textInfo.characterCount,Is.EqualTo(amount.text.Length));
            Assert.That(amount.textBounds.size.x,Is.LessThanOrEqualTo(rect.rect.width+.5f));
        }

        // 验证普通购买按钮余额不足时仍可读，长金额完整限制在币种图标与底板右缘之间。无参数，返回 void，断言失败即回归。
        [Test]
        public void RegularPurchaseKeepsPriceLegibleAndBlocksAnUnaffordableOrder()
        {
            using var render=new AnchorRenderScope(new Vector2Int(1920,1080));
            var root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab"),render.Root.transform,false);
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
                var bounds=(RectTransform)button.transform;
                var token=map.Require<Image>("currencyIcon").rectTransform;
                var zone=price.rectTransform;
                float left=plate.rectTransform.anchoredPosition.x+plate.rectTransform.rect.xMin;
                float right=plate.rectTransform.anchoredPosition.x+plate.rectTransform.rect.xMax;
                Assert.That(left-bounds.rect.xMin,Is.GreaterThanOrEqualTo(bounds.rect.width*.04f));
                Assert.That(zone.anchoredPosition.x+zone.rect.xMin,Is.GreaterThanOrEqualTo(token.anchoredPosition.x+token.rect.xMax+1));
                Assert.That(zone.anchoredPosition.x+zone.rect.xMax,Is.LessThanOrEqualTo(right-5));
                Canvas.ForceUpdateCanvases();
                price.text="2,147,483,647";
                Canvas.ForceUpdateCanvases();
                price.ForceMeshUpdate(true);
                Assert.That(price.textInfo.lineCount,Is.EqualTo(1));
                Assert.That(price.textInfo.characterCount,Is.EqualTo(price.text.Length));
                Assert.That(price.textBounds.size.x,Is.LessThanOrEqualTo(zone.rect.width+.5f));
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
