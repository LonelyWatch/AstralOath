using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Threading;

namespace AstralOath.Shared.Updates
{
    internal static class ContentDirectoryRollback
    {
        // Recovery must outlive the cancelled installation, but must not wait indefinitely for a lock.
        internal static Task MoveAsync(string source, string destination) =>
            MoveAsync(source, destination, CancellationToken.None);

        internal static async Task MoveAsync(string source, string destination, CancellationToken token, Action validatePaths = null)
        {
            var elapsed = Stopwatch.StartNew();
            while (true)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    validatePaths?.Invoke();
                    Directory.Move(source, destination);
                    return;
                }
                catch (Exception error) when (IsTemporaryWindowsError(error))
                {
                    token.ThrowIfCancellationRequested();
                    double remaining = 1000d - elapsed.Elapsed.TotalMilliseconds;
                    if (remaining <= 0d) throw;
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(50d, remaining)), token).ConfigureAwait(false);
                }
            }
        }

        private static bool IsTemporaryWindowsError(Exception error)
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ||
                !(error is IOException || error is UnauthorizedAccessException))
                return false;
            int code = error.HResult & 0xffff;
            return code == 5 || code == 32 || code == 33;
        }
    }
}