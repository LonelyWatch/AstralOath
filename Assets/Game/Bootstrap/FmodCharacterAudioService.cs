using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using Unity.Profiling;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace AstralOath.Client.Bootstrap
{
    // Scene-owned bank/event lifetime. No RuntimeManager singleton or network dependency.
    public sealed class FmodCharacterAudioService : ICharacterAudioService, IDisposable
    {
        private FMOD.Studio.System studio;
        private FMOD.System core;
        private readonly List<FMOD.Studio.Bank> banks = new List<FMOD.Studio.Bank>();
        private readonly HashSet<Playback> active = new HashSet<Playback>();
        private int volumeRevision;
        private readonly HashSet<Playback> callbackOwners = new HashSet<Playback>();
        private readonly List<Playback> finished = new List<Playback>();
        private readonly BindingScope assetsLifetime;
        private readonly HashSet<string> missingJapaneseKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, string>> japaneseAliases =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        [Serializable, UnityEngine.Scripting.Preserve]
        public sealed class JapaneseProgrammerAlias
        {
            public string eventPath;
            public string requestedKey;
            public string audioTableKey;
        }
        private const string KayronSkillThreeVoice = "event:/voc/skill/c_kylon_skill_03";
        private const string KayronSkillThreeStuckTake = "voc_c1023_skill3_2";
        // The r4262 event keeps this take active after its last audible sample (~8.7 s).
        // Use native playback time so pausing does not consume the release margin.
        private const int KayronSkillThreeReleaseMilliseconds = 11000;
        private static readonly byte[] SilentProgrammerPcm = new byte[320]; // 20 ms, 8 kHz, mono PCM16.
        private bool disposed;
        private bool initializationStarted;
#if UNITY_ANDROID && !UNITY_EDITOR
        private const string AndroidBridge = "com.unity3d.player.AstralFmod";
        private bool ownsAndroidAudio;
#endif
        private string diagnostic = "FMOD 尚未初始化";
        private string callbackError;
        public bool IsAvailable { get; private set; }
        public string Diagnostic => callbackError ?? diagnostic;
        private static readonly FMOD.Studio.EVENT_CALLBACK ProgrammerCallback = OnProgrammerSound;
        private static readonly ProfilerMarker InitializeMarker = new ProfilerMarker("Astral.Audio.InitializeNative");
        private static readonly ProfilerMarker BankMarker = new ProfilerMarker("Astral.Audio.LoadBankMemory");
        private static readonly ProfilerMarker EventMarker = new ProfilerMarker("Astral.Audio.PlayEvent");
        private static readonly ProfilerMarker UpdateMarker = new ProfilerMarker("Astral.Audio.StudioUpdate");
        private static readonly ProfilerMarker LookupMarker = new ProfilerMarker("Astral.Audio.GetSoundInfo");
        private static readonly ProfilerMarker SoundMarker = new ProfilerMarker("Astral.Audio.CreateSound");
        private static readonly ProfilerMarker CallbackMarker = new ProfilerMarker("Astral.Audio.ProgrammerCallback");
        private static readonly ProfilerMarker TickMarker = new ProfilerMarker("Astral.Audio.Tick");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Opt-in, bounded by an explicit measurement window. Never log from the audio hot path.
        public bool CapturePerformanceDiagnostics { get; set; }
        public double PeakPlayEventMilliseconds { get; private set; }
        public double PeakUpdateMilliseconds { get; private set; }
        public double PeakCreateSoundMilliseconds { get; private set; }
        public double PeakProgrammerCallbackMilliseconds { get; private set; }
        public double PeakTickMilliseconds { get; private set; }
        public int ProgrammerCreateSoundCount { get; private set; }
        public int DiagnosticActivePlaybackCount => active.Count;
        private readonly HashSet<string> diagnosticSoundKeys = new HashSet<string>(StringComparer.Ordinal);
        public IEnumerable<string> DiagnosticSoundKeys => diagnosticSoundKeys;
        private readonly HashSet<string> diagnosticMissingJapaneseKeys = new HashSet<string>(StringComparer.Ordinal);
        public IEnumerable<string> DiagnosticMissingJapaneseKeys => diagnosticMissingJapaneseKeys;

        // 开始新的原生音频采样窗口。无参数，返回 void，保留目录缺段白名单，清除本轮实测记录。
        public void ResetPerformanceDiagnostics()
        {
            PeakPlayEventMilliseconds = PeakUpdateMilliseconds = PeakCreateSoundMilliseconds = 0;
            PeakProgrammerCallbackMilliseconds = PeakTickMilliseconds = 0;
            ProgrammerCreateSoundCount = 0;
            diagnosticSoundKeys.Clear();
            diagnosticMissingJapaneseKeys.Clear();
        }
#endif
        private static double ElapsedMilliseconds(long started) =>
            (Stopwatch.GetTimestamp() - started) * (1000d / Stopwatch.Frequency);

        private void UpdateStudio(string operation)
        {
            using var marker = UpdateMarker.Auto();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            long started = CapturePerformanceDiagnostics ? Stopwatch.GetTimestamp() : 0;
#endif
            try { Check(studio.update(), operation); }
            finally
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (started != 0) PeakUpdateMilliseconds = Math.Max(PeakUpdateMilliseconds, ElapsedMilliseconds(started));
#endif
            }
        }

        private FMOD.RESULT GetSoundInfo(string key, out FMOD.Studio.SOUND_INFO info)
        {
            using var marker = LookupMarker.Auto();
            return studio.getSoundInfo(key, out info);
        }

        private FMOD.RESULT CreateSound(ref FMOD.Studio.SOUND_INFO info, out FMOD.Sound sound)
        {
            using var marker = SoundMarker.Auto();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            long started = CapturePerformanceDiagnostics ? Stopwatch.GetTimestamp() : 0;
#endif
            try { return core.createSound(info.name_or_data, info.mode | FMOD.MODE.CREATESAMPLE | FMOD.MODE.LOOP_OFF, ref info.exinfo, out sound); }
            finally
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (started != 0) PeakCreateSoundMilliseconds = Math.Max(PeakCreateSoundMilliseconds, ElapsedMilliseconds(started));
#endif
            }
        }

        public FmodCharacterAudioService(CancellationToken token) => assetsLifetime = new BindingScope(token);

        public Task InitializeAsync(IAssetService assets, IEnumerable<string> addresses) =>
            InitializeAsync(assets, addresses, null);

        public Task InitializeAsync(IAssetService assets, IEnumerable<string> addresses, IEnumerable<string> absentJapaneseKeys) =>
            InitializeAsync(assets, addresses, absentJapaneseKeys, null);

        public Task InitializeAsync(IAssetService assets, IEnumerable<string> addresses,
            IEnumerable<string> absentJapaneseKeys, IEnumerable<JapaneseProgrammerAlias> aliases) =>
            InitializeAsync(assets, addresses, absentJapaneseKeys, aliases, 0);

        // Zero preserves the native default for battles and replays. Independent previews opt in.
        public Task InitializeAsync(IAssetService assets, IEnumerable<string> addresses,
            IEnumerable<string> absentJapaneseKeys, IEnumerable<JapaneseProgrammerAlias> aliases, uint randomSeed)
            => InitializeBanksAsync(assets, addresses, absentJapaneseKeys, aliases, randomSeed, false);

        public Task InitializePreviewAsync(IAssetService assets, IEnumerable<string> addresses,
            IEnumerable<string> absentJapaneseKeys, IEnumerable<JapaneseProgrammerAlias> aliases, uint randomSeed)
            => InitializeBanksAsync(assets, addresses, absentJapaneseKeys, aliases, randomSeed, true);

        // assets（IAssetService）加载 addresses（字符串序列）中的库。absentJapaneseKeys（字符串序列）与 aliases（JapaneseProgrammerAlias 序列）登记日语缺段与别名。
        // randomSeed（uint）和 preview（bool）控制预览随机种子及异步加载。
        // 返回的任务在所有库就绪时完成，失败时同时释放 Studio 和已获取的 Android 设备监听。
        private async Task InitializeBanksAsync(IAssetService assets, IEnumerable<string> addresses,
            IEnumerable<string> absentJapaneseKeys, IEnumerable<JapaneseProgrammerAlias> aliases, uint randomSeed, bool preview)
        {
            if (disposed) throw new ObjectDisposedException(nameof(FmodCharacterAudioService));
            if (initializationStarted) throw new InvalidOperationException("FMOD 初始化只能执行一次");
            initializationStarted = true;
            try
            {
                foreach (string key in absentJapaneseKeys ?? Array.Empty<string>())
                {
                    if (string.IsNullOrWhiteSpace(key) || !key.StartsWith("voc_", StringComparison.Ordinal) ||
                        !string.Equals(key, JapaneseAudioTableKey(key), StringComparison.Ordinal) || !missingJapaneseKeys.Add(key))
                        throw new InvalidOperationException("无效的缺失日语音频键：" + key);
                }
                RegisterJapaneseAliases(aliases);
                // A Profiler scope must not cross await: native initialization is one synchronous segment.
                using (InitializeMarker.Auto())
                {
#if UNITY_ANDROID && !UNITY_EDITOR
                    using (var bridge = new AndroidJavaClass(AndroidBridge))
                        bridge.CallStatic("acquire");
                    ownsAndroidAudio = true;
#endif
                    Check(FMOD.Studio.System.create(out studio), "create");
                    Check(studio.getCoreSystem(out core), "getCoreSystem");
#if UNITY_EDITOR
                    // FMOD 使用独立的输出设备，不受 Unity AudioListener 的音量控制。
                    if (Application.isBatchMode) Check(core.setOutput(FMOD.OUTPUTTYPE.NOSOUND), "silent test output");
#endif
                    Check(core.getVersion(out uint version), "getVersion");
                    if (version != FMOD.VERSION.number)
                        throw new InvalidOperationException($"FMOD 版本不符：{version:x8}，需要 {FMOD.VERSION.number:x8}");
                    if (randomSeed != 0)
                    {
                        var settings = new FMOD.ADVANCEDSETTINGS { randomSeed = randomSeed };
                        Check(core.setAdvancedSettings(ref settings), "set random seed");
                    }
                    Check(studio.initialize(128, FMOD.Studio.INITFLAGS.SYNCHRONOUS_UPDATE,
                        FMOD.INITFLAGS.NORMAL, IntPtr.Zero), "initialize");
                }
                foreach (string address in addresses.Distinct(StringComparer.Ordinal))
                {
                    assetsLifetime.Token.ThrowIfCancellationRequested();
                    var bytes = await assets.LoadAsync<TextAsset>(address, assetsLifetime);
                    assetsLifetime.Token.ThrowIfCancellationRequested();
                    var flags = preview ? FMOD.Studio.LOAD_BANK_FLAGS.NONBLOCKING : FMOD.Studio.LOAD_BANK_FLAGS.NORMAL;
                    FMOD.Studio.Bank bank;
                    using (BankMarker.Auto())
                    {
                        Check(LoadBank(bytes, flags, out bank), address);
                        banks.Add(bank);
                    }
                    if (preview) await WaitForBankAsync(bank, address, assetsLifetime.Token);
                }
                Check(studio.flushCommands(), "flushCommands");
                foreach (var entry in japaneseAliases)
                {
                    Check(studio.getEvent(entry.Key, out _), "Japanese alias event " + entry.Key);
                    foreach (string key in entry.Value.Values)
                        Check(GetSoundInfo(key, out _), "Japanese alias target " + key);
                }
                IsAvailable = true;
                diagnostic = "FMOD 2.03.15 / 日语音频库已加载";
            }
            catch (Exception ex)
            {
                diagnostic = "FMOD 初始化失败：" + ex.Message;
                Dispose();
                throw;
            }
        }

        private async Task WaitForBankAsync(FMOD.Studio.Bank bank, string address, CancellationToken token)
        {
            var deadline = Time.realtimeSinceStartupAsDouble + 10d;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                Check(bank.getLoadingState(out var state), address);
                if (state == FMOD.Studio.LOADING_STATE.LOADED) return;
                if (state != FMOD.Studio.LOADING_STATE.LOADING)
                    throw new InvalidOperationException($"FMOD bank {address}: {state}");
                if (Time.realtimeSinceStartupAsDouble >= deadline) throw new TimeoutException(address);
                // This service owns a synchronous-update Studio system. Pump only
                // on its owner thread and never expose a partially loaded bank.
                Check(studio.update(), "update");
                await Task.Yield();
            }
        }

        private unsafe FMOD.RESULT LoadBank(TextAsset asset, FMOD.Studio.LOAD_BANK_FLAGS flags, out FMOD.Studio.Bank bank)
        {
            // GetData borrows the TextAsset's native storage. Both FMOD overloads use
            // LOAD_MEMORY, so the synchronous call makes FMOD's own copy before it
            // returns. Never retain this pointer or use it for LOAD_MEMORY_POINT.
            var data = asset.GetData<byte>();
            if (data.Length == 0)
            {
                bank = default;
                return FMOD.RESULT.ERR_FILE_BAD;
            }
            var pointer = (IntPtr)NativeArrayUnsafeUtility.GetUnsafeReadOnlyPtr(data);
            var result = studio.loadBankMemory(pointer, data.Length, flags, out bank);
            GC.KeepAlive(asset);
            return result;
        }

        private void RegisterJapaneseAliases(IEnumerable<JapaneseProgrammerAlias> aliases)
        {
            foreach (var alias in aliases ?? Array.Empty<JapaneseProgrammerAlias>())
            {
                if (alias == null || string.IsNullOrWhiteSpace(alias.eventPath) ||
                    !alias.eventPath.StartsWith("event:/voc/", StringComparison.Ordinal) ||
                    !IsCanonicalVoiceKey(alias.requestedKey) || !IsCanonicalVoiceKey(alias.audioTableKey) ||
                    alias.requestedKey == alias.audioTableKey || missingJapaneseKeys.Contains(alias.audioTableKey))
                    throw new InvalidOperationException("无效的日语音频键映射");
                if (!japaneseAliases.TryGetValue(alias.eventPath, out var keys))
                    japaneseAliases.Add(alias.eventPath, keys = new Dictionary<string, string>(StringComparer.Ordinal));
                if (!keys.TryAdd(alias.requestedKey, alias.audioTableKey))
                    throw new InvalidOperationException("重复的日语音频键映射：" + alias.eventPath + "/" + alias.requestedKey);
            }
        }

        private static bool IsCanonicalVoiceKey(string key) =>
            !string.IsNullOrWhiteSpace(key) && key.StartsWith("voc_", StringComparison.Ordinal) &&
            string.Equals(key, JapaneseAudioTableKey(key), StringComparison.Ordinal);

        public ICharacterAudioPlayback PlayEvent(string eventPath)
        {
            using var marker = EventMarker.Auto();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            long started = CapturePerformanceDiagnostics ? Stopwatch.GetTimestamp() : 0;
#endif
            try { return PlayEventCore(eventPath); }
            finally
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (started != 0) PeakPlayEventMilliseconds = Math.Max(PeakPlayEventMilliseconds, ElapsedMilliseconds(started));
#endif
            }
        }

        // eventPath（string）为事件地址，返回随全局和分组音量变化的 ICharacterAudioPlayback 实例。
        private ICharacterAudioPlayback PlayEventCore(string eventPath)
        {
            RequireReady();
            if (string.IsNullOrWhiteSpace(eventPath)) throw new ArgumentException("音频事件路径为空", nameof(eventPath));
            eventPath = eventPath.Replace('\\', '/');
            if (!eventPath.StartsWith("event:/", StringComparison.Ordinal)) eventPath = "event:/" + eventPath.TrimStart('/');
            Check(studio.getEvent(eventPath, out var description), eventPath);
            Check(description.createInstance(out var instance), "createInstance");
            var bus = eventPath.StartsWith("event:/voc/", StringComparison.Ordinal) ? AudioBus.Voice : AudioBus.Battle;
            var playback = new Playback(this, instance, bus, japaneseAliases.GetValueOrDefault(eventPath),
                eventPath == KayronSkillThreeVoice);
            try
            {
                playback.AttachProgrammerCallback();
                active.Add(playback);
                playback.ApplyVolume();
                Check(instance.start(), "start " + eventPath);
                UpdateStudio("update");
                return playback;
            }
            catch { playback.Dispose(); throw; }
        }

        public ICharacterAudioPlayback PlayVoice(string audioTableKey)
        {
            RequireReady();
            if (string.IsNullOrWhiteSpace(audioTableKey)) throw new ArgumentException("语音 key 为空", nameof(audioTableKey));
            Check(GetSoundInfo(audioTableKey, out var info), "getSoundInfo " + audioTableKey);
            Check(CreateSound(ref info, out var sound), "createSound " + audioTableKey);
            try
            {
                var selected = sound;
                if (info.subsoundindex >= 0) Check(sound.getSubSound(info.subsoundindex, out selected), "getSubSound");
                Check(core.playSound(selected, default, true, out var channel), "playSound");
                try
                {
                    Check(channel.setVolume(ClientPreferences.Gain(AudioBus.Voice)), "voice volume");
                    Check(channel.setPaused(false), "play voice");
                }
                catch { channel.stop(); throw; }
                var playback = new Playback(this, sound, channel);
                active.Add(playback);
                return playback;
            }
            catch { sound.release(); throw; }
        }

        // paused（bool）控制当前场景音频的暂停与恢复。恢复前先应用暂停期间的音量变更，无返回值。
        public void PauseAll(bool paused)
        {
            if (!IsAvailable || disposed) return;
            if (!paused) RefreshVolumes();
            foreach (var playback in active) playback.Pause(paused);
            UpdateStudio("pause update");
        }

        public void Tick()
        {
            using var marker = TickMarker.Auto();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            long started = CapturePerformanceDiagnostics ? Stopwatch.GetTimestamp() : 0;
#endif
            try { TickCore(); }
            finally
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (started != 0) PeakTickMilliseconds = Math.Max(PeakTickMilliseconds, ElapsedMilliseconds(started));
#endif
            }
        }

        // 仅在偏好变化时更新本场景尚在播放的事件及独立语音通道。无参数，无返回值。
        private void RefreshVolumes()
        {
            if (volumeRevision == ClientPreferences.Revision) return;
            foreach (var playback in active)
                if (!playback.HasFinished()) playback.ApplyVolume();
            volumeRevision = ClientPreferences.Revision;
        }

        // 更新同步音频系统并释放播完的实例。无参数，返回 void，真实回调错误由更新逻辑上报。
        private void TickCore()
        {
            if (!IsAvailable || disposed) return;
            RefreshVolumes();
            UpdateStudio("update");
            // Collect first: Dispose removes the instance from active. Reuse storage across frames.
            finished.Clear();
            foreach (var playback in active)
                if (playback.HasFinished()) finished.Add(playback);
            foreach (var playback in finished) playback.Dispose();
            finished.Clear();
            if (callbackError != null)
            {
                diagnostic = callbackError;
                // Dispose from the main-thread Tick after native callbacks return. Merely
                // disabling Tick would strand queued stops with SYNCHRONOUS_UPDATE.
                Dispose();
            }
        }

        internal void DisableAfterRuntimeFailure(Exception error)
        {
            if (error == null) throw new ArgumentNullException(nameof(error));
            diagnostic = "FMOD 运行期失败：" + error.Message;
            callbackError = diagnostic;
            Dispose();
        }
        private void RequireReady()
        {
            if (disposed) throw new ObjectDisposedException(nameof(FmodCharacterAudioService));
            if (!IsAvailable) throw new InvalidOperationException(Diagnostic);
        }

        private static void Check(FMOD.RESULT result, string operation)
        {
            if (result != FMOD.RESULT.OK)
                throw new InvalidOperationException($"FMOD {operation}: {result} ({FMOD.Error.String(result)})");
        }

        // 根据 type（FMOD.Studio.EVENT_CALLBACK_TYPE）创建或释放语音。eventPtr（IntPtr）为事件实例，
        // parameters（IntPtr）为事件参数，返回 FMOD.RESULT 表示处理结果，真实异常写入回调诊断。
        [AOT.MonoPInvokeCallback(typeof(FMOD.Studio.EVENT_CALLBACK))]
        private static FMOD.RESULT OnProgrammerSound(FMOD.Studio.EVENT_CALLBACK_TYPE type, IntPtr eventPtr, IntPtr parameters)
        {
            using var marker = CallbackMarker.Auto();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            long started = Stopwatch.GetTimestamp();
#endif
            Playback playback = null;
            try
            {
                var instance = new FMOD.Studio.EventInstance(eventPtr);
                var result = instance.getUserData(out var user);
                if (result != FMOD.RESULT.OK || user == IntPtr.Zero) return result;
                var handle = GCHandle.FromIntPtr(user);
                playback = handle.Target as Playback;
                if (playback == null) return FMOD.RESULT.ERR_INVALID_HANDLE;
                if (type == FMOD.Studio.EVENT_CALLBACK_TYPE.CREATE_PROGRAMMER_SOUND)
                {
                    var properties = Marshal.PtrToStructure<FMOD.Studio.PROGRAMMER_SOUND_PROPERTIES>(parameters);
                    string requestedKey = properties.name;
                    string canonicalKey = JapaneseAudioTableKey(requestedKey);
                    string key = playback.ResolveJapaneseKey(canonicalKey);
                    var lookup = playback.owner.GetSoundInfo(key, out var info);
                    if (lookup == FMOD.RESULT.ERR_EVENT_NOTFOUND && playback.owner.missingJapaneseKeys.Contains(key))
                    {
                        // Give FMOD a valid silent sound so it can continue the source event timeline.
                        // The destroy callback owns this handle just like an ordinary programmer sound.
                        var silence = new FMOD.CREATESOUNDEXINFO
                        {
                            cbsize = Marshal.SizeOf<FMOD.CREATESOUNDEXINFO>(), length = (uint)SilentProgrammerPcm.Length,
                            defaultfrequency = 8000, numchannels = 1, format = FMOD.SOUND_FORMAT.PCM16
                        };
                        Check(playback.owner.core.createSound(SilentProgrammerPcm,
                            FMOD.MODE.OPENRAW | FMOD.MODE.OPENMEMORY | FMOD.MODE.CREATESAMPLE | FMOD.MODE.LOOP_NORMAL,
                            ref silence, out var silentSound), "programmer create silent interval");
                        properties.sound = silentSound.handle;
                        properties.subsoundIndex = -1;
                        Marshal.StructureToPtr(properties, parameters, false);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                        // 仅记录目录已声明且实际缺失的原段；其他查找错误继续交给下方 Check。
                        if (playback.owner.CapturePerformanceDiagnostics)
                            playback.owner.diagnosticMissingJapaneseKeys.Add(key);
#endif
                        return FMOD.RESULT.OK;
                    }
                    Check(lookup, "Japanese programmer key " + key);
                    Check(playback.owner.CreateSound(ref info, out var sound), "programmer createSound");
                    playback.ObserveProgrammerKey(key);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if (playback.owner.CapturePerformanceDiagnostics)
                    {
                        playback.owner.ProgrammerCreateSoundCount++;
                        playback.owner.diagnosticSoundKeys.Add(key);
                    }
#endif
                    properties.sound = sound.handle;
                    properties.subsoundIndex = info.subsoundindex;
                    Marshal.StructureToPtr(properties, parameters, false);
                }
                else if (type == FMOD.Studio.EVENT_CALLBACK_TYPE.DESTROY_PROGRAMMER_SOUND)
                {
                    var properties = Marshal.PtrToStructure<FMOD.Studio.PROGRAMMER_SOUND_PROPERTIES>(parameters);
                    if (properties.sound != IntPtr.Zero) new FMOD.Sound(properties.sound).release();
                }
                else if (type == FMOD.Studio.EVENT_CALLBACK_TYPE.DESTROYED)
                {
                    playback.nativeDestroyed = true;
                    instance.setUserData(IntPtr.Zero);
                    if (handle.IsAllocated) handle.Free();
                    playback.hasHandle = false;
                    playback.owner.callbackOwners.Remove(playback);
                }
                return FMOD.RESULT.OK;
            }
            catch (Exception ex)
            {
                if (playback != null) playback.owner.callbackError = "FMOD 回调失败：" + ex.Message;
                return FMOD.RESULT.ERR_INTERNAL;
            }
            finally
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (playback?.owner.CapturePerformanceDiagnostics == true)
                    playback.owner.PeakProgrammerCallbackMilliseconds = Math.Max(
                        playback.owner.PeakProgrammerCallbackMilliseconds, ElapsedMilliseconds(started));
#endif
            }
        }

        private static string JapaneseAudioTableKey(string requestedKey)
        {
            if (string.IsNullOrWhiteSpace(requestedKey))
                throw new ArgumentException("Programmer sound key is empty", nameof(requestedKey));
            // These locale markers occur in the imported source event tables; no arbitrary
            // parenthesized suffix is stripped and a missing canonical key remains an error.
            foreach (string suffix in new[] { "(zhs)", "(en)", "(kr)", "(ja)", "(zht)", "(zl)" })
                if (requestedKey.EndsWith(suffix, StringComparison.Ordinal))
                    return requestedKey.Substring(0, requestedKey.Length - suffix.Length);
            return requestedKey;
        }

        // 无参数，无返回值。先释放所有事件与 Studio 系统，再放开本实例持有的设备监听和资源。
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            IsAvailable = false;
            var releasing = active.ToArray();
            foreach (var playback in releasing) playback.Dispose();
            if (studio.isValid())
            {
                studio.flushCommands();
                studio.update();
                for (int i = banks.Count - 1; i >= 0; --i) banks[i].unload();
                studio.release();
                studio.clearHandle();
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            if (ownsAndroidAudio)
            {
                ownsAndroidAudio = false;
                using var bridge = new AndroidJavaClass(AndroidBridge);
                bridge.CallStatic("release");
            }
#endif
            // After system release no native callback can retain these handles.
            foreach (var playback in callbackOwners.ToArray()) playback.FreeHandleAfterSystemRelease();
            callbackOwners.Clear();
            active.Clear(); finished.Clear(); banks.Clear(); assetsLifetime.Dispose();
        }

        private sealed class Playback : ICharacterAudioPlayback
        {
            internal readonly FmodCharacterAudioService owner;
            private FMOD.Studio.EventInstance instance;
            private FMOD.Sound sound;
            private FMOD.Channel channel;
            private readonly bool isEvent;
            private readonly AudioBus bus = AudioBus.Voice;
            private readonly IReadOnlyDictionary<string, string> japaneseAliases;
            private readonly bool mayHaveStuckKayronTake;
            private volatile bool hasStuckKayronTake;
            private bool disposed;
            internal bool nativeDestroyed;
            internal bool hasHandle;
            private GCHandle handle;
            // owner（FmodCharacterAudioService）管理 instance（FMOD 事件实例）和 bus（AudioBus 音轨）。
            // japaneseAliases（只读字符串映射）解析日语别名，mayHaveStuckKayronTake（bool）启用异常音轨回收。构造无返回值。
            internal Playback(FmodCharacterAudioService owner, FMOD.Studio.EventInstance instance, AudioBus bus,
                IReadOnlyDictionary<string, string> japaneseAliases, bool mayHaveStuckKayronTake)
            {
                this.owner = owner;
                this.instance = instance;
                this.bus = bus;
                this.japaneseAliases = japaneseAliases;
                this.mayHaveStuckKayronTake = mayHaveStuckKayronTake;
                isEvent = true;
            }

            internal void ObserveProgrammerKey(string key)
            {
                if (mayHaveStuckKayronTake && key == KayronSkillThreeStuckTake) hasStuckKayronTake = true;
            }

            internal string ResolveJapaneseKey(string key) =>
                japaneseAliases != null && japaneseAliases.TryGetValue(key, out var alias) ? alias : key;
            internal Playback(FmodCharacterAudioService owner, FMOD.Sound sound, FMOD.Channel channel)
            { this.owner = owner; this.sound = sound; this.channel = channel; }
            internal void AttachProgrammerCallback()
            {
                handle = GCHandle.Alloc(this); hasHandle = true;
                owner.callbackOwners.Add(this);
                try
                {
                    Check(instance.setUserData(GCHandle.ToIntPtr(handle)), "setUserData");
                    Check(instance.setCallback(ProgrammerCallback, FMOD.Studio.EVENT_CALLBACK_TYPE.CREATE_PROGRAMMER_SOUND |
                        FMOD.Studio.EVENT_CALLBACK_TYPE.DESTROY_PROGRAMMER_SOUND | FMOD.Studio.EVENT_CALLBACK_TYPE.DESTROYED), "setCallback");
                }
                catch { instance.setUserData(IntPtr.Zero); handle.Free(); hasHandle = false; owner.callbackOwners.Remove(this); throw; }
            }
            // 无参数，无返回值。只改本实例增益，不重新开始播放或改变播放进度。
            internal void ApplyVolume()
            {
                float gain = ClientPreferences.Gain(bus);
                var result = isEvent ? instance.setVolume(gain) : channel.setVolume(gain);
                if (!isEvent && (result == FMOD.RESULT.ERR_INVALID_HANDLE || result == FMOD.RESULT.ERR_CHANNEL_STOLEN)) return;
                Check(result, "playback volume");
            }

            public void Pause(bool paused)
            {
                if (disposed) return;
                Check(isEvent ? instance.setPaused(paused) : channel.setPaused(paused), "pause");
            }
            internal bool HasFinished()
            {
                if (disposed) return true;
                if (isEvent)
                {
                    if (nativeDestroyed ||
                        instance.getPlaybackState(out var state) == FMOD.RESULT.OK && state == FMOD.Studio.PLAYBACK_STATE.STOPPED)
                        return true;
                    return hasStuckKayronTake && instance.getTimelinePosition(out int position) == FMOD.RESULT.OK &&
                        position >= KayronSkillThreeReleaseMilliseconds;
                }
                return channel.isPlaying(out bool playing) != FMOD.RESULT.OK || !playing;
            }
            public void Stop() => Dispose();
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (isEvent && instance.isValid() && !nativeDestroyed)
                { instance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE); instance.release(); }
                else if (!isEvent)
                { if (channel.hasHandle()) channel.stop(); if (sound.hasHandle()) sound.release(); }
                owner.active.Remove(this);
            }
            internal void FreeHandleAfterSystemRelease()
            { if (hasHandle) { handle.Free(); hasHandle = false; } }
        }
    }
}
