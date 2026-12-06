#if UNITY_EDITOR_WIN
using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Core;
using AstralOath.Shared.Updates;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class ReplayCacheTests
    {
        [UnityTest]
        public IEnumerator LinkedCacheRootIsRejectedBeforeHistoryDownloadWrites()
        {
            string parent=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/ReplayCacheTests"));
            string root=Path.Combine(parent,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            string target=Path.Combine(root,"Target"),cache=Path.Combine(root,"Cache");
            Directory.CreateDirectory(target);
            try
            {
                using(var link=new System.Diagnostics.Process())
                {
                    link.StartInfo=new System.Diagnostics.ProcessStartInfo("cmd.exe",$"/d /c mklink /J \"{cache}\" \"{target}\"")
                    {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
                    Assert.That(link.Start(),Is.True);
                    Assert.That(link.WaitForExit(5000),Is.True,"Creating the fixture junction timed out.");
                    Assert.That(link.ExitCode,Is.Zero,link.StandardError.ReadToEnd());
                }
                Assert.That((File.GetAttributes(cache)&FileAttributes.ReparsePoint)!=0,Is.True);
                using var rsa=new RSACryptoServiceProvider(2048);
                Assert.That(rsa.ExportParameters(false).Modulus.Length,Is.EqualTo(256),"The fixture needs a real 2048-bit public key.");
                using var assets=new YooAssetService();
                using var archives=new ReplayArchives(assets,new CurrentPresentation(new string('a',32)),
                    Path.Combine(root,"NoContentStore"),new PlayerBaseline{baselineId=new string('b',32),platform="StandaloneWindows64",architecture="x64"},
                    rsa.ExportParameters(false),cache,trustedManifestSource:new Uri("http://127.0.0.1:1/manifest.json"));
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(8));
                var open=archives.OpenAsync(new string('c',32),timeout.Token);
                while(!open.IsCompleted)yield return null;
                Assert.Throws<InvalidDataException>(()=>open.GetAwaiter().GetResult(),
                    "Reject the owned cache root before any network attempt, not only later when staging.");
                Assert.That(Directory.GetFileSystemEntries(target),Is.Empty,"A rejected root must not receive Archives or lock files.");
            }
            finally
            {
                if(Directory.Exists(cache))
                {
                    Assert.That(Path.GetDirectoryName(cache),Is.EqualTo(root));
                    Assert.That((File.GetAttributes(cache)&FileAttributes.ReparsePoint)!=0,Is.True);
                    Directory.Delete(cache); // Remove only this fixture link, never recurse through it.
                }
                Assert.That(Path.GetDirectoryName(root),Is.EqualTo(parent));
                foreach(string path in Directory.GetFileSystemEntries(root,"*",SearchOption.AllDirectories))
                    Assert.That((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,Is.True);
                Directory.Delete(root,true);
            }
        }
    }
}
#endif
