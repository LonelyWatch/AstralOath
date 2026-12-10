using System;
using System.Collections;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class BattleAvatarLeaseTests
    {
        sealed class Counter : IDisposable
        {
            internal int Releases;
            public void Dispose() => Releases++;
        }

        sealed class Unload : ILoadedScene
        {
            internal readonly TaskCompletionSource<bool> First = new();
            internal int Calls;
            public Scene Scene => default;
            public Task UnloadAsync() => ++Calls == 1 ? First.Task : Task.CompletedTask;
        }

        static BattleOnlinePlayers Offer(Counter counter)
        {
            var players = new BattleOnlinePlayers("a", "b", "c1001", "c1002");
            var method = typeof(BattleOnlinePlayers).GetMethod("OwnArtwork");
            Assert.That(method, Is.Not.Null, "The battle needs ownership of the HUD sprites across page replacement.");
            method.Invoke(players, new object[] { counter });
            return players;
        }

        [Test]
        public void RejectedEntryReleasesOnlyItsOwnOffer()
        {
            var rejected = new Counter();
            var players = Offer(rejected);
            var cancelled = new CancellationToken(true);
            var launch = BattleOnlineLaunch.LoadAsync(null, null, null, "", "", "", "", true, cancelled, players);
            Assert.Throws<OperationCanceledException>(() => launch.GetAwaiter().GetResult());
            Assert.That(rejected.Releases, Is.EqualTo(1));
            ((IDisposable)(object)players).Dispose();
            Assert.That(rejected.Releases, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator PageClosureAndFailedUnloadKeepAvatarsUntilSuccessfulRetry()
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var launch = typeof(BattleOnlineLaunch);
            Assert.That(BattleOnlineLaunch.IsActive, Is.False);
            var counter = new Counter();
            var players = Offer(counter);
            var handle = launch.GetField("sceneHandle", flags);
            var current = launch.GetField("playerArtwork", flags);
            var accept = launch.GetMethod("AcceptPlayerArtwork", flags);
            Assert.That(current, Is.Not.Null); Assert.That(accept, Is.Not.Null);
            var returning = launch.GetField("Returning", flags);
            var exited = launch.GetField("Exited", flags);
            var priorReturning = returning.GetValue(null);
            var priorExited = exited.GetValue(null);
            Assert.That(handle.GetValue(null), Is.Null);
            Assert.That(current.GetValue(null), Is.Null);
            var unload = new Unload();
            int notifications = 0;
            try
            {
                accept.Invoke(null, new object[] { players });
                handle.SetValue(null, unload);
                returning.SetValue(null, (Func<Task>)(() => { ((IDisposable)(object)players).Dispose(); return Task.CompletedTask; }));
                exited.SetValue(null, (Action)(() => { Assert.That(counter.Releases, Is.EqualTo(1)); notifications++; }));
                var leaving = BattleOnlineLaunch.ExitAsync();
                Assert.That(unload.Calls, Is.EqualTo(1));
                Assert.That(leaving.IsCompleted, Is.False);
                Assert.That(counter.Releases, Is.Zero);
                unload.First.SetException(new InvalidOperationException("controlled unload failure"));
                while (!leaving.IsCompleted) yield return null;
                Assert.Throws<InvalidOperationException>(() => leaving.GetAwaiter().GetResult());
                Assert.That(handle.GetValue(null), Is.SameAs(unload));
                Assert.That(counter.Releases, Is.Zero);
                Assert.That(notifications, Is.Zero);
                var retry = BattleOnlineLaunch.ExitAsync();
                while (!retry.IsCompleted) yield return null;
                retry.GetAwaiter().GetResult();
                Assert.That(notifications, Is.EqualTo(1));
                Assert.That(counter.Releases, Is.EqualTo(1));
                Assert.That(current.GetValue(null), Is.Null);
            }
            finally
            {
                unload.First.TrySetResult(true);
                handle.SetValue(null, null);
                ((IDisposable)current.GetValue(null))?.Dispose();
                current.SetValue(null, null);
                returning.SetValue(null, priorReturning);
                exited.SetValue(null, priorExited);
            }
        }
    }
}
