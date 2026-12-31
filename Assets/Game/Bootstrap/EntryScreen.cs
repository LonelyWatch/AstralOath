using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Updates;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Bootstrap
{
    internal enum EntryAuthKind { Back, Login, OpenRegistration, RequestCode, Register }

    internal readonly struct EntryAuthAction
    {
        public EntryAuthAction(EntryAuthKind kind, string account, string password, string email, string code)
        {
            Kind = kind;
            Account = account;
            Password = password;
            Email = email;
            Code = code;
        }

        public EntryAuthKind Kind { get; }
        public string Account { get; }
        public string Password { get; }
        public string Email { get; }
        public string Code { get; }
    }

    /// <summary>Stable startup view. Actions complete the current prompt and leave network and activation to the caller.</summary>
    internal sealed class EntryScreen : IDisposable
    {
        private static readonly Color White = new Color32(244, 248, 254, 255);
        private static readonly Color Pale = new Color32(173, 200, 217, 255);
        private static readonly Color DarkInk = new Color32(22, 32, 43, 255);
        private static readonly Color PanelColor = new Color32(12, 28, 51, 247);
        private static readonly Color Scrim = new Color32(0, 0, 0, 127);
        private static readonly LocaleService Locale = new LocaleService(
            new Dictionary<string, IReadOnlyDictionary<string, string>>
            {
                ["zh-Hans"] = new Dictionary<string, string>
                {
                    ["entry.title"] = "AstralOath",
                    ["entry.login"] = "登录",
                    ["entry.account"] = "账号",
                    ["entry.login.account"] = "输入账号或邮箱",
                    ["entry.register.account"] = "3–24 位字母、数字或下划线",
                    ["entry.password"] = "密码",
                    ["entry.password.input"] = "输入密码",
                    ["entry.register"] = "注册账号",
                    ["entry.back"] = "返回",
                    ["entry.email"] = "邮箱",
                    ["entry.email.input"] = "输入邮箱地址",
                    ["entry.code"] = "验证码",
                    ["entry.code.input"] = "输入邮箱验证码",
                    ["entry.code.send"] = "发送验证码",
                    ["entry.auth.pending"] = "正在处理，请稍候……",
                    ["entry.realm"] = "选择服务器",
                    ["entry.realm.select"] = "选择",
                    ["entry.exit"] = "退出游戏",
                    ["entry.patch"] = "更新补丁",
                    ["entry.patch.checking"] = "正在收集更新下载信息……",
                    ["entry.patch.checking.status"] = "正在检查更新信息",
                    ["entry.patch.ask"] = "检测到新的补丁，\n要进行下载吗？",
                    ["entry.patch.size"] = "补丁大小：{0}",
                    ["entry.patch.wifi"] = "（建议使用 Wi-Fi 下载）",
                    ["entry.patch.verify"] = "下载完成后将自动校验资源。",
                    ["entry.patch.cancel"] = "取消",
                    ["entry.patch.continue"] = "在线下载",
                    ["entry.patch.import"] = "导入本地资源包",
                    ["entry.patch.pending"] = "已收到资源包，点击「导入本地资源包」确认。在线下载将跳过此文件。",
                    ["entry.patch.verifyZip"] = "可导入本平台任意版本的完整或增量资源 ZIP，校验后只需补齐缺少的资源。",
                    ["entry.patch.importing"] = "正在导入本地资源包……",
                    ["entry.patch.importError"] = "无法导入。请检查剩余空间和资源 ZIP 是否完好，确认所选平台正确，或改用在线下载。",
                    ["entry.patch.repair"] = "本地资源包已校验，还有部分文件需要补齐。",
                    ["entry.patch.downloading"] = "正在下载资源",
                    ["entry.patch.localCheck"] = "正在检查本地资源",
                    ["entry.patch.localReuse"] = "正在整理本地资源",
                    ["entry.patch.validating"] = "正在校验资源……",
                    ["entry.patch.loading"] = "正在加载资源……",
                    ["entry.patch.localProgress"] = "{0} / {1}",
                    ["entry.patch.progress"] = "{0} / {1}   {2}/s",
                    ["entry.patch.percent"] = "{0:0}%",
                    ["entry.patch.restart.title"] = "更新完成",
                    ["entry.patch.restart.message"] = "资源校验完成。请退出并重新打开游戏，启用更新内容。",
                    ["entry.patch.restart.exit"] = "退出游戏",
                    ["entry.force.title"] = "需要更新客户端",
                    ["entry.force.message"] = "当前客户端版本过低，请前往QQ群下载最新版。",
                    ["entry.force.minimum"] = "最低客户端版本：{0}",
                    ["entry.force.exit"] = "退出游戏",
                    ["entry.error.title"] = "连接或资源更新失败",
                    ["entry.error.retry"] = "重试",
                    ["entry.ready"] = "轻触画面开始"
                }
            }, "zh-Hans", "ja", "ja");

        private readonly RectTransform root;
        private readonly RectTransform safe;
        private readonly EntryLayout layout;
        private readonly Image backdrop;
        private readonly AspectRatioFitter backdropAspect;
        private readonly Sprite titleBackground;
        private readonly GameText version;
        private readonly TMP_FontAsset font;
        private readonly Material contrastMaterial;
        private readonly Material readyMaterial;
        private readonly GameUiFeedback startupFeedback;
        private readonly SynchronizationContext unityContext;
        private readonly int unityThread;
        private readonly Dictionary<string, Sprite> art = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private RectTransform panel;
        private CanvasGroup interaction;
        private Action cancelPrompt;
        private GameText progressStatus;
        private GameText progressAmount;
        private GameText progressPercent;
        private RectTransform progressFill;
        private bool disposed;

        public EntryScreen(Transform parent, GameText template)
        {
            if (!parent) throw new ArgumentNullException(nameof(parent));
            unityContext = SynchronizationContext.Current ?? throw new InvalidOperationException("Create startup UI on the Unity main thread.");
            unityThread = Environment.CurrentManagedThreadId;
            font = template && template.font ? template.font : TMP_Settings.defaultFontAsset;
            if (font && font.material && font.material.HasProperty("_UnderlayColor"))
            {
                contrastMaterial = new Material(font.material) { name = "Startup text shadow" };
                contrastMaterial.EnableKeyword("UNDERLAY_ON");
                contrastMaterial.SetColor("_UnderlayColor", new Color(0, 0, 0, .90f));
                contrastMaterial.SetFloat("_UnderlayOffsetX", 0f);
                contrastMaterial.SetFloat("_UnderlayOffsetY", -.65f);
                contrastMaterial.SetFloat("_UnderlayDilate", .27f);
                contrastMaterial.SetFloat("_UnderlaySoftness", .21f);
            }
            if (font && font.material)
            {
                // Keep this actual font's atlas/metrics. The Resources preset
                // supplies only source ink and preserves its AOT outline variant.
                readyMaterial = new Material(font.material) { name = "StartPromptInk" };
                readyMaterial.EnableKeyword("OUTLINE_ON");
                readyMaterial.DisableKeyword("UNDERLAY_ON");
                readyMaterial.DisableKeyword("UNDERLAY_INNER");
                readyMaterial.DisableKeyword("GLOW_ON");
                var preset = Resources.Load<Material>("Entry/StartPromptInk");
                Color outline = new Color32(13, 90, 117, 255);
                if (QualitySettings.activeColorSpace == ColorSpace.Linear) outline = outline.linear;
                readyMaterial.SetColor("_FaceColor", Color.white);
                readyMaterial.SetColor("_OutlineColor", preset ? preset.GetColor("_OutlineColor") : outline);
                // 1px source outline -> the existing source-text SDF mapping;
                // its rendered width still requires the reference pixel review.
                readyMaterial.SetFloat("_OutlineWidth", preset ? preset.GetFloat("_OutlineWidth") : .18f);
                readyMaterial.SetFloat("_FaceDilate", preset ? preset.GetFloat("_FaceDilate") : .18f);
                readyMaterial.SetFloat("_OutlineSoftness", 0);
                if (readyMaterial.HasProperty("_UnderlayColor")) readyMaterial.SetColor("_UnderlayColor", Color.clear);
            }

            var canvas = parent.GetComponentInParent<Canvas>();
            var canvasRoot = canvas ? canvas.rootCanvas : null;
            root = Box("Startup screen", canvasRoot ? canvasRoot.transform : parent);
            layout = root.gameObject.AddComponent<EntryLayout>();
            if (canvasRoot && !canvasRoot.TryGetComponent<GameUiFeedback>(out _))
            {
                var click = Resources.Load<AudioClip>("Entry/UiConfirm");
                var cancel = Resources.Load<AudioClip>("Entry/UiCancel");
                if (click || cancel)
                {
                    startupFeedback = canvasRoot.gameObject.AddComponent<GameUiFeedback>();
                    startupFeedback.Configure(null, null, click, click, cancel,
                        blocked: Resources.Load<AudioClip>("Entry/UiBlocked"));
                }
            }
            var curtain = Picture(Box("Background matte", root), null, Color.black);
            curtain.raycastTarget = true;
            backdrop = Picture(Box("Title background", root), null, White);
            backdrop.enabled = false;
            backdropAspect = backdrop.gameObject.AddComponent<AspectRatioFitter>();
            backdropAspect.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            titleBackground = Art("TitleBackground");
            SetBackground(titleBackground);

            safe = Box("Startup safe area", root);
            safe.gameObject.AddComponent<SafeAreaLayout>();
            layout.Watch(safe);
            var logo = Art("TitleLogo");
            if (logo)
            {
                var image = Picture(Box("Title logo", safe), logo, White);
                image.preserveAspect = true;
            }
            else
            {
                Label(Box("Title logo", safe, EntryLayout.Role.TitleText), L("entry.title"), 74,
                    White, TextAlignmentOptions.Center, true, true);
            }

            version = Label(Box("Client version", safe),
                "", 18, White, TextAlignmentOptions.Left, contrast: true);
        }

        public string Version { get => version.text; set => version.text = value ?? ""; }

        internal async Task ShowNotesAsync(string title, string section, string body, CancellationToken token)
        {
            ResetPanel();
            var prompt = Prompt<bool>(token);
            using var scope = new BindingScope(token);
            ReleaseNotesBinder.Open(panel, scope, font, title, section, body, () => Complete(prompt, true));
            await prompt.Task;
        }

        public void SetTheme(Sprite sprite) => SetBackground(sprite ? sprite : titleBackground);

        public Task WaitForLoginAsync(CancellationToken token)
        {
            ResetPanel();
            var prompt = Prompt<bool>(token);
            var button = Button(Box("Login", panel), L("entry.login"),
                "LoginButton", new Color32(26, 45, 63, 182), GameUiFeedback.Sound.Normal,
                () => Complete(prompt, true), 28, "LoginButtonPressed");
            button.Select();
            var key = Art("Key");
            if (key)
            {
                var icon = Picture(Box("Login key", button.transform), key, White);
                icon.preserveAspect = true;
            }
            return prompt.Task;
        }

        public Task<EntryAuthAction> ShowAuthAsync(bool registration, string account, string email,
            string message, CancellationToken token)
            => ShowRememberedAuthAsync(registration, account, email, message, "", token);

        public Task<EntryAuthAction> ShowRememberedAuthAsync(bool registration, string account, string email,
            string message, string savedPassword, CancellationToken token)
        {
            ResetPanel();
            var prompt = Prompt<EntryAuthAction>(token);
            var form = Dialog(registration ? "Registration dialog" : "Login dialog", L(registration ? "entry.register" : "entry.login"));
            if (Application.isMobilePlatform) form.gameObject.AddComponent<OnScreenKeyboardInset>();
            var user = RowInput(form, "entry.account", registration ? "entry.register.account" : "entry.login.account", registration ? 24 : 254, TMP_InputField.ContentType.Standard, account);
            var password = RowInput(form, "entry.password", "entry.password.input", 128,
                TMP_InputField.ContentType.Password, registration ? "" : savedPassword);
            TMP_InputField emailInput = null;
            TMP_InputField code = null;
            if (registration)
            {
                emailInput = RowInput(form, "entry.email", "entry.email.input", 254, TMP_InputField.ContentType.EmailAddress, email);
                code = RowInput(form, "entry.code", "entry.code.input", 6, TMP_InputField.ContentType.IntegerNumber, null);
                Button(Box("Send code", form), L("entry.code.send"),
                    "ButtonGreen", new Color32(25, 75, 46, 255), GameUiFeedback.Sound.Normal,
                    () => Submit(EntryAuthKind.RequestCode), 25, "ButtonGreenPressed");
            }
            if (!string.IsNullOrEmpty(message))
                Label(Box("Authentication result", form),
                    message, 23, Pale, TextAlignmentOptions.Center, wrap: true);

            var a = GameUiFeedback.Sound.Cancel;
            Button(Box("Return from account form", form), L("entry.back"),
                "ButtonGold", new Color32(85, 65, 46, 255), a, () => Submit(EntryAuthKind.Back), 26,
                "ButtonGoldPressed");
            if (!registration)
                Button(Box("Open registration", form), L("entry.register"),
                    "ButtonGold", new Color32(85, 65, 46, 255), GameUiFeedback.Sound.Normal,
                    () => Submit(EntryAuthKind.OpenRegistration), 26, "ButtonGoldPressed");
            Button(Box("Submit account form", form),
                L(registration ? "entry.register" : "entry.login"), "ButtonGreen",
                new Color32(25, 75, 46, 255), GameUiFeedback.Sound.Confirm,
                () => Submit(registration ? EntryAuthKind.Register : EntryAuthKind.Login), 26,
                "ButtonGreenPressed");
            return prompt.Task;

            void Submit(EntryAuthKind kind)
            {
                bool needsPassword = kind == EntryAuthKind.Login || kind == EntryAuthKind.Register;
                if (!Complete(prompt, new EntryAuthAction(kind, user.text, needsPassword ? password.text : "",
                    emailInput ? emailInput.text : "", code ? code.text : "")))
                    return;
                password.SetTextWithoutNotify("");
                if (code) code.SetTextWithoutNotify("");
            }
        }

        public void ShowAuthBusy()
        {
            ResetPanel();
            var dialog = Dialog("Authentication pending", L("entry.login"));
            DeferredLabel(Box("Authentication pending text", dialog),
                L("entry.auth.pending"), 28, White);
        }

        public Task<bool> SelectRealmAsync(string realmName, CancellationToken token)
        {
            ResetPanel();
            var prompt = Prompt<bool>(token);
            var dialog = Dialog("Realm selection", L("entry.realm"));
            Label(Box("Realm name", dialog), realmName, 34, White,
                TextAlignmentOptions.Left, true, wrap: true);
            Picture(Box("Realm divider", dialog), null,
                new Color32(158, 183, 201, 100));
            Button(Box("Select realm", dialog), L("entry.realm.select"),
                "ButtonGreen", new Color32(25, 75, 46, 255), GameUiFeedback.Sound.Confirm,
                () => Complete(prompt, true), 27, "ButtonGreenPressed");
            Button(Box("Back from realm selection", dialog), L("entry.back"),
                "ButtonGold", new Color32(85, 65, 46, 255), GameUiFeedback.Sound.Back,
                () => Complete(prompt, false), 25, "ButtonGoldPressed");
            return prompt.Task;
        }

        public void ShowChecking()
        {
            ResetPanel();
            RectTransform band = PatchBand(L("entry.patch"));
            DeferredLabel(Box("Checking message", band), L("entry.patch.checking"), 32, White);
            DeferredLabel(Box("Checking status", band), L("entry.patch.checking.status"), 26, Pale);
        }

        private void DeferredLabel(RectTransform parent, string message, int size, Color color)
        {
            var label = Label(parent, "", size, color, TextAlignmentOptions.Center);
            label.gameObject.AddComponent<EntryHintDelay>().Initialize(label, message);
        }

        public bool ImportSelected { get; private set; }
        internal bool CompletingImport { get; set; }
        internal static string ImportFailure => L("entry.patch.importError");

        // bytes 是仍需联网下载的字节数，token 随入口取消。返回 Task<bool>，确认后由 ImportSelected 区分来源。
        public Task<bool> ConfirmDownloadAsync(long bytes, CancellationToken token)
        {
            ResetPanel();
            ImportSelected = false;
            var prompt = Prompt<bool>(token);
            RectTransform band = PatchBand(L("entry.patch"));
            Label(Box("Download question", band),
                L(CompletingImport ? "entry.patch.repair" : "entry.patch.ask"), 32, White, TextAlignmentOptions.Center, wrap: true);
            Label(Box("Download size", band),
                L("entry.patch.size", Bytes(bytes)), 29, White, TextAlignmentOptions.Center);
            Label(Box("Wi-Fi note", band),
                L("entry.patch.wifi"), 23, Pale, TextAlignmentOptions.Center);
            Label(Box("Verification note", band),
                L(AndroidResourceFile.HasPending() ? "entry.patch.pending" : "entry.patch.verifyZip"), 23, White, TextAlignmentOptions.Center, wrap: true);
            Button(Box("Import package", band), L("entry.patch.import"),
                "ButtonGold", new Color32(85, 65, 46, 255), GameUiFeedback.Sound.Confirm,
                () => { if (!prompt.Task.IsCompleted) { ImportSelected = true; Complete(prompt, true); } }, 26, "ButtonGoldPressed");
            Button(Box("Cancel download", band), L("entry.patch.cancel"),
                "ButtonGreenRound", new Color32(25, 75, 46, 255), GameUiFeedback.Sound.Cancel,
                () => Complete(prompt, false), 28, "ButtonGreenRoundPressed");
            Button(Box("Accept download", band), L("entry.patch.continue"),
                "ButtonGreenRound", new Color32(25, 75, 46, 255), GameUiFeedback.Sound.Confirm,
                () => Complete(prompt, true), 28, "ButtonGreenRoundPressed");
            return prompt.Task;
        }

        // receivedBytes、totalBytes（long）为传输字节与总量，bytesPerSecond（double）为传输速率。无返回值。
        public void ShowDownload(long receivedBytes, long totalBytes, double bytesPerSecond) =>
            ShowContentProgress(ContentProgressStage.Download, receivedBytes, totalBytes, bytesPerSecond);

        // stage（ContentProgressStage）为当前阶段，receivedBytes、totalBytes（long）是本阶段字节计数。
        // bytesPerSecond（double）仅用于传输阶段。无返回值，各阶段复用进度条。
        public void ShowContentProgress(ContentProgressStage stage, long receivedBytes, long totalBytes, double bytesPerSecond)
        {
            if (!progressFill)
            {
                ResetPanel();
                progressStatus = Label(Box("Download status", panel),
                    "", 26, White, TextAlignmentOptions.Center, contrast: true);
                progressAmount = Label(Box("Download throughput", panel),
                    "", 23, White, TextAlignmentOptions.Left, contrast: true);
                progressPercent = Label(Box("Download percentage", panel),
                    "", 23, White, TextAlignmentOptions.Right, contrast: true);
                var bar = Box("Download track", panel);
                var track = Art("ProgressTrack");
                Picture(bar, track, track ? White : new Color32(151, 191, 224, 155), sliced: true);
                var mask = Box("Download clip", bar);
                mask.gameObject.AddComponent<RectMask2D>();
                var fill = Art("ProgressFill");
                progressFill = Picture(Box("Download fill", mask), fill,
                    fill ? White : new Color32(119, 230, 255, 255), sliced: true).rectTransform;
            }
            double fraction = totalBytes > 0 ? Math.Max(0, Math.Min(1, (double)receivedBytes / totalBytes)) : 0;
            bool transfer = stage == ContentProgressStage.Download;
            bool finished = fraction >= 1 && (transfer || stage == ContentProgressStage.Verifying);
            progressStatus.text = L(stage switch
            {
                ContentProgressStage.Checking => "entry.patch.localCheck",
                ContentProgressStage.Reusing => "entry.patch.localReuse",
                ContentProgressStage.Verifying => finished ? "entry.patch.loading" : "entry.patch.validating",
                _ => finished ? "entry.patch.validating" : ImportSelected ? "entry.patch.importing" : "entry.patch.downloading"
            });
            progressAmount.text = finished ? "" : transfer
                ? L("entry.patch.progress", Bytes(receivedBytes), Bytes(totalBytes), Bytes(bytesPerSecond))
                : L("entry.patch.localProgress", Bytes(receivedBytes), Bytes(totalBytes));
            progressPercent.text = finished ? "" : L("entry.patch.percent", Math.Floor(fraction * 100));
            progressFill.anchorMax = new Vector2((float)fraction, 1);
        }

        public Task ShowRestartAsync(CancellationToken token)
        {
            ResetPanel();
            var prompt = Prompt<bool>(token);
            RectTransform band = PatchBand(L("entry.patch.restart.title"));
            Label(Box("Restart instructions", band),
                L("entry.patch.restart.message"), 31, White, TextAlignmentOptions.Center, wrap: true);
            Button(Box("Quit after hot update", band), L("entry.patch.restart.exit"),
                "ButtonGreenRound", new Color32(25, 75, 46, 255), GameUiFeedback.Sound.Confirm,
                () => Complete(prompt, true), 28, "ButtonGreenRoundPressed");
            return prompt.Task;
        }

        public Task ShowForceAsync(string detail, CancellationToken token)
        {
            ResetPanel();
            var prompt = Prompt<bool>(token);
            RectTransform band = PatchBand(L("entry.force.title"));
            Label(Box("QQ update instruction", band),
                L("entry.force.message"), 32, White, TextAlignmentOptions.Center, wrap: true);
            if (!string.IsNullOrWhiteSpace(detail))
                Label(Box("Required version", band), L("entry.force.minimum", detail), 25, Pale,
                    TextAlignmentOptions.Center, wrap: true);
            Button(Box("Exit on mandatory update", band), L("entry.force.exit"),
                "ButtonGreenRound", new Color32(25, 75, 46, 255), GameUiFeedback.Sound.Cancel,
                () =>
                {
                    if (!Complete(prompt, true)) return;
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                }, 28, "ButtonGreenRoundPressed");
            return prompt.Task;
        }

        public Task<bool> ShowFailureAsync(string message, CancellationToken token)
        {
            ResetPanel();
            var prompt = Prompt<bool>(token);
            RectTransform band = PatchBand(L("entry.error.title"));
            Label(Box("Failure message", band), message, 29, White,
                TextAlignmentOptions.Center, wrap: true);
            Button(Box("Back after failure", band), L("entry.exit"),
                "ButtonGreenRound", new Color32(25, 75, 46, 255), GameUiFeedback.Sound.Back,
                () => Complete(prompt, false), 28, "ButtonGreenRoundPressed");
            Button(Box("Retry after failure", band), L("entry.error.retry"),
                "ButtonGreenRound", new Color32(25, 75, 46, 255), GameUiFeedback.Sound.Confirm,
                () => Complete(prompt, true), 28, "ButtonGreenRoundPressed");
            return prompt.Task;
        }

        public Task WaitForStartAsync(Sprite background, CancellationToken token)
        {
            SetTheme(background);
            ResetPanel();
            var prompt = Prompt<bool>(token);
            BuildStartPage(prompt.Task, () => Complete(prompt, true));
            return prompt.Task;
        }

        internal Task<bool> WaitForStartChoiceAsync(string realmName, CancellationToken token)
        {
            ResetPanel();
            var prompt = Prompt<bool>(token);
            BuildStartPage(prompt.Task, () => Complete(prompt, false));
            var rect = Box("RealmControl", panel, EntryLayout.Role.RealmControl);
            Picture(rect, null, Color.clear).raycastTarget = true;
            var circle = Picture(Box("RealmCircle", rect, EntryLayout.Role.RealmCircle), Art("RealmCircle"), new Color(1, 1, 1, .65f));
            var select = rect.gameObject.AddComponent<GameButton>();
            select.targetGraphic = circle;
            select.FeedbackSound = GameUiFeedback.Sound.Normal;
            select.transition = Selectable.Transition.SpriteSwap;
            select.spriteState = new SpriteState { pressedSprite = Art("RealmCircleDown"), highlightedSprite = circle.sprite, selectedSprite = circle.sprite };
            select.onClick.AddListener(() => Complete(prompt, true));
            var icon = Picture(Box("RealmChange", rect, EntryLayout.Role.RealmIcon), Art("RealmChange"), White);
            icon.preserveAspect = true;
            Label(Box("RealmCaption", rect, EntryLayout.Role.RealmCaption), realmName, 24, White,
                TextAlignmentOptions.Center, contrast: true);
            return prompt.Task;
        }

        private void BuildStartPage(Task waiting, Action begin)
        {
            var target = Box("Tap to start", panel);
            var clickArea = Picture(target, null, Color.clear);
            clickArea.raycastTarget = true;
            var button = target.gameObject.AddComponent<GameButton>();
            button.targetGraphic = clickArea;
            button.transition = Selectable.Transition.None;
            button.FeedbackSound = GameUiFeedback.Sound.Confirm;
            button.onClick.AddListener(() => begin());
            button.Select();
            // Startup pre/ui/title.csb profile at the existing 1080 design
            // scale. The CN login branch remains a separately documented variant.
            const float promptY = 125f * 1.5f;
            var glowRect = Box("StartGlow", panel);
            glowRect.anchoredPosition = Vector2.up * promptY;
            glowRect.sizeDelta = new Vector2(480, 180) * 1.5f;
            var glow = Picture(glowRect, Art("StartGlow"), new Color32(255, 255, 255, 165));
            glow.enabled = glow.sprite;
            var glowInk = Resources.Load<Material>("Entry/StartGlowInk");
            if (glowInk) glow.material = glowInk;
            var hintRect = Box("Start prompt", panel);
            hintRect.anchoredPosition = Vector2.up * promptY;
            hintRect.sizeDelta = new Vector2(121, 21) * 1.5f;
            var hint = Label(hintRect, L("entry.ready"), 19 * 1.5f, Color.white, TextAlignmentOptions.Center);
            hint.enableAutoSizing = false;
            hint.overflowMode = TextOverflowModes.Overflow;
            hint.fontWeight = FontWeight.Regular;
            if (readyMaterial) hint.fontSharedMaterial = readyMaterial;
            hint.gameObject.AddComponent<EntryScreenPulse>().Initialize(hint, glow, waiting);
        }

        public void Hide()
        {
            ReleasePanel();
            if (root) root.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Hide();
            if (root) Object.Destroy(root.gameObject);
            if (contrastMaterial) Object.Destroy(contrastMaterial);
            if (readyMaterial) Object.Destroy(readyMaterial);
            if (startupFeedback)
            {
                startupFeedback.enabled = false;
                Object.Destroy(startupFeedback);
            }
        }

        private void SetBackground(Sprite sprite)
        {
            if (backdrop.sprite == sprite) return;
            backdrop.sprite = sprite;
            backdrop.enabled = sprite;
            if (sprite) backdropAspect.aspectRatio = sprite.rect.width / sprite.rect.height;
        }

        private void ResetPanel()
        {
            if (disposed) throw new ObjectDisposedException(nameof(EntryScreen));
            ReleasePanel();
            root.gameObject.SetActive(true);
            panel = Box("Startup page", safe);
            interaction = panel.gameObject.AddComponent<CanvasGroup>();
            version.transform.SetAsLastSibling();
        }

        private void ReleasePanel()
        {
            ClearInputs(panel);
            cancelPrompt?.Invoke();
            cancelPrompt = null;
            if (panel)
            {
                layout.Forget(panel);
                panel.gameObject.SetActive(false);
                Object.Destroy(panel.gameObject);
                panel = null;
            }
            progressFill = null;
        }

        private TaskCompletionSource<T> Prompt<T>(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var prompt = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            var page = panel;
            var group = interaction;
            var registration = token.Register(() =>
            {
                if (!prompt.TrySetCanceled()) return;
                // Cancellation can originate on a network worker. Never clear a replacement page.
                void ClearPage(object _)
                {
                    ClearInputs(page);
                    if (group) group.interactable = false;
                }
                if (Environment.CurrentManagedThreadId == unityThread) ClearPage(null);
                else unityContext.Post(ClearPage, null);
            });
            _ = prompt.Task.ContinueWith(_ => registration.Dispose(), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            cancelPrompt = () => prompt.TrySetCanceled();
            return prompt;
        }

        private static void ClearInputs(RectTransform page)
        {
            if (!page) return;
            foreach (var input in page.GetComponentsInChildren<TMP_InputField>(true))
                input.SetTextWithoutNotify("");
        }

        private bool Complete<T>(TaskCompletionSource<T> prompt, T value)
        {
            if (!prompt.TrySetResult(value)) return false;
            interaction.interactable = false;
            cancelPrompt = null;
            return true;
        }

        private RectTransform Dialog(string name, string title)
        {
            ScrimLayer(panel);
            RectTransform dialog = Box(name, panel);
            var frame = Art("PanelFrame");
            Picture(dialog, frame, frame ? White : PanelColor, sliced: true).raycastTarget = true;
            Label(Box("Dialog title", dialog),
                title, 37, White, TextAlignmentOptions.Center, true);
            Ornaments(Box("Dialog divider", dialog));
            return dialog;
        }

        private RectTransform PatchBand(string title)
        {
            ScrimLayer(panel, matchSourceBrightness: true);
            RectTransform band = Box("Update strip", panel);
            var frame = Art("PatchPanel");
            Color window = frame ? (Color)new Color32(255, 255, 255, 216) : new Color32(7, 26, 53, 194);
            Picture(band, frame, SourceOpacity(window), sliced: true).raycastTarget = true;
            if (!frame)
            {
                var edge = new Color32(168, 195, 222, 135);
                Picture(Box("Upper edge", band), null, edge);
                Picture(Box("Lower edge", band), null, edge);
            }
            Label(Box("Patch title", band), title, 41, White,
                TextAlignmentOptions.Center, true);
            Ornaments(Box("Patch divider", band));
            return band;
        }

        private void ScrimLayer(RectTransform page, bool matchSourceBrightness = false) =>
            Picture(Box("Modal dimmer", page), null,
                matchSourceBrightness ? SourceOpacity(Scrim) : Scrim).raycastTarget = true;

        // Cocos authored alpha against gamma-encoded colors. Match its transmitted light in a linear project.
        private static Color SourceOpacity(Color tint)
        {
            if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                tint.a = 1f - Mathf.GammaToLinearSpace(1f - tint.a);
            return tint;
        }

        private void Ornaments(RectTransform line)
        {
            var sprite = Art("Divider");
            Picture(line, sprite, sprite ? new Color32(198, 216, 230, 201) :
                new Color32(151, 184, 205, 115), sliced: true);
            layout.Refresh(line);
        }

        // 创建登录或注册用的单行输入框。parent（RectTransform）为表单，titleKey、placeholderKey（string）为标题和提示键，
        // limit（int）为字符上限，kind（TMP_InputField.ContentType）指定键盘与掩码，value（string）为初值。返回已启用的 TMP_InputField。
        private TMP_InputField RowInput(RectTransform parent, string titleKey, string placeholderKey, int limit, TMP_InputField.ContentType kind, string value = null)
        {
            Label(Box("Field label", parent, EntryLayout.LabelFor(titleKey)), L(titleKey), 27, Pale,
                TextAlignmentOptions.Left);
            var rect = Box(titleKey, parent);
            // TMP 只在 OnEnable 创建光标和绑定视口，首次启用之前必须接好文字组件。
            rect.gameObject.SetActive(false);
            var fieldSprite = Art("InputField");
            var surface = Picture(rect, fieldSprite, fieldSprite ? White : new Color32(233, 237, 242, 255),
                sliced: true);
            surface.raycastTarget = true;
            var viewport = Box("Input viewport", rect);
            viewport.gameObject.AddComponent<RectMask2D>();
            var edit = Label(Box("Input text", viewport), "", 26, DarkInk, TextAlignmentOptions.Left);
            edit.enableAutoSizing = false;
            edit.overflowMode = TextOverflowModes.Overflow;
            edit.parseCtrlCharacters = false;
            var placeholder = Label(Box("Placeholder", viewport), L(placeholderKey), 25,
                new Color32(93, 111, 128, 255), TextAlignmentOptions.MidlineLeft);

            var input = rect.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = surface;
            input.textViewport = viewport;
            input.textComponent = edit;
            input.placeholder = placeholder;
            input.characterLimit = limit;
            input.contentType = kind;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.richText = false;
            input.onFocusSelectAll = false;
            input.customCaretColor = true;
            input.caretColor = DarkInk;
            input.caretWidth = 2;
            input.shouldHideMobileInput = true;
            if (kind == TMP_InputField.ContentType.EmailAddress || kind == TMP_InputField.ContentType.Standard)
                input.onValidateInput = NormalizeAccountCharacter;
            else if (kind == TMP_InputField.ContentType.IntegerNumber)
                input.onValidateInput = (_, _, ch) => ch >= '0' && ch <= '9' ? ch : '\0';
            rect.gameObject.SetActive(true);
            input.SetTextWithoutNotify(value ?? "");
            return input;
        }

        // 账号和邮箱兼容中文输入法。text（string）为当前内容，index（int）为插入位置，ch（char）为输入字符。
        // 返回 char，统一全角 ASCII 和中文句号，完整格式由服务端验证，避免 TMP 在地址中间误拒绝合法的点号。
        private static char NormalizeAccountCharacter(string text, int index, char ch)
        {
            if (ch == '。') return '.';
            if (ch >= '！' && ch <= '～') return (char)(ch - 0xFEE0);
            return char.IsControl(ch) ? '\0' : ch;
        }

        private GameButton Button(RectTransform rect, string title, string artName, Color fallback,
            GameUiFeedback.Sound sound, Action action, float fontSize, string downArt)
        {
            var sprite = Art(artName);
            var image = Picture(rect, sprite, sprite ? White : fallback, sliced: true);
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<GameButton>();
            button.targetGraphic = image;
            button.FeedbackSound = sound;
            var pressed = Art(downArt);
            if (pressed)
            {
                button.transition = Selectable.Transition.SpriteSwap;
                button.spriteState = new SpriteState { pressedSprite = pressed, selectedSprite = sprite,
                    highlightedSprite = sprite };
            }
            else
            {
                var colors = ColorBlock.defaultColorBlock;
                colors.highlightedColor = new Color(.96f, .99f, 1f);
                colors.pressedColor = new Color(.74f, .83f, .91f);
                button.colors = colors;
            }
            bool patchButton = artName == "ButtonGreenRound";
            Color caption = patchButton ? (Color)new Color32(220, 226, 223, 255) : White;
            Label(Box("Button label", rect), title, fontSize, caption,
                TextAlignmentOptions.Center, !patchButton && artName != "LoginButton", !patchButton);
            button.onClick.AddListener(() => action());
            return button;
        }

        private GameText Label(RectTransform rect, string text, float size, Color color, TextAlignmentOptions alignment,
            bool bold = false, bool contrast = false, bool wrap = false)
        {
            var label = rect.gameObject.AddComponent<GameText>();
            if (font) label.font = font;
            if (contrast && contrastMaterial) label.fontSharedMaterial = contrastMaterial;
            label.richText = false;
            label.raycastTarget = false;
            label.enableWordWrapping = wrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.fontSize = size;
            label.fontSizeMin = Mathf.Max(12, size * .58f);
            label.fontSizeMax = size;
            label.enableAutoSizing = true;
            label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            label.alignment = alignment;
            label.color = color;
            label.text = text ?? "";
            return label;
        }

        private Sprite Art(string name)
        {
            if (!art.TryGetValue(name, out Sprite sprite))
            {
                sprite = Resources.Load<Sprite>("Entry/" + global::AstralOath.Client.Common.SourceAssetKey.LabelFor(name));
                art.Add(name, sprite);
            }
            return sprite;
        }

        private static Image Picture(RectTransform rect, Sprite sprite, Color color, bool sliced = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            if (sliced && sprite && sprite.border.sqrMagnitude > 0) image.type = Image.Type.Sliced;
            return image;
        }

        // Keep original names/hierarchy; the stable owner places responsive areas.
        private RectTransform Box(string name, Transform parent, EntryLayout.Role profile = EntryLayout.Role.Auto)
        {
            var rect = (RectTransform)new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(name), typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            if (layout) layout.Add(rect, name, profile);
            else
            {
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.anchoredPosition = rect.sizeDelta = Vector2.zero;
            }
            return rect;
        }

        private static string L(string key, params object[] args) => GameText.Format(Locale, key, args);

        private static string Bytes(double bytes)
        {
            bytes = Math.Max(0, bytes);
            if (bytes >= 1073741824) return $"{bytes / 1073741824:0.00} GB";
            if (bytes >= 1048576) return $"{bytes / 1048576:0.0} MB";
            if (bytes >= 1024) return $"{bytes / 1024:0.0} KB";
            return $"{bytes:0} B";
        }
    }

    [AddComponentMenu("")]
    internal sealed class EntryScreenPulse : MonoBehaviour
    {
        private GameText target;
        private Image glow;
        private float glowOpacity;
        private Task waiting;
        private float start;
        internal void Initialize(GameText label, Image backdrop, Task prompt)
        {
            target = label; glow = backdrop; waiting = prompt;
            glowOpacity = glow ? glow.color.a : 0; start = Time.unscaledTime;
            SetOpacity(1);
        }

        private void Update()
        {
            if (!target || waiting.IsCompleted)
            {
                SetOpacity(0); enabled = false; return;
            }
            // Fitted from the original 0-6.1s sequence, not a recovered CSB
            // timeline: .6 fade-out, .3 invisible hold, 1 fade-in (~1.9s).
            float phase = Mathf.Repeat(Time.unscaledTime - start, 1.9f);
            SetOpacity(phase < .6f ? 1 - phase / .6f : phase < .9f ? 0 : phase - .9f);
        }

        private void SetOpacity(float opacity)
        {
            if (target) target.alpha = opacity;
            if (glow)
            {
                var color = glow.color; color.a = glowOpacity * opacity; glow.color = color;
            }
        }
    }
}
