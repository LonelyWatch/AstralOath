using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
#endif

namespace AstralOath.Client.Bootstrap
{
    internal static class LoginCipher
    {
        internal static byte Platform
        {
            get
            {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                return 1;
#elif UNITY_ANDROID && !UNITY_EDITOR
                return 2;
#else
                return 0;
#endif
            }
        }
        internal static byte[] Protect(byte[] data, byte[] scope) => Transform(data, scope, true);
        internal static byte[] Unprotect(byte[] data, byte[] scope) => Transform(data, scope, false);
        private static byte[] Transform(byte[] data, byte[] scope, bool protect)
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            Blob input = default, entropy = default, result = default;
            try
            {
                input = Copy(data); entropy = Copy(scope);
                bool ok = protect
                    ? CryptProtectData(ref input, "AstralOathLogin", ref entropy, IntPtr.Zero, IntPtr.Zero, 1, out result)
                    : CryptUnprotectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, 1, out result);
                if (!ok || result.Length < 1 || result.Length > 16384) throw new CryptographicException("Login protection failed.");
                var bytes = new byte[result.Length]; Marshal.Copy(result.Data, bytes, 0, bytes.Length); return bytes;
            }
            finally { Release(ref input, false); Release(ref entropy, false); Release(ref result, true); }
#elif UNITY_ANDROID && !UNITY_EDITOR
            try { return AndroidTransform(data, scope, protect); }
            catch (AndroidJavaException) { throw new CryptographicException("Login protection failed."); }
#else
            throw new PlatformNotSupportedException("Protected login memory is unavailable on this platform.");
#endif
        }
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        [StructLayout(LayoutKind.Sequential)] private struct Blob { internal int Length; internal IntPtr Data; }
        private static Blob Copy(byte[] bytes)
        {
            var blob = new Blob { Length = bytes.Length, Data = Marshal.AllocHGlobal(bytes.Length) };
            Marshal.Copy(bytes, 0, blob.Data, bytes.Length); return blob;
        }
        private static void Release(ref Blob blob, bool local)
        {
            if (blob.Data == IntPtr.Zero) return;
            for (int i = 0; i < Math.Min(blob.Length, 16384); i++) Marshal.WriteByte(blob.Data, i, 0);
            if (local) LocalFree(blob.Data); else Marshal.FreeHGlobal(blob.Data);
            blob = default;
        }
        [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CryptProtectData(ref Blob input, string description,
            ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
        [DllImport("crypt32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CryptUnprotectData(ref Blob input, IntPtr description,
            ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
#elif UNITY_ANDROID && !UNITY_EDITOR
        private const string Alias = "AstralOathLogin";
        private static byte[] AndroidTransform(byte[] data, byte[] scope, bool protect)
        {
            using var storeClass = new AndroidJavaClass("java.security.KeyStore");
            using var store = storeClass.CallStatic<AndroidJavaObject>("getInstance", "AndroidKeyStore");
            var load = AndroidJNI.GetMethodID(store.GetRawClass(), "load", "(Ljava/io/InputStream;[C)V");
            store.Call(load, new object[] { null, null });
            if (!store.Call<bool>("containsAlias", Alias))
            {
                if (!protect) throw new CryptographicException("Login protection key is unavailable.");
                using var generatorClass = new AndroidJavaClass("javax.crypto.KeyGenerator");
                using var generator = generatorClass.CallStatic<AndroidJavaObject>("getInstance", "AES", "AndroidKeyStore");
                using var builder = new AndroidJavaObject("android.security.keystore.KeyGenParameterSpec$Builder", Alias, 3);
                using var modes = builder.Call<AndroidJavaObject>("setBlockModes", (object)new[] { "GCM" });
                using var padding = builder.Call<AndroidJavaObject>("setEncryptionPaddings", (object)new[] { "NoPadding" });
                using var spec = builder.Call<AndroidJavaObject>("build");
                generator.Call("init", spec);
                using var generated = generator.Call<AndroidJavaObject>("generateKey");
            }
            var getKey = AndroidJNI.GetMethodID(store.GetRawClass(), "getKey", "(Ljava/lang/String;[C)Ljava/security/Key;");
            using var key = store.Call<AndroidJavaObject>(getKey, Alias, null);
            using var cipherClass = new AndroidJavaClass("javax.crypto.Cipher");
            using var cipher = cipherClass.CallStatic<AndroidJavaObject>("getInstance", "AES/GCM/NoPadding");
            sbyte[] input = null, aad = Signed(scope), result = null, iv = null;
            try
            {
                if (protect) { cipher.Call("init", 1, key); input = Signed(data); }
                else
                {
                    if (data.Length < 28) throw new CryptographicException("Invalid login ciphertext.");
                    iv = new sbyte[12]; Buffer.BlockCopy(data, 0, iv, 0, 12);
                    using var parameters = new AndroidJavaObject("javax.crypto.spec.GCMParameterSpec", 128, iv);
                    cipher.Call("init", 2, key, parameters);
                    input = new sbyte[data.Length - 12]; Buffer.BlockCopy(data, 12, input, 0, input.Length);
                }
                cipher.Call("updateAAD", (object)aad);
                result = cipher.Call<sbyte[]>("doFinal", (object)input);
                if (protect)
                {
                    iv = cipher.Call<sbyte[]>("getIV");
                    if (iv.Length != 12) throw new CryptographicException("Invalid login nonce.");
                }
                var bytes = new byte[result.Length + (protect ? 12 : 0)];
                if (protect) Buffer.BlockCopy(iv, 0, bytes, 0, 12);
                Buffer.BlockCopy(result, 0, bytes, protect ? 12 : 0, result.Length); return bytes;
            }
            finally { Clear(input); Clear(aad); Clear(result); Clear(iv); }
        }
        private static sbyte[] Signed(byte[] bytes) { var value = new sbyte[bytes.Length]; Buffer.BlockCopy(bytes, 0, value, 0, bytes.Length); return value; }
        private static void Clear(sbyte[] bytes) { if (bytes != null) Array.Clear(bytes, 0, bytes.Length); }
#endif
    }
}
