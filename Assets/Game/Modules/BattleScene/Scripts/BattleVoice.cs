using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.SceneManagement;

namespace AstralOath.Client.BattleScene
{
    // Audio follows the rendered action. FMOD owns random voice selection and each event's internal timing.
    internal sealed class BattleVoice : IDisposable
    {
        private readonly Dictionary<string, SkillAudio> skills = new Dictionary<string, SkillAudio>(StringComparer.Ordinal);
        private const string SlimeSkillId = "preview.slime.s1";
        private const string RevivalEvent = "event:/effect/stse_revive";
        private const string BurnReadyEvent = "event:/battle/soulburn/ready";
        private const string ImpactBankAddress = "battlescene/source/sound/gerneal.bank";
        private readonly Dictionary<string, string> hitVoices = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> readyVoices = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> victoryVoices = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> acquisitionVoices = new(StringComparer.Ordinal);
        private readonly HashSet<string> failedEvents = new HashSet<string>(StringComparer.Ordinal);
        private FmodCharacterAudioService service;
        private readonly List<ICharacterAudioPlayback> replaySounds;
        private int lastImpactIndex = -1;

        public bool IsAvailable => service?.IsAvailable == true;
        public int StartedVoiceCount { get; private set; }
        public int StartedEffectCount { get; private set; }
        public int StartedHitCount { get; private set; }
        public int StartedRevivalCount { get; private set; }
        public int StartedBurnReadyCount { get; private set; }
        public int StartedTurnReadyCount { get; private set; }
        public int StartedVictoryVoiceCount {get;private set;}

        private BattleVoice() { }

        public BattleVoice(TextAsset audioCatalog, TextAsset[] banks, TextAsset impactBank = null,
            IEnumerable<string> activeHeroIds = null, bool replay = false, bool captureDiagnostics = false,
            uint randomSeed = 0)
        {
            if(replay)replaySounds=new List<ICharacterAudioPlayback>();
            // Ordinary battles keep their synchronous adapter, which never yields.
            InitializeAsync(audioCatalog, banks, impactBank, activeHeroIds, captureDiagnostics, randomSeed,
                false, CancellationToken.None).GetAwaiter().GetResult();
        }

