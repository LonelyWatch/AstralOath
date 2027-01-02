using System;
using AstralOath.Client.Core;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using TMPro;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    internal sealed class BattleSimulationPreview : IDisposable
    {
        private static readonly ProfilerMarker SubmitMarker = new ProfilerMarker("Astral.Battle.Submit");
        private static readonly ProfilerMarker RefreshMarker = new ProfilerMarker("Astral.Battle.Refresh");
        private const double SkillQuickCastSeconds = .5;
        private readonly BattleMatch match;
        private readonly BattleOnlineSession online;
        private readonly BattleOnlineTransitionAssets.Copy onlineCopy;
        private readonly BattleOnlineTransitionAssets onlineAssets;
        private BattleResultBinder resultPanel;
        private MockResultBinder mockResultPanel;
        private readonly Dictionary<GameObject, bool> mockCombatHudStates = new Dictionary<GameObject, bool>();
        private BattleFrenzyBinder frenzyPanel;
        private BindingScope frenzyScope;
        private readonly BattleOnlineHud onlineHud;
        private readonly BattleOpponentSoulRail opponentSouls;
        private CanvasGroup dungeonInputGate;
        private bool entering;
        internal Func<bool,bool> RankBeforeClear;
        private bool rankRequested,rankVisible;
        private bool dungeonResultPresented;
        private bool dungeonOverlayBlocked;
        private Action restoreDungeonArrival;
        private readonly Queue<(BattlePreviewActor Actor, string Id)> entrySkills;
        private readonly CancellationTokenSource entrySkillLifetime;
        private IEnumerator<Task> entrySkillSteps;
        private bool dungeonArrivalStarted;
        private Exception entrySkillFailure;
        private int entrySkillFrames;
        private double entrySkillSeconds, maxEntrySkillSeconds;
        private bool onlineInputSuspended;
        private string rejectedActionMessage;
        private float rejectionRemaining;
        private readonly BattleAiPolicy ai;
        private readonly Dictionary<string, int> maximumCostDiscount;
        private readonly Func<string, (string Name, Sprite Icon)> artifactCue;
        private readonly BattleHudBinder binder;
        private readonly BindingMap hud;
        private readonly Camera camera;
        private readonly Dictionary<string, BattleCatalogData.SkillRow> skills;
        private readonly Dictionary<string, BattleCatalogData.SkillRow> passiveSources;
        private readonly HashSet<string> openingResources;
        private readonly HashSet<string> barrierConversions;
        private readonly ILookup<string, BattleCatalogData.EffectRow> openingBuffs;
        private readonly ILookup<string, BattleCatalogData.EffectRow> afterAttackEffects;
        private readonly HashSet<BattleFlowEvent> presentedOpeningEvents = new HashSet<BattleFlowEvent>();
        private readonly Dictionary<string, string> messages;
        private readonly Dictionary<string, string> effectWordCopy;
        private readonly Dictionary<string, string> classes;
        private readonly Dictionary<string, Sprite> sprites;
        private readonly Sprite targetBadgeArt;
        private readonly Sprite railTargetBadgeArt;
        private BattleSkillPresentation skillPresentation;
        private readonly List<(BattleSkillPresentation Stage, float Duration)> recoveryStages = new List<(BattleSkillPresentation, float)>();
        private readonly BattleVoice voice;
        private readonly BattleTurnHud turnHud;
        private readonly BattleStatusArt statusArt;
        private readonly BattleSoulGauge soulGauge;
        private readonly BattleActivePortrait activePortrait;
        private readonly BattleActiveResource activeResource;
        private readonly GameText activeHp;
        private readonly Image activeHpFill;
        private View activeView;
        private readonly BattleTurnEntryEffects turnEntryEffects;
        private readonly BattleTurnFocus turnFocus;
        private readonly BattleActionFeedback actionFeedback;
        private readonly Dictionary<string, View> views = new Dictionary<string, View>(StringComparer.Ordinal);
        private readonly BattlePresentationRoster presentationRoster;
        private readonly Func<BattleUnitSnapshot,View> createView;
        private readonly Action<BattlePreviewActor,BattleUnitSnapshot,IReadOnlyList<BattleUnitSnapshot>> configureUnit;
        private readonly DungeonWaveTransition waveTransition;
        private readonly DungeonAutoSkills dungeonAutoSkills;
        private readonly DungeonPlaybackSpeed dungeonSpeed;
        private readonly DungeonStage dungeonStage;
        private bool dungeonClearPresented;
        private readonly DungeonBossHud bossHud;
        private readonly DungeonWaveHud waveHud;
        private readonly DungeonHudCover dungeonHudCover;
        private readonly List<BattleStatusSnapshot> bossStatuses=new List<BattleStatusSnapshot>();
        private readonly BattleMonsterAssets monsterArt;
        private readonly Queue<BattleFlowEvent> playback = new Queue<BattleFlowEvent>();
        private readonly List<(float At, string TargetId, Action Show)> pendingFeedback =
            new List<(float, string, Action)>();
        private readonly GameText banner;
        private readonly BattleSkillBanner skillBanner;
        private readonly BattleInspectionContent inspectionContent;
        private readonly InspectionPanel inspection;
        private readonly GameLongPress[] skillHolds = new GameLongPress[3];
        private BattleUnitSnapshot displayedActor;
        private (int Turn, string ActorId) lastReadyVoice;
        private readonly Action restore;
        private BattleFlowEvent pendingAbsorption;
        private float actionElapsed;
        private float impactSeconds;
        private float actionDuration;
        private float lastDamageImpact;
        private float artifactFeedbackAt;
        // 飘字按播放秒计时，技能命中点使用舞台时间。暂停、倍速统一由战斗时钟处理。
        private const float AdditionalDamageGap = BattleTurnHud.AdditionalDamageInterval * BattleSkillPresentation.StageRate;
        private readonly Dictionary<string, int> additionalWaves = new Dictionary<string, int>(StringComparer.Ordinal);
        private float firstAdditionalImpact;
        private float[] hitTimes = Array.Empty<float>();
        private int selected;
        private bool useSoulBurn;
        private bool autoBattle;
        private ulong? rejectedAutoSequence;
        private int lastClickedSkill = -1;
        private double lastSkillClickTime;
        private string presentedSkillId;
        private string presentedCasterId;
        private string forcedActorId;
        private bool cinematicVisible;
        private bool presentingNextTurn;
        private BattleFlowEvent pendingExtraTurn;
        private bool actionHasDirectHit;
        private readonly Dictionary<GameObject, bool> cinematicHudStates = new Dictionary<GameObject, bool>();

        // catalog 为战斗目录。按同英雄的派生技能槽反查被动，多个触发阶段共用一个名称。
        private static Dictionary<string, BattleCatalogData.SkillRow> IndexPassiveSources(BattleCatalogData catalog)
        {
            var result = new Dictionary<string, BattleCatalogData.SkillRow>(StringComparer.Ordinal);
            var sources = catalog.skills.Where(s => s.target == "passive").ToDictionary(s => s.id, StringComparer.Ordinal);
            var responses = catalog.skills.Where(s => s.hidden).ToDictionary(s => (s.heroId, s.slot));
            foreach (var rule in catalog.effects)
            {
                if (rule.operation is not ("trigger_skill" or "trigger_area_response" or "trigger_random_skill" or
                    "focus_response" or "trigger_full_resource" or "trigger_hidden" or "trigger_taunted_attack")) continue;
                if (sources.TryGetValue(rule.skillId, out var passive) &&
                    responses.TryGetValue((passive.heroId, rule.value), out var response))
                    result[response.id] = passive;
            }
            return result;
        }

        private static Dictionary<string, Sprite> IndexSprites(Sprite[] icons)
        {
            // Roster icons come first. The monster pack may import the same skill under a different GUID.
            var sprites = new Dictionary<string, Sprite>(icons.Length, StringComparer.Ordinal);
            foreach (var icon in icons) sprites.TryAdd(SourceAssetKey.Of(icon), icon);
            return sprites;
        }

        /// <summary>初始化战场表现、技能触发时点索引与首批角色。使用本地演示或在线会话提供的战斗事件。</summary>
        /// <param name="scene">Scene，承载本次战斗的场景。</param>
        /// <param name="hud">BindingMap，战斗界面组件索引。</param>
        /// <param name="binder">BattleHudBinder，处理战斗界面交互。</param>
        /// <param name="catalog">BattleCatalogData，技能、效果阶段、英雄和文案配表。</param>
        /// <param name="icons">Sprite[]，界面和状态图标。</param>
        /// <param name="graphs">TextAsset[]，技能演出图。</param>
        /// <param name="skillAssets">BattleSkillPresentationAsset[]，技能演出资源。</param>
        /// <param name="audioCatalog">TextAsset，音频索引。</param>
        /// <param name="audioBanks">TextAsset[]，战斗音频资源包。</param>
        /// <param name="damageFont">TMP_FontAsset，伤害字型。</param>
        /// <param name="impactBank">TextAsset，命中音效包。</param>
        /// <param name="stageBackground">GameObject，战斗舞台背景。</param>
        /// <param name="soulDisplay">BattleHudPreview.SpineEffect，灵魂显示动画。</param>
        /// <param name="soulConsume">BattleHudPreview.SpineEffect，灵魂消耗动画。</param>
        /// <param name="soulGain">BattleSoulFlights.Art，灵魂获得特效。</param>
        /// <param name="particles">TextAsset[]，粒子定义。</param>
        /// <param name="particleTextures">Texture2D[]，粒子纹理。</param>
        /// <param name="match">BattleMatch，本地战斗。在线时可为空。</param>
        /// <param name="inspectionPrefab">GameObject，战斗详情预制体。</param>
        /// <param name="readyDust">BattleHudPreview.SpineEffect，行动准备动画。</param>
        /// <param name="skillTimelineOverrides">TextAsset，技能时间轴修正。</param>
        /// <param name="online">BattleOnlineSession，在线或回放会话。</param>
        /// <param name="onlineCopy">BattleOnlineTransitionAssets.Copy，在线战斗提示文案。</param>
        /// <param name="onlineAssets">BattleOnlineTransitionAssets，在线战斗过渡资源。</param>
        /// <param name="artifactCue">Func，根据神器标识查询名称和 Sprite 图标。</param>
        /// <param name="configureUnit">Action，按角色、单位快照及当前表现阵容配置新单位，避免读取后续波次。</param>
        /// <param name="monsterArt">BattleMonsterAssets，怪物展示资源。</param>
        /// <param name="waveArt">DungeonWaveArt，副本波次展示资源。</param>
        /// <param name="dungeonStage">DungeonStage，副本场景表现。</param>
        /// <param name="dungeonInputGate">CanvasGroup，副本交互开关。</param>
        /// <param name="dungeonAudio">BattleVoice.DungeonWarmup，已预热的副本声音。</param>
        /// <returns>构造函数无独立返回值，创建 BattleSimulationPreview 实例。</returns>
        public BattleSimulationPreview(Scene scene, BindingMap hud, BattleHudBinder binder, BattleCatalogData catalog,
            Sprite[] icons, TextAsset[] graphs, BattleSkillPresentationAsset[] skillAssets, TextAsset audioCatalog,
            TextAsset[] audioBanks, TMP_FontAsset damageFont, TextAsset impactBank, GameObject stageBackground,
            BattleHudPreview.SpineEffect soulDisplay, BattleHudPreview.SpineEffect soulConsume, BattleSoulFlights.Art soulGain,
            TextAsset[] particles, Texture2D[] particleTextures, BattleMatch match, GameObject inspectionPrefab = null,
            BattleHudPreview.SpineEffect readyDust = null, TextAsset skillTimelineOverrides = null,
            BattleOnlineSession online = null, BattleOnlineTransitionAssets.Copy onlineCopy = null,
            BattleOnlineTransitionAssets onlineAssets = null,
            Func<string, (string Name, Sprite Icon)> artifactCue = null,
            Action<BattlePreviewActor,BattleUnitSnapshot,IReadOnlyList<BattleUnitSnapshot>> configureUnit = null,
            BattleMonsterAssets monsterArt = null,DungeonWaveArt waveArt = null,DungeonStage dungeonStage=null,CanvasGroup dungeonInputGate=null,
            BattleVoice.DungeonWarmup dungeonAudio = null)
        {
            bool measureEntry = online != null && Debug.isDebugBuild;
            double started = measureEntry ? Time.realtimeSinceStartupAsDouble : 0d;
            this.hud = hud;
            this.binder = binder;
            this.artifactCue = artifactCue;
            this.configureUnit=configureUnit;this.monsterArt=monsterArt;this.dungeonStage=dungeonStage;
            if (inspectionPrefab) inspection = new InspectionPanel(inspectionPrefab, (RectTransform)hud.transform);
            camera = hud.GetComponentInParent<Canvas>().worldCamera;
            skills = catalog.skills.ToDictionary(skill => skill.id, StringComparer.Ordinal);
            passiveSources = IndexPassiveSources(catalog);
            barrierConversions = new HashSet<string>(
                catalog.effects.Where(row => row.operation == "barrier_conversion").Select(row => row.skillId),
                StringComparer.Ordinal);
            openingResources = new HashSet<string>(catalog.skills.Where(row =>
                row.resourceGain > 0 || row.resourceGainWhenBuffed > 0 || row.resourceCost > 0)
                .Select(row => row.id), StringComparer.Ordinal);
            openingBuffs = catalog.effects.Where(row => row.phase == "before_attack" && row.operation == "apply_status")
                .ToLookup(row => row.skillId, StringComparer.Ordinal);
            afterAttackEffects = catalog.effects.Where(row => row.phase == "after_attack")
                .ToLookup(row => row.skillId, StringComparer.Ordinal);
            classes = catalog.heroes.ToDictionary(hero => hero.id, hero => hero.heroClass, StringComparer.Ordinal);
            if(monsterArt)foreach(var art in monsterArt.entries)classes[art.id]=art.role;
            messages = catalog.messages.ToDictionary(item => item.key, item => item.zhCn, StringComparer.Ordinal);
            sprites = IndexSprites(icons);
            if(monsterArt) DungeonMonsterPortrait.Register(monsterArt, sprites);
            sprites.TryGetValue("game_hud_target1", out targetBadgeArt);
            sprites.TryGetValue("game_hud_target2", out railTargetBadgeArt);
            if (match == null && online == null) throw new ArgumentNullException(nameof(match));
            this.match = match;
            this.online = online;
            this.onlineCopy = onlineCopy;
            this.onlineAssets = onlineAssets;
            presentationRoster=new BattlePresentationRoster(Snapshot);
            entering = online != null;
            ai = new BattleAiPolicy(catalog);
            // Older snapshots can omit individual enhancement ranks. Only rule out
            // casts that are impossible even at maximum discount. The server checks the rank.
            maximumCostDiscount = catalog.enhancements.Where(row => row.kind == "resource_cost")
                .GroupBy(row => row.skillId).ToDictionary(group => group.Key, group => group.Sum(row => row.value));
            var units = scene.GetRootGameObjects().Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
            var statusRoot = hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status"));
            var unitPresentation = units.GetComponentInChildren<BattleActorStatusTemplate>(true)?.Profile;
            if (!statusRoot || !unitPresentation)
                throw new InvalidOperationException("BattleActor requires a unit status template and shared presentation profile.");
            if (unitPresentation.EffectWordCopy)
                effectWordCopy = Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, string>>(unitPresentation.EffectWordCopy.text);
            inspectionContent = new BattleInspectionContent(catalog, effectWordCopy);
            var deathTextures = unitPresentation.CreateDeathTextures();
            var deathParticles = unitPresentation.GetDeathParticles(online != null);
            statusArt = unitPresentation
                ? unitPresentation.CreateStatusArt()
                : new BattleStatusArt(null, null, null);
            var shieldAura = unitPresentation
                ? BattleStatusSkeletonEffect.Prepare(unitPresentation.ShieldAura, unitPresentation.ShieldAuraEffect)
                : null;
            var invincibleAura = unitPresentation
                ? BattleStatusSkeletonEffect.Prepare(unitPresentation.InvincibleAura, unitPresentation.InvincibleAuraEffect)
                : null;
            var stunStars = unitPresentation
                ? BattleStatusSkeletonEffect.Prepare(unitPresentation.StunStars, unitPresentation.StunStarsEffect, defaultSortingOffset: 1)
                : null;
            var sleepSymbols = BattleStatusSkeletonEffect.Prepare(unitPresentation.SleepSymbols, unitPresentation.SleepSymbolsEffect);
            // cs_player 的 212 和 233 使用同一个循环。骨架与 CFX 在共享战斗资源中各解析一次。
            var provokeMark = BattleStatusSkeletonEffect.Prepare(
                skillAssets?.FirstOrDefault(asset => asset.source == "effect/angry_mark.scsp"),
                skillAssets?.FirstOrDefault(asset => asset.source == "effect/taunt_angry.cfx")?.document, defaultSortingOffset: 1);
            var frostbite = BattleStatusSkeletonEffect.PrepareOneShot(unitPresentation.FrostbiteApplication, unitPresentation.FrostbiteApplicationEffect);
            var text = hud.Require<GameText>("wave");
            // The wave label becomes a digits-only counter in dungeons. New monster views
            // created after a wave change must still inherit the original language font.
            var fallbackWordFont = text.font;
            createView=state=>
            {
                    string team = state.Slot.Side == BattleSide.Ally ? "Allies" : "Enemies";
                    var slot = units.Find(global::AstralOath.Client.Core.NodeLabel.Path(team)).GetChild(state.Slot.Position - 1);
                    var actor = slot.GetComponentInChildren<BattlePreviewActor>(true);
                    var template = actor.GetComponent<BattleActorStatusTemplate>();
                    var marker = template.CreateMarker(statusRoot.Find(global::AstralOath.Client.Core.NodeLabel.Path(team)), slot.name);
                    try
                    {
                        sprites.TryGetValue("game_hud_bar_" + state.Element.ToString().ToLowerInvariant(), out var element);
                        var created=new View(slot, actor, marker, camera, unitPresentation, deathParticles, deathTextures,
                            statusArt, shieldAura, invincibleAura, stunStars, sleepSymbols, provokeMark, frostbite, element, state.Resource, fallbackWordFont, inspection == null ? null : InspectStatus,
                            () => ChooseTarget(state.InstanceId));
                        created.SetBossMarkerHidden(state.MonsterRank==MonsterRank.Boss);return created;
                    }
                    catch
                    {
                        RemoveOwnedObject(marker);
                        throw;
                    }
            };
            try
            {
                foreach(var state in Snapshot.Units)views.Add(state.InstanceId,createView(state));
            }
            catch
            {
                foreach (var view in views.Values) view.Restore();
                views.Clear();
                inspection?.Dispose();
                throw;
            }

            activeHp = hud.Require<GameText>("activeHp");
            var soul = hud.Require<GameText>("soulCount");
            var wave = hud.Require<GameText>("wave");
            string oldWave = wave.text;
            wave.text = Snapshot.Wave==null?"1 / 1":Snapshot.Wave.Index+"/"+Snapshot.Wave.Count;
            if(online?.PresentationMode==OnlineBattleMode.Dungeon && waveArt)
            {
                var intro=hud.Require<BindingMap>("dungeonIntro");
                waveTransition=new DungeonWaveTransition((RectTransform)hud.transform,waveArt,dungeonStage,intro);
                if(!online.IsReplay)
                {
                    dungeonSpeed=new DungeonPlaybackSpeed();
                    dungeonSpeed.Bind(hud.Require<GameButton>("speed"),waveArt.speedSprites.ToDictionary(SourceAssetKey.Of,StringComparer.Ordinal));
                }
            }
            if (online != null && CanUseAuto && waveArt)
                dungeonAutoSkills = new DungeonAutoSkills(hud.Require<BindingMap>("dungeonIntro"), waveArt, () => Snapshot, sprites);
            activePortrait = new BattleActivePortrait(hud.Require<Image>("activePortrait"));
            activeResource = new BattleActiveResource(hud,unitPresentation);
            activeHpFill = hud.Require<Image>("activeHpFill");
            var soulFill = hud.Require<Image>("soulFill");
            string oldName = text.text, oldHp = activeHp.text, oldSoul = soul.text;
            float oldHpFill = activeHpFill.fillAmount, oldSoulFill = soulFill.fillAmount;
            var skillGroup = hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skills")).gameObject;
            var burnButton = hud.Require<GameButton>("soulBurn").gameObject;
            bool oldSkillVisibility = skillGroup.activeSelf, oldBurnVisibility = burnButton.activeSelf;
            var buttons = SkillButtons().Select(button => (button, image: (Image)button.targetGraphic)).ToArray();
            var oldIcons = buttons.Select(item => item.image.sprite).ToArray();
            var oldDisabledBrightness = buttons.Select(item => item.button.KeepBrightnessWhenDisabled).ToArray();
            // Skills own their cooldown/availability art; input gating must not add the common disabled tint.
            foreach (var item in buttons) item.button.KeepBrightnessWhenDisabled = true;
            if (inspection != null)
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    int slot = i;
                    var button = buttons[i].button;
                    var hold = button.GetComponent<GameLongPress>() ?? button.gameObject.AddComponent<GameLongPress>();
                    hold.Held = () => InspectSkill(displayedActor, slot, buttons[slot].image, false);
                    skillHolds[i] = hold;
                }
            }
            restore = () =>
            {
                if (!hud) return;
                skillGroup.SetActive(oldSkillVisibility);
                burnButton.SetActive(oldBurnVisibility);
                text.text = oldName;
                activeHp.text = oldHp;
                soul.text = oldSoul;
                wave.text = oldWave;
                SetActorArt("Element", "cm_icon_promfire");
                SetActorArt("Class", "cm_icon_role_knight");
                activePortrait.Restore();
                if (activeHpFill is BattleActiveHealthBar bar) bar.SetEffectiveTrack(1f);
                activeHpFill.fillAmount = oldHpFill;
                soulFill.fillAmount = oldSoulFill;
                for (int i = 0; i < buttons.Length; i++)
                {
                    buttons[i].button.interactable = true;
                    buttons[i].image.sprite = oldIcons[i];
                    buttons[i].image.color = Color.white;
                    buttons[i].button.KeepBrightnessWhenDisabled = oldDisabledBrightness[i];
                }
                hud.Require<GameButton>("soulBurn").interactable = true;
            };

            banner = CreateText(hud.transform, text, "Battle State", new Vector2(0.5f, 1),
                new Vector2(0, -46), new Vector2(720, 40), 24);
            if (online != null && online.HasOnlineHeader)
            {
                onlineHud = new BattleOnlineHud(hud, online.Players, onlineCopy, sprites, onlineAssets, skillAssets,
                    showDecisionClock: !online.IsReplay);
                if (online.IsSpectator) onlineHud.UseObserverTurns(online.SpectatorState);
                banner.rectTransform.anchoredPosition = new Vector2(0, -423f);
                sprites.TryGetValue("game_hud_soul_dot", out var soulDot);
                opponentSouls = new BattleOpponentSoulRail((RectTransform)hud.transform.parent, soulDisplay, soulDot);
                opponentSouls.SetVisible(false);
            }
            skillBanner = new BattleSkillBanner((RectTransform)hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Top Bar")), text, sprites,
                waveTransition != null ? waveArt : null);
            actionFeedback = new BattleActionFeedback(skillAssets, hud.transform, unitPresentation.ChainFlash);
            actionFeedback.Clear(Snapshot.LastEventSequence);
            double buildGraphs = measureEntry ? Time.realtimeSinceStartupAsDouble : 0d;
            skillPresentation = new BattleSkillPresentation(units, graphs, skillAssets, camera, SetCinematicVisible, stageBackground,
                overrides: skillTimelineOverrides);
            double prepareSkills = measureEntry ? Time.realtimeSinceStartupAsDouble : 0d;
            // Only a live dungeon owns a run-in to cover this work. Replays and PvP stay synchronous.
            if (online?.Mode == OnlineBattleMode.Dungeon && waveTransition != null)
            {
                entrySkills = new Queue<(BattlePreviewActor, string)>();
                entrySkillLifetime = new CancellationTokenSource();
            }
            void PrepareSkill(BattlePreviewActor actor, string id)
            {
                if (entrySkills == null) skillPresentation.Prepare(actor, id);
                else entrySkills.Enqueue((actor, id));
            }
            foreach (var state in Snapshot.Units)
            {
                var actorView = views[state.InstanceId].Actor;
                // Install the actor's own timeline before hiding enemy renderers or starting a run.
                if (entrySkills != null) actorView.EnsureModelEffects(skillPresentation);
                foreach (string skillId in state.Form.SkillIds.Concat(skills.Values
                    .Where(row => row.hidden && row.heroId == state.DefinitionId).Select(row => row.id)).Distinct(StringComparer.Ordinal))
                {
                    skills.TryGetValue(skillId, out var row);
                    PrepareSkill(actorView, row?.presentationId ?? skillId);
                    if (!string.IsNullOrEmpty(row?.speedUpPresentationId))
                        PrepareSkill(actorView, row.speedUpPresentationId);
                    if (!string.IsNullOrEmpty(row?.counterPresentationId))
                        PrepareSkill(actorView, row.counterPresentationId);
                    if (!string.IsNullOrEmpty(row?.alternatePresentationId))
                        PrepareSkill(actorView, row.alternatePresentationId);
                    if (!string.IsNullOrEmpty(row?.burnPresentationId))
                        PrepareSkill(actorView, row.burnPresentationId);
                }
            }
            double prepareVoice = measureEntry ? Time.realtimeSinceStartupAsDouble : 0d;
            var warmedVoice = online?.Mode == OnlineBattleMode.Dungeon && !online.IsReplay && dungeonAudio != null
                ? dungeonAudio.Take(scene, audioCatalog, audioBanks, impactBank, Snapshot.Units
                    .Select(unit => unit.DefinitionId)
                    .Where(id => id != "preview.slime" && !(monsterArt && monsterArt.entries.Any(art => art.id == id))).ToArray())
                : null;
            voice = warmedVoice ?? new BattleVoice(audioCatalog, audioBanks, impactBank, Snapshot.Units.Select(unit => unit.DefinitionId), online?.IsReplay==true);
            try
            {
                if(monsterArt)
                    foreach(var art in monsterArt.entries)
                    {
                        foreach(var sound in art.animationSounds)voice.RegisterMonsterAnimation(art.id,sound.animation,sound.eventPath);
                        foreach(var skill in art.skills)
                        {
                            if(!skills.TryGetValue(skill.id,out var row) || string.IsNullOrEmpty(row.presentationId))continue;
                            string source=skill.effectEvent;
                            if(string.IsNullOrEmpty(source))source=art.animationSounds.FirstOrDefault(sound=>sound.animation=="skill"+skill.slot)?.eventPath;
                            voice.RegisterMonsterSkill(row.presentationId,source);
                        }
                    }
                double buildRemainingHud = measureEntry ? Time.realtimeSinceStartupAsDouble : 0d;
                turnHud = new BattleTurnHud(hud, unit => Label(unit.NameKey), sprites, damageFont,
                    (unit, slot, image) => InspectSkill(unit, slot, image, true),
                    InspectStatus, CloseInspection, statusArt, skills, unitPresentation,
                    EffectWordLabel("battle.hud.cooldown_turns"));
                if(online?.PresentationMode==OnlineBattleMode.Dungeon && waveArt && monsterArt)
                    bossHud=new DungeonBossHud(hud,waveArt,monsterArt,sprites,statusArt,Label,InspectStatus,(unit,slot,image)=>InspectSkill(unit,slot,image,true));
                soulGauge = new BattleSoulGauge(soulFill, soul, match?.MaximumSoul ?? BattleFlowRules.StandardMaximumSoul, soulDisplay, soulConsume, soulGain,
                    particles.Single(item => SourceAssetKey.Of(item) == "soul_pati_01.particle"),
                    particles.Single(item => SourceAssetKey.Of(item) == "soul_consume_pati.particle"),
                    particleTextures.ToDictionary(texture => SourceAssetKey.Of(texture) + ".sct", StringComparer.Ordinal));
                turnEntryEffects = new BattleTurnEntryEffects(units, views.Values.Select(view => view.Actor), readyDust);
                sprites.TryGetValue("focus", out var focusSprite);
                turnFocus = new BattleTurnFocus(units, focusSprite);
                if (online?.PresentationMode == OnlineBattleMode.MockArena && onlineAssets?.frenzyPrefab)
                {
                    frenzyScope = new BindingScope(default);
                    frenzyPanel = new BattleFrenzyBinder(hud.transform, onlineAssets.frenzyPrefab, frenzyScope, key => key switch
                    {
                        "battle.frenzy.stage" => onlineCopy.frenzyStage, "battle.frenzy.next" => onlineCopy.frenzyNext,
                        "battle.frenzy.maximum" => onlineCopy.frenzyMaximum, "battle.frenzy.increase" => onlineCopy.frenzyIncrease,
                        "battle.frenzy.decrease" => onlineCopy.frenzyDecrease, "battle.frenzy.attack" => onlineCopy.frenzyAttack,
                        "battle.frenzy.effectiveness" => onlineCopy.frenzyEffectiveness, "battle.frenzy.health" => onlineCopy.frenzyHealth,
                        "battle.frenzy.healing" => onlineCopy.frenzyHealing, "battle.frenzy.barrier" => onlineCopy.frenzyBarrier,
                        "battle.frenzy.description" => onlineCopy.frenzyDescription, _ => throw new ArgumentOutOfRangeException(nameof(key))
                    });
                }
                // Construct all text consumers (especially boss names) before switching the counter font.
                if(waveTransition!=null)
                {
                    waveHud=new DungeonWaveHud(hud,waveArt);
                    if(Snapshot.Wave!=null)waveHud.SetRoute(Snapshot.Wave.Index,Snapshot.Wave.Count,Snapshot.Wave.IsBoss);
                    waveTransition.Travel=waveHud.SetTravel;
                }
                Refresh();
                if(online?.Mode==OnlineBattleMode.Dungeon)
                {
                    this.dungeonInputGate=dungeonInputGate?dungeonInputGate:throw new InvalidOperationException("The scene host must supply its live dungeon input gate.");
                    BattleOnlineLaunch.BindDungeon(Snapshot.BattleId,(RectTransform)hud.GetComponentInParent<Canvas>().transform,
                        blocked=>
                        {
                            if(blocked&&Snapshot.Outcome!=BattleOutcome.InProgress)dungeonResultPresented=true;
                            dungeonOverlayBlocked=blocked;
                            if(dungeonInputGate){dungeonInputGate.interactable=!blocked;dungeonInputGate.blocksRaycasts=!blocked;}
                            UpdateDungeonHudCover();
                        });
                    BattleOnlineLaunch.BindDungeonVictory(Snapshot.BattleId,id=>
                    {
                        if(Snapshot.Outcome==BattleOutcome.AllyVictory && Snapshot.Units.Any(unit=>unit.DefinitionId==id && unit.Slot.Side==BattleSide.Ally))
                            voice.PlayVictory(id);
                    });
                }
                if (!entering) ShowOpeningEffectWords();
                if(online?.PresentationMode==OnlineBattleMode.Dungeon)dungeonHudCover=new DungeonHudCover(hud);
                if (measureEntry)
                {
                    static string Ms(double start, double end) => ((end - start) * 1000d).ToString("F0", System.Globalization.CultureInfo.InvariantCulture);
                    Debug.Log("ASTRAL_ARENA_INSTALL unitsAndHudMs=" + Ms(started, buildGraphs) +
                        " graphsMs=" + Ms(buildGraphs, prepareSkills) + " skillsMs=" + Ms(prepareSkills, prepareVoice) +
                        " audioMs=" + Ms(prepareVoice, buildRemainingHud) + " remainingHudMs=" + Ms(buildRemainingHud, Time.realtimeSinceStartupAsDouble) +
                        " audioWarmHit=" + (warmedVoice != null));
                }
            }
            catch
            {
                // A constructor failure leaves no simulation for the host to dispose.
                voice.Dispose();
                throw;
            }
        }

        // The launcher's await loop owns failure handling and scene teardown. Never lose an
        // exception to LateUpdate or enable the action HUD after a partially prepared graph.
        internal bool DungeonSkillsReady
        {
            get
            {
                if (entrySkillFailure != null)
                    throw new InvalidOperationException("Dungeon entry skill preparation failed.", entrySkillFailure);
                return entrySkills == null || entrySkills.Count == 0;
            }
        }

        internal void RequireDungeonSkills()
        {
            if (DungeonSkillsReady) return;
            if (dungeonArrivalStarted)
                throw new InvalidOperationException("Dungeon entry skills are still preparing.");
            // Direct scene previews can skip the run-in. Finish the same queue before showing input.
            while (entrySkills.Count > 0)
            {
                var skill = entrySkills.Dequeue();
                skillPresentation.Prepare(skill.Actor, skill.Id);
            }
        }

        private void TickEntrySkills()
        {
            if (!dungeonArrivalStarted || entrySkills == null || entrySkills.Count == 0) return;
            if (entrySkillSteps?.Current?.IsCompleted == false) return;
            double start = Time.realtimeSinceStartupAsDouble;
            try
            {
                // A queued graph still owns the input gate while its current dependency parses.
                for (int i = 0; i < 2 && entrySkills.Count > 0; i++)
                {
                    var skill = entrySkills.Peek();
                    entrySkillSteps ??= skillPresentation.PrepareEntrySkill(skill.Actor, skill.Id, entrySkillLifetime.Token);
                    if (entrySkillSteps.MoveNext()) break;
                    entrySkillSteps.Dispose();
                    entrySkillSteps = null;
                    entrySkills.Dequeue();
                    if (Time.realtimeSinceStartupAsDouble - start >= .004) break;
                }
            }
            catch (Exception error)
            {
                entrySkillFailure = error;
                entrySkills.Clear();
                return;
            }
            if (!Debug.isDebugBuild) return;
            var elapsed = Time.realtimeSinceStartupAsDouble - start;
            entrySkillFrames++;
            entrySkillSeconds += elapsed;
            maxEntrySkillSeconds = Math.Max(maxEntrySkillSeconds, elapsed);
            if (entrySkills.Count == 0)
                Debug.Log("ASTRAL_DUNGEON_SKILLS frames=" + entrySkillFrames +
                    " workMs=" + Math.Round(entrySkillSeconds * 1000) + " peakMs=" + Math.Round(maxEntrySkillSeconds * 1000));
        }

        // 无参数，返回 void。进场结束才随 HUD 恢复双方魂力，独立渲染的光球不会提前穿过界面淡入。
        internal void FinishOnlineEntry()
        {
            if (!entering) return;
            RestoreDungeonArrival();
            dungeonHudCover?.ShowEntryTop(false);
            entering = false;
            opponentSouls?.SetVisible(true);
            opponentSouls?.Restore(Snapshot.EnemySoul);
            Refresh();
            ShowOpeningEffectWords();
        }

        internal void BeginDungeonArrival(Action completed)
        {
            if(!entering||dungeonArrivalStarted||online?.PresentationMode!=OnlineBattleMode.Dungeon||waveTransition==null)
                throw new InvalidOperationException("A prepared dungeon owns its arrival presentation.");
            dungeonArrivalStarted = true;
            dungeonHudCover?.ShowEntryTop(true);
            var renderers=Snapshot.Units.Where(unit=>unit.Slot.Side==BattleSide.Enemy)
                .SelectMany(unit=>views[unit.InstanceId].Actor.transform.parent.GetComponentsInChildren<Renderer>(true))
                .Distinct().ToDictionary(renderer=>renderer,renderer=>renderer.forceRenderingOff);
            restoreDungeonArrival=()=>{foreach(var pair in renderers)if(pair.Key)pair.Key.forceRenderingOff=pair.Value;};
            foreach(var renderer in renderers.Keys)renderer.forceRenderingOff=true;
            waveTransition.ArrivalEncounterStarted=RestoreDungeonArrival;
            waveTransition.BeginArrival(Snapshot.Units.Where(unit=>unit.IsAlive&&unit.Slot.Side==BattleSide.Ally)
                .Select(unit=>views[unit.InstanceId].Actor),()=>{RestoreDungeonArrival();completed?.Invoke();});
        }

        private void RestoreDungeonArrival()
        {
            var restore=restoreDungeonArrival;restoreDungeonArrival=null;restore?.Invoke();
        }

        private void ShowOpeningEffectWords()
        {
            var opening = online?.OpeningArtifactEvents ?? match?.OpeningEvents;
            if (opening != null && artifactCue != null)
                foreach (var item in opening)
                    if (item.Kind == BattleFlowEventKind.ArtifactTriggered)
                        ShowArtifactWord(item);

            if (Snapshot.LastCommandSequence != 0) return;
            foreach (var unit in Snapshot.Units)
                if (unit.IsAlive)
                    foreach (var status in unit.Statuses)
                        ShowStatusWord(views[unit.InstanceId], status.Kind);
        }

        public BattleSnapshot Snapshot => online?.Snapshot ?? match.Snapshot;
        private BattleUnitSnapshot PresentationUnit(string id)=>Snapshot.GetUnit(id)??presentationRoster.Find(id);

        /// <summary>按表现队列当前阵容增删视图。换波和增援可能紧接行动，入场时只初始化新单位，保留在场单位的逐段表现。</summary>
        /// <param name="roster">当前表现时点的单位快照列表，不能提前读取整批命令的最终状态。</param>
        /// <param name="presentNew">是否立即显示新增单位的状态。全量刷新时由后续统一刷新处理。</param>
        /// <returns>void，无返回值，更新场景槽位和单位视图。</returns>
        private void ReconcileRoster(IReadOnlyList<BattleUnitSnapshot> roster, bool presentNew = false)
        {
            var retained=new HashSet<string>(roster.Select(unit=>unit.InstanceId),StringComparer.Ordinal);
            foreach(string id in views.Keys.Where(id=>!retained.Contains(id)).ToArray())
            {
                if (views[id] == activeView) ObserveActiveView(null);
                views[id].Restore();views.Remove(id);turnHud?.RemoveUnit(id);
            }
            foreach(var unit in roster)
            {
                if(views.ContainsKey(unit.InstanceId))continue;
                var world=hud.gameObject.scene.GetRootGameObjects().Single(root=>root.name==global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
                string side=unit.Slot.Side==BattleSide.Ally?"Allies":"Enemies";
                var slot=world.Find(global::AstralOath.Client.Core.NodeLabel.Path(side)).GetChild(unit.Slot.Position-1);
                var actor=slot.GetComponentInChildren<BattlePreviewActor>(true);
                configureUnit?.Invoke(actor,unit,roster);slot.gameObject.SetActive(true);
                var created=createView(unit);
                views.Add(unit.InstanceId,created);
                if(presentNew)created.PresentSnapshot(unit);
                if(skillPresentation!=null)
                    foreach(string id in unit.Form.SkillIds)
                        if(skills.TryGetValue(id,out var row) && !string.IsNullOrEmpty(row.presentationId))skillPresentation.Prepare(actor,row.presentationId);
            }
            foreach(BattleSide side in new[]{BattleSide.Ally,BattleSide.Enemy})
            {
                var world=hud.gameObject.scene.GetRootGameObjects().Single(root=>root.name==global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
                var team=world.Find(global::AstralOath.Client.Core.NodeLabel.Path(side==BattleSide.Ally?"Allies":"Enemies"));
                // A defeated unit retains its slot in the snapshot. Reactivating it here
                // rebuilds the entire Spine player only for Show(false) to discard it.
                // New arrivals activate above. A retained slot belongs to Show / TickDeath.
                for (int i = 0; i < team.childCount; i++)
                    if (!roster.Any(unit => unit.Slot.Side == side && unit.Slot.Position == i + 1))
                        team.GetChild(i).gameObject.SetActive(false);
            }
        }

        private BattleSnapshot PresentedFormation()=>BattlePresentationWire.Snapshot(Snapshot.BattleId,Snapshot.RulesVersion,
            Snapshot.LastCommandSequence,Snapshot.LastEventSequence,Snapshot.TurnNumber,Snapshot.CurrentActorId,
            Snapshot.Outcome,Snapshot.AllySoul,Snapshot.EnemySoul,presentationRoster.ActiveUnits.ToArray(),Snapshot.Frenzy,Snapshot.Mode,Snapshot.Wave);
        public int StartedSkillVoices => voice.StartedVoiceCount;
        public int StartedSkillSounds => voice.StartedEffectCount;
        public int StartedHitSounds => voice.StartedHitCount;
        public bool IsPlayingSkill => presentedSkillId != null && actionElapsed > 0f && actionElapsed < actionDuration;
        public bool IsPlayingAllyDeath => Snapshot.Units.Any(unit => unit.Slot.Side == BattleSide.Ally &&
            views.TryGetValue(unit.InstanceId, out var view) && view.IsDying);
        public bool IsCinematicVisible => cinematicVisible;
        public bool IsPaused { get; private set; }

        // value 为是否暂停本地演出和操作。仅单人关卡与录像可停，实时对战和观战不冻结。返回 void。
        public void SetPaused(bool value)
        {
            if ((online != null && !online.IsReplay && online.Mode!=OnlineBattleMode.Dungeon &&
                online.Mode!=OnlineBattleMode.Tower) || IsPaused == value) return;
            IsPaused = value;
            if (value) CloseInspection();
            lastClickedSkill = -1;
            foreach (var view in views.Values) view.Actor.SetPaused(value || view.DeathStarted);
            voice.SetPaused(value);
            waveTransition?.SetPaused(value);
            dungeonStage?.SetPaused(value);
            actionFeedback.SetPaused(value);
            UpdateSkillAvailability();
            hud.Require<GameButton>("soulBurn").interactable = CanAct && BurnSlot() >= 0;
            binder.SetAutoInteractable(!value && CanSwitchAuto && Snapshot.Outcome == BattleOutcome.InProgress);
            SyncTargetSelection();
            UpdateDungeonHudCover();
        }

        private bool DungeonMenuCovered=>online?.Mode==OnlineBattleMode.Dungeon&&(panelOpen||IsPaused||rankVisible||dungeonResultPresented&&dungeonOverlayBlocked);
        private bool DungeonCombatCovered=>DungeonMenuCovered||dungeonResultPresented||waveTransition?.IsRunning==true||waveTransition?.HoldingClear==true;
        private void UpdateDungeonHudCover()
        {
            dungeonHudCover?.Show(!DungeonCombatCovered,!DungeonMenuCovered,dungeonClearPresented&&!dungeonResultPresented);
            dungeonHudCover?.SetPlayerSkillsVisible(!autoBattle);
            dungeonSpeed?.SetInteractable(CanUseTopControls);
            bool playing = !IsPaused && Snapshot.Outcome == BattleOutcome.InProgress;
            bool showAutoSkills = !DungeonMenuCovered && !dungeonResultPresented && !cinematicVisible &&
                (online?.Mode != OnlineBattleMode.Tower || !entering && playing);
            dungeonAutoSkills?.Refresh(autoBattle, showAutoSkills, playing);
        }

        private BattleUnitSnapshot Actor => PresentationUnit(Snapshot.CurrentActorId);
        private bool IsTurnEntryPlaying => Actor != null && views.TryGetValue(Actor.InstanceId, out var view) && view.Actor.IsTurnEntryPlaying;
        // 起身前段隐藏在白光里，显形时已接近站立。
        private const float RevivalPoseStart = .11f;
        private readonly List<View> reviving = new(4);
        private readonly Queue<BattleFlowEvent> revivalBenefits = new();
        private float revivalElapsed;
        private float revivalLightDuration;
        private float revivalRemaining;
        private bool HasActionPresentation => revivalRemaining > 0f || skippedTurnRemaining > 0f || healthCostRemaining > 0f || actionElapsed < actionDuration || pendingFeedback.Count != 0 ||
            (recoveryStages != null && recoveryStages.Count != 0);
        private const float SkippedTurnSeconds = 1f;
        private float skippedTurnRemaining;
        private const float HealthCostLeadSeconds = .1f;
        private float healthCostRemaining;
        private BattleFlowEvent presentedHealthCost;
        private bool Busy
        {
            get
            {
                if (playback.Count != 0 || HasActionPresentation || waveTransition?.IsRunning==true) return true;
                // CLEAR owns the clock after handoff. Drain the actual floating numbers and
                // combo first, including long holds from multi-hit skills and follow-ups.
                if (Snapshot.Outcome != BattleOutcome.InProgress && turnHud.HasImpactFeedback) return true;
                // A dungeon freezes the combat layer at CLEAR. Keep ticking until all bodies have faded.
                foreach (var view in views.Values)
                    if (view.BlocksNextAction && (waveTransition != null || view.BlocksResult || Snapshot.Outcome == BattleOutcome.InProgress))
                        return true;
                return false;
            }
        }
        private bool onlineCanAct;

        internal bool CanStepReplay(int direction) => !entering && online?.IsReplay==true &&
            revivalRemaining <= 0f && !playback.Any(item => item.Kind == BattleFlowEventKind.UnitRevived) &&
            online.Replay.CanStep(direction,Busy);

        /// <summary>跳转回放步骤，清空之前的命中反馈并以新快照恢复战场。</summary>
        /// <param name="direction">int，负值回退，正值前进。</param>
        /// <returns>void，无返回值。不可跳转时保持原状。</returns>
        internal void StepReplay(int direction)
        {
            if(!CanStepReplay(direction)||!online.StepReplay(direction,Busy))return;
            SetPaused(true);
            waveTransition?.Cancel();
            RestoreDungeonArrival();
            CloseInspection();
            playback.Clear();
            pendingFeedback.Clear();
            foreach(var tail in recoveryStages)tail.Stage.Dispose();
            recoveryStages.Clear();
            skillPresentation.EndAction();
            skillBanner.Hide();
            turnEntryEffects.Clear();
            voice.StopReplaySounds();
            presentationRoster.Reset(Snapshot);ReconcileRoster(presentationRoster.ActiveUnits);dungeonStage?.SetWavePosition((Snapshot.Wave?.Index??1)-1);
            actionElapsed=actionDuration=impactSeconds=skippedTurnRemaining=healthCostRemaining=0;
            presentedHealthCost=null;
            presentedSkillId=null;
            presentedCasterId=null;
            additionalWaves.Clear();
            firstAdditionalImpact = lastDamageImpact = artifactFeedbackAt = 0f;
            actionHasDirectHit = false;
            presentingNextTurn=false;
            pendingExtraTurn=null;
            onlineInputSuspended=false;
            resultPanel?.Dispose();resultPanel=null;
            mockResultPanel?.Dispose();mockResultPanel=null;
            RestoreMockResultHud();
            turnHud.ResetFeedbackCombo();
            actionFeedback.Clear(Snapshot.LastEventSequence);
            onlineHud?.ClearFeedback();
            onlineHud?.FinishSoulBurn();
            opponentSouls?.Restore(Snapshot.EnemySoul);
            soulGauge.ClearFlights();
            foreach(var state in Snapshot.Units)
                views[state.InstanceId].RestoreReplayState(state.IsAlive);
            lastReadyVoice=(Snapshot.TurnNumber,Snapshot.CurrentActorId);
            RefreshPresentation(immediatePortrait:true);
            foreach(var state in Snapshot.Units)
            {
                var view=views[state.InstanceId];
                if(state.IsAlive)view.Actor.ResetReplayPose();
                view.Actor.SetPaused(IsPaused||view.DeathStarted);
            }
            ShowOnlineResult();
        }
        private bool panelOpen;
        internal bool ConnectionEnded => online?.Terminated == true;
        // 权威快照可能先于最后一击到达。菜单和倍速以实际演出交接为界，战斗指令仍以快照为准。
        internal bool CanUseTopControls => !IsPaused && !ConnectionEnded && !rankVisible && !dungeonClearPresented &&
            !dungeonResultPresented && resultPanel == null && mockResultPanel == null &&
            (Snapshot.Outcome == BattleOutcome.InProgress ||
             (online?.Mode is OnlineBattleMode.Dungeon or OnlineBattleMode.Tower) && Busy);

        // visible 表示聊天、帮助或退出菜单占用手动输入。动画、托管与收包仍然继续。
        internal void ShowPanel(bool visible)
        {
            panelOpen = visible;
            if (visible) CloseInspection();
            UpdateDungeonHudCover();
            UpdateSkillAvailability();
            hud.Require<GameButton>("soulBurn").interactable = CanAct && BurnSlot() >= 0;
            SyncTargetSelection();
        }

        private bool CanAct => !panelOpen && !entering && !autoBattle && !IsPaused && !Busy && !onlineInputSuspended &&
            Snapshot.Outcome == BattleOutcome.InProgress &&
            (online == null || online.CanSubmit) &&
            Actor?.Slot.Side == BattleSide.Ally && !ai.IsForcedAction(Snapshot);

        public void Tick(float delta)
        {
            try { TickBattle(delta); }
            finally
            {
                UpdateDungeonHudCover();
                if (!IsPaused) dungeonAutoSkills?.Tick(delta);
                frenzyPanel?.Update(!entering && !cinematicVisible ? Snapshot : null);
                foreach (var view in views.Values)
                {
                    view.LateTick(camera);
                    if (!IsPaused && !entering) view.TickEffectWords(delta);
                }
                if(bossHud!=null)
                {
                    var boss=presentationRoster.ActiveUnits.FirstOrDefault(unit=>unit.Slot.Side==BattleSide.Enemy && unit.MonsterRank==MonsterRank.Boss);
                    views.TryGetValue(boss?.InstanceId??"",out var bossView);
                    bossView?.CopyPresentedStatuses(bossStatuses);
                    // Camera moves and hit effects still show the boss and its damage trail.
                    // Only an actual cut-in replaces the battlefield during a skill.
                    bossHud.Show(boss,sprites,bossView?.PresentedHealth??0,bossView?.PresentedMaximumHealth??1,bossStatuses,
                        !entering && skillPresentation.CutinRemainingSeconds<=0f && !DungeonCombatCovered,bossView?.PresentedLossEnd??0f,!Busy);
                }
                if (!IsPaused)
                {
                    activePortrait.Tick(delta);
                    actionFeedback.Tick(dungeonSpeed?.ActionDelta(delta)??delta);
                    onlineHud?.Tick(delta);
                    opponentSouls?.Tick(delta);
                }
                if(!IsPaused||online?.IsReplay==true)
                {
                    resultPanel?.Tick(delta);
                    mockResultPanel?.Tick(delta);
                }
                UpdateTurnFocus(IsPaused ? 0f : delta);
                RefreshOnlineHud();
                inspection?.Tick();
            }
        }

        private void UpdateTurnFocus(float delta)
        {
            var actor = !entering && !cinematicVisible && !Busy && !onlineInputSuspended &&
                Snapshot.Outcome == BattleOutcome.InProgress ? Actor : null;
            turnFocus.Tick(actor != null && actor.IsAlive && views.TryGetValue(actor.InstanceId,out var view) ? view.Actor : null, delta);
        }

        // delta（float）为当前帧秒数。推进播放和自动行动，拒绝后等待玩家操作或新战局快照。无返回值。
        private void TickBattle(float delta)
        {
            if(IsPaused)return;
            if(entering)
            {
                dungeonStage?.Tick(Mathf.Max(0,delta));
                if(waveTransition?.IsRunning==true)waveTransition.Tick(delta);
                TickEntrySkills();
                return;
            }
            dungeonStage?.Tick(Mathf.Max(0,delta));
            float actionDelta=dungeonSpeed?.ActionDelta(delta)??delta;
            if (online != null)
            {
                if (rejectionRemaining > 0f && (rejectionRemaining -= delta) <= 0f && banner.text == rejectedActionMessage)
                    ShowPrompt();
                ReadOnlineEvents();
                if(!rankRequested && online.Mode==OnlineBattleMode.Dungeon && Snapshot.Outcome==BattleOutcome.AllyVictory)
                {
                    rankRequested=true;
                    RankBeforeClear?.Invoke(false);
                }
                // Actor ambient Update ends b_idle_ready independently of network replies.
                // Refresh input on that transition even if this window's clock was already running.
                bool allowed = CanAct;
                if (onlineCanAct != allowed)
                {
                    onlineCanAct = allowed;
                    UpdateSkillAvailability();
                    hud.Require<GameButton>("soulBurn").interactable = allowed && BurnSlot() >= 0;
                    if (!useSoulBurn) binder.SetSimulationSelection(allowed ? selected : -1);
                    if (allowed) ShowPrompt();
                    else SyncTargetSelection();
                }
            }
            bool wasBusy = Busy;
            turnEntryEffects.Tick(Mathf.Max(0f, actionDelta));
            voice.Tick();
            soulGauge.Tick(delta);
            if(waveTransition?.IsRunning==true)
            {
                // 换波期间不消费战斗队列，但末击的跳字与技能条仍需按原有时长淡出。
                if (!dungeonClearPresented)
                {
                    turnHud.TickFeedback(actionDelta);
                    skillBanner.Tick(actionDelta, false);
                }
                // Travelling starts as soon as the bodies fade. Keep the old
                // roster's smoke on its action clock without advancing combat.
                float remaining=waveTransition.VictoryTimeLeft;
                foreach(var view in views.Values)view.TickDeath(Mathf.Max(0f,actionDelta),delta,remaining);
                if(!dungeonOverlayBlocked && dungeonClearPresented && TryGetWorldPress(out _))waveTransition.RequestResult();
                waveTransition.Tick(delta);
                return;
            }
            if(waveTransition?.HoldingClear==true)
            {
                foreach(var view in views.Values)view.TickDeath(Mathf.Max(0f,actionDelta));
                waveTransition.Tick(delta);
                ShowOnlineResult();
                return;
            }
            AdvancePresentation(Mathf.Max(0f, actionDelta));
            if (Busy) return;
            // Soul burn belongs to the whole presented action chain, including
            // queued counters/passives and feedback tails, without extending Busy.
            onlineHud?.FinishSoulBurn();
            ShowOnlineResult();
            if (wasBusy)
            {
                Refresh();
                return;
            }
            if (Snapshot.Outcome != BattleOutcome.InProgress) return;
            if (autoBattle || Actor.Slot.Side == BattleSide.Enemy || ai.IsForcedAction(Snapshot))
            {
                if (online != null && (!CanUseAuto || !online.CanSubmit || onlineInputSuspended || binder.ExitPending)) return;
                if (rejectedAutoSequence == Snapshot.LastCommandSequence) return;
                var choice = dungeonAutoSkills!=null?dungeonAutoSkills.Choose(ai,Snapshot):ai.ChooseAction(Snapshot);
                if (choice != null && !Submit(choice.SkillId, choice.TargetId, choice.UseSoulBurn) && online == null)
                {
                    StopRejectedAuto();
                    Refresh();
                }
                return;
            }
            if (CanAct && TrySkill(selected, out var skill) && TryGetWorldPress(out var press))
            {
                Ray ray = camera.ScreenPointToRay(press);
                var target = views.Where(pair => IsTargetCandidate(skill.id, pair.Key) &&
                    pair.Value.Contains(ray, allowInactive: skill.target == "one_ally_including_dead"))
                    .OrderBy(pair => ((Vector2)camera.WorldToScreenPoint(pair.Value.Center) - press).sqrMagnitude)
                    .Select(pair => pair.Key).FirstOrDefault();
                if (target != null) ChooseTarget(target);
            }
        }

        private bool TryGetWorldPress(out Vector2 position)
        {
            position = default;
            if (inspection?.IsOpen == true) return false;
            var input = EventSystem.current;
            if (Input.touchCount > 0)
            {
                if (Input.touchCount != 1) return false;
                Touch touch = Input.GetTouch(0);
                position = touch.position;
                return touch.phase == TouchPhase.Began && (input == null || !input.IsPointerOverGameObject(touch.fingerId));
            }

            position = Input.mousePosition;
            return Input.GetMouseButtonDown(0) && (input == null || !input.IsPointerOverGameObject());
        }

        private void AdvancePresentation(float remaining)
        {
            while (true)
            {
                ShowDueFeedback();
                PresentReadyEvents();
                ShowDueFeedback();
                if(waveTransition?.IsRunning==true)return;
                if (revivalRemaining > 0f)
                {
                    float stepSeconds = Mathf.Min(remaining, revivalRemaining);
                    remaining -= stepSeconds;
                    revivalRemaining -= stepSeconds;
                    revivalElapsed += stepSeconds;
                    actionFeedback.TickRevival(stepSeconds);
                    float progress = revivalLightDuration > 0f ? Mathf.Clamp01(revivalElapsed / revivalLightDuration) : 1f;
                    float poseDelta = Mathf.Clamp(revivalElapsed - revivalLightDuration * RevivalPoseStart, 0f, stepSeconds);
                    foreach (var revived in reviving)
                    {
                        if (revived.Actor) revived.Actor.TickRevivalPose(poseDelta);
                        revived.SetRevivalProgress(progress);
                    }
                    foreach (var view in views.Values) view.TickVisual(stepSeconds);
                    turnHud.Tick(stepSeconds);
                    skillBanner.Tick(stepSeconds, false);
                    if (revivalRemaining > 0f) return;
                    EndRevival();
                    continue;
                }
                if (skippedTurnRemaining > 0f || healthCostRemaining > 0f)
                {
                    ref float pause = ref (healthCostRemaining > 0f ? ref healthCostRemaining : ref skippedTurnRemaining);
                    float hold = Mathf.Min(remaining, pause);
                    pause -= hold;
                    remaining -= hold;
                    foreach (var view in views.Values) view.TickVisual(hold);
                    turnHud.Tick(hold);
                    if (pause > 0f) return;
                    continue;
                }
                if (remaining <= 0f) return;

                // Advance the STG pose to each cue before sampling that cue's world anchor.
                float nextTime = actionElapsed < actionDuration ? actionDuration : float.PositiveInfinity;
                if (playback.Count != 0 && actionElapsed < impactSeconds)
                    nextTime = Mathf.Min(nextTime, impactSeconds);
                if (pendingFeedback.Count != 0)
                    nextTime = Mathf.Min(nextTime, pendingFeedback[0].At);
                float untilNext = nextTime - actionElapsed;
                // A source-time boundary cannot subdivide wall time while Cut-in freezes the source clock.
                float cutinRemaining = skillPresentation.CutinRemainingSeconds;
                bool idle = float.IsPositiveInfinity(nextTime);
                float step = Mathf.Min(remaining, cutinRemaining > 0f ? cutinRemaining :
                    untilNext / BattleSkillPresentation.StageRate);

                float before = skillPresentation.StageTime;
                if (idle) skillPresentation.Tick(step);
                else skillPresentation.TickPlayback(step);
                float advanced = Mathf.Max(0f, skillPresentation.StageTime - before);
                TickRecoveries(advanced);
                // A step can straddle a cut-in. Count only unpaused playback seconds for
                // the HUD and damage trail. The recovery pose still uses source time.
                float visualDelta = idle ? step : advanced / BattleSkillPresentation.StageRate;
                skillBanner.Tick(visualDelta, skillPresentation.CutinRemainingSeconds > 0f);
                foreach (var view in views.Values) view.TickAction(visualDelta, skillPresentation);
                turnHud.Tick(visualDelta);
                if (float.IsPositiveInfinity(nextTime)) return;
                // 两个时钟起点不同。剩余一个浮点单位时，舞台时钟可能已到达可表示的终点，
                // 用相减后的增量判断则会反复切出零进度帧。立绘冻结期间仍只计算实际播放时间。
                bool reached = advanced >= untilNext ||
                    (cutinRemaining <= 0f && skillPresentation.CutinRemainingSeconds <= 0f &&
                     remaining >= untilNext / BattleSkillPresentation.StageRate &&
                     Mathf.Approximately(skillPresentation.StageTime, before + untilNext));
                actionElapsed = reached ? nextTime : actionElapsed + advanced;
                remaining -= step;
            }
        }

        // 无参数。返回 void，自然结束或中途销毁时一并还原角色、阴影、血条及表现时钟。
        private void EndRevival()
        {
            foreach (var revived in reviving)
            {
                revived.SetRevivalProgress(1f);
                if (revived.Actor) revived.Actor.EndRevivalPose();
            }
            reviving.Clear();
            revivalElapsed = revivalLightDuration = 0f;
            revivalRemaining = 0f;
            actionFeedback.EndRevival();
            while (revivalBenefits.Count != 0) Present(revivalBenefits.Dequeue());
        }

        private void TickRecoveries(float delta)
        {
            if (recoveryStages == null) return;
            for (int index = recoveryStages.Count - 1; index >= 0; index--)
            {
                var tail = recoveryStages[index];
                tail.Stage.Tick(delta);
                if (tail.Stage.StageTime < tail.Duration) continue;
                tail.Stage.Dispose();
                recoveryStages.RemoveAt(index);
            }
        }

        // 无参数，返回 void。等最终一招的主击和追加伤害都落地后启动金环，无攻击的技能保留收尾提示。
        private void PresentExtraTurnAtHandoff()
        {
            float at = actionHasDirectHit || additionalWaves.Count != 0 ? lastDamageImpact : actionDuration;
            if (actionElapsed < at) return;
            foreach (var next in playback)
            {
                if (next.Kind is BattleFlowEventKind.BattleEnded or BattleFlowEventKind.WaveStarted or BattleFlowEventKind.Action)
                {
                    pendingExtraTurn = null;
                    return;
                }
                if (next.Kind != BattleFlowEventKind.TurnStarted) continue;
                // 同一帧可刚排入末击、战败与伤害提示。先让它们生效，避免给已经倒下的角色播放金环。
                ShowDueFeedback();
                var grant = pendingExtraTurn;
                if (grant.TargetId == next.SourceId && views.TryGetValue(next.SourceId, out var recipient) &&
                    !recipient.DeathStarted)
                {
                    // 只在演出尚未结束时等待黑幕或隐藏姿态。动作结束仍不可见时放行，并保留中文兜底。
                    bool visible = skillPresentation.CutinRemainingSeconds <= 0f &&
                        !skillPresentation.HidesDefeatPose(recipient.Actor) &&
                        BattlePreviewActor.IsBodyVisible(recipient.Actor.PresentationRenderer);
                    if (!visible && HasActionPresentation) return;
                    SetPlayerControlsVisible(false);
                    if (visible) actionFeedback.PresentExtraTurn(grant, recipient.Actor);
                    if (!actionFeedback.PlayingExtraTurn)
                        recipient.ShowEffectWord(EffectWordLabel("battle.feedback.extra_turn"));
                }
                pendingExtraTurn = null;
                return;
            }
        }

        // item 为 BattleFlowEvent，返回 bool，区分权威回合末神器与本次技能自身效果。
        private static bool IsTurnEndArtifact(BattleFlowEvent item) =>
            item.Kind == BattleFlowEventKind.ArtifactTriggered && item.PresentationId == BattleFlowEvent.TurnEndArtifactPresentation;

        // 无参数，返回 int，表示同一结算批次到最后一个复活目标的事件数。任一目标仍在退场时整批等待。
        private int ReadyRevivalSpan()
        {
            int turn = playback.Peek().TurnNumber;
            int index = 0, span = 0;
            foreach (var next in playback)
            {
                if (next.TurnNumber != turn) break;
                index++;
                if (next.Kind == BattleFlowEventKind.UnitRevived)
                {
                    if (views[next.TargetId].BlocksNextAction) return 0;
                    span = index;
                }
                // 复活可附带保护、状态清除和套装拉条。不得跨越下一次行动、伤害或回合交接。
                else if (next.Kind is not (BattleFlowEventKind.StatusApplied or BattleFlowEventKind.StatusRemoved or
                    BattleFlowEventKind.ReadinessChanged or BattleFlowEventKind.ResourceChanged or
                    BattleFlowEventKind.CooldownChanged or BattleFlowEventKind.StatusDurationChanged or
                    BattleFlowEventKind.EffectRejected or BattleFlowEventKind.ArtifactStateChanged)) break;
            }
            return span;
        }

        // revival 和 next 均为 BattleFlowEvent，分别是复活与紧随其后的候选事件。返回 bool，识别旧记录的清理段。
        private static bool IsPreviousLifeRemoval(BattleFlowEvent revival, BattleFlowEvent next) =>
            next.Kind == BattleFlowEventKind.StatusRemoved && next.TurnNumber == revival.TurnNumber &&
            next.SourceId == revival.SourceId && next.TargetId == revival.TargetId;

        // 无参数，返回 void。分段消费权威事件，回合交接等待当前动作、金环与恢复轨道。
        private void PresentReadyEvents()
        {
            while (revivalRemaining <= 0f && skippedTurnRemaining <= 0f && healthCostRemaining <= 0f && playback.Count != 0)
            {
                var item = playback.Peek();
                if (waveTransition?.IsRunning == true || actionFeedback.PlayingExtraTurn) return;
                // 金环可与归位并行。即使没有额外回合，下一人的回合初神器也必须等待前一招收尾。
                if (item.Kind is BattleFlowEventKind.TurnEnded or BattleFlowEventKind.TurnStarted || IsTurnEndArtifact(item))
                {
                    if (pendingExtraTurn != null) PresentExtraTurnAtHandoff();
                    if (HasActionPresentation || actionFeedback.PlayingExtraTurn) return;
                }
                if (item.Kind == BattleFlowEventKind.UnitRevived)
                {
                    if (HasActionPresentation || actionElapsed < impactSeconds) return;
                    int span = ReadyRevivalSpan();
                    if (span == 0) return;
                    for (int i = 0; i < span; i++)
                    {
                        var next = playback.Dequeue();
                        if (next.Kind != BattleFlowEventKind.UnitRevived)
                        {
                            // 同批下一位阵亡者的旧状态已在倒下时清空，不属于起身后的增益或驱散。
                            if (next.Kind != BattleFlowEventKind.StatusRemoved || !views[next.TargetId].DeathStarted)
                                revivalBenefits.Enqueue(next);
                            continue;
                        }
                        Present(next);
                        // 旧记录紧跟复活写出同一来源、同一目标的清理事件。仅消费连续清理，遇到新状态立即停止。
                        while (playback.Count > 0 && IsPreviousLifeRemoval(next, playback.Peek()))
                        {
                            playback.Dequeue();
                            i++;
                        }
                    }
                    continue;
                }
                if(item.Kind==BattleFlowEventKind.WaveStarted && (HasActionPresentation || views.Values.Any(view=>view.BlocksNextAction)))return;
                if(item.Kind==BattleFlowEventKind.UnitAdded && item.AddedUnit!=null && views.Any(pair=>
                    presentationRoster.Find(pair.Key)?.Slot.Equals(item.AddedUnit.Slot)==true && pair.Value.BlocksNextAction))return;
                if (item.Kind == BattleFlowEventKind.Action)
                {
                    bool handoff = item.Origin == BattleActionOrigin.DualAttack &&
                        actionElapsed >= (hitTimes.Length == 0 ? impactSeconds : hitTimes[hitTimes.Length - 1]) &&
                        pendingFeedback.Count == 0;
                    if (HasActionPresentation && !handoff) return;
                    if (BeginHealthCost(item)) return;
                    if (handoff && actionElapsed < actionDuration)
                    {
                        var previous = skillPresentation;
                        skillPresentation = previous.CreateSuccessor();
                        recoveryStages.Add((previous, actionDuration));
                    }
                }
                else if ((IsPeriodicDamage(item) || item.Kind == BattleFlowEventKind.TurnSkipped)
                    ? HasActionPresentation : actionElapsed < impactSeconds) return;
                playback.Dequeue();
                if (item == presentedHealthCost) presentedHealthCost = null;
                else Present(item);
            }
        }

        private bool BeginHealthCost(BattleFlowEvent action)
        {
            if (presentedHealthCost != null || action.Origin != BattleActionOrigin.Primary) return false;
            // The server sends the absolute HP snapshot after Action and its bookkeeping.
            // Give the cost its own visible beat before the stage takes over the camera.
            foreach (var item in playback)
            {
                if (item == action || item.Kind is BattleFlowEventKind.CooldownChanged or
                    BattleFlowEventKind.SoulChanged or BattleFlowEventKind.ResourceChanged) continue;
                if (item.Kind != BattleFlowEventKind.HealthSpent || item.Amount <= 0 ||
                    item.SourceId != action.SourceId || item.TargetId != action.SourceId) return false;

                presentedHealthCost = item;
                healthCostRemaining = HealthCostLeadSeconds;
                Present(item);
                displayedActor = PresentationUnit(action.SourceId);
                ShowActorPortrait(displayedActor);
                var view = views[action.SourceId];
                turnHud.ShowStandaloneLoss(item, view.FeedbackAnchor, view.Actor.Bounds.center, camera);
                return true;
            }
            return false;
        }

        public void ChooseSkill(int index)
        {
            if (!CanAct || !TrySkill(index, out var skill) || (useSoulBurn && index != selected) ||
                !CanPreviewSkill(skill)) return;
            double now = Time.unscaledTimeAsDouble;
            bool quickCast = lastClickedSkill == index && now - lastSkillClickTime <= SkillQuickCastSeconds;
            lastClickedSkill = index;
            lastSkillClickTime = now;
            if (quickCast)
            {
                var choice = ai.ChooseTarget(Snapshot, skill.id, useSoulBurn);
                if (choice != null && Submit(choice.SkillId, choice.TargetId, choice.UseSoulBurn)) return;
            }
            if (!useSoulBurn)
            {
                selected = index;
                binder.SetSimulationSelection(index);
                ShowPrompt();
            }
        }

        private bool CanUseAuto => online == null || online.Mode == OnlineBattleMode.Dungeon || online.Mode == OnlineBattleMode.Tower;

        private bool CanSwitchAuto => CanUseAuto && (!useSoulBurn || online != null);

        // 切换自动意图。无参数，返回 void。原本只选中、还未提交的烧魂随手动操作取消。
        public void ToggleAuto()
        {
            if (!CanSwitchAuto || !CanUseTopControls) return;
            if (useSoulBurn && !onlineInputSuspended)
            {
                useSoulBurn = false;
                binder.CancelSimulationBurn();
            }
            rejectedAutoSequence = null;
            autoBattle = !autoBattle;
            lastClickedSkill = -1;
            binder.SetAutoEnabled(autoBattle);
            UpdateDungeonHudCover();
            if (Busy) return;
            if (online?.Mode == OnlineBattleMode.Tower) SetPlayerControlsVisible(CanAct);
            binder.SetSimulationSelection(CanAct ? selected : -1);
            UpdateSkillAvailability();
            hud.Require<GameButton>("soulBurn").interactable = CanAct && BurnSlot() >= 0;
            ShowPrompt();
        }

        public void ToggleBurn()
        {
            if (!CanAct) return;
            lastClickedSkill = -1;
            if (useSoulBurn)
            {
                useSoulBurn = false;
                binder.CancelSimulationBurn();
            }
            else
            {
                int index = BurnSlot();
                if (index < 0) return;
                selected = index;
                useSoulBurn = true;
                binder.ArmSimulationBurn(index);
                voice.PlayBurnReady();
            }
            binder.SetAutoInteractable(CanSwitchAuto);
            UpdateSkillAvailability();
            ShowPrompt();
        }

        private void UpdateSkillAvailability()
        {
            int index = 0;
            foreach (var button in SkillButtons())
            {
                bool hasSkill = TrySkill(index, out var skill);
                bool passive = hasSkill && skill.target == "passive";
                bool available = hasSkill && !passive && (!useSoulBurn || index == selected) && CanPreviewSkill(skill);
                button.interactable = CanAct && available;
                ((Image)button.targetGraphic).color = !(available || passive)
                    ? new Color(.35f, .35f, .35f, 1f) : Color.white;
                index++;
            }
        }

        private void SyncTargetSelection()
        {
            BattleCatalogData.SkillRow skill = null;
            if (CanAct && TrySkill(selected, out var choice) && CanPreviewSkill(choice))
                skill = choice;
            var snapshot = Snapshot;
            foreach (var unit in presentationRoster.ActiveUnits)
            {
                bool eligible = skill != null && IsTargetCandidate(skill.id, unit.InstanceId);
                Sprite art = eligible ? targetBadgeArt : null;
                int rank = eligible ? turnHud.GetTargetRank(unit.InstanceId) : 0;
                if (rank > BattleSlot.PositionsPerSide) rank = 0;
                bool dimmed = skill != null && unit.IsAlive && !eligible && unit.InstanceId != snapshot.CurrentActorId;
                if(views.TryGetValue(unit.InstanceId,out var targetView))targetView.UpdateTargetSelection(art, rank, dimmed);
                turnHud.ShowTargetNumber(unit.InstanceId, railTargetBadgeArt, rank);
            }
        }

        public bool ChooseTarget(string id)
        {
            if (inspection?.IsOpen == true || !CanAct || !TrySkill(selected, out var skill)) return false;
            if (!CanPreviewSkill(skill) || !IsTargetCandidate(skill.id, id)) return false;
            return Submit(skill.id, id, useSoulBurn);
        }

        private bool CanPreviewSkill(BattleCatalogData.SkillRow skill) =>
            skill.target != "passive" && BattleSkillResolver.IsSkillVisibleInForm(Actor, skill.id) &&
            (skill.target != "one_other_ally" || Snapshot.Units.Any(unit =>
                ai.IsTargetForSkill(Snapshot, skill.id, unit.InstanceId, useSoulBurn))) && (online != null
                ? (skill.slot <= 1 || Actor.GetStatus(BattleStatusKind.Silence) == null) &&
                  Actor.GetCooldown(skill.id) == 0 && HasOnlineResource(skill)
                : IsSkillAvailable(skill, useSoulBurn));

        private bool HasOnlineResource(BattleCatalogData.SkillRow skill)
        {
            int amount = Actor.Resource?.Amount ?? 0;
            return amount >= skill.resourceCost ||
                maximumCostDiscount.TryGetValue(skill.id, out int discount) && amount >= skill.resourceCost - discount;
        }

        private bool IsTargetCandidate(string skill, string target) => online != null
            ? ai.IsTargetForSkill(Snapshot, skill, target, useSoulBurn)
            : ai.CanSelectTarget(Snapshot, skill, target, useSoulBurn);

        private bool Submit(string skill, string target, bool burn)
        {
            using var sample = SubmitMarker.Auto();
            if (online != null)
            {
                if (!online.Submit(skill, target, burn)) return false;
                rejectionRemaining = 0f;
                SuspendOnlineInput();
                return true;
            }
            var snapshot = Snapshot;
            ulong sequence = snapshot.LastCommandSequence + 1;
            var result = match.Submit(new BattleSkillCommand(snapshot.BattleId, snapshot.RulesVersion, sequence,
                $"local-{sequence}", snapshot.CurrentActorId, skill, target, burn));
            if (result.Status != BattleCommandStatus.Accepted)
            {
                banner.text = "当前无法使用该技能";
                return false;
            }
            if (burn && snapshot.GetUnit(snapshot.CurrentActorId).Slot.Side == BattleSide.Ally)
            {
                // The resolver emits the confirmed cost before the ordinary soul gain.
                var cost = result.Events.FirstOrDefault(item => item.Kind == BattleFlowEventKind.SoulChanged &&
                    item.Side == BattleSide.Ally && item.SourceId == snapshot.CurrentActorId);
                if (cost != null && cost.Amount < snapshot.AllySoul)
                    soulGauge.Show(cost.Amount, animateConsumption: true);
            }
            lastClickedSkill = -1;
            useSoulBurn = false;
            forcedActorId = ai.IsForcedAction(snapshot) ? snapshot.CurrentActorId : null;
            binder.SetAutoInteractable(result.Snapshot.Outcome == BattleOutcome.InProgress);
            turnHud.ResetFeedbackCombo();
            binder.SetSimulationSelection(-1);
            foreach (var button in SkillButtons()) button.interactable = false;
            hud.Require<GameButton>("soulBurn").interactable = false;
            foreach (var item in result.Events) playback.Enqueue(item);
            SyncTargetSelection();
            return true;
        }

        // 同一快照重复选择只会得到相同拒绝。无参数，无返回值，允许手动改选或显式重启自动。
        private void StopRejectedAuto()
        {
            rejectedAutoSequence = Snapshot.LastCommandSequence;
            autoBattle = false;
            binder.SetAutoEnabled(false);
            UpdateDungeonHudCover();
        }

        // 无参数，无返回值。接收权威快照与回执，区分等待演出和技能被拒绝。
        private void ReadOnlineEvents()
        {
            // An event batch and its final snapshot must stay paired until all of its visual
            // events have played. Fetch from the current cursor once presentation has settled.
            var previous = Snapshot;
            bool couldAct = CanAct;
            var update = online.Tick(!Busy && !binder.ExitPending, !IsTurnEntryPlaying);
            if (update == null)
            {
                if (!online.Healthy)
                {
                    SuspendOnlineInput();
                    banner.text = online.ClockUnavailable ? onlineCopy.clockUnavailable :
                        online.Terminated ? onlineCopy.connectionEnded : onlineCopy.reconnecting;
                    if (online.Terminated && resultPanel == null)
                    {
                        binder.CloseBattlePanels();
                        binder.ShowOnlineReturn();
                    }
                }
                return;
            }
            presentationRoster.Observe(update.Snapshot);
            bool rejected = update.Status.HasValue && update.Status != BattleCommandStatus.Accepted &&
                update.Status != BattleCommandStatus.Duplicate;
            if (rejected)
            {
                if (autoBattle && !update.PresentationPending &&
                    previous.LastCommandSequence == update.Snapshot.LastCommandSequence &&
                    previous.LastEventSequence == update.Snapshot.LastEventSequence)
                    StopRejectedAuto();
                rejectedActionMessage = update.PresentationPending ? onlineCopy.presentationPending :
                    update.Status == BattleCommandStatus.SkillOnCooldown ? onlineCopy.skillOnCooldown : onlineCopy.invalidCommand;
                rejectionRemaining = 2f;
                banner.text = rejectedActionMessage;
            }
            if (!update.Reset && update.Events.Length == 0)
            {
                if (rejected)
                {
                    onlineInputSuspended = false;
                    lastClickedSkill = -1;
                    useSoulBurn = false;
                    Refresh();
                    return;
                }
                if (onlineInputSuspended || couldAct != CanAct)
                {
                    onlineInputSuspended = false;
                    SetPlayerControlsVisible(CanAct);
                    UpdateSkillAvailability();
                    hud.Require<GameButton>("soulBurn").interactable = CanAct && BurnSlot() >= 0;
                    ShowPrompt();
                }
                return;
            }
            onlineInputSuspended = false;
            lastClickedSkill = -1;
            useSoulBurn = false;
            forcedActorId = ai.IsForcedAction(previous) ? previous.CurrentActorId : null;
            turnHud.ResetFeedbackCombo();
            binder.SetSimulationSelection(-1);
            if (update.Reset)
            {
                waveTransition?.Cancel();RestoreDungeonArrival();presentationRoster.Reset(Snapshot);ReconcileRoster(presentationRoster.ActiveUnits);dungeonStage?.SetWavePosition((Snapshot.Wave?.Index??1)-1);
                pendingExtraTurn = null;
                actionFeedback.Clear(Snapshot.LastEventSequence);
                onlineHud?.ClearFeedback();
                opponentSouls?.Restore(Snapshot.EnemySoul);
                soulGauge.ClearFlights();
                foreach (var view in views.Values) view.ClearTransientFeedback();
                Refresh();
                return;
            }
            var action = update.Events.FirstOrDefault(item => item.Kind == BattleFlowEventKind.Action &&
                item.Origin == BattleActionOrigin.Primary && item.UseSoulBurn);
            if (action != null && previous.GetUnit(action.SourceId)?.Slot.Side is BattleSide side)
            {
                var cost = update.Events.FirstOrDefault(item => item.Kind == BattleFlowEventKind.SoulChanged &&
                    item.Side == side && item.SourceId == action.SourceId);
                if (cost != null && cost.Amount < previous.GetSoul(side))
                {
                    if (side == BattleSide.Ally) soulGauge.Show(cost.Amount, animateConsumption: true);
                    else opponentSouls?.Show(cost.Amount, animateGain: false);
                }
            }
            foreach (var item in update.Events) playback.Enqueue(item);
            SyncTargetSelection();
            UpdateSkillAvailability();
            hud.Require<GameButton>("soulBurn").interactable = false;
        }

        private void SuspendOnlineInput()
        {
            if (onlineInputSuspended) return;
            onlineInputSuspended = true;
            SetPlayerControlsVisible(false);
            SyncTargetSelection();
            UpdateSkillAvailability();
            hud.Require<GameButton>("soulBurn").interactable = false;
        }

        /// <summary>按战斗事件顺序安排显示，效果文字和对应的状态或数值在同一触发点更新。</summary>
        /// <param name="item">BattleFlowEvent，当前要表现的权威事件及其来源、目标和结算数据。</param>
        /// <returns>void，无返回值。只更新战斗表现或排入命中时间队列。</returns>
        private void Present(BattleFlowEvent item)
        {
            switch (item.Kind)
            {
                case BattleFlowEventKind.WaveStarted:
                    pendingExtraTurn = null;
                    hud.Require<GameText>("wave").text=item.Wave.Index+"/"+item.Wave.Count;
                    // 换波演出交接时创建新阵容。无参数，返回 void，仅更新表现。
                    void EnterWave()
                    {
                        presentationRoster.StartWave(item);
                        ReconcileRoster(presentationRoster.ActiveUnits,presentNew:true);
                        dungeonStage?.SetWavePosition(item.Wave.Index-1);
                        hud.Require<GameText>("wave").text=item.Wave.Index+"/"+item.Wave.Count;
                        turnHud.Refresh(PresentedFormation());
                    }
                    CloseInspection();SetPlayerControlsVisible(false);
                    waveHud?.SetRoute(item.Wave.Index,item.Wave.Count,item.Wave.IsBoss);
                    if(waveTransition!=null)waveTransition.Begin(presentationRoster.ActiveUnits.Where(unit=>unit.Slot.Side==BattleSide.Ally && unit.IsAlive)
                        .Select(unit=>views[unit.InstanceId].Actor),item.Wave.IsBoss,EnterWave);
                    else EnterWave();
                    break;
                case BattleFlowEventKind.UnitAdded:
                    presentationRoster.AddUnit(item);
                    ReconcileRoster(presentationRoster.ActiveUnits,presentNew:true);
                    turnHud.Refresh(PresentedFormation());
                    break;
                case BattleFlowEventKind.Action:
                    CloseInspection();
                    presentingNextTurn = false;
                    if (item.Origin == BattleActionOrigin.Primary)
                    {
                        turnHud.BeginActor(item.SourceId);
                        // An accepted batch may already end on another turn or wave. Move the
                        // panel only when this turn actually starts playing, not on the preceding
                        // skill's tail or when a counter, dual attack or passive joins it.
                        displayedActor = presentationRoster.ActiveUnits.First(unit => unit.InstanceId == item.SourceId);
                        ShowActorPortrait(displayedActor);
                    }
                    if (item.Origin == BattleActionOrigin.Primary || item.Origin == BattleActionOrigin.Counter)
                        turnHud.BeginFeedbackAction();
                    if (item.Origin == BattleActionOrigin.Counter)
                        turnHud.ResetFeedbackCombo();
                    bool allyPrimary = item.Origin == BattleActionOrigin.Primary &&
                        PresentationUnit(item.SourceId).Slot.Side == BattleSide.Ally && item.SourceId != forcedActorId;
                    SetPlayerControlsVisible(allyPrimary && online == null);
                    var primary = item.TargetId != null && views.TryGetValue(item.TargetId, out var target)
                        ? target.Actor : null;
                    // 下一人的回合初治疗不能成为当前支援技能的目标。回合末神器也独立于该招。
                    var actionEvents = playback.TakeWhile(next => next.Kind is not (BattleFlowEventKind.Action or
                        BattleFlowEventKind.TurnEnded or BattleFlowEventKind.TurnStarted or BattleFlowEventKind.WaveStarted) &&
                        !IsTurnEndArtifact(next)).ToArray();
                    var sourceSide = PresentationUnit(item.SourceId).Slot.Side;
                    bool offensive = skills.TryGetValue(item.SkillId, out var actionSkill)
                        ? actionSkill.target is "one_enemy" or "two_enemies" or "all_enemies" or "passive"
                        : item.SkillId == BattlePreviewFactory.SlimeSkillId;
                    var targetEvents = actionEvents.Where(next =>
                        (offensive ? next.Kind == BattleFlowEventKind.Damage && !IsPeriodicDamage(next)
                            : next.Kind is BattleFlowEventKind.Healing or BattleFlowEventKind.UnitRevived or BattleFlowEventKind.HealthBalanced) &&
                        (PresentationUnit(next.TargetId).Slot.Side != sourceSide) == offensive).ToArray();
                    // Sharing and splash also emit Damage from this attacker, but have no hit roll.
                    // Select direct hits before deduplication: an area target can share a previous
                    // hit and then be struck itself. Keep indirect-only skills and playback intact.
                    if (offensive && targetEvents.Any(next => next.HitKind == BattleHitKind.None) &&
                        targetEvents.Any(next => next.HitKind != BattleHitKind.None))
                        targetEvents = targetEvents.Where(next => next.HitKind != BattleHitKind.None).ToArray();
                    bool supportPassive = actionSkill?.target == "passive" && primary &&
                        PresentationUnit(item.TargetId).Slot.Side == sourceSide;
                    // 非攻击的全体弱化可能被抵抗、免疫或未触发，成功事件无法反推出原始作用范围。
                    bool areaDebuff = actionSkill?.target == "all_enemies" && !actionSkill.attackRateBp.HasValue;
                    if (!areaDebuff && (targetEvents.Length == 0 || supportPassive) && actionSkill != null &&
                        (supportPassive || actionSkill.target is "all_allies" or "all_enemies" or "self"))
                    {
                        bool allies = supportPassive || actionSkill.target is "all_allies" or "self";
                        if (actionSkill.target == "self") primary = views[item.SourceId].Actor;
                        targetEvents = actionEvents.Where(next => next.SourceId == item.SourceId && next.TargetId != null &&
                            (next.Kind == BattleFlowEventKind.StatusApplied || next.Kind == BattleFlowEventKind.ReadinessChanged ||
                                (supportPassive && next.Kind is BattleFlowEventKind.Healing or BattleFlowEventKind.UnitRevived or BattleFlowEventKind.HealthBalanced) ||
                                (next.Kind == BattleFlowEventKind.StatusRemoved && next.TargetId != item.SourceId)) &&
                            (PresentationUnit(next.TargetId).Slot.Side == sourceSide) == allies).ToArray();
                    }
                    var recipients = areaDebuff
                        ? presentationRoster.AreaDebuffTargets(sourceSide, id => views[id].IsPresent)
                        : targetEvents.Select(next => next.TargetId).Where(id => id != null).Distinct(StringComparer.Ordinal);
                    var targets = recipients.Select(id => views[id].Actor).ToArray();
                    if (item.TargetId != null && views[item.TargetId].DeathStarted &&
                        skills.TryGetValue(item.SkillId, out var resurrection) && resurrection.target == "one_ally_including_dead")
                        views[item.TargetId].PrepareRevivalTarget();
                    presentedOpeningEvents.Clear();
                    if (openingResources.Contains(item.SkillId))
                    {
                        foreach (var opening in actionEvents)
                        {
                            if (opening.Kind is BattleFlowEventKind.Damage or BattleFlowEventKind.TurnEnded or
                                BattleFlowEventKind.TurnStarted or BattleFlowEventKind.WaveStarted) break;
                            if (opening.Kind != BattleFlowEventKind.ResourceChanged || opening.SourceId != item.SourceId ||
                                opening.TargetId != item.SourceId) continue;
                            PresentResource(opening);
                            presentedOpeningEvents.Add(opening);
                            // Only the first payment is the cast. A reactive gain from
                            // a different event in the same action keeps its own timing.
                            break;
                        }
                    }
                    var timing = skillPresentation.Begin(item.PresentationId, views[item.SourceId].Actor, primary, targets);
                    presentedSkillId = item.SkillId;
                    presentedCasterId = item.SourceId;
                    var nextAction = playback.Skip(actionEvents.Length).FirstOrDefault();
                    bool callsAlly = item.Origin == BattleActionOrigin.Primary &&
                        nextAction?.Origin == BattleActionOrigin.DualAttack;
                    voice.PlaySkill(string.IsNullOrEmpty(item.PresentationId) ? item.SkillId : item.PresentationId,
                        callsAlly, item.Origin == BattleActionOrigin.DualAttack);
                    actionElapsed = 0f;
                    impactSeconds = timing.ImpactSeconds;
                    lastDamageImpact = artifactFeedbackAt = impactSeconds;
                    hitTimes = skillPresentation.HitTimes.ToArray();
                    float lastHit = hitTimes.Length == 0 ? impactSeconds : hitTimes[hitTimes.Length - 1];
                    additionalWaves.Clear();
                    actionHasDirectHit = actionEvents.Any(e => e.Kind == BattleFlowEventKind.Damage && e.HitKind != BattleHitKind.None);
                    firstAdditionalImpact = actionHasDirectHit ? lastHit + AdditionalDamageGap : lastHit;
                    actionDuration = Mathf.Max(timing.Duration, lastHit + 0.15f);
                    // 所有连续动作共用同一姿态交接。夹攻仍在末击并行起跑，上一人由恢复轨道接着推进。
                    if (nextAction?.Kind == BattleFlowEventKind.Action ||
                        nextAction == null && item.Origin == BattleActionOrigin.ExtraAttack && Snapshot.Outcome != BattleOutcome.InProgress)
                        actionDuration = skillPresentation.IncludeIdleRecovery(actionDuration);
                    skills.TryGetValue(item.SkillId, out var skill);
                    var variant = SkillVariantForGraph(skill, item.PresentationId);
                    string name = skill != null ? Label(SkillNameKey(skill, variant)) :
                        item.SkillId == BattlePreviewFactory.SlimeSkillId ? "史莱姆攻击" : item.SkillId;
                    if (item.Origin == BattleActionOrigin.ExtraAttack && skill != null &&
                        messages.TryGetValue($"battle.skill.{skill.id}.followup.{item.PresentationId}.name", out var followUpName))
                        name = followUpName;
                    var caster = PresentationUnit(item.SourceId);
                    var casterView = views[item.SourceId];
                    if (actionFeedback.PresentAction(item, casterView.Actor))
                        onlineHud?.PlaySoulBurn(caster.Slot.Side);
                    var icon = skill == null ? null : SkillIcon(skill, variant);
                    banner.text = "";
                    skillBanner.Show(Label(caster.NameKey), name, icon);
                    ShowOpeningBuffs(item, actionEvents);
                    if (item.Origin == BattleActionOrigin.Passive || skill?.target == "passive")
                        casterView.ShowSkillActivation(name);
                    else if (item.Origin == BattleActionOrigin.ExtraAttack && skill != null &&
                        passiveSources.TryGetValue(skill.id, out var passive))
                        casterView.ShowSkillActivation(Label(passive.nameKey));
                    switch (item.Origin)
                    {
                        case BattleActionOrigin.Counter:
                            if (item.StatusKind == BattleStatusKind.Counter) ShowStatusWord(casterView, BattleStatusKind.Counter);
                            else casterView.ShowEffectWord(inspectionContent.StatusName(BattleStatusKind.Counter));
                            break;
                        case BattleActionOrigin.DualAttack:
                            casterView.ShowEffectWord(EffectWordLabel("battle.feedback.dual_attack"));
                            break;
                    }
                    break;
                case BattleFlowEventKind.ArtifactTriggered:
                    // 伤害前的触发仍随首击。已结算的攻击与追加伤害必须先抵达末段，再展示神器及它带来的效果。
                    artifactFeedbackAt = item.PresentationId == BattleFlowEvent.ImpactArtifactPresentation
                        ? impactSeconds : Mathf.Max(impactSeconds, lastDamageImpact);
                    if (artifactCue != null)
                        ScheduleFeedback(artifactFeedbackAt, item.SourceId, () => ShowArtifactWord(item));
                    break;
                case BattleFlowEventKind.BarrierAbsorbed:
                    pendingAbsorption = item;
                    break;
                case BattleFlowEventKind.StatusApplied:
                    if (!presentedOpeningEvents.Remove(item))
                        ScheduleFeedback(EffectTriggerAt(item), item.TargetId, () =>
                        {
                            var view = views[item.TargetId];
                            if (view.DeathStarted) return;
                            view.ApplyStatus(item.Status);
                            ShowStatusGain(item);
                        });
                    break;
                case BattleFlowEventKind.StatusDurationChanged:
                    ScheduleFeedback(AfterLastHitAt(item.TargetId), item.TargetId,
                        () => views[item.TargetId].UpdateStatusDuration(item.Status));
                    break;
                case BattleFlowEventKind.StatusRemoved:
                    // Absorb emits this just before Damage when the last shield point is used.
                    // Damage will remove the icon and aura at the hit that consumes it.
                    if (item.StatusKind.HasValue &&
                        (item.StatusKind != BattleStatusKind.Barrier || !MatchesAbsorption(item)))
                    {
                        // Turn-end expiry keeps the marker visible through the attacking unit's last hit.
                        // 技能免伤会先移除保护再发零伤害。只有真正被驱散才播放驱散特效。
                        bool consumed = item.StatusKind == BattleStatusKind.SkillNullifier && playback.Count > 0 &&
                            playback.Peek().Kind == BattleFlowEventKind.Damage && playback.Peek().TargetId == item.TargetId &&
                            playback.Peek().StatusKind == BattleStatusKind.SkillNullifier;
                        bool converted = item.StatusKind == BattleStatusKind.Barrier && item.SourceId == presentedCasterId &&
                            barrierConversions.Contains(presentedSkillId);
                        bool dispel = IsDispel(item, out bool buff) && !consumed && !converted;
                        bool released = (item.StatusKind is BattleStatusKind.Provoke or BattleStatusKind.RedirectedProvoke) &&
                            item.SourceId != null && item.SourceId != item.TargetId && item.Status?.SourceId == item.SourceId;
                        float at = consumed || converted ? impactSeconds : released ? LastFeedbackAt(item.SourceId)
                            : item.SourceId == item.TargetId && !dispel ? AfterLastHitAt(item.TargetId) : EffectTriggerAt(item);
                        ScheduleFeedback(at, item.TargetId, () =>
                        {
                            var view = views[item.TargetId];
                            if (item.Status != null) view.RemoveStatusInstance(item.Status);
                            else view.RemoveStatus(item.StatusKind.Value);
                            if (!view.DeathStarted && dispel)
                                actionFeedback.PresentDispel(item, view.Actor, buff);
                        });
                    }
                    break;
                case BattleFlowEventKind.Damage:
                    int absorbed = MatchesAbsorption(item) ? pendingAbsorption.Amount : 0;
                    pendingAbsorption = null;
                    if (IsPeriodicDamage(item)) ShowPeriodicDamage(item, absorbed);
                    else if (item.IsAdditionalDamage) ScheduleStandaloneDamage(item, absorbed, false);
                    else if (item.HitKind == BattleHitKind.None && item.SourceId == presentedCasterId &&
                        barrierConversions.Contains(presentedSkillId)) ScheduleStandaloneDamage(item, absorbed, true);
                    else ScheduleDamage(item, absorbed);
                    break;
                case BattleFlowEventKind.InjuryApplied:
                    ScheduleFeedback(AfterLastHitAt(item.TargetId), item.TargetId, () =>
                    {
                        var view = views[item.TargetId];
                        view.SetHealthCapacity(PresentationUnit(item.TargetId).Stats.MaxHealth, item.MaximumHealth.Value);
                        if (item.Amount > 0) view.ShowEffectWord(EffectWordLabel("battle.feedback.injury"));
                    });
                    break;
                case BattleFlowEventKind.HealthSpent:
                case BattleFlowEventKind.HealthBalanced:
                    views[item.TargetId].SetHealth(item.RemainingHealth.Value, item.MaximumHealth.Value);
                    break;
                case BattleFlowEventKind.Healing:
                    ScheduleFeedback(Mathf.Max(lastDamageImpact, LastFeedbackAt(item.TargetId)), item.TargetId, () => ShowHealing(item));
                    break;
                case BattleFlowEventKind.CooldownChanged:
                    float cooldownAt = item.CooldownReduction > 0 ? EffectTriggerAt(item) : artifactFeedbackAt;
                    if (item.CooldownReduction > 0)
                        ScheduleFeedback(cooldownAt, item.TargetId, () =>
                            views[item.TargetId].ShowEffectWord(string.Format(
                                EffectWordLabel("battle.feedback.cooldown_reduction"), item.CooldownReduction)));
                    if (displayedActor?.InstanceId == item.TargetId)
                    {
                        int index = turnHud.CooldownSlot(displayedActor, item.SkillId);
                        if (index >= 0)
                        {
                            if (cooldownAt <= actionElapsed) turnHud.SetCooldown(index, item.Amount);
                            else ScheduleFeedback(cooldownAt, item.TargetId, () =>
                            {
                                if (displayedActor?.InstanceId == item.TargetId) turnHud.SetCooldown(index, item.Amount);
                            });
                        }
                    }
                    break;
                case BattleFlowEventKind.SoulChanged:
                    if (artifactFeedbackAt <= actionElapsed) PresentSoul(item);
                    else ScheduleFeedback(artifactFeedbackAt, item.SourceId, () => PresentSoul(item));
                    break;
                case BattleFlowEventKind.TurnStarted:
                    presentingNextTurn = true;
                    presentedSkillId = presentedCasterId = null;
                    artifactFeedbackAt = lastDamageImpact = impactSeconds = 0f;
                    hitTimes = Array.Empty<float>();
                    break;
                case BattleFlowEventKind.ResourceChanged:
                    // The final snapshot applies next-turn gains after the current skill's tail.
                    if (!presentingNextTurn && !presentedOpeningEvents.Remove(item))
                        ScheduleFeedback(Mathf.Max(lastDamageImpact, LastFeedbackAt(item.TargetId)), item.TargetId,
                            () => PresentResource(item));
                    break;
                case BattleFlowEventKind.ReadinessChanged:
                    // A self-push and its kill bonus are adjacent absolute readings. Keep
                    // both readings but show only the last upward word in that group.
                    var nextReading = playback.Count == 0 ? null : playback.Peek();
                    bool moreSelfGain = item.SourceId == item.TargetId &&
                        nextReading?.Kind == BattleFlowEventKind.ReadinessChanged &&
                        nextReading.SourceId == item.SourceId && nextReading.TargetId == item.TargetId &&
                        nextReading.SkillId == item.SkillId && nextReading.Origin == item.Origin &&
                        nextReading.Amount > item.Amount;
                    ScheduleFeedback(EffectTriggerAt(item), item.TargetId, () =>
                    {
                        int change = turnHud.ShowReadinessChange(item.TargetId, item.Amount);
                        if (change < 0 || (change > 0 && !moreSelfGain))
                            views[item.TargetId].ShowEffectWord(EffectWordLabel(change > 0
                                ? "battle.feedback.readiness_up" : "battle.feedback.readiness_down"));
                    });
                    break;
                case BattleFlowEventKind.ExtraTurnGranted:
                    pendingExtraTurn = item;
                    break;
                case BattleFlowEventKind.BattleEnded:
                    pendingExtraTurn = null;
                    break;
                case BattleFlowEventKind.TurnEnded:
                    views[item.SourceId].Actor.SetTurnReady(false);
                    break;
                case BattleFlowEventKind.UnitRevived:
                {
                    var revived = views[item.TargetId];
                    revived.RestoreRevival(item.RemainingHealth.Value, item.MaximumHealth.Value);
                    turnHud.RestoreUnit(item.TargetId);
                    if (reviving.Count == 0) voice.PlayRevival();
                    reviving.Add(revived);
                    float light = actionFeedback.BeginRevival(revived.Actor);
                    revivalLightDuration = Mathf.Max(revivalLightDuration, light);
                    float rise = revived.Actor.BeginRevivalPose();
                    revivalRemaining = Mathf.Max(revivalRemaining, Mathf.Max(light, light * RevivalPoseStart + rise));
                    revived.SetRevivalProgress(light > 0f ? 0f : 1f);
                    revived.ShowEffectWord(EffectWordLabel("battle.feedback.revive"));
                    if (revivalRemaining <= 0f) EndRevival();
                    break;
                }
                case BattleFlowEventKind.UnitDefeated:
                    ScheduleFeedback(LastFeedbackAt(item.TargetId), item.TargetId, () =>
                    {
                        turnHud.RemoveUnit(item.TargetId);
                        var defeated=views[item.TargetId];
                        if (defeated.DeathStarted) return;
                        defeated.BeginDeath();
                        waveTransition?.PlayUnitDeath();
                    });
                    break;
                case BattleFlowEventKind.UnitExtinct:
                case BattleFlowEventKind.EffectRejected when item.EffectRejection == BattleEffectRejection.RevivalBlocked:
                    // 同一时刻先开始死亡动作，再显示原因。灭亡本身即禁止复活，服务端不会为它再发一次拒绝。
                    ScheduleFeedback(LastFeedbackAt(item.TargetId), item.TargetId, () =>
                        views[item.TargetId].ShowDefeatWords(item.Kind == BattleFlowEventKind.UnitExtinct
                            ? EffectWordLabel("battle.feedback.extinction") : null,
                            EffectWordLabel("battle.feedback.revival_blocked")));
                    break;
                case BattleFlowEventKind.EffectRejected:
                    string feedbackKey = item.EffectRejection switch
                    {
                        BattleEffectRejection.Resisted => "battle.feedback.effect_resisted",
                        BattleEffectRejection.BuffPrevented or BattleEffectRejection.HealingPrevented => null,
                        // 旧规则的禁强化与真正的免疫共用 Blocked。
                        BattleEffectRejection.Blocked when item.StatusKind.HasValue &&
                            !BattleSkillResolver.IsHarmful(item.StatusKind.Value) => null,
                        BattleEffectRejection.Blocked => "battle.feedback.effect_blocked",
                        _ => null
                    };
                    if (feedbackKey != null)
                        ScheduleFeedback(EffectTriggerAt(item), item.TargetId,
                            () => views[item.TargetId].ShowEffectWord(EffectWordLabel(feedbackKey)));
                    break;
                case BattleFlowEventKind.TurnSkipped:
                    turnHud.BeginActor(item.SourceId);
                    displayedActor = PresentationUnit(item.SourceId);
                    ShowActorPortrait(displayedActor);
                    SetPlayerControlsVisible(false);
                    skillBanner.Hide();
                    views[item.SourceId].ShowEffectWord(EffectWordLabel("battle.feedback.unable_to_act"));
                    skippedTurnRemaining = SkippedTurnSeconds;
                    break;
            }
        }

        private string EffectWordLabel(string key) => effectWordCopy != null && effectWordCopy.TryGetValue(key, out var text)
            ? text : messages.GetValueOrDefault(key);

        // item 为 BattleFlowEvent 触发记录。返回 void，开场、实战和回放只使用该事件当时的层数。
        private void ShowArtifactWord(BattleFlowEvent item)
        {
            if (string.IsNullOrEmpty(item.SkillId) || !views.TryGetValue(item.SourceId, out var view)) return;
            var cue = artifactCue(item.SkillId);
            if (!string.IsNullOrEmpty(cue.Name))
                view.ShowEffectWord(item.Amount > 0 ? $"{cue.Name}x{item.Amount}" : cue.Name, cue.Icon, artifact: true);
        }

        // Only advance accepted effects of this action. Keep the surrounding resource,
        // damage and end-of-turn events in server order. An unawakened, rejected or
        // absent buff must never be synthesized from a skill definition.
        private void ShowOpeningBuffs(BattleFlowEvent action, BattleFlowEvent[] events)
        {
            if (!openingBuffs.Contains(action.SkillId)) return;
            foreach (var item in events)
            {
                if (item.Kind is BattleFlowEventKind.Damage or BattleFlowEventKind.TurnEnded or BattleFlowEventKind.WaveStarted) break;
                if (item.Kind != BattleFlowEventKind.StatusApplied || item.Status == null || item.SourceId != action.SourceId)
                    continue;
                if (!openingBuffs[action.SkillId].Any(rule => rule.status == item.Status.Kind.ToString() &&
                    (rule.recipient == "allies" || rule.recipient == "self" && item.TargetId == action.SourceId))) continue;
                if (presentedOpeningEvents.Add(item))
                {
                    views[item.TargetId].ApplyStatus(item.Status);
                    ShowStatusGain(item);
                }
            }
        }

        private void ShowStatusGain(BattleFlowEvent item)
        {
            var view = views[item.TargetId];
            if (view.DeathStarted) return;
            actionFeedback.PresentStatusGain(item, view.Actor);
            if (item.Status.Kind != BattleStatusKind.Barrier || item.Status.Strength > 0)
                ShowStatusWord(view, item.Status.Kind);
        }

        private void ShowStatusWord(View view, BattleStatusKind kind)
        {
            if (!BattleStatusArt.IsDisplayed(kind)) return;
            statusArt.TryGet(kind, out var art);
            view.ShowEffectWord(inspectionContent.StatusName(kind), art.Icon);
        }

        private bool IsDispel(BattleFlowEvent item, out bool buff)
        {
            buff = false;
            if (!item.StatusKind.HasValue || !statusArt.TryGet(item.StatusKind.Value, out var art) ||
                !BattleStatusArt.IsDisplayed(item.StatusKind.Value)) return false;
            var source = PresentationUnit(item.SourceId);
            var target = PresentationUnit(item.TargetId);
            if (source == null || target == null) return false;
            buff = art.IsBuff;
            // A turn countdown also emits StatusRemoved from the owner. A shield
            // consumed by an attack was already handled with its absorption event.
            if (item.SourceId == item.TargetId) return !buff && item.Status?.RemainingTurns > 1;
            return buff == (source.Slot.Side != target.Slot.Side);
        }

        private bool MatchesAbsorption(BattleFlowEvent item) =>
            pendingAbsorption != null && pendingAbsorption.SourceId == item.SourceId &&
            pendingAbsorption.TargetId == item.TargetId;

        private static bool IsPeriodicDamage(BattleFlowEvent item) =>
            item.Kind == BattleFlowEventKind.Damage && (item.StatusKind == BattleStatusKind.Poison ||
                item.StatusKind == BattleStatusKind.Burn || item.StatusKind == BattleStatusKind.Bleed ||
                item.StatusKind == BattleStatusKind.Bomb);

        private void ShowPeriodicDamage(BattleFlowEvent item, int absorbed)
        {
            var view = views[item.TargetId];
            if (absorbed > 0) view.AbsorbShield(absorbed);
            view.ApplyDamageHit(item.Amount, item.MaximumHealth ?? PresentationUnit(item.TargetId).MaximumHealth, true);
            if (item.Amount > 0 || absorbed > 0) turnHud.PlayReadinessHit(item.TargetId);
            turnHud.ShowStandaloneLoss(item, view.FeedbackAnchor, view.Actor.Bounds.center, camera);
            if (item.StatusKind.HasValue && (item.Amount > 0 || absorbed > 0))
                ShowStatusWord(view, item.StatusKind.Value);
            ShowImmortalitySave(item, view);
        }

        // item 为 BattleFlowEvent，包含到达表现时点的资源绝对值。返回 void，当前角色由视图通知左下角。
        private void PresentResource(BattleFlowEvent item) => views[item.TargetId].SetResource(item.Amount);

        // item 为 BattleFlowEvent 独立扣血事件，absorbed 为 int 已吸收量，conversion 为 bool 转盾标记，返回 void。
        // 转盾与移盾同帧，只结算一次。普通追加仍在末击后分波，两者都不计入攻击动画的连击数。
        private void ScheduleStandaloneDamage(BattleFlowEvent item, int absorbed, bool conversion)
        {
            int wave = 0;
            float at = impactSeconds;
            if (!conversion)
            {
                additionalWaves.TryGetValue(item.TargetId, out wave);
                additionalWaves[item.TargetId] = wave + 1;
                at = firstAdditionalImpact + wave * AdditionalDamageGap;
            }
            lastDamageImpact = Mathf.Max(lastDamageImpact, at);
            actionDuration = Mathf.Max(actionDuration, at + .15f);
            bool releaseTrail = !HasLaterSkillDamage(item);
            ScheduleFeedback(at, item.TargetId, () =>
            {
                var view = views[item.TargetId];
                var unit = PresentationUnit(item.TargetId);
                if (item.Amount > 0 || absorbed > 0)
                {
                    voice.PlayHit(unit.DefinitionId);
                    if (!skillPresentation.OwnsNodeAnimationPose(view.Actor))
                        view.Actor.PlayBattleAnimation("attacked");
                    turnHud.PlayReadinessHit(item.TargetId);
                }
                if (absorbed > 0) view.AbsorbShield(absorbed);
                view.ApplyDamageHit(DisplayedLoss(item, view, item.Amount), item.MaximumHealth ?? unit.MaximumHealth, releaseTrail);
                if (item.StatusKind == BattleStatusKind.Invincible)
                    view.ShowEffectWord(inspectionContent.StatusName(BattleStatusKind.Invincible));
                var bounds = view.Actor.Bounds;
                var world = bounds.center;
                // 主击数值位于下方，连续两笔追加交替落在上下两个高度，避免遮挡尚未淡出的数字。
                world.y = bounds.min.y + (wave % 2 == 0 ? .58f : .27f) * bounds.size.y;
                turnHud.ShowStandaloneLoss(item, view.FeedbackAnchor, world, camera,
                    followedByAdditional: !conversion && additionalWaves[item.TargetId] > wave + 1);
                ShowImmortalitySave(item, view);
            });
        }

        // item 为 BattleFlowEvent 普通伤害，absorbed 是 int 护盾吸收量，返回 void，按主技能命中点拆分显示。
        private void ScheduleDamage(BattleFlowEvent item, int absorbed)
        {
            var view = views[item.TargetId];
            var unit = PresentationUnit(item.TargetId);
            // The hit clock drives individual reactions, shield consumption and damage numbers.
            // 跳字保留完整伤害，血条逐段扣除并遵守不死保护。
            bool violetSlash = skillPresentation.IsVioletSlash && hitTimes.Length == 5;
            var hits = violetSlash
                ? BattleDamageSequence.VioletSlash(item.Amount + absorbed, hitTimes, impactSeconds)
                : BattleDamageSequence.Build(item.Amount + absorbed, hitTimes, impactSeconds);
            bool closesTrail = !HasLaterSkillDamage(item);
            for (int index = 0; index < hits.Length; index++)
            {
                var hit = hits[index];
                int hitIndex = index;
                string effect = skillPresentation.HitEffect(hitIndex);
                lastDamageImpact = Mathf.Max(lastDamageImpact, hit.At);
                bool first = index == 0;
                bool last = index == hits.Length - 1;
                bool releaseTrail = closesTrail && last;
                bool holdSlash = violetSlash && index == 1;
                int shieldLoss = Math.Min(absorbed, hit.Amount);
                int healthLoss = hit.Amount - shieldLoss;
                absorbed -= shieldLoss;
                ScheduleFeedback(hit.At, item.TargetId, () =>
                {
                    if (healthLoss > 0 || shieldLoss > 0) voice.PlayImpact(hitIndex, effect);
                    if (first)
                    {
                        voice.PlayHit(unit.DefinitionId, presentedSkillId);
                        if (item.StatusKind is BattleStatusKind.Invincible or BattleStatusKind.SkillNullifier)
                            view.ShowEffectWord(inspectionContent.StatusName(item.StatusKind.Value));
                        else if (item.HitKind == BattleHitKind.Miss)
                            view.ShowEffectWord(EffectWordLabel("battle.feedback.miss"));
                    }
                    // Shield-only and fatal hits still react. Preserve authored NODE_ANI poses.
                    if (!skillPresentation.OwnsNodeAnimationPose(view.Actor))
                        view.Actor.PlayBattleAnimation("attacked");
                    if (shieldLoss > 0) view.AbsorbShield(shieldLoss);
                    view.ApplyDamageHit(DisplayedLoss(item, view, healthLoss), item.MaximumHealth ?? unit.MaximumHealth, releaseTrail);
                    if (item.HitKind != BattleHitKind.Miss || healthLoss > 0 || shieldLoss > 0)
                        turnHud.PlayReadinessHit(item.TargetId);
                    var bounds = view.Actor.Bounds;
                    var world = bounds.center;
                    world.y = bounds.min.y + 0.27f * bounds.size.y;
                    turnHud.ShowDamageHit(item.TargetId, healthLoss, item.HitKind, view.FeedbackAnchor, world, camera);
                    if (holdSlash) turnHud.HoldDamageFeedback(item.TargetId, .84f);
                    if (last && healthLoss > 0 && item.HitKind != BattleHitKind.None && additionalWaves.Count != 0)
                        turnHud.HoldDamageFeedback(item.TargetId, BattleTurnHud.FadeBeforeAdditional);
                    if (last) ShowImmortalitySave(item, view);
                });
            }
        }

        // item 为 BattleFlowEvent 命中事件，view 为 View 目标视图，amount 为 int 单段穿盾量。
        // 返回 int 本段实际扣条量，不死生效时中间帧也必须保留最后一点生命。
        private static int DisplayedLoss(BattleFlowEvent item, View view, int amount) =>
            item.ImmortalityPreventedLethalDamage ? (int)Math.Min(amount, Math.Max(0L, view.PresentedHealth - 1L)) : amount;

        // item 为 BattleFlowEvent 命中事件，view 为 View 目标视图，返回 void，仅在命中时提示不死。
        private void ShowImmortalitySave(BattleFlowEvent item, View view)
        {
            if (item.ImmortalityPreventedLethalDamage)
                view.ShowEffectWord(inspectionContent.StatusName(BattleStatusKind.Immortality));
        }

        private bool HasLaterSkillDamage(BattleFlowEvent current)
        {
            foreach (var next in playback)
            {
                if (next.TurnNumber != current.TurnNumber || IsPeriodicDamage(next) ||
                    next.Kind is BattleFlowEventKind.Action or BattleFlowEventKind.TurnEnded or BattleFlowEventKind.TurnStarted)
                    break;
                if (next.Kind == BattleFlowEventKind.Damage && next.TargetId == current.TargetId) return true;
            }
            return false;
        }

        // item 为 BattleFlowEvent 魂力变更。返回 void，使用触发帧的位置，起手魂燃不等待末击。
        private void PresentSoul(BattleFlowEvent item)
        {
            if (item.Side == BattleSide.Ally)
            {
                if (item.SourceId != null && views.TryGetValue(item.SourceId, out var gainingUnit))
                    soulGauge.Show(item.Amount, sourceOnScreen: camera.WorldToScreenPoint(gainingUnit.Actor.Bounds.center));
                else soulGauge.Show(item.Amount);
            }
            else if (item.Side == BattleSide.Enemy) opponentSouls?.Show(item.Amount, animateGain: true);
        }

        /// <summary>在治疗触发时同步刷新生命、恢复数值、粒子和来源状态文字。</summary>
        /// <param name="item">BattleFlowEvent，已到显示时点的治疗事件，包含目标、恢复量及可选状态类型。</param>
        /// <returns>void，无返回值。只改变目标的显示。</returns>
        private void ShowHealing(BattleFlowEvent item)
        {
            var view = views[item.TargetId];
            view.AdjustHealth(item.Amount, item.MaximumHealth ?? PresentationUnit(item.TargetId).MaximumHealth);
            if (item.CalculatedHealing > 0)
            {
                actionFeedback.PresentHealing(item, view.Actor);
                // 与治疗粒子使用相同的躯干挂点，避免武器、披风或浮空姿态偏移模型包围盒中心。
                var torso = view.Actor.TryGetPresentationAnchor("target", out var anchor) ? anchor : view.Actor.Bounds.center;
                turnHud.ShowImpact(item, view.FeedbackAnchor, torso, camera);
                if (item.StatusKind.HasValue) ShowStatusWord(view, item.StatusKind.Value);
            }
        }

        /// <summary>按权威事件顺序选择反馈时点。伤害后附加的状态与对应抵抗在本动作末击显示。</summary>
        /// <param name="item">BattleFlowEvent，当前事件。攻击前增益由起手逻辑单独处理。</param>
        /// <returns>float，当前动作内的演出秒数。尚未排入伤害时保留原时点。</returns>
        private float EffectTriggerAt(BattleFlowEvent item)
        {
            if (lastDamageImpact <= impactSeconds) return impactSeconds;
            // 神器引起的速攻、减冷却或状态变化可能落在另一名角色身上，不能先于触发者。
            if (artifactFeedbackAt > impactSeconds) return Mathf.Max(artifactFeedbackAt, lastDamageImpact);
            // 伤害拆段时已经先排入末段扣血。同一时刻按事件顺序挂状态，包含神器和受击方的被动。
            if (item.Kind == BattleFlowEventKind.StatusApplied ||
                (item.Kind == BattleFlowEventKind.EffectRejected && item.StatusKind.HasValue))
                return lastDamageImpact;
            if (item.SourceId != presentedCasterId || string.IsNullOrEmpty(presentedSkillId))
                return impactSeconds;

            // 普通状态事件本身不携带技能标识。同一招可以命中时压低敌方速攻值，攻击后再推进己方。
            bool self = item.TargetId == item.SourceId;
            bool allied = self || PresentationUnit(item.SourceId)?.Slot.Side == PresentationUnit(item.TargetId)?.Slot.Side;
            foreach (var rule in afterAttackEffects[presentedSkillId])
            {
                string op = rule.operation;
                bool recipientMatches = rule.recipient switch
                {
                    "self" => op == "barrier_lowest_other_by_caster" ? allied && !self : self,
                    "other_allies" or "highest_attack_other_ally" => allied && !self,
                    "allies" or "highest_attack_ally" or "lowest_health_ally" or "random_ally" or "two_debuffed_allies" => allied,
                    "enemies" => !allied,
                    _ => true
                };
                if (!recipientMatches) continue;
                bool matches = item.Kind switch
                {
                    BattleFlowEventKind.EffectRejected => op is "reduce_readiness" or "dispel_all",
                    BattleFlowEventKind.StatusRemoved => op is "cleanse" or "cleanse_all" or "dispel_all" or "remove_status" ||
                        op.StartsWith("transfer_debuff", StringComparison.Ordinal),
                    BattleFlowEventKind.ReadinessChanged => op.Contains("readiness"),
                    BattleFlowEventKind.CooldownChanged => op.Contains("cooldown") || op == "reduce_third_on_mark",
                    _ => false
                };
                if (matches) return lastDamageImpact;
            }
            return impactSeconds;
        }

        private float LastFeedbackAt(string targetId)
        {
            int index = pendingFeedback.FindLastIndex(cue => cue.TargetId == targetId);
            return index < 0 ? impactSeconds : pendingFeedback[index].At;
        }

        private float AfterLastHitAt(string targetId)
        {
            float last = LastFeedbackAt(targetId);
            return hitTimes.Length == 0 ? last : Mathf.Max(last, hitTimes[hitTimes.Length - 1]);
        }

        private void ScheduleFeedback(float at, string targetId, Action show)
        {
            // Preserve authoritative event order for cues that share a time.
            int index = pendingFeedback.FindIndex(cue => cue.At > at);
            if (index < 0) pendingFeedback.Add((at, targetId, show));
            else pendingFeedback.Insert(index, (at, targetId, show));
        }

        /// <summary>无参数。按技能时钟逐条播放到期反馈，同一时刻按事件入队顺序执行。</summary>
        /// <returns>void，无返回值。未来的触发点保留在队列中。</returns>
        private void ShowDueFeedback()
        {
            while (pendingFeedback.Count != 0 && pendingFeedback[0].At <= actionElapsed)
            {
                var cue = pendingFeedback[0];
                pendingFeedback.RemoveAt(0);
                cue.Show();
            }
        }

        private void Refresh()=>RefreshPresentation();

        /// <summary>在开场、重连或事件队列结束时同步完整战斗表现。</summary>
        /// <param name="immediatePortrait">为真时直接切换当前行动者头像，跳过过渡。</param>
        /// <returns>void，无返回值，更新单位、行动条及相关界面。</returns>
        private void RefreshPresentation(bool immediatePortrait=false)
        {
            using var sample = RefreshMarker.Auto();
            presentationRoster.Reset(Snapshot);ReconcileRoster(presentationRoster.ActiveUnits);dungeonStage?.SetWavePosition((Snapshot.Wave?.Index??1)-1);
            if(waveTransition?.IsRunning!=true && waveTransition?.HoldingClear!=true)dungeonStage?.SetCombatPhase(!entering&&Snapshot.Outcome==BattleOutcome.InProgress);
            hud.Require<GameText>("wave").text=Snapshot.Wave==null?"1 / 1":Snapshot.Wave.Index+"/"+Snapshot.Wave.Count;
            UpdateTurnFocus(0f);
            foreach (var state in Snapshot.Units)
            {
                var view = views[state.InstanceId];
                view.PresentSnapshot(state);
                view.Actor.SetTurnReady(!entering && state.IsAlive && state.InstanceId == Snapshot.CurrentActorId);
            }
            if (!entering) soulGauge.Show(Snapshot.GetSoul(BattleSide.Ally));
            turnHud.Refresh(Snapshot);
            var actor = Actor;
            displayedActor = actor;
            if (!entering && actor?.IsAlive == true && Snapshot.Outcome == BattleOutcome.InProgress)
            {
                var ready = (Snapshot.TurnNumber, actor.InstanceId);
                if (ready != lastReadyVoice)
                {
                    lastReadyVoice = ready;
                    voice.PlayTurnReady(actor.DefinitionId);
                }
            }
            SetPlayerControlsVisible(!entering && actor?.Slot.Side == BattleSide.Ally && Snapshot.Outcome == BattleOutcome.InProgress &&
                !ai.IsForcedAction(Snapshot) && (online == null || !onlineInputSuspended && online.CanSubmit));
            if (actor != null) ShowActorPortrait(actor,immediatePortrait);
            else ObserveActiveView(null);
            if (Snapshot.Outcome != BattleOutcome.InProgress && autoBattle)
            {
                autoBattle = false;
                binder.SetAutoEnabled(false);
            }
            binder.SetAutoInteractable(CanUseAuto && !IsPaused && Snapshot.Outcome == BattleOutcome.InProgress);
            selected = -1;
            for (int slot = 0; slot < skillHolds.Length; ++slot)
            {
                if (!TrySkill(slot, out var candidate) || !IsSkillAvailable(candidate)) continue;
                selected = slot;
                break;
            }
            useSoulBurn = false;
            lastClickedSkill = -1;
            onlineCanAct = CanAct;
            binder.SetSimulationSelection(onlineCanAct ? selected : -1);
            int index = 0;
            foreach (var button in SkillButtons())
            {
                var image = (Image)button.targetGraphic;
                if (TrySkill(index, out var skill) && SkillIcon(skill, SkillVariantForUnit(skill, actor)) is Sprite icon)
                    image.sprite = icon;
                var timer = turnHud.CooldownSource(skill);
                int turns = timer != null ? actor.GetCooldown(timer.id) : 0;
                button.interactable = CanAct && skill != null && CanPreviewSkill(skill);
                bool passive = skill?.target == "passive";
                turnHud.SetSkillStyle(index, passive, timer?.cooldownTurns ?? 0,
                    skill == null || BattleSkillResolver.IsSkillVisibleInForm(actor, skill.id), skill?.soulBurnCost ?? 0);
                image.color = button.interactable || turns > 0 || passive ? Color.white : new Color(0.45f, 0.45f, 0.45f, 1f);
                turnHud.SetCooldown(index++, turns);
            }
            hud.Require<GameButton>("soulBurn").interactable = CanAct && BurnSlot() >= 0;
            ShowPrompt();
        }

        // visible（bool）指定手动技能和烧魂是否可见，返回 void。竞技场托管期间由自动技能栏占用该区域。
        private void SetPlayerControlsVisible(bool visible)
        {
            if (autoBattle && online?.Mode == OnlineBattleMode.Tower) visible = false;
            SetHudObjectVisible(hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skills")).gameObject, visible);
            SetHudObjectVisible(hud.Require<GameButton>("soulBurn").gameObject, visible);
        }

        private void SetHudObjectVisible(GameObject item, bool visible)
        {
            if (cinematicVisible && cinematicHudStates.ContainsKey(item))
                cinematicHudStates[item] = visible;
            else
                item.SetActive(visible);
        }

        private void SetCinematicVisible(bool value)
        {
            if (cinematicVisible == value) return;
            cinematicVisible = value;
            if (value)
            {
                CloseInspection();
                // Each status follows its body mask; Cut-in covers the remaining status through renderer ordering.
                foreach (var item in new[] { hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skills")).gameObject,
                    hud.Require<GameButton>("soulBurn").gameObject })
                {
                    cinematicHudStates.Add(item, item.activeSelf);
                    item.SetActive(false);
                }
            }
            else
            {
                foreach (var item in cinematicHudStates)
                    if (item.Key) item.Key.SetActive(item.Value);
                cinematicHudStates.Clear();
            }
        }

        private void SetActorArt(string name, string spriteName)
        {
            var image = hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Active Unit/" + name)).GetComponent<Image>();
            image.enabled = sprites.TryGetValue(spriteName, out var sprite);
            if (image.enabled) image.sprite = sprite;
        }

        /// <summary>用当前表现中的生命和资源更新行动者面板。</summary>
        /// <param name="actor">将要显示的行动者快照。</param>
        /// <param name="immediate">为真时立即刷新，为假时跟随头像过渡。</param>
        /// <returns>void，无返回值。</returns>
        // view 为 View，表示当前头像所对应的战场视图，传 null 解绑。返回 void，仅监听该角色已经播放的变化。
        private void ObserveActiveView(View view)
        {
            if (activeView == view) return;
            if (activeView != null)
            {
                activeView.HealthChanged -= PaintActiveHealth;
                activeView.ResourceChanged -= activeResource.SetAmount;
            }
            activeView = view;
            if (activeView == null)
            {
                activeResource.Hide();
                return;
            }
            activeView.HealthChanged += PaintActiveHealth;
            activeView.ResourceChanged += activeResource.SetAmount;
        }

        // health 为 long 当前表现生命，maximum 为 int 伤口生效后的上限。返回 void，更新读数、填充和资源可见性。
        private void PaintActiveHealth(long health, int maximum)
        {
            activeHp.text = $"{health}/{maximum}";
            if (activeHpFill is BattleActiveHealthBar bar) bar.SetEffectiveTrack(activeView?.PresentedHealthTrack ?? 1f);
            activeHpFill.fillAmount = maximum > 0 ? health / (float)maximum : 0f;
            activeResource.SetAlive(health > 0);
        }

        // actor 为 BattleUnitSnapshot，提供头像与资源类型。immediate 为 bool，是否跳过切换动画。返回 void。
        private void ShowActorPortrait(BattleUnitSnapshot actor,bool immediate=false)
        {
            sprites.TryGetValue(actor.DefinitionId + "_su", out var portrait);
            if(immediate)activePortrait.SnapTurn(portrait,actor.InstanceId,PaintDetails);
            else activePortrait.ShowTurn(portrait,actor.InstanceId,PaintDetails);

            // 同步当前头像的数值与图标。无参数，返回 void。
            void PaintDetails()
            {
                var view = views[actor.InstanceId];
                hud.Require<GameText>("activeName").text = Label(actor.NameKey);
                ObserveActiveView(view);
                activeResource.Bind(actor, view.PresentedResource);
                PaintActiveHealth(view.PresentedHealth, view.PresentedMaximumHealth);
                SetActorArt("Element", "cm_icon_prom" + actor.Element.ToString().ToLowerInvariant());
                string role = classes.TryGetValue(actor.DefinitionId, out var heroClass) ? heroClass : "";
                SetActorArt("Class", "cm_icon_role_" + (role switch
                {
                    "soul_weaver" => "manauser",
                    "thief" => "assassin",
                    _ => role
                }));
            }
        }

        private void ShowPrompt()
        {
            skillBanner.Hide();
            SyncTargetSelection();
            if (entering || Snapshot.Outcome != BattleOutcome.InProgress)
            {
                banner.text = string.Empty;
                return;
            }
            banner.text = rejectionRemaining > 0f ? rejectedActionMessage : Actor switch
            {
                _ when Actor?.Slot.Side == BattleSide.Enemy => online == null ? "敌方行动" : string.Empty,
                _ when ai.IsForcedAction(Snapshot) => Label("battle.prompt.forced_action"),
                _ when autoBattle => Label("battle.auto.active"),
                _ => string.Empty
            };
        }

        private void RefreshOnlineHud()
        {
            if (onlineHud == null) return;
            long ally = 0, allyMax = 0, enemy = 0, enemyMax = 0;
            foreach (var state in Snapshot.Units)
            {
                if (!views.TryGetValue(state.InstanceId, out var view)) continue;
                if (state.Slot.Side == BattleSide.Ally) { ally += view.PresentedHealth; allyMax += view.PresentedMaximumHealth; }
                else { enemy += view.PresentedHealth; enemyMax += view.PresentedMaximumHealth; }
            }
            onlineHud.ShowConnection(online.Healthy ? online.LatencyMilliseconds : null);
            onlineHud.SetHealth(ally, allyMax, enemy, enemyMax);
            onlineHud.ShowTurn(Actor?.Slot.Side, !entering && !Busy && !IsTurnEntryPlaying && !cinematicVisible && online.Healthy &&
                Snapshot.Outcome == BattleOutcome.InProgress, online.Clock, online.ClockElapsed);
        }

        private bool TrySkill(int index, out BattleCatalogData.SkillRow skill)
        {
            skill = null;
            return Actor != null && index >= 0 && index < Actor.Form.SkillIds.Count &&
                skills.TryGetValue(Actor.Form.SkillIds[index], out skill);
        }

        private enum SkillVariant { Base, Speed, Alternate }

        private static SkillVariant SkillVariantForGraph(BattleCatalogData.SkillRow skill, string graph)
        {
            if (skill == null || string.IsNullOrEmpty(graph)) return SkillVariant.Base;
            if (graph == skill.alternatePresentationId) return SkillVariant.Alternate;
            return graph == skill.speedUpPresentationId ? SkillVariant.Speed : SkillVariant.Base;
        }

        private static SkillVariant SkillVariantForUnit(BattleCatalogData.SkillRow skill, BattleUnitSnapshot unit)
        {
            if (unit != null && !string.IsNullOrEmpty(skill.alternatePresentationId) &&
                Enum.TryParse<BattleStatusKind>(skill.alternatePresentationStatus, out var status) && unit.GetStatus(status) != null)
                return SkillVariant.Alternate;
            return unit?.HasSpeedBuff == true && !string.IsNullOrEmpty(skill.speedUpPresentationId) ? SkillVariant.Speed : SkillVariant.Base;
        }

        private static string SkillNameKey(BattleCatalogData.SkillRow skill, SkillVariant variant) => variant switch
        {
            SkillVariant.Speed when !string.IsNullOrEmpty(skill.speedUpNameKey) => skill.speedUpNameKey,
            SkillVariant.Alternate when !string.IsNullOrEmpty(skill.alternateNameKey) => skill.alternateNameKey,
            _ => skill.nameKey
        };

        private Sprite SkillIcon(BattleCatalogData.SkillRow skill, SkillVariant variant)
        {
            var monster=monsterArt?monsterArt.entries.SelectMany(art=>art.skills).FirstOrDefault(row=>row.id==skill.id):null;
            if(monster!=null)return monster.icon;
            if (skill.target == "passive" && sprites.TryGetValue($"pa_{skill.heroId}_{skill.slot}", out var passive))
                return passive;
            string path = variant switch
            {
                SkillVariant.Speed when !string.IsNullOrEmpty(skill.speedUpIconAsset) => skill.speedUpIconAsset,
                SkillVariant.Alternate when !string.IsNullOrEmpty(skill.alternateIconAsset) => skill.alternateIconAsset,
                _ => skill.iconAsset
            };
            return sprites.GetValueOrDefault(Path.GetFileNameWithoutExtension(path));
        }

        // 按单位快照 unit 的实际强化等级展示 slot 槽位技能。image 为技能定位图标，detailRow 标记精简说明。返回 void。
        private void InspectSkill(BattleUnitSnapshot unit, int slot, Image image, bool detailRow)
        {
            if (inspection == null || IsPaused || cinematicVisible || unit == null || slot >= unit.Form.SkillIds.Count ||
                !skills.TryGetValue(unit.Form.SkillIds[slot], out var skill) ||
                !BattleSkillResolver.IsSkillVisibleInForm(unit, skill.id)) return;

            // Holding consumes the gesture and also breaks an existing quick-cast pair.
            lastClickedSkill = -1;
            int cooldownTurns = turnHud.CooldownSource(skill).cooldownTurns;
            string cooldown = cooldownTurns > 0
                ? string.Format(Label("battle.inspect.cooldown"), cooldownTurns)
                : null;
            string soul = skill.soulGain > 0 ? string.Format(Label("battle.inspect.soul_gain"), skill.soulGain) : null;
            bool burn = skill.soulBurnCost > 0;
            string upgrades = detailRow ? null : inspectionContent.SkillEnhancements(skill);
            int rank = unit.SkillRanks != null && unit.SkillRanks.TryGetValue(skill.id, out int current) ? current : 0;
            var variant = SkillVariantForUnit(skill, unit);
            var icon = SkillIcon(skill, variant);
            int awakenings = unit.Awakenings;
            string skillDescription = variant switch
            {
                SkillVariant.Speed when !string.IsNullOrEmpty(skill.speedUpDescriptionKey) => Label(skill.speedUpDescriptionKey),
                SkillVariant.Alternate when !string.IsNullOrEmpty(skill.alternateDescriptionKey) => Label(skill.alternateDescriptionKey),
                _ => inspectionContent.SkillDescriptionAtAwakening(skill, awakenings)
            };
            var primary = new InfoPanelBinder.Card(icon ? icon : image.sprite, Label(SkillNameKey(skill, variant)),
                skillDescription, soul: soul, cooldown: cooldown,
                burnTitle: burn ? Label("battle.inspect.burn_header") : null,
                burnCost: burn ? string.Format(Label("battle.inspect.soul_burn"), skill.soulBurnCost) : null,
                burnDescription: burn ? inspectionContent.SkillBurnDescription(skill) : null,
                upgrades: string.IsNullOrEmpty(upgrades) ? null : "<color=#ff7800>" +
                    Label("battle.inspect.enhancement_header") + "</color>\n" + upgrades, upgradeRank: rank);
            var related = inspectionContent.SkillAuxiliaryEffectsAtAwakening(skill, awakenings).Select(effect =>
                effect.Status is BattleStatusKind kind ? StatusCard(kind, effect.Title, effect.Description, null)
                    : InfoPanelBinder.Card.Related(null,effect.Title,effect.Description,false)).ToArray();
            inspection.ShowSkill(image.rectTransform, primary, related, detailRow, image.GetComponent<GameLongPress>());
        }

        private void InspectStatus(BattleStatusSnapshot status, Image image)
        {
            if (inspection == null || IsPaused || cinematicVisible) return;
            lastClickedSkill = -1;
            inspection.Show(image.rectTransform, StatusCard(status.Kind, inspectionContent.StatusName(status.Kind),
                inspectionContent.StatusDescription(status.Kind), image.sprite), preferRight: true,
                hold: image.GetComponent<GameLongPress>());
        }

        private InfoPanelBinder.Card StatusCard(BattleStatusKind kind, string title, string description, Sprite icon)
        {
            bool debuff = statusArt.TryGet(kind, out var art) && !art.IsBuff;
            return InfoPanelBinder.Card.Related(icon ? icon : art.Icon,title,description,true,debuff);
        }

        private void CloseInspection()
        {
            inspection?.Hide();
            foreach (var hold in skillHolds)
                if (hold) hold.Cancel();
        }

        private int BurnSlot()
        {
            for (int i = 0; i < 3; i++)
                if (TrySkill(i, out var skill) && IsSkillAvailable(skill, true))
                    return i;
            return -1;
        }

        private bool IsSkillAvailable(BattleCatalogData.SkillRow skill, bool burn = false) =>
            ai.IsSkillAvailable(Snapshot, skill.id, burn);

        private IEnumerable<GameButton> SkillButtons() =>
            Enumerable.Range(1, 3).Select(index => hud.Require<GameButton>("skill" + index));

        private string Label(string key) => messages.TryGetValue(key, out var value) ? value :
            key == "battle.preview.slime" ? "史莱姆" : key;

        private static GameText CreateText(Transform parent, GameText source, string name, Vector2 anchor,
            Vector2 position, Vector2 size, float point)
        {
            var label = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(name), typeof(RectTransform)).AddComponent<GameText>();
            label.transform.SetParent(parent, false);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = anchor;
            label.rectTransform.anchoredPosition = position;
            label.rectTransform.sizeDelta = size;
            label.font = source.font;
            label.fontSharedMaterial = source.fontSharedMaterial;
            label.fontSize = point;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            return label;
        }

        private void HideMockResultHud()
        {
            // PresentationMode includes observers and arena replays, while Tower replays stay on the legacy HUD policy.
            if (online.PresentationMode != OnlineBattleMode.MockArena || mockCombatHudStates.Count != 0) return;
            var groups = new[] { "Active Unit", "Combat Readiness", "Unit Status" }
                .Select(name => hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path(name))?.gameObject).ToArray();
            if (groups.Any(group => !group)) throw new InvalidOperationException("The Mock combat HUD owners are incomplete.");
            foreach (var group in groups)
            {
                mockCombatHudStates.Add(group, group.activeSelf);
                // Hide their parents: marker/portrait animation may still update individual child visibility.
                group.SetActive(false);
            }
        }

        // 按当前模式展示联机终局，结算确认直接返回原入口。无参数，返回 void。
        private void ShowOnlineResult()
        {
            if (panelOpen && Snapshot.Outcome != BattleOutcome.InProgress &&
                online?.Mode is OnlineBattleMode.Dungeon or OnlineBattleMode.Tower)
                binder.CloseBattlePanels();
            if(online?.PresentationMode==OnlineBattleMode.Dungeon)
            {
                if(online.Mode==OnlineBattleMode.Dungeon)
                {
                    if(!dungeonClearPresented && Snapshot.Outcome!=BattleOutcome.InProgress && !Busy && !entering && waveTransition!=null)
                    {
                        rankVisible=rankRequested && RankBeforeClear?.Invoke(true)==true;
                        if(rankVisible)return;
                        // Release any non-blocking afterglow before the battle graph stops ticking.
                        skillPresentation.EndAction();
                        dungeonClearPresented=true;
                        if(Snapshot.Outcome==BattleOutcome.AllyVictory)waveTransition.BeginClear(()=>{});
                        else waveTransition.BeginDefeat(()=>{});
                        BattleOnlineLaunch.HoldDungeonClear(Snapshot.BattleId,waveTransition.ReleaseClear,waveTransition.FadeEmblem);
                        return;
                    }
                    // The authoritative terminal snapshot can precede the last
                    // attack and CLEAR. Only the completed presentation restores
                    // travel/result light; CanAct and pause never choose this phase.
                    if(Snapshot.Outcome!=BattleOutcome.InProgress&&!Busy&&!entering&&waveTransition?.HoldingClear!=true)dungeonStage?.SetCombatPhase(false);
                    BattleOnlineLaunch.NotifyDungeonFinished(Snapshot,Busy||entering);
                }
                else if(Snapshot.Outcome!=BattleOutcome.InProgress&&!Busy&&!entering)dungeonStage?.SetCombatPhase(false);
                return;
            }
            if(online==null||online.Mode==OnlineBattleMode.ArtifactTrial||Snapshot.Outcome==BattleOutcome.InProgress)return;
            if(online.IsSpectator||online.Mode==OnlineBattleMode.MockArena&&Snapshot.Outcome==BattleOutcome.AllyVictory)
                mockResultPanel??=new MockResultBinder(hud.transform,onlineAssets,onlineCopy,Snapshot,online.Players,binder.LeaveOnlineBattle);
            else resultPanel??=new BattleResultBinder(hud.transform,onlineAssets,onlineCopy,Snapshot,sprites,binder.LeaveOnlineBattle);
            HideMockResultHud();
        }

        private void RestoreMockResultHud()
        {
            foreach (var state in mockCombatHudStates)
                if (state.Key) state.Key.SetActive(state.Value);
            mockCombatHudStates.Clear();
        }

        /// <summary>无参数。退出战斗演示时取消加载，清理待播事件并释放场景资源。</summary>
        /// <returns>void，无返回值。</returns>
        public void Dispose()
        {
            entrySkillLifetime?.Cancel();
            var pending = entrySkillSteps?.Current;
            if (pending != null)
                _ = pending.ContinueWith(task => { _ = task.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            entrySkillSteps?.Dispose();
            entrySkillSteps = null;
            entrySkillLifetime?.Dispose();
            entrySkills?.Clear();
            if(online?.Mode==OnlineBattleMode.Dungeon)BattleOnlineLaunch.ClearDungeon(Snapshot.BattleId);
            dungeonHudCover?.Dispose();
            if(waveTransition!=null)waveTransition.Travel=null;
            waveHud?.Dispose();
            dungeonAutoSkills?.Dispose();
            dungeonSpeed?.Dispose();
            ObserveActiveView(null);
            activeResource.Dispose();
            waveTransition?.Dispose();
            RestoreDungeonArrival();
            bossHud?.Dispose();
            RestoreMockResultHud();
            CloseInspection();
            inspection?.Dispose();
            foreach (var hold in skillHolds)
                if (hold) hold.Held = null;
            playback.Clear();
            pendingFeedback.Clear();
            revivalBenefits.Clear();
            EndRevival();
            pendingAbsorption = null;
            skillPresentation.Dispose();
            foreach (var tail in recoveryStages) tail.Stage.Dispose();
            recoveryStages.Clear();
            foreach (var view in views.Values) view.Actor.SetPaused(false);
            voice.Dispose();
            turnHud.Dispose();
            soulGauge.Dispose();
            opponentSouls?.Dispose();
            turnEntryEffects.Dispose();
            turnFocus.Dispose();
            actionFeedback.Dispose();
            foreach (var view in views.Values) view.Restore();
            skillBanner.Dispose();
            onlineHud?.Dispose();
            resultPanel?.Dispose();
            mockResultPanel?.Dispose();
            frenzyScope?.Dispose();
            RemoveOwnedObject(banner ? banner.gameObject : null);
            restore();
        }

        private static void RemoveOwnedObject(GameObject item)
        {
            if (!item) return;
            item.SetActive(false);
            item.transform.SetParent(null, false);
            UnityEngine.Object.Destroy(item);
        }

        private sealed class View
        {
            private readonly Transform slot;
            private readonly GameObject marker;
            private readonly CanvasGroup markerGroup;
            private readonly float originalMarkerAlpha;
            private readonly Image elementBadge;
            private readonly BattleUnitStatusPresentation status;
            private readonly int resourceMaximum;
            private readonly BattleUnitPresentationProfile profile;
            private readonly TextAsset deathParticles;
            private readonly IReadOnlyDictionary<string, Texture2D> deathTextures;
            private BattleDeathPresentation death;
            private bool warnedAnchor, deathStarted, showingDefeatWords;
            private Vector3 defeatWordAnchor;
            private Bounds defeatTargetBounds;
            private bool shown = true;
            private long presentedHealth;
            private long presentedShield;
            private int maximumHealth;
            private readonly BattleStatusIcons statusIcons;
            private readonly BattleEffectWords effectWords;
            private readonly BattleStatusSkeletonEffect shieldAura, invincibleAura, stunStars, sleepSymbols, provokeMark, frostbite;
            private bool stunned, sleeping;
            private bool invincible;
            private readonly BattleUnitLevelBadge levelBadge;
            private readonly BattleTargetBadge targetBadge;
            private readonly Vector2 targetBadgeOffset;
            private bool targetDimmed;
            private Renderer dimmedRenderer;
            private MaterialPropertyBlock targetBlock;
            private float undimmedBrightness;
            private Vector3 defeatStatusAnchor;
            private const float TargetShade = .24f;
            private static readonly int BodyBrightness = Shader.PropertyToID("_PresentationBrightness");
            private BattleStealthMist stealthMist;
            private bool stealthed;

            public View(Transform slot, BattlePreviewActor actor, GameObject marker, Camera camera, BattleUnitPresentationProfile profile,
                TextAsset deathParticles, IReadOnlyDictionary<string, Texture2D> deathTextures, BattleStatusArt statusArt,
                BattleStatusSkeletonEffect.Definition auraDefinition, BattleStatusSkeletonEffect.Definition invincibleDefinition,
                BattleStatusSkeletonEffect.Definition stunDefinition, BattleStatusSkeletonEffect.Definition sleepDefinition,
                BattleStatusSkeletonEffect.Definition provokeDefinition, BattleStatusSkeletonEffect.Definition frostbiteDefinition,
                Sprite element, BattleResourceSnapshot resource, TMP_FontAsset fallbackWordFont,
                Action<BattleStatusSnapshot, Image> inspectStatus, UnityEngine.Events.UnityAction targetClick)
            {
                this.slot = slot;
                this.marker = marker;
                markerGroup = marker.GetComponent<CanvasGroup>();
                if (!markerGroup) markerGroup = marker.AddComponent<CanvasGroup>();
                originalMarkerAlpha = markerGroup.alpha;
                Actor = actor;
                Health = marker.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("HP")).GetComponent<Image>();
                elementBadge = marker.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Element")).GetComponent<Image>();
                FeedbackAnchor = (RectTransform)marker.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Frame"));
                this.profile = profile;
                this.deathParticles = deathParticles;
                this.deathTextures = deathTextures;
                status = new BattleUnitStatusPresentation((RectTransform)marker.transform, Health, Actor.transform,
                    StatusAnchor, camera, profile ? profile.HealthDivider : null,
                    profile ? profile.HealthSections : 10);
                resourceMaximum = resource?.Maximum ?? 0;
                PresentedResource = resource?.Amount ?? 0;
                if (profile && resourceMaximum > 0)
                {
                    bool focus = resource.Kind == BattleResourceKind.Focus;
                    status.ConfigureResource(profile.ResourceFrame, focus ? profile.FocusFill : profile.FightingSpiritFill,
                        profile.HealthDivider, focus ? Mathf.Min(resourceMaximum, 10) : 5);
                    SetResource(PresentedResource);
                }
                statusIcons = new BattleStatusIcons(FeedbackAnchor, statusArt,
                    profile ? profile.StatusIconsPerRow : BattleStatusIcons.MaximumColumns, inspectStatus);
                shieldAura = new BattleStatusSkeletonEffect(auraDefinition, Actor.PresentationShadow, Actor.PresentationRenderer);
                invincibleAura = new BattleStatusSkeletonEffect(invincibleDefinition, Actor.PresentationShadow,
                    Actor.PresentationRenderer, "Battle invincibility aura");
                stunStars = new BattleStatusSkeletonEffect(stunDefinition, null, Actor.PresentationRenderer, "Battle stun stars");
                sleepSymbols = new BattleStatusSkeletonEffect(sleepDefinition, null, Actor.PresentationRenderer, "Battle sleep symbols");
                provokeMark = new BattleStatusSkeletonEffect(provokeDefinition, null, Actor.PresentationRenderer, "ProvokeMark");
                frostbite = new BattleStatusSkeletonEffect(frostbiteDefinition, null, Actor.PresentationRenderer, "Battle frostbite application");
                if (element) elementBadge.sprite = element;
                if (profile)
                {
                    status.SetShieldSprite(profile.Shield);
                    status.AnchorOffset = profile.StatusOffset;
                    status.DamageSeconds = profile.DamageSeconds; status.HealSeconds = profile.HealSeconds;
                    status.TrailDelaySeconds = profile.TrailDelaySeconds; status.TrailSeconds = profile.TrailSeconds;
                }
                var level = (RectTransform)marker.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Level"));
                levelBadge = new BattleUnitLevelBadge(level.GetComponent<Image>(), profile ? profile.LevelFont : null);
                targetBadgeOffset = level.anchoredPosition + new Vector2(-42f, 0f);
                var targetBadgeSize = new Vector2(52f, 48f);
                // Preserve the digit offset from the original 40×39 hud_order badge artwork.
                var digitOffset = new Vector2(-2f, 4f) * Mathf.Min(targetBadgeSize.x / 40f, targetBadgeSize.y / 39f);
                targetBadge = new BattleTargetBadge((RectTransform)marker.transform, targetBadgeOffset,
                    targetBadgeSize, profile.LevelFont, targetClick, digitOffset);
                var wordFont = profile && profile.EffectWordFont ? profile.EffectWordFont : fallbackWordFont;
                effectWords = new BattleEffectWords((RectTransform)marker.transform, wordFont,
                    profile ? profile.EffectWordOutline : null);
                try { PrepareDeath(); }
                catch
                {
                    effectWords.Dispose();
                    shieldAura.Dispose(); invincibleAura.Dispose(); stunStars.Dispose(); sleepSymbols.Dispose(); provokeMark.Dispose(); frostbite.Dispose(); statusIcons.Dispose(); status.Dispose(); levelBadge.Dispose();
                    throw;
                }
            }
            public BattlePreviewActor Actor { get; }
            public Image Health { get; }
            internal event Action<long, int> HealthChanged;
            internal event Action<int> ResourceChanged;
            internal long PresentedHealth => Math.Max(0L, presentedHealth);
            internal float PresentedLossEnd => status.LossEnd;
            internal int PresentedMaximumHealth => Math.Max(0, maximumHealth);
            internal float PresentedHealthTrack => status.EffectiveTrack;
            public RectTransform FeedbackAnchor { get; }
            public Vector3 Center => Actor.Bounds.center;
            public bool Contains(Ray ray, bool allowInactive = false) =>
                slot.gameObject.activeInHierarchy && !deathStarted ? Actor.Bounds.IntersectRay(ray)
                    : allowInactive && deathStarted && defeatTargetBounds.IntersectRay(ray);

            public bool IsDying => death?.IsRunning == true;
            public bool DeathStarted => deathStarted;
            internal bool IsPresent => shown && !deathStarted;
            public bool BlocksNextAction => deathStarted && death != null && !death.BodyComplete;
            public bool BlocksResult => deathStarted && death != null && !death.ReadyForResult;
            internal void SetBossMarkerHidden(bool value)
            {
                if (status.UsesBossHeader == value) return;
                status.UsesBossHeader = value;
                effectWords.SetDetached(value || showingDefeatWords);
            }

            private Vector3 StatusAnchor()
            {
                if (deathStarted) return defeatStatusAnchor;
                string anchor = profile && !string.IsNullOrWhiteSpace(profile.StatusAnchor) ? profile.StatusAnchor : "top";
                if (Actor.TryGetPresentationAnchor(anchor, out var world)) return world;
                if (!warnedAnchor) { warnedAnchor = true; Debug.LogWarning("Missing status anchor '" + anchor + "' on " + Actor.name + ". Configure the presentation profile; using actor origin."); }
                return Actor.transform.position;
            }
            public void LateTick(Camera camera)
            {
                var body = Actor.PresentationRenderer;
                UpdateStatusVisibility(body);
                SyncTargetDimming(body);
                if (marker.activeInHierarchy || targetBadge.IsShown && deathStarted ||
                    (status.UsesBossHeader || showingDefeatWords) && effectWords.ActiveLayer && effectWords.ActiveLayer.gameObject.activeInHierarchy)
                {
                    status.ScaleAnchor = body ? body.transform : Actor.transform;
                    status.ModelScale = body ? Actor.BattleDisplayScale : 1f;
                    status.LateTick(camera);
                    if (effectWords.ActiveLayer)
                    {
                        // Wide weapons and capes skew the mesh bounds away from the torso.
                        var torso = showingDefeatWords ? defeatWordAnchor :
                            Actor.TryGetPresentationAnchor("target", out var anchor) ? anchor : Actor.Bounds.center;
                        status.PlaceCaptions(effectWords.ActiveLayer, camera.WorldToScreenPoint(torso));
                    }
                    if (deathStarted && targetBadge.IsShown)
                    {
                        targetBadge.Root.position = marker.transform.TransformPoint(targetBadgeOffset);
                        targetBadge.Root.localScale = marker.transform.localScale;
                    }
                }
                SyncStatusEffects(0f);
            }
            private void UpdateStatusVisibility(Renderer body)
            {
                // Source layouts own body masking. Read the current skeleton, never last-frame
                // Renderer.isVisible or the presence of auxiliary particles/shadows.
                bool keepMarker = deathStarted ? death.StatusOpacity > 0f : shown;
                bool bodyVisible = keepMarker && BattlePreviewActor.IsBodyVisible(body);
                if (showingDefeatWords)
                    effectWords.ShowDetachedLayer(!deathStarted || death.BodyComplete || BattlePreviewActor.IsBodyVisible(body));
                else if (status.UsesBossHeader) effectWords.ShowDetachedLayer(bodyVisible && effectWords.ActiveLayer);
                bool visible = bodyVisible && !status.UsesBossHeader;
                if (marker.activeSelf != visible) marker.SetActive(visible);
            }
            public void TickVisual(float delta) => TickAction(delta, null);
            public void TickAction(float delta, BattleSkillPresentation stage)
            {
                status.Tick(delta);
                SyncStatusEffects(delta);
                // A terminal hit can be completely hidden by the white flash or a
                // layout. Preserve the reaction until it can be seen, never the smoke.
                if (BlocksNextAction && stage?.HidesDefeatPose(Actor) == true) return;
                TickDeath(delta);
            }
            // delta 为演出秒数，frame、remaining 为当前帧与胜利徽标的剩余秒数。返回 void。
            // 仅在胜利遮罩下把残留烟尘的尾段压进剩余时间，不改变死亡姿势、过波或战斗逻辑。
            public void TickDeath(float delta, float frame = 0f, float remaining = float.PositiveInfinity)
            {
                if (death?.IsRunning != true) return;
                if (death.BodyComplete && remaining < float.PositiveInfinity && frame > 0f)
                {
                    float portion = frame >= remaining ? 1f : frame / remaining;
                    delta = Mathf.Max(delta, death.RemainingSeconds * portion);
                }
                Actor.TickDefeatPose(Mathf.Min(delta, death.RemainingPoseSeconds));
                death.Tick(delta);
                markerGroup.alpha = originalMarkerAlpha * death.StatusOpacity;
                if (death.StatusOpacity <= 0f && marker.activeSelf) marker.SetActive(false);
                if (death.IsComplete) slot.gameObject.SetActive(false);
            }
            // progress 为 float 金光层播放比例。返回 void，先起光，再显示血条，白光收窄时人物渐显。
            public void SetRevivalProgress(float progress)
            {
                float opacity = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.16f, .33f, progress));
                if (markerGroup) markerGroup.alpha = originalMarkerAlpha * opacity;
                if (opacity >= 1f) SetDefeatProjection(false);
                death?.SetRevivalProgress(progress);
            }

            private void PrepareDeath()
            {
                death = new BattleDeathPresentation(Actor.transform, deathParticles,
                    deathTextures, Actor.PresentationShadow ? Actor.PresentationShadow.GetComponent<Renderer>() : null, Actor.PresentationRenderer);
                try { if (profile) death.ConfigureTimings(profile.DeathDarkenSeconds, profile.DeathHoldSeconds, profile.DeathFadeSeconds); }
                catch { death.Dispose(); death = null; throw; }
            }
            public void UpdateTargetSelection(Sprite art, int rank, bool dimmed)
            {
                targetBadge.Show(art, rank);
                var parent = targetBadge.IsShown && deathStarted ? marker.transform.parent : marker.transform;
                if (targetBadge.Root.parent != parent)
                {
                    targetBadge.Root.SetParent(parent, false);
                    targetBadge.Root.anchoredPosition = targetBadgeOffset;
                    if (parent == marker.transform) targetBadge.Root.localScale = Vector3.one;
                }
                targetDimmed = dimmed;
                SyncTargetDimming(Actor.PresentationRenderer);
            }

            private void SyncTargetDimming(Renderer body)
            {
                var next = targetDimmed && !deathStarted ? body : null;
                if (next == dimmedRenderer) return;

                if (dimmedRenderer)
                {
                    dimmedRenderer.GetPropertyBlock(targetBlock);
                    if (Mathf.Approximately(targetBlock.GetFloat(BodyBrightness), undimmedBrightness * TargetShade))
                    {
                        targetBlock.SetFloat(BodyBrightness, undimmedBrightness);
                        dimmedRenderer.SetPropertyBlock(targetBlock);
                    }
                }
                dimmedRenderer = next;
                if (!next) return;

                targetBlock ??= new MaterialPropertyBlock();
                next.GetPropertyBlock(targetBlock);
                undimmedBrightness = targetBlock.HasFloat(BodyBrightness) ? targetBlock.GetFloat(BodyBrightness) : 1f;
                targetBlock.SetFloat(BodyBrightness, undimmedBrightness * TargetShade);
                next.SetPropertyBlock(targetBlock);
            }

            // 无参数，返回 void。在阵亡姿态开始时收起本条生命的状态，供后续复活技能安全地预激活骨骼。
            public void BeginDeath()
            {
                if (deathStarted) return;
                UpdateTargetSelection(null, 0, false);
                defeatStatusAnchor = StatusAnchor();
                defeatTargetBounds = Actor.Bounds;
                defeatTargetBounds.Expand(new Vector3(0.25f, 0.25f, 0.5f));
                deathStarted = true;
                effectWords.Clear();
                ClearLifeStatuses();
                // A form change or replay seek can replace the original renderer.
                if (death?.OwnsBody(Actor.PresentationRenderer) != true)
                {
                    death?.Dispose();
                    PrepareDeath();
                }
                Actor.BeginDefeatPose();
                Actor.SetPaused(true);
                death.Begin();
            }
            private Renderer hiddenRevivalBody;

            public void PrepareRevivalTarget()
            {
                if (slot.gameObject.activeSelf) return;
                // The skill can address the old target's bones without showing its newly loaded idle pose.
                slot.gameObject.SetActive(true);
                var body = Actor.PresentationRenderer;
                if (body && !body.forceRenderingOff)
                {
                    hiddenRevivalBody = body;
                    body.forceRenderingOff = true;
                    Actor.SyncModelVisibility();
                }
            }

            private void ReleaseRevivalTarget()
            {
                if (hiddenRevivalBody)
                {
                    hiddenRevivalBody.forceRenderingOff = false;
                    Actor.SyncModelVisibility();
                }
                hiddenRevivalBody = null;
            }

            // value 是 bool，指示角色是否存活可见。返回 void，未播完的阵亡提示等复活血条完全显现再接回。
            public void Show(bool value)
            {
                ReleaseRevivalTarget();
                shown = value;
                bool resurrecting = value && deathStarted;
                if (!value && !showingDefeatWords) ClearWords();
                if (resurrecting)
                {
                    // A disabled slot has destroyed its skeleton renderers. Rebind only after
                    // activation, during revival preparation rather than the next fatal hit.
                    death.Dispose(); death = null; deathStarted = false;
                }
                if (value || !IsDying) slot.gameObject.SetActive(value);
                if (resurrecting)
                {
                    Actor.EndDefeatPose();
                    Actor.SetPaused(false);
                    markerGroup.alpha = originalMarkerAlpha;
                }
                if(value&&death==null)PrepareDeath();
                UpdateStatusVisibility(Actor.PresentationRenderer);
            }

            // text 为 string 提示，icon 为可选 Sprite，artifact 为 bool 神器触发标记。返回 void，阵亡后仅允许神器提示。
            public void ShowEffectWord(string text, Sprite icon = null, bool artifact = false)
            {
                if (deathStarted && artifact) SetDefeatProjection(true);
                else if (!shown || deathStarted) return;
                effectWords.Show(text, icon, artifact);
            }

            // text 为被动技能名称。只在施法者身上显示一次短提示，保留顶部技能横幅。
            public void ShowSkillActivation(string text)
            {
                if (shown && !deathStarted) effectWords.ShowActivation(text);
            }

            // detached 是 bool，表示提示是否跟随阵亡坐标而非血条。返回 void，切换投影不重置浮字寿命。
            private void SetDefeatProjection(bool detached)
            {
                if (showingDefeatWords == detached) return;
                showingDefeatWords = detached;
                if (detached)
                    defeatWordAnchor = Actor.TryGetPresentationAnchor("target", out var anchor) ? anchor : defeatTargetBounds.center;
                effectWords.SetDetached(detached || status.UsesBossHeader);
            }

            // extinction 为可空 string 灭亡文案，blocked 为 string 禁止复活文案。返回 void，复用本角色的浮字队列。
            public void ShowDefeatWords(string extinction, string blocked)
            {
                if (!deathStarted) return;
                SetDefeatProjection(true);
                if (extinction != null) effectWords.Show(extinction, null, false);
                effectWords.Show(blocked, null, false);
            }

            public void TickEffectWords(float delta)
            {
                effectWords.Tick(delta);
                if (showingDefeatWords && !effectWords.ActiveLayer) ClearWords();
            }

            // 无参数，返回 void。清空提示并恢复本角色默认投影层。
            private void ClearWords()
            {
                effectWords.Clear();
                SetDefeatProjection(false);
            }

            public void ClearTransientFeedback()
            {
                ClearWords();
                frostbite.StopOneShot();
            }

            public void RestoreReplayState(bool alive)
            {
                ReleaseRevivalTarget();
                ClearTransientFeedback();
                Actor.SetTurnReady(false);
                if(!alive)
                {
                    death?.Dispose();death=null;
                    if(deathStarted)
                    {
                        deathStarted=false;
                        Actor.EndDefeatPose();
                        markerGroup.alpha=originalMarkerAlpha;
                    }
                }
                Actor.PlayBattleIdle();
            }

            // loss 为 int 本段扣血，maximum 为 int 当前上限，lastHit 为 bool 是否末段。返回 void，在实际命中时刷新两处生命条。
            public void ApplyDamageHit(int loss, int maximum, bool lastHit)
            {
                presentedHealth = Math.Max(0L, presentedHealth - loss);
                maximumHealth = maximum;
                // Once HP is exposed, a depleted ward should not cover the new red segment.
                if (loss > 0 && presentedShield == 0) status.UpdateShield(0, maximum, true);
                status.ApplyDamageHit(presentedHealth, maximum, lastHit);
                HealthChanged?.Invoke(PresentedHealth, PresentedMaximumHealth);
            }

            /// <summary>从同一时点的单位快照同步存活、生命上限、当前生命、状态和资源。</summary>
            /// <param name="state">该视图对应的入场或全量刷新快照。</param>
            /// <returns>void，无返回值，不参与战斗结算。</returns>
            internal void PresentSnapshot(BattleUnitSnapshot state)
            {
                Show(state.IsAlive);
                SetHealthCapacity(state.Stats.MaxHealth, state.MaximumHealth);
                SetHealth(state.CurrentHealth, state.MaximumHealth);
                RefreshStatuses(state);
            }

            // original 为 int 初始生命上限，effective 为 int 当前生效上限。返回 void，同步伤口导致的截断。
            public void SetHealthCapacity(int original, int effective)
            {
                maximumHealth = effective;
                presentedHealth = Math.Min(presentedHealth, effective);
                status.SetHealthCapacity(original, effective);
                HealthChanged?.Invoke(PresentedHealth, PresentedMaximumHealth);
            }

            public void AdjustHealth(int delta, int maximum) => SetHealth(presentedHealth + delta, maximum);

            // health 为 long 表现生命，maximum 为 int 当前上限。返回 void，同步治疗、消耗、复活或全量校正。
            public void SetHealth(long health, int maximum) => PresentHealth(health, maximum, false);

            // health 为 long 本次生命，maximum 为 int 上限，immediate 为 bool 是否立即对齐前后两条血量。返回 void。
            private void PresentHealth(long health, int maximum, bool immediate)
            {
                presentedHealth = health;
                maximumHealth = maximum;
                status.UpdateHealth(health, maximum, immediate);
                HealthChanged?.Invoke(PresentedHealth, PresentedMaximumHealth);
            }

            public void CopyPresentedStatuses(List<BattleStatusSnapshot> target)=>statusIcons.CopyPresentedTo(target);

            // health 为 long 复活生命，maximum 为 int 当前上限。返回 void，清除上一条生命的状态和伤害残影。
            // 不能直接读回合末快照，否则复活后新获得的护盾等也会提前出现。
            public void RestoreRevival(long health, int maximum)
            {
                ClearLifeStatuses();
                Show(true);
                PresentHealth(health, maximum, true);
            }

            // 无参数，返回 void。同步清除头顶图标与角色身上的持续特效，避免复用显示节点时闪现旧状态。
            private void ClearLifeStatuses()
            {
                statusIcons.Reconcile(Array.Empty<BattleStatusSnapshot>());
                SetControlStates(false, false);
                SetStealth(false);
                invincible = false;
                SetShield(0);
            }

            public void RefreshStatuses(BattleUnitSnapshot state)
            {
                Actor.ReconcileForm(state);
                levelBadge.Show(state.Level);
                statusIcons.Reconcile(state.IsAlive ? state.Statuses : Array.Empty<BattleStatusSnapshot>());
                SetControlStates(state.IsAlive && state.GetStatus(BattleStatusKind.Stun) != null,
                    state.IsAlive && state.GetStatus(BattleStatusKind.Sleep) != null);
                SetStealth(state.IsAlive && state.GetStatus(BattleStatusKind.Stealth) != null);
                invincible = state.IsAlive && state.GetStatus(BattleStatusKind.Invincible) != null;
                SetShield(state.IsAlive ? state.Barrier : 0);
                if (state.Resource != null) SetResource(state.Resource.Amount);
            }

            public int PresentedResource { get; private set; }
            // amount 为 int 角色资源绝对值。返回 void，向当前头像传递与头顶相同的合法值。
            public void SetResource(int amount)
            {
                PresentedResource = Mathf.Clamp(amount, 0, resourceMaximum);
                status.UpdateResource(PresentedResource, resourceMaximum);
                ResourceChanged?.Invoke(PresentedResource);
            }

            public void ApplyStatus(BattleStatusSnapshot effect)
            {
                if (effect.Kind == BattleStatusKind.Barrier)
                {
                    SetShield(effect.Strength);
                    if (presentedShield == 0)
                    {
                        statusIcons.Remove(effect.Kind);
                        return;
                    }
                }
                if (effect.Kind == BattleStatusKind.Frostbite && shown && !deathStarted &&
                    Actor.TryGetSkeletonAnchor("target", out var applicationAnchor))
                    frostbite.StartOneShot(Actor.PresentationRenderer, applicationAnchor);
                statusIcons.Apply(effect);
                UpdateControlStatus(effect.Kind, true);
                if (effect.Kind == BattleStatusKind.Stealth) SetStealth(true);
                if (effect.Kind == BattleStatusKind.Invincible) { invincible = true; SyncStatusEffects(0f); }
            }

            public void UpdateStatusDuration(BattleStatusSnapshot effect)
            {
                if (effect != null) statusIcons.UpdateDuration(effect);
            }

            public void RemoveStatus(BattleStatusKind kind)
            {
                if (kind == BattleStatusKind.Barrier) SetShield(0);
                statusIcons.Remove(kind);
                UpdateControlStatus(kind, false);
                if (kind == BattleStatusKind.Stealth) SetStealth(false);
                if (kind == BattleStatusKind.Invincible) { invincible = false; SyncStatusEffects(0f); }
            }

            public void RemoveStatusInstance(BattleStatusSnapshot effect)
            {
                if (effect.InstanceId == 0) RemoveStatus(effect.Kind);
                else
                {
                    statusIcons.Remove(effect.Kind, effect.InstanceId);
                    if (effect.Kind == BattleStatusKind.Barrier) SetShield(0);
                    if (effect.Kind == BattleStatusKind.Invincible) { invincible = false; SyncStatusEffects(0f); }
                    UpdateControlStatus(effect.Kind, false);
                    if (effect.Kind == BattleStatusKind.Stealth) SetStealth(false);
                }
            }

            private void UpdateControlStatus(BattleStatusKind kind, bool active)
            {
                if (kind == BattleStatusKind.Stun) SetControlStates(active, sleeping);
                else if (kind == BattleStatusKind.Sleep) SetControlStates(stunned, active);
                else if (kind is BattleStatusKind.Provoke or BattleStatusKind.RedirectedProvoke) SyncStatusEffects(0f);
            }

            private void SetControlStates(bool stun, bool sleep)
            {
                if (stunned == stun && sleeping == sleep) return;
                stunned = stun;
                sleeping = sleep;
                Actor.SetActionBlocked(stun || sleep);
                SyncStatusEffects(0f);
            }

            private void SetStealth(bool active)
            {
                stealthed = active && !deathStarted;
                if (stealthed) SyncStatusEffects(0f);
                else stealthMist?.Stop();
            }

            public void AbsorbShield(int amount)
            {
                SetShield(Math.Max(0L, presentedShield - amount));
                if (presentedShield == 0) statusIcons.Remove(BattleStatusKind.Barrier);
            }

            private void SetShield(long amount)
            {
                presentedShield = amount;
                status.UpdateShield(amount, maximumHealth, false);
                SyncStatusEffects(0f);
            }

            private void SyncStatusEffects(float delta)
            {
                bool shielded = shown && !deathStarted && presentedShield > 0;
                bool protectedFromDamage = shown && !deathStarted && invincible;
                Vector2? anchor = (shielded || protectedFromDamage || stealthed) && Actor.TryGetSkeletonAnchor("shadow", out var position)
                    ? position : (Vector2?)null;
                var body = Actor.PresentationRenderer;
                shieldAura.Sync(body, shielded, delta, anchor);
                invincibleAura.Sync(body, protectedFromDamage, delta, anchor);
                if (stealthMist != null && !stealthMist.BelongsTo(body))
                {
                    stealthMist.Dispose();
                    stealthMist = null;
                }
                if (stealthed && profile && profile.StealthParticles)
                {
                    bool visible = shown && !deathStarted && BattlePreviewActor.IsBodyVisible(body);
                    if (visible) stealthMist ??= new BattleStealthMist(profile, body);
                    stealthMist?.Sync(body, visible, anchor ?? Vector2.zero, delta);
                }
                // 头顶状态跟随当前骨骼。挑衅只控制标记，不会让角色失去行动能力。
                bool provoked = statusIcons.IsProvoked;
                Vector2? head = shown && !deathStarted && (stunned || sleeping || provoked) && Actor.TryGetSkeletonAnchor("top", out var top)
                    ? top : (Vector2?)null;
                stunStars.Sync(body, stunned && head.HasValue, delta, head);
                sleepSymbols.Sync(body, sleeping && head.HasValue, delta, head);
                provokeMark.Sync(body, provoked && head.HasValue, delta, head);
                if (frostbite.IsPlaying)
                {
                    bool present = shown && !deathStarted;
                    Vector2? target = present && Actor.TryGetSkeletonAnchor("target", out var bone) ? bone : (Vector2?)null;
                    frostbite.TickOneShot(body, present, delta, target);
                }
            }

            public void Restore()
            {
                ReleaseRevivalTarget();
                stealthMist?.Dispose();
                stealthMist = null;
                death?.Dispose();
                death = null;
                Actor.SetTurnReady(false);
                Actor.SetActionBlocked(false);
                if (deathStarted)
                {
                    Actor.EndDefeatPose();
                    Actor.SetPaused(false);
                    deathStarted = false;
                }
                status.Dispose();
                shieldAura.Dispose();
                invincibleAura.Dispose();
                stunStars.Dispose();
                sleepSymbols.Dispose(); provokeMark.Dispose(); frostbite.Dispose();
                statusIcons.Dispose();
                effectWords.Dispose();
                UpdateTargetSelection(null, 0, false);
                targetBadge.RemoveClick();
                levelBadge.Dispose();
                if (slot) slot.gameObject.SetActive(true);
                RemoveOwnedObject(marker);
            }
        }

    }
}
