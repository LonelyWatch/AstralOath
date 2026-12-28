using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using AstralOath.Shared.Updates;
using UnityEngine;
using UnityEngine.Scripting;
using Debug = UnityEngine.Debug;

namespace AstralOath.Client.Bootstrap
{
    internal sealed class EntryFlow
    {
        internal const string ThemeAddress = "entry/theme";
        internal const string RealmName = "不凋零的回忆";
        private readonly EntryWebClient web;
        private readonly EntryScreen screen;
        private readonly bool production;
        private readonly string appVersion;
        private readonly LoginMemory memory;
        private Stream selectedPackage;

        // 无参数，返回 Stream 或 null，原子地把所选 ZIP 的所有权转交给安装线程。
        internal Stream TakePackage() => Interlocked.Exchange(ref selectedPackage, null);

        internal EntryFlow(EntryWebClient web, EntryScreen screen, string appVersion, bool production)
            : this(web, screen, appVersion, production, LoginStore.Create(web.Endpoint)) { }

        internal EntryFlow(EntryWebClient web, EntryScreen screen, string appVersion, bool production, LoginMemory memory)
        {
            this.web = web;
            this.screen = screen;
            this.production = production;
            this.appVersion = appVersion;
            this.memory = memory;
        }

        internal async Task<(StartupContent content, GameAccountSession session)> OpenAsync(
            Func<Func<long, CancellationToken, Task<bool>>, Action<ContentDownloadProgress>, Task<StartupContent>> openContent,
            CancellationToken lifetime)
        {
            var version = Resources.Load<TextAsset>(PlayerBaseline.ResourceName);
            var baseline = version ? JsonUtility.FromJson<PlayerBaseline>(version.text) : null;
            long bundled = baseline?.contentVersion ?? 0;
            string id = baseline?.baselineId;
            long active = !string.IsNullOrWhiteSpace(id) && id != "." && id != ".." &&
                id.IndexOfAny(new[] { '/', '\\', ':' }) < 0
                ? ContentUpdater.ActiveVersionForDisplay(Path.Combine(Application.persistentDataPath, "FoundationContent", id))
                : 0;
            screen.Version = InitialVersion(appVersion, bundled, active);
            StartupContent content = null;
            try
            {
                while (content == null)
                {
                    try
                    {
                        screen.ShowChecking();
                        var policy = await web.ProbeAsync(lifetime);
                        if (policy == null || policy.realmId != EntryWebClient.RealmId)
                            throw new EntryRequestException("invalid_realm");
                        if (EntryWebClient.RequiresNewPlayer(appVersion, policy?.minimumAppVersion))
                        {
                            // There is no continuation to game content on an obsolete installation.
                            await screen.ShowForceAsync(policy.minimumAppVersion, lifetime);
                            return default;
                        }
                        if (Debug.isDebugBuild) Debug.Log("ASTRAL_ENTRY_POLICY_OK");
                        content = await LoadContentAsync(openContent, lifetime);
                        lifetime.ThrowIfCancellationRequested();
                        if (content == null && !await screen.ShowFailureAsync("资源下载已取消，重试检查更新或退出游戏。", lifetime))
                            return default;
                    }
                    catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { throw; }
                    catch (EntryRequestException error)
                    {
                        if (Debug.isDebugBuild) Debug.LogWarning("Entry policy check failed: " + error.Code);
                        if (error.Code == "client_update_required")
                        {
                            await screen.ShowForceAsync(null, lifetime);
                            return default;
                        }
                        bool retry = await screen.ShowFailureAsync(Message(error.Code), lifetime);
                        if (!retry) return default;
                    }
                    catch (StartupContentUnavailableException error)
                    {
                        if (error.InnerException != null)
                            Debug.LogWarning("Entry content check failed: " + error.InnerException.GetType().Name);
                        if (!await screen.ShowFailureAsync(error.Message, lifetime)) return default;
                    }
                    catch (Exception error)
                    {
                        Debug.LogWarning("Entry content check failed: " + error.GetType().Name);
                        if (!await screen.ShowFailureAsync("检查或更新资源失败，请检查网络和存储空间后重试。", lifetime)) return default;
                    }
                }

                string actualVersion = content.ReleaseVersion?.ToString(CultureInfo.InvariantCulture)
                            ?? (bundled > 0 ? bundled.ToString(CultureInfo.InvariantCulture) :
                                (production ? content.PackageVersion : "Editor"));
                screen.Version = FormatVersion(appVersion, actualVersion);
                if (content.RestartRequired)
                {
                    if (Debug.isDebugBuild) Debug.Log($"ASTRAL_CONTENT_RESTART_REQUIRED version={content.ReleaseVersion}");
                    await screen.ShowRestartAsync(lifetime);
                    return default;
                }

                var session = await LoginAsync(content, lifetime, actualVersion, checkNotes: true);
                if (session == null) return default;
                var ready = content;
                content = null; // Transfer only the successfully admitted content owner.
                return (ready, session);
            }
            finally { content?.Dispose(); }
        }