        private async Task InitializeAsync(TextAsset audioCatalog, TextAsset[] banks, TextAsset impactBank,
            IEnumerable<string> activeHeroIds, bool captureDiagnostics, uint randomSeed, bool stagger, CancellationToken token,
            bool preview = false, bool voiceOnly = false)
        {
            try
            {
                if (!audioCatalog)
                    throw new InvalidDataException("Missing character audio catalog.");
                var catalog = JsonUtility.FromJson<AudioCatalog>(audioCatalog.text);
                if (catalog?.characters == null || catalog.sharedBanks == null)
                    throw new InvalidDataException("Invalid character audio catalog.");
                foreach (var character in catalog.characters)
                {
                    foreach (var skill in character.skills ?? Array.Empty<SkillAudio>())
                        skills.Add(skill.id, skill);
                    foreach (var voice in character.voices ?? Array.Empty<CharacterVoice>())
                    {
                        string path = voice.eventPath;
                        if (path?.EndsWith("/ani/attacked", StringComparison.Ordinal) == true)
                            hitVoices[character.id] = path;
                        else if (path?.EndsWith("/ani/b_idle_ready", StringComparison.Ordinal) == true)
                            readyVoices[character.id] = path;
                        else if(path?.EndsWith("/evt/win",StringComparison.Ordinal)==true)
                            victoryVoices[character.id]=path;
                        else if (path?.EndsWith("/evt/get", StringComparison.Ordinal) == true)
                            acquisitionVoices[character.id] = path;
                    }
                }
                // The source slime STG uses the skill1 model animation, not a skill/m_slime event.
                skills.Add(SlimeSkillId, new SkillAudio
                {
                    id = SlimeSkillId,
                    eventPath = "event:/model/slime/ani/skill1"
                });

                var addresses = new List<string>(catalog.sharedBanks);
                var bankAssets = new List<TextAsset>(banks ?? Array.Empty<TextAsset>());
                const string sharedImpact = "characterlab/source/sound/gerneal.bank";
                // Older authored scenes carry the same bank in the dedicated impact field.
                if (impactBank && addresses.Count == bankAssets.Count + 1 && addresses[addresses.Count - 1] == sharedImpact)
                    bankAssets.Add(impactBank);
                if (addresses.Count != bankAssets.Count)
                    throw new InvalidDataException("Battle scene audio banks do not match the catalog.");
                if (impactBank && !addresses.Contains(sharedImpact))
                {
                    addresses.Add(ImpactBankAddress);
                    bankAssets.Add(impactBank);
                }
                var aliases = catalog.japaneseProgrammerAliases;
                if (activeHeroIds != null)
                {
                    var active = activeHeroIds.ToHashSet(StringComparer.Ordinal);
                    var allVoiceBanks = catalog.characters.Select(row => row.voiceBankAddress)
                        .Where(address => !string.IsNullOrEmpty(address)).ToHashSet(StringComparer.Ordinal);
                    var activeVoiceBanks = catalog.characters.Where(row => active.Contains(row.id))
                        .Select(row => row.voiceBankAddress).ToHashSet(StringComparer.Ordinal);
                    var activeVoiceEvents = catalog.characters.Where(row => active.Contains(row.id))
                        .SelectMany(row => (row.skills ?? Array.Empty<SkillAudio>())
                            .SelectMany(skill => new[] { skill.voiceEventPath, skill.dualCallVoiceEventPath, skill.dualAnswerVoiceEventPath })
                            .Concat((row.voices ?? Array.Empty<CharacterVoice>()).Select(voice => voice.eventPath)))
                        .ToHashSet(StringComparer.Ordinal);
                    aliases = aliases?.Where(alias => activeVoiceEvents.Contains(alias.eventPath)).ToArray();
                    for (int index = addresses.Count - 1; index >= 0; index--)
                    {
                        string address = addresses[index];
                        // 选人只需要主库、语音事件库和当选角色的语音库，跳过技能和通用打击音效。
                        bool needed = voiceOnly
                            ? Path.GetFileName(address) is "master.bank" or "master.strings.bank" or "voc.event.bank"
                            : !allVoiceBanks.Contains(address);
                        if (needed || activeVoiceBanks.Contains(address)) continue;
                        addresses.RemoveAt(index);
                        bankAssets.RemoveAt(index);
                    }
                }
                var assets = new SceneBanks(addresses.ToArray(), bankAssets.ToArray(), stagger);
                service = new FmodCharacterAudioService(token);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                service.CapturePerformanceDiagnostics = captureDiagnostics;
#endif
                if (preview)
                    await service.InitializePreviewAsync(assets, addresses, catalog.missingJapaneseProgrammerKeys, aliases, randomSeed);
                else
                    await service.InitializeAsync(assets, addresses, catalog.missingJapaneseProgrammerKeys, aliases, randomSeed);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                Dispose();
            }
            catch (Exception error)
            {
                Disable(error.Message);
            }
        }

        // catalog 和 banks 为音频索引与资源，heroes 为待播角色编号，token 跟随页面，voiceOnly 决定是否仅载入语音。
        // 返回 Task<BattleVoice>，允许原生资源分帧准备，取消后不持有播放器。
        internal static async Task<BattleVoice> PreparePreviewAsync(TextAsset catalog, TextAsset[] banks,
            IEnumerable<string> heroes, CancellationToken token, bool voiceOnly = false)
        {
            // Keep bank loading off the first frame of the cast or reward text.
            await Task.Yield();
            token.ThrowIfCancellationRequested();
            var voice = new BattleVoice();
            await voice.InitializeAsync(catalog, banks, null, heroes, false,
                BattleSkillPreviewSession.CreateAudioSeed(), true, token, preview: true, voiceOnly: voiceOnly);
            if (token.IsCancellationRequested)
            {
                voice.Dispose();
                token.ThrowIfCancellationRequested();
            }
            return voice;
        }

        internal Action PlayAcquisition(string heroId)
        {
            if (!IsAvailable || !acquisitionVoices.TryGetValue(heroId, out var path)) return null;
            try { return service.PlayEvent(path).Stop; }
            catch (Exception error) { WarnOnce(path, error.Message); return null; }
        }

        public void Play(string presentationId) => PlaySkill(presentationId, false, false);

