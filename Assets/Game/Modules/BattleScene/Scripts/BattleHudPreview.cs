using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using Unity.Profiling;

namespace AstralOath.Client.BattleScene
{
    // Scene-only host. BattleHud.prefab contains no feature-specific MonoBehaviour.
    [DisallowMultipleComponent, RequireComponent(typeof(Canvas))]
    public sealed class BattleHudPreview : MonoBehaviour
    {
        [Serializable]
        internal sealed class SpineEffect
        {
            public TextAsset skeleton;
            public TextAsset atlas;
            public Texture2D page;
            private SkeletonPlayerSource preparedResult;

            internal async Task PrepareResultAsync(BindingScope owner)
            {
                owner.Token.ThrowIfCancellationRequested();
                // Victory and defeat share one large export. Parse at unit scale on
                // the worker and scale only the fresh player for each result panel.
                var source = CreateSource(1f);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(owner.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                await new SkeletonPlayerFactory().PrepareAsync(source, timeout.Token);
                timeout.Token.ThrowIfCancellationRequested();
                preparedResult = source;
                owner.Add(() => { if (ReferenceEquals(preparedResult, source)) preparedResult = null; });
            }

            internal SkeletonPlayerSource CreateSource(float scale)
            {
                var pages = new Dictionary<string, Texture2D>(StringComparer.Ordinal) { { SourceAssetKey.Of(page) + ".sct", page } };
                return new SkeletonPlayerSource(skeleton.text, atlas.text, pages, premultipliedAlpha: true, scale: scale);
            }

            internal ISkeletonPlayer Create(Transform anchor, string name, float scale, int sortingOrder)
            {
                var source = preparedResult ?? CreateSource(scale);
                var player = new SkeletonPlayerFactory().Create(source, anchor);
                if (preparedResult != null) player.Root.transform.localScale = Vector3.one * scale;
                player.Root.name = global::AstralOath.Client.Core.NodeLabel.Format(name);
                var renderer = player.Root.GetComponent<MeshRenderer>();
                var canvas = anchor.GetComponentInParent<Canvas>();
                renderer.sortingLayerID = canvas.sortingLayerID;
                renderer.sortingOrder = sortingOrder;
                player.Root.SetActive(false);
                return player;
            }
        }

        [SerializeField] private BindingMap hud;
        [SerializeField] private GameObject inspectionPrefab;
        [SerializeField] private GameObject confirmPrefab;
        [SerializeField] private bool autoStartBattle = true;
        [SerializeField] private Sprite burnPressed;
        [SerializeField] private Sprite cancelNormal;
        [SerializeField] private Sprite cancelPressed;
        [SerializeField] private SpineEffect burnButton;
        [SerializeField] private SpineEffect skillSelection;
        [SerializeField] private SpineEffect burnIntro;
        [SerializeField] private SpineEffect soulUse;
        [SerializeField] private SpineEffect soulDisplay;
        [SerializeField] private SpineEffect soulConsume;
        [SerializeField] private BattleSoulFlights.Art soulGain;
        [SerializeField] private SpineEffect readyDust;
        [SerializeField] private TextAsset[] particles;
        [SerializeField] private Texture2D[] particleTextures;
        [SerializeField] private TextAsset battleCatalog;
        [SerializeField] private TextAsset artifactCatalog;
        [SerializeField] private BattleMonsterAssets monsters;
        [SerializeField] private DungeonWaveArt waveArt;
        [SerializeField] private TMP_FontAsset battleDamageFont;
        [SerializeField] private TextAsset rosterIndex;
        [SerializeField] private TextAsset[] battleGraphs;
        [SerializeField] private TextAsset skillTimelineOverrides;
        [SerializeField] private Sprite[] battleSprites;
        [SerializeField] private BattleSkillPresentationAsset[] skillAssets;
        [SerializeField] private TextAsset audioCatalog;
        [SerializeField] private TextAsset[] audioBanks;
        [SerializeField] private TextAsset impactBank;
        [SerializeField] private GameObject stageBackground;
        [Serializable]
        internal sealed class ModelForm
        {
            public string status;
            public string skin;
            public string[] graphs;
            public BattleSkillPresentationAsset skeleton;
            [NonSerialized] internal BattlePreviewActor.SharedSource prepared;
            [NonSerialized] internal BattleSkeletonMetadata metadata;
        }

        [Serializable]
        private sealed class HeroModel
        {
            public string id;
            public string label;
            public string skin;
            public BattleSkillPresentationAsset skeleton;
            public ModelForm[] forms;
        }

        public const int StandardSoulCapacity = BattleFlowRules.StandardMaximumSoul;

        public static IReadOnlyList<string> DefaultAllyHeroIds { get; } = Array.AsReadOnly(new[] { "c1001", "c1062", "c1005", "c1002" });
        public static IReadOnlyList<string> DefaultEnemyHeroIds { get; } = Array.AsReadOnly(new[] { "c1003", "c1004", "c1006", "c1007" });

        [SerializeField, HideInInspector] private string[] allyHeroIds;
        [SerializeField, HideInInspector] private string[] enemyHeroIds;
        [SerializeField, HideInInspector] private HeroModel[] heroModels;
        private BattleHudBinder binder;
        private BattleRosterAssets rosterAssets;
        private IAssetService rosterProvider;
        private BindingScope previewOwner;
        private Task previewTask;
        private bool previewFailed;
        private readonly HashSet<BattlePreviewActor> rosterActors = new HashSet<BattlePreviewActor>();
        private BattleSimulationPreview simulation;
        private Func<string, (string Name, Sprite Icon)> artifactCue;
        private Dictionary<string, string> artifactNames;
        private BattleOnlineSession online;
        private DungeonBattleUi dungeonUi;
        private DungeonStage dungeonStage;
        private BattleOnlineArrival arrival;
        private CanvasGroup entryHud, entryUnitStatus, entryTowerTop;
        private bool priorTowerIgnore;
        private bool ownsEntryUnitStatus, priorEntryStatusIgnore, priorEntryStatusBlocks;
        private float priorEntryStatusAlpha;
        private bool dungeonArrivalComplete;
        private GameText stageTitle;
        private BattleOnlineTransitionAssets.Copy onlineCopy;
        private readonly SemaphoreSlim modelWorkers = new SemaphoreSlim(2);
        private sealed class ModelWork : IDisposable
        {
            internal readonly string Hero;
            internal readonly BattlePreviewActor.SourceKey Key;
            internal readonly Task<BattlePreviewActor.SharedSource> Task;
            private readonly CancellationTokenSource lifetime;

            // 创建可由正式阵容接管的预热任务。host (BattleHudPreview) 持有场景和解析并发额度，hero (string) 为模板 ID，
            // key (SourceKey) 标识资源版本，model (BattleSkillPresentationAsset) 为骨骼资源，skin 和 label (string) 指皮肤及标签，
            // token (CancellationToken) 随上级取消。构造函数无返回值，Task 保存预热结果。
            internal ModelWork(BattleHudPreview host, string hero, BattlePreviewActor.SourceKey key,
                BattleSkillPresentationAsset model, string skin, string label, CancellationToken token)
            {
                Hero = hero;
                Key = key;
                lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, host.RequireRoster().Token);
                Task = BattlePreviewActor.WarmModelAsync(host.gameObject.scene, model, skin, label, host.modelWorkers,
                    lifetime.Token, onDemand: () => host.selectingRoster);
            }

