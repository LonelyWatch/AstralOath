using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using AstralOath.Shared.Updates;

namespace AstralOath.Client.Bootstrap
{
    public sealed class LoginMemory
    {
        private const int MaxRecord = 16384, FrameMagic = 0x31434C41, FileMagic = 0x314D4C41;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly string directory, record, guard;
        private readonly byte[] scope;
        public LoginMemory(string directory, string scope)
        {
            if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrWhiteSpace(scope) || scope.Length > 8192)
                throw new ArgumentException("Login memory requires a directory and a bounded application scope.");
            this.directory = Path.GetFullPath(directory);
            record = Path.Combine(this.directory, "LoginRecord.bin"); guard = Path.Combine(this.directory, "LoginGuard.bin");
            using var hash = SHA256.Create(); this.scope = hash.ComputeHash(Encoding.UTF8.GetBytes("AstralOath.LoginMemory.1|" + scope));
        }
        public bool TryRead(out string account, out string password)
        {
            account = password = ""; byte[] bytes = null, encrypted = null, plain = null;
            if (LoginCipher.Platform == 0) return false;
            try
            {
                Check(record); if (!File.Exists(record)) return false;
                bytes = Read(record);
                if (bytes.Length < 10 || Number(bytes, 0) != FileMagic || bytes[4] != LoginCipher.Platform || Number(bytes, 5) != bytes.Length - 9)
                    return false;
                encrypted = new byte[bytes.Length - 9]; Buffer.BlockCopy(bytes, 9, encrypted, 0, encrypted.Length);
                plain = LoginCipher.Unprotect(encrypted, scope);
                if (plain.Length < 78 || Number(plain, 0) != FrameMagic) return false;
                int a = Number(plain, 36), p = Number(plain, 40);
                if (a < 1 || a > 1016 || p < 1 || p > 512 || plain.Length != 76 + a + p || !Equal(plain, 4, scope)) return false;
                using var hash = SHA256.Create(); byte[] digest = hash.ComputeHash(plain, 0, plain.Length - 32);
                try { if (!Equal(plain, plain.Length - 32, digest)) return false; } finally { Clear(digest); }
                string savedAccount = Utf8.GetString(plain, 44, a), savedPassword = Utf8.GetString(plain, 44 + a, p);
                Validate(savedAccount, savedPassword); account = savedAccount; password = savedPassword; return true;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException ||
                error is CryptographicException || error is ArgumentException || error is NotSupportedException) { return false; }
            finally { Clear(bytes); Clear(encrypted); Clear(plain); }
        }
        public void Save(string account, string password)
        {
            if (LoginCipher.Platform == 0) throw new PlatformNotSupportedException("Protected login memory is unavailable on this platform.");
            Validate(account, password);
            byte[] plain = null, encrypted = null, bytes = null; string temporary = null; bool created = false;
            try
            {
                plain = Frame(account, password); encrypted = LoginCipher.Protect(plain, scope);
                if (encrypted.Length < 1 || encrypted.Length > MaxRecord - 9) throw new CryptographicException("Invalid protected login record.");
                bytes = new byte[encrypted.Length + 9]; Put(bytes, 0, FileMagic); bytes[4] = LoginCipher.Platform; Put(bytes, 5, encrypted.Length);
                Buffer.BlockCopy(encrypted, 0, bytes, 9, encrypted.Length);
                Check(directory); Directory.CreateDirectory(directory);
                using var lease = Lease(); byte[] expected = Identity(record);
                temporary = Path.Combine(directory, "LoginTmp" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".bin");
                Check(temporary);
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { created = true; stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                Commit(temporary, bytes, expected);
            }
            catch (EncoderFallbackException) { throw new ArgumentException("Login credentials cannot be encoded."); }
            finally
            {
                try { if (temporary != null) CleanupTemporary(temporary, bytes, created); }
                finally { Clear(plain); Clear(encrypted); Clear(bytes); }
            }
        }
        private void CleanupTemporary(string path, byte[] expected, bool created)
        {
            if (!created) return;
            Check(path);
            if (File.Exists(path) && Same(Read(path), expected)) File.Delete(path);
        }
        public void Forget()
        {
            Check(directory); if (!Directory.Exists(directory)) return;
            using var lease = Lease(); Check(record); if (File.Exists(record)) File.Delete(record);
        }
        private FileStream Lease()
        {
            var elapsed = Stopwatch.StartNew();
            while (true)
            {
                Check(guard);
                try { return new FileStream(guard, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) when (elapsed.ElapsedMilliseconds < 1000) { Thread.Sleep(25); }
            }
        }
        private void Commit(string temporary, byte[] desired, byte[] expected)
        {
            var elapsed = Stopwatch.StartNew();
            while (true)
            {
                Check(temporary); Check(record);
                if (!Same(Identity(record), expected) || !Same(Read(temporary), desired)) throw new InvalidDataException("Login memory changed during save.");
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                if (MoveFileEx(temporary, record, 1 | 8)) return;
                int error = Marshal.GetLastWin32Error();
                if ((error != 5 && error != 32 && error != 33) || elapsed.ElapsedMilliseconds >= 1000)
                    throw new IOException("Login memory could not be atomically saved.");
#elif UNITY_ANDROID && !UNITY_EDITOR
                if (Rename(temporary, record) == 0) return;
                throw new IOException("Login memory could not be atomically saved.");
#else
                throw new PlatformNotSupportedException("Protected login memory is unavailable on this platform.");
#endif
                Thread.Sleep(25);
            }
        }
        private void Check(string path) => ContentPathGuard.Check(directory, path);
        private byte[] Identity(string path) => File.Exists(CheckPath(path)) ? Read(path) : null;
        private string CheckPath(string path) { Check(path); return path; }
        private byte[] Read(string path)
        {
            Check(path);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length < 0 || stream.Length > MaxRecord) throw new InvalidDataException("Login memory exceeds its size limit.");
            var bytes = new byte[(int)stream.Length]; int offset = 0, count;
            while (offset < bytes.Length && (count = stream.Read(bytes, offset, bytes.Length - offset)) > 0) offset += count;
            if (offset != bytes.Length || stream.ReadByte() != -1) throw new InvalidDataException("Login memory changed while reading.");
            return bytes;
        }
        private byte[] Frame(string account, string password)
        {
            byte[] a = null, p = null, plain = null, digest = null;
            try
            {
                a = Utf8.GetBytes(account); p = Utf8.GetBytes(password); plain = new byte[76 + a.Length + p.Length];
                Put(plain, 0, FrameMagic); Buffer.BlockCopy(scope, 0, plain, 4, 32); Put(plain, 36, a.Length); Put(plain, 40, p.Length);
                Buffer.BlockCopy(a, 0, plain, 44, a.Length); Buffer.BlockCopy(p, 0, plain, 44 + a.Length, p.Length);
                using var hash = SHA256.Create(); digest = hash.ComputeHash(plain, 0, plain.Length - 32);
                Buffer.BlockCopy(digest, 0, plain, plain.Length - 32, 32); return plain;
            }
            catch { Clear(plain); throw; }
            finally { Clear(a); Clear(p); Clear(digest); }
        }
        private static void Validate(string account, string password)
        {
            if (string.IsNullOrWhiteSpace(account) || account.Length > 254 || string.IsNullOrEmpty(password) || password.Length > 128)
                throw new ArgumentException("Invalid login credential lengths.");
        }
        private static bool Same(byte[] a, byte[] b) => a == null ? b == null : b != null && a.Length == b.Length && Equal(a, 0, b);
        private static bool Equal(byte[] source, int offset, byte[] value)
        { int difference = 0; for (int i = 0; i < value.Length; i++) difference |= source[offset + i] ^ value[i]; return difference == 0; }
        private static int Number(byte[] bytes, int offset) => bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24;
        private static void Put(byte[] bytes, int offset, int value) { for (int i = 0; i < 4; i++) bytes[offset + i] = (byte)(value >> (i * 8)); }
        private static void Clear(byte[] bytes) { if (bytes != null) Array.Clear(bytes, 0, bytes.Length); }
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool MoveFileEx(string source, string destination, int flags);
#elif UNITY_ANDROID && !UNITY_EDITOR
        [DllImport("libc", EntryPoint = "rename", SetLastError = true)] private static extern int Rename(string source, string destination);
#endif
    }
}