        // content 为已装载并验证的启动资源，lifetime 是应用生命周期。返回 Task<GameAccountSession>。
        // 换端后依旧需要密码认证和有效选服，资源、补丁和程序集由启动层继续持有。
        internal async Task<GameAccountSession> LoginAsync(StartupContent content, CancellationToken lifetime, string version = null, bool checkNotes = false)
        {
            screen.Version = FormatVersion(appVersion, version ?? content.ReleaseVersion?.ToString(CultureInfo.InvariantCulture)
                ?? (production ? content.PackageVersion : "Editor"));
            using var display = new BindingScope(lifetime);
            try
            {
                var theme = await ReadThemeAsync(content, display);
                screen.SetTheme(theme.image);
                if (checkNotes && !string.IsNullOrWhiteSpace(theme.settings?.noticeBody))
                    await ShowNotesOnceAsync(theme.settings, version, lifetime);
                if (Debug.isDebugBuild) Debug.Log("ASTRAL_ENTRY_LOGIN_READY");
                while (true)
                {
                    var admission = await AuthenticateAsync(lifetime);
                    if (admission == null)
                    {
                        await screen.WaitForLoginAsync(lifetime);
                        continue;
                    }
                    GameAccountSession session;
                    try
                    {
                        screen.ShowAuthBusy();
                        // The UI list is optional; the admission-token exchange is mandatory.
                        session = await web.SelectRealmAsync(admission, appVersion, lifetime);
                    }
                    catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { throw; }
                    catch (EntryRequestException error)
                    {
                        if (error.Code == "client_update_required")
                        { await screen.ShowForceAsync(null, lifetime); return default; }
                        if (!await screen.ShowFailureAsync(Message(error.Code), lifetime)) return default;
                        continue;
                    }
                    while (await screen.WaitForStartChoiceAsync(RealmName, lifetime))
                        await screen.SelectRealmAsync(RealmName, lifetime);
                    return session;
                }
            }
            // Stop drawing before the theme scope returns its asset handles.
            finally { screen.Hide(); }
        }

        private async Task<string> AuthenticateAsync(CancellationToken lifetime)
        {
            bool registration = false;
            string account = "", password = "", email = "", message = "";
            memory?.TryRead(out account, out password);
            while (true)
            {
                var action = await screen.ShowRememberedAuthAsync(registration, account, email, message,
                    registration ? "" : password, lifetime);
                message = "";
                if (action.Kind == EntryAuthKind.Back)
                {
                    if (!registration) return null;
                    registration = false;
                    password = "";
                    continue;
                }
                account = action.Account?.Trim() ?? "";
                email = action.Email?.Trim() ?? "";
                if (action.Kind == EntryAuthKind.OpenRegistration)
                {
                    registration = true;
                    password = "";
                    continue;
                }

                try
                {
                    screen.ShowAuthBusy();
                    if (action.Kind == EntryAuthKind.RequestCode)
                    {
                        await web.RequestCodeAsync(email, lifetime);
                        message = "如该邮箱可注册，验证码将发送至邮箱。";
                    }
                    else
                    {
                        password = action.Password;
                        string admission = await web.AuthenticateAsync(action, action.Kind == EntryAuthKind.Register, lifetime);
                        try { memory?.Save(account, password); }
                        catch (Exception error)
                        {
                            // Do not disclose credentials or invalidate a successful authentication.
                            Debug.LogWarning("Login memory save unavailable: " + error.GetType().Name);
                        }
                        return admission;
                    }
                }
                catch (EntryRequestException error) { message = Message(error.Code); }
            }
        }

        // openContent（Func）接收下载确认和分阶段进度回调，lifetime（CancellationToken）管理入口生命周期。
        // 返回 Task<StartupContent>，安装及预检完成后提供启动资源，用户取消时可返回 null。
        private async Task<StartupContent> LoadContentAsync(
            Func<Func<long, CancellationToken, Task<bool>>, Action<ContentDownloadProgress>, Task<StartupContent>> openContent,
            CancellationToken lifetime)
        {
            var context = SynchronizationContext.Current;
            var clock = new Stopwatch();
            clock.Restart();
            var progressGate = new object();
            long lastReport = -100, previousBytes = 0;
            ContentProgressStage lastStage = ContentProgressStage.Download;
            bool displaying = true;
            int phase = 0;
            bool importing = false;
            // bytes（long）是需传输字节，token（CancellationToken）用于取消选择。Task<bool> 完成时表示是否继续。
            async Task<bool> ConfirmAsync(long bytes, CancellationToken token)
            {
                Interlocked.Increment(ref phase);
                screen.CompletingImport = importing;
                while (true)
                {
                    bool proceed = await screen.ConfirmDownloadAsync(bytes, token);
                    if (!proceed || !screen.ImportSelected)
                    {
                        AndroidResourceFile.DiscardPending();
                        importing = false;
                        if (!proceed) return false;
                        break;
                    }
                    importing = true;
                    screen.ShowDownload(0, bytes, 0);
                    selectedPackage = await ResourceFile.PickAsync(token);
                    if (selectedPackage != null) break;
                }
                lock (progressGate) lastReport = -100;
                screen.ShowDownload(0, bytes, 0);
                return true;
            }
            // status（ContentDownloadProgress）是后台阶段快照。无返回值，阶段切换及首尾帧不受节流影响。
            void Report(ContentDownloadProgress status)
            {
                if (status.Total <= 0 || lifetime.IsCancellationRequested) return;
                lock (progressGate)
                {
                    long now = clock.ElapsedMilliseconds;
                    bool continuing = lastReport >= 0 && lastStage == status.Stage && status.Received >= previousBytes;
                    if (continuing && now - lastReport < 100 && status.Received < status.Total) return;
                    double rate = continuing && status.Stage == ContentProgressStage.Download && now > lastReport
                        ? (status.Received - previousBytes) * 1000d / (now - lastReport) : 0;
                    lastStage = status.Stage;
                    lastReport = now;
                    previousBytes = status.Received;
                    int reportedPhase = Volatile.Read(ref phase);
                    context.Post(_ =>
                    {
                        if (displaying && reportedPhase == phase && !lifetime.IsCancellationRequested)
                            screen.ShowContentProgress(status.Stage, status.Received, status.Total, rate);
                    }, null);
                }
            }
            try { return await openContent(ConfirmAsync, Report); }
            catch (Exception error) when (importing && !lifetime.IsCancellationRequested &&
                (error is IOException || error is UnauthorizedAccessException || error is InvalidDataException))
            {
                throw new StartupContentUnavailableException(EntryScreen.ImportFailure, error);
            }
            finally
            {
                displaying = false;
                screen.CompletingImport = false;
                TakePackage()?.Dispose();
            }
        }