            internal bool Matches(BattlePreviewActor.SourceKey key) =>
                Key.Equals(key) && !lifetime.IsCancellationRequested && !Task.IsCanceled && !Task.IsFaulted;

            public void Dispose()
            {
                if (!Task.IsCompleted) lifetime.Cancel();
                lifetime.Dispose();
            }
        }
        private readonly Dictionary<string, ModelWork> preparedModels = new Dictionary<string, ModelWork>(StringComparer.Ordinal);
        private CancellationTokenSource loadingPack;
        private string loadingHero;
        private bool selectingRoster;
        private readonly Dictionary<string,BattlePreviewActor.SharedSource> monsterModels=new Dictionary<string,BattlePreviewActor.SharedSource>(StringComparer.Ordinal);
        private string[] inspectedMonsters;
        private BattleMonsterCatalog.Data monsterRules;
        private readonly Dictionary<string,Task<BattlePreviewActor.SharedSource>> warmingMonsters=new Dictionary<string,Task<BattlePreviewActor.SharedSource>>(StringComparer.Ordinal);
        private readonly Dictionary<string,BattlePreviewActor.SharedSource> onlineModels=new Dictionary<string,BattlePreviewActor.SharedSource>(StringComparer.Ordinal);

        private static readonly ProfilerMarker StartMarker = new ProfilerMarker("Astral.Battle.Start");
        private static readonly ProfilerMarker FrameMarker = new ProfilerMarker("Astral.Battle.Frame");

        public bool AutoStartBattle { get => autoStartBattle; set => autoStartBattle = value; }
        private void OnEnable() => BattleOnlineLaunch.EnableSceneInput(gameObject.scene);

        public bool IsPaused => simulation?.IsPaused ?? false;
        public void PauseBattle() => binder?.PauseBattle();
        private ReplayBarBinder replayBar;
        internal void InstallReplayControls(GameObject prefab,ReplayBattleSession replay,Func<string,string> label)
        {
            if(online?.IsReplay!=true||simulation==null)throw new InvalidOperationException("Read-only playback must be installed before its controls.");
            replayBar=new ReplayBarBinder(hud.transform,prefab,replay,label,simulation.SetPaused,simulation.CanStepReplay,simulation.StepReplay);
            replay.Scope.Add(()=>replayBar=null);
            binder.ConfigureReplayMenu(replay,label,replayBar);
        }
        public void ResumeBattle() => binder?.ResumeBattle();
        public void RestartBattle() => StartBattle();
        public void SetArtifactCueLookup(Func<string, (string Name, Sprite Icon)> lookup) => artifactCue = lookup;

        /// <summary>优先使用当前战斗提供的图鉴。模拟战、观战和回放缺少图鉴时，首次触发才解析名称，不加载卡面。</summary>
        /// <param name="id">string，服务端神器触发事件中的神器标识。</param>
        /// <returns>值元组 (string Name, Sprite Icon)，图标可空，未收录的神器不显示猜测名称。</returns>
        private (string Name, Sprite Icon) ResolveArtifactCue(string id)
        {
            if (string.IsNullOrEmpty(id)) return default;
            (string Name, Sprite Icon) cue = artifactCue != null ? artifactCue(id) : default;
            if (!string.IsNullOrWhiteSpace(cue.Name) || !artifactCatalog) return cue;
            artifactNames ??= JsonUtility.FromJson<ArtifactCatalogData>(artifactCatalog.text).templates
                .ToDictionary(row => row.id, row => row.name, StringComparer.Ordinal);
            return artifactNames.TryGetValue(id, out var name) ? (name, cue.Icon) : default;
        }

        public BattleSnapshot SimulationSnapshot => simulation?.Snapshot;
        public int StartedSkillVoices => simulation?.StartedSkillVoices ?? 0;
        public int StartedSkillSounds => simulation?.StartedSkillSounds ?? 0;
        public int StartedHitSounds => simulation?.StartedHitSounds ?? 0;
        public bool IsPlayingSkill => simulation?.IsPlayingSkill == true;
        public bool IsPlayingAllyDeath => simulation?.IsPlayingAllyDeath == true;
        public bool IsCinematicVisible => simulation?.IsCinematicVisible ?? false;

        public void StartBattle()
        {
            if (online != null) return;
            if (previewTask != null && !previewTask.IsCompleted) return;
            if (BattleOnlineLaunch.IsStaging(gameObject.scene)) throw new InvalidOperationException("Online staging requires an explicitly bound battle provider.");
            IAssetService provider = rosterProvider;
#if UNITY_EDITOR
            provider ??= new BattlePreviewAssets(rosterIndex);
#endif
            if (provider == null)
            {
                previewFailed = true;
                throw new InvalidOperationException("Offline Player preview requires StartPreviewAsync with its package provider.");
            }
            previewTask = StartPreviewAsync(provider, CancellationToken.None);
            _ = ObservePreviewAsync(previewTask);
        }

        private async Task ObservePreviewAsync(Task pending)
        {
            try { await pending; }
            catch (OperationCanceledException) when (rosterAssets == null || rosterAssets.Token.IsCancellationRequested || previewOwner?.Token.IsCancellationRequested == true) { }
            catch (Exception error) { previewFailed = true; Debug.LogException(error, this); }
        }

        // heroId 是已锁定英雄，token 随该次选人取消。返回本页独占的预览播放器，沿用场景内的资源引用。
        internal Task<BattleSkillPreviewDefinition.PreviewAudio> PreparePickAudioAsync(string heroId, CancellationToken token) =>
            BattleSkillPreviewDefinition.PreparePickAudioAsync(audioCatalog, audioBanks, heroId, token);

        private BattleVoice.DungeonWarmup dungeonAudio;
        internal Task WarmDungeonAudioAsync(string[] ids, CancellationToken token) =>
            dungeonAudio.WarmAsync(gameObject.scene, audioCatalog, audioBanks, impactBank, ids, token);
        internal Task WarmSquadAudioAsync(string[] ids, string[] saved, CancellationToken token) =>
            dungeonAudio.WarmSquadAsync(gameObject.scene, audioCatalog, audioBanks, impactBank, ids, saved, token);

        public void BindRosterAssets(IAssetService assets, BindingScope lifetime)
        {
            if (rosterAssets != null) throw new InvalidOperationException("Battle roster provider is already bound.");
            rosterAssets = new BattleRosterAssets(assets, rosterIndex, lifetime);
            rosterProvider = assets;
            dungeonAudio = new BattleVoice.DungeonWarmup();
            lifetime.Add(dungeonAudio.Dispose);
        }

#if UNITY_EDITOR
        internal void PrepareEditorRoster(IEnumerable<string> heroIds, BindingScope owner)
        {
            if (Application.isPlaying || online != null)
                throw new InvalidOperationException("The timeline roster belongs to an isolated Edit mode preview.");
            if (rosterAssets == null) BindRosterAssets(new BattlePreviewAssets(rosterIndex), owner);
            var ids = heroIds.Distinct(StringComparer.Ordinal).ToArray();
            var pending = RequireRoster().SelectAsync(ids, owner.Token);
            // The AssetDatabase adapter completes on this call stack. Never wait for a future Editor frame.
            if (!pending.IsCompleted)
                throw new InvalidOperationException("Editor battle roster loading must complete synchronously.");
            pending.GetAwaiter().GetResult();
            ReadRoster(ids);
        }
#endif

