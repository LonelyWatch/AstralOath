using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Home
{
    internal sealed partial class ReforgeBinder
    {
        private readonly Reforge view;
        private readonly BindingScope owner;
        private readonly ILocaleService locale;
        private readonly EquipmentInventoryApi api;
        private readonly SingleSlotEquipmentBinder.Details details;
        private readonly BindingMap browser, popupSource, itemTip;
        private readonly Func<EquipmentInventoryItem,int> setCount;
        private readonly Action close;
        private readonly Action<EquipmentInventorySnapshot> update;
        private readonly GameToastBinder toast;
        private readonly UiAudioPlayback.OneShots sounds = new UiAudioPlayback.OneShots();
        private readonly Dictionary<string,ReforgePreview> offers = new Dictionary<string,ReforgePreview>();
        private readonly List<(string Id,EquipmentItemCardBinder Card,Image Shade)> cards =
            new List<(string,EquipmentItemCardBinder,Image)>();
        private BindingScope list;
        private BindingMap tip, before, after;
        private Image originalShade;
        private GameButton held;
        private EquipmentInventorySnapshot inventory;
        private EquipmentInventoryItem selected, preview;
        private int slot;
        private bool ascending, posting;
        private string request;
        private const float ImpactDuration = 1.72f, ImpactHold = 1.05f;
        private float impactStart = -1;
        private float receiptStart = -1;
        private bool firstHit, secondHit;
        private float gridWidth;

        private ReforgeCatalog Quote => inventory.materials.reforge;
        private bool Pending => posting || impactStart >= 0;
        private bool Browsing => !Pending && !Panel("confirmation").activeSelf && !Panel("outcome").activeSelf;
        private bool CanPay => selected != null && Quote.available >= Quote.quantity && inventory.materials.gold >= Quote.goldCost;
        private T Get<T>(string key) where T : Object => view.Map.Require<T>(key);
        private GameObject Panel(string key) => Get<GameObject>(key);
        private GameButton Button(string key) => Get<GameButton>(key);
        private GameText Label(string key) => Get<GameText>(key);
        private string Gear(string key) => locale.Resolve(EquipmentInventoryBinder.Prefix + key);
        private string L(string key) => Gear("reforge." + key);
        private static string Number(long value) => value.ToString("N0",CultureInfo.InvariantCulture);
        private static string Value(EquipmentStatValue stat) => EquipmentInventoryBinder.StatValue(stat);
        private string ScoreTitle => locale.Resolve("home.hero_inventory.sort_equipment_score");

        /// <summary>snapshot 为装备快照，item 为待操作实例。只有服务端给出完整重铸报价时返回真。</summary>
        internal static bool Quoted(EquipmentInventorySnapshot snapshot,EquipmentInventoryItem item)
        {
            var q = snapshot?.materials?.reforge;
            return q?.kind == "reforge_crystal" && q.goldCost > 0 && q.quantity > 0 &&
                item?.itemLevel == 85 && item.enhanceLevel == 15 && item.substats?.Length == 4 &&
                q.previews != null && Array.Exists(q.previews,x => x?.instanceId == item.instanceId && x.mainValue > 0 && x.values?.Length == 4);
        }

        /// <summary>view 与 owner 属于当前开窗，locale 提供文案，api 负责交易。details、browser、popupSource、setCount
        /// 复用背包装备显示，close 关闭当前页，update 传回权威库存。</summary>
        internal ReforgeBinder(Reforge view,BindingScope owner,ILocaleService locale,EquipmentInventoryApi api,
            SingleSlotEquipmentBinder.Details details,BindingMap browser,BindingMap popupSource,BindingMap itemTip,Func<EquipmentInventoryItem,int> setCount,
            Action close,Action<EquipmentInventorySnapshot> update)
        {
            this.view = view; this.owner = owner; this.locale = locale; this.api = api;
            this.details = details; this.browser = browser; this.popupSource = popupSource; this.itemTip = itemTip;
            this.setCount = setCount; this.close = close; this.update = update;
            toast = new GameToastBinder(GameToast.ForInstance(Panel("toast")));
        }

        /// <summary>initial（EquipmentInventorySnapshot）是同版报价和库存，item（EquipmentInventoryItem）为进入时选中的装备。绑定一次开窗的交互，返回 void。</summary>
        internal void Show(EquipmentInventorySnapshot initial,EquipmentInventoryItem item)
        {
            Panel("confirmation").SetActive(false);
            Panel("strike").SetActive(false);
            Panel("outcome").SetActive(false);
            Panel("toast").SetActive(false);
            void Hook(string key,UnityAction handler)
            {
                var control = Button(key);
                control.onClick.AddListener(handler);
                owner.Add(() => { if (control) control.onClick.RemoveListener(handler); });
            }
            Hook("back",Back);
            Hook("cancel",Back);
            Hook("outside",Back);
            Hook("dismiss",Back);
            Hook("help",() => toast.Show(L("tip"),owner));
            Hook("materialInfo",() => toast.Show(L("source"),owner));
            Hook("clear",() => { if (Browsing) Select(null); });
            Hook("sort",() => { if (Browsing) { ascending = !ascending; Populate(); } });
            Hook("review",Review);
            Hook("confirm",() => _ = Submit());
            for (int i=0; i<EquipmentInventoryBinder.Slots.Length; i++)
            {
                int index = i;
                Hook("slot"+i,() =>
                {
                    if (!Browsing || index == slot) return;
                    slot = index;
                    Select(null);
                    Populate();
                });
            }
            BindHold(Button("clear"),() => selected,owner);
            owner.Add(() =>
            {
                Canvas.willRenderCanvases -= Frame;
                receiptStart = -1;
                sounds.FadeOut();
                ClearCards();
                if (tip) Object.Destroy(tip.gameObject);
                if (before) Object.Destroy(before.gameObject);
                if (after) Object.Destroy(after.gameObject);
            });
            Canvas.willRenderCanvases += Frame;
            Label("title").text = L("header");
            Label("sideTitle").text = Label("question").text = L("title");
            Label("required").text = L("cost");
            Label("reviewLabel").text = Label("confirmLabel").text = L("action");
            Label("cancelLabel").text = L("cancel");
            Label("select").text = L("select");
            Label("complete").text = L("complete");
            Label("labelLevel").text = L("level");
            Label("labelScore").text = ScoreTitle;
            slot = Array.IndexOf(EquipmentInventoryBinder.Slots,item.slot);
            Receive(initial);
            Select(item,false);
        }

        /// <summary>fresh 是已同步的完整库存；只从这份快照生成可用条目和资源余额，无返回值。</summary>
        private void Receive(EquipmentInventorySnapshot fresh)
        {
            inventory = fresh;
            offers.Clear();
            foreach (var entry in Quote.previews) offers[entry.instanceId] = entry;
            Label("stock").text = Number(Quote.available);
            Label("balance").text = Number(inventory.materials.gold);
            Label("reviewCost").text = Label("confirmCost").text = Number(Quote.goldCost);
            Label("count").text = string.Format(CultureInfo.InvariantCulture,L("amount"),Number(Quote.available),Number(Quote.quantity));
            Label("count").color = Quote.available < Quote.quantity ? new Color32(255,113,83,255) : Color.white;
            Label("ask").text = string.Format(CultureInfo.InvariantCulture,L("ask"),Quote.quantity,L("crystal"));
            Label("eligible").text = L("empty");
            Populate();
        }

        /// <summary>fresh 是外部发奖后的库存。同版本余额也可能改变；报价变化时清掉旧确认，无返回值。</summary>
        internal void RefreshExternal(EquipmentInventorySnapshot fresh)
        {
            if (posting || owner.Token.IsCancellationRequested || fresh.version < inventory.version) return;
            if (fresh.materials?.reforge?.previews == null) { close(); return; }
            var item = fresh.items.FirstOrDefault(row => row.instanceId == selected?.instanceId);
            bool obsolete = inventory.version != fresh.version || !Quoted(fresh,item) ||
                fresh.materials.reforge.quantity != Quote.quantity || fresh.materials.reforge.goldCost != Quote.goldCost;
            if (obsolete) Panel("confirmation").SetActive(false);
            Receive(fresh);
            Select(Quoted(fresh,item) ? item : null,false);
            if (!CanPay) Panel("confirmation").SetActive(false);
        }

        /// <summary>释放本页装备按钮与长按监听。无参数，无返回值。</summary>
        private void ClearCards()
        {
            list?.Dispose();
            list = null;
            foreach (var row in cards)
            {
                var source = row.Card.Select;
                if (!source) continue;
                source.gameObject.SetActive(false);
                Object.Destroy(source.gameObject);
            }
            cards.Clear();
        }

        /// <summary>刷新当前部位的可重铸实例。切换部位或排序时才重建，单选不移动滚动位置。无返回值。</summary>
        private void Populate()
        {
            ClearCards();
            list = new BindingScope(owner.Token);
            var source = Button("materialInfo");
            HoldTooltipBinding.BindItem(list,source.gameObject,(RectTransform)source.transform,itemTip,
                Get<Image>("crystal").sprite,RewardItemText.Kind(Quote.kind),L("crystal"),RewardItemText.Description(Quote.kind),
                string.Format(CultureInfo.InvariantCulture,L("owned"),Number(Quote.available)));
            string part = EquipmentInventoryBinder.Slots[slot];
            for (int i=0; i<EquipmentInventoryBinder.Slots.Length; i++)
            {
                Get<Image>("glow"+i).gameObject.SetActive(i == slot);
                Get<Image>("type"+i).color = i == slot ? Color.white : new Color32(152,162,178,255);
            }
            Label("sortLabel").text = L(ascending ? "orderAlt" : "order");
            var rows = inventory.items.Where(x => x.slot == part && offers.ContainsKey(x.instanceId));
            var ordered = ascending ? rows.OrderBy(EquipmentInventoryBinder.ItemScore) :
                rows.OrderByDescending(EquipmentInventoryBinder.ItemScore);
            var parent = Get<RectTransform>("cards");
            foreach (var row in ordered)
            {
                var map = Object.Instantiate(Get<BindingMap>("template"),parent,false);
                var card = new EquipmentItemCardBinder(map);
                card.Set(details.Icon(row),details.GradeArt(row),details.SetArt(row),details.StatArt(row.mainStat),
                    null,row.itemLevel,row.enhanceLevel,Value(row.mainStat));
                card.ShowProtection(row.locked ? Get<Image>("protection") : null);
                card.Select.BindForWindow(list,() => { if (Browsing) Select(selected?.instanceId == row.instanceId ? null : row); });
                BindHold(card.Select,() => row,list);
                var shade = Object.Instantiate(Get<Image>("shade"),map.transform,false);
                shade.raycastTarget = false;
                cards.Add((row.instanceId,card,shade));
                map.gameObject.SetActive(true);
            }
            PaintChecks();
            view.FitGrid();
            var grid = Get<ScrollRect>("scroll");
            grid.StopMovement();
            grid.verticalNormalizedPosition = 1;
        }

        /// <summary>切换绿勾和通用选中边框。无参数，无返回值。</summary>
        private void PaintChecks()
        {
            foreach (var row in cards)
            {
                bool chosen = row.Id == selected?.instanceId;
                row.Card.SetSelected(chosen);
                row.Shade.gameObject.SetActive(chosen);
            }
        }

        /// <summary>item（EquipmentInventoryItem）为原件，quote（ReforgePreview）为服务端数值。
        /// 返回独立的 EquipmentInventoryItem 预览，保留邮件装备外观，不修改原件和分数缓存。</summary>
        private static EquipmentInventoryItem Project(EquipmentInventoryItem item,ReforgePreview quote)
        {
            EquipmentStatValue Change(EquipmentStatValue stat,int value) => new EquipmentStatValue
            {
                kind = stat.kind, value = value, enhancementCount = stat.enhancementCount, enhancementCountKnown = stat.enhancementCountKnown
            };
            return new EquipmentInventoryItem
            {
                instanceId = item.instanceId, templateId = item.templateId, grade = item.grade, setId = item.setId, slot = item.slot,
                displayName = item.displayName, displayDescription = item.displayDescription, displayIcon = item.displayIcon,
                equippedHeroId = item.equippedHeroId, itemLevel = 90, enhanceLevel = item.enhanceLevel, locked = item.locked,
                mainStat = Change(item.mainStat,quote.mainValue),
                substats = item.substats.Select((sub,i) => Change(sub,quote.values[i])).ToArray()
            };
        }

        /// <summary>stat 为服务端词条。返回属性名称，已知且非零的强化次数附在名称后。</summary>
        private string StatName(EquipmentStatValue stat) => stat.enhancementCountKnown && stat.enhancementCount > 0
            ? string.Format(CultureInfo.InvariantCulture,L("stat"),Gear(stat.kind),stat.enhancementCount) : Gear(stat.kind);

        /// <summary>item 是本次操作对象，可为空；sound 控制手动选中反馈。刷新主属性和分数，返回 void。</summary>
        private void Select(EquipmentInventoryItem item,bool sound = true)
        {
            selected = item;
            request = null;
            preview = item == null ? null : Project(item,offers[item.instanceId]);
            Panel("preview").SetActive(item != null);
            Panel("empty").SetActive(item == null && !Panel("outcome").activeSelf);
            Get<Image>("dial").color = new Color(0,0,0,item == null ? .23f : 1);
            Button("review").interactable = CanPay;
            Label("reviewCost").color = inventory.materials.gold < Quote.goldCost
                ? new Color32(255,113,83,255) : new Color32(255,217,87,255);
            PaintChecks();
            if (sound) Play(item == null ? "clearSound" : "pick");
            if (item == null) return;
            Artwork("selected",item);
            SetImage("mainIcon",details.StatArt(item.mainStat));
            Label("labelMain").text = Gear(item.mainStat.kind);
            Label("currentLevel").text = Number(item.itemLevel);
            Label("nextLevel").text = Number(preview.itemLevel);
            Label("currentMain").text = Value(item.mainStat);
            Label("nextMain").text = Value(preview.mainStat);
            for (int i=0;i<item.substats.Length;i++)
            {
                Label("label"+i).text = StatName(item.substats[i]);
                Label("current"+i).text = Value(item.substats[i]);
                Label("next"+i).text = Value(preview.substats[i]);
            }
            Label("currentScore").text = Number(EquipmentInventoryBinder.ItemScore(item));
            Label("nextScore").text = Number(EquipmentInventoryBinder.ItemScore(preview));
        }

        /// <summary>key 为绑定名，image 为源图。设置图案并隐藏空图，无返回值。</summary>
        private void SetImage(string key,Sprite image)
        {
            var target = Get<Image>(key);
            target.sprite = image;
            target.enabled = image;
        }

        /// <summary>key 是通用卡，item 是当前展示实例。更新套装、锁和强化等级，无返回值。</summary>
        private void Artwork(string key,EquipmentInventoryItem item)
        {
            var card = new EquipmentItemCardBinder(Get<BindingMap>(key));
            card.Select.KeepBrightnessWhenDisabled = true;
            details.BindSlotArt(card,item);
            card.ShowProtection(item.locked ? Get<Image>("protection") : null);
        }

        /// <summary>key 是确认弹板的列名，item 是该列的报价装备。无返回值。</summary>
        private void DescribeQuote(string key,EquipmentInventoryItem item)
        {
            Artwork(key+"Card",item);
            Label(key+"Grade").text = Gear(item.grade) + Gear(item.slot);
            Label(key+"Grade").color = EquipmentInfoStyle.Grade(item.grade);
            Label(key+"Name").text = details.ItemName(item);
            Label(key+"Label").text = Gear(item.mainStat.kind);
            Label(key+"Main").text = Value(item.mainStat);
            SetImage(key+"Icon",details.StatArt(item.mainStat));
            for (int i=0; i<item.substats.Length; i++)
            {
                Label(key+"Name"+i).text = StatName(item.substats[i]);
                Label(key+i).text = Value(item.substats[i]);
            }
            Label(key+"Points").text = ScoreTitle;
            Label(key+"Score").text = Number(EquipmentInventoryBinder.ItemScore(item));
        }

        /// <summary>parent 为展示层。返回独立只读的通用装备预览，所有点击留给父界面。</summary>
        private BindingMap CreatePreview(Transform parent)
        {
            var instance = Object.Instantiate(popupSource,parent,false);
            instance.Require<GameButton>("dismiss").gameObject.SetActive(false);
            if (!instance.TryGetComponent<CanvasGroup>(out var group)) group = instance.gameObject.AddComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = false;
            group.alpha = 1;
            return instance;
        }

        /// <summary>instance 是可复用的只读预览，key 是左右容器，item 是原件或回执。返回已填好的预览。</summary>
        private BindingMap PaintReceipt(BindingMap instance,string key,EquipmentInventoryItem item)
        {
            if (!instance) instance = CreatePreview(Get<RectTransform>(key));
            SingleSlotEquipmentBinder.ShowPreview(instance,browser,locale,item,details.Cards,setCount(item));
            var column = instance.Require<BindingMap>("popupItem");
            var card = column.Require<BindingMap>("card");
            new EquipmentItemCardBinder(card).ShowProtection(item.locked ? Get<Image>("protection") : null);
            for (int i = 0; i < item.substats.Length; ++i)
                column.Require<BindingMap>("sub"+i).Require<GameText>("label").text = StatName(item.substats[i]);
            if (key == "before")
            {
                // 用原品质面板轮廓压暗全卡，保留底板的不透明度，避免背景文案透过旧装备。
                var plate = instance.Require<Image>("popupPlate");
                if (!originalShade)
                {
                    originalShade = Object.Instantiate(plate,plate.transform.parent,false);
                    originalShade.raycastTarget = false;
                    originalShade.color = new Color(0,0,0,.38f);
                }
                originalShade.sprite = plate.sprite;
                originalShade.rectTransform.sizeDelta = plate.rectTransform.sizeDelta;
                originalShade.rectTransform.anchoredPosition = plate.rectTransform.anchoredPosition;
            }
            instance.gameObject.SetActive(true);
            return instance;
        }

        /// <summary>打开独立装备预览，不变更右侧选中项。button 为触点，read 获取本格装备，scope 管理手势。无返回值。</summary>
        private void BindHold(GameButton button,Func<EquipmentInventoryItem> read,BindingScope scope)
        {
            HoldTooltipBinding.Bind(button.gameObject,scope,() =>
            {
                var item = read();
                if (!Browsing || item == null) return;
                if (!tip) tip = CreatePreview(view.Root.transform);
                held = button;
                SingleSlotEquipmentBinder.ShowPreview(tip,browser,locale,item,details.Cards);
                var column = tip.Require<BindingMap>("popupItem");
                column.Require<GameText>("set").text = details.SetProgress(item,setCount(item),true);
                tip.gameObject.SetActive(true);
                var body = (RectTransform)column.transform.parent;
                var area = (RectTransform)body.parent;
                float scale = Mathf.Min(body.localScale.x,(area.rect.height-24)/body.rect.height);
                body.localScale = new Vector3(scale,scale,1);
                var cell = (RectTransform)button.transform;
                float edge = area.InverseTransformPoint(cell.TransformPoint(cell.rect.center)).x;
                float w = body.rect.width*scale*.5f;
                float gap = cell.rect.width*.5f+24+w;
                body.localPosition = new Vector3(Mathf.Clamp(edge+(edge>area.rect.center.x ? -gap : gap),
                    area.rect.xMin+w+10,area.rect.xMax-w-10),area.rect.center.y,0);
            },() =>
            {
                if (held != button) return;
                held = null;
                if (tip) tip.gameObject.SetActive(false);
            });
        }

        /// <summary>核对当前成本并展示两列确认信息，不提交操作。无参数，无返回值。</summary>
        private void Review()
        {
            if (!Browsing || !CanPay) return;
            DescribeQuote("left",selected);
            DescribeQuote("right",preview);
            Panel("confirmation").SetActive(true);
            Button("confirm").interactable = true;
        }

        /// <summary>返回键先关闭当前层。请求途中不能连续提交，也不能绕过回执。无参数，无返回值。</summary>
        internal void Back()
        {
            if (posting) return;
            if (impactStart >= 0) { ShowReceipt(); return; }
            if (Panel("confirmation").activeSelf) { Panel("confirmation").SetActive(false); return; }
            if (Panel("outcome").activeSelf)
            {
                receiptStart = -1;
                Panel("outcome").SetActive(false);
                Panel("empty").SetActive(selected == null);
                return;
            }
            close();
        }

        /// <summary>提交选定实例、幂等号和快照版本。无参数，返回等待服务端权威回执的任务。</summary>
        private async Task Submit()
        {
            if (Pending || !Panel("confirmation").activeSelf || !CanPay) return;
            posting = true;
            Button("confirm").interactable = false;
            Button("cancel").interactable = false;
            var original = selected;
            var token = owner.Token;
            request ??= Guid.NewGuid().ToString("N");
            bool accepted = false;
            try
            {
                // 第一锤与网络请求并行，确认成功后再落第二锤并展示对比卡。
                Panel("confirmation").SetActive(false);
                firstHit = secondHit = false;
                impactStart = Time.unscaledTime;
                Get<Image>("hammer").color = Color.blue;
                Panel("strike").SetActive(true);
                Play("clank");
                var fresh = await api.ChangeAsync("reforge",request,"",original.instanceId,original.slot,inventory.version,token);
                token.ThrowIfCancellationRequested();
                var result = fresh.items.FirstOrDefault(row => row.instanceId == original.instanceId);
                if (result?.itemLevel != 90 || fresh.version <= inventory.version || fresh.materials?.reforge?.previews == null)
                {
                    toast.Show(L("reject"),owner);
                    return;
                }
                // 数据先落地。被关闭、跳过或中断的动效不能影响装备及扣款。
                update(fresh);
                if (token.IsCancellationRequested) return;
                Receive(fresh);
                Select(null,false);
                before = PaintReceipt(before,"before",original);
                after = PaintReceipt(after,"after",result);
                view.FitReceipt(before,after);
                impactStart = Mathf.Max(impactStart,Time.unscaledTime - ImpactHold);
                accepted = true;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (EquipmentRequestException error) when (!token.IsCancellationRequested && (int)error.Status < 500)
            {
                request = null;
                impactStart = -1;
                Panel("strike").SetActive(false);
                string key = error.Code == "equipment_gold_insufficient" ? "poor" :
                    error.Code == "equipment_material_insufficient" ? "missing" : "reject";
                toast.Show(L(key),owner);
                if (error.Status == HttpStatusCode.Conflict || error.Status == HttpStatusCode.NotFound)
                {
                    try
                    {
                        var latest = await api.FetchAsync(token);
                        if (token.IsCancellationRequested) return;
                        update(latest);
                        if (latest.materials?.reforge?.previews == null) { close(); return; }
                        Receive(latest);
                        Select(null,false);
                    }
                    catch (Exception) when (token.IsCancellationRequested) { }
                    catch (Exception) { toast.Show(L("again"),owner); }
                }
            }
            catch (Exception error)
            {
                if (token.IsCancellationRequested) return;
                // 连接在提交后中断时保留请求号，允许以相同报价重试，不在本地扣款。
                Panel("confirmation").SetActive(true);
                toast.Show(L("again"),owner);
                if (!(error is OperationCanceledException || error is System.IO.IOException ||
                    error is System.Net.Http.HttpRequestException)) Debug.LogException(error);
            }
            finally
            {
                posting = false;
                if (!token.IsCancellationRequested)
                {
                    if (!accepted)
                    {
                        impactStart = -1;
                        Panel("strike").SetActive(false);
                    }
                    Button("confirm").interactable = true;
                    Button("cancel").interactable = true;
                }
            }
        }

        /// <summary>key 为音效样本绑定名，gain 为相对音量。复用 UI 音量与生命周期，无返回值。</summary>
        private void Play(string key,float gain=1) => sounds.Play(Get<AudioSource>("audio"),Get<AudioSource>(key).clip,gain);

        /// <summary>仅推进画面与声音。使用非缩放时间，处理移动端丢帧以及玩家跳过动效。无参数，无返回值。</summary>
        private void Frame()
        {
            if (owner.Token.IsCancellationRequested || !view.Root.activeInHierarchy) return;
            float width = ((RectTransform)view.Root.transform).rect.width;
            if (!Mathf.Approximately(width,gridWidth))
            {
                gridWidth = width;
                view.FitGrid();
                if (before && after) view.FitReceipt(before,after);
            }
            if (receiptStart >= 0 && view.FadeReceipt(Time.unscaledTime - receiptStart)) receiptStart = -1;
            if (impactStart < 0) return;
            float elapsed = Time.unscaledTime - impactStart;
            float phase = Mathf.Clamp01((posting ? Mathf.Min(elapsed,ImpactHold) : elapsed)/ImpactDuration);
            float color = QualitySettings.activeColorSpace == ColorSpace.Linear ? Mathf.LinearToGammaSpace(phase) : phase;
            Get<Image>("hammer").color = new Color(color,0,1,1);
            if (!firstHit && phase >= .32f) { firstHit = true; Play("metal",.64f); }
            if (!secondHit && phase >= .78f) { secondHit = true; Play("metal",.85f); }
            if (phase >= 1) ShowReceipt();
        }

        /// <summary>切换到已提前填好的结算卡片。无参数，无返回值。</summary>
        private void ShowReceipt()
        {
            if (posting || impactStart < 0) return;
            impactStart = -1;
            Panel("strike").SetActive(false);
            Panel("empty").SetActive(false);
            receiptStart = Time.unscaledTime;
            view.FadeReceipt(0f);
            Panel("outcome").SetActive(true);
            Play("shine");
        }
    }
}
