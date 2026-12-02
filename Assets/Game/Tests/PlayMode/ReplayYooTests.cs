using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class ReplayYooTests
    {
        [UnityTest]
        public IEnumerator StoppingRuntimeDoesNotLeaveAnArchiveWaitingOnDestroyedOperations()
        {
            using var current=new YooAssetService();
            var create=typeof(YooAssetService).GetMethod("CreateArchive",BindingFlags.Static|BindingFlags.NonPublic);
            var archive=(YooAssetService)create.Invoke(null,create.GetParameters().Length==0?null:new object[]{current});
            var close=(Task)typeof(YooAssetService).GetMethod("CloseAsync",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(archive,null);
            current.Dispose();
            double deadline=Time.realtimeSinceStartupAsDouble+2;
            while(!close.IsCompleted&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            Assert.That(close.IsCompleted,Is.True,"Global runtime shutdown must complete cleanup without another Yoo operation update.");
            close.GetAwaiter().GetResult();
        }
        [UnityTest]
        public IEnumerator CancelledArchiveInitializationCanFinishAndReleaseIndependently()
        {
            string root=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/battle-record-review/YooInit",Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(root);
            using var current=new YooAssetService();
            var archive=(YooAssetService)typeof(YooAssetService).GetMethod("CreateArchive",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{current});
            using var cancel=new System.Threading.CancellationTokenSource();cancel.Cancel();
            var initialize=archive.InitializeAsync(cancel.Token,root);
            Assert.That(initialize.IsCanceled,Is.True,"Caller cancellation must stop waiting for archive initialization.");
            var close=(Task)typeof(YooAssetService).GetMethod("CloseAsync",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(archive,null);
            yield return Wait(close);
            var second=(YooAssetService)typeof(YooAssetService).GetMethod("CreateArchive",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{current});
            var release=(Task)typeof(YooAssetService).GetMethod("CloseAsync",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(second,null);yield return Wait(release);
            if(Directory.Exists(root)&&Path.GetFileName(root).Length==32&&root.Contains(Path.Combine(".artifacts","battle-record-review","YooInit")))Directory.Delete(root,true);
        }
        [UnityTest]
        public IEnumerator ArchiveManifestAndAssetsReleaseWithoutDestroyingCurrentOwner()
        {
            string source=Environment.GetEnvironmentVariable("ASTRAL_REPLAY_TEST_PACKAGE"),root=Environment.GetEnvironmentVariable("ASTRAL_REPLAY_TEST_ARCHIVE");
            if(string.IsNullOrEmpty(source)||string.IsNullOrEmpty(root))Assert.Ignore("Requires signed Foundation and separately namespaced ReplayArchive offline roots; Editor simulation cannot test native bundle isolation.");
            source=Path.GetFullPath(source);root=Path.GetFullPath(root);
            using var current=new YooAssetService();using var currentScope=new BindingScope(default);
            YooAssetService archive=null;
            try
            {
                var initialize=current.InitializeAsync(currentScope.Token,source);yield return Wait(initialize);
                var before=current.LoadAsync<TextAsset>("code/manifest",currentScope);yield return Wait(before);
                string expected=before.Result.text;
                archive=(YooAssetService)typeof(YooAssetService).GetMethod("CreateArchive",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{current});
                var open=archive.InitializeAsync(currentScope.Token,root);yield return Wait(open);
                using(var playback=new BindingScope(default))
                {
                    var old=archive.LoadAsync<TextAsset>("code/manifest",playback);yield return Wait(old);
                    Assert.That(ReferenceEquals(old.Result,before.Result),Is.False,"Historical data must be an independently owned bundle object.");
                    var currentManifest=AstralOath.Shared.Updates.HotUpdateManifest.Parse(before.Result.bytes);
                    AstralOath.Shared.Updates.HotUpdateManifest.Parse(old.Result.bytes).Validate(currentManifest.baselineId,currentManifest.platform,currentManifest.architecture);
                    var scene=archive.LoadAdditiveAsync("battle/online-scene",playback.Token);yield return Wait(scene);
                    Assert.That(scene.Result.Scene.isLoaded,Is.True);
                    var unload=scene.Result.UnloadAsync();yield return Wait(unload);
                }
                var close=(Task)typeof(YooAssetService).GetMethod("CloseAsync",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(archive,null);yield return Wait(close);archive=null;
                var after=current.LoadAsync<TextAsset>("code/manifest",currentScope);yield return Wait(after);
                Assert.That(after.Result&&after.Result.text==expected,Is.True,"Releasing replay must keep the current owner's resources usable.");
            }
            finally
            {
                archive?.Dispose();
            }
        }
        private static IEnumerator Wait(Task task)
        {
            double deadline=Time.realtimeSinceStartupAsDouble+45;
            while(!task.IsCompleted&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            Assert.That(task.IsCompleted,Is.True,"Native archive operation timed out.");task.GetAwaiter().GetResult();
        }
    }
}