        public Task StartPreviewAsync(IAssetService assets, CancellationToken token)
        {
            if (previewTask != null && !previewTask.IsCompleted) throw new InvalidOperationException("The battle preview is already preparing.");
            return previewTask = StartPreviewCoreAsync(assets, token);
        }

        private async Task StartPreviewCoreAsync(IAssetService assets, CancellationToken token)
        {
            if (online != null || BattleOnlineLaunch.IsStaging(gameObject.scene)) throw new InvalidOperationException("Cannot run an offline preview in an online battle.");
            if (!Application.isPlaying || !hud || !hud.isActiveAndEnabled || !battleCatalog)
                throw new InvalidOperationException("Open the battle scene in Play mode before starting.");
            if (rosterAssets == null)
            {
                previewOwner = new BindingScope(token);
                BindRosterAssets(assets, previewOwner);
            }
            else if (!ReferenceEquals(assets, rosterProvider)) throw new InvalidOperationException("The battle preview provider cannot change during a scene lease.");
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, RequireRoster().Token);
            token = cancellation.Token;
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(battleCatalog.text);
            var units = gameObject.scene.GetRootGameObjects().Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
            var allyActors = GetTeamActors(units.Find(global::AstralOath.Client.Core.NodeLabel.Path("Allies")), DefaultAllyHeroIds.Count);
            var enemyActors = GetTeamActors(units.Find(global::AstralOath.Client.Core.NodeLabel.Path("Enemies")), DefaultEnemyHeroIds.Count);
            foreach (var actor in allyActors.Concat(enemyActors)) rosterActors.Add(actor);
            var allies = SelectHeroes(allyActors, allyHeroIds, DefaultAllyHeroIds);
            var enemies = SelectHeroes(enemyActors, enemyHeroIds, DefaultEnemyHeroIds);
            if (simulation != null)
            {
                ClearBinding();
                foreach (var actor in allyActors.Concat(enemyActors)) actor.ReleaseRosterModel();
            }
            await rosterAssets.SelectAsync(allies.Concat(enemies), token);
            token.ThrowIfCancellationRequested();
            ReadRoster(allies.Concat(enemies));
            using var sample = StartMarker.Auto();
            var nextMatch = BattlePreviewFactory.Create("local", 271828UL, catalog, allyHeroIds: allies, enemyHeroIds: enemies);
            InstallBattle(catalog, allyActors, enemyActors, allies, enemies, nextMatch);
        }

        internal BattleCatalogData AcceptOnlineSnapshot(BattleOnlineSession session,
            (JObject Payload, double SentAt, double ReceivedAt) opening)
        {
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(battleCatalog.text);
            if(session.PresentationMode==OnlineBattleMode.Dungeon && monsters && monsters.catalog)session.BindMonsters(monsters.catalog);
            session.Open(battleCatalog, catalog, opening);
            if(session.PresentationMode==OnlineBattleMode.Dungeon && monsters)MergeMonsterPresentation(catalog);
            return catalog;
        }

        private void MergeMonsterPresentation(BattleCatalogData catalog)
        {
            var rules=MonsterRules();
            catalog.skills=catalog.skills.Concat(rules.skills).ToArray();catalog.effects=catalog.effects.Concat(rules.effects).ToArray();
            var messages=catalog.messages.ToDictionary(row=>row.key,row=>row.zhCn,StringComparer.Ordinal);
            if(monsters.texts)
                foreach(var row in JObject.Parse(monsters.texts.text)["messages"]??new JArray())messages[(string)row["key"]]=(string)row["zhCn"];
            foreach(var art in monsters.entries)
                foreach(var skill in art.skills)
                {
                    if(messages.TryGetValue(skill.descriptionKey,out string description))messages["battle.skill."+skill.id+".description"]=description;
                    var row=catalog.skills.FirstOrDefault(value=>value.id==skill.id);
                    if(row!=null && skill.icon)row.iconAsset=SourceAssetKey.Of(skill.icon)+".png";
                }
            catalog.messages=messages.Select(row=>new BattleCatalogData.MessageRow{key=row.Key,zhCn=row.Value}).ToArray();
        }

        // Stop a superseded formation before SelectAsync can release its packs. Only the
        // in-flight pack (if still selected) may finish loading under the roster lock.
        private void RetainModels(string[] ids)
        {
            var loading = loadingPack;
            loadingPack = null;
            if (loading != null && !ids.Contains(loadingHero)) loading.Cancel();
            foreach (var pair in preparedModels.Where(pair => !ids.Contains(pair.Value.Hero)).ToArray())
            {
                preparedModels.Remove(pair.Key);
                pair.Value.Dispose();
            }
        }

        // 预热已选队伍并分散同步命中的角色包。heroIds (IEnumerable<string>) 为当前阵容模板 ID，
        // token (CancellationToken) 跟随备战页生命周期。返回 Task，表示本次实际排入的模型均已完成或取消。
        internal async Task WarmOnlineModelsAsync(IEnumerable<string> heroIds, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (selectingRoster) return;
            var roster = RequireRoster();
            var ids = heroIds.Distinct(StringComparer.Ordinal).ToArray();
            RetainModels(ids);
            using var loading = CancellationTokenSource.CreateLinkedTokenSource(token, roster.Token);
            loadingPack = loading;
            var jobs = new List<Task>();
            try
            {
                int lastQueuedFrame = -1;
                foreach (string id in ids)
                {
                    // 缓存命中时 PrepareAsync 可能同步完成。切换后只为最新阵容继续取包。
                    if (lastQueuedFrame == Time.frameCount)
                    {
                        await Task.Yield();
                        loading.Token.ThrowIfCancellationRequested();
                        if (loadingPack != loading) break;
                    }
                    loadingHero = id;
                    await roster.PrepareAsync(new[] { id }, loading.Token);
                    loading.Token.ThrowIfCancellationRequested();
                    if (loadingPack != loading) break;
                    // The first pack has passed the serial loader, so a superseded
                    // squad cannot finish another pack after we trim its leases.
                    if (jobs.Count == 0) roster.ReleaseUnused(ids);
                    // Parse this pack while the next one is in flight, without publishing
                    // a speculative graph/skill closure or mutating the selected lineup.
                    var model = ReadHeroModel(id);
                    var requested = new Dictionary<string, Task<BattlePreviewActor.SharedSource>>(StringComparer.Ordinal);
                    QueueOnlineModels(model, requested, token);
                    jobs.AddRange(requested.Values);
                    if (requested.Values.Any(task => !task.IsCompleted)) lastQueuedFrame = Time.frameCount;
                }
            }
            finally
            {
                if (loadingPack == loading) loadingPack = null;
                await Task.WhenAll(jobs);
            }
        }

        private BattleMonsterCatalog.Data MonsterRules() =>
            monsterRules ??= JsonConvert.DeserializeObject<BattleMonsterCatalog.Data>(monsters.catalog.text);

