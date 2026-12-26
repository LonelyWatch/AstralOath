using System;
using AstralOath.Client.CharacterPresentation;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class DevelopmentGmWindowBinder
    {
        private const string Overlay = "development-gm";
        private readonly DevelopmentGmWindow view;
        private readonly WindowCoordinator windows;
        private readonly DevelopmentGmApi api;
        private readonly ILocaleService locale;
        private readonly Func<string, string, string> itemName;
        private readonly Action reconcile;
        private readonly Func<Task> refreshPage;
        private readonly List<(GameButton button, string key)> rows = new List<(GameButton, string)>();
        private BindingScope opening;
        private UIPanelBase.Panels panels;
        private GmSnapshot snapshot;
        // Login-owned intent survives closing and reopening the panel after an ambiguous POST.
        private GmAction pending;
        private string kind = "set", selected;
        private BindingScope reading;
        private Task write;
        private bool pageChanged;
        private int fps;
        private bool inBattle;
        private const string TowerKey = "towerStage";
        private Func<string, string, Sprite> artwork;
        private RookieRewardArt rewardIcons;
        private CharacterUiArt characterArt;
        private HeroArtImages heroImages;
        internal void ConfigureCharacterArtwork(CharacterUiArt art) => characterArt = art ?? throw new ArgumentNullException(nameof(art));

        /// <summary>art 为登录期共用的邮件奖励图集，允许未加载。无返回值，材料图标优先按配置键查找。</summary>
        internal void ConfigureRewardIcons(RookieRewardArt art) => rewardIcons = art;

        internal void ConfigureArtwork(Func<string, string, Sprite> resolve) => artwork = resolve ?? throw new ArgumentNullException(nameof(resolve));

        internal DevelopmentGmWindowBinder(DevelopmentGmWindow view, WindowCoordinator windows, DevelopmentGmApi api,
            ILocaleService locale, Func<string, string, string> itemName, Action reconcile, Func<Task> refreshPage)
        {
            this.view = view;
            this.windows = windows;
            this.api = api;
            this.locale = locale;
            this.itemName = itemName;
            this.reconcile = reconcile;
            this.refreshPage = refreshPage;
        }

        internal void Install(BindingScope owner)
        {
            panels = new UIPanelBase.Panels(owner.Token);
            OwnMail(owner);
            view.Show();
            var canvas = view.Root.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 150;
            view.Root.AddComponent<GraphicRaycaster>();
            var entry = view.Button("entry");
            var entryDrag = new DevelopmentGmEntryDrag(entry, owner);
            var home = view.Root.transform.parent;
            GameObject battleArea = null;
            void AttachToScene(Scene previous, Scene next)
            {
                entryDrag.Cancel();
                windows.CloseOverlay(Overlay);
                if (next.path == BattleOnlineLaunch.ScenePath)
                {
                    var hud = next.GetRootGameObjects().Select(root => root.GetComponentInChildren<BattleHudPreview>(true)).FirstOrDefault(item => item);
                    if (!hud) return;
                    battleArea = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("GM battle safe area"), typeof(RectTransform), typeof(SafeAreaLayout));
                    battleArea.transform.SetParent(hud.transform, false);
                    view.Root.transform.SetParent(battleArea.transform, false);
                    // The transition has just suspended all home canvases, including this nested canvas.
                    canvas.enabled = true;
                    canvas.worldCamera = hud.GetComponent<Canvas>().worldCamera;
                    canvas.overrideSorting = true;
                    canvas.sortingOrder = 32000; // Below the online entry gate, above battle HUD and result.
                    inBattle = true;
                }
                else if (inBattle && home)
                {
                    view.Root.transform.SetParent(home, false);
                    canvas.worldCamera = home.GetComponentInParent<Canvas>().worldCamera;
                    canvas.overrideSorting = true;
                    canvas.sortingOrder = 150;
                    if (battleArea) Object.Destroy(battleArea);
                    battleArea = null;
                    inBattle = false;
                }
            }
            SceneManager.activeSceneChanged += AttachToScene;
            owner.Add(() =>
            {
                SceneManager.activeSceneChanged -= AttachToScene;
                if (battleArea) Object.Destroy(battleArea);
            });
            Listen(entry, owner, () => windows.ShowOverlay(Overlay, Open));
            owner.Add(() => { if (view.Root) view.Hide(); });
        }

        private void Open(BindingScope scope)
        {
            opening = scope;
            heroImages = characterArt == null ? null : new HeroArtImages(characterArt, scope);
            fps = 0;
            panels.OpenScoped(view.Panel, scope);
            var events = EventSystem.current;
            var previousSelection = events ? events.currentSelectedGameObject : null;
            if (events) events.SetSelectedGameObject(view.Button("close").gameObject);
            foreach (var control in view.Panel.GetComponentsInChildren<Selectable>(true))
                control.navigation = new Navigation { mode = Navigation.Mode.None };
            view.Filter.SetTextWithoutNotify("");
            scope.Add(() =>
            {
                opening = null;
                ClearRows();
                if (events && previousSelection && previousSelection.activeInHierarchy)
                    events.SetSelectedGameObject(previousSelection);
            });
            void Tab(string button, string next) => Listen(view.Button(button), scope, () =>
            {
                CloseChoices();
                kind = next;
                view.Filter.SetTextWithoutNotify("");
                Select(null);
                Draw();
            });
            Tab("resources", "set");
            Tab("inventory", "hero");
            Tab("forge", "forgeEquipment");
            Tab("diagnostics", "diagnostics");
            Tab("mail", "mail");
            foreach (var category in new[] { "hero", "artifact", "equipment" }) Tab(category, category);
            view.Filter.onValueChanged.AddListener(Search);
            scope.Add(() => view.Filter.onValueChanged.RemoveListener(Search));
            void Search(string _) { Select(null); DrawRows(); }

            view.Button("close").Bind(scope, _ => CloseAsync());
            view.Button("refresh").Bind(scope, _ => kind == "mail" ? LoadMailCatalogAsync(scope) : FetchAsync(scope, true));
            void Submit()
            {
                if (reading != scope && (write == null || write.IsCompleted)) write = SubmitAsync(scope);
            }
            Listen(view.Button("submit"), scope, Submit);
            BindGmControls(scope);
            BindForge(scope);
            BindMail(scope);
            Listen(view.Button("forgeMake"), scope, Submit);
            Listen(view.Button("copy"), scope, () =>
            {
                GUIUtility.systemCopyBuffer = Report();
                Status("copied");
            });

            Select(null);
            Draw();
            _ = MeasureFramesAsync(scope.Token);
            _ = FetchAsync(scope, false);
        }

        private static void Listen(GameButton button, BindingScope scope, UnityAction action)
        {
            button.onClick.AddListener(action);
            scope.Add(() => button.onClick.RemoveListener(action));
        }

        private async Task CloseAsync()
        {
            windows.CloseOverlay(Overlay);
            if (write != null) await write;
            if (opening == null && pageChanged)
            {
                pageChanged = false;
                await refreshPage();
            }
        }

        private async Task FetchAsync(BindingScope scope, bool refreshData)
        {
            if (opening != scope || scope.Token.IsCancellationRequested || reading == scope) return;
            reading = scope;
            if (refreshData) Reconcile();
            view.Label("status").text = "";
            try
            {
                var next = await DelayedLoadingHint.RunAsync(async () =>
                {
                    if (write != null) await write;
                    scope.Token.ThrowIfCancellationRequested();
                    return await api.SendAsync(null, scope.Token);
                }, () =>
                {
                    if (opening == scope && reading == scope && kind != "mail") Status("loading");
                }, scope.Token);
                scope.Token.ThrowIfCancellationRequested();
                if (opening != scope) return;
                snapshot = next;
                Draw(true);
                if (kind != "mail") Status(pending == null ? "refreshed" : "uncertain", pending?.key, pending?.value);
            }
            catch (OperationCanceledException) when (scope.Token.IsCancellationRequested) { }
            catch (GmRejectedException error) { if (opening == scope && kind != "mail") ShowRejection(error); }
            catch (Exception) { if (opening == scope && kind != "mail") Status("offline"); }
            finally { if (reading == scope) reading = null; }
        }

        private void Reconcile()
        {
            pageChanged = true;
            reconcile();
        }

        private async Task SubmitAsync(BindingScope scope)
        {
            if (pending == null && kind == "forgeEquipment")
            {
                pending = ForgeRequest(out string error);
                if (pending == null) { view.Label("status").text = error; return; }
            }
            else if (pending == null)
            {
                if (selected == null) { Status("select"); return; }
                bool skipping = kind == "set" && selected == TowerKey;
                if (!int.TryParse(view.Amount.text, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) ||
                    skipping && (amount < 1 || amount > snapshot.towerMaxStage) ||
                    !skipping && (kind == "set" && amount > 1_000_000_000 || kind != "set" && (amount < 1 || amount > 10)))
                {
                    Status(skipping ? "towerRange" : kind == "set" ? "setAmount" : "grantAmount", snapshot.towerMaxStage);
                    return;
                }
                pending = new GmAction { requestId = Guid.NewGuid().ToString("N"), action = skipping ? "towerSkip" : kind,
                    key = skipping ? "stage" : selected, value = amount };
            }

            if (pending is GmForgeAction)
            {
                sendingForge = true;
                DrawForge();
            }
            else
            {
                view.Amount.interactable = false;
                RefreshNumbers();
            }
            Status("sending");
            try
            {
                snapshot = await api.SendAsync(pending, scope.Token);
                pending = null;
                Reconcile();
                if (opening == scope) { Draw(true); Status("success"); }
            }
            catch (GmRejectedException error)
            {
                pending = null;
                if (opening == scope) { Draw(true); ShowRejection(error); }
            }
            catch (Exception)
            {
                Reconcile();
                if (opening == scope)
                {
                    try { snapshot = await api.SendAsync(null, scope.Token); }
                    catch (Exception) { /* The original POST still needs an idempotent retry. */ }
                    if (opening == scope) { Draw(true); Status("uncertain", pending.key, pending.value); }
                }
            }
            finally
            {
                if (sendingForge)
                {
                    sendingForge = false;
                    if (opening == scope) DrawForge();
                }
            }
        }

        private string T(string key, params object[] args) => GameText.Format(locale, "gm." + key, args);
        private void Status(string key, params object[] args)
        {
            string status = T(key, args);
            view.Label("status").text = inBattle ? T("battleStatus", status) : status;
        }

        private void ShowRejection(GmRejectedException error)
        {
            if (error.Code == "gm_inventory_full" || error.Code == "equipment_inventory_full") Status("full");
            else if (error.Code == "invalid_gm_forge") Status("forgeInvalid");
            else if (error.Status == 404) Status("disabled");
            else if (error.Status == 401) Status("expired");
            else Status("rejected", error.Status);
        }

        private void Draw(bool preservePosition = false)
        {
            CloseChoices();
            view.RequestLayout();
            bool diag = kind == "diagnostics";
            bool forge = kind == "forgeEquipment";
            bool mail = kind == "mail";
            bool inventory = !diag && !forge && !mail && kind != "set";
            view.Editor.SetActive(!diag && !forge && !mail);
            view.ForgePanel.SetActive(forge);
            view.MailPanel.SetActive(mail);
            view.InventoryKinds.SetActive(inventory);
            view.Label("report").gameObject.SetActive(diag);
            view.Button("copy").gameObject.SetActive(diag);
            foreach (var tab in new[] { "resources", "inventory", "forge", "diagnostics", "mail", "hero", "artifact", "equipment" })
            {
                bool active = tab == kind || tab == "resources" && kind == "set" || tab == "inventory" && inventory ||
                    tab == "forge" && forge;
                var button = view.Button(tab);
                button.interactable = !active;
                button.GetComponentInChildren<GameText>(true).color = active ? new Color32(251, 209, 128, 255) : Color.white;
            }
            view.Label("report").text = diag ? Report() : "";
            view.Label("submitLabel").text = T(pending != null ? "retry" : kind == "set" ? "submit" : "grant");
            view.Label("amountLabel").text = T(kind == "set" ? "targetBalance" : "grantCount");
            if (forge) DrawForge();
            if (mail) DrawMail();
            DrawRows(preservePosition);
        }

        private void DrawRows(bool preservePosition = false)
        {
            view.RequestLayout();
            float position = view.Items.verticalNormalizedPosition;
            ClearRows();
            if (snapshot == null || kind == "diagnostics" || kind == "forgeEquipment" || kind == "mail") return;
            IEnumerable<string> keys = kind switch
            {
                "set" => snapshot.resources.Select(row => row.key).Concat(snapshot.towerMaxStage > 0 ? new[] { TowerKey } : Array.Empty<string>()),
                "hero" => snapshot.heroes,
                "artifact" => snapshot.artifacts,
                _ => snapshot.equipment
            };
            string filter = view.Filter.text.Trim();
            var characterRows = new List<(Image image, string id)>();
            foreach (string key in keys)
            {
                string name = Name(key);
                string label = kind == "set" ? name + "    " + Balance(key).ToString("N0") : name == key ? key : name + "   " + key;
                if (key.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                    label.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var row = Object.Instantiate(view.Row, view.Items.content, false);
                rows.Add((row, key));
                row.GetComponentInChildren<GameText>(true).text = name;
                var icon = row.transform.Find(NodeLabel.Path("ItemIcon"))?.GetComponent<Image>();
                if (icon)
                {
                    var resource = kind == "set" ? snapshot.resources.FirstOrDefault(item => item.key == key) : null;
                    var iconId = !string.IsNullOrEmpty(resource?.icon) ? resource.icon : key;
                    var registered = resource != null && rewardIcons ? rewardIcons.Icon(iconId) : null;
                    icon.sprite = registered ? registered : artwork?.Invoke(kind, iconId);
                    bool heroImage = kind == "hero" && heroImages != null;
                    icon.gameObject.SetActive(heroImage || icon.sprite);
                    if (heroImage) characterRows.Add((icon, key));
                }
                var quantity = row.transform.Find(NodeLabel.Path("Owned"))?.GetComponent<GameText>();
                if (quantity)
                {
                    int? owned = kind == "set" ? Balance(key) : snapshot.owned == null ? (int?)null :
                        snapshot.owned.FirstOrDefault(item => item.kind == kind && item.key == key)?.count ?? 0;
                    quantity.text = key == TowerKey && kind == "set" ? T("cardStage", snapshot.towerStage, snapshot.towerMaxStage) :
                        T("cardOwned", owned.HasValue ? owned.Value.ToString("N0") : "—");
                }
                row.GetComponent<GmRowLayout>()?.SetLayoutHorizontal();
                row.onClick.AddListener(() => { if (selected != key) Select(key); });
                row.gameObject.SetActive(true);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(view.Items.content);
            view.Items.verticalNormalizedPosition = preservePosition ? Mathf.Clamp01(position) : 1;
            foreach (var item in characterRows) heroImages.Thumb(item.image, item.id);
            Select(rows.Any(row => row.key == selected) ? selected : rows.FirstOrDefault().key);
        }

        private void ClearRows()
        {
            foreach (var (row, _) in rows)
            {
                var icon = row.transform.Find(NodeLabel.Path("ItemIcon"))?.GetComponent<Image>();
                if (icon) heroImages?.Clear(icon);
                row.gameObject.SetActive(false);
                Object.Destroy(row.gameObject);
            }
            rows.Clear();
        }

        private int Balance(string key) => key == TowerKey ? snapshot.towerStage : snapshot.resources.First(row => row.key == key).value;
        private string Name(string key)
        {
            if (kind != "set") return itemName(kind, key) ?? key;
            if (key == TowerKey) return T("towerStage");
            var resource = snapshot?.resources.FirstOrDefault(row => row.key == key);
            if (!string.IsNullOrEmpty(resource?.name)) return resource.name;
            if (key == "energy") return T("resource.energy");
            try { return T("res." + key); }
            catch (KeyNotFoundException) { return key; }
        }

        private void Select(string key)
        {
            selected = key;
            foreach (var row in rows)
            {
                row.button.interactable = true;
                var selectedOutline = row.button.GetComponent<Outline>();
                if (selectedOutline) selectedOutline.enabled = row.key == key;
            }
            view.Label("selection").text = key == null ? T("select") :
                kind == "set" ? T("balance", Name(key), Balance(key)) : T("template", Name(key), key);
            view.Amount.SetTextWithoutNotify(key == null ? "" : kind == "set" ? Balance(key).ToString(CultureInfo.InvariantCulture) : "1");
            view.Label("submitLabel").text = T(pending != null ? "retry" : kind == "set" ? "submit" : "grant");
            view.Label("amountLabel").text = T(kind == "set" ? "targetBalance" : "grantCount");
            if (key == TowerKey && kind == "set")
            {
                view.Label("selection").text = T("towerHint", snapshot.towerStage, snapshot.towerMaxStage);
                view.Label("submitLabel").text = T(pending == null ? "towerSubmit" : "retry");
                view.Label("amountLabel").text = T("towerTarget");
            }
            AmountRange();
        }

        private string Report() => T("report", Application.version, Application.unityVersion, Application.platform,
            Screen.width, Screen.height, Screen.fullScreenMode, fps > 0 ? fps.ToString() : T("unavailable"), SystemInfo.graphicsDeviceType,
            snapshot?.playerId ?? T("unavailable"), snapshot?.realmId ?? T("unavailable"));

        private async Task MeasureFramesAsync(CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    int frame = Time.frameCount;
                    double start = Time.realtimeSinceStartupAsDouble;
                    await Task.Delay(750, token);
                    token.ThrowIfCancellationRequested();
                    fps = Mathf.RoundToInt((float)((Time.frameCount - frame) / Math.Max(.001, Time.realtimeSinceStartupAsDouble - start)));
                    if (kind == "diagnostics") view.Label("report").text = Report();
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        }
    }
}
