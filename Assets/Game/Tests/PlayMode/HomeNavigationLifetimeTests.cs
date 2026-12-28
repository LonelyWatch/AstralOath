#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.FoundationDemo;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class HomeNavigationLifetimeTests
    {
        sealed class Assets:IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope scope) where T:Object =>
                Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Home/Res/Prefab/"+
                    (address==HomeWindow.Address?"HomeWindow":"HomeMoreMenu")+".prefab"));
        }

        [Test]
        public void RepeatedUiLookupsReuseValidationAndRejectDetachedTargets()
        {
            var menu = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HomeMoreMenu.prefab"));
            var map = menu.GetComponent<BindingMap>();
            var icon = map.Require<Image>("friendsIcon");
            try
            {
                var alloc = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
                if (alloc.isValid) { alloc.FilterToCurrentThread(); alloc.enabled = true; }
                var watch = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    for (int n = 0; n < 2000; ++n) map.Require<Image>("friendsIcon");
                }
                finally
                {
                    watch.Stop();
                    if (alloc.isValid) { alloc.enabled = false; alloc.CollectFromAllThreads(); }
                }
                TestContext.WriteLine($"MENU_BINDINGS lookups=2000 allocSamples={alloc.sampleBlockCount} ms={watch.Elapsed.TotalMilliseconds:F3}");
                if (alloc.isValid) Assert.That(alloc.sampleBlockCount, Is.LessThan(100));
                icon.transform.SetParent(null, false);
                Assert.Throws<InvalidOperationException>(() => map.Require<Image>("friendsIcon"));
                Assert.Throws<InvalidOperationException>(() => map.Validate());
            }
            finally
            {
                if (icon && !icon.transform.parent) Object.DestroyImmediate(icon.gameObject);
                Object.DestroyImmediate(menu);
            }
        }

        [UnityTest]
        public IEnumerator ClosingQuickMenuRepeatedlyPreservesEveryHomeNavigationBinding()
        {
            var canvas=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Home navigation lifecycle"),typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            var events=EventSystem.current?null:new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Home navigation input"),typeof(EventSystem));
            using var screen=new BindingScope(CancellationToken.None);
            BindingScope overlay=null;
            var locale=new LocaleService(new Dictionary<string,IReadOnlyDictionary<string,string>>{
                ["zh"]=new Dictionary<string,string>()},"zh","ja","ja");
            var registry=new UIViewRegistry();registry.Register<HomeWindow>();registry.Register<HomeMoreMenu>();
            var assets=new Assets();
            var views=registry.CreateAsync<HomeWindow>(assets,canvas.transform,screen);
            while(!views.IsCompleted)yield return null;
            var home=views.GetAwaiter().GetResult();
            var menus=registry.CreateAsync<HomeMoreMenu>(assets,canvas.transform,screen);
            while(!menus.IsCompleted)yield return null;
            var menu=menus.GetAwaiter().GetResult();menu.Root.SetActive(false);
            var counts=new Dictionary<string,int>{{"arena",0},{"summon",0},{"shop",0}};
            var transitions=new UIPanelBase.Panels(screen.Token);
            Task Visit(string route){counts[route]++;return Task.CompletedTask;}
            HomeWindowBinder binder=null;
            int settingsVisits = 0, friendVisits = 0;
            Task OpenMenu(CancellationToken token)
            {
                Assert.That(overlay,Is.Null);
                overlay=new BindingScope(screen.Token);
                new HomeMoreMenuBinder(menu,locale,_=>Task.CompletedTask,_=>Task.CompletedTask,()=>{
                    var closing=overlay;overlay=null;closing.Dispose();
                }) { OpenFriends = _ => { friendVisits++; return Task.CompletedTask; }, OpenSettings = _ => { settingsVisits++; return Task.CompletedTask; } }
                    .Open(overlay,transitions,home.Root.GetComponent<BindingMap>().Require<RectTransform>("arenaNavigation"));
                return Task.CompletedTask;
            }
            binder=new HomeWindowBinder(home,locale,_=>Visit("arena"),OpenMenu,_=>Task.CompletedTask,null);
            binder.OpenShop=_=>Visit("shop");
            FeatureNotice notice=null;
            Task Notify(string key,CancellationToken token)
            {
                var layer=new GameObject(NodeLabel.Format("Notice"),typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
                var rect=(RectTransform)layer.transform;
                rect.SetParent(canvas.transform,false);
                rect.anchorMin=Vector2.zero;
                rect.anchorMax=Vector2.one;
                rect.offsetMin=rect.offsetMax=Vector2.zero;
                var sorting=layer.GetComponent<Canvas>();
                sorting.overrideSorting=true;
                sorting.sortingOrder=220;
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/FeatureNotice.prefab");
                notice=FeatureNotice.ForInstance(Object.Instantiate(prefab,rect,false));
                var scope=new BindingScope(token);
                new FeatureNoticeBinder(notice).Open(scope,HomeFeatureLabels.Text(key),"功能尚未完成","点击关闭",()=>{
                    scope.Dispose();
                    Object.Destroy(layer);
                    notice=null;
                });
                return Task.CompletedTask;
            }
            binder.ConfigureNavigation(null,_=>Visit("summon"),Notify);
            try
            {
                binder.OpenAsync(screen).GetAwaiter().GetResult();
                yield return new WaitForSecondsRealtime(.1f);
                yield return Capture(canvas,"home-before-menu");
                foreach(var route in counts.Keys.ToArray())Click(home.Feature(route));
                var navigation = home.Root.GetComponent<BindingMap>().Require<RectTransform>("arenaNavigation");
                var originalParent = navigation.parent;
                var originalPosition = navigation.anchoredPosition;
                var map = menu.Root.GetComponent<BindingMap>();
                var drawer = map.Require<RectTransform>("drawer");
                var shade = map.Require<CanvasGroup>("shade").GetComponent<Image>();
                float travel = drawer.rect.height * (377f / 720f);
                void CheckJoined()
                {
                    Assert.That(navigation.anchoredPosition.x - originalPosition.x,
                        Is.EqualTo(drawer.anchoredPosition.x - travel).Within(.1f),
                        "The lobby navigation and the drawer must move as a single strip.");
                    Assert.That(menu.Feature("arena").gameObject.activeSelf,Is.False,
                        "A second navigation strip must never appear through a fading drawer.");
                }
                for(int round=0;round<3;round++)
                {
                    var originalRight = home.Arena.transform.position.x;
                    Click(home.More);
                    Assert.That(home.Arena.gameObject.activeInHierarchy,Is.True);
                    Assert.That(home.Arena.transform.position.x, Is.EqualTo(originalRight).Within(1f),
                        "The original navigation must remain at its shown position on the first opening frame.");
                    yield return new WaitForSecondsRealtime(.3f);
                    Assert.That(navigation.parent,Is.SameAs(originalParent));
                    Assert.That(home.Arena.transform.position.x,Is.LessThan(originalRight-10f));
                    Assert.That(menu.Feature("arena").gameObject.activeInHierarchy,Is.False);
                    Assert.That(menu.Root.activeInHierarchy,Is.True);
                    if (round == 0)
                    {
                        Click(home.Arena);
                        Assert.That(counts["arena"], Is.EqualTo(2));
                    }
                    yield return Capture(canvas,"menu-open-"+round);
                    var icon=map.Require<Image>("friendsIcon");
                    var caption=map.Require<GameText>("friendsCaption");
                    var badge=map.Require<GameObject>("friendsLock");
                    Assert.That(icon.color,Is.EqualTo(Color.white),"Available friend icon still dimmed.");
                    Assert.That(caption.color.a,Is.EqualTo(1f),"Available friend label still dimmed.");
                    Assert.That(badge.activeSelf,Is.False,"Available friend entry still locked.");
                    var friend=menu.Feature("friends");
                    Canvas.ForceUpdateCanvases();
                    var pointer=new PointerEventData(EventSystem.current)
                    {
                        position=RectTransformUtility.WorldToScreenPoint(null,icon.transform.position),
                        button=PointerEventData.InputButton.Left
                    };
                    var hits=new List<RaycastResult>();
                    EventSystem.current.RaycastAll(pointer,hits);
                    Assert.That(hits,Is.Not.Empty);
                    var pressed=ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,pointer,ExecuteEvents.pointerDownHandler);
                    Assert.That(pressed,Is.SameAs(friend.gameObject));
                    Assert.That(icon.overrideSprite,Is.Not.SameAs(icon.sprite),"The available friend entry needs its pressed icon.");
                    Assert.That(SourceAssetKey.Of(icon.overrideSprite),Is.EqualTo("renew_icon_quick_friend_p"));
                    Assert.That(friend.FeedbackSound,Is.EqualTo(menu.Feature("heroes").FeedbackSound));
                    if(round==0) yield return Capture(canvas,"menu-friends-held");
                    ExecuteEvents.Execute(pressed,pointer,ExecuteEvents.pointerUpHandler);
                    Assert.That(icon.overrideSprite,Is.SameAs(icon.sprite));
                    Assert.That(friendVisits,Is.EqualTo(round));
                    if(round==0) yield return Capture(canvas,"menu-friends-released");
                    var guild=(RectTransform)menu.Feature("guild").transform;
                    var lockSprite=badge.GetComponent<Image>().sprite;
                    Assert.That(drawer.GetComponentsInChildren<Image>().Any(image=>image.sprite==lockSprite &&
                        guild.rect.Contains(guild.InverseTransformPoint(image.transform.position))),Is.True,
                        "Unavailable guild should retain its lock.");
                    Click(menu.Feature("friends"));
                    Assert.That(friendVisits, Is.EqualTo(round + 1));
                    Click(menu.Feature("settings"));
                    Assert.That(settingsVisits, Is.EqualTo(round + 1));
                    float openX = navigation.anchoredPosition.x;
                    Click(map.Require<GameButton>("close"));
                    Assert.That(overlay,Is.Null, "Close must release the logical overlay immediately.");
                    Assert.That(navigation.anchoredPosition.x,Is.EqualTo(openX).Within(.1f),
                        "The closing frame must keep the last drawn position, without snapping home.");
                    CheckJoined();
                    Assert.That(menu.Root.GetComponent<CanvasGroup>().interactable,Is.False);
                    Assert.That(menu.Root.GetComponent<CanvasGroup>().blocksRaycasts,Is.True);
                    bool slid = false;
                    float deadline = Time.realtimeSinceStartup + 2f;
                    while (menu.Root.activeInHierarchy && Time.realtimeSinceStartup < deadline)
                    {
                        CheckJoined();
                        slid |= drawer.anchoredPosition.x > .1f && drawer.anchoredPosition.x < travel - .1f;
                        yield return null;
                    }
                    Assert.That(slid, Is.True, "The drawer must move out across multiple frames.");
                    Assert.That(overlay,Is.Null);
                    Assert.That(menu.Root.activeInHierarchy,Is.False);
                    Assert.That(navigation.parent,Is.SameAs(originalParent));
                    Assert.That(navigation.anchoredPosition,Is.EqualTo(originalPosition));
                    // The unavailable feature covers the lobby with a separate sorted canvas.
                    // Its dismissal must leave the same drawing and input owners as a fresh home.
                    Click(home.Feature(round==1?"side_story":"episode"));
                    Assert.That(notice,Is.Not.Null);
                    yield return new WaitForSecondsRealtime(.2f);
                    Click(notice.Dismiss);
                    yield return new WaitForSecondsRealtime(.3f);
                    Assert.That(notice,Is.Null);
                    Canvas.ForceUpdateCanvases();
                    foreach(var id in HomeFeatureLabels.Main)
                    {
                        Graphic label=home.Root.GetComponent<BindingMap>().Require<GameText>("featureLabel."+id);
                        Assert.That(label.canvas,Is.SameAs(canvas.GetComponent<Canvas>()),id+" retained drawer canvas");
                        Assert.That(label.canvasRenderer.cull,Is.False,id);
                        Assert.That(label.canvasRenderer.GetInheritedAlpha(),Is.GreaterThan(.01f),id);
                    }
                    var input=navigation.GetComponent<GraphicRaycaster>();
                    Assert.That(input && input.enabled,Is.False,"The drawer's temporary input layer is still active.");
                    yield return Capture(canvas,"home-after-close-"+round);
                    foreach(var route in counts.Keys.ToArray())
                    {
                        Click(home.Feature(route));
                        Assert.That(counts[route],Is.EqualTo(round+2+(route=="arena"?1:0)),route+" lost its navigation after menu close "+round);
                    }
                }
                float transmitted = 1f - shade.color.a;
                if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                    transmitted = Mathf.LinearToGammaSpace(transmitted);
                Assert.That(transmitted, Is.EqualTo(.76f).Within(.015f), "The lobby behind the menu retains about 76% display brightness.");

                // Reverse both ways before either transition has settled.
                Click(home.More);
                float reversalDeadline = Time.realtimeSinceStartup + 2f;
                while (drawer.anchoredPosition.x >= travel - .01f && Time.realtimeSinceStartup < reversalDeadline)
                    yield return null;
                float halfway = drawer.anchoredPosition.x;
                Assert.That(halfway, Is.InRange(.01f,travel-.01f));
                CheckJoined();
                map.Require<GameButton>("outside").onClick.Invoke();
                Assert.That(overlay, Is.Null);
                Assert.That(drawer.anchoredPosition.x, Is.EqualTo(halfway).Within(.1f));
                CheckJoined();
                home.More.onClick.Invoke();
                Assert.That(overlay, Is.Not.Null);
                Assert.That(drawer.anchoredPosition.x, Is.EqualTo(halfway).Within(.1f));
                CheckJoined();
                yield return new WaitForSecondsRealtime(.3f);
                Assert.That(drawer.anchoredPosition.x, Is.EqualTo(0f).Within(.1f));
                CheckJoined();
                var last = overlay;
                overlay = null;
                last.Dispose();
                screen.Dispose();
                Assert.That(navigation.anchoredPosition,Is.EqualTo(originalPosition));
                home.Root.SetActive(true);
                foreach(var route in counts.Keys.ToArray())
                {
                    home.Feature(route).onClick.Invoke();
                    Assert.That(counts[route],Is.EqualTo(route=="arena"?5:4),"A disposed home scope must still release navigation.");
                }
            }
            finally {overlay?.Dispose();Object.Destroy(canvas);if(events)Object.Destroy(events);}
        }

        [UnityTest]
        public IEnumerator OtherPagesSlideQuickMenuAboveContentAndReturnToPage()
        {
            var canvas=new GameObject(NodeLabel.Format("Quick menu host"),typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            scaler.matchWidthOrHeight=1;
            var events=EventSystem.current?null:new GameObject(NodeLabel.Format("Quick menu input"),typeof(EventSystem));
            using var screen=new BindingScope(CancellationToken.None);
            var panels=new UIPanelBase.Panels(screen.Token);
            var registry=new UIViewRegistry();
            registry.Register<HomeMoreMenu>();
            var loading=registry.CreateAsync<HomeMoreMenu>(new Assets(),canvas.transform,screen);
            while(!loading.IsCompleted)yield return null;
            var menu=loading.GetAwaiter().GetResult();
            menu.Root.SetActive(false);
            using var opening=new BindingScope(screen.Token);
            try
            {
                // Cached menu precedes later pages and the mail overlay in hierarchy order.
                var page=new GameObject(NodeLabel.Format("Mail test page"),typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster),typeof(Image));
                var rect=(RectTransform)page.transform;
                rect.SetParent(canvas.transform,false);
                rect.anchorMin=Vector2.zero;
                rect.anchorMax=Vector2.one;
                rect.offsetMin=rect.offsetMax=Vector2.zero;
                var sorting=page.GetComponent<Canvas>();
                sorting.overrideSorting=true;
                sorting.sortingOrder=100;
                yield return null;
                int visits=0;
                var menuMap=menu.Root.GetComponent<BindingMap>();
                var drawer=menuMap.Require<RectTransform>("drawer");
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab");
                var source=prefab.GetComponentsInChildren<BindingMap>(true).Single(m=>m.name==NodeLabel.Format("ActionMore"));
                var entry=Object.Instantiate(source,rect,false);
                entry.name=source.name;
                var area=(RectTransform)entry.transform;
                area.anchorMin=area.anchorMax=area.pivot=Vector2.one;
                area.sizeDelta=new Vector2(102,99);
                area.anchoredPosition=Vector2.zero;
                var button=entry.Require<GameButton>("button");
                Assert.That(button.enabled,Is.False);
                var binder=new HomeMoreMenuBinder(menu,null,_=>Task.CompletedTask,_=>{visits++;return Task.CompletedTask;},opening.Dispose);
                HomeMoreMenuBinder.BindHeader(entry,screen,_=>{
                    binder.Open(opening,panels,null,new[]{button});
                    return Task.CompletedTask;
                });
                yield return null; // The cloned graphic needs its first canvas depth before raycasting.
                Click(button);
                Assert.That(button.GetComponent<CanvasGroup>().alpha,Is.Zero,"The grid and its badge must clear the blue X.");
                Assert.That(drawer.anchoredPosition.x,Is.GreaterThan(0));
                yield return new WaitForSecondsRealtime(.3f);
                Assert.That(drawer.anchoredPosition.x,Is.EqualTo(0).Within(.1f));
                Click(menu.Feature("summon"));
                Assert.That(visits,Is.EqualTo(1));
                Click(menuMap.Require<GameButton>("close"));
                yield return new WaitForSecondsRealtime(.3f);
                Assert.That(menu.Root.activeSelf,Is.False);
                Assert.That(page.activeInHierarchy,Is.True);
                Assert.That(button.GetComponent<CanvasGroup>().alpha,Is.EqualTo(1f));
                Assert.That(button.GetComponent<CanvasGroup>().blocksRaycasts,Is.True);
                screen.Dispose();
                Assert.That(button.enabled || button.targetGraphic.raycastTarget,Is.False);
            }
            finally {Object.Destroy(canvas);if(events)Object.Destroy(events);}
        }

        static void Click(GameButton button)
        {
            Canvas.ForceUpdateCanvases();
            var box=(RectTransform)button.transform;
            var pointer=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,box.TransformPoint(box.rect.center))};
            var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
            Assert.That(hits.Count,Is.GreaterThan(0),button.name+" at "+pointer.position+" active="+button.gameObject.activeInHierarchy);
            Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject),Is.EqualTo(button.gameObject));
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,pointer,ExecuteEvents.pointerClickHandler);
        }

        static IEnumerator Capture(GameObject canvas,string name)
        {
            string directory=Environment.GetEnvironmentVariable("ASTRAL_HOME_MENU_CAPTURE_DIR");
            if(string.IsNullOrEmpty(directory))yield break;
            Directory.CreateDirectory(directory);
            yield return MailPresentationTests.Frame(canvas,name,2464,1200,"ASTRAL_HOME_MENU_CAPTURE_DIR");
        }
    }
}
#endif