        // Inspection contains the fixed units of all waves. Follow each possible summon
        // through the same scene's rules, including hidden skills and nested summons.
        static string[] MonsterRoster(string[] available,string[] inspected,string[] opening,BattleMonsterCatalog.Data rules)
        {
            var actual=available.Intersect(opening,StringComparer.Ordinal).ToArray();
            if(inspected==null)return actual.Length==0?Array.Empty<string>():available;
            var wanted=new HashSet<string>(available.Intersect(inspected.Concat(actual),StringComparer.Ordinal),StringComparer.Ordinal);
            if(rules?.summons?.Length>0)
            {
                var definitions=rules.definitions.ToDictionary(row=>row.id,StringComparer.Ordinal);
                var summons=rules.summons.ToDictionary(row=>row.id,row=>row.definitionId,StringComparer.Ordinal);
                var effects=rules.effects.Where(row=>row.operation=="monster_summon").ToLookup(row=>row.skillId,StringComparer.Ordinal);
                var queue=new Queue<string>(wanted);
                while(queue.Count>0)
                {
                    var id=queue.Dequeue();
                    if(!definitions.TryGetValue(id,out var unit))continue;
                    foreach(var skill in unit.skillIds.Concat(unit.hiddenSkillIds??Array.Empty<string>()))
                    foreach(var effect in effects[skill])
                    {
                        if(!summons.TryGetValue(effect.status,out var target)||!available.Contains(target,StringComparer.Ordinal))
                            throw new InvalidOperationException("Missing dungeon summon model for "+effect.status);
                        if(wanted.Add(target))queue.Enqueue(target);
                    }
                }
            }
            return available.Where(wanted.Contains).ToArray();
        }

        internal async Task WarmDungeonAsync(string[] enemies,CancellationToken token)
        {
            if(!monsters||enemies.Length==0)return;
            using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(token,RequireRoster().Token);
            lifetime.Token.ThrowIfCancellationRequested();
            inspectedMonsters=enemies;
            await PrepareMonstersAsync(Array.Empty<string>(),lifetime.Token);
        }

        // 预热当前副本的怪物及其召唤物。opening (string[]) 为开场单位 ID，token (CancellationToken) 跟随副本生命周期。
        // 返回 Task，完成后复用相同阵容的模型及事件。
        async Task PrepareMonstersAsync(string[] opening,CancellationToken token)
        {
            if(!monsters)return;
            var rows=monsters.entries.ToDictionary(row=>row.id,StringComparer.Ordinal);
            var required=MonsterRoster(rows.Keys.ToArray(),inspectedMonsters,opening,MonsterRules());
            foreach(var id in required)
            {
                token.ThrowIfCancellationRequested();
                if(warmingMonsters.TryGetValue(id,out var work)&&!work.IsFaulted&&!work.IsCanceled)continue;
                var art=rows[id];
                warmingMonsters[id]=BattlePreviewActor.WarmModelAsync(gameObject.scene,art.model,art.skin,art.id,modelWorkers,
                    token, onDemand: () => selectingRoster);
            }
            var prepared=await Task.WhenAll(required.Select(id=>warmingMonsters[id]));
            token.ThrowIfCancellationRequested();
            for(int i=0;i<required.Length;i++)monsterModels[required[i]]=prepared[i];
        }

        private BattleRosterAssets RequireRoster() => rosterAssets ??
            throw new InvalidOperationException("Bind the current or archived battle provider before preparing the roster.");

        private HeroModel ReadHeroModel(string id)
        {
            var pack = RequireRoster().GetHero(id);
            return new HeroModel { id = id, label = pack.label, skin = pack.skin, skeleton = pack.model,
                forms = (pack.forms ?? Array.Empty<ModelForm>()).Select(form => new ModelForm
                { status = form.status, skin = form.skin, graphs = form.graphs, skeleton = form.skeleton }).ToArray() };
        }

        private void ReadRoster(IEnumerable<string> ids)
        {
            heroModels = ids.Distinct(StringComparer.Ordinal).Select(ReadHeroModel).ToArray();
            battleGraphs = rosterAssets.Graphs;
            battleSprites = rosterAssets.Sprites;
            skillAssets = rosterAssets.SkillAssets;
            if(monsters)
            {
                battleGraphs=battleGraphs.Concat(monsters.graphs??Array.Empty<TextAsset>()).Where(value=>value).Distinct().ToArray();
                skillAssets=skillAssets.Concat(monsters.assets??Array.Empty<BattleSkillPresentationAsset>())
                    .GroupBy(asset=>asset.source,StringComparer.Ordinal).Select(group=>group.First()).ToArray();
                battleSprites=battleSprites.Concat(monsters.entries.SelectMany(art=>art.skills.Select(skill=>skill.icon).Append(art.face)))
                    .Where(value=>value).Distinct().ToArray();
            }
        }

        private void QueueOnlineModels(HeroModel hero,
            Dictionary<string, Task<BattlePreviewActor.SharedSource>> requested, CancellationToken token)
        {
            Queue(hero.id, hero.skeleton, hero.skin);
            foreach (var form in hero.forms) Queue(form.skeleton.source, form.skeleton, form.skin);

            void Queue(string destination, BattleSkillPresentationAsset model, string skin)
            {
                token.ThrowIfCancellationRequested();
                if (model == null || !model.document || !model.atlas || model.pages?.Length != 1 ||
                    !model.pages[0] || model.pageNames?.Length != 1 || string.IsNullOrEmpty(model.pageNames[0]))
                    throw new InvalidOperationException("Missing battle model for " + hero.id);
                var key = new BattlePreviewActor.SourceKey(gameObject.scene, model.document, model.atlas,
                    model.pages[0], model.pageNames[0], model.premultipliedAlpha, model.scale, model.materialTemplate);
                if (!preparedModels.TryGetValue(destination, out var work) || !work.Matches(key))
                {
                    work?.Dispose();
                    work = new ModelWork(this, hero.id, key, model, skin, hero.label, token);
                    preparedModels[destination] = work;
                }
                requested[destination] = work.Task;
            }
        }

        internal Task ConfigureOnlineRosterAsync(BattleSnapshot snapshot, CancellationToken token) =>
            ConfigureRosterAsync(snapshot, token, false);

        internal Task ConfigureReplayRosterAsync(BattleSnapshot snapshot, CancellationToken token) =>
            ConfigureRosterAsync(snapshot, token, true);

