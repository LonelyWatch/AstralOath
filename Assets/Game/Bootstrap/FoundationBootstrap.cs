using System;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using UnityEngine.Rendering;
#endif
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Updates;
using TMPro;
using UnityEngine;

namespace AstralOath.Client.Bootstrap
{
    public sealed class FoundationBootstrap : MonoBehaviour
    {
        [SerializeField] private Transform viewRoot;
        [SerializeField] private GameButton open;
        [SerializeField] private GameText openLabel;
        [SerializeField] private GameText startupStatus;
        [SerializeField] private AudioSource audioOutput;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [SerializeField] private string baseUrl = "http://localhost:7728";
#else
        [SerializeField] private string baseUrl;
#endif
        [SerializeField] private string textLocale = "zh-Hans";
        [SerializeField] private string voiceLocale = "ja";
        [SerializeField] private bool showGameHome;
        [SerializeField] private TMP_FontAsset entryFont;
        [SerializeField] private string manifestUrl;
        [SerializeField] private string signatureUrl;
        [SerializeField] private TextAsset contentPublicKey;

        private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> BootMessages =
            new Dictionary<string, IReadOnlyDictionary<string, string>>
            {
                ["zh-Hans"] = new Dictionary<string, string>
                {
                    ["foundation.loading"] = "正在加载游戏资源…",
                    ["foundation.load.error"] = "游戏初始化失败，请查看日志。"
                }
            };
        private BindingScope lifetime;
        private IHotUpdateEntry entry;
        private ServiceRegistry sessionServices;
        private bool quitting, quitAllowed;
        private int requestedExitCode;
        private Task shutdownTask;
        private bool displayAwake, displayPaused, displayFocused = true;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private const uint Continuous = 0x80000000, DisplayRequired = 0x00000002;
        private uint previousExecution;
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern uint SetThreadExecutionState(uint flags);
#elif UNITY_ANDROID && !UNITY_EDITOR
        private int previousTimeout;
#endif

        // 由启动对象统一持有，覆盖资源导入、更新、登录和各业务场景。无参数，无返回值。
        private void OnEnable()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            displayFocused = Application.isFocused;
#endif
            KeepDisplayOn(true);
        }

        // 暂停标记与焦点事件可能乱序。paused 为平台暂停状态，返回 void。
        private void OnApplicationPause(bool paused)
        {
            displayPaused = paused;
            KeepDisplayOn(true);
        }

        // focused 表示窗口焦点。安卓软键盘也会触发失焦，在该端只以暂停判定退后台。返回 void。
        private void OnApplicationFocus(bool focused)
        {
#if !UNITY_ANDROID || UNITY_EDITOR
            displayFocused = focused;
#endif
            KeepDisplayOn(true);
        }

        // 组件禁用时交还休眠策略。无参数，无返回值。
        private void OnDisable() => KeepDisplayOn(false);

        // enabled 表示仍持有前台显示请求。只在状态变化时同步，不改动系统电源计划。返回 void。
        private void KeepDisplayOn(bool enabled)
        {
            bool required = enabled && isActiveAndEnabled && !displayPaused && displayFocused && !quitting;
            if (displayAwake == required) return;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            // 只请求显示器保持开启，退出时恢复本线程原有的持续请求，不阻止用户主动休眠。
            if (required)
            {
                previousExecution = SetThreadExecutionState(Continuous | DisplayRequired);
                if (previousExecution == 0) return;
            }
            else SetThreadExecutionState(previousExecution | Continuous);
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (required) previousTimeout = Screen.sleepTimeout;
            Screen.sleepTimeout = required ? SleepTimeout.NeverSleep : previousTimeout;
#endif
            displayAwake = required;
        }

        // 无参数和返回值。登录画面显示前恢复设备帧率，持有退出事件至当前启动对象销毁。
        private void Awake()
        {
            ClientPreferences.ApplyFrameRate();
            Application.wantsToQuit += WantsToQuit;
        }