        internal static string InitialVersion(string app, long bundled, long active)
        {
            long known = active > 0 ? active : bundled;
            return FormatVersion(app, known > 0 ? known.ToString(CultureInfo.InvariantCulture) : "--");
        }

        internal static bool ShouldShowNotes(long seen, long current) => current > 0 && current > seen;

        // 一台设备每个激活版本仅确认一次。开发目录没有签名版本，使用公告正文识别本地验收稿。
        private async Task ShowNotesOnceAsync(Theme theme, string version, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(theme.noticeTitle) || string.IsNullOrWhiteSpace(theme.noticeSection)) return;
            bool numbered = long.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out long release);
            string key = "AstralOath.Entry.Notes." + (numbered ? "release" : "workspace");
            string marker = numbered ? version : Hash128.Compute(theme.noticeBody).ToString();
            string previous = PlayerPrefs.GetString(key, "");
            if (numbered)
            {
                long.TryParse(previous, NumberStyles.None, CultureInfo.InvariantCulture, out long seen);
                if (!ShouldShowNotes(seen, release)) return;
            }
            else if (production || Application.isBatchMode || marker == previous) return;

            string body = theme.noticeBody.Replace("\\n", "\n");
            if (numbered) body = "<color=#F1CF87>R" + version + "</color>　" + body;
            await screen.ShowNotesAsync(theme.noticeTitle, theme.noticeSection, body, token);
            token.ThrowIfCancellationRequested();
            PlayerPrefs.SetString(key, marker);
            PlayerPrefs.Save();
        }

        private static async Task<(Sprite image, Theme settings)> ReadThemeAsync(StartupContent content, BindingScope display)
        {
            Theme theme = null;
            try
            {
                var json = await content.Assets.LoadAsync<TextAsset>(ThemeAddress, display);
                theme = JsonUtility.FromJson<Theme>(json.text);
                if (string.IsNullOrEmpty(theme?.backgroundAddress)) throw new InvalidOperationException("Empty title background address.");
                return (await content.Assets.LoadAsync<Sprite>(theme.backgroundAddress, display), theme);
            }
            catch (OperationCanceledException) when (display.Token.IsCancellationRequested) { throw; }
            catch (Exception error)
            {
                Debug.LogWarning("Entry theme unavailable; using built-in background: " + error.GetType().Name);
                return (null, theme);
            }
        }

        private static string FormatVersion(string app, string resources) => $"App:{app}  R:{resources}";

        private static string Message(string code)
        {
            switch (code)
            {
                case "invalid_email": return "请输入有效的邮箱地址。";
                case "invalid_registration": return "账号需为 3–24 位字母、数字或下划线，密码需为 12–128 个字符。";
                case "invalid_credentials": return "账号或密码错误。";
                case "invalid_code": return "验证码无效或已过期，请重新获取。";
                case "verification_cooldown":
                case "rate_limited": return "操作过于频繁，请稍后重试。";
                case "account_unavailable": return "该账号或邮箱无法注册，请检查后重试。";
                case "smtp_unavailable": return "暂时无法发送验证码，请稍后重试。";
                case "invalid_realm": return "区服信息有变，请联系管理员。";
                case "unauthorized": return "登录已过期，请重新登录。";
                case "database_unavailable": return "账号服务暂时不可用，请稍后重试。";
                case "invalid_version": return "服务器版本配置有误，请联系管理员。";
                default: return "连接游戏服务器失败，请检查网络后重试。";
            }
        }

        [Serializable, Preserve] private sealed class Theme { public string backgroundAddress, noticeTitle, noticeSection, noticeBody; }
    }
}