        // snapshot（BattleSnapshot）为开场阵容，token（CancellationToken）控制取消，replay（bool）选择回放资源。
        // 返回 Task，模型预热、音频准备和两队的初始绑定完成后结束。
        private async Task ConfigureRosterAsync(BattleSnapshot snapshot, CancellationToken token, bool replay)
        {
            double started = Time.realtimeSinceStartupAsDouble;
            bool IsMonster(string id)=>id=="preview.slime" || monsters && monsters.entries.Any(art=>art.id==id);
            var ids = snapshot.Units.Where(unit=>!IsMonster(unit.DefinitionId)).Select(unit => unit.DefinitionId).Distinct(StringComparer.Ordinal).ToArray();
            var roster = RequireRoster();
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token, roster.Token);
            token = lifetime.Token;
            token.ThrowIfCancellationRequested();
            selectingRoster = true;
            var audioWork = replay || dungeonAudio == null ? Task.CompletedTask :
                dungeonAudio.JoinAsync(gameObject.scene, audioCatalog, audioBanks, impactBank,
                    snapshot.Units.Select(unit => unit.DefinitionId).Where(id => !IsMonster(id)).ToArray());
            RetainModels(replay ? Array.Empty<string>() : ids);
            await (replay ? roster.SelectReplayAsync(ids, token) : roster.SelectAsync(ids, token));
            token.ThrowIfCancellationRequested();
            ReadRoster(ids);
            double packsReady = Time.realtimeSinceStartupAsDouble;
            var warmed = preparedModels.Values.Select(work => work.Task).ToArray();
            var requested = new Dictionary<string, Task<BattlePreviewActor.SharedSource>>(StringComparer.Ordinal);
            foreach (var hero in heroModels) QueueOnlineModels(hero, requested, token);
            int hits = requested.Values.Count(task => warmed.Contains(task));
            int ready = requested.Values.Count(task => warmed.Contains(task) && task.Status == TaskStatus.RanToCompletion);
            try { await Task.WhenAll(requested.Values); }
            catch when (!token.IsCancellationRequested && requested.Values.Any(task =>
                warmed.Contains(task) && (task.IsFaulted || task.IsCanceled)))
            {
                // A speculative task could have been cancelled or failed during the
                // handoff. Retry once under the committed selection's lifetime.
                foreach (var hero in heroModels) QueueOnlineModels(hero, requested, token);
                await Task.WhenAll(requested.Values);
            }
            token.ThrowIfCancellationRequested();
            onlineModels.Clear();
            foreach(var item in requested) onlineModels.Add(item.Key,item.Value.Result);
            RetainModels(Array.Empty<string>());
            double heroesReady = Time.realtimeSinceStartupAsDouble;
            await PrepareMonstersAsync(snapshot.Units.Select(unit=>unit.DefinitionId).ToArray(),token);
            token.ThrowIfCancellationRequested();
            double monstersReady = Time.realtimeSinceStartupAsDouble;
            await audioWork;
            token.ThrowIfCancellationRequested();
            double audioReady = Time.realtimeSinceStartupAsDouble;

