using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class LoginSequenceTests
    {
        private Fixture current;

        [UnityTest]
        public IEnumerator VersionProbeAndPendingContentPrecedeEveryAccountFormAndLoginRequest()
        {
            current = new Fixture();
            current.Start();
            yield return current.PressLogin();
            yield return current.WaitForContentOrAccount();
            Assert.That(current.Server.VersionChecks, Is.GreaterThanOrEqualTo(1), "Version service must be probed before an account form can appear.");
            Assert.That(current.ContentCalls, Is.EqualTo(1), "Content collection must begin before authentication.");
            Assert.That(current.Find<Button>("Submit account form"), Is.Null);
            Assert.That(current.Server.Logins, Is.Zero);
            Assert.That(current.PendingContent.IsCompleted, Is.False);
            var pending = Stopwatch.StartNew();
            while (pending.Elapsed.TotalSeconds < .45)
            {
                Assert.That(current.Find<Button>("Submit account form"), Is.Null);
                Assert.That(current.Server.Logins, Is.Zero);
                yield return null;
            }
            Assert.That(current.Find<TMP_InputField>("entry.password"), Is.Null);
            Assert.That(current.Server.Logins, Is.Zero);
        }

        [UnityTest]
        public IEnumerator OfflineServiceShowsExitAndRetryWithoutContentOrAuthentication()
        {
            current = new Fixture(500, "{\"code\":\"controlled_failure\"}");
            current.Start();
            yield return current.PressLogin();
            yield return Wait(() => current.Find<Button>("Retry after failure") || current.Find<Button>("Submit account form"), "Failure choice did not appear.");
            Assert.That(current.Find<Button>("Submit account form"), Is.Null);
            Assert.That(current.ContentCalls, Is.Zero);
            Assert.That(current.Server.Logins, Is.Zero);
            var exit = current.Find<Button>("Back after failure");
            Assert.That(exit, Is.Not.Null);
            Assert.That(exit.GetComponentsInChildren<GameText>().Any(text => text.text.Contains("退出")), Is.True, "Offline failure offers exit, not an authentication fallback.");
            current.Server.SetVersion(200, Stub.ValidVersion);
            current.Click("Retry after failure");
            yield return current.WaitForContentOrAccount();
            Assert.That(current.Server.VersionChecks, Is.GreaterThanOrEqualTo(2));
            Assert.That(current.ContentCalls, Is.EqualTo(1));
            Assert.That(current.Find<Button>("Submit account form"), Is.Null);
        }

        [UnityTest]
        public IEnumerator MalformedVersionCannotOpenContentOrAuthentication()
        {
            current = new Fixture(200, "{}");
            current.Start();
            yield return current.PressLogin();
            yield return Wait(() => current.Find<Button>("Retry after failure") || current.Find<Button>("Submit account form"), "Malformed policy must produce a connection/version failure choice.");
            Assert.That(current.Find<Button>("Submit account form"), Is.Null);
            Assert.That(current.Find<Button>("Retry after failure"), Is.Not.Null);
            Assert.That(current.ContentCalls, Is.Zero);
            Assert.That(current.Server.Logins, Is.Zero);
        }

        [UnityTest]
        public IEnumerator MandatoryPlayerUpgradePrecedesContentAndAuthentication()
        {
            current = new Fixture(200, "{\"realmId\":\"undying-memory\",\"minimumAppVersion\":\"999.0.0\"}");
            current.Start();
            yield return current.PressLogin();
            yield return Wait(() => current.Find<Button>("Exit on mandatory update") || current.Find<Button>("Submit account form"), "Mandatory player update did not appear.");
            Assert.That(current.Find<Button>("Exit on mandatory update"), Is.Not.Null);
            Assert.That(current.Find<Button>("Submit account form"), Is.Null);
            Assert.That(current.ContentCalls, Is.Zero);
            Assert.That(current.Server.Logins, Is.Zero);
        }

        [UnityTest]
        public IEnumerator CanceledContentCannotAdvanceWhenItsLateResultArrives()
        {
            current = new Fixture();
            current.Start();
            yield return current.PressLogin();
            yield return current.WaitForContentOrAccount();
            Assert.That(current.ContentCalls, Is.EqualTo(1));
            current.Cancel();
            current.CompleteRealContent();
            yield return Wait(() => current.OpenTask.IsCompleted, "Canceled flow did not stop after its late content result.");
            Assert.That(current.OpenTask.IsCanceled, Is.True);
            yield return Wait(() => !Fixture.YooInitialized, "Canceled late content must release its owned empty runtime before fixture cleanup.");
            Assert.That(current.Find<Button>("Submit account form"), Is.Null);
            Assert.That(current.Server.Logins, Is.Zero);
        }

        [UnityTest]
        public IEnumerator AuthenticationAfterContentGoesDirectlyToTapPageWithoutARealmDialog()
        {
            current = new Fixture();
            yield return SignInAfterContent(current);
            Assert.That(current.Find<Button>("Select realm"), Is.Null, "Successful login must not force a server-selection modal.");
            Assert.That(current.Find<Button>("Tap to start"), Is.Not.Null);
            Assert.That(current.Find<Button>("RealmControl"), Is.Not.Null);
            Assert.That(current.OpenTask.IsCompleted, Is.False);
            current.Click("Tap to start");
            yield return Wait(() => current.OpenTask.IsCompleted, "Tap did not complete startup admission.");
            Assert.That(current.OpenTask.IsFaulted || current.OpenTask.IsCanceled, Is.False);
            object value = current.OpenTask.GetType().GetProperty("Result").GetValue(current.OpenTask);
            Assert.That(value.GetType().GetField("Item1").GetValue(value), Is.SameAs(current.Content));
            Assert.That(value.GetType().GetField("Item2").GetValue(value), Is.Not.Null);
            Assert.That(current.Visible, Is.False, "Startup view must hide before the temporary theme lease is released.");
        }

        [UnityTest]
        public IEnumerator RealmModalAppearsOnlyOnExplicitServerChoiceAndBackReturnsToTapPage()
        {
            current = new Fixture();
            yield return SignInAfterContent(current);
            Assert.That(current.Find<Button>("Select realm"), Is.Null);
            current.Click("RealmControl");
            yield return Wait(() => current.Find<Button>("Select realm"), "Explicit server choice did not open the realm dialog.");
            Assert.That(current.OpenTask.IsCompleted, Is.False);
            current.Click("Back from realm selection");
            yield return Wait(() => current.Find<Button>("Tap to start"), "Back from realm selection must restore the tap page.");
            Assert.That(current.Find<Button>("Select realm"), Is.Null);
            Assert.That(current.Server.Logins, Is.EqualTo(1), "Changing server UI must not silently submit the account again.");
        }

        [UnityTest]
        public IEnumerator RememberedPasswordIsMaskedAndNeverInheritedByRegistrationOrTheLegacyForm()
        {
            current = new Fixture();
            var login = current.ShowRemembered(false, "SyntheticMasked123!", current.Token);
            var password = current.Find<TMP_InputField>("entry.password");
            Assert.That(password.text, Is.EqualTo("SyntheticMasked123!"));
            Assert.That(password.contentType, Is.EqualTo(TMP_InputField.ContentType.Password));
            current.ShowRemembered(true, "SyntheticMasked123!", current.Token);
            Assert.That(login.IsCanceled, Is.True);
            Assert.That(current.Find<TMP_InputField>("entry.password").text, Is.Empty);
            current.ScreenCall("ShowAuthAsync", false, "SequenceFixture", "", "", current.Token);
            Assert.That(current.Find<TMP_InputField>("entry.password").text, Is.Empty);
            Assert.That(current.Server.Logins, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator HiddenAuthenticationClearsInputsBeforeDeferredDestruction()
        {
            current = new Fixture();
            var task = current.ShowRemembered(false, "SyntheticHidden123!", current.Token);
            var password = current.Find<TMP_InputField>("entry.password");
            current.ScreenCall("Hide");
            Assert.That(task.IsCanceled, Is.True);
            Assert.That(password.text, Is.Empty, "Hide must clear the real password field before Unity destroys its panel next frame.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator CancellationClearsOnlyItsOwnAuthenticationPage()
        {
            current = new Fixture();
            using (var cancel = new CancellationTokenSource())
            {
                var task = current.ShowRemembered(false, "SyntheticCanceled123!", cancel.Token);
                var password = current.Find<TMP_InputField>("entry.password");
                var canceled = Task.Run(() => cancel.Cancel());
                yield return Wait(() => canceled.IsCompleted, "Controlled background cancellation did not complete.");
                Assert.That(canceled.IsFaulted, Is.False, "Cancel must not touch Unity objects from a worker thread.");
                yield return Wait(() => task.IsCanceled && password.text.Length == 0, "Canceled authentication left its password in the real input field.");
            }
            using (var cancel = new CancellationTokenSource())
            {
                current.ShowRemembered(false, "SyntheticOld123!", cancel.Token);
                cancel.Cancel();
                current.ShowRemembered(false, "SyntheticNew123!", current.Token);
                yield return null;
                Assert.That(current.Find<TMP_InputField>("entry.password").text, Is.EqualTo("SyntheticNew123!"), "A posted cancellation from an old prompt must not erase a newer page.");
            }
            using (var cancel = new CancellationTokenSource())
            {
                cancel.Cancel();
                Task task = null;
                bool propagated = false;
                try { task = current.ShowRemembered(false, "SyntheticPreCanceled123!", cancel.Token); }
                catch (TargetInvocationException error) when (error.InnerException is OperationCanceledException canceled)
                {
                    Assert.That(canceled.CancellationToken, Is.EqualTo(cancel.Token));
                    propagated = true;
                }
                yield return null;
                Assert.That(propagated || task != null && task.IsCanceled, Is.True);
                var password = current.Find<TMP_InputField>("entry.password");
                Assert.That(password == null || password.text.Length == 0, Is.True, "A pre-canceled prompt must not leave a filled password form.");
            }
        }

        [UnityTest]
        public IEnumerator ThemePersistsAcrossAuthenticationFailureRealmAndTapPages()
        {
            current = new Fixture();
            var theme = Resources.Load<Sprite>("Entry/RealmCircle");
            Assert.That(theme, Is.Not.Null, "The approved original sprite must be imported into the owned mini.");
            current.ScreenCall("SetTheme", theme);
            current.ShowRemembered(false, "SyntheticTheme123!", current.Token);
            Assert.That(current.Background, Is.SameAs(theme));
            current.ScreenCall("ShowFailureAsync", "受控连接失败", current.Token);
            Assert.That(current.Background, Is.SameAs(theme));
            current.ScreenCall("SelectRealmAsync", "不凋零的回忆", current.Token);
            Assert.That(current.Background, Is.SameAs(theme));
            current.ScreenCall("WaitForStartChoiceAsync", "不凋零的回忆", current.Token);
            Assert.That(current.Background, Is.SameAs(theme));
            yield return null;
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator CaptureActualLoginPagesAtThreeViewports()
        {
            string directory = Environment.GetEnvironmentVariable("ASTRAL_LOGIN_CAPTURE_DIR");
            if (string.IsNullOrEmpty(directory)) Assert.Ignore("Explicit RT screenshot probe; enable ASTRAL_LOGIN_CAPTURE_DIR to capture actual UGUI, no content or account service.");
            directory = Path.GetFullPath(directory);
            Directory.CreateDirectory(directory);
            current = new Fixture();
            var theme = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Entry/N26HalloweenBg.jpg");
            Assert.That(theme, Is.Not.Null, "Use the approved imported bunny artwork, never a synthetic replacement.");
            current.ScreenCall("SetTheme", theme);
            var records = new System.Collections.Generic.List<RenderRecord>();
            foreach (string page in new[] { "Auth", "Tap", "Realm", "Offline" })
            {
                if (page == "Auth") current.ShowRemembered(false, "SyntheticCapture123!", current.Token);
                else if (page == "Tap") current.ScreenCall("WaitForStartChoiceAsync", "不凋零的回忆", current.Token);
                else if (page == "Realm") current.ScreenCall("SelectRealmAsync", "不凋零的回忆", current.Token);
                else current.ScreenCall("ShowFailureAsync", "无法连接服务器，请检查网络后重试。", current.Token);
                foreach (var size in new[] { new Vector2Int(2348, 1320), new Vector2Int(2464, 1200), new Vector2Int(1280, 1024) })
                    yield return Capture(current.CanvasRoot, directory, page, size.x, size.y, records);
            }
            File.WriteAllText(Path.Combine(directory, "RenderReceipt.json"), JsonUtility.ToJson(new RenderReceipt { frames = records.ToArray() }, true));
        }

        [Serializable] private sealed class RenderReceipt
        {
            public string method = "Actual UGUI: ScreenSpaceCamera canvas, source1920x1080 height-matching scaler, Camera.Render to RT, GPU ReadPixels PNG. No reference-image composition.";
            public string boundary = "EditorD3D11 capture only; no Player build, real input event routing, signed content or real account service. Synthetic account and masked synthetic password only.";
            public RenderRecord[] frames;
        }
        [Serializable] private sealed class RenderRecord
        {
            public string page, file;
            public int width, height, activeGraphics, textVertices;
            public Vector2 canvasLogicalSize;
        }
        private static IEnumerator Capture(GameObject root, string directory, string page, int width, int height,
            System.Collections.Generic.List<RenderRecord> records)
        {
            var canvas = root.GetComponent<Canvas>();
            var previousMode = canvas.renderMode;
            var previousCamera = canvas.worldCamera;
            var camera = new GameObject("LoginCaptureCamera", typeof(Camera)).GetComponent<Camera>();
            var target = RenderTexture.GetTemporary(width, height, 24);
            var previous = RenderTexture.active;
            var frame = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                Canvas.ForceUpdateCanvases();
                yield return null;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                frame.Apply();
                string file = page + width + "X" + height + ".png";
                File.WriteAllBytes(Path.Combine(directory, file), frame.EncodeToPNG());
                records.Add(new RenderRecord { page = page, file = file, width = width, height = height,
                    canvasLogicalSize = ((RectTransform)canvas.transform).rect.size,
                    activeGraphics = root.GetComponentsInChildren<Graphic>().Length,
                    textVertices = root.GetComponentsInChildren<TMP_Text>().Sum(text => text.textInfo.meshInfo.Sum(mesh => mesh.vertexCount)) });
            }
            finally
            {
                canvas.renderMode = previousMode;
                canvas.worldCamera = previousCamera;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(frame);
                Object.Destroy(camera.gameObject);
            }
        }
#endif

        private static IEnumerator SignInAfterContent(Fixture fixture)
        {
            fixture.Start();
            yield return fixture.PressLogin();
            yield return fixture.WaitForContentOrAccount();
            Assert.That(fixture.ContentCalls, Is.EqualTo(1), "The controlled content delegate must be called first.");
            Assert.That(fixture.Find<Button>("Submit account form"), Is.Null);
            fixture.CompleteRealContent();
            yield return Wait(() => fixture.Find<Button>("Submit account form"), "Verified content did not lead to authentication.");
            fixture.Find<TMP_InputField>("entry.account").SetTextWithoutNotify("SequenceFixture");
            fixture.Find<TMP_InputField>("entry.password").SetTextWithoutNotify("SyntheticSequence123!");
            fixture.Click("Submit account form");
            yield return Wait(() => fixture.Find<Button>("Tap to start") || fixture.Find<Button>("Select realm"), "Successful local fixture login did not reach a start page.");
            Assert.That(fixture.Server.Logins, Is.EqualTo(1));
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            bool ownedYoo = current?.OwnsYoo == true;
            current?.Dispose();
            current = null;
            if (ownedYoo) yield return Wait(() => !Fixture.YooInitialized, "Owned empty Yoo runtime did not stop.");
            yield return null;
        }

        private static IEnumerator Wait(Func<bool> condition, string message, double seconds = 6)
        {
            var watch = Stopwatch.StartNew();
            while (!condition() && watch.Elapsed.TotalSeconds < seconds) yield return null;
            Assert.That(condition(), Is.True, message);
        }

        private sealed class Fixture : IDisposable
        {
            private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            private static readonly Assembly Bootstrap = typeof(FoundationBootstrap).Assembly;
            private static readonly Type ScreenType = Bootstrap.GetType("AstralOath.Client.Bootstrap.EntryScreen", true);
            private static readonly Type FlowType = Bootstrap.GetType("AstralOath.Client.Bootstrap.EntryFlow", true);
            private static readonly Type ContentType = Bootstrap.GetType("AstralOath.Client.Bootstrap.StartupContent", true);
            private static readonly Type YooType = Assembly.Load("YooAsset").GetType("YooAsset.YooAssets", true);
            private readonly GameObject canvas;
            private readonly object screen, flow, contentSource;
            private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
            private readonly Delegate opener;
            private bool disposed;
            internal Stub Server { get; }
            internal int ContentCalls { get; private set; }
            internal Task PendingContent { get; }
            internal Task OpenTask { get; private set; }
            internal object Content { get; private set; }
            internal bool OwnsYoo { get; private set; }
            internal CancellationToken Token => lifetime.Token;
            internal GameObject CanvasRoot => canvas;
            internal bool Visible => ((RectTransform)ScreenType.GetField("root", Any).GetValue(screen)).gameObject.activeInHierarchy;
            internal Sprite Background => ((Image)ScreenType.GetField("backdrop", Any).GetValue(screen)).sprite;
            internal static bool YooInitialized => (bool)YooType.GetProperty("Initialized", BindingFlags.Static | BindingFlags.Public).GetValue(null);

            internal Fixture(int status = 200, string version = Stub.ValidVersion)
            {
                Server = new Stub(status, version);
                canvas = new GameObject("LoginSequenceCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = canvas.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = 1;
                GameText template = null;
#if UNITY_EDITOR
                var font = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
                Assert.That(font, Is.Not.Null, "Use the existing mini entry font; never rewrite the shared font assets.");
                var templateObject = new GameObject("SequenceTemplate", typeof(RectTransform));
                templateObject.transform.SetParent(canvas.transform, false);
                templateObject.SetActive(false);
                template = templateObject.AddComponent<GameText>();
                template.font = font;
#endif
                screen = Activator.CreateInstance(ScreenType, Any, null, new object[] { canvas.transform, template }, null);
                var webType = Bootstrap.GetType("AstralOath.Client.Bootstrap.EntryWebClient", true);
                object web = Activator.CreateInstance(webType, Any, null, new object[] { Server.Address }, null);
                var withMemory = FlowType.GetConstructors(Any).FirstOrDefault(ctor => ctor.GetParameters().Length == 5);
                if (withMemory != null)
                {
                    var project = new DirectoryInfo(Application.dataPath).Parent;
                    var owner = project;
                    while (owner != null && owner.Name != ".artifacts") owner = owner.Parent;
                    string artifacts = owner?.FullName ?? Path.Combine(project.FullName, ".artifacts");
                    string directory = Path.Combine(artifacts, "LoginFlow/SequenceMemory/Case" + Guid.NewGuid().ToString("N"));
                    var memoryType = Bootstrap.GetType("AstralOath.Client.Bootstrap.LoginMemory", true);
                    object memory = Activator.CreateInstance(memoryType, new object[] { directory, Server.Address.AbsoluteUri });
                    flow = withMemory.Invoke(new object[] { web, screen, "0.2.3", false, memory });
                }
                else flow = Activator.CreateInstance(FlowType, Any, null, new object[] { web, screen, "0.2.3", false }, null);
                Type sourceType = typeof(TaskCompletionSource<>).MakeGenericType(ContentType);
                contentSource = Activator.CreateInstance(sourceType, new object[] { TaskCreationOptions.RunContinuationsAsynchronously });
                PendingContent = (Task)sourceType.GetProperty("Task").GetValue(contentSource);
                Type callbackType = FlowType.GetMethod("OpenAsync", Any).GetParameters()[0].ParameterType;
                var invoke = callbackType.GetMethod("Invoke");
                var parameters = invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType)).ToArray();
                var called = Expression.Call(Expression.Constant(this), typeof(Fixture).GetMethod(nameof(ContentCalled), Any));
                opener = Expression.Lambda(callbackType, Expression.Block(called, Expression.Constant(PendingContent, invoke.ReturnType)), parameters).Compile();
            }
            private void ContentCalled() { ContentCalls++; }
            internal void Start() => OpenTask = (Task)FlowType.GetMethod("OpenAsync", Any).Invoke(flow, new object[] { opener, lifetime.Token });
            internal IEnumerator PressLogin()
            {
                yield return Wait(() => Find<Button>("Login") || ContentCalls > 0 || Find<Button>("Retry after failure") || Find<Button>("Exit on mandatory update"), "Initial login entry was not built.");
                if (Find<Button>("Login")) Click("Login");
            }
            internal IEnumerator WaitForContentOrAccount() => Wait(() => ContentCalls > 0 || Find<Button>("Submit account form"), "Neither content nor account UI appeared.");
            internal T Find<T>(string role) where T : Component
            {
                var panel = (RectTransform)ScreenType.GetField("panel", Any).GetValue(screen);
                if (!panel) return null;
                string name = global::AstralOath.Client.Core.NodeLabel.Format(role);
                return panel.GetComponentsInChildren<T>().FirstOrDefault(item => item.name == name && item.gameObject.activeInHierarchy);
            }
            internal void Click(string role)
            {
                var button = Find<Button>(role);
                Assert.That(button, Is.Not.Null, role);
                button.onClick.Invoke();
            }
            internal object ScreenCall(string method, params object[] arguments) => ScreenType.GetMethod(method, Any).Invoke(screen, arguments);
            internal Task ShowRemembered(bool registration, string password, CancellationToken token) =>
                (Task)ScreenCall("ShowRememberedAuthAsync", registration, "SequenceFixture", "", "", password, token);
            internal void Cancel() => lifetime.Cancel();
            internal void CompleteRealContent()
            {
                Assert.That(YooInitialized, Is.False, "Fixture must never take ownership of another Yoo runtime.");
                var assets = new YooAssetService("SequenceFixture");
                OwnsYoo = true;
                Content = Activator.CreateInstance(ContentType, Any, null, new object[] { assets, null, null, (long?)70 }, null);
                contentSource.GetType().GetMethod("TrySetResult").Invoke(contentSource, new[] { Content });
            }
            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                lifetime.Cancel();
                contentSource.GetType().GetMethod("TrySetCanceled", Type.EmptyTypes).Invoke(contentSource, null);
                if (OpenTask != null) _ = OpenTask.ContinueWith(task => { _ = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                ((IDisposable)screen).Dispose();
                (Content as IDisposable)?.Dispose();
                Server.Dispose();
                Object.Destroy(canvas);
                lifetime.Dispose();
            }
        }

        private sealed class Stub : IDisposable
        {
            internal const string ValidVersion = "{\"realmId\":\"undying-memory\",\"minimumAppVersion\":\"0.2.0\"}";
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly CancellationTokenSource stop = new CancellationTokenSource();
            private readonly object gate = new object();
            private readonly Task worker;
            private int status, versionChecks, logins;
            private string version;
            private TcpClient connection;
            internal Uri Address { get; }
            internal int VersionChecks => Volatile.Read(ref versionChecks);
            internal int Logins => Volatile.Read(ref logins);
            internal Stub(int status, string version)
            {
                this.status = status; this.version = version;
                listener.Start(); Address = new Uri("http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/");
                worker = Task.Run(Serve);
            }
            internal void SetVersion(int nextStatus, string nextBody) { lock (gate) { status = nextStatus; version = nextBody; } }
            private async Task Serve()
            {
                try
                {
                    while (!stop.IsCancellationRequested)
                    {
                        using var client = connection = await listener.AcceptTcpClientAsync();
                        using var stream = client.GetStream();
                        var header = new StringBuilder(); var one = new byte[1];
                        while (header.Length < 8192 && await stream.ReadAsync(one, 0, 1, stop.Token) != 0)
                        {
                            header.Append((char)one[0]);
                            if (header.Length >= 4 && header.ToString(header.Length - 4, 4) == "\r\n\r\n") break;
                        }
                        var length = Regex.Match(header.ToString(), "(?im)^Content-Length: *(\\d+)");
                        int remaining = length.Success ? int.Parse(length.Groups[1].Value) : 0;
                        if (remaining > 8192) throw new IOException("Controlled request exceeded its fixture limit.");
                        var buffer = new byte[1024];
                        while (remaining > 0) { int read = await stream.ReadAsync(buffer, 0, Math.Min(buffer.Length, remaining), stop.Token); if (read == 0) break; remaining -= read; }
                        Array.Clear(buffer, 0, buffer.Length); // Never retain even synthetic account request bodies.
                        string path = header.ToString().Split(' ')[1];
                        int result = 200; string body;
                        if (path == "/api/entry/version") { Interlocked.Increment(ref versionChecks); lock (gate) { result = status; body = version; } }
                        else if (path == "/api/entry/login") { Interlocked.Increment(ref logins); body = "{\"token\":\"sequence-admission\"}"; }
                        else if (path == "/api/entry/select-realm") body = "{\"token\":\"sequence-session\",\"player\":{\"id\":\"sequence-player\",\"displayName\":\"SequenceFixture\",\"avatarId\":\"c1001\"}}";
                        else { result = 404; body = "{}"; }
                        byte[] payload = Encoding.UTF8.GetBytes(body);
                        byte[] prefix = Encoding.ASCII.GetBytes("HTTP/1.1 " + result + " Controlled\r\nContent-Type: application/json\r\nContent-Length: " + payload.Length + "\r\nConnection: close\r\n\r\n");
                        await stream.WriteAsync(prefix, 0, prefix.Length, stop.Token); await stream.WriteAsync(payload, 0, payload.Length, stop.Token);
                    }
                }
                catch (Exception error) when (error is ObjectDisposedException || error is SocketException || error is IOException || error is OperationCanceledException) { }
            }
            public void Dispose()
            {
                stop.Cancel(); listener.Stop(); connection?.Dispose();
                if (!worker.Wait(2000)) throw new TimeoutException("Controlled sequence HTTP server did not stop.");
                stop.Dispose();
            }
        }
    }
}
