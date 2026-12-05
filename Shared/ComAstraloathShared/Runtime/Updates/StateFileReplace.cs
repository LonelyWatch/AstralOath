using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace AstralOath.Shared.Updates
{
    internal static class StateFileReplace
    {
        private const int MaxBytes=1024*1024;
        private const int RetryMilliseconds=1000;

        // Caller retains the install or journal lease throughout this small state-file operation.
        internal static void Replace(string source,string destination,CancellationToken token,Action<string,string> replace=null)
        {
            token.ThrowIfCancellationRequested();
            source=Path.GetFullPath(source);destination=Path.GetFullPath(destination);
            var comparison=RuntimeInformation.IsOSPlatform(OSPlatform.Windows)?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
            if(string.Equals(source,destination,comparison)||!string.Equals(Path.GetDirectoryName(source),Path.GetDirectoryName(destination),comparison))
                throw new InvalidDataException("State replacement requires distinct files in the same directory.");
            var sourceIdentity=ReadIdentity(source);var destinationIdentity=ReadIdentity(destination);
            var elapsed=Stopwatch.StartNew();
            while(true)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if(replace==null)File.Replace(source,destination,null);
                    else replace(source,destination);
                    return;
                }
                catch(IOException error)when(IsRetryable(error))
                {
                    RequireIdentity(source,sourceIdentity);RequireIdentity(destination,destinationIdentity);
                    token.ThrowIfCancellationRequested();
                    double remaining=RetryMilliseconds-elapsed.Elapsed.TotalMilliseconds;
                    if(remaining<=0)throw;
                    if(token.WaitHandle.WaitOne((int)Math.Ceiling(Math.Min(100d,remaining))))token.ThrowIfCancellationRequested();
                    token.ThrowIfCancellationRequested();
                    // A writer outside the caller's lease must never have its state overwritten.
                    RequireIdentity(source,sourceIdentity);RequireIdentity(destination,destinationIdentity);
                    if(elapsed.Elapsed.TotalMilliseconds>=RetryMilliseconds)throw;
                }
            }
        }

        private static bool IsRetryable(IOException error)=>RuntimeInformation.IsOSPlatform(OSPlatform.Windows)&&
            (error.HResult==unchecked((int)0x80070497)||error.HResult==1175);

        private static Identity ReadIdentity(string path)
        {
            ContentPathGuard.RejectLink(path);
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if(stream.Length>MaxBytes)throw new InvalidDataException("State replacement exceeds its size limit.");
                var bytes=new byte[(int)stream.Length];int offset=0,read;
                while(offset<bytes.Length&&(read=stream.Read(bytes,offset,bytes.Length-offset))>0)offset+=read;
                if(offset!=bytes.Length||stream.ReadByte()!=-1)throw new InvalidDataException("State replacement identity changed while reading.");
                using(var hash=SHA256.Create())return new Identity(bytes.Length,Convert.ToBase64String(hash.ComputeHash(bytes)));
            }
        }

        private static void RequireIdentity(string path,Identity expected)
        {
            Identity actual;
            try{actual=ReadIdentity(path);}
            catch(IOException error){throw new InvalidDataException("State replacement no longer has its original files.",error);}
            if(actual.Size!=expected.Size||actual.Digest!=expected.Digest)
                throw new InvalidDataException("State replacement no longer has its original bytes.");
        }

        private sealed class Identity
        {
            internal readonly int Size;
            internal readonly string Digest;
            internal Identity(int size,string digest){Size=size;Digest=digest;}
        }
    }
}