            var units = gameObject.scene.GetRootGameObjects().Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
            var allies = OnlineTeam(units.Find(global::AstralOath.Client.Core.NodeLabel.Path("Allies")), snapshot, BattleSide.Ally);
            var enemies = OnlineTeam(units.Find(global::AstralOath.Client.Core.NodeLabel.Path("Enemies")), snapshot, BattleSide.Enemy);
            foreach (var actor in allies.Actors.Concat(enemies.Actors)) rosterActors.Add(actor);
            ConfigureTeam(allies,BattleSide.Ally);ConfigureTeam(enemies,BattleSide.Enemy);
            if (Debug.isDebugBuild)
            {
                static long Ms(double seconds) => (long)Math.Round(seconds * 1000);
                Debug.Log("ASTRAL_BATTLE_ROSTER packsMs="+Ms(packsReady-started)+" heroWaitMs="+Ms(heroesReady-packsReady)+
                    " monsterWaitMs="+Ms(monstersReady-heroesReady)+" audioWaitMs="+Ms(audioReady-monstersReady)+
                    " applyMs="+Ms(Time.realtimeSinceStartupAsDouble-audioReady)+
                    " modelCount="+requested.Count+" warmHits="+hits+" warmReady="+ready);
            }
            // team（BattlePreviewActor[] 与 string[] 元组）为演员和定义编号，side（BattleSide）为阵营。返回 void，按站位绑定角色。
            void ConfigureTeam((BattlePreviewActor[] Actors,string[] Heroes) team,BattleSide side)
            {
                for(int i=0;i<team.Actors.Length;i++)
                {
                    var unit=snapshot.Units.Where(u=>u.Slot.Side==side).OrderBy(u=>u.Slot.Position).ElementAt(i);
                    if(team.Heroes[i]=="preview.slime")
                    {
                        team.Actors[i].UseMonsterSkin(unit.Element);
                    }
                    else ConfigureOnlineActor(team.Actors[i],unit,snapshot.Units);
                }
            }
        }

        // actor（BattlePreviewActor）为站位演员，unit（BattleUnitSnapshot）为单位，roster（IReadOnlyList<BattleUnitSnapshot>）
        // 为当前表现阵容。返回 void，绑定该单位的骨骼、待机和副本站位。
        private void ConfigureOnlineActor(BattlePreviewActor actor,BattleUnitSnapshot unit,IReadOnlyList<BattleUnitSnapshot> roster)
        {
            if(unit.DefinitionId=="preview.slime"){actor.ConfigureIdleAnimations(Array.Empty<string>());actor.UseMonsterSkin(unit.Element);return;}
            var art=monsters?monsters.entries.FirstOrDefault(row=>row.id==unit.DefinitionId):null;
            if(art!=null)
            {
                if(!monsterModels.TryGetValue(art.id,out var prepared))throw new InvalidOperationException("Monster model was not prewarmed: "+art.id);
                actor.ConfigureIdleAnimations(art.idleAnimations);
                actor.UseBattleModel(art.model,art.skin,art.id,art.id,prepared);
                GetComponent<Canvas>().worldCamera.GetComponent<BattlePreviewViewport>().PositionDungeonActor(actor,unit.Slot,
                    unit.MonsterRank==MonsterRank.Boss,DungeonDisplayScale(actor,unit,art,roster));
                return;
            }
            actor.ConfigureIdleAnimations(Array.Empty<string>());
            ApplyTeam(ResolveTeam(new[]{actor},new[]{unit.DefinitionId},ReadHeroModels()),onlineModels);
        }

        // actor（BattlePreviewActor）为目标站位，unit（BattleUnitSnapshot）为单位，art（BattleMonsterArt）为原始表现配置，
        // roster（IReadOnlyList<BattleUnitSnapshot>）为当前表现阵容。返回 float，只补偿同阵营同骨骼、同皮肤普通怪的尺寸差。
        private float DungeonDisplayScale(BattlePreviewActor actor, BattleUnitSnapshot unit, BattleMonsterArt art,
            IReadOnlyList<BattleUnitSnapshot> roster)
        {
            if (art == null || unit.MonsterRank != MonsterRank.Normal) return art?.displayScale ?? 1f;
            // 站位根还负责阴影和技能位移。只调整骨骼倍率，不改根节点，也不把技能中的临时缩放带给增援。
            float slotScale = Mathf.Abs(actor.transform.localScale.y);
            float scale = art.displayScale;
            var team = actor.transform.parent.parent;
            foreach (var peer in roster)
            {
                if (peer.Slot.Side != unit.Slot.Side || peer.Slot.Position == unit.Slot.Position ||
                    peer.MonsterRank != MonsterRank.Normal) continue;
                var other = monsters.entries.FirstOrDefault(row => row.id == peer.DefinitionId);
                if (other == null || other.model.document != art.model.document || other.skin != art.skin) continue;
                var sibling = team.GetChild(peer.Slot.Position - 1).GetComponentInChildren<BattlePreviewActor>(true);
                scale = Mathf.Max(scale, other.displayScale * Mathf.Abs(sibling.transform.localScale.y) / slotScale);
            }
            return scale;
        }

        private static (BattlePreviewActor[] Actors, string[] Heroes) OnlineTeam(Transform team, BattleSnapshot snapshot, BattleSide side)
        {
            var slots = GetTeamActors(team, BattleSlot.PositionsPerSide);
            var roster = snapshot.Units.Where(unit => unit.Slot.Side == side).OrderBy(unit => unit.Slot.Position).ToArray();
            for (int i = 0; i < slots.Length; i++)
                team.GetChild(i).gameObject.SetActive(roster.Any(unit => unit.Slot.Position == i + 1));
            return (roster.Select(unit => slots[unit.Slot.Position - 1]).ToArray(),
                roster.Select(unit => unit.DefinitionId).ToArray());
        }

        internal void SetDungeonUi(DungeonBattleUi context)=>dungeonUi=context;

        private BattleHudActions hudActions;

        // actions 是本场可用的聊天、帮助与返回入口，返回 void，随场景释放。
        internal void SetHudActions(BattleHudActions actions) => hudActions = actions;

        // The scene host owns this component for the whole HUD lifetime. Simulation openings
        // borrow it and never destroy it, including a same-frame replacement presentation.
        private CanvasGroup EnsureHudGate()
        {
            if(entryHud)return entryHud;
            entryHud=hud.GetComponent<CanvasGroup>();
            if(!entryHud)entryHud=hud.gameObject.AddComponent<CanvasGroup>();
            return entryHud;
        }

        // session 为 BattleOnlineSession 对局，assets 为 BattleOnlineTransitionAssets 转场资源，catalog 为 BattleCatalogData 展示配置。
        // 返回 void，按当前对局与关卡装配场景和 HUD，不改动关卡身份。
        internal void PrepareOnline(BattleOnlineSession session, BattleOnlineTransitionAssets assets, BattleCatalogData catalog)
        {
            double started = Time.realtimeSinceStartupAsDouble;
            autoStartBattle = false;
            // Disposing a prior presentation restores its original slot visibility.
            // Apply the authoritative formation only after that restoration.
            if (simulation != null) ClearBinding();
            var units = gameObject.scene.GetRootGameObjects().Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
            var allies = OnlineTeam(units.Find(global::AstralOath.Client.Core.NodeLabel.Path("Allies")), session.Snapshot, BattleSide.Ally);
            var enemies = OnlineTeam(units.Find(global::AstralOath.Client.Core.NodeLabel.Path("Enemies")), session.Snapshot, BattleSide.Enemy);
            online = session;
            onlineCopy = BattleOnlineTransitionAssets.Copy.Load(assets.zhHans);
            var viewport = GetComponent<Canvas>().worldCamera.GetComponent<BattlePreviewViewport>();
            bool useMockBackdrop = session.PresentationMode == OnlineBattleMode.MockArena && assets.mockBackdrop;
            var backdrop = useMockBackdrop ? assets.mockBackdrop : assets.arenaBackdrop;
            Rect? referenceFrame = useMockBackdrop && assets.mockBackdropFrame.width > 0 && assets.mockBackdropFrame.height > 0
                ? assets.mockBackdropFrame : (Rect?)null;
            if(session.PresentationMode!=OnlineBattleMode.Dungeon)
            {
                viewport.UseOnlineBackdrop(InstallOnlineBackdrop(backdrop), referenceFrame);
                viewport.PositionOnlineFormation(allies.Actors, enemies.Actors);
            }
            else
            {
                var stage=waveArt?.ResolveStage(dungeonUi?.StageId);
                if(stage==null)throw new InvalidDataException("No original layered presentation is configured for dungeon stage: "+dungeonUi?.StageId);
                viewport.SetDungeonFraming(units);
                dungeonStage=new DungeonStage(stage,viewport.GetComponent<Camera>(),stageBackground,session.Snapshot.Wave?.Count??1);
                stageBackground=dungeonStage.Background;dungeonStage.SetWavePosition((session.Snapshot.Wave?.Index??1)-1);
            }
            entryHud=EnsureHudGate();
            entryHud.interactable=true;
            entryHud.alpha = 0f;
            entryHud.blocksRaycasts = false;
            double layoutReady = Time.realtimeSinceStartupAsDouble;
            var timings = InstallBattle(catalog, allies.Actors, enemies.Actors, allies.Heroes, enemies.Heroes, null, assets);
            if (session.IsSpectator)
                binder.ShowOnlineReturn(assets.hudSprites.Single(sprite => SourceAssetKey.Of(sprite) == "cm_hud_top_btn_esc"),
                    assets.hudSprites.Single(sprite => SourceAssetKey.Of(sprite) == "cm_hud_top_btn_esc_p"));
            else if (session.Mode == OnlineBattleMode.ArtifactTrial) binder.ShowOnlineReturn();
            double battleReady = Time.realtimeSinceStartupAsDouble;
            if(session.PresentationMode!=OnlineBattleMode.Dungeon)
            {
                arrival = new BattleOnlineArrival(units, viewport, allies.Actors, enemies.Actors, assets);
                arrival.Prepare();
            }
            if (Debug.isDebugBuild)
            {
                static string Ms(double start, double end) => ((end - start) * 1000d).ToString("F0", System.Globalization.CultureInfo.InvariantCulture);
                Debug.Log("ASTRAL_ARENA_HOST layoutMs=" + Ms(started, layoutReady) +
                    " modelsMs=" + Ms(layoutReady, timings.ModelsReady) + " binderMs=" + Ms(timings.ModelsReady, timings.BinderReady) +
                    " simulationMs=" + Ms(timings.BinderReady, battleReady) + " arrivalMs=" + Ms(battleReady, Time.realtimeSinceStartupAsDouble));
            }
        }

        internal void BeginOnlineArrival()
        {
            bool dungeon = online.PresentationMode == OnlineBattleMode.Dungeon;
            if (dungeon)
            {
                dungeonArrivalComplete = false;
                var intro=hud.Require<BindingMap>("dungeonIntro");
                intro.Require<GameText>("field").text=dungeonUi?.CategoryTitle??"";
                intro.Require<GameText>("stage").text=dungeonUi?.StageTitle??"";
                simulation.BeginDungeonArrival(() => dungeonArrivalComplete = true);
                return;
            }
            else arrival?.Begin();
            if (online.Mode == OnlineBattleMode.Tower)
            {
                // 竞技场开门后只放行顶栏。技能、魂力和队伍面板继续等待进场结束。
                var top = hud.Require<GameButton>("pause").transform.parent;
                if (!top.TryGetComponent(out entryTowerTop)) entryTowerTop = top.gameObject.AddComponent<CanvasGroup>();
                priorTowerIgnore = entryTowerTop.ignoreParentGroups;
                entryTowerTop.ignoreParentGroups = true;
            }
            // Level and HP follow the characters during the entry without enabling the action HUD.
            AcquireEntryUnitStatus();
            if (online.Mode == OnlineBattleMode.ArtifactTrial) return;
            var title = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("PvP Arena Title"), typeof(RectTransform), typeof(GameText));
            title.transform.SetParent(transform, false);
            var rect = (RectTransform)title.transform;
            rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(720f, 160f);
            rect.anchoredPosition = Vector2.zero;
            stageTitle = title.GetComponent<GameText>();
            var template = hud.Require<GameText>("wave");
            stageTitle.font = template.font;
            stageTitle.fontSharedMaterial = template.fontSharedMaterial;
            stageTitle.fontSize = 43f;
            stageTitle.fontStyle = FontStyles.Bold;
            stageTitle.alignment = TextAlignmentOptions.Center;
            stageTitle.text = online.PresentationMode == OnlineBattleMode.Tower ? onlineCopy.arenaMode :
                "<size=32><color=#D8AD66>" + onlineCopy.arenaMode + "</color></size>\n" + onlineCopy.arenaTitle;
            stageTitle.raycastTarget = false;
            LayoutOnlineArrivalTitle();
        }

        private void LayoutOnlineArrivalTitle()
        {
            if (!stageTitle || !(stageTitle.rectTransform.parent is RectTransform parent) || parent.rect.width <= 0 || parent.rect.height <= 0) return;
            var rect = stageTitle.rectTransform;
            var position = new Vector2(0, parent.rect.yMin + parent.rect.height * .615f - parent.rect.center.y);
            if (rect.anchoredPosition != position) rect.anchoredPosition = position;
        }

        private SpriteRenderer InstallOnlineBackdrop(Sprite sprite)
        {
            if (stageBackground) stageBackground.SetActive(false);
            stageBackground = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("RTA 021 Stage"), typeof(SpriteRenderer));
            var renderer = stageBackground.GetComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = -70;
            return renderer;
        }

        internal bool OnlineArrivalIgnitionReady => arrival?.IgnitionReady ?? true;
        internal bool OnlineArrivalActorsReady => arrival?.ActorsReady ?? true;
        internal bool OnlineArrivalCameraBlending => arrival?.CameraBlending == true;
        internal bool OnlineArrivalComplete => online?.PresentationMode == OnlineBattleMode.Dungeon
            ? (simulation?.DungeonSkillsReady ?? throw new OperationCanceledException("Dungeon entry was released.")) && dungeonArrivalComplete
            : arrival?.Complete ?? true;
        internal bool OnlineArrivalEffectsComplete => arrival?.EffectsComplete ?? true;

        // 无参数，返回 void。进场结束或提前卸载时恢复竞技场顶栏原有的输入继承设置。
        private void RestoreTowerTop()
        {
            if (entryTowerTop) entryTowerTop.ignoreParentGroups = priorTowerIgnore;
            entryTowerTop = null;
        }

        internal void FinishOnlineEntry()
        {
            if (online?.Mode == OnlineBattleMode.Dungeon) simulation.RequireDungeonSkills();
            arrival?.Dispose();
            arrival = null;
            if (stageTitle)
            {
                stageTitle.gameObject.SetActive(false);
                Destroy(stageTitle.gameObject);
                stageTitle = null;
            }
            ReleaseEntryUnitStatus();
            entryHud.alpha = 1f;
            entryHud.blocksRaycasts = true;
            RestoreTowerTop();
            simulation?.FinishOnlineEntry();
        }

        // catalog（BattleCatalogData）为战斗配表，allyActors 和 enemyActors（BattlePreviewActor[]）为双方演员，
        // allies 和 enemies（string[]）为双方定义编号，nextMatch（BattleMatch）为本地对局，
        // onlineAssets（BattleOnlineTransitionAssets）为联机表现资源。返回两个 double，分别记录模型与绑定完成时刻。
        private (double ModelsReady, double BinderReady) InstallBattle(BattleCatalogData catalog,
            BattlePreviewActor[] allyActors, BattlePreviewActor[] enemyActors,
            string[] allies, string[] enemies, BattleMatch nextMatch,
            BattleOnlineTransitionAssets onlineAssets = null)
        {
            var models = ReadHeroModels();
            if (simulation != null) ClearBinding();
            if(online==null)
            {
                ApplyTeam(ResolveTeam(allyActors,allies,models));
                ApplyTeam(ResolveTeam(enemyActors,enemies,models));
            }
            if (onlineAssets != null)
            {
                var viewport = GetComponent<Canvas>().worldCamera.GetComponent<BattlePreviewViewport>();
                if(online?.PresentationMode==OnlineBattleMode.Dungeon)
                    foreach(var unit in online.Snapshot.Units)
                    {
                        var actors=unit.Slot.Side==BattleSide.Ally?allyActors:enemyActors;
                        var ordered=online.Snapshot.Units.Where(row=>row.Slot.Side==unit.Slot.Side).OrderBy(row=>row.Slot.Position).ToArray();
                        var actor=actors[Array.IndexOf(ordered,unit)];
                        var art=monsters?monsters.entries.FirstOrDefault(row=>row.id==unit.DefinitionId):null;
                        viewport.PositionDungeonActor(actor,unit.Slot,unit.MonsterRank==MonsterRank.Boss,
                            DungeonDisplayScale(actor,unit,art,online.Snapshot.Units));
                    }
                else viewport.ApplyOnlineActorScale(enemyActors);
                // 副本英雄也在最终阵位上核对武器边距，敌方怪物保留原始体型与同模型补偿。
                viewport.ApplyOnlineActorScale(allyActors);
            }
            double modelsReady = Time.realtimeSinceStartupAsDouble;
            UpdateBinding(catalog);
            double binderReady = Time.realtimeSinceStartupAsDouble;
            simulation = new BattleSimulationPreview(gameObject.scene, hud, binder, catalog, battleSprites, battleGraphs,
                skillAssets, audioCatalog, audioBanks, battleDamageFont, impactBank, stageBackground,
                soulDisplay, soulConsume, soulGain, particles, particleTextures, nextMatch, inspectionPrefab, readyDust: readyDust,
                skillTimelineOverrides: skillTimelineOverrides, online: online, onlineCopy: onlineCopy, onlineAssets: onlineAssets,
                artifactCue: ResolveArtifactCue, configureUnit:ConfigureOnlineActor,monsterArt:monsters,waveArt:waveArt,dungeonStage:dungeonStage,dungeonInputGate:entryHud,dungeonAudio:dungeonAudio);
            binder.AttachSimulation(simulation, online != null);
            string PauseLabel(string key) => catalog.messages.Single(row => row.key == key).zhCn;
            if (online?.Mode == OnlineBattleMode.Tower)
            {
                // 只把真实闯关会话交给退出按钮。塔录像同样使用竞技场画面，但没有可投降的房间。
                binder.ConfigureSinglePlayerPause(waveArt, null, PauseLabel, online, onlineCopy);
            }
            else if(online?.Mode==OnlineBattleMode.Dungeon)
            {
                simulation.RankBeforeClear=dungeonUi?.RankBeforeClear;
                binder.ConfigureSinglePlayerPause(waveArt,dungeonUi,PauseLabel);
            }
            if (online != null && !online.IsReplay && !online.IsSpectator && hudActions != null)
                binder.ConfigureActions(hudActions, online.Mode == OnlineBattleMode.Dungeon);
            return (modelsReady, binderReady);
        }

        private Dictionary<string, HeroModel> ReadHeroModels() =>
            (heroModels ?? Array.Empty<HeroModel>()).ToDictionary(model => model.id, StringComparer.Ordinal);

        private static BattlePreviewActor[] GetTeamActors(Transform team, int size)
        {
            if (!team || team.childCount != size)
                throw new InvalidOperationException("Battle preview requires four slots per team.");
            var actors = new BattlePreviewActor[size];
            for (int index = 0; index < size; index++)
                actors[index] = team.GetChild(index).GetComponentsInChildren<BattlePreviewActor>(true).Single();
            return actors;
        }

        private static string[] SelectHeroes(BattlePreviewActor[] actors, string[] overrides, IReadOnlyList<string> defaults)
        {
            if (overrides is { Length: > 0 } && overrides.Length != actors.Length)
                throw new InvalidOperationException("Battle preview requires four roster overrides.");
            return actors.Select((actor, index) =>
            {
                string selected = overrides is { Length: > 0 } ? overrides[index] : null;
                if (!string.IsNullOrEmpty(selected)) return selected;
                return string.IsNullOrEmpty(actor.AuthoredHeroId) ? defaults[index] : actor.AuthoredHeroId;
            }).ToArray();
        }

        private static (BattlePreviewActor Actor, HeroModel Model)[] ResolveTeam(BattlePreviewActor[] actors,
            IReadOnlyList<string> ids, IReadOnlyDictionary<string, HeroModel> models)
        {
            var slots = new (BattlePreviewActor, HeroModel)[ids.Count];
            for (int index = 0; index < ids.Count; index++)
            {
                var actor = actors[index];
                if (!models.TryGetValue(ids[index], out var model))
                    throw new InvalidOperationException("Missing battle model for " + ids[index]);
                slots[index] = (actor, model);
            }
            return slots;
        }

        private static void ApplyTeam((BattlePreviewActor Actor, HeroModel Model)[] slots,
            IReadOnlyDictionary<string, BattlePreviewActor.SharedSource> prepared = null)
        {
            foreach (var (actor, model) in slots)
            {
                BattlePreviewActor.SharedSource source = null;
                prepared?.TryGetValue(model.id, out source);
                foreach (var form in model.forms ?? Array.Empty<ModelForm>())
                    if (prepared != null) prepared.TryGetValue(form.skeleton.source, out form.prepared);
                actor.UseBattleModel(model.skeleton, model.skin, $"{model.label} [{model.id}]", model.id, source);
                actor.ConfigureForms(model.skeleton, model.skin, model.forms);
            }
        }

        internal void ConfigureActorModel(BattlePreviewActor actor, string id) =>
            ApplyTeam(new[] { (actor, ReadHeroModels()[id]) });

        public bool TrySelectBattleTarget(string instanceId) => simulation?.ChooseTarget(instanceId) == true;

        private void Update()
        {
            UpdateBinding();
            if (autoStartBattle && simulation == null && binder != null && battleCatalog && previewTask == null && !previewFailed)
                StartBattle();
        }

        // First-frame shader and scene work happened before the player could see the entry.
        // Do not consume a visible phase with that previous frame's unscaled time.
        static float EntryFrameDelta(float frame,bool enteringDungeon)=>enteringDungeon?Mathf.Min(frame,.1f):frame;

        private void LateUpdate()
        {
            using var sample = FrameMarker.Auto();
            LayoutOnlineArrivalTitle();
            // EventSystem.Update must use the camera and screen-space HUD pose from the same
            // rendered frame. Advance the cinematic camera only after this frame's input.
            replayBar?.ReadPointer();
            arrival?.Tick(Time.unscaledDeltaTime);
            simulation?.Tick(EntryFrameDelta(Time.unscaledDeltaTime,online?.PresentationMode==OnlineBattleMode.Dungeon&&!dungeonArrivalComplete));
            if (!IsPaused) binder?.Tick(Time.unscaledDeltaTime);
        }

        private void UpdateBinding(BattleCatalogData catalog = null)
        {
            if (!hud || !hud.isActiveAndEnabled)
            {
                ClearBinding();
                return;
            }
            if (binder != null)
                return;

            UIViewRegistry.ValidatePrefab<BattleHud>(hud.gameObject);
            var messages = battleCatalog
                ? (catalog ?? JsonConvert.DeserializeObject<BattleCatalogData>(battleCatalog.text)).messages
                    .ToDictionary(item => item.key, item => item.zhCn, StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal);
            binder = new BattleHudBinder(hud, burnPressed, cancelNormal, cancelPressed,
                burnButton, skillSelection, burnIntro, soulUse, particles, particleTextures, battleCatalog ? StartBattle : null,
                key => messages.TryGetValue(key, out var message) ? message : key, confirmPrefab);
        }

        private void AcquireEntryUnitStatus()
        {
            ReleaseEntryUnitStatus();
            var root = hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unit Status")).gameObject;
            entryUnitStatus = root.GetComponent<CanvasGroup>();
            ownsEntryUnitStatus = !entryUnitStatus;
            if (ownsEntryUnitStatus) entryUnitStatus = root.AddComponent<CanvasGroup>();
            priorEntryStatusAlpha = entryUnitStatus.alpha;
            priorEntryStatusIgnore = entryUnitStatus.ignoreParentGroups;
            priorEntryStatusBlocks = entryUnitStatus.blocksRaycasts;
            entryUnitStatus.alpha = 1f;
            entryUnitStatus.ignoreParentGroups = true;
            entryUnitStatus.blocksRaycasts = false;
        }

        private void ReleaseEntryUnitStatus()
        {
            if (entryUnitStatus)
            {
                entryUnitStatus.alpha = priorEntryStatusAlpha;
                entryUnitStatus.ignoreParentGroups = priorEntryStatusIgnore;
                entryUnitStatus.blocksRaycasts = priorEntryStatusBlocks;
                if (ownsEntryUnitStatus) Destroy(entryUnitStatus);
            }
            entryUnitStatus = null;
            ownsEntryUnitStatus = false;
        }

        private void OnDisable()
        {
            var errors = new List<Exception>();
            void Cleanup(Action action) { try { action(); } catch (Exception error) { errors.Add(error); } }
            Cleanup(() => arrival?.Dispose());
            arrival = null;
            Cleanup(ReleaseEntryUnitStatus);
            Cleanup(RestoreTowerTop);
            Cleanup(ClearBinding);
            Cleanup(() => dungeonAudio?.Dispose());
            dungeonAudio = null;
            Cleanup(() => online?.Dispose());
            online = null;
            // Actors may be roots in another scene hierarchy. Explicitly drop their players/forms
            // before releasing any Yoo handles, rather than relying on root destruction order.
            foreach (var actor in rosterActors) if (actor) Cleanup(actor.ReleaseRosterModel);
            rosterActors.Clear();
            Cleanup(() => RetainModels(Array.Empty<string>()));
            selectingRoster = false;
            onlineModels.Clear();
            warmingMonsters.Clear();
            monsterModels.Clear();
            inspectedMonsters = null;
            Cleanup(() => previewOwner?.Dispose());
            previewOwner = null;
            Cleanup(() => rosterAssets?.Dispose());
            rosterAssets = null;
            rosterProvider = null;
            heroModels = Array.Empty<HeroModel>(); battleGraphs = Array.Empty<TextAsset>();
            skillAssets = Array.Empty<BattleSkillPresentationAsset>(); battleSprites = Array.Empty<Sprite>();
            previewTask = null;
            previewFailed = false;
            if (errors.Count > 0) throw new AggregateException("Battle presentation cleanup failed.", errors);
        }

        // 无参数，返回 void，释放当前战斗表现并复位副本镜头，供同场景重新绑定。
        private void ClearBinding()
        {
            var battle = simulation;
            simulation = null;
            battle?.Dispose();
            var binding = binder;
            binder = null;
            binding?.Dispose();
            if (dungeonStage != null)
            {
                stageBackground = dungeonStage.PriorBackground;
                dungeonStage.Dispose();
                dungeonStage = null;
                if (TryGetComponent<Canvas>(out var canvas) && canvas.worldCamera &&
                    canvas.worldCamera.TryGetComponent<BattlePreviewViewport>(out var viewport))
                    viewport.SetDungeonFraming(null);
            }
        }
    }
}
