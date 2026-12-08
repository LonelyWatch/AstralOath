using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace AstralOath.Shared.Updates
{
    // Each call owns its hash and algorithm handles. No cached file trust or global native state.
    internal static class ContentHash
    {
        internal static byte[] Compute(Stream source,CancellationToken token)
        {
            if(source==null)throw new ArgumentNullException(nameof(source));
            token.ThrowIfCancellationRequested();
            return RuntimeInformation.IsOSPlatform(OSPlatform.Windows)?ComputeWindows(source,token):ComputeManaged(source,token);
        }

        internal static byte[] ComputeManaged(Stream source,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using(var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer=new byte[65536];int read;
                while((read=source.Read(buffer,0,buffer.Length))>0)
                {token.ThrowIfCancellationRequested();hash.AppendData(buffer,0,read);}
                token.ThrowIfCancellationRequested();return hash.GetHashAndReset();
            }
        }

        private static byte[] ComputeWindows(Stream source,CancellationToken token)
        {
            IntPtr algorithm=IntPtr.Zero,hash=IntPtr.Zero;
            try
            {
                Require(BCryptOpenAlgorithmProvider(out algorithm,"SHA256",null,0));
                // Windows 7+ owns and releases the hash-object buffer with this handle.
                Require(BCryptCreateHash(algorithm,out hash,IntPtr.Zero,0,IntPtr.Zero,0,0));
                var buffer=new byte[65536];int read;
                while((read=source.Read(buffer,0,buffer.Length))>0)
                {token.ThrowIfCancellationRequested();Require(BCryptHashData(hash,buffer,read,0));}
                token.ThrowIfCancellationRequested();
                var digest=new byte[32];Require(BCryptFinishHash(hash,digest,digest.Length,0));return digest;
            }
            finally
            {
                if(hash!=IntPtr.Zero)BCryptDestroyHash(hash);
                if(algorithm!=IntPtr.Zero)BCryptCloseAlgorithmProvider(algorithm,0);
            }
        }
        private static void Require(int status)
        {if(status!=0)throw new CryptographicException("Windows SHA256 failed: 0x"+status.ToString("X8"));}

        [DllImport("bcrypt.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        private static extern int BCryptOpenAlgorithmProvider(out IntPtr algorithm,string id,string provider,int flags);
        [DllImport("bcrypt.dll",ExactSpelling=true)]
        private static extern int BCryptCreateHash(IntPtr algorithm,out IntPtr hash,IntPtr hashObject,int hashObjectSize,IntPtr secret,int secretSize,int flags);
        [DllImport("bcrypt.dll",ExactSpelling=true)]
        private static extern int BCryptHashData(IntPtr hash,[In] byte[] input,int size,int flags);
        [DllImport("bcrypt.dll",ExactSpelling=true)]
        private static extern int BCryptFinishHash(IntPtr hash,[Out] byte[] output,int size,int flags);
        [DllImport("bcrypt.dll",ExactSpelling=true)]
        private static extern int BCryptDestroyHash(IntPtr hash);
        [DllImport("bcrypt.dll",ExactSpelling=true)]
        private static extern int BCryptCloseAlgorithmProvider(IntPtr algorithm,int flags);
    }
}