        public void PlaySkill(string presentationId, bool callsAlly, bool answersAlly)
        {
            lastImpactIndex = -1;
            if (!IsAvailable || string.IsNullOrWhiteSpace(presentationId)) return;
            if (!skills.TryGetValue(presentationId, out var cue))
            {
                WarnOnce(presentationId, "No skill audio mapping for " + presentationId);
                return;
            }

            // Keep the original effect timeline. FMOD chooses a take within one voice event.
            if (Start(cue.eventPath)) StartedEffectCount++;
            string contextualVoice = answersAlly ? cue.dualAnswerVoiceEventPath :
                callsAlly ? cue.dualCallVoiceEventPath : null;
            if (Start(contextualVoice) || Start(cue.voiceEventPath)) StartedVoiceCount++;
        }

        public void PlayTurnReady(string heroId)
        {
            if (IsAvailable && heroId != null && readyVoices.TryGetValue(heroId, out var path) && Start(path))
                StartedTurnReadyCount++;
        }

        internal void RegisterMonsterSkill(string presentationId,string eventPath)
        {
            if(string.IsNullOrWhiteSpace(presentationId))return;
            if(skills.TryGetValue(presentationId,out var previous) && previous.eventPath!=eventPath)
                throw new InvalidDataException("Conflicting monster audio identity: "+presentationId);
            skills[presentationId]=new SkillAudio{id=presentationId,eventPath=eventPath};
        }
        internal void RegisterMonsterAnimation(string definitionId,string animation,string eventPath)
        {
            if(string.IsNullOrEmpty(eventPath))return;
            if(animation=="attacked")hitVoices[definitionId]=eventPath;
            else if(animation=="b_idle_ready")readyVoices[definitionId]=eventPath;
        }
        internal bool PlayVictory(string heroId)
        {
            if(!IsAvailable || heroId==null || !victoryVoices.TryGetValue(heroId,out var path) || !Start(path))return false;
            StartedVictoryVoiceCount++;return true;
        }

        // 无参数，返回 void。每批复活播放一次公共音效，沿用战斗混音与回放清理逻辑。
        public void PlayRevival()
        {
            if (IsAvailable && Start(RevivalEvent)) StartedRevivalCount++;
        }

        public void PlayBurnReady()
        {
            if (IsAvailable && Start(BurnReadyEvent)) StartedBurnReadyCount++;
        }

        // Several recipients (or an additional damage event) can share one authored HIT.
        // The original FMOD event handles sample variation. A bare HIT can already have
        // its own impacts in the skill track, e.g. c_charles_skill_03.
        internal void PlayImpact(int index, string effect)
        {
            if (!IsAvailable || index <= lastImpactIndex) return;
            lastImpactIndex = index;
            string path = effect switch
            {
                "hit_new_slash_normal.cfx" => "event:/effect/hit_new_slash_normal",
                "hit_new_slash_blue_normal.cfx" => "event:/effect/hit_new_slash_blue_normal",
                "hit_new_slash_blue_critical.cfx" => "event:/effect/hit_new_slash_blue_critical",
                "hit_new_pierce_normal.cfx" or "hit_new_pierce_normal.scsp" or "hit_new_perce_normal.cfx" =>
                    "event:/effect/hit_new_pierce_normal",
                "hit_new_blunt_normal.cfx" or "hit_new_blunt_normal" => "event:/effect/hit_new_blunt_normal",
                "hit_new_blunt_mult_normal.cfx" or "hit_new_blunt_mult_normal" =>
                    "event:/effect/hit_new_blunt_mult_normal",
                _ => null
            };
            if (Start(path)) StartedHitCount++;
        }

        // Play the victim's voice once, separately from the repeated contact sounds.
        public void PlayHit(string targetDefinitionId, string sourceSkillId = null)
        {
            if (!IsAvailable) return;
            if (sourceSkillId == SlimeSkillId) PlayImpact(0, "hit_new_blunt_normal.cfx");
            if (targetDefinitionId != null && hitVoices.TryGetValue(targetDefinitionId, out var path) && Start(path))
                StartedHitCount++;
        }

        public void SetPaused(bool value)
        {
            if (!IsAvailable) return;
            try { service.PauseAll(value); }
            catch (Exception error) { Disable(error.Message); }
        }

        public void Tick()
        {
            if (service == null) return;
            try
            {
                service.Tick();
                if (!service.IsAvailable) Disable(service.Diagnostic);
            }
            catch (Exception error)
            {
                Disable(error.Message);
            }
        }

        private bool Start(string eventPath)
        {
            if (string.IsNullOrWhiteSpace(eventPath) || failedEvents.Contains(eventPath)) return false;
            try
            {
                // The audio service keeps the native instance alive until it finishes or is disposed.
                var sound=service.PlayEvent(eventPath);
                replaySounds?.Add(sound);
                return true;
            }
            catch (Exception error)
            {
                WarnOnce(eventPath, eventPath + " " + error.Message);
                return false;
            }
        }

        private void WarnOnce(string key, string diagnostic)
        {
            if (failedEvents.Add(key)) Debug.LogWarning("ASTRAL_BATTLE_AUDIO " + diagnostic);
        }

        private void Disable(string diagnostic)
        {
            Debug.LogWarning("ASTRAL_BATTLE_AUDIO_UNAVAILABLE " + diagnostic);
            Dispose();
        }

        public void Dispose()
        {
            replaySounds?.Clear();
            var audio = service;
            service = null;
            audio?.Dispose();
        }

        internal void StopReplaySounds()
        {
            if(replaySounds==null)return;
            lastImpactIndex = -1;
            foreach(var sound in replaySounds)sound.Stop();
            replaySounds.Clear();
            Tick();
        }

        // The hidden host owns one roster at a time. All continuations, including disposal
        // of the native system, stay on the Unity thread. No cross-scene or replay cache.
        internal sealed class DungeonWarmup : IDisposable
        {
            private Scene scene;
            private TextAsset catalog, impact;
            private TextAsset[] banks;
            private string[] heroes;
            private HashSet<string> audioHeroes;
            private BattleVoice voice;
            private CancellationTokenSource lifetime;
            private Task work;
            private bool disposed;

            private static string[] Roster(string[] ids) => ids.OrderBy(id => id, StringComparer.Ordinal).ToArray();

            internal bool Matches(Scene target, TextAsset source, TextAsset[] assets, TextAsset hit, string[] ids)
            {
                if (voice == null || lifetime.IsCancellationRequested || !target.IsValid() || !target.isLoaded ||
                    scene != target || !source || !ReferenceEquals(catalog, source) || !ReferenceEquals(impact, hit ? hit : null) ||
                    assets == null || banks.Length != assets.Length ||
                    ids == null || !heroes.SequenceEqual(Roster(ids), StringComparer.Ordinal)) return false;
                for (int i = 0; i < banks.Length; ++i)
                    if (!assets[i] || !ReferenceEquals(assets[i], banks[i])) return false;
                return true;
            }

            internal Task WarmAsync(Scene target, TextAsset source, TextAsset[] assets, TextAsset hit,
                string[] ids, CancellationToken token)
                => WarmSquadAsync(target, source, assets, hit, ids, null, token);

            internal Task WarmSquadAsync(Scene target, TextAsset source, TextAsset[] assets, TextAsset hit,
                string[] ids, string[] saved, CancellationToken token)
            {
                if (disposed) return Task.CompletedTask;
                if (!token.IsCancellationRequested && ids != null && Matches(target, source, assets, hit, heroes))
                {
                    // An empty squad cannot launch. Only a non-empty selection updates the
                    // exact roster checked again at Join and Take, even while banks are loading.
                    if (ids.Length == 0) return Task.CompletedTask;
                    if (saved != null && audioHeroes != null && ids.All(audioHeroes.Contains))
                    {
                        heroes = Roster(ids);
                        return work;
                    }
                    if (heroes.SequenceEqual(Roster(ids), StringComparer.Ordinal)) return work;
                }
                Release();
                if (token.IsCancellationRequested || !target.IsValid() || !target.isLoaded || !source ||
                    assets == null || ids == null || ids.Length == 0) return Task.CompletedTask;
                scene = target;
                catalog = source;
                banks = (TextAsset[])assets.Clone();
                // An unassigned serialized Unity field can be a managed null proxy in the Editor.
                // Normalize absence at capture and comparison only. An assigned asset that is
                // destroyed later retains its original managed identity and fails the comparison.
                impact = hit ? hit : null;
                heroes = Roster(ids);
                // Only the saved squads from this screen plus the current edit. Rebuild if
                // the player puts a previously unprepared hero on the team.
                if (saved != null)
                {
                    audioHeroes = new HashSet<string>(saved, StringComparer.Ordinal);
                    audioHeroes.UnionWith(heroes);
                }
                lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
                lifetime.CancelAfter(TimeSpan.FromSeconds(30));
                voice = new BattleVoice();
                return work = RunAsync(voice, lifetime.Token);
            }

