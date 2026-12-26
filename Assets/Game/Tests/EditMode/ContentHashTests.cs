using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using AstralOath.Shared.Updates;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class ContentHashTests
    {
        private static byte[] Compute(Stream source,CancellationToken token=default,string method="Compute")
        {
            var type=typeof(ContentUpdater).Assembly.GetType("AstralOath.Shared.Updates.ContentHash",true);
            try{return (byte[])type.GetMethod(method,BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{source,token});}
            catch(TargetInvocationException error){System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw();throw;}
        }
        [TestCase("","e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
        [TestCase("abc","ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
        public void StandardVectorsRemainIdentical(string text,string expected)
        {using var source=new MemoryStream(Encoding.ASCII.GetBytes(text));Assert.That(Hex(Compute(source)),Is.EqualTo(expected));}

        [Test]
        public void MillionByteStandardVectorRemainsIdentical()
        {using var source=new MemoryStream(Encoding.ASCII.GetBytes(new string('a',1000000)));Assert.That(Hex(Compute(source)),Is.EqualTo("cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0"));}

        [TestCase(1)][TestCase(55)][TestCase(56)][TestCase(63)][TestCase(64)][TestCase(65)]
        [TestCase(65535)][TestCase(65536)][TestCase(65537)][TestCase(1000000)]
        public void BlockBoundariesAndShortReadsMatchThePortableProvider(int count)
        {
            var bytes=new byte[count];new System.Random(count+193).NextBytes(bytes);
            byte[] expected;using(var reference=SHA256.Create())expected=reference.ComputeHash(bytes);
            using var native=new MemoryStream(bytes);Assert.That(Compute(native),Is.EqualTo(expected));
            using var shortReads=new ShortReads(bytes);Assert.That(Compute(shortReads),Is.EqualTo(expected));
            using var portable=new MemoryStream(bytes);Assert.That(Compute(portable,default,"ComputeManaged"),Is.EqualTo(expected));
        }
        [Test]
        public void CancelledAndInterruptedStreamsDoNotReturnATrustedDigest()
        {
            using var cancelled=new CancellationTokenSource();cancelled.Cancel();
            Assert.Throws<OperationCanceledException>(()=>Compute(Stream.Null,cancelled.Token));
            using var work=new CancellationTokenSource();using var source=new CancelRead(work);
            Assert.Throws<OperationCanceledException>(()=>Compute(source,work.Token));
            using var broken=new BrokenRead();Assert.Throws<IOException>(()=>Compute(broken));
            using var recovered=new MemoryStream(Encoding.ASCII.GetBytes("abc"));
            Assert.That(Hex(Compute(recovered)),Is.EqualTo("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"));
        }
        [Test]
        public void SameLengthAndTimestampCorruptionStillFailsEveryPayloadCheck()
        {
            string parent=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/Dec9Replay/HashScratch"));
            string root=Path.Combine(parent,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
            string path=Path.Combine(root,"Payload.bin");var bytes=new byte[131073];new System.Random(154).NextBytes(bytes);
            try
            {
                File.WriteAllBytes(path,bytes);var timestamp=File.GetLastWriteTimeUtc(path);
                var type=typeof(ContentUpdater).Assembly.GetType("AstralOath.Shared.Updates.ContentEntry",true);
                var entry=Activator.CreateInstance(type);type.GetProperty("Size").SetValue(entry,(long)bytes.Length);
                using(var hash=SHA256.Create())type.GetProperty("Sha256").SetValue(entry,Hex(hash.ComputeHash(bytes)));
                using var http=new System.Net.Http.HttpClient();
                using var key = new RSACryptoServiceProvider(2048) { PersistKeyInCsp = false };
                var updater=new ContentUpdater(root,http,key,1,3);
                var match=typeof(ContentUpdater).GetMethod("Matches",BindingFlags.Instance|BindingFlags.NonPublic);
                Assert.That(match,Is.Not.Null);
                Assert.That(match.Invoke(updater,new[]{(object)path,entry,CancellationToken.None}),Is.True);
                bytes[65536]^=1;File.WriteAllBytes(path,bytes);File.SetLastWriteTimeUtc(path,timestamp);
                Assert.That(match.Invoke(updater,new[]{(object)path,entry,CancellationToken.None}),Is.False,
                    "A prior verification or unchanged metadata must not bypass SHA256 after changing a payload byte.");
            }
            finally{if(File.Exists(path))File.Delete(path);if(Directory.Exists(root))Directory.Delete(root);}
        }
        private static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
        private sealed class ShortReads:MemoryStream
        {internal ShortReads(byte[] bytes):base(bytes){}public override int Read(byte[] b,int o,int c)=>base.Read(b,o,Math.Min(17,c));}
        private sealed class CancelRead:MemoryStream
        {private readonly CancellationTokenSource cancel;internal CancelRead(CancellationTokenSource cancel):base(new byte[131072]){this.cancel=cancel;}public override int Read(byte[] b,int o,int c){int read=base.Read(b,o,c);cancel.Cancel();return read;}}
        private sealed class BrokenRead:MemoryStream
        {public override int Read(byte[] b,int o,int c)=>throw new IOException("controlled stream read failure");}
    }
}
