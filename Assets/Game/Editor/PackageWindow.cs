using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public sealed class PackageWindow : EditorWindow
    {
        private static readonly string[] Platforms = { "Windows", "Android", "Both" };
        private static readonly string[] PlatformLabels = { "Windows", "Android", "Windows + Android" };
        private static readonly string[] Kinds = { "Hot", "Full" };
        private static readonly string[] KindLabels = { "热更包", "强更包（最小安装包 + 资源）" };
        private static readonly string[] Textures = { "Etc2", "Astc" };
        private static readonly string[] TextureLabels = { "ETC2（默认）", "ASTC" };
        private PackageProfile profile;
        private PackageJob job;
        private string root, status = "", storePassword = "", aliasPassword = "";
        private bool details, dirty;
        private Vector2 scroll;

        [MenuItem("Tools/打包工具", false, 1)]
        public static void Open() => GetWindow<PackageWindow>("AstralOath 打包");

        private void OnEnable()
        {
            minSize = new Vector2(590, 460);
            try
            {
                root = HotUpdateBuildSettings.ToolRoot;
                bool existing = File.Exists(Path.Combine(root, "UserSettings/PackageLocal.json"));
                profile = PackageProfile.Load(root, EditorApplication.applicationPath);
                if (!existing) ImportExistingSettings();
                details = !existing;
            }
            catch (Exception exception) { status = exception.Message; }
            EditorApplication.update += Poll;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Poll;
            job?.Dispose();
            job = null;
            storePassword = aliasPassword = "";
            if (dirty && profile != null)
            {
                try { profile.Save(root); }
                catch (Exception exception) { Debug.LogError("打包参数保存失败：" + exception.Message +
                    " (" + exception.GetType().Name + ", 0x" + exception.HResult.ToString("x8") + ")"); }
            }
        }

        private void ImportExistingSettings()
        {
            var old = HotUpdateBuildSettings.LoadLocal();
            if (!string.IsNullOrWhiteSpace(old.signingKey)) profile.SigningKey = old.signingKey;
            if (!string.IsNullOrWhiteSpace(old.contentPublicKey)) profile.ContentPublicKey = old.contentPublicKey;
            if (!string.IsNullOrWhiteSpace(old.contentManifestUrl)) profile.Windows.ManifestUrl = old.contentManifestUrl;
            if (!string.IsNullOrWhiteSpace(old.contentSignatureUrl)) profile.Windows.SignatureUrl = old.contentSignatureUrl;
            if (old.development) profile.Development = true;
            if (old.developmentHttp) profile.DevelopmentHttp = true;
            dirty = true;
        }

        private void Poll()
        {
            if (job == null) return;
            try
            {
                if (job.Poll()) { Repaint(); return; }
                bool success = job.ExitCode == 0;
                status = success ? "打包完成，已通过签名校验。" : "打包未完成，请查看下方日志。";
                if (success)
                {
                    try { profile = PackageProfile.Load(root, EditorApplication.applicationPath); }
                    catch (Exception exception) { status = "打包成功，但参数读取失败：" + exception.Message; }
                }
            }
            catch (Exception exception) { status = "打包状态读取失败：" + exception.Message; }
            job.Dispose();
            EditorApplication.update -= Poll;
            // Keep the bounded output visible until the next run or window close.
            Repaint();
        }

        private void OnGUI()
        {
            if (profile == null) { EditorGUILayout.HelpBox(status, MessageType.Error); return; }
            bool running = job != null && job.IsRunning;
            string error = null;
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("打包工具", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("选择平台与包类型，确认参数后直接打包。", EditorStyles.wordWrappedLabel);
            GUILayout.Space(10);
            using (new EditorGUI.DisabledScope(running))
            {
                EditorGUI.BeginChangeCheck();
                profile.UiPlatform = Choice("目标平台", profile.UiPlatform, Platforms, PlatformLabels);
                profile.UiKind = Choice("包类型", profile.UiKind, Kinds, KindLabels);
                if (profile.UiPlatform != "Windows") profile.UiTexture = Choice("Android 纹理", profile.UiTexture, Textures, TextureLabels);
                profile.AppVersion = EditorGUILayout.TextField("应用版本", profile.AppVersion);
                profile.ContentVersion = EditorGUILayout.LongField("资源版本", profile.ContentVersion);
                if (profile.UiPlatform != "Windows" && profile.UiKind == "Full")
                    profile.AndroidVersionCode = EditorGUILayout.IntField("Android versionCode", profile.AndroidVersionCode);
                if (EditorGUI.EndChangeCheck()) dirty = true;

                if (profile.UiKind == "Hot")
                    EditorGUILayout.HelpBox("使用上次强更的母包。启动层或原生资源改变时需要重新打强更。", MessageType.Info);
                details = EditorGUILayout.Foldout(details, "下载地址与签名设置（首次填写，之后记住）", true);
                if (details)
                {
                    EditorGUI.BeginChangeCheck();
                    using (new EditorGUI.DisabledScope(true)) EditorGUILayout.TextField("Unity（自动识别）", profile.Unity);
                    string oldKey = profile.SigningKey;
                    profile.SigningKey = PathField("内容 RSA 私钥", profile.SigningKey, false);
                    if (oldKey != profile.SigningKey && !string.IsNullOrWhiteSpace(profile.SigningKey))
                    {
                        try
                        {
                            string sibling = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Path.Combine(root, profile.SigningKey))), "public.json");
                            if (File.Exists(sibling)) profile.ContentPublicKey = sibling;
                        }
                        catch (Exception) { /* The profile validator reports invalid input paths. */ }
                    }
                    profile.ContentPublicKey = PathField("内容公钥 JSON", profile.ContentPublicKey, false);
                    profile.OutputRoot = PathField("构建输出目录", profile.OutputRoot, true);
                    profile.ReleaseRoot = PathField("签名资源目录", profile.ReleaseRoot, true);
                    profile.GameApiUrl = EditorGUILayout.TextField("正式游戏 API 根地址", profile.GameApiUrl);
                    if (profile.UiPlatform != "Android") TargetFields("Windows", profile.Windows);
                    if (profile.UiPlatform != "Windows") TargetFields("Android", profile.Target("Android", profile.UiTexture));
                    profile.Development = EditorGUILayout.Toggle("开发构建", profile.Development);
                    profile.DevelopmentHttp = EditorGUILayout.Toggle("本机 HTTP 测试", profile.DevelopmentHttp);
                    if (profile.UiPlatform != "Windows" && profile.UiKind == "Full")
                    {
                        GUILayout.Space(6);
                        EditorGUILayout.LabelField("Android APK 签名", EditorStyles.boldLabel);
                        profile.AndroidKeystore = PathField("Keystore 文件", profile.AndroidKeystore, false);
                        profile.AndroidAlias = EditorGUILayout.TextField("密钥别名", profile.AndroidAlias);
                        storePassword = EditorGUILayout.PasswordField("Keystore 口令", storePassword);
                        aliasPassword = EditorGUILayout.PasswordField("别名口令", aliasPassword);
                        EditorGUILayout.LabelField("口令仅用于本次窗口会话，不保存到配置。", EditorStyles.miniLabel);
                    }
                    if (EditorGUI.EndChangeCheck()) dirty = true;
                }
                error = InputError();
                if (!string.IsNullOrEmpty(error))
                {
                    EditorGUILayout.HelpBox(error, MessageType.Warning);
                    if (GUILayout.Button("填写缺少的设置")) details = true;
                }
            }
            if (job != null && !string.IsNullOrEmpty(job.Output))
            {
                EditorGUILayout.LabelField("执行日志", EditorStyles.boldLabel);
                EditorGUILayout.SelectableLabel(job.Output, EditorStyles.textArea, GUILayout.MinHeight(100), GUILayout.MaxHeight(240));
            }
            EditorGUILayout.EndScrollView();
            GUILayout.Space(8);
            using (new EditorGUI.DisabledScope(running))
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("保存参数", GUILayout.Height(30))) Save();
                using (new EditorGUI.DisabledScope(!string.IsNullOrEmpty(error) || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling))
                    if (GUILayout.Button("开始打包", GUILayout.Height(36))) BeginBuild();
            }
            if (running)
            {
                EditorGUILayout.HelpBox("正在后台打包。关闭窗口或重载脚本会取消本次任务。", MessageType.Info);
                if (GUILayout.Button("取消打包")) { job.Cancel(); status = "已取消打包。"; }
            }
            if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.None);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("打开输出目录")) OpenFolder(profile.OutputRoot);
                if (GUILayout.Button("打开签名资源")) OpenFolder(profile.ReleaseRoot);
                if (GUILayout.Button("查看打包日志")) OpenFolder(".artifacts/QuickPackage");
            }
        }

        private void TargetFields(string label, PackageProfile.TargetSettings target)
        {
            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
            target.ProjectName = EditorGUILayout.TextField("独立打包工程名", target.ProjectName);
            if (profile.UiKind == "Full")
            {
                target.ManifestUrl = EditorGUILayout.TextField("资源清单 URL", target.ManifestUrl);
                target.SignatureUrl = EditorGUILayout.TextField("清单签名 URL", target.SignatureUrl);
            }
            target.BaselinePath = PathField("母包归档（热更使用）", target.BaselinePath, true);
        }

        private void Save()
        {
            try { profile.Save(root); dirty = false; status = "参数已保存。"; }
            catch (Exception exception) { status = "保存失败：" + exception.Message; }
        }

        private void BeginBuild()
        {
            try
            {
                string error = InputError();
                if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException(error);
                profile.Save(root);
                dirty = false;
                var secrets = new Dictionary<string, string>();
                if (profile.UiPlatform != "Windows" && profile.UiKind == "Full" &&
                    (!string.IsNullOrWhiteSpace(profile.AndroidKeystore) || !string.IsNullOrWhiteSpace(storePassword) || !string.IsNullOrWhiteSpace(aliasPassword)))
                {
                    if (string.IsNullOrWhiteSpace(profile.AndroidKeystore) || string.IsNullOrWhiteSpace(profile.AndroidAlias) ||
                        string.IsNullOrWhiteSpace(storePassword) || string.IsNullOrWhiteSpace(aliasPassword))
                        throw new InvalidOperationException("请填写完整的 Android Keystore、别名及两个口令。");
                    secrets["ASTRAL_ANDROID_KEYSTORE"] = Path.GetFullPath(Path.Combine(root, profile.AndroidKeystore));
                    secrets["ASTRAL_ANDROID_ALIAS"] = profile.AndroidAlias;
                    secrets["ASTRAL_ANDROID_STORE_PASS"] = storePassword;
                    secrets["ASTRAL_ANDROID_ALIAS_PASS"] = aliasPassword;
                }
                job?.Dispose();
                string powershell = Path.Combine(root, ".tools/powershell/pwsh.exe");
                job = PackageJob.Start(root, powershell, profile.UiPlatform, profile.UiKind, profile.UiTexture, secrets);
                status = "已开始打包。";
                EditorApplication.update -= Poll;
                EditorApplication.update += Poll;
            }
            catch (Exception exception) { status = "无法开始：" + exception.Message; details = true; }
        }

        private string InputError()
        {
            string error = profile.Validate(root, profile.UiPlatform, profile.UiKind, profile.UiTexture);
            if (!string.IsNullOrEmpty(error) || profile.UiPlatform == "Windows" || profile.UiKind != "Full") return error;
            bool manual = !string.IsNullOrWhiteSpace(profile.AndroidKeystore) || !string.IsNullOrWhiteSpace(profile.AndroidAlias) ||
                !string.IsNullOrWhiteSpace(storePassword) || !string.IsNullOrWhiteSpace(aliasPassword);
            if (manual)
                return string.IsNullOrWhiteSpace(profile.AndroidKeystore) || string.IsNullOrWhiteSpace(profile.AndroidAlias) ||
                    string.IsNullOrWhiteSpace(storePassword) || string.IsNullOrWhiteSpace(aliasPassword)
                    ? "请填写完整的 Android Keystore、别名及两个口令。口令只保留在本次窗口。" : null;
            if (profile.Development) return null;
            foreach (string key in new[] { "ASTRAL_ANDROID_KEYSTORE", "ASTRAL_ANDROID_ALIAS", "ASTRAL_ANDROID_STORE_PASS", "ASTRAL_ANDROID_ALIAS_PASS" })
                if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(key)))
                    return "正式 Android 包需要签名：请在设置中选择 Keystore，填写别名及两个口令。";
            return null;
        }

        private static string Choice(string label, string value, string[] values, string[] labels) =>
            values[EditorGUILayout.Popup(label, Mathf.Max(0, Array.IndexOf(values, value)), labels)];

        private string PathField(string label, string value, bool folder)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                value = EditorGUILayout.TextField(label, value ?? "");
                if (GUILayout.Button("选择", GUILayout.Width(50)))
                {
                    string absolute;
                    try { absolute = string.IsNullOrEmpty(value) ? root : Path.GetFullPath(Path.Combine(root, value)); }
                    catch (Exception) { absolute = root; }
                    string selected = folder ? EditorUtility.OpenFolderPanel(label, absolute, "") :
                        EditorUtility.OpenFilePanel(label, Directory.Exists(absolute) ? absolute : Path.GetDirectoryName(absolute), "");
                    if (!string.IsNullOrEmpty(selected)) value = selected;
                }
                return value;
            }
        }

        private void OpenFolder(string value)
        {
            try
            {
                string path = Path.GetFullPath(Path.Combine(root, value));
                if (Directory.Exists(path)) EditorUtility.RevealInFinder(path);
                else status = "该目录尚未生成，成功打包后可打开。";
            }
            catch (Exception exception) { status = "无法打开目录：" + exception.Message; }
        }
    }
}
