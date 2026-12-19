using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed partial class HeroInventoryBinder
    {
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
        private RosterFilterControls potionFilters;
        private WindowCoordinator potionWindows;

        private int bagReadVersion, pickerReadVersion;
        private BindingScope bagItemsScope;

        private void BindGrowthBag(BindingScope owner)
        {
            var map=view.Root.GetComponent<BindingMap>();
            growthBag=map.Require<BindingMap>("bagGrowth");
            potionPicker=map.Require<BindingMap>("bagPotionPicker");
            bagGrid=growthBag.Require<GridLayoutGroup>("grid");
            pickerGrid=potionPicker.Require<GridLayoutGroup>("grid");
            fadePotion=panels.SetVisibleAsync;
            pickerPortrait=new HeroRosterPortrait(potionPicker.Require<RawImage>("live"),1024,true,38000,1.12f,.14f,matchSurfaceAspect:true);
            pickerPortrait.Attach(characterArt,owner);
            // unit_max_level_upgrad: 680×470 clipping stage; portrait origin (469,-200).
            pickerPortrait.FrameToStage((RectTransform)potionPicker.Require<RawImage>("live").transform.parent.parent,
                470,Vector2.zero,new Vector2(469,-200));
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
            potionPicker.Require<GameButton>("dismiss").BindBack(owner,ClosePotionPicker);
            potionPicker.Require<GameButton>("cancel").BindBack(owner,ClosePotionPicker);
            potionPicker.Require<GameButton>("confirm").BindBack(owner,()=>UsePotion(owner.Token));
            if(!roster)
            {
                potionWindows=new WindowCoordinator(owner.Token);
                owner.Add(potionWindows.Dispose);


                for(int index=0;index<3;index++)
                {
                    potionSkillButtons[index]=new HeroSkillButton(potionPicker.Require<BindingMap>("skillButton"+index));
                    var icon=potionPicker.Require<Image>("skill"+index);
                    int slot=index;
                    GameLongPress hold=null;
                    hold=HoldTooltipBinding.Bind(icon.gameObject,owner,()=>
                    {
                        if(potionTarget==null||!artwork.TryGetValue(potionTarget.templateId,out var art)||slot>=art.skills.Length)return;
                        HeroInformationBinder.ShowSkill(growthTooltip,potionPicker.Require<RectTransform>("skillAnchor"+slot),art.skills[slot],hold,potionPicker.Require<Image>("skillIcon"+slot).sprite);
                    });
                }
            }
            Canvas.willRenderCanvases+=FitGrowthGrids;
            owner.Add(()=>
            {
                Canvas.willRenderCanvases-=FitGrowthGrids;
                CancelPotionRankRead();
                bagItemsScope?.Dispose();ClearTiles(itemTiles);ClearTiles(potionTiles);
                pickerPortrait.Dispose();
                if(potionPicker) potionPicker.gameObject.SetActive(false);
                if(growthBag) growthBag.gameObject.SetActive(false);
            });
        }

        private void FitGrowthGrids()
        {
            if(growthBag && growthBag.gameObject.activeInHierarchy) Fit(bagGrid,8,1.29f);
            if(potionPicker && potionPicker.gameObject.activeInHierarchy){view.LayoutPotionPicker(potionPicker);Fit(pickerGrid,3,1f);pickerPortrait.Tick();}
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
                var fresh=await DelayedLoadingHint.RunAsync(()=>growthApi.FetchGrowthBagAsync(token),
                    ()=>{if(read==bagReadVersion&&tab==requested)growthBag.Require<GameText>("status").text=locale.Resolve(TextPrefix+"loading");},token);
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

        private async Task OpenPotionPicker()
        {
            if(bagItem==null || bagItem.quantity<1 || potionPicker.gameObject.activeSelf)return;
            potionPicker.transform.SetAsLastSibling();potionPicker.gameObject.SetActive(true);
            potionTarget=null;pendingPotion=null;
            PaintPotionSkillRanks();
            await potionWindows.ShowPageAsync(opening=>
            {
                bool awakening=bagItem.action=="awaken";
                var filter=potionPicker.Require<BindingMap>(awakening?"awakeningFilter":"filter");
                string[] sortKeys=awakening?new[]{"element","acquired","class","name","power"}:
                    new[]{"stars","level","name","acquired","power"};
                potionFilters=new RosterFilterControls(filter,
                    potionPicker.Require<GameButton>("sort"),potionPicker.Require<GameText>("order"),locale,potionWindows,
                    PaintPotionHeroes,"bag/potion/filter",sortKeys[0],sortKeys);
                potionFilters.Bind(opening);
                return Task.CompletedTask;
            });
            potionPicker.Require<GameText>("title").text=bagItem.name;
            potionPicker.Require<GameText>("hint").text=locale.Resolve("bag.growth."+bagItem.action);
            potionPicker.Require<GameButton>("confirm").interactable=false;
            potionPicker.Require<GameText>("message").text="";
            var token=screen.Token;
            var read=++pickerReadVersion;
            var entering=fadePotion(potionPicker.gameObject,true);
            try
            {
                var latest=await DelayedLoadingHint.RunAsync(()=>fetch(token),
                    ()=>{if(read==pickerReadVersion&&potionPicker.gameObject.activeSelf)potionPicker.Require<GameText>("message").text=locale.Resolve(TextPrefix+"loading");},token);
                if(!token.IsCancellationRequested && await entering && read==pickerReadVersion && potionPicker.gameObject.activeSelf)
                {
                    snapshot=latest;
                    PaintPotionHeroes();
                }
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(Exception) when(!token.IsCancellationRequested)
            { if(read==pickerReadVersion && potionPicker.gameObject.activeSelf)potionPicker.Require<GameText>("message").text=locale.Resolve("bag.growth.failed"); }
        }

        private async Task ClosePotionPicker()
        {
            if(potionBusy)return;
            if(potionWindows.TryCloseOverlay())return;
            growthTooltip.Hide();
            ++pickerReadVersion;
            CancelPotionRankRead();
            if(!await fadePotion(potionPicker.gameObject,false))return;
            potionPicker.gameObject.SetActive(false);pendingPotion=null;potionTarget=null;ClearTiles(potionTiles);
            pickerPortrait.SetVisible(false);
        }

        private bool CanReceivePotion(HeroInventoryItem hero) => bagItem.action=="ascend" ? hero.stars<bagItem.value :
            hero.stars>=bagItem.value && hero.awakenings<bagItem.value;

        private void PaintPotionHeroes()
        {
            var eligible=(snapshot?.heroes??Array.Empty<HeroInventoryItem>()).Where(hero=>CanReceivePotion(hero) &&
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
            var rows=sorted.ToArray();
            if(!rows.Contains(potionTarget))potionTarget=rows.FirstOrDefault();
            ClearTiles(potionTiles);
            var template=potionPicker.Require<BindingMap>("tile");
            foreach(var hero in rows)
            {
                var tile=UnityEngine.Object.Instantiate(template,pickerGrid.transform,false);tile.name=global::AstralOath.Client.Core.NodeLabel.Format(hero.instanceId);tile.gameObject.SetActive(true);potionTiles.Add(tile.gameObject);
                artwork.TryGetValue(hero.templateId,out var art);var avatar=tile.Require<BindingMap>("avatar");
                images.Thumb(avatar.Require<Image>("face"),art?.id);SetSprite(avatar.Require<Image>("role"),art?.role);
                HeroAvatarBinder.ShowStars(avatar, hero.stars, hero.awakenings);
                var badge=avatar.Require<BindingMap>("level");
                if(art!=null)SetSprite(badge.Require<Image>("element"),growthBag.Require<Image>("element."+art.elementId).sprite);
                HeroLevelBadgeBinder.Show(badge,hero.level);
                tile.Require<Image>("highlight").enabled=hero==potionTarget;
                tile.Require<GameButton>("choose").onClick.AddListener(()=>
                {
                    if(potionBusy||pendingPotion!=null)return;
                    potionTarget=hero;for(int i=0;i<rows.Length;i++)potionTiles[i].GetComponent<BindingMap>().Require<Image>("highlight").enabled=rows[i]==hero;
                    PaintPotionDetail();
                });
            }
            FitGrowthGrids();PaintPotionDetail();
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
                potionPicker.Require<GameText>(trait.Item1+"Text").text=art==null?"":DetailLabel(trait.Item1,trait.Item2);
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

        private async Task UsePotion(CancellationToken token)
        {
            var lifetime=screen;
            var picker=potionPicker;
            if(potionBusy||potionTarget==null||lifetime==null||!picker)return;
            bool IsCurrentWindow()=>screen==lifetime && picker && !token.IsCancellationRequested && !lifetime.Token.IsCancellationRequested;
            potionBusy=true;
            try
            {
                var hero=potionTarget;
                var intentKey=hero.instanceId+"/"+bagItem.itemId;
                if(!potionAttempts.TryGetValue(intentKey,out var intent))
                {
                    var currentRead=potionRankHero==hero.instanceId?potionRankRead:null;
                    var before=await (currentRead??growthApi.FetchGrowthAsync(hero.instanceId,token));
                    if(!IsCurrentWindow())return;
                    var request=new HeroGrowthCommand{action=bagItem.action,itemId=bagItem.itemId,quantity=1,requestId=Guid.NewGuid().ToString("N")};
                    potionAttempts[intentKey]=intent=(request,before);
                }
                pendingPotion=intent.request;
                var result=await growthApi.ApplyGrowthAsync(hero.instanceId,pendingPotion,token);
                if(!IsCurrentWindow())return;
                hero.stars=result.stars;hero.level=result.level;hero.awakenings=result.awakenings;
                growthBagState=new HeroGrowthBagState{items=result.items,gold=result.gold};
                potionAttempts.Remove(intentKey);pendingPotion=null;
                CancelPotionRankRead();
                if(!await fadePotion(picker.gameObject,false)||!IsCurrentWindow())return;
                picker.gameObject.SetActive(false);pickerPortrait.SetVisible(false);
                ClearTiles(potionTiles);PaintGrowthBag();
                await PlayPotionGrowthResult(intent.before,result,intent.request.action,lifetime);
            }
            catch(OperationCanceledException) when(!IsCurrentWindow()){}
            catch(Exception)
            {
                if(IsCurrentWindow())picker.Require<GameText>("message").text=locale.Resolve("bag.growth.failed");
            }
            finally{if(screen==lifetime)potionBusy=false;}
        }

        private static void ClearTiles(List<GameObject> tiles)
        {
            foreach(var tile in tiles)if(tile){tile.SetActive(false);UnityEngine.Object.Destroy(tile);}
            tiles.Clear();
        }
    }
}