        private async void Start()
        {
            bool home = showGameHome;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string[] arguments = Environment.GetCommandLineArgs();
            bool startupSmoke = Array.Exists(arguments, arg => arg == "-astral-startup-smoke");
            bool automation = startupSmoke || Array.Exists(arguments, arg => arg == "-astral-demo-echo");
            home &= !automation;
#endif
            var scope = new BindingScope(default);
            var bootLocale = new LocaleService(BootMessages, "zh-Hans", "ja", "ja");
            lifetime = scope;
            StartupContent content = null;
            Action stopLoading = null;
            try
            {
                GameAccountSession account = null;
                bool firstStartup = true;
                stopLoading = EntryHintDelay.BindLoading(startupStatus, bootLocale, scope, "foundation.loading");
                bool recovered = false;
                bool interactive = home;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                string url = Environment.GetEnvironmentVariable("ASTRAL_FOUNDATION_URL");
                var server = new GameServerEndpoint(string.IsNullOrWhiteSpace(url) ? baseUrl : url);
                interactive &= !(Debug.isDebugBuild && Array.Exists(arguments, arg => arg == "-astral-arena-battle-smoke"));
#else
                var server = new GameServerEndpoint(baseUrl);
                if (!home || server.Address.Scheme != Uri.UriSchemeHttps || server.Address.IsLoopback)
                    throw new InvalidOperationException("Missing release game configuration.");
#endif
#if UNITY_EDITOR
                // Isolated arena tests may explicitly skip admission; normal Play always authenticates.
                interactive &= Environment.GetEnvironmentVariable("ASTRAL_TEST_SKIP_ENTRY") != "1";
#endif

                EntryFlow flow = null;
                Task<StartupContent> OpenContent(
                    Func<long, CancellationToken, Task<bool>> confirm,
                    Action<ContentDownloadProgress> report) =>
                    StartupContent.OpenAsync(manifestUrl, signatureUrl, contentPublicKey, scope.Token, message =>
                    {
                        recovered = true;
                        Debug.LogWarning("Foundation content update: " + message);
                    }, confirm, report, () => flow?.TakePackage());
                if (interactive)
                {
                    stopLoading();
                    startupStatus.gameObject.SetActive(false);
                    open.gameObject.SetActive(false);
                    if (entryFont) startupStatus.font = entryFont;
                    using var screen = new EntryScreen(viewRoot, startupStatus);
                    flow = new EntryFlow(new EntryWebClient(server.Address), screen, Application.version, !Application.isEditor);
                    var admission = await flow.OpenAsync(OpenContent, scope.Token);
                    content = admission.content;
                    if (content == null)
                    {
                        Quit(0);
                        return;
                    }
                    if (scope.Token.IsCancellationRequested)
                    {
                        content.Dispose();
                        scope.Token.ThrowIfCancellationRequested();
                    }
                    account = admission.session;
                    flow = null;
                    screen.Hide();
                    startupStatus.gameObject.SetActive(true);
                }
                else content = await OpenContent(null, null);
                if (scope.Token.IsCancellationRequested)
                {
                    content.Dispose();
                    scope.Token.ThrowIfCancellationRequested();
                }

                // 资源和已加载的程序集属于进程，业务实例及所有设备会话服务只属于一次登录。
                scope.Add(content.Dispose);
                stopLoading();
                Type loadedEntry = null;
                while (!scope.Token.IsCancellationRequested)
                {
                    var session = new BindingScope(scope.Token);
                    session.Add(scope.Add(session.Dispose));
                    var services = new ServiceRegistry(session.Token);
                    sessionServices = services;
                    session.Add(services.Dispose);
                    var signal = new LoginReturn();
                    if (account != null) services.Add(account);
                    if (interactive) services.AddBorrowed(signal);
                    services.AddBorrowed(content);
                    services.Add(content.Presentation);
                    if(content.ReplayArchives!=null)services.AddBorrowed<IReplayArchives>(content.ReplayArchives);
                    services.AddBorrowed<IAssetService>(content.Assets);
                    services.AddBorrowed<ISceneAssetService>(content.Assets);
                    services.Add<IConfigService>(new JsonConfigService(content.Assets));
                    services.Add<IAnimationService>(new DotweenAnimations());
                    services.Add(server);
                    services.Add<IEchoService>(new ProtobufEchoService(server.Address.AbsoluteUri));
                    entry = loadedEntry == null ? content.CreateEntry() : (IHotUpdateEntry)Activator.CreateInstance(loadedEntry);
                    loadedEntry = entry.GetType();
                    session.Add(entry.Dispose);
                    await entry.StartAsync(new GameLaunchContext(services, session, viewRoot, open, openLabel,
                        startupStatus, textLocale, voiceLocale, recovered, home));
                    scope.Token.ThrowIfCancellationRequested();
                    services.Add<IAudioService>(new VoiceService(audioOutput, content.Assets, services.Get<ILocaleService>()));
                    if (firstStartup) content.ConfirmStartup();
                    firstStartup = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    Debug.Log($"ASTRAL_CODE_BOOT_OK release={content.ReleaseVersion?.ToString() ?? "builtin"} recovered={recovered}");
                    if (content.ReleaseVersion.HasValue)
                        Debug.Log($"ASTRAL_CONTENT_ACTIVE version={content.ReleaseVersion.Value} recovered={recovered}");
                    if (startupSmoke)
                    {
                        Quit(0);
                        return;
                    }
                    if (automation && !scope.Token.IsCancellationRequested)
                    {
                        EchoResult echo = await entry.EchoAsync();
                        if (echo == null)
                            throw new InvalidOperationException("Echo request failed.");
                        Debug.Log($"ASTRAL_ECHO_OK sequence={echo.Sequence}");
                        int screenshot = Array.IndexOf(arguments, "-astral-demo-screenshot");
                        if (screenshot < 0)
                            Quit(0);
                        else if (screenshot + 1 < arguments.Length)
                            StartCoroutine(CaptureSmokeScreenshot(arguments[screenshot + 1]));
                        else
                            throw new ArgumentException("Provide a PNG path after -astral-demo-screenshot.");
                    }
#endif
                    if (!interactive) return;
                    using (session.Token.Register(signal.Cancel))
                        await signal.Requested;
                    scope.Token.ThrowIfCancellationRequested();
                    if (quitting) return;
                    if (services.TryGet<IAppShutdown>(out var business))
                        await business.ShutdownAsync();
                    scope.Token.ThrowIfCancellationRequested();
                    if (quitting) return;
                    sessionServices = null;
                    entry = null;
                    account = null;
                    session.Dispose();
                    // 已销毁的 TMP 输入控件、战斗画布与音频在帧末释放，再建立独立登录页。
                    await Task.Yield();
                    scope.Token.ThrowIfCancellationRequested();
                    if (quitting) return;
                    startupStatus.gameObject.SetActive(false);
                    open.gameObject.SetActive(false);
                    using var screen = new EntryScreen(viewRoot, startupStatus);
                    var login = new EntryFlow(new EntryWebClient(server.Address), screen, Application.version, !Application.isEditor);
                    account = await login.LoginAsync(content, scope.Token);
                    if (account == null) { Quit(0); return; }
                    startupStatus.gameObject.SetActive(true);
                }
            }
            catch (OperationCanceledException) when (scope.Token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (scope.Token.IsCancellationRequested)
                    return;
                stopLoading?.Invoke();
                startupStatus.gameObject.SetActive(true);
                startupStatus.Bind(bootLocale, scope, "foundation.load.error");
                Debug.LogException(error, this);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (automation)
                {
                    Debug.LogError("ASTRAL_ECHO_FAILED " + error.Message);
                    Quit(1);
                }
#endif
            }
            finally { content?.ReleaseStartupLease(); }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private IEnumerator CaptureSmokeScreenshot(string destination)
        {
            float deadline = Time.realtimeSinceStartup + 15;
            while (!SplashScreen.isFinished && Time.realtimeSinceStartup < deadline)
                yield return null;
            if (!SplashScreen.isFinished)
            {
                Debug.LogError("Foundation screenshot timed out waiting for the splash screen.");
                Quit(1);
                yield break;
            }
            yield return null;
            yield return new WaitForEndOfFrame();
            Texture2D frame = null;
            int exitCode = 0;
            try
            {
                string path = Path.GetFullPath(destination);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                frame = ScreenCapture.CaptureScreenshotAsTexture();
                var pixels = frame.GetPixels32();
                Color32 first = pixels[0];
                if (!Array.Exists(pixels, pixel => pixel.r != first.r || pixel.g != first.g || pixel.b != first.b))
                    throw new InvalidDataException("Foundation screenshot has no visible detail.");
                File.WriteAllBytes(path, frame.EncodeToPNG());
                Debug.Log("ASTRAL_SCREENSHOT_OK " + path);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                exitCode = 1;
            }
            finally
            {
                if (frame)
                    Destroy(frame);
            }
            Quit(exitCode);
        }
#endif


        private bool WantsToQuit()
        {
            if (quitAllowed) return true;
            BeginQuit(requestedExitCode);
            return false;
        }

        private void BeginQuit(int exitCode)
        {
            if (quitting) return;
            quitting = true;
            KeepDisplayOn(false);
            requestedExitCode = exitCode;
            shutdownTask = FinishQuitAsync();
        }

        private async Task FinishQuitAsync()
        {
            try
            {
                // Keep content and borrowed interfaces alive until the business
                // has cancelled entry and unloaded every scene using that media.
                if (viewRoot) viewRoot.gameObject.SetActive(false);
                if (sessionServices != null && sessionServices.TryGet<IAppShutdown>(out var business))
                    await business.ShutdownAsync();
                // A completed synchronous teardown must not re-enter Quit while
                // the original wantsToQuit callback is still returning false.
                await Task.Yield();
                if (!this) return; // The Editor can force-stop without another play frame.
                Shutdown();
                quitAllowed = true;
                QuitPlatform(requestedExitCode);
            }
            catch (Exception error)
            {
                // Do not destroy content under a scene whose unload failed.
                // Preserve the error and require an explicit subsequent action.
                quitting = false;
                KeepDisplayOn(true);
                if (viewRoot) viewRoot.gameObject.SetActive(true);
                Debug.LogException(error);
            }
        }

        private void OnApplicationQuit() => Shutdown();
        private void OnDestroy()
        {
            Application.wantsToQuit -= WantsToQuit;
            Shutdown();
        }

        private void Shutdown()
        {
            KeepDisplayOn(false);
            var scope = lifetime;
            lifetime = null;
            entry = null;
            sessionServices = null;
            if (scope == null)
                return;

            // TMP submeshes use the parent font material during OnDisable.
            try { if (viewRoot) viewRoot.gameObject.SetActive(false); }
            catch (Exception error) { Debug.LogException(error); }
            try { scope.Dispose(); }
            catch (Exception error) { Debug.LogException(error); }
        }

        private void Quit(int exitCode) => BeginQuit(exitCode);

        private static void QuitPlatform(int exitCode)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(exitCode);
#endif
        }
    }
}
