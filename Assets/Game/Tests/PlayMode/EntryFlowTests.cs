#if UNITY_EDITOR
using EditorSceneManager = global::AstralOath.Editor.NameScenes;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class EntryFlowTests
    {
        private const string ScenePath = "Assets/Game/Modules/Home/Scenes/GameHome.unity";
        private Scene scene;
        private string oldEndpoint, oldSkip, oldRequireAccount, oldMemory, oldContent;
        private EntryServer server;

        [UnityTest, Timeout(60000)]
        public IEnumerator DefaultEditorLoginRequiresAccountBeforeRealmOrHome()
        {
            Boot("", requireAccount: false);
            yield return Wait(() => Find<Button>("Submit account form") || Find<Button>("Tap to start"),
                "Neither authentication nor a start prompt appeared.");
            Assert.That(Find<Button>("Submit account form"), Is.Not.Null,
                "Normal Editor login must authenticate even without an opt-in environment flag.");
            Assert.That(Find<Button>("Tap to start"), Is.Null);
            Assert.That(Find<BindingMap>("HomeWindow"), Is.Null);
            Assert.That(server.AccountLogins, Is.Zero);
            Assert.That(server.Selections, Is.Zero);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator SupportedClientShowsConfiguredThemeAndWaitsForTapBeforeHome()
        {
            Boot("");
            yield return SignIn();
            yield return Wait(() => Find<Button>("Tap to start"), "Ready screen did not show.");
            Assert.That(Find<Button>("Select realm"), Is.Null, "The realm list opens only on request.");
            Assert.That(Find<Button>("RealmControl"), Is.Not.Null);
            Assert.That(server.Selections, Is.EqualTo(1));
            Assert.That(server.AuthorizedRealmSelection, Is.True);
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(Find<Image>("Title background").sprite), Is.EqualTo("26_halloween_bg"));
            Assert.That(Find<BindingMap>("HomeWindow"), Is.Null);
            Assert.That(Find<GameText>("Client version").text, Does.Contain("App:" + Application.version));
            yield return CaptureReady("login-ready");
            Find<Button>("Tap to start").onClick.Invoke();
            yield return Wait(() => Find<BindingMap>("HomeWindow"), "Home did not load after tapping.");
        }

        // 无参数，返回 IEnumerator。通过实际登录页和本机 HTTP 夹具重复换端，核对业务销毁和补丁只检查一次。
        [UnityTest, Timeout(120000)]
        public IEnumerator ReplacedSessionWaitsForOneNoticeAndReturnsToFreshLogin()
        {
            Boot("");
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                yield return SignIn();
                yield return Wait(() => Find<Button>("Tap to start"), "登录后应等待进入游戏。");
                Find<Button>("Tap to start").onClick.Invoke();
                yield return Wait(() => Find<BindingMap>("HomeWindow"), "未进入首页。");
                yield return Wait(() => server.Watched >= attempt, "新会话应启动频道长连。");
                // 战斗会暂时关闭首页画布。用高层可点击画布占据屏幕，必须由换端通知先命中。
                var homeCanvas = Find<BindingMap>("HomeWindow").GetComponentInParent<Canvas>().rootCanvas;
                var cover = new GameObject("BusyBattle", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
                SceneManager.MoveGameObjectToScene(cover, scene);
                var coverCanvas = cover.GetComponent<Canvas>();
                coverCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                coverCanvas.sortingOrder = 31160;
                var blocker = new GameObject("Blocker", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
                blocker.SetParent(cover.transform, false);
                blocker.anchorMin = blocker.offsetMin = Vector2.zero;
                blocker.anchorMax = Vector2.one;
                blocker.offsetMax = Vector2.zero;
                cover.SetActive(attempt == 2);
                if (attempt == 2) homeCanvas.enabled = false;
                server.Replace();
                yield return Wait(() => GameObject.Find("SessionNoticeLayer"), "没有显示异地登录弹板。");
                var root = GameObject.Find("SessionNoticeLayer");
                yield return Wait(() => root && root.GetComponentsInChildren<GameText>().Any(t => t.text.Contains("其他设备")),
                    "通用弹板应解释设备换登。");
                yield return new WaitForSecondsRealtime(.4f);
                var dialogs = root.GetComponentsInChildren<BindingMap>().Where(m =>
                    m.GetComponentsInChildren<GameText>().Any(t => t.text.Contains("其他设备"))).ToArray();
                Assert.That(dialogs.Length, Is.EqualTo(1));
                Assert.That(Find<Button>("Submit account form"), Is.Null, "未点击前必须停留在提示上。");
                UiProof.Save(root.GetComponent<Canvas>(), Environment.GetEnvironmentVariable("ASTRAL_ENTRY_CAPTURE_DIR"),
                    "OtherDevice" + attempt, 1920, 1080);
                var dismiss = dialogs.Single().Require<GameButton>("dismiss");
                yield return null;
                var current = EventSystem.current;
                var pointer = new PointerEventData(current)
                    { position = new Vector2(Screen.width * .5f, Screen.height * .5f), button = PointerEventData.InputButton.Left };
                var hits = new List<RaycastResult>();
                current.RaycastAll(pointer, hits);
                Assert.That(hits, Is.Not.Empty);
                var hit = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
                Assert.That(hit, Is.EqualTo(dismiss.gameObject), "大厅、战斗和已打开的聊天不能挡住换端提示。");
                ExecuteEvents.Execute(hit, pointer, ExecuteEvents.pointerClickHandler);
                ExecuteEvents.Execute(hit, pointer, ExecuteEvents.pointerClickHandler);
                cover.SetActive(false);
                UnityEngine.Object.Destroy(cover);
                homeCanvas.enabled = true;
                yield return Wait(() => Find<Button>("Submit account form"), "确认后应返回原来的登录页。");
                yield return null;
                Assert.That(Find<BindingMap>("HomeWindow"), Is.Null);
                Assert.That(GameObject.Find("SessionNoticeLayer"), Is.Null);
                Assert.That(server.Selections, Is.EqualTo(attempt));
                Assert.That(server.VersionChecks, Is.EqualTo(1), "回登录页不应重新下载补丁或重载程序集。");
            }
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ForcedUpdateBlocksRealmAdmissionAndHome()
        {
            Boot("999.0.0");
            yield return Wait(() => Find<GameText>("QQ update instruction"), "Mandatory update panel did not appear.");
            Assert.That(Find<GameText>("QQ update instruction").text, Does.Contain("QQ群"));
            Assert.That(server.Selections, Is.Zero);
            Assert.That(server.AccountLogins, Is.Zero);
            Assert.That(Find<BindingMap>("HomeWindow"), Is.Null);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator MissingVersionRouteCannotAdmitAnAuthenticatedAccount()
        {
            Boot("", requireAccount: false, hasVersionRoute: false);
            yield return Wait(() => Find<Button>("Back after failure"), "Missing version must fail admission.");
            Assert.That(server.VersionChecks, Is.EqualTo(1));
            Assert.That(server.AccountLogins, Is.Zero);
            Assert.That(server.Selections, Is.Zero);
            Assert.That(Find<Button>("Tap to start"), Is.Null);
            Assert.That(Find<BindingMap>("HomeWindow"), Is.Null);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator DefaultAccountLoginRespectsMandatoryUpdate()
        {
            Boot("999.0.0", requireAccount: false);
            yield return Wait(() => Find<GameText>("QQ update instruction"), "Mandatory update did not show.");

            var instruction = Find<GameText>("QQ update instruction");
            Assert.That(instruction, Is.Not.Null);
            Assert.That(instruction.text, Does.Contain("QQ群"));
            Assert.That(server.AccountLogins, Is.Zero);
            Assert.That(server.Selections, Is.Zero);
            Assert.That(server.VersionChecks, Is.EqualTo(1));
            Assert.That(Find<BindingMap>("HomeWindow"), Is.Null);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator BackFromRealmSelectionDoesNotSelectOrEnterHome()
        {
            Boot("", requireAccount: false);
            yield return SignIn();
            yield return Wait(() => Find<Button>("RealmControl"), "Ready server control did not show.");
            Assert.That(Find<Button>("Back from realm selection"), Is.Null);
            Find<Button>("RealmControl").onClick.Invoke();
            yield return Wait(() => Find<Button>("Back from realm selection"), "Realm picker did not show.");
            Find<Button>("Back from realm selection").onClick.Invoke();
            yield return Wait(() => Find<Button>("Tap to start"), "Back must return to the ready page.");
            Assert.That(server.Selections, Is.EqualTo(1));
            Assert.That(Find<BindingMap>("HomeWindow"), Is.Null);
        }

        // 打开真实注册页并检查首次点击的光标与插入位置。无参数，返回 IEnumerator 驱动逐帧验证。
        [UnityTest, Timeout(60000)]
        public IEnumerator RegistrationShowsCaretAndInsertsAtFirstClick()
        {
            Boot("", requireAccount: false);
            yield return Wait(() => Find<Button>("Open registration"), "Login form did not show.");
            Find<Button>("Open registration").onClick.Invoke();
            yield return Wait(() => Find<Button>("Send code"), "Registration form did not show.");
            var account = Find<TMP_InputField>("entry.account");
            Assert.That(account.caretBlinkRate, Is.GreaterThan(0));
            account.caretBlinkRate = 0; // 固定光标亮相位，避免截图受测试机帧耗时影响。
            account.text = "abc123";
            yield return null;
            Canvas.ForceUpdateCanvases();
            var label = account.textComponent;
            var glyph = label.textInfo.characterInfo[3];
            var screenPoint = RectTransformUtility.WorldToScreenPoint(null, label.transform.TransformPoint(
                new Vector3(glyph.origin + (glyph.xAdvance - glyph.origin) * .15f, glyph.baseLine, 0)));
            var click = new PointerEventData(EventSystem.current) { position = screenPoint };
            account.OnPointerDown(click);
            account.OnPointerUp(click);
            account.OnPointerClick(click);
            yield return null;
            Canvas.ForceUpdateCanvases();
            yield return MailPresentationTests.Frame(label.canvas.rootCanvas.gameObject, "RegistrationCaret", 1920, 1080, "ASTRAL_ENTRY_CAPTURE_DIR");
            var caret = account.textViewport.GetComponentInChildren<TMP_SelectionCaret>();
            Assert.That(caret, Is.Not.Null, "The active registration field has no insertion caret.");
            Assert.That(account.isFocused, Is.True);
            Assert.That(caret.canvasRenderer.GetMesh()?.vertexCount, Is.EqualTo(4));
            Assert.That(account.stringPosition, Is.EqualTo(3));
            TypeCharacters(account, "_");
            Assert.That(account.text, Is.EqualTo("abc_123"));
            foreach (var input in account.GetComponentInParent<Canvas>().GetComponentsInChildren<TMP_InputField>())
                Assert.That(input.textViewport.GetComponentInChildren<TMP_SelectionCaret>(), Is.Not.Null);

            var email = Find<TMP_InputField>("entry.email");
            email.caretBlinkRate = 0;
            email.ActivateInputField();
            yield return null;
            yield return null;
            Assert.That(email.isFocused, Is.True);
            var emailCaret = email.textViewport.GetComponentInChildren<TMP_SelectionCaret>();
            Assert.That(emailCaret.canvasRenderer.GetMesh()?.vertexCount, Is.EqualTo(4));
            TypeCharacters(email, new string('a', 55) + "+tag@example.org");
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.That(email.textComponent.isTextTruncated, Is.False);
            Assert.That(email.textComponent.rectTransform.anchoredPosition.x, Is.LessThan(0), "A long address should pan with the caret.");
            Assert.That(email.stringPosition, Is.EqualTo(email.text.Length));
            yield return MailPresentationTests.Frame(label.canvas.rootCanvas.gameObject, "LongAddress", 1920, 1080, "ASTRAL_ENTRY_CAPTURE_DIR");
        }

        // 验证常见中英文邮箱标点、密码原文及验证码。无参数，返回 IEnumerator 等待注册界面加载及输入。
        [UnityTest, Timeout(60000)]
        public IEnumerator RegistrationAcceptsPunctuationAndKeepsCodeNumeric()
        {
            Boot("", requireAccount: false);
            yield return Wait(() => Find<Button>("Open registration"), "Login form did not show.");
            Find<Button>("Open registration").onClick.Invoke();
            yield return Wait(() => Find<Button>("Send code"), "Registration form did not show.");
            var email = Find<TMP_InputField>("entry.email");
            var password = Find<TMP_InputField>("entry.password");
            var code = Find<TMP_InputField>("entry.code");
            TypeCharacters(email, "ab.c_1+tag@ex-ample.org");
            Assert.That(email.text, Is.EqualTo("ab.c_1+tag@ex-ample.org"));
            email.stringPosition = 1;
            TypeCharacters(email, ".");
            Assert.That(email.text, Is.EqualTo("a.b.c_1+tag@ex-ample.org"));
            email.text = "";
            TypeCharacters(email, "user＋test＠example。org");
            Assert.That(email.text, Is.EqualTo("user+test@example.org"));
            const string symbols = "!@#$%^&*()_+-=.,:;?<>！。＠";
            TypeCharacters(password, symbols);
            Assert.That(password.text, Is.EqualTo(symbols));
            Assert.That(password.textComponent.text.TrimEnd('\u200b'), Is.EqualTo(new string(password.asteriskChar, symbols.Length)));
            TypeCharacters(code, "-0.123A456");
            Assert.That(code.text, Is.EqualTo("012345"));
            yield return MailPresentationTests.Frame(email.textComponent.canvas.rootCanvas.gameObject, "RegistrationFields", 1920, 1080, "ASTRAL_ENTRY_CAPTURE_DIR");
        }

        // 通过 TMP 的按键处理路径逐字输入。input 为 TMP_InputField 目标框，value 为 string 输入内容，无返回值。
        private static void TypeCharacters(TMP_InputField input, string value)
        {
            foreach (var character in value)
                input.ProcessEvent(new Event { type = EventType.KeyDown, character = character });
            input.ForceLabelUpdate();
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator RegistrationBackClearsPasswordAndVerificationCode()
        {
            Boot("", requireAccount: false);
            yield return Wait(() => Find<Button>("Open registration"), "Login form did not show.");
            Find<Button>("Open registration").onClick.Invoke();
            yield return Wait(() => Find<Button>("Send code"), "Registration form did not show.");
            var fields = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<TMP_InputField>()).ToArray();
            Assert.That(fields.Length, Is.EqualTo(4));
            fields.Single(x => x.contentType == TMP_InputField.ContentType.Password).text = "fixture-only-password";
            fields.Single(x => x.contentType == TMP_InputField.ContentType.IntegerNumber).text = "123456";
            Find<Button>("Return from account form").onClick.Invoke();
            yield return Wait(() => Find<Button>("Open registration"), "Back must show the login form.");
            fields = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<TMP_InputField>()).ToArray();
            Assert.That(fields.Length, Is.EqualTo(2));
            Assert.That(fields.Single(x => x.contentType == TMP_InputField.ContentType.Password).text, Is.Empty);
            Assert.That(server.AccountLogins, Is.Zero);
            Assert.That(server.Selections, Is.Zero);
        }

        private IEnumerator SignIn()
        {
            yield return Wait(() => Find<Button>("Submit account form"), "Login form did not show.");
            var inputs = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<TMP_InputField>())
                .ToArray();
            Assert.That(inputs.Length, Is.EqualTo(2));
            inputs.Single(x => x.contentType == TMP_InputField.ContentType.Password).text = "local-test-only-password";
            inputs.Single(x => x.contentType != TMP_InputField.ContentType.Password).text = "local_test";
            Find<Button>("Submit account form").onClick.Invoke();
        }

        // 无参数。返回 IEnumerator。只读验证当前工作区配对的本机服，停在登录页，不读取已保存的玩家登录信息。
        [UnityTest, Timeout(90000)]
        public IEnumerator LiveWorkspaceOpensHomeLoginWithCurrentEditorContent()
        {
            if (Environment.GetEnvironmentVariable("ASTRAL_EDITOR_SERVER_QA") != "1")
                Assert.Ignore("Explicit local workspace smoke test.");
            string path = Environment.GetEnvironmentVariable("ASTRAL_EDITOR_CONTENT");
            Assert.That(path, Is.EqualTo(Bootstrap.EditorLocalProfile.DefaultPath));
            var profile = JsonUtility.FromJson<Bootstrap.EditorLocalProfile>(File.ReadAllText(path));
            Assert.That(profile.mode, Is.EqualTo("workspace"));
            var endpoint = new Uri(profile.apiUrl);
            Assert.That(endpoint.IsLoopback && endpoint.Scheme == Uri.UriSchemeHttp, Is.True);
            OpenHome(profile.apiUrl, true);
            yield return Wait(() => Find<Button>("Submit account form"), "Workspace startup did not reach account entry.");
            var version = Find<GameText>("Client version");
            Assert.That(version.text, Does.Contain("App:" + Application.version));
            Assert.That(version.text, Does.Contain("R:Editor"));
            Assert.That(Find<BindingMap>("HomeWindow"), Is.Null);
            yield return MailPresentationTests.Frame(version.canvas.rootCanvas.gameObject, "WorkspaceLogin",
                1920, 1080, "ASTRAL_ENTRY_CAPTURE_DIR");
        }

        private void Boot(string minimum, bool requireAccount = true, bool hasVersionRoute = true)
        {
            server = new EntryServer(minimum, hasVersionRoute);
            Environment.SetEnvironmentVariable("ASTRAL_EDITOR_CONTENT", null);
            OpenHome(server.Address, requireAccount);
        }

        // 无参数，返回 void，记录本次用例之前的编辑器启动配置，供退出时还原。
        [SetUp]
        public void SaveEntryEnvironment()
        {
            oldEndpoint = Environment.GetEnvironmentVariable("ASTRAL_FOUNDATION_URL");
            oldSkip = Environment.GetEnvironmentVariable("ASTRAL_TEST_SKIP_ENTRY");
            oldRequireAccount = Environment.GetEnvironmentVariable("ASTRAL_TEST_REQUIRE_ACCOUNT_ENTRY");
            oldMemory = Environment.GetEnvironmentVariable("ASTRAL_TEST_LOGIN_MEMORY");
            oldContent = Environment.GetEnvironmentVariable("ASTRAL_EDITOR_CONTENT");
        }

        // endpoint 为服务根地址，requireAccount 控制账号入口标志。返回 void，使用独立的登录记忆目录。
        private void OpenHome(string endpoint, bool requireAccount)
        {
            Environment.SetEnvironmentVariable("ASTRAL_TEST_LOGIN_MEMORY", Path.GetFullPath(Path.Combine(
                Application.dataPath, "..", ".artifacts", "EntryFlowTests", Guid.NewGuid().ToString("N"))));
            Environment.SetEnvironmentVariable("ASTRAL_FOUNDATION_URL", endpoint);
            Environment.SetEnvironmentVariable("ASTRAL_TEST_SKIP_ENTRY", null);
            Environment.SetEnvironmentVariable("ASTRAL_TEST_REQUIRE_ACCOUNT_ENTRY", requireAccount ? "1" : null);
            scene = EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            if (scene.IsValid() && scene.isLoaded)
                yield return SceneManager.UnloadSceneAsync(scene);
            server?.Dispose();
            Environment.SetEnvironmentVariable("ASTRAL_FOUNDATION_URL", oldEndpoint);
            Environment.SetEnvironmentVariable("ASTRAL_TEST_SKIP_ENTRY", oldSkip);
            Environment.SetEnvironmentVariable("ASTRAL_TEST_REQUIRE_ACCOUNT_ENTRY", oldRequireAccount);
            Environment.SetEnvironmentVariable("ASTRAL_TEST_LOGIN_MEMORY", oldMemory);
            Environment.SetEnvironmentVariable("ASTRAL_EDITOR_CONTENT", oldContent);
            yield return null;
        }

        private T Find<T>(string name) where T : Component =>
            scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<T>())
                .FirstOrDefault(item => item.gameObject.name == global::AstralOath.Client.Core.NodeLabel.Format(name) || item.gameObject.name == global::AstralOath.Client.Core.NodeLabel.Format(name + "(Clone)"));

        private IEnumerator CaptureReady(string name)
        {
            var canvas=Find<Button>("Tap to start").GetComponentInParent<Canvas>().rootCanvas;
            yield return MailPresentationTests.Frame(canvas.gameObject,name,2464,1200,"ASTRAL_ENTRY_CAPTURE_DIR");
        }

        private static IEnumerator Wait(Func<bool> condition, string message)
        {
            float until = Time.realtimeSinceStartup + 35;
            while (!condition() && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(condition(), Is.True, message);
        }

        private sealed class EntryServer : IDisposable
        {
            private readonly HttpListener listener = new HttpListener();
            private readonly Task serving;
            private int selections, authorized, accountLogins, versionChecks, watched, replaced;
            public int Watched => Volatile.Read(ref watched);
            public void Replace() => Interlocked.Exchange(ref replaced, 1);
            public string Address { get; }
            public int Selections => Volatile.Read(ref selections);
            public int AccountLogins => Volatile.Read(ref accountLogins);
            public int VersionChecks => Volatile.Read(ref versionChecks);
            public bool AuthorizedRealmSelection => Volatile.Read(ref authorized) == 1;

            internal EntryServer(string minimum, bool hasVersionRoute)
            {
                var ephemeral = new TcpListener(IPAddress.Loopback, 0);
                ephemeral.Start();
                int port;
                try { port = ((IPEndPoint)ephemeral.LocalEndpoint).Port; }
                finally { ephemeral.Stop(); }
                Address = "http://127.0.0.1:" + port;
                listener.Prefixes.Add(Address + "/");
                listener.Start();
                serving = Serve(minimum, hasVersionRoute);
            }

            private async Task Serve(string minimum, bool hasVersionRoute)
            {
                while (listener.IsListening)
                {
                    HttpListenerContext request;
                    try { request = await listener.GetContextAsync().ConfigureAwait(false); }
                    catch (HttpListenerException) when (!listener.IsListening) { return; }
                    catch (ObjectDisposedException) { return; }
                    try
                    {
                        string reply;
                        switch (request.Request.Url.AbsolutePath)
                        {
                            case "/api/chat/channels/1/events":
                            Interlocked.Exchange(ref watched, Selections);
                            if (Interlocked.Exchange(ref replaced, 0) == 1)
                            {
                                request.Response.StatusCode = 401;
                                reply = "{\"code\":\"session_replaced\"}";
                            }
                            else { request.Response.StatusCode = 503; reply = "{}"; }
                            break;
                        case "/api/entry/login":
                                Interlocked.Increment(ref accountLogins);
                                reply = "{\"token\":\"fixture-admission\"}";
                                break;
                            case "/api/entry/version":
                                Interlocked.Increment(ref versionChecks);
                                if (!hasVersionRoute)
                                {
                                    request.Response.StatusCode = 404;
                                    reply = "{}";
                                    break;
                                }
                                reply = "{\"minimumAppVersion\":\"" + minimum + "\",\"realmId\":\"undying-memory\"}";
                                break;
                            case "/api/entry/select-realm":
                                Interlocked.Increment(ref selections);
                                if (request.Request.Headers["Authorization"] == "Bearer fixture-admission")
                                    Interlocked.Exchange(ref authorized, 1);
                                reply = "{\"token\":\"fixture-arena\",\"player\":{\"id\":\"fixture-player\",\"displayName\":\"Fixture\",\"avatarId\":\"c1001\"}}";
                                break;
                            default:
                                request.Response.StatusCode = 404;
                                reply = "{}";
                                break;
                        }
                        byte[] bytes = Encoding.UTF8.GetBytes(reply);
                        request.Response.ContentType = "application/json";
                        request.Response.ContentLength64 = bytes.Length;
                        await request.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                    }
                    finally { request.Response.Close(); }
                }
            }

            public void Dispose()
            {
                listener.Close();
                if (serving.IsFaulted) throw serving.Exception;
            }
        }
    }
}
#endif
