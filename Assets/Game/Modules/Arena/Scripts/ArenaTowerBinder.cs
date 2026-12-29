using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Arena
{
    public sealed partial class ArenaTowerBinder
    {
        private const string TeamWindow = "arena/tower/team";
        private readonly ArenaTower view;
        private readonly ILocaleService locale;
        private readonly WindowCoordinator windows;
        private readonly Func<CancellationToken, Task<TowerPageDto>> listing;
        private readonly Func<int, CancellationToken, Task<TowerTeamDto>> clearTeam;
        private readonly Func<CancellationToken, Task<TowerHeroDto[]>> inventory;
        private readonly Func<TowerStageDto, string[], CancellationToken, Task> startBattle;
        private readonly CharacterUiArt characterArt;
        private readonly Dictionary<Image, CharacterArtBinding<Sprite>> badges = new();
        private readonly Func<string, string> heroName;
        private readonly Dictionary<string, ArenaDraftArt.Hero> art;
        private readonly ArenaDraftArt draftArt;
        private readonly Func<Task> home, simulation, shop;
        private readonly Action<string> notice;
        private readonly Func<CancellationToken,Task<TowerSquadsDto>> loadSquads,addSquad;
        private readonly Func<TowerSquadDto,CancellationToken,Task> saveSquad;
        private readonly Func<int,CancellationToken,Task> selectSquad;
        private readonly Action<string> headerAction;
        private TowerPageDto pageData;
        private BindingScope page;
        private GameObject highlight;
        private TowerStageDto selected;
        private bool starting;
        private Func<Task> closeTeam;
        private Func<Task> closeRename;
        public Func<GameObject,bool,Task<bool>> FadePanel { private get; set; }
        public Func<string,int,int,int,CancellationToken,Task> ShowHero { get; set; }
        public Func<string,int,int,int,string,CancellationToken,Task> ShowOwnedHero { get; set; }
        public Func<CancellationToken,Task> OpenRecords { get; set; }
        public bool RecheckSimulation { private get; set; }
        public TowerRewardDto LastBattleReward { private get; set; }
        public Action<BindingScope, string[]> PrepareBattle { private get; set; }
        public IAssetService FormationAssets { private get; set; }

        public ArenaTowerBinder(ArenaTower view, ILocaleService locale, WindowCoordinator windows,
            Func<CancellationToken, Task<TowerPageDto>> list, Func<int, CancellationToken, Task<TowerTeamDto>> clearTeam,
            Func<CancellationToken, Task<TowerHeroDto[]>> inventory, Func<TowerStageDto, string[], CancellationToken, Task> startBattle,
            CharacterUiArt characterArt, Func<Task> home, Func<Task> simulation, Func<Task> shop, Action<string> notice,
            Func<string, string> heroName = null, ArenaDraftArt draftArt = null,
            Func<CancellationToken,Task<TowerSquadsDto>> loadSquads=null,
            Func<TowerSquadDto,CancellationToken,Task> saveSquad=null,
            Func<int,CancellationToken,Task> selectSquad=null,
            Func<CancellationToken,Task<TowerSquadsDto>> addSquad=null,Action<string> headerAction=null)
        {
            this.view = view; this.locale = locale; this.windows = windows; listing = list;
            this.clearTeam = clearTeam; this.inventory = inventory; this.startBattle = startBattle;
            this.characterArt = characterArt ?? throw new ArgumentNullException(nameof(characterArt)); this.home = home; this.simulation = simulation; this.shop = shop;
            this.notice = notice; this.heroName = heroName;
            this.loadSquads=loadSquads; this.saveSquad=saveSquad; this.selectSquad=selectSquad;
            this.addSquad=addSquad; this.headerAction=headerAction;
            this.draftArt = draftArt;
            art = draftArt ? draftArt.Heroes.ToDictionary(h => h.Id, StringComparer.Ordinal) : new Dictionary<string, ArenaDraftArt.Hero>();
        }

        // 加载竞技场列表，scope 为 BindingScope 页面作用域，返回 Task 等待首屏就绪。
        public async Task OpenAsync(BindingScope scope)
        {
            page = scope;
            scope.Add(() =>
            {
                selected = null; highlight = null; starting = false; page = null; pageData = null;
                if (view.Root) view.Hide();
            });
            view.Show();
            view.Row.SetActive(false);
            view.Overlay.gameObject.SetActive(false);
            view.Button("back").BindBack(scope, () => closeRename?.Invoke() ?? closeTeam?.Invoke()
                ?? (windows.TryCloseOverlay() ? Task.CompletedTask : home()));
            // 只拦截模拟战。名册按服务端选禁规则去重，点击时不再加载装备、神器或逐个计算战力。
            view.Button("simulation").Bind(scope, _ =>
            {
                return CanEnterSimulation() ? simulation() : Task.CompletedTask;
            });
            view.Button("record").Bind(scope, ct =>
            {
                if(OpenRecords!=null)return OpenRecords(ct);
                notice(locale.Resolve("tower.record"));return Task.CompletedTask;
            });
            view.Button("shop").Bind(scope, _ => shop());
            BindRanks(scope);
            var challenge = view.Button("challenge");
            challenge.Bind(scope, _ => { if (selected?.unlocked == true && !starting) OpenTeam(selected, true); return Task.CompletedTask; });
            challenge.interactable = false;
            var season = view.Season;
            season.richText = true;
            season.overflowMode = TextOverflowModes.Overflow;
            season.text = locale.Resolve("tower.season");
            view.Text("rank").text = view.Text("progress").text = "";
            view.Text("currentStage").text = view.Text("stageReward").text = "";
            view.RankIcon.enabled = false;
            view.Text("status").text = "";
            try
            {
                var state = await listing(scope.Token);
                scope.Token.ThrowIfCancellationRequested();
                Render(scope, state);
                BindFlagChanges?.Invoke(scope, flags =>
                {
                    if (scope.Token.IsCancellationRequested || state.flags == flags) return;
                    state.flags = flags;
                    refreshFormationFlags?.Invoke();
                });
                if (RecheckSimulation) CanEnterSimulation();
                previews=new FormationPresenter.PreviewCache(scope,FormationAssets);
                scope.Add(()=>{readyHeroes=null;readySquads=null;previews=null;});
                if(PrepareBattle!=null && selected?.unlocked==true)_=PrimeFormation(scope,selected);
            }
            catch (OperationCanceledException) when (scope.Token.IsCancellationRequested) { }
            catch (Exception) when (!scope.Token.IsCancellationRequested) { view.Text("status").text = locale.Resolve("arena.error.request_failed"); }
        }

        // 无参数，返回 bool。统一使用底部提示展示模拟战限制，保留当前关卡及上局奖励文字。
        private bool CanEnterSimulation()
        {
            if (pageData == null) return false;
            if (pageData.playerRank >= 40 && pageData.simulationHeroCount >= 10) return true;
            notice(locale.Resolve("arena.error.simulation_locked"));
            return false;
        }

        // state 为竞技场积分与段位配置，返回 void。更新段位名称、徽记与下一档进度。
        private void RenderRankSummary(TowerPageDto state)
        {
            view.Text("rank").text = RankLabel(state.rankId, state.division);
            view.RankIcon.sprite = view.RankArt(state.rankId);
            view.RankIcon.enabled = view.RankIcon.sprite != null;
            var nextRank = state.ranks?.FirstOrDefault(rank => rank.requiredScore > state.score);
            view.Text("progress").text = nextRank == null
                ? Format("tower.score", ScoreText(state.score))
                : Format("tower.progress", ScoreText(state.score), ScoreText(nextRank.requiredScore));
            // 进度条与文本共用下个段位的门槛。
            RenderRanks(nextRank);
        }

        private void Render(BindingScope scope, TowerPageDto state)
        {
            pageData=state;
            var list = view.List;
            RenderRankSummary(state);
            var current = state.stages.First(s => s.stage == state.currentStage);
            ShowStage(current);
            // A native row contains separate face, frame, class, two digits and up to six stars per hero.
            // Keep only the visible rows and one spare row on each side while retaining the full scroll extent.
            Canvas.ForceUpdateCanvases();
            var layout = list.content.GetComponent<VerticalLayoutGroup>();
            var fit = list.content.GetComponent<ContentSizeFitter>();
            layout.enabled = false;
            fit.enabled = false;
            float height = view.Row.GetComponent<LayoutElement>().preferredHeight;
            float step = height + layout.spacing;
            float fullHeight = state.stages.Length * step - layout.spacing;
            list.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, fullHeight);
            int capacity = Mathf.Min(state.stages.Length, Mathf.CeilToInt(list.viewport.rect.height / step) + 3);
            var rows = new BindingMap[capacity];
            var bound = new TowerStageDto[capacity];
            for (int i = 0; i < capacity; i++)
            {
                int slot = i;
                var row = rows[i] = Clone(view.Row, list.content, scope);
                var rect = (RectTransform)row.transform;
                rect.anchorMin = new Vector2(0,1);
                rect.anchorMax = Vector2.one;
                rect.pivot = new Vector2(.5f,1);
                rect.sizeDelta = new Vector2(0,height);
                var choose = row.Require<GameButton>("choose");
                choose.KeepBrightnessOnPress = true;
                choose.Bind(scope, _ =>
                {
                    if (bound[slot]?.unlocked == true) Select(bound[slot],row.Require<GameObject>("selected"));
                    return Task.CompletedTask;
                });
                for (int index = 0; index < 4; index++)
                {
                    int defenderIndex = index;
                    var defender = row.Require<GameButton>("defender" + index);
                    defender.KeepBrightnessOnPress = true;
                    defender.Bind(scope, async ct =>
                    {
                        var stage = bound[slot];
                        if (stage?.unlocked != true || starting || defenderIndex >= stage.heroIds.Length) return;
                        if (stage != selected) Select(stage, row.Require<GameObject>("selected"));
                        else if (ShowHero != null) await ShowHero(stage.heroIds[defenderIndex], stage.level,
                            stage.heroStars?.ElementAtOrDefault(defenderIndex) ?? 0,
                            stage.heroAwakenings?.ElementAtOrDefault(defenderIndex) ?? 0, ct);
                    });
                }
                row.Require<GameButton>("inspect").Bind(scope, _ =>
                {
                    if (!starting && bound[slot]?.cleared == true) OpenTeam(bound[slot],false);
                    return Task.CompletedTask;
                });
            }

            int currentIndex = Array.IndexOf(state.stages,current);
            float overflow = Mathf.Max(0,fullHeight-list.viewport.rect.height);
            float offset = Mathf.Clamp(currentIndex*step + height*.5f - list.viewport.rect.height*.5f,0,overflow);
            list.StopMovement();
            list.content.anchoredPosition = new Vector2(0,offset);
            selected = current;
            RefreshVisible(Vector2.zero);
            view.Button("challenge").interactable = current.unlocked;
            if (LastBattleReward != null)
            {
                view.Text("status").text = RewardSummary(LastBattleReward);
                LastBattleReward = null;
            }
            list.onValueChanged.AddListener(RefreshVisible);
            scope.Add(() => list.onValueChanged.RemoveListener(RefreshVisible));

            void RefreshVisible(Vector2 _)
            {
                int start = Mathf.Clamp(Mathf.FloorToInt(list.content.anchoredPosition.y/step)-1,0,state.stages.Length-capacity);
                for (int index=start;index<start+capacity;index++)
                {
                    int slot = index % capacity;
                    var row = rows[slot];
                    var stage = state.stages[index];
                    if (bound[slot] == stage) continue;
                    bound[slot] = stage;
                    ((RectTransform)row.transform).anchoredPosition = new Vector2(0,-index*step);
                    row.Require<GameText>("label").text = Format("tower.stage", stage.stage);
                    string stateKey = stage.cleared ? "cleared" : stage.unlocked ? "current" : "locked";
                    row.Require<GameText>("state").text = Format("tower.row",stage.level,locale.Resolve("tower."+stateKey));
                    SetBadge(scope, row.Require<Image>("leader"),stage.heroIds.FirstOrDefault(),stage.level);
                    for (int i=0;i<4;i++)
                    {
                        bool present = i < stage.heroIds.Length;
                        var defender = row.Require<GameButton>("defender"+i);
                        defender.gameObject.SetActive(present);
                        defender.interactable = stage.unlocked;
                        SetBadge(scope, row.Require<Image>("portrait"+i),present ? stage.heroIds[i] : null,stage.level,
                            stage.heroStars != null && i < stage.heroStars.Length ? stage.heroStars[i] : 0,
                            stage.heroAwakenings != null && i < stage.heroAwakenings.Length ? stage.heroAwakenings[i] : 0);
                    }
                    var marker = row.Require<GameObject>("selected");
                    marker.SetActive(stage == selected);
                    if (stage == selected) highlight = marker;
                    else if (highlight == marker) highlight = null;
                    row.Require<GameButton>("choose").interactable = stage.unlocked;
                    row.Require<GameButton>("inspect").interactable = stage.cleared;
                    row.Require<Image>("inspectIcon").color = stage.cleared ? new Color(1,1,1,.83f) : new Color(1,1,1,.30f);
                }
            }
        }

        private static string ScoreText(int score) => score.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

        private bool CanEarnScore(TowerStageDto stage) => !stage.cleared && stage.unlocked && pageData.scorePerClear > 0;

        private string VictoryPreview(TowerStageDto stage)
        {
            string conquest = pageData.nextWinBonus > 0
                ? Format("tower.points_streak", stage.reward, pageData.nextWinBonus)
                : Format("tower.points", stage.reward);
            return CanEarnScore(stage) ? conquest + "\n" + Format("tower.first_clear", pageData.scorePerClear) : conquest;
        }

        private string RewardSummary(TowerRewardDto receipt)
        {
            if (receipt.creditedPoints == 0) return Format("tower.reward_loss", receipt.stage);
            string conquest = receipt.streakBonus > 0
                ? Format("tower.reward_streak", receipt.stage, receipt.creditedPoints, receipt.basePoints, receipt.streakBonus)
                : Format("tower.reward_win", receipt.stage, receipt.creditedPoints);
            return receipt.scoreGain > 0 ? Format("tower.first_reward", conquest, receipt.scoreGain) : conquest;
        }

        private void ShowStage(TowerStageDto stage)
        {
            view.Text("currentStage").text = Format("tower.target", stage.stage);
            view.Text("stageReward").text = VictoryPreview(stage);
            view.Text("status").text = Format("tower.stage_selected", stage.stage);
        }

        private void Select(TowerStageDto stage, GameObject marker)
        {
            if (highlight) highlight.SetActive(false);
            selected = stage; highlight = marker; highlight.SetActive(true);
            ShowStage(stage);
            view.Button("challenge").interactable = stage.unlocked && !starting;
        }

        private void OpenTeam(TowerStageDto stage, bool editable)
        {
            windows.ShowOverlay(TeamWindow, scope =>
            {
                var overlay = view.Overlay;
                overlay.gameObject.SetActive(true);
                if(editable)
                {
                    if(!overlay.TryGetComponent<CanvasGroup>(out var group))group=overlay.gameObject.AddComponent<CanvasGroup>();
                    group.alpha=0;group.interactable=false;group.blocksRaycasts=true;
                    scope.Add(()=>{if(group){group.alpha=1;group.interactable=true;}});
                }
                else if (FadePanel != null) _ = FadePanel(overlay.gameObject,true);
                closeTeam = async () =>
                {
                    if (FadePanel != null && !await FadePanel(overlay.gameObject,false)) return;
                    if (!scope.Token.IsCancellationRequested) windows.CloseOverlay(TeamWindow);
                };
                scope.Add(() => { closeTeam=null;closeRename=null;if (overlay) overlay.gameObject.SetActive(false); });
                overlay.Require<GameObject>("scene").SetActive(editable);
                overlay.Require<GameObject>("history").SetActive(!editable);
                var title = overlay.Require<GameText>(editable ? "title" : "historyTitle");
                title.text = "";
                var close = overlay.Require<GameButton>(editable ? "back" : "historyBack");
                close.KeepBrightnessOnPress = !editable;
                close.BindBack(scope, () => closeRename?.Invoke() ?? closeTeam());
                var confirm = overlay.Require<GameButton>("confirm");
                confirm.gameObject.SetActive(editable);
                confirm.interactable = false;
                var template = overlay.Require<GameObject>("row");
                template.SetActive(false);
                _ = LoadTeam(scope, overlay, title, stage, editable);
            });
        }

        // scope 是弹板生命周期，overlay 和 title 为界面绑定，stage 为挑战关卡，editable 区分出战与记录。
        // 返回 Task，先绑定首屏和播放入场，再允许预热战斗。
        private async Task LoadTeam(BindingScope scope, BindingMap overlay, GameText title, TowerStageDto stage, bool editable)
        {
            try
            {
                if (!editable)
                {
                    var record = await clearTeam(stage.stage,scope.Token);
                    scope.Token.ThrowIfCancellationRequested();
                    title.text = Format("tower.first_team", stage.stage);
                    for (int i = 0; i < 4; i++)
                    {
                        var ally = i < record.heroes.Length ? record.heroes[i] : null;
                        SetBadge(scope, overlay.Require<Image>("historyAlly" + i), ally?.heroId, ally?.level ?? 0, ally?.stars ?? 0, ally?.awakenings ?? 0);
                        SetBadge(scope, overlay.Require<Image>("historyEnemy" + i), i < record.defenderHeroIds.Length ? record.defenderHeroIds[i] : null,
                            stage.level, stage.heroStars != null && i < stage.heroStars.Length ? stage.heroStars[i] : 0,
                            stage.heroAwakenings != null && i < stage.heroAwakenings.Length ? stage.heroAwakenings[i] : 0);
                    }
                    return;
                }
                // 长时间停留后重新获取名册与队伍，仍可复用已准备的模型。
                bool recent=Time.realtimeSinceStartupAsDouble-primedAt<10;
                var rosterTask=recent&&readyHeroes!=null&&!readyHeroes.IsFaulted&&!readyHeroes.IsCanceled?readyHeroes:inventory(scope.Token);
                var squadsTask=recent&&readySquads!=null&&!readySquads.IsFaulted&&!readySquads.IsCanceled?readySquads:loadSquads(scope.Token);
                readyHeroes=null;readySquads=null;
                var group=overlay.GetComponent<CanvasGroup>();
                var shared=overlay.Require<BindingMap>("formation");
                await DelayedLoadingHint.RunAsync(()=>Task.WhenAll(rosterTask,squadsTask),()=>
                {
                    // 慢请求仍允许返回，不让上一次的队伍在等待时接收操作。
                    shared.gameObject.SetActive(false);
                    scope.Add(()=>{if(shared)shared.gameObject.SetActive(true);});
                    group.alpha=1;group.interactable=true;
                },scope.Token);
                scope.Token.ThrowIfCancellationRequested();
                shared.gameObject.SetActive(true);
                var heroes=await rosterTask;
                var squads=await squadsTask;
                var byId=heroes.ToDictionary(h=>h.instanceId);
                PaintFormationFooter(overlay,stage);
                // Defenders are fixed for this page. Start both lineups in parallel and
                // let the presenter publish each side together, including level badges.
                var defenders=new FormationHero[4];
                for (int i=0;i<defenders.Length && i<stage.heroIds.Length;i++)
                {
                    var id=stage.heroIds[i];
                    if(string.IsNullOrEmpty(id))continue;
                    art.TryGetValue(id,out var source);
                    defenders[i]=new FormationHero
                    {
                        templateId=id,level=stage.level,elementId=source?.Element,role=source?.ClassIcon,
                        levelBackground=source!=null?view.Element(source.Element):null
                    };
                }
                var enemyReady=FormationPresenter.BindDefenders(overlay,characterArt,scope,defenders,previews);
                Task<bool> allyReady=null;
                HashSet<string> prepared = null;
                string[] queuedRoster=null;
                bool visible=false;
                await BindFormation(scope,overlay,stage,heroes,squads,slots=>
                {
                    if (PrepareBattle == null || pageData.flags < 1 || scope.Token.IsCancellationRequested) return;
                    // Only a membership change needs work. Keep the known defenders first
                    // so editing an empty team doesn't restart their in-flight parses.
                    var roster = stage.heroIds.Where(id => !string.IsNullOrEmpty(id))
                        .Concat(slots.Where(id => !string.IsNullOrEmpty(id) && byId.ContainsKey(id)).Select(id => byId[id].heroId))
                        .Distinct(StringComparer.Ordinal).ToArray();
                    if (prepared != null && prepared.SetEquals(roster)) return;
                    prepared = new HashSet<string>(roster, StringComparer.Ordinal);
                    if(visible)PrepareBattle(scope,roster);
                    else queuedRoster=roster;
                },task=>allyReady=task);
                scope.Token.ThrowIfCancellationRequested();
                var ready=Task.WhenAll(enemyReady,allyReady);
                using var limit=CancellationTokenSource.CreateLinkedTokenSource(scope.Token);
                if(!ready.IsCompleted)await Task.WhenAny(ready,Task.Delay(900,limit.Token));
                limit.Cancel();
                scope.Token.ThrowIfCancellationRequested();
                if(group.alpha==0)
                {
                    var left=(RectTransform)shared.Require<ScrollRect>("squads").transform.parent;
                    var right=(RectTransform)shared.Require<ScrollRect>("list").transform.parent;
                    var lp=left.anchoredPosition;var rp=right.anchoredPosition;
                    var scene=(RectTransform)overlay.Require<GameObject>("scene").transform;
                    var basePos=scene.anchoredPosition;
                    double start=Time.realtimeSinceStartupAsDouble;
                    try
                    {
                        for(float progress=0;progress<1;)
                        {
                            progress=Mathf.Clamp01((float)(Time.realtimeSinceStartupAsDouble-start)/.18f);
                            float delta=Mathf.Pow(1-progress,3);
                            group.alpha=1-delta;
                            scene.anchoredPosition=basePos+Vector2.down*(62*delta);
                            left.anchoredPosition=lp+Vector2.left*(110*delta);
                            right.anchoredPosition=rp+Vector2.right*(140*delta);
                            if(progress>=1)break;
                            await Task.Yield();
                            scope.Token.ThrowIfCancellationRequested();
                        }
                    }
                    finally
                    {
                        if(left)left.anchoredPosition=lp;
                        if(right)right.anchoredPosition=rp;
                        if(scene)scene.anchoredPosition=basePos;
                    }
                }
                visible=true;
                if(queuedRoster!=null)PrepareBattle?.Invoke(scope,queuedRoster);
            }
            catch (OperationCanceledException) when (scope.Token.IsCancellationRequested) { }
            catch (Exception error) when (!scope.Token.IsCancellationRequested)
            {
                title.text=locale.Resolve("arena.error.request_failed");
                Debug.LogWarning("Formation opening: "+error.Message);
            }
            finally
            {
                if(editable&&!scope.Token.IsCancellationRequested&&overlay)
                {
                    var visibility=overlay.GetComponent<CanvasGroup>();
                    visibility.alpha=1;visibility.interactable=true;
                }
            }
        }

        private async Task Begin(TowerStageDto stage, string[] chosen)
        {
            if (starting || !chosen.Any(id=>!string.IsNullOrEmpty(id)) || page == null) return;
            var scope = page;
            starting = true;
            var ids = chosen.ToArray();
            var formation = view.Overlay;
            if (!formation.TryGetComponent<CanvasGroup>(out var input))
                input = formation.gameObject.AddComponent<CanvasGroup>();
            bool wasInteractable = input.interactable;
            input.interactable = false;
            view.Button("challenge").interactable = false;
            try
            {
                await startBattle(stage,ids,scope.Token);
                if (page == scope) windows.CloseOverlay(TeamWindow);
            }
            catch (OperationCanceledException) when (scope.Token.IsCancellationRequested) { }
            catch (Exception error) when (!scope.Token.IsCancellationRequested)
            {
                formation.Require<GameText>("feedback").text = locale.Resolve(error is System.IO.IOException &&
                    error.Message == "battle_presentation_changed" ? "tower.retry_expired" : "arena.error.request_failed");
            }
            finally
            {
                if (page == scope)
                {
                    if (input) input.interactable = wasInteractable;
                    starting = false;
                    view.Button("challenge").interactable = selected?.unlocked == true;
                }
            }
        }

        private static BindingMap Clone(GameObject template, RectTransform parent, BindingScope scope)
        {
            var row = Object.Instantiate(template, parent, false);
            row.SetActive(true);
            scope.Add(() => { if (row) { row.SetActive(false); Object.Destroy(row); } });
            return row.GetComponent<BindingMap>();
        }

        private void SetBadge(BindingScope scope, Image face, string id, int level, int configuredStars = 0, int awakenings = 0)
        {
            if (!badges.TryGetValue(face, out var binding))
            {
                binding = new CharacterArtBinding<Sprite>(scope, sprite =>
                {
                    if (face) { face.sprite = sprite; face.enabled = sprite; }
                }, Debug.LogException);
                badges.Add(face, binding);
                scope.Add(() => badges.Remove(face));
                face.preserveAspect = true;
            }
            if (string.IsNullOrEmpty(id)) binding.Clear();
            else _ = ArenaArt.BindPortrait(binding, characterArt, id, card: false);
            var map = face.GetComponentInParent<BindingMap>(true);
            map.gameObject.SetActive(id != null);
            if (id == null) return;
            art.TryGetValue(id,out var hero);
            var role = map.Require<Image>("role");
            role.sprite = hero?.ClassIcon;
            role.enabled = role.sprite;
            var levelBadge=map.Require<BindingMap>("level");
            if (levelBadge.gameObject.activeSelf)
            {
                SetElement(levelBadge.Require<Image>("element"),hero?.Element);
                HeroLevelBadgeBinder.Show(levelBadge,level);
            }
            if (!map.Require<GameObject>("stars").activeSelf) return;
            int stars = configuredStars > 0 ? configuredStars : Mathf.Clamp(Mathf.Max(hero?.BaseStars ?? 0, (level+9)/10), 1, 6);
            // In mob_icon2.csb the star row/frame scales are .51/.50, versus .64/.70 for mob_icon.csb.
            const float arenaStarScale = (.51f / .50f) / (.64f / .70f);
            HeroAvatarBinder.ShowStars(map, stars, awakenings, arenaStarScale);
        }

        private void SetElement(Image plate,string element)
        {
            switch(element)
            {
                case "fire": case "ice": case "wind": case "dark": case "light":
                    plate.sprite=view.Element(element);
                    plate.enabled=plate.sprite;
                    break;
                default:
                    plate.enabled=false;
                    break;
            }
        }

        private string Format(string key, params object[] args) => string.Format(locale.Resolve(key), args);
    }
}
