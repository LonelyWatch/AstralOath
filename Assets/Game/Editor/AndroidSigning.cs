using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;

namespace AstralOath.Editor
{
    public sealed class AndroidSigning : IDisposable
    {
        private readonly bool custom = PlayerSettings.Android.useCustomKeystore;
        private readonly string store = CaptureStorePath();
        private readonly string storePass = PlayerSettings.Android.keystorePass;
        private readonly string alias = PlayerSettings.Android.keyaliasName;
        private readonly string aliasPass = PlayerSettings.Android.keyaliasPass;
        private bool disposed;

        private AndroidSigning() { }

        private static string CaptureStorePath()
        {
            // The raw getter cannot distinguish project and dedicated keystore roots.
            var resolver = typeof(PlayerSettings.Android).GetMethod("GetAndroidKeystoreFullPath",
                BindingFlags.Static | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            if (resolver == null || resolver.ReturnType != typeof(string))
                throw new BuildFailedException("当前 Unity 不支持安全读取 Android keystore 的实际路径。");
            if (string.IsNullOrEmpty(PlayerSettings.Android.keystoreName)) return PlayerSettings.Android.keystoreName;
            try
            {
                string path = (string)resolver.Invoke(null, null);
                if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path))
                    throw new BuildFailedException("Unity 未返回 Android keystore 的实际绝对路径。");
                return Path.GetFullPath(path);
            }
            catch (Exception exception) when (exception is TargetInvocationException || exception is MemberAccessException ||
                exception is ArgumentException || exception is NotSupportedException || exception is PathTooLongException)
            {
                throw new BuildFailedException("无法安全读取 Android keystore 的实际路径。");
            }
        }

        public static AndroidSigning Apply(bool development, Func<string, string> environment = null)
        {
            environment ??= Environment.GetEnvironmentVariable;
            var values = new[]
            {
                environment("ASTRAL_ANDROID_KEYSTORE"),
                environment("ASTRAL_ANDROID_ALIAS"),
                environment("ASTRAL_ANDROID_STORE_PASS"),
                environment("ASTRAL_ANDROID_ALIAS_PASS")
            };
            int present = 0;
            foreach (string value in values)
                if (!string.IsNullOrWhiteSpace(value)) present++;
            if (present != 4 && (present != 0 || !development))
                throw new BuildFailedException("Android 发布构建需要完整的 ASTRAL_ANDROID_KEYSTORE、ASTRAL_ANDROID_ALIAS、ASTRAL_ANDROID_STORE_PASS 和 ASTRAL_ANDROID_ALIAS_PASS 环境变量。开发构建可全部省略以使用 debug 签名。");

            string path = null;
            if (present == 4)
            {
                try { path = Path.GetFullPath(values[0]); }
                catch (Exception exception) when (exception is ArgumentException ||
                    exception is NotSupportedException || exception is PathTooLongException)
                {
                    throw new BuildFailedException("ASTRAL_ANDROID_KEYSTORE 必须指向现有 keystore 文件。");
                }
                if (!File.Exists(path))
                    throw new BuildFailedException("ASTRAL_ANDROID_KEYSTORE 必须指向现有 keystore 文件。");
            }

            var scope = new AndroidSigning();
            try
            {
                if (present == 4)
                {
                    PlayerSettings.Android.keystoreName = path;
                    PlayerSettings.Android.keyaliasName = values[1];
                    PlayerSettings.Android.keystorePass = values[2];
                    PlayerSettings.Android.keyaliasPass = values[3];
                }
                PlayerSettings.Android.useCustomKeystore = present == 4;
                return scope;
            }
            catch
            {
                scope.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            PlayerSettings.Android.keystoreName = store;
            PlayerSettings.Android.keystorePass = storePass;
            PlayerSettings.Android.keyaliasName = alias;
            PlayerSettings.Android.keyaliasPass = aliasPass;
            PlayerSettings.Android.useCustomKeystore = custom;
            disposed = true;
        }
    }
}