            private async Task RunAsync(BattleVoice candidate, CancellationToken token)
            {
                // Let the formation render before opening FMOD. A superseded task may resume
                // after a new roster has started, but can never overwrite it or close its service.
                await Task.Yield();
                if (!token.IsCancellationRequested)
                    await candidate.InitializeAsync(catalog, banks, impact, (IEnumerable<string>)audioHeroes ?? heroes,
                        false, 0, true, token);
                if (!ReferenceEquals(candidate, voice)) return;
                if (token.IsCancellationRequested || !candidate.IsAvailable) Release();
                else lifetime.CancelAfter(Timeout.Infinite);
            }

            internal Task JoinAsync(Scene target, TextAsset source, TextAsset[] assets, TextAsset hit, string[] ids)
            {
                if (Matches(target, source, assets, hit, ids)) return work;
                Release();
                return Task.CompletedTask;
            }

            internal BattleVoice Take(Scene target, TextAsset source, TextAsset[] assets, TextAsset hit, string[] ids)
            {
                if (!Matches(target, source, assets, hit, ids) || work.Status != TaskStatus.RanToCompletion || !voice.IsAvailable)
                {
                    Release();
                    return null;
                }
                var ready = voice;
                voice = null;
                Release();
                return ready;
            }

            private void Release()
            {
                if (voice != null)
                {
                    lifetime.Cancel();
                    voice.Dispose();
                    voice = null;
                }
                lifetime?.Dispose();
                lifetime = null;
                work = null;
                banks = null;
                catalog = impact = null;
                heroes = null;
                audioHeroes = null;
                scene = default;
            }

            public void Dispose()
            {
                disposed = true;
                Release();
            }
        }

        private sealed class SceneBanks : IAssetService
        {
            private readonly Dictionary<string, TextAsset> banks = new Dictionary<string, TextAsset>(StringComparer.Ordinal);

            private readonly bool stagger;

            public SceneBanks(string[] addresses, TextAsset[] assets, bool stagger)
            {
                this.stagger = stagger;
                if (addresses.Length == 0 || assets == null || addresses.Length != assets.Length)
                    throw new InvalidDataException("Battle scene audio banks do not match the catalog.");
                for (int i = 0; i < addresses.Length; i++)
                {
                    var bank = assets[i];
                    string filename = Path.GetFileName(addresses[i]);
                    if (!bank || (AstralOath.Client.Common.SourceAssetKey.Of(bank) != filename && AstralOath.Client.Common.SourceAssetKey.Of(bank) != filename + ".bytes"))
                        throw new InvalidDataException("Missing or out-of-order battle scene audio bank " + addresses[i]);
                    banks.Add(addresses[i], bank);
                }
            }

            public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object
            {
                // Space out the initial memory handoffs as well as native loading.
                if (stagger) await Task.Yield();
                scope.Token.ThrowIfCancellationRequested();
                if (banks.TryGetValue(address, out var asset) && asset is T value)
                    return value;
                throw new InvalidDataException("Missing battle scene audio bank " + address);
            }
        }

        [Serializable, Preserve]
        private sealed class AudioCatalog
        {
            public AudioCharacter[] characters;
            public string[] sharedBanks;
            public string[] missingJapaneseProgrammerKeys;
            public FmodCharacterAudioService.JapaneseProgrammerAlias[] japaneseProgrammerAliases;
        }

        [Serializable, Preserve]
        private sealed class AudioCharacter
        {
            public string id;
            public string voiceBankAddress;
            public SkillAudio[] skills;
            public CharacterVoice[] voices;
        }

        [Serializable, Preserve]
        private sealed class CharacterVoice
        {
            public string eventPath;
        }

        [Serializable, Preserve]
        private sealed class SkillAudio
        {
            public string id;
            public string eventPath;
            public string voiceEventPath;
            public string dualCallVoiceEventPath;
            public string dualAnswerVoiceEventPath;
        }
    }
}
