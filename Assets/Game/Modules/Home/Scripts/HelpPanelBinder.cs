using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Home
{
    public sealed class HelpPanelBinder : IDisposable
    {
        readonly HelpPanel view;
        readonly HelpCatalog catalog;
        readonly IAssetService assets;
        readonly BindingScope scope;
        readonly List<GameObject> categoryRows = new List<GameObject>();
        readonly List<GameObject> groupRows = new List<GameObject>();
        readonly Dictionary<string, Image> categoryMarks = new Dictionary<string, Image>(StringComparer.Ordinal);
        readonly Dictionary<string, Image> groupMarks = new Dictionary<string, Image>(StringComparer.Ordinal);
        readonly List<Action> unhook = new List<Action>();
        BindingScope categoriesScope, groupsScope, pictureScope;
        CancellationTokenSource scrollHintLifetime;
        HelpCatalog.Selection selection;
        HelpCatalog.Page[] pages = Array.Empty<HelpCatalog.Page>();
        int pageIndex;
        string groupContext;
        bool disposed,closing;

        public string CategoryId => selection?.categoryId;
        public int PageIndex => pageIndex;
        public Task ContentReady { get; private set; } = Task.CompletedTask;

        public HelpPanelBinder(HelpPanel view, HelpCatalog catalog, IAssetService assets,
            BindingScope scope, Action close, string shortcutId = "")
        {
            this.view = view ?? throw new ArgumentNullException(nameof(view));
            this.catalog = catalog?.ForCurrentFeatures() ?? throw new ArgumentNullException(nameof(catalog));
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
            this.scope = scope ?? throw new ArgumentNullException(nameof(scope));
            if (close == null) throw new ArgumentNullException(nameof(close));
            scope.Token.ThrowIfCancellationRequested();
            var map = view.Map;
            map.Require<GameButton>("close").BindBack(scope,async ()=>
            {
                if(disposed||closing)return;
                closing=true;
                pictureScope?.Dispose();
                await view.SetVisibleAsync(false);
                if(!scope.Token.IsCancellationRequested&&!disposed)close();
            });
            Hook(map.Require<GameButton>("previous"), () => ChangePage(-1));
            Hook(map.Require<GameButton>("next"), () => ChangePage(1));
            map.Require<GameText>("previousCaption").text = catalog.Text("prev_text");
            map.Require<GameText>("nextCaption").text = catalog.Text("next_text");
            scope.Add(Dispose);
            BindScrollHint();
            Select(shortcutId);
            view.OpenScoped(new UIPanelBase.Panels(scope.Token),scope);
        }

        void BindScrollHint()
        {
            scrollHintLifetime=CancellationTokenSource.CreateLinkedTokenSource(scope.Token);
            foreach(string prefix in new[]{"group","category","body"})
                BindScrollHint(prefix,scrollHintLifetime.Token);
        }

        void BindScrollHint(string prefix,CancellationToken lifetimeToken)
        {
            var scroll=view.Map.Require<ScrollRect>(prefix+"Scroll");
            var hint=view.Map.Require<CanvasGroup>(prefix+"ScrollHint");
            var events=scroll.GetComponent<EventTrigger>();
            if(!events)events=scroll.gameObject.AddComponent<EventTrigger>();
            bool dragging=false;
            float visibleUntil=0;
            UnityAction<Vector2> moved=_=>
            {
                if(disposed||!hint||scope.Token.IsCancellationRequested)return;
                visibleUntil=Time.unscaledTime+.2f;
                hint.alpha=1;
            };
            var began=new EventTrigger.Entry{eventID=EventTriggerType.BeginDrag};
            began.callback.AddListener(_=>dragging=true);
            var ended=new EventTrigger.Entry{eventID=EventTriggerType.EndDrag};
            ended.callback.AddListener(_=>{dragging=false;visibleUntil=Time.unscaledTime+.2f;});
            events.triggers.Add(began);events.triggers.Add(ended);
            scroll.onValueChanged.AddListener(moved);
            unhook.Add(()=>
            {
                if(scroll)scroll.onValueChanged.RemoveListener(moved);
                if(events){events.triggers.Remove(began);events.triggers.Remove(ended);}
                if(hint)hint.alpha=0;
            });
            _=FadeHint(lifetimeToken);

            async Task FadeHint(CancellationToken token)
            {
                try
                {
                    while(!token.IsCancellationRequested&&hint)
                    {
                        if(!dragging)hint.alpha=Mathf.Clamp01((visibleUntil-Time.unscaledTime)/.2f);
                        await Task.Yield();
                    }
                }
                finally{if(hint)hint.alpha=0;}
            }
        }

        public void Select(string shortcutId)
        {
            if (disposed) return;
            var next = catalog.Resolve(shortcutId);
            bool groupChanged = selection == null || selection.groupId != next.groupId;
            selection = next;
            if (groupRows.Count == 0 || groupContext != catalog.GroupById(next.groupId).type) BuildGroups();
            if (groupChanged) BuildCategories();
            foreach (var pair in groupMarks) pair.Value.enabled = pair.Key == selection.groupId;
            foreach (var pair in categoryMarks) pair.Value.enabled = pair.Key == selection.categoryId;
            view.Map.Require<GameText>("title").text = catalog.Text(catalog.GroupById(selection.groupId).nameKey);
            pages = catalog.PagesFor(selection.categoryId);
            pageIndex = 0;
            DisplayPage();
            if (groupChanged) RevealCategory();
        }

        void BuildGroups()
        {
            groupsScope?.Dispose();
            Clear(groupRows); groupMarks.Clear();
            groupsScope = new BindingScope(scope.Token);
            var parent = view.Map.Require<ScrollRect>("groupScroll").content;
            var template = view.Map.Require<BindingMap>("groupTemplate");
            var group = catalog.GroupById(selection.groupId);
            groupContext = group.type;
            foreach (var item in catalog.VisibleGroups(group.type))
            {
                var row = Clone(template.gameObject, parent, groupRows);
                var map = row.GetComponent<BindingMap>();
                map.Require<GameText>("caption").text = catalog.Text(item.nameKey);
                groupMarks.Add(item.id, map.Require<Image>("selected"));
                Hook(map.Require<GameButton>("button"), () => Select(item.id), groupsScope);
            }
        }

        void BuildCategories()
        {
            categoriesScope?.Dispose();
            Clear(categoryRows); categoryMarks.Clear();
            categoriesScope = new BindingScope(scope.Token);
            var parent = view.Map.Require<ScrollRect>("categoryScroll").content;
            foreach (var menu in catalog.MenusFor(selection.groupId))
            {
                var categories = catalog.CategoriesFor(menu.id);
                if (categories.Length == 0) continue;
                var heading = Clone(view.Map.Require<RectTransform>("menuTemplate").gameObject, parent, categoryRows);
                heading.GetComponentInChildren<GameText>().text = catalog.Text(menu.nameKey);
                foreach (var item in categories)
                {
                    var row = Clone(view.Map.Require<BindingMap>("categoryTemplate").gameObject, parent, categoryRows);
                    var map = row.GetComponent<BindingMap>();
                    map.Require<GameText>("caption").text = catalog.Text(item.nameKey);
                    categoryMarks.Add(item.id, map.Require<Image>("selected"));
                    Hook(map.Require<GameButton>("button"), () => Select(item.id), categoriesScope);
                }
            }
        }

        static GameObject Clone(GameObject template, RectTransform parent, List<GameObject> rows)
        {
            var instance = Object.Instantiate(template, parent, false);
            instance.name = template.name;
            instance.SetActive(true);
            rows.Add(instance);
            return instance;
        }

        void RevealCategory()
        {
            var scroll = view.Map.Require<ScrollRect>("categoryScroll");
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            if (!categoryMarks.TryGetValue(selection.categoryId, out var selected)) return;
            var row = (RectTransform)selected.transform.parent;
            float overflow = Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height);
            scroll.verticalNormalizedPosition = overflow > 0 ?
                1 - Mathf.Clamp(-row.anchoredPosition.y - scroll.viewport.rect.height * .45f, 0, overflow) / overflow : 1;
        }

        void ChangePage(int delta)
        {
            if (disposed || pages.Length == 0) return;
            int next = Mathf.Clamp(pageIndex + delta, 0, pages.Length - 1);
            if (next == pageIndex) return;
            pageIndex = next;
            DisplayPage();
        }

        void DisplayPage()
        {
            pictureScope?.Dispose();
            pictureScope = null;
            var map = view.Map;
            var page = pages[pageIndex];
            map.Require<GameText>("pageTitle").text = catalog.Text(page.nameKey);
            map.Require<GameText>("description").text = catalog.Text(page.descriptionKey);
            string amount = (pageIndex + 1).ToString(CultureInfo.InvariantCulture) + "/" + pages.Length.ToString(CultureInfo.InvariantCulture);
            map.Require<GameText>("pageNumber").text = catalog.Text("page_text").Replace("#page#", amount);
            Pagination(map.Require<GameButton>("previous"), pageIndex > 0);
            Pagination(map.Require<GameButton>("next"), pageIndex + 1 < pages.Length);
            var body = map.Require<ScrollRect>("bodyScroll");
            LayoutRebuilder.ForceRebuildLayoutImmediate(body.content);
            body.StopMovement(); body.verticalNormalizedPosition = 1;
            var picture = map.Require<Image>("picture");
            picture.sprite = null; picture.enabled = false;
            if (string.IsNullOrEmpty(page.imageAddress)) { ContentReady = Task.CompletedTask; return; }
            pictureScope = new BindingScope(scope.Token);
            ContentReady = LoadPicture(page.imageAddress, pictureScope, picture);
        }

        async Task LoadPicture(string address, BindingScope owner, Image picture)
        {
            using var timer = CancellationTokenSource.CreateLinkedTokenSource(owner.Token);
            try
            {
                var pending = assets.LoadAsync<Sprite>(address, owner);
                var timeout = Task.Delay(TimeSpan.FromSeconds(15), timer.Token);
                if (await Task.WhenAny(pending, timeout) != pending)
                {
                    _ = Observe(pending);
                    if (!owner.Token.IsCancellationRequested) owner.Dispose();
                    return;
                }
                var sprite = await pending;
                if (disposed || owner.Token.IsCancellationRequested || pictureScope != owner || !picture) return;
                picture.sprite = sprite;
                picture.enabled = sprite;
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (!disposed && pictureScope == owner)
                    Debug.LogWarning("Help picture could not be loaded: " + address + " (" + error.GetType().Name + ").");
            }
            finally { timer.Cancel(); }
        }

        static async Task Observe(Task task)
        {
            try { await task; }
            catch (Exception) { /* Late faults belong to a cancelled/timed-out page scope. */ }
        }

        static void Pagination(GameButton button, bool enabled)
        {
            button.interactable = enabled;
            Color ink = enabled ? Color.white : (Color)new Color32(255,255,255,127);
            foreach (var image in button.GetComponentsInChildren<Image>())
                if(image!=button.targetGraphic)image.color=ink;
            foreach (var text in button.GetComponentsInChildren<GameText>()) text.color=ink;
        }

        void Hook(GameButton button, Action action, BindingScope owner = null)
        {
            button.KeepBrightnessOnPress = true;
            UnityAction handler = () => { if (!disposed) action(); };
            button.onClick.AddListener(handler);
            Action release = () => { if (button) button.onClick.RemoveListener(handler); };
            if (owner == null) unhook.Add(release); else owner.Add(release);
        }

        static void Clear(List<GameObject> rows)
        {
            foreach (var row in rows)
                if (row) { row.SetActive(false); Object.Destroy(row); }
            rows.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            scrollHintLifetime?.Cancel();scrollHintLifetime?.Dispose();scrollHintLifetime=null;
            if(view.Root)view.Root.SetActive(false);
            pictureScope?.Dispose(); categoriesScope?.Dispose(); groupsScope?.Dispose();
            foreach (var release in unhook) release();
            unhook.Clear();
            Clear(categoryRows); Clear(groupRows);
            categoryMarks.Clear(); groupMarks.Clear();
        }
    }
}
