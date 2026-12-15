#if UNITY_EDITOR
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using AstralOath.Shared.Updates;
using UnityEngine;

namespace AstralOath.Client.Bootstrap
{
    [Serializable]
    public sealed class EditorLocalProfile
    {
        public string apiUrl, manifestUrl, signatureUrl;
        public int apiPid, feedPid;
        public string apiStartUtcTicks, feedStartUtcTicks;
        public string storePath, baselinePath, publicKeyPath, replayCachePath;
        public long contentVersion;
        public string mode, presentationId;

        public static string DefaultPath =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/BattleCompat/EditorContent.json"));

        public bool UsesWorkspace(string path, Uri api)
        {
            if (string.IsNullOrEmpty(mode) && string.IsNullOrEmpty(presentationId)) return false;
            if (mode != "workspace" || !string.Equals(Path.GetFullPath(path), DefaultPath, StringComparison.OrdinalIgnoreCase)
                || api.Scheme != Uri.UriSchemeHttp || api.Host != IPAddress.Loopback.ToString() || api.AbsolutePath != "/"
                || !string.IsNullOrEmpty(manifestUrl) || !string.IsNullOrEmpty(signatureUrl) || contentVersion != 0
                || !string.IsNullOrEmpty(storePath) || !string.IsNullOrEmpty(baselinePath) || !string.IsNullOrEmpty(publicKeyPath)
                || !string.IsNullOrEmpty(replayCachePath) || feedPid != 0 || !string.IsNullOrEmpty(feedStartUtcTicks))
                throw new InvalidDataException("A local workspace cannot supply a signed release or a replay archive.");
            ReplayArchiveCheck.RequireId(presentationId);
            return true;
        }

        public static bool OwnedListener(Uri address, int pid, string startUtcTicks)
        {
            if (pid < 1 || address.Host != IPAddress.Loopback.ToString() ||
                !long.TryParse(startUtcTicks, NumberStyles.None, CultureInfo.InvariantCulture, out long started)) return false;
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.StartTime.ToUniversalTime().Ticks != started) return false;
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                var attempt = socket.BeginConnect(IPAddress.Loopback, address.Port, null, null);
                using var wait = attempt.AsyncWaitHandle;
                if (!wait.WaitOne(TimeSpan.FromMilliseconds(250))) return false;
                socket.EndConnect(attempt);
                return !process.HasExited;
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception || error is SocketException)
            {
                return false;
            }
        }
    }
}
#endif
