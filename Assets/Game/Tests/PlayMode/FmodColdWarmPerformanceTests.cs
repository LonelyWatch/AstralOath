#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    // An audio-only baseline: it does not launch the scene, prewarm voices, seek events,
    // choose random variants, or infer an end-to-end rendered battle frame budget.
    public sealed class FmodColdWarmPerformanceTests
    {
        private const string ScenePath = "Assets/Game/Modules/BattleScene/Scenes/BattleScene.unity";
        private FmodCharacterAudioService service;
        private readonly List<ICharacterAudioPlayback> playing = new List<ICharacterAudioPlayback>();

        // 用原事件验证目录声明的缺段只留诊断，其他片段继续播放。无参数，返回 IEnumerator 驱动 FMOD 同步回调。
        [UnityTest, Timeout(40000)]
        public IEnumerator DeclaredJapaneseGapsRemainInspectableWithoutWarnings()
        {
            var paths = AssetDatabase.GetDependencies(ScenePath, true).Select(global::AstralOath.Editor.AssetNamePaths.Original).ToArray();
            var json = paths.Single(path => path.EndsWith("/CharacterLab/Configs/catalog.json", StringComparison.Ordinal));
            var catalog = JsonUtility.FromJson<AudioCatalog>(AssetDatabase.LoadAssetAtPath<TextAsset>(json).text);
            var actor = catalog.characters.Single(row => row.id == "c2049");
            var banks = catalog.sharedBanks.Where(key => !key.Contains("/ja/") || key == actor.voiceBankAddress)
                .ToDictionary(key => key, key => AssetDatabase.LoadAssetAtPath<TextAsset>(
                    paths.Single(path => Path.GetFileName(path) == Path.GetFileName(key) + ".bytes")));
            service = new FmodCharacterAudioService(CancellationToken.None) { CapturePerformanceDiagnostics = true };
            var start = service.InitializeAsync(new SceneBanks(banks), banks.Keys, catalog.missingJapaneseProgrammerKeys, null, 1);
            while (!start.IsCompleted) yield return null;
            start.GetAwaiter().GetResult();
            var core = (FMOD.System)typeof(FmodCharacterAudioService).GetField("core",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(service);
            Assert.That(core.setOutput(FMOD.OUTPUTTYPE.NOSOUND), Is.EqualTo(FMOD.RESULT.OK));
            var warnings = new List<string>();
            Application.LogCallback collect = (message, trace, level) =>
            {
                if (level == LogType.Warning && message.Contains("voc_c2049_")) warnings.Add(message);
            };
            Application.logMessageReceived += collect;
            try
            {
                string path = actor.skills.Single(row => row.id == "c_chloe_m_skill_03").voiceEventPath;
                for (int i = 0; i < 4; i++)
                {
                    playing.Add(service.PlayEvent(path));
                    double deadline = Time.realtimeSinceStartupAsDouble + 2.5;
                    while (service.DiagnosticActivePlaybackCount > 0 && Time.realtimeSinceStartupAsDouble < deadline)
                    { service.Tick(); yield return null; }
                    StopOwnedPlaybacks();
                    service.Tick();
                    if (warnings.Count > 0) break;
                }
                Assert.That(service.IsAvailable, Is.True, service.Diagnostic);
                Assert.That(warnings, Is.Empty);
                var keys = service.DiagnosticMissingJapaneseKeys.ToArray();
                Assert.That(keys, Is.Not.Empty);
                Assert.That(keys, Is.Unique);
                CollectionAssert.IsSubsetOf(keys, catalog.missingJapaneseProgrammerKeys);
                service.ResetPerformanceDiagnostics();
                Assert.That(service.DiagnosticMissingJapaneseKeys, Is.Empty);
            }
            finally { Application.logMessageReceived -= collect; }
        }

        // 无参数。返回 void，读取无声输出设备的实际播放实例，校验已开始的事件在静音及取消静音时同步更新。
        [Test]
        public void PlayingVoiceFollowsMasterWithoutRestarting()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var paths = AssetDatabase.GetDependencies(ScenePath, true).Select(global::AstralOath.Editor.AssetNamePaths.Original).ToArray();
            var json = paths.Single(path => path.EndsWith("/CharacterLab/Configs/catalog.json", StringComparison.Ordinal));
            var catalog = JsonUtility.FromJson<AudioCatalog>(AssetDatabase.LoadAssetAtPath<TextAsset>(json).text);
            var actor = catalog.characters.Single(row => row.id == "c2049");
            var banks = catalog.sharedBanks.Where(key => !key.Contains("/ja/") || key == actor.voiceBankAddress)
                .ToDictionary(key => key, key => AssetDatabase.LoadAssetAtPath<TextAsset>(
                    paths.Single(path => Path.GetFileName(path) == Path.GetFileName(key) + ".bytes")));
            service = new FmodCharacterAudioService(CancellationToken.None);
            service.InitializeAsync(new SceneBanks(banks), banks.Keys, catalog.missingJapaneseProgrammerKeys, null, 1).GetAwaiter().GetResult();
            var core = (FMOD.System)typeof(FmodCharacterAudioService).GetField("core", flags).GetValue(service);
            if (!Application.isBatchMode) Assert.That(core.setOutput(FMOD.OUTPUTTYPE.NOSOUND), Is.EqualTo(FMOD.RESULT.OK));
            Assert.That(core.getOutput(out var device), Is.EqualTo(FMOD.RESULT.OK));
            Assert.That(device, Is.EqualTo(FMOD.OUTPUTTYPE.NOSOUND));
            if (Application.isBatchMode) Assert.That(AudioListener.volume, Is.Zero);
            var saved = new[] { "master", "master.mute", "voice", "voice.mute" }.Select(k => "AstralOath.settings." + k)
                .ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null);
            try
            {
                ClientPreferences.SetVolume(AudioBus.Master, 50);
                ClientPreferences.SetVolume(AudioBus.Voice, 60);
                ClientPreferences.SetMuted(AudioBus.Master, false);
                ClientPreferences.SetMuted(AudioBus.Voice, false);
                var voice = service.PlayEvent(actor.skills.Single(row => row.id == "c_chloe_m_skill_03").voiceEventPath);
                playing.Add(voice);
                service.PauseAll(true);
                var instance = (FMOD.Studio.EventInstance)voice.GetType().GetField("instance", flags).GetValue(voice);
                Assert.That(instance.getVolume(out float volume), Is.EqualTo(FMOD.RESULT.OK));
                Assert.That(volume, Is.EqualTo(.3f).Within(.001f));
                ClientPreferences.SetMuted(AudioBus.Master, true);
                service.Tick();
                Assert.That(instance.getVolume(out volume), Is.EqualTo(FMOD.RESULT.OK));
                Assert.That(volume, Is.Zero);
                ClientPreferences.SetMuted(AudioBus.Master, false);
                ClientPreferences.SetVolume(AudioBus.Master, 25);
                service.Tick();
                Assert.That(instance.getVolume(out volume), Is.EqualTo(FMOD.RESULT.OK));
                Assert.That(volume, Is.EqualTo(.15f).Within(.001f));
                ClientPreferences.SetVolume(AudioBus.Voice, 0);
                service.Tick();
                Assert.That(instance.getVolume(out volume), Is.EqualTo(FMOD.RESULT.OK));
                Assert.That(volume, Is.Zero);
            }
            finally
            {
                StopOwnedPlaybacks();
                foreach (var entry in saved)
                    if (entry.Value.HasValue) PlayerPrefs.SetInt(entry.Key, entry.Value.Value);
                    else PlayerPrefs.DeleteKey(entry.Key);
            }
        }

        private static Dictionary<string, TextAsset> PreviewBanks()
        {
            const string sound = "Assets/Game/Modules/CharacterPresentation/Res/Shared/Sounds/Sound/";
            return new[] { "MasterBank", "MasterStringsBank", "Sfx1Bank" }
                .ToDictionary(key => key, key => AssetDatabase.LoadAssetAtPath<TextAsset>(sound + key + ".bytes"));
        }

        [UnityTest]
        public IEnumerator ClosingDuringPreviewBankLoadCancelsAndReleasesTheNativeSystem()
        {
            var banks = PreviewBanks();
            using var owner = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            service = new FmodCharacterAudioService(owner.Token);
            var pending = service.InitializePreviewAsync(new SceneBanks(banks), banks.Keys, null, null, 1);
            Assert.That(pending.IsCompleted, Is.False, "A resident bank must not force a synchronous preview load.");
            owner.Cancel();
            var deadline = Time.realtimeSinceStartupAsDouble + 5d;
            while (!pending.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(pending.IsCanceled, Is.True, pending.Exception?.Message);
            Assert.That(service.IsAvailable, Is.False);
            var studio = (FMOD.Studio.System)typeof(FmodCharacterAudioService).GetField("studio",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(service);
            Assert.That(studio.isValid(), Is.False);
        }

        [Test]
        public void SceneBankDoesNotDuplicateTheLargestBankInManagedMemory()
        {
            var banks = PreviewBanks();
            var source = new SceneBanks(banks);
            var largest = banks["Sfx1Bank"].GetData<byte>().Length;
            Assert.That(largest, Is.GreaterThan(32 * 1024 * 1024));
            service = new FmodCharacterAudioService(CancellationToken.None);
            GC.Collect();
            var start = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            var watch = Stopwatch.StartNew();
            // The fixture resolves every asset synchronously, so unrelated frames
            // and asynchronous editor work do not form part of this measurement.
            service.InitializeAsync(source, banks.Keys).GetAwaiter().GetResult();
            watch.Stop();
            long growth = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - start;
            UnityEngine.Debug.Log($"SUMMON_BANK largestBytes={largest} managedGrowth={growth} ms={watch.Elapsed.TotalMilliseconds:F2}");
            Assert.That(service.IsAvailable, Is.True, service.Diagnostic);
            Assert.That(growth, Is.LessThan(largest / 2), "The audio handoff must not materialize TextAsset.bytes for an entire bank.");
        }

        [UnityTest]
        public IEnumerator NineSkillsPlayOriginalEventsThreeTimesAndReportNativeCosts()
        {
            // Read the authored scene's dependency closure without creating BattleHudPreview.
            // Loading the full scene would already create another FMOD system and warm samples.
            var dependencies = AssetDatabase.GetDependencies(ScenePath, true).Select(global::AstralOath.Editor.AssetNamePaths.Original).ToArray();
            var catalogPath = dependencies.Single(path => path.EndsWith("/CharacterLab/Configs/catalog.json", StringComparison.Ordinal));
            var catalogAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(catalogPath);
            Assert.That(catalogAsset, Is.Not.Null);
            var catalog = JsonUtility.FromJson<AudioCatalog>(catalogAsset.text);
            Assert.That(catalog?.sharedBanks, Is.Not.Null.And.Not.Empty);
            var banks = new Dictionary<string, TextAsset>(StringComparer.Ordinal);
            foreach (string address in catalog.sharedBanks)
            {
                string filename = Path.GetFileName(address) + ".bytes";
                string path = dependencies.Single(item => Path.GetFileName(item) == filename);
                banks.Add(address, AssetDatabase.LoadAssetAtPath<TextAsset>(path));
                Assert.That(banks[address], Is.Not.Null, address);
            }
            string impactPath = dependencies.SingleOrDefault(item => Path.GetFileName(item) == "gerneal.bank.bytes");
            if (impactPath != null && !catalog.sharedBanks.Contains("characterlab/source/sound/gerneal.bank"))
                banks.Add("battlescene/source/sound/gerneal.bank", AssetDatabase.LoadAssetAtPath<TextAsset>(impactPath));
            var skills = catalog.characters.Where(character =>
                    character.id == "c1001" || character.id == "c1005" || character.id == "c1062")
                .SelectMany(character => character.skills).ToArray();
            Assert.That(skills.Length, Is.EqualTo(9));
            Assert.That(skills.Select(skill => skill.id).Distinct().Count(), Is.EqualTo(9));
            service = new FmodCharacterAudioService(CancellationToken.None) { CapturePerformanceDiagnostics = true };
            var watch = Stopwatch.StartNew();
            var initialization = service.InitializeAsync(new SceneBanks(banks), banks.Keys);
            double loadDeadline = Time.realtimeSinceStartupAsDouble + 30d;
            while (!initialization.IsCompleted)
            {
                Assert.That(Time.realtimeSinceStartupAsDouble, Is.LessThan(loadDeadline), "FMOD initialization exceeded 30 seconds.");
                yield return null;
            }
            initialization.GetAwaiter().GetResult();
            watch.Stop();
            Assert.That(service.IsAvailable, Is.True, service.Diagnostic);
            var reports = new List<string> { $"PERF FMOD InitializeMs={watch.Elapsed.TotalMilliseconds:F3} Banks={banks.Count}" };
            int totalCallbacks = 0;
            foreach (var skill in skills)
            for (int pass = 0; pass < 3; pass++)
            {
                yield return null;
                service.ResetPerformanceDiagnostics();
                int collections = GC.CollectionCount(0);
                double framePeak = 0;
                int frames = 0;
                var startTimes = new double[2];
                var paths = new[] { skill.eventPath, skill.voiceEventPath };
                for (int index = 0; index < paths.Length; index++)
                {
                    Assert.That(paths[index], Is.Not.Null.And.Not.Empty, skill.id);
                    watch.Restart();
                    playing.Add(service.PlayEvent(paths[index]));
                    watch.Stop();
                    startTimes[index] = watch.Elapsed.TotalMilliseconds;
                }
                double deadline = Time.realtimeSinceStartupAsDouble + 30d;
                do
                {
                    yield return null;
                    framePeak = Math.Max(framePeak, Time.unscaledDeltaTime * 1000d);
                    frames++;
                    service.Tick();
                    Assert.That(service.IsAvailable, Is.True, service.Diagnostic);
                    Assert.That(Time.realtimeSinceStartupAsDouble, Is.LessThan(deadline), skill.id + " native events did not finish within 30 seconds.");
                } while (service.DiagnosticActivePlaybackCount != 0);

                int callbacks = service.ProgrammerCreateSoundCount;
                totalCallbacks += callbacks;
                Assert.That(callbacks, Is.GreaterThan(0), skill.id + " must execute the source event's actual randomized programmer sound.");
                string selectedKeys = string.Join(",", service.DiagnosticSoundKeys.OrderBy(key => key, StringComparer.Ordinal));
                reports.Add($"PERF FMOD {skill.id} Pass={pass} EffectEventMs={startTimes[0]:F3} VoiceEventMs={startTimes[1]:F3} " +
                    $"PlayEventPeakMs={service.PeakPlayEventMilliseconds:F3} UpdatePeakMs={service.PeakUpdateMilliseconds:F3} " +
                    $"TickPeakMs={service.PeakTickMilliseconds:F3} CreateSoundPeakMs={service.PeakCreateSoundMilliseconds:F3} " +
                    $"CallbackPeakMs={service.PeakProgrammerCallbackMilliseconds:F3} CallbackCount={callbacks} Keys={selectedKeys} " +
                    $"FrameMaxMs={framePeak:F3} Frames={frames} GC0Delta={GC.CollectionCount(0) - collections}");
                StopOwnedPlaybacks();
                service.Tick();
                Assert.That(service.DiagnosticActivePlaybackCount, Is.Zero);
            }
            Assert.That(totalCallbacks, Is.GreaterThanOrEqualTo(27));
            // Keep Console work outside all measurement windows.
            foreach (string report in reports) UnityEngine.Debug.Log(report);
        }

        private void StopOwnedPlaybacks()
        {
            foreach (var playback in playing) { playback.Stop(); playback.Dispose(); }
            playing.Clear();
        }

        [TearDown]
        public void Cleanup()
        {
            StopOwnedPlaybacks();
            service?.Dispose();
            service = null;
        }

        private sealed class SceneBanks : IAssetService
        {
            private readonly IReadOnlyDictionary<string, TextAsset> banks;
            public SceneBanks(IReadOnlyDictionary<string, TextAsset> banks) => this.banks = banks;
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object
            {
                scope.Token.ThrowIfCancellationRequested();
                if (banks.TryGetValue(address, out var bank) && bank is T asset) return Task.FromResult(asset);
                throw new InvalidDataException("Missing scene audio bank " + address);
            }
        }
        [Serializable] private sealed class AudioCatalog { public AudioCharacter[] characters; public string[] sharedBanks; public string[] missingJapaneseProgrammerKeys; }
        [Serializable] private sealed class AudioCharacter { public string id; public string voiceBankAddress; public AudioSkill[] skills; }
        [Serializable] private sealed class AudioSkill { public string id; public string eventPath; public string voiceEventPath; }
    }
}
#endif
