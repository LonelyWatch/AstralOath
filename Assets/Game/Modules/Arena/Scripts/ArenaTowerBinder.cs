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
        public Func<CancellationToken,Task> OpenRecords { get; set; }
        public Action<BindingScope, string[]> PrepareBattle { private get; set; }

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

        public async Task OpenAsync(BindingScope scope)
        {
            page = scope;
            scope.Add(() =>
            {
                selected = null; highlight = null; starting = false; page = null;
                if (view.Root) view.Hide();
            });
            view.Show();
            view.Row.SetActive(false);
            view.Overlay.gameObject.SetActive(false);
            view.Button("back").BindBack(scope, () => closeRename?.Invoke() ?? closeTeam?.Invoke()
                ?? (windows.TryCloseOverlay() ? Task.CompletedTask : home()));
            view.Button("simulation").Bind(scope, _ => simulation());
            view.Button("record").Bind(scope, ct =>
            {
                if(OpenRecords!=null)return OpenRecords(ct);
                notice(locale.Resolve("tower.record"));return Task.CompletedTask;
            });
            view.Button("shop").Bind(scope, _ => shop());
            var challenge = view.Button("challenge");
            challenge.Bind(scope, _ => { if (selected?.unlocked == true && !starting) OpenTeam(selected, true); return Task.CompletedTask; });
            challenge.interactable = false;
            view.Text("rank").text = view.Text("progress").text = "";
            view.RankIcon.enabled = false;
            view.Text("status").text = "";
            try
            {
                var state = await DelayedLoadingHint.RunAsync(()=>listing(scope.Token),
                    ()=>view.Text("status").text=locale.Resolve("arena.loading"),scope.Token);
                scope.Token.ThrowIfCancellationRequested();
                Render(scope, state);
            }
            catch (OperationCanceledException) when (scope.Token.IsCancellationRequested) { }
            catch (Exception) when (!scope.Token.IsCancellationRequested) { view.Text("status").text = locale.Resolve("arena.error.request_failed"); }
        }

        private void Render(BindingScope scope, TowerPageDto state)
        {
            pageData=state;
            var list = view.List;
            view.Text("rank").text = locale.Resolve("tower.rank." + state.rankId);
            view.RankIcon.sprite = view.RankArt(state.rankId);
            view.RankIcon.enabled = view.RankIcon.sprite != null;
            view.Text("progress").text = Format("tower.progress", state.highestCleared, state.stages.Length);
            var current = state.stages.First(s => s.stage == state.currentStage);
            view.Text("currentStage").text = Format("tower.target", current.stage);
            view.Text("stageReward").text = current.cleared ? "" : Format("tower.points", current.reward);
            view.Text("status").text = "";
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
            view.Text("status").text = Format("tower.stage_selected",current.stage);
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

        private void Select(TowerStageDto stage, GameObject marker)
        {
            if (highlight) highlight.SetActive(false);
            selected = stage; highlight = marker; highlight.SetActive(true);
            view.Text("status").text = Format("tower.stage_selected", stage.stage);
            view.Button("challenge").interactable = stage.unlocked && !starting;
        }

        private void OpenTeam(TowerStageDto stage, bool editable)
        {
            windows.ShowOverlay(TeamWindow, scope =>
            {
                var overlay = view.Overlay;
                overlay.gameObject.SetActive(true);
                if (FadePanel != null) _ = FadePanel(overlay.gameObject,true);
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

        private async Task LoadTeam(BindingScope scope, BindingMap overlay, GameText title, TowerStageDto stage, bool editable)
        {
            try
            {
                if (!editable)
                {
                    var record = await DelayedLoadingHint.RunAsync(()=>clearTeam(stage.stage,scope.Token),
                        ()=>title.text=locale.Resolve("arena.loading"),scope.Token);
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
                var rosterTask=inventory(scope.Token);
                var squadsTask=loadSquads(scope.Token);
                await DelayedLoadingHint.RunAsync(()=>Task.WhenAll(rosterTask,squadsTask),
                    ()=>title.text=locale.Resolve("arena.loading"),scope.Token);
                scope.Token.ThrowIfCancellationRequested();
                var heroes=await rosterTask;
                var squads=await squadsTask;
                var byId=heroes.ToDictionary(h=>h.instanceId);
                var chosen=new string[4];
                PaintFormationFooter(overlay,stage);
                var surfaces = new ArenaDraftPortrait[8];
                var models = new ArenaHeroSurface[surfaces.Length];
                scope.Add(() => { foreach (var model in surfaces) model?.Dispose(); });
                for (int i = 4; i < surfaces.Length; i++)
                {
                    string side = i < 4 ? "ally" : "enemy";
                    var output = overlay.Require<RawImage>(side + "Model" + (i % 4));
                    var fallback = overlay.Require<Image>(side + "Face" + (i % 4));
                    surfaces[i] = new ArenaDraftPortrait(output, miniature: true);
                    models[i] = new ArenaHeroSurface(characterArt, scope, surfaces[i], fallback, CharacterSkeletonUse.Model);
                }
                HashSet<string> prepared = null;
                await BindFormation(scope,overlay,stage,heroes,squads,slots=>
                {
                    chosen=slots;
                    RefreshModels();
                    if (PrepareBattle == null || pageData.flags < 1 || scope.Token.IsCancellationRequested) return;
                    // Only a membership change needs work. Keep the known defenders first
                    // so editing an empty team doesn't restart their in-flight parses.
                    var roster = stage.heroIds.Where(id => !string.IsNullOrEmpty(id))
                        .Concat(slots.Where(id => !string.IsNullOrEmpty(id) && byId.ContainsKey(id)).Select(id => byId[id].heroId))
                        .Distinct(StringComparer.Ordinal).ToArray();
                    if (prepared != null && prepared.SetEquals(roster)) return;
                    prepared = new HashSet<string>(roster, StringComparer.Ordinal);
                    PrepareBattle(scope, roster);
                });
                int lastFrame=-1;
                void Tick()
                {
                    if(scope.Token.IsCancellationRequested || Time.frameCount==lastFrame)return;
                    lastFrame=Time.frameCount;
                    foreach(var model in surfaces)model?.Tick(Time.unscaledDeltaTime);
                }
                Canvas.willRenderCanvases+=Tick;
                scope.Add(()=>Canvas.willRenderCanvases-=Tick);
                void RefreshModels()
                {
                    overlay.Require<GameText>("teamSize").text = chosen.Where(id=>!string.IsNullOrEmpty(id) && byId.ContainsKey(id)).Sum(id=>(long)byId[id].combatPower).ToString("N0");
                    for (int i = 4; i < surfaces.Length; i++)
                    {
                        bool ally = i < 4;
                        int at = i % 4;
                        TowerHeroDto member=null;
                        if(ally && !string.IsNullOrEmpty(chosen[at]))byId.TryGetValue(chosen[at],out member);
                        string id = ally ? member?.heroId : at < stage.heroIds.Length ? stage.heroIds[at] : null;
                        string side = ally ? "ally" : "enemy";
                        ArenaDraftArt.Hero definition = null;
                        if (id != null) art.TryGetValue(id, out definition);
                        overlay.Require<GameObject>(side + "Tag" + at).SetActive(id != null);
                        var role = overlay.Require<Image>(side + "Class" + at);
                        role.sprite = definition?.ClassIcon;
                        role.enabled = role.sprite;
                        var badge=overlay.Require<BindingMap>(side + "Level" + at);
                        SetElement(badge.Require<Image>("element"),definition?.Element);
                        _ = models[i].ShowAsync(id, definition?.Element);
                        if (id != null) HeroLevelBadgeBinder.Show(badge, member?.level ?? stage.level);
                    }
                }
            }
            catch (OperationCanceledException) when (scope.Token.IsCancellationRequested) { }
            catch (Exception) when (!scope.Token.IsCancellationRequested) { title.text = locale.Resolve("arena.error.request_failed"); }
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
            catch (Exception) when (!scope.Token.IsCancellationRequested)
            {
                formation.Require<GameText>("feedback").text = locale.Resolve("arena.error.request_failed");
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
