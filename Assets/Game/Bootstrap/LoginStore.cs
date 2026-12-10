using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace AstralOath.Client.Bootstrap
{
    internal static class LoginStore
    {
        // Called on Unity's main thread; Android Keystore/JNI never runs on a worker.
        internal static LoginMemory Create(Uri endpoint)
        {
            try
            {
                string directory;
#if UNITY_ANDROID && !UNITY_EDITOR
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                using var noBackup = activity.Call<AndroidJavaObject>("getNoBackupFilesDir");
                directory = noBackup.Call<string>("getAbsolutePath");
#elif UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                directory = Application.persistentDataPath;
#if UNITY_EDITOR
                string testDirectory = Environment.GetEnvironmentVariable("ASTRAL_TEST_LOGIN_MEMORY");
                if (!string.IsNullOrWhiteSpace(testDirectory)) directory = Path.GetFullPath(testDirectory);
#endif
#else
                return null;
#endif
#if UNITY_ANDROID || UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                string scope = Application.identifier + "|" + endpoint.AbsoluteUri;
                using var hash = SHA256.Create();
                byte[] digest = hash.ComputeHash(Encoding.UTF8.GetBytes(scope));
                string name = "Login" + BitConverter.ToString(digest, 0, 6).Replace("-", "");
                return new LoginMemory(Path.Combine(directory, name), scope);
#endif
            }
            catch (Exception error)
            {
                Debug.LogWarning("Protected login memory unavailable: " + error.GetType().Name);
                return null;
            }
        }
    }
}
