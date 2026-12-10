using System;
using System.Collections;
using UnityEngine;

namespace AstralOath.Client.Bootstrap
{
    /// <summary>The standalone Windows process owns the native window policy.</summary>
    public sealed class PcWindow : MonoBehaviour
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        static PcWindow owner;
        WindowsAspect native;
        bool windowed;
        Exception reported;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOwner() { if (owner) owner.Release(); owner = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Create()
        {
            if (owner) return;
            var root = new GameObject("PcWindow");
            owner = root.AddComponent<PcWindow>();
            DontDestroyOnLoad(root);
        }

        IEnumerator Start()
        {
            float deadline = Time.realtimeSinceStartup + 10;
            while (Time.realtimeSinceStartup < deadline)
            {
                var handle = WindowsAspect.FindPlayerWindow();
                if (handle != IntPtr.Zero)
                {
                    try
                    {
                        native = new WindowsAspect(handle);
                        windowed = Screen.fullScreenMode == FullScreenMode.Windowed;
                        native.IsWindowed = windowed;
                        if (windowed)
                        {
                            var args = Environment.GetCommandLineArgs();
                            bool explicitSize = Array.Exists(args, arg => arg == "-screen-width" || arg == "-screen-height");
                            if (explicitSize) native.Normalize();
                            else native.SetClientSize(WindowAspect.DefaultWidth, WindowAspect.DefaultHeight);
                        }
                    }
                    catch (Exception error) { Debug.LogException(error); Release(); }
                    yield break;
                }
                yield return null;
            }
            Debug.LogWarning("The Windows player window was not available for aspect control.");
        }

        void LateUpdate()
        {
            if (native == null) return;
            bool current = Screen.fullScreenMode == FullScreenMode.Windowed;
            native.IsWindowed = current;
            if (current && !windowed) native.Normalize();
            windowed = current;
            if (native.LastError != null && !ReferenceEquals(reported, native.LastError))
            {
                reported = native.LastError;
                Debug.LogException(reported);
            }
        }

        void Release() { native?.Dispose(); native = null; }
        void OnApplicationQuit() => Release();
        void OnDestroy() { StopAllCoroutines(); Release(); if (owner == this) owner = null; }
#endif
    }
}
