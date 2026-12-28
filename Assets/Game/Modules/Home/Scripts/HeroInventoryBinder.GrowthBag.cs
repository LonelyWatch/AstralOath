using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    // 由背包给通用选择页提供可用实例，预览和确认始终传递同一实例编号。
    public sealed class PotionChoice
    {
        public HeroGrowthItem Item;
        public HeroInventoryItem[] Heroes;
        public GameObject Confirmation;
        public Func<string,Sprite> LevelBackground;
        public Func<string,CancellationToken,Task<HeroGrowthState>> Read;
        public Func<string,CancellationToken,Task> Apply;
        // 仅在等待预览时提供取消操作，提交开始后保留原有防重入和幂等重试。
        public Action CancelPreparation;
        public Func<HeroInventoryItem,CancellationToken,Task> Inspect;
    }

    public sealed partial class HeroInventoryBinder
    {
        public Func<PotionChoice,CancellationToken,Task> OpenPotionChoice { private get; set; }
        private static readonly string[] MaterialFilters = {"all","growth","enhance","craft","currency"};
        private static readonly string[] PotionAffinities = {"dark","light","wind","ice","fire"};
        private static readonly string[] PotionClasses = {"soul_weaver","mage","ranger","thief","knight","warrior"};
        private BindingMap growthBag, potionPicker, bagHeader, growthHeader;
        private readonly List<GameObject> itemTiles=new List<GameObject>(), potionTiles=new List<GameObject>();
        private HeroGrowthBagState growthBagState;
        private HeroGrowthItem[] shownItems=Array.Empty<HeroGrowthItem>();
        private GridLayoutGroup bagGrid, pickerGrid;
        private Func<GameObject,bool,Task<bool>> fadePotion;
        private HeroRosterPortrait pickerPortrait;
        private HeroGrowthItem bagItem;
        private HeroInventoryItem potionTarget;
        private readonly HeroSkillButton[] potionSkillButtons=new HeroSkillButton[3];
        private string potionRankHero;
        private CancellationTokenSource potionRankLifetime;
        private Task<HeroGrowthState> potionRankRead;
        private HeroGrowthCommand pendingPotion;
        private readonly Dictionary<string,(HeroGrowthCommand request, HeroGrowthState before)> potionAttempts=
            new Dictionary<string,(HeroGrowthCommand,HeroGrowthState)>();
        private string materialFilter="all";
        private bool potionBusy;
        private CancellationTokenSource pickerPreparation;
        private RosterFilterControls potionFilters;
        private WindowCoordinator potionWindows;

        private CharacterThumbLease pickerFaces;
        private HeroInventoryItem[] pickerCandidates, pickerRows;
        private ScrollRect pickerScroll;
        private int firstPickerTile, lastPickerTile;
        private float pickerPitch;
        private int bagReadVersion;
        private BindingScope bagItemsScope;

        private void BindGrowthBag(BindingScope owner)
        {
            var map=view.Root.GetComponent<BindingMap>();
            growthBag=map.Require<BindingMap>("bagGrowth");
            potionPicker=map.Require<BindingMap>("bagPotionPicker");
            bagGrid=growthBag.Require<GridLayoutGroup>("grid");
            bagHeader=view.Bag.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path(AccountHeader.InstancePrefix+AccountHeaderPage.Bag))?.GetComponent<BindingMap>();
            growthHeader=view.Root.GetComponentsInChildren<BindingMap>(true)
                .FirstOrDefault(header=>header.name==global::AstralOath.Client.Core.NodeLabel.Format(AccountHeader.InstancePrefix+AccountHeaderPage.Growth));
            map.Require<GameButton>("tabMaterials").BindBack(owner,()=>SelectTab(Tab.Materials,owner.Token));
            map.Require<GameButton>("tabTools").BindBack(owner,()=>SelectTab(Tab.Tools,owner.Token));
            foreach(var filter in MaterialFilters)
                growthBag.Require<GameButton>("tab."+filter).BindBack(owner,()=>
                { materialFilter=filter;bagItem=null;PaintGrowthBag();return Task.CompletedTask; });
            growthBag.Require<GameButton>("use").BindBack(owner,()=>
                bagItem?.action=="choice" ? OpenTicket(bagItem,owner) : OpenPotionPicker());
            growthBag.Require<GameButton>("retry").BindBack(owner,()=>LoadGrowthBag(owner.Token));
            if (OpenPotionChoice == null)
            {
                pickerGrid=potionPicker.Require<GridLayoutGroup>("grid");
                pickerScroll=pickerGrid.GetComponentInParent<ScrollRect>(true);
                fadePotion=panels.SetVisibleAsync;
                pickerPortrait=new HeroRosterPortrait(potionPicker.Require<RawImage>("live"),1024,true,38000,1.12f,.14f,matchSurfaceAspect:true);
                pickerPortrait.Attach(characterArt,owner);
                // unit_max_level_upgrad: 680×470 clipping stage; portrait origin (469,-200).
                pickerPortrait.FrameToStage((RectTransform)potionPicker.Require<RawImage>("live").transform.parent.parent,
                    470,Vector2.zero,new Vector2(469,-200));
                potionPicker.Require<GameButton>("dismiss").BindBack(owner,ClosePotionPicker);
                potionPicker.Require<GameButton>("cancel").BindBack(owner,ClosePotionPicker);
                potionPicker.Require<GameButton>("confirm").BindBack(owner,()=>UsePotion(owner.Token));
                if(!roster)
                {
                    for(int index=0;index<3;index++)
                    {
                        potionSkillButtons[index]=new HeroSkillButton(potionPicker.Require<BindingMap>("skillButton"+index));
                        var icon=potionPicker.Require<Image>("skill"+index);
                        int slot=index;
                        GameLongPress hold=null;
                        hold=HoldTooltipBinding.Bind(icon.gameObject,owner,()=>
                        {
                            if(potionTarget==null||!artwork.TryGetValue(potionTarget.templateId,out var art)||slot>=art.skills.Length)return;
                            HeroInformationBinder.ShowSkill(growthTooltip,potionPicker.Require<RectTransform>("skillAnchor"+slot),art,slot,
                                potionTarget.awakenings,locale,hold,potionPicker.Require<Image>("skillIcon"+slot).sprite,potionSkillButtons[slot].Rank);
                        });
                    }
                }
            }
            Canvas.willRenderCanvases+=FitGrowthGrids;
            owner.Add(()=>
            {
                Canvas.willRenderCanvases-=FitGrowthGrids;
                ReleasePotionPicker();
                bagItemsScope?.Dispose();ClearTiles(itemTiles);ClearTiles(potionTiles);
                pickerPortrait?.Dispose();
                if(potionPicker) potionPicker.gameObject.SetActive(false);
                if(growthBag) growthBag.gameObject.SetActive(false);
            });
        }

        private void FitGrowthGrids()
        {
            if(growthBag && growthBag.gameObject.activeInHierarchy) Fit(bagGrid,8,1.29f);
            if(potionPicker && potionPicker.gameObject.activeInHierarchy){view.LayoutPotionPicker(potionPicker);Fit(pickerGrid,3,1f);PaintVisiblePickerTiles();pickerPortrait.Tick();}
            static void Fit(GridLayoutGroup grid,int columns,float aspect)
            {
                var width=((RectTransform)grid.transform.parent).rect.width;
                if(width<=0) return;
                float gap=Mathf.Round(width*.014f);
                float cell=Mathf.Floor((width-grid.padding.horizontal-(columns-1)*gap)/columns);
                var size=new Vector2(cell,cell*aspect);
                if(cell<=0||grid.cellSize==size)return;
                grid.cellSize=size;grid.spacing=new Vector2(gap,gap*1.45f);
            }
        }

        private void RefreshBagTopBar()
        {
            if(!bagHeader)return;
            AccountHeader.ShowPage(bagHeader,tab==Tab.Artifacts?AccountHeaderPage.ArtifactBag:AccountHeaderPage.Bag);
            AccountHeader.Amount(bagHeader,"powder",artifacts?.PowderBalance);
        }

        private void SetGrowthTopBar(string section, HeroGrowthState state)
        {
            if(!growthHeader)return;
            AccountHeader.ShowPage(growthHeader,section=="skill"?AccountHeaderPage.Skill:AccountHeaderPage.Growth);
            AccountHeader.FitHelp(growthHeader,G<GameText>("title"));
            if(state==null)return;
            AccountHeader.Amount(growthHeader,"gold",state.gold);
            var mola=state.items?.FirstOrDefault(item=>item.itemId=="ma_moragora1");
            AccountHeader.Amount(growthHeader,"mola",mola?.quantity);
        }

        public Func<string, Sprite> ExtraItemIcon { private get; set; }

        private Sprite GrowthItemIcon(HeroGrowthItem item)
        {
            if(item==null || !growthBag || string.IsNullOrEmpty(item.icon))return null;
            if (item.icon == "reforge_crystal")
                return view.Root.GetComponent<BindingMap>().Require<BindingMap>("reforge").Require<Image>("crystal").sprite;
            var target=growthBag.Require<RectTransform>("icons").Find(global::AstralOath.Client.Core.NodeLabel.Path(item.icon));
            return target ? target.GetComponent<Image>().sprite : ExtraItemIcon?.Invoke(item.icon);
        }

        private void PaintGrowthTabVisibility()
        {
            if(!growthBag)return;
            var map=view.Root.GetComponent<BindingMap>();
            bool materials=!roster && tab==Tab.Materials, tools=!roster && tab==Tab.Tools;
            map.Require<Image>("tabActive_materials").gameObject.SetActive(materials);
            map.Require<Image>("tabActive_tools").gameObject.SetActive(tools);
            map.Require<GameButton>("tabMaterials").interactable=!materials;
            map.Require<GameButton>("tabTools").interactable=!tools;
            growthBag.gameObject.SetActive(materials||tools);
        }

        // 准备成长物品，token 为 CancellationToken 取消标记，返回 Task 至当前页刷新完成。
        private async Task LoadGrowthBag(CancellationToken token)
        {
            var read=++bagReadVersion;
            var requested=tab;
            materialFilter="all";bagItem=null;
            growthBag.Require<GameButton>("retry").gameObject.SetActive(false);
            growthBag.Require<GameText>("status").text="";
            ClearTiles(itemTiles);
            growthBag.Require<GameObject>("detail").SetActive(false);
            try
            {
                if(growthApi==null)throw new InvalidOperationException();
                var fresh=await growthApi.FetchGrowthBagAsync(token);
                token.ThrowIfCancellationRequested();
                if(read!=bagReadVersion || tab!=requested)return;
                growthBagState=fresh;PaintGrowthBag();
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(Exception) when(!token.IsCancellationRequested)
            {
                if(tab!=requested || read!=bagReadVersion)return;
                growthBagState=null;ClearTiles(itemTiles);
                growthBag.Require<GameObject>("detail").SetActive(false);
                growthBag.Require<GameText>("status").text=locale.Resolve("bag.growth.failed");
                growthBag.Require<GameButton>("retry").gameObject.SetActive(true);
            }
        }

        private void PaintGrowthBag()
        {
            bool tools=tab==Tab.Tools;
            bagItemsScope?.Dispose();
            bagItemsScope=new BindingScope(screen.Token);
            var held=growthBag.Require<BindingMap>("itemTooltip");
            _=panels.SetVisibleAsync(held.gameObject,false);
            growthBag.Require<GameButton>("organize").gameObject.SetActive(!tools);
            foreach(string filter in MaterialFilters)
            {
                growthBag.Require<GameButton>("tab."+filter).gameObject.SetActive(!tools||filter=="all");
                growthBag.Require<Image>("lit."+filter).gameObject.SetActive(filter==materialFilter);
            }
            shownItems=(growthBagState?.items??Array.Empty<HeroGrowthItem>()).Where(item=>item.quantity>0 &&
                item.category==(tools?"tool":"material") && (materialFilter=="all"||item.subcategory==materialFilter)).ToArray();
            bagItem=shownItems.FirstOrDefault(item=>item.itemId==bagItem?.itemId)??shownItems.FirstOrDefault();
            ClearTiles(itemTiles);
            var template=growthBag.Require<BindingMap>("item");
            foreach(var item in shownItems)
            {
                var tile=UnityEngine.Object.Instantiate(template,bagGrid.transform,false);
                tile.name=global::AstralOath.Client.Core.NodeLabel.Format(item.itemId);
                tile.gameObject.SetActive(true);itemTiles.Add(tile.gameObject);
                var face=tile.Require<RectTransform>("art").Find(global::AstralOath.Client.Core.NodeLabel.Path("Penguin face")).GetComponent<BindingMap>();
                PaintBagItemIcon(item,tile.Require<Image>("icon"),tile.Require<Image>("gradeFrame"),face);
                var select=tile.Require<GameButton>("select");
                HoldTooltipBinding.Bind(select.gameObject,bagItemsScope,()=>
                {
                    _=panels.SetVisibleAsync(held.gameObject,true);
                    SetSprite(held.Require<Image>("tooltipIcon"),GrowthItemIcon(item));
                    SetSprite(held.Require<Image>("tooltipItemBackground"),Quality(item));
                    ItemTooltipBinder.Show(held,(RectTransform)select.transform,BagItemKind(item),item.name,item.description,
                        375f,GameText.Format(locale,"bag.growth.owned",item.quantity),preferRight:true);
                },()=>panels.SetVisibleAsync(held.gameObject,false));
                tile.Require<Image>("setIcon").enabled=false;
                tile.Require<GameText>("level").gameObject.SetActive(false);
                EquipmentItemCardBinder.SetQuantity(tile, item.quantity);
                tile.Require<Image>("highlight").enabled=item==bagItem;
                tile.Require<GameButton>("select").onClick.AddListener(()=>SelectBagItem(item));
            }
            SelectBagItem(bagItem);
            growthBag.Require<GameText>("status").text=shownItems.Length==0?locale.Resolve("bag.growth.empty"):"";
            FitGrowthGrids();
        }

        private Sprite Quality(HeroGrowthItem item) => growthBag.Require<Image>("quality"+Mathf.Clamp(item.rarity,1,5)).sprite;

        private void PaintBagItemIcon(HeroGrowthItem item,Image icon,Image quality,BindingMap face)
        {
            bool penguin=item.action=="level";
            var sprite=GrowthItemIcon(item);
            SetSprite(icon,penguin?null:sprite);
            SetSprite(quality,penguin?null:Quality(item));
            face.gameObject.SetActive(penguin);
            if(penguin)SetSprite(face.Require<Image>("portrait"),sprite);
        }

        private string BagItemKind(HeroGrowthItem item)
        {
            if(!string.IsNullOrWhiteSpace(item.typeLabel))return item.typeLabel;
            if(item.action=="awaken")return locale.Resolve("bag.growth.awakeningMaterial");
            if(item.action=="ascend"||item.action=="level")return locale.Resolve("bag.growth.type");
            if(item.category=="tool")return locale.Resolve(TextPrefix+"tools");
            return locale.Resolve(MaterialFilters.Contains(item.subcategory)&&item.subcategory!="all"
                ?"bag.growth."+item.subcategory:TextPrefix+"materials");
        }

        private void SelectBagItem(HeroGrowthItem item)
        {
            if (potionWindows != null && !potionPicker.gameObject.activeSelf && item != bagItem) ReleasePotionPicker();
            if (bagItem != item) growthBag.Require<GameText>("status").text = "";
            bagItem=item;
            growthBag.Require<GameObject>("detail").SetActive(item!=null);
            if(item==null)return;
            for(int i=0;i<itemTiles.Count;i++)itemTiles[i].GetComponent<BindingMap>().Require<Image>("highlight").enabled=shownItems[i]==item;
            PaintBagItemIcon(item,growthBag.Require<Image>("icon"),growthBag.Require<Image>("quality"),growthBag.Require<BindingMap>("penguin"));
            growthBag.Require<GameText>("name").text=item.name;
            growthBag.Require<GameText>("category").text=BagItemKind(item);
            growthBag.Require<GameButton>("sell").gameObject.SetActive(tab==Tab.Materials&&item.action=="level");
            growthBag.Require<GameText>("description").text=item.description;
            growthBag.Require<GameText>("owned").text=GameText.Format(locale,"bag.growth.owned",item.quantity);
            growthBag.Require<GameButton>("use").gameObject.SetActive(item.action is "ascend" or "awaken" or "choice");
        }

        // item 为本次选中的灵药，page 为背包生命周期。返回 Task，取消时不消耗，使用成功后播放成长结果。
        private async Task SelectPotionHeroAsync(HeroGrowthItem item, BindingScope page)
        {
            using var owner = ticketWindow = new BindingScope(page.Token);
            owner.Add(page.Add(owner.Dispose));
            owner.Add(() => ticketWindow = null);
            var token = owner.Token;
            var status = growthBag.Require<GameText>("status");
            status.text = "";
            try
            {
                var latest = await fetch(token);
                token.ThrowIfCancellationRequested();
                if (item != bagItem || tab != Tab.Tools) return;
                status.text = "";
                snapshot = latest;
                var targets = (latest?.heroes ?? Array.Empty<HeroInventoryItem>())
                    .Where(hero => artwork.ContainsKey(hero.templateId) && CanReceivePotion(hero))
                    .OrderByDescending(hero => item.action == "ascend" ? hero.stars :
                        Array.IndexOf(PotionAffinities, artwork[hero.templateId].elementId))
                    .ThenByDescending(hero => hero.level).ToArray();
                if (targets.Length == 0)
                {
                    status.text = locale.Resolve("bag.growth.noTargets");
                    return;
                }

                HeroGrowthState before = null, after = null;
                Task<HeroGrowthState> preview = null;
                string previewId = null;
                PotionChoice choice = null;
                choice = new PotionChoice
                {
                    Item = item, Heroes = targets, Confirmation = Inv<GameObject>("transferPrompt"),
                    LevelBackground = element => growthBag.Require<Image>("element." + element).sprite,
                    Read = (id, ct) =>
                    {
                        previewId = id;
                        return preview = growthApi.FetchGrowthAsync(id, ct);
                    },
                    Apply = async (id, ct) =>
                    {
                        ct.ThrowIfCancellationRequested();
                        var hero = targets.Single(h => h.instanceId == id);
                        if (bagItem != item || tab != Tab.Tools || !CanReceivePotion(hero) || after != null)
                            throw new InvalidOperationException("Potion selection changed.");
                        var read = previewId == id && preview != null && !preview.IsFaulted && !preview.IsCanceled ? preview : null;
                        using var preparation = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        choice.CancelPreparation = () =>
                        {
                            previewId = null;
                            preparation.Cancel();
                        };
                        try { (before, after) = await ApplyPotionAsync(hero, item, read, preparation.Token, choice); }
                        finally { choice.CancelPreparation = null; }
                    }
                };
                await OpenPotionChoice(choice, token);
                token.ThrowIfCancellationRequested();
                if (after == null) return;
                PaintGrowthBag();
                await PlayPotionGrowthResult(before, after, item.action, page);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                status.text = locale.Resolve("bag.growth.failed");
                Debug.LogWarning("Potion selection failed: " + error.GetType().Name);
            }
        }

        /// <summary>无参数。筛选可以使用药剂的已持有英雄。
        /// 返回 Task，头像按资源组读完后一次显示首屏，等待窗口淡入结束。</summary>
        private async Task OpenPotionPicker()
        {
            var item = bagItem;
            if (item == null || item.quantity < 1 || potionWindows != null || ticketWindow != null || potionBusy) return;
            if (OpenPotionChoice != null)
            {
                await SelectPotionHeroAsync(item, screen);
                return;
            }
            var token = screen.Token;
            var window = potionWindows = new WindowCoordinator(token);
            var status = growthBag.Require<GameText>("status");
            try
            {
                await window.ShowPageAsync(async opening =>
                {
                    var current = opening.Token;
                    current.ThrowIfCancellationRequested();
                    var latest = await fetch(current);
                    current.ThrowIfCancellationRequested();
                    snapshot = latest;
                    pickerCandidates = (latest?.heroes ?? Array.Empty<HeroInventoryItem>()).Where(CanReceivePotion).ToArray();
                    var ids = pickerCandidates.Select(hero => hero.templateId).Where(artwork.ContainsKey);
                    var faces = await characterArt.AcquireThumbnailsAsync(ids, opening);
                    current.ThrowIfCancellationRequested();
                    pickerFaces = faces;
                    faces.BeforeRelease(() =>
                    {
                        foreach (var tile in potionTiles)
                            if (tile) SetSprite(tile.GetComponent<BindingMap>().Require<BindingMap>("avatar").Require<Image>("face"), null);
                    });
                    current.ThrowIfCancellationRequested();
                    if (bagItem != item || tab != Tab.Tools) { ReleasePotionPicker(); return; }

                    status.text = "";
                    bool awakening = item.action == "awaken";
                    var filter = potionPicker.Require<BindingMap>(awakening ? "awakeningFilter" : "filter");
                    string[] sortKeys = awakening ? new[] { "element","acquired","class","name","power" } :
                        new[] { "stars","level","name","acquired","power" };
                    potionFilters = new RosterFilterControls(filter,
                        potionPicker.Require<GameButton>("sort"),potionPicker.Require<GameText>("order"),locale,window,
                        PaintPotionHeroes,"bag/potion/filter",sortKeys[0],sortKeys);
                    potionFilters.Bind(opening);
                    potionPicker.Require<GameText>("title").text = item.name;
                    potionPicker.Require<GameText>("hint").text = locale.Resolve("bag.growth." + item.action);
                    potionPicker.transform.SetAsLastSibling();
                    var entering = fadePotion(potionPicker.gameObject, true);
                    PaintPotionHeroes();
                    await entering;
                });
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested || potionWindows != window) { }
            catch (Exception error) when (!token.IsCancellationRequested && potionWindows == window)
            {
                ReleasePotionPicker();
                status.text = locale.Resolve("bag.growth.failed");
                Debug.LogWarning("Hero picker load failed: " + error.GetType().Name);
            }
        }

        /// <summary>无参数。返回 Task，优先关闭筛选层，再淡出选择弹板并释放本次打开的资源。</summary>
        private async Task ClosePotionPicker()
        {
            if ((potionBusy && pendingPotion != null) || ticketWindow != null || potionWindows == null || potionWindows.TryCloseOverlay()) return;
            if (potionBusy)
            {
                pickerPreparation?.Cancel();
                CancelPotionRankRead();
            }
            growthTooltip.Hide();
            var window = potionWindows;
            if (await fadePotion(potionPicker.gameObject, false) && potionWindows == window) ReleasePotionPicker();
        }

        /// <summary>无参数。返回 void，取消技能读取、解绑筛选与头像资源，保留可复用的首屏格子。</summary>
        private void ReleasePotionPicker()
        {
            var window = potionWindows;
            potionWindows = null;
            window?.Dispose();
            CancelPotionRankRead();
            if (potionPicker) potionPicker.gameObject.SetActive(false);
            pickerPortrait?.SetVisible(false);
            potionTarget = null;
            pendingPotion = null;
            pickerCandidates = pickerRows = null;
            pickerFaces = null;
            potionFilters = null;
        }

        private bool CanReceivePotion(HeroInventoryItem hero) => bagItem.action=="ascend" ? hero.stars<bagItem.value :
            CanAwakenWithPotion(bagItem,hero.level,hero.stars,hero.awakenings);

        private static bool CanAwakenWithPotion(HeroGrowthItem item,int level,int stars,int awakenings) =>
            item?.action=="awaken" && stars>=item.value && awakenings<item.value &&
            (item.value!=6 || (level==60 && stars==6));

        private void PaintPotionHeroes()
        {
            var eligible=pickerCandidates.Where(hero=>
                artwork.TryGetValue(hero.templateId,out var art) && potionFilters.Matches(art.elementId,art.heroClass,hero.level,hero.stars,art.filterEffects));
            IEnumerable<HeroInventoryItem> sorted;
            if(potionFilters.Sort=="acquired") sorted=potionFilters.Ascending?eligible:eligible.Reverse();
            else if(potionFilters.Sort=="name")
            {
                var comparer=StringComparer.Create(CultureInfo.GetCultureInfo("zh-Hans"),true);
                sorted=potionFilters.Ascending?eligible.OrderBy(Name,comparer):eligible.OrderByDescending(Name,comparer);
            }
            else
            {
                int Value(HeroInventoryItem hero)=>potionFilters.Sort switch
                {
                    "level"=>hero.level,"power"=>OwnedHeroPower(hero),
                    "element"=>Array.IndexOf(PotionAffinities,artwork[hero.templateId].elementId),
                    "class"=>Array.IndexOf(PotionClasses,artwork[hero.templateId].heroClass),
                    _=>hero.stars
                };
                sorted=(potionFilters.Ascending?eligible.OrderBy(Value):eligible.OrderByDescending(Value)).ThenByDescending(hero=>hero.level);
            }
            pickerRows = sorted.ToArray();
            if (!pickerRows.Contains(potionTarget)) potionTarget = pickerRows.FirstOrDefault();
            pickerScroll.StopMovement();
            pickerScroll.content.anchoredPosition = Vector2.zero;
            firstPickerTile = -1;
            FitGrowthGrids();
            PaintPotionDetail();
        }

        /// <summary>无参数。返回 void。虚拟化三列选择列表，只保留视口和上下预留行，用网格边距保留滚动高度。</summary>
        private void PaintVisiblePickerTiles()
        {
            if (pickerRows == null || pickerFaces == null) return;
            const int columns = 3, inset = 8;
            var pitch = pickerGrid.cellSize.y + pickerGrid.spacing.y;
            if (pitch <= 0) return;
            int rowCount = (pickerRows.Length + columns - 1) / columns;
            int visibleRows = Mathf.CeilToInt(pickerScroll.viewport.rect.height / pitch) + 3;
            int first = Mathf.Clamp(Mathf.FloorToInt((pickerScroll.content.anchoredPosition.y - inset) / pitch) - 1,
                0, Mathf.Max(0, rowCount - visibleRows));
            int last = Mathf.Min(rowCount, first + visibleRows);
            int end = Mathf.Min(last * columns, pickerRows.Length);
            if (firstPickerTile == first * columns && lastPickerTile == end && pickerPitch == pitch) return;
            firstPickerTile = first * columns;
            lastPickerTile = end;
            pickerPitch = pitch;
            pickerGrid.padding = new RectOffset(inset, inset, inset + Mathf.RoundToInt(first * pitch),
                inset + Mathf.RoundToInt((rowCount - last) * pitch));
            var template = potionPicker.Require<BindingMap>("tile");
            int count = end - firstPickerTile;
            for (int i = 0; i < count; i++)
            {
                if (i == potionTiles.Count)
                {
                    var clone = UnityEngine.Object.Instantiate(template, pickerGrid.transform, false);
                    // 选框中心和九宫格内沿都带半透明黑色。只画外围，并让头像、星级和等级保持原亮度。
                    var border=clone.Require<Image>("highlight");
                    border.fillCenter=false;
                    border.transform.SetAsFirstSibling();
                    potionTiles.Add(clone.gameObject);
                    int slot = i;
                    clone.Require<GameButton>("choose").onClick.AddListener(() =>
                    {
                        if (potionBusy || pendingPotion != null || pickerRows == null || slot + firstPickerTile >= lastPickerTile) return;
                        potionTarget = pickerRows[firstPickerTile + slot];
                        for (int j = 0; j < lastPickerTile - firstPickerTile; j++)
                            potionTiles[j].GetComponent<BindingMap>().Require<Image>("highlight").enabled = slot == j;
                        PaintPotionDetail();
                    });
                }
                var tile = potionTiles[i].GetComponent<BindingMap>();
                var hero = pickerRows[firstPickerTile + i];
                var art = artwork[hero.templateId];
                tile.name = NodeLabel.Format(hero.instanceId);
                var avatar = tile.Require<BindingMap>("avatar");
                SetSprite(avatar.Require<Image>("face"), pickerFaces.Get(hero.templateId));
                SetSprite(avatar.Require<Image>("role"), art.role);
                HeroAvatarBinder.ShowStars(avatar, hero.stars, hero.awakenings);
                var badge = avatar.Require<BindingMap>("level");
                SetSprite(badge.Require<Image>("element"), growthBag.Require<Image>("element." + art.elementId).sprite);
                HeroLevelBadgeBinder.Show(badge, hero.level);
                tile.Require<Image>("highlight").enabled = hero == potionTarget;
                tile.gameObject.SetActive(true);
            }
            for (int i = count; i < potionTiles.Count; i++) potionTiles[i].SetActive(false);
            LayoutRebuilder.MarkLayoutForRebuild(pickerScroll.content);
        }

        private void PaintPotionDetail()
        {
            view.LayoutPotionPicker(potionPicker);
            HomeHeroArt.Hero art=null;
            if(potionTarget!=null)artwork.TryGetValue(potionTarget.templateId,out art);
            potionPicker.Require<GameButton>("confirm").interactable=potionTarget!=null;
            potionPicker.Require<GameText>("message").text=potionTarget==null?locale.Resolve("bag.growth.noTargets"):"";
            var traits=new[]{("element",art?.elementId,art?.element),("role",art?.heroClass,art?.role),("zodiac",art?.zodiac,art?.zodiacIcon)};
            foreach(var trait in traits)
            {
                SetSprite(potionPicker.Require<Image>(trait.Item1+"Icon"),trait.Item3);
                potionPicker.Require<GameText>(trait.Item1+"Text").text = art == null ? "" :
                    trait.Item1 == "element" ? locale.Resolve("bag.growth.shortElement." + trait.Item2) : DetailLabel(trait.Item1,trait.Item2);
            }
            potionPicker.Require<GameText>("name").text=art?.name??"";
            var starRoot=potionPicker.Require<RectTransform>("stars");
            starRoot.anchoredPosition=new Vector2(potionPicker.Require<GameText>("name").preferredWidth+15f,0);
            HeroGradeStars.Show(starRoot, potionTarget?.stars ?? 0, potionTarget?.awakenings ?? 0, star, awakenedStar);
            var intro=potionPicker.Require<GameText>("intro");intro.text="";
            if(art!=null)try{intro.text=locale.Resolve("summon.reveal."+art.id+".intro");}catch(KeyNotFoundException){}
            pickerPortrait.ShowWithFallback(art,images,potionPicker.Require<Image>("illustration"));
            for(int i=0;i<3;i++)
            {
                var skill=art?.skills!=null && i<art.skills.Length?art.skills[i]:null;
                images.Skill(potionPicker.Require<Image>("skillIcon"+i),art?.id,skill?.id);
                potionPicker.Require<Image>("skillSoul"+i).enabled=!string.IsNullOrEmpty(skill?.burnCost);
            }
            int power=OwnedHeroPower(potionTarget);
            potionPicker.Require<GameText>("power").text=power>0?power.ToString("N0",CultureInfo.InvariantCulture):"";
            PaintPotionSkillRanks();
        }

        private void CancelPotionRankRead()
        {
            potionRankLifetime?.Cancel();
            potionRankLifetime?.Dispose();
            potionRankLifetime=null;
            potionRankRead=null;
            potionRankHero=null;
        }

        private void PaintPotionSkillRanks()
        {
            var instanceId=potionTarget?.instanceId;
            if(instanceId!=null && potionRankHero==instanceId && potionRankRead!=null)return;
            CancelPotionRankRead();
            foreach(var skill in potionSkillButtons)skill.SetRank(0);
            if(instanceId==null || growthApi==null)return;
            potionRankHero=instanceId;
            potionRankLifetime=CancellationTokenSource.CreateLinkedTokenSource(screen.Token);
            var token=potionRankLifetime.Token;
            potionRankRead=growthApi.FetchGrowthAsync(instanceId,token);
            _=ApplyPotionSkillRanksAsync(instanceId,potionRankRead,token);
        }

        private async Task ApplyPotionSkillRanksAsync(string instanceId,Task<HeroGrowthState> read,CancellationToken token)
        {
            try
            {
                var state=await read;
                if(token.IsCancellationRequested || read!=potionRankRead || state?.instanceId!=instanceId)return;
                // The growth response orders skills by their authored slot, as on the skill training page.
                for(int i=0;i<potionSkillButtons.Length;i++)
                    potionSkillButtons[i].SetRank(state.skills?.ElementAtOrDefault(i)?.rank??0);
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested) { }
            catch(Exception error)
            {
                if(!token.IsCancellationRequested && read==potionRankRead)
                {
                    potionRankRead=null;
                    Debug.LogWarning("Unable to read the selected hero's skill ranks: "+error.GetType().Name);
                }
            }
        }

        // hero 是持有实例，item 是灵药，read 是所选实例的预览请求（可空），token 随选择页取消。
        // 返回 Task<(HeroGrowthState before, HeroGrowthState after)>，保留同一笔未确认请求以供断线重试。
        private async Task<(HeroGrowthState before, HeroGrowthState after)> ApplyPotionAsync(
            HeroInventoryItem hero, HeroGrowthItem item, Task<HeroGrowthState> read, CancellationToken token,
            PotionChoice choice = null)
        {
            var key = hero.instanceId + "/" + item.itemId;
            if (!potionAttempts.TryGetValue(key, out var intent))
            {
                // 预览由选人页持有。取消确认不等慢请求完成，也不允许旧结果继续提交。
                if (read != null && !read.IsCompleted)
                {
                    var cancelled = new TaskCompletionSource<bool>();
                    using var registration = token.Register(() => cancelled.TrySetResult(true));
                    await Task.WhenAny(read, cancelled.Task);
                    token.ThrowIfCancellationRequested();
                }
                var before = await (read ?? growthApi.FetchGrowthAsync(hero.instanceId, token));
                token.ThrowIfCancellationRequested();
                if (before?.instanceId != hero.instanceId || before.heroId != hero.templateId || item.quantity <= 0 ||
                    (item.action=="awaken" && !CanAwakenWithPotion(item,before.level,before.stars,before.awakenings)))
                    throw new InvalidOperationException("Potion target changed.");
                var request = new HeroGrowthCommand { action = item.action, itemId = item.itemId,
                    quantity = 1, requestId = Guid.NewGuid().ToString("N") };
                potionAttempts[key] = intent = (request, before);
            }
            token.ThrowIfCancellationRequested();
            if (choice != null) choice.CancelPreparation = null;
            if (potionWindows != null) pendingPotion = intent.request;
            HeroGrowthState result;
            try { result = await growthApi.ApplyGrowthAsync(hero.instanceId, intent.request, token); }
            catch (HeroGrowthRejectedException)
            {
                potionAttempts.Remove(key);
                pendingPotion = null;
                throw;
            }
            token.ThrowIfCancellationRequested();
            if (result?.instanceId != hero.instanceId || result.heroId != hero.templateId)
                throw new InvalidOperationException("Potion response did not match the selected hero.");
            hero.stars = result.stars;
            hero.level = result.level;
            hero.awakenings = result.awakenings;
            growthBagState = new HeroGrowthBagState { items = result.items, gold = result.gold };
            potionAttempts.Remove(key);
            pendingPotion = null;
            return (intent.before, result);
        }

        private async Task UsePotion(CancellationToken token)
        {
            var lifetime=screen;
            var picker=potionPicker;
            if(potionBusy||potionTarget==null||lifetime==null||!picker)return;
            bool IsCurrentWindow()=>screen==lifetime && picker && !token.IsCancellationRequested && !lifetime.Token.IsCancellationRequested;
            using var preparation=CancellationTokenSource.CreateLinkedTokenSource(token,lifetime.Token);
            pickerPreparation=preparation;
            potionBusy=true;
            try
            {
                var hero=potionTarget;
                var item=bagItem;
                var read=potionRankHero==hero.instanceId?potionRankRead:null;
                var (before,result)=await ApplyPotionAsync(hero,item,read,preparation.Token);
                if(!IsCurrentWindow())return;
                CancelPotionRankRead();
                if(!await fadePotion(picker.gameObject,false)||!IsCurrentWindow())return;
                ReleasePotionPicker();
                PaintGrowthBag();
                await PlayPotionGrowthResult(before,result,item.action,lifetime);
            }
            catch(OperationCanceledException) when(preparation.IsCancellationRequested || !IsCurrentWindow()){}
            catch(Exception)
            {
                if(IsCurrentWindow())picker.Require<GameText>("message").text=locale.Resolve("bag.growth.failed");
            }
            finally
            {
                if(pickerPreparation==preparation)pickerPreparation=null;
                if(screen==lifetime)potionBusy=false;
            }
        }

        private static void ClearTiles(List<GameObject> tiles)
        {
            foreach(var tile in tiles)if(tile){tile.SetActive(false);UnityEngine.Object.Destroy(tile);}
            tiles.Clear();
        }
    }
}
