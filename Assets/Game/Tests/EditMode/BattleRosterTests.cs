using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Tiny in-memory packs only. These tests must never open the full battle scene.
    public sealed class BattleRosterTests
    {
        private const string AssemblyName = "AstralOath.Client.BattleScene";
        private const string Shared = "battle/roster/shared";
        private const string First = "battle/roster/c1001";
        private const string Second = "battle/roster/c1062";

        private sealed class Assets : IAssetService
        {
            internal readonly Dictionary<string, Object> Values = new Dictionary<string, Object>();
            internal readonly List<string> Requested = new List<string>();
            internal readonly List<string> Released = new List<string>();
            internal string Fail, Block;
            internal readonly TaskCompletionSource<bool> Gate = new TaskCompletionSource<bool>();
            public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                Requested.Add(address);
                if (address == Block) await Gate.Task;
                scope.Token.ThrowIfCancellationRequested();
                if (address == Fail) throw new IOException("Controlled missing pack: " + address);
                if (!Values.TryGetValue(address, out var value) || !(value is T typed))
                    throw new IOException("Unexpected pack address/type: " + address);
                scope.Add(() => Released.Add(address));
                return typed;
            }
        }

        private sealed class Fixture : IDisposable
        {
            internal readonly Assets Provider = new Assets();
            internal readonly BindingScope Owner = new BindingScope(CancellationToken.None);
            internal readonly TextAsset Index;
            internal readonly object Roster;
            private readonly List<Object> objects = new List<Object>();
            internal Fixture()
            {
                var type = RequiredType("BattleRosterAssets");
                Assert.That(typeof(IDisposable).IsAssignableFrom(type), Is.True);
                Assert.That(typeof(MonoBehaviour).IsAssignableFrom(type), Is.False);
                var packType = RequiredType("BattleHeroAssets");
                Assert.That(typeof(ScriptableObject).IsAssignableFrom(packType), Is.True);
                foreach (var row in new[] { (Shared, "shared"), (First, "c1001"), (Second, "c1062") })
                {
                    var pack = ScriptableObject.CreateInstance(packType);
                    objects.Add(pack);
                    var id = packType.GetField("heroId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    Assert.That(id, Is.Not.Null, "Every pack must carry its checked roster identity.");
                    id.SetValue(pack, row.Item2);
                    Provider.Values.Add(row.Item1, pack);
                }
                Index = new TextAsset(new JObject
                {
                    ["schemaVersion"] = 1, ["sharedAddress"] = Shared,
                    ["sharedPath"] = "Assets/Shared.asset",
                    ["heroes"] = new JArray(
                        new JObject { ["id"] = "c1001", ["address"] = First, ["path"] = "Assets/C1001.asset" },
                        new JObject { ["id"] = "c1062", ["address"] = Second, ["path"] = "Assets/C1062.asset" })
                }.ToString());
                objects.Add(Index);
                var constructor = type.GetConstructor(new[] { typeof(IAssetService), typeof(TextAsset), typeof(BindingScope) });
                Assert.That(constructor, Is.Not.Null, "Provider and lifetime must be explicit, including archived replays.");
                Roster = constructor.Invoke(new object[] { Provider, Index, Owner });
            }
            internal Task Prepare(params string[] ids) => Call(Roster, "PrepareAsync", ids, CancellationToken.None);
            internal Task Select(params string[] ids) => Call(Roster, "SelectAsync", ids, CancellationToken.None);
            internal Task Replay(params string[] ids) => Call(Roster, "SelectReplayAsync", ids, CancellationToken.None);
            internal object Hero(string id) => Roster.GetType().GetMethod("GetHero").Invoke(Roster, new object[] { id });
            public void Dispose()
            {
                try { Owner.Dispose(); }
                finally
                {
                    try { (Roster as IDisposable)?.Dispose(); }
                    finally { foreach (var value in objects) Object.DestroyImmediate(value); }
                }
            }
        }

        [UnityTest]
        public IEnumerator SelectedHeroesOnlyLoadSharedAndTheirPacksOnce() => Complete(SelectedHeroesOnlyLoadSharedAndTheirPacksOnceCore);

        private async Task SelectedHeroesOnlyLoadSharedAndTheirPacksOnceCore()
        {
            using var fixture = new Fixture();
            await fixture.Prepare("c1001", "c1001");
            await fixture.Prepare("c1001");
            Assert.That(fixture.Provider.Requested, Is.EquivalentTo(new[] { Shared, First }));
            Assert.That(fixture.Hero("c1001"), Is.SameAs(fixture.Provider.Values[First]));
            Assert.That(fixture.Provider.Released, Is.Empty);
        }

        [UnityTest]
        public IEnumerator FinalRosterReleasesBannedWarmPackAndKeepsCommittedPacksUntilOwnerCloses() => Complete(FinalRosterReleasesBannedWarmPackAndKeepsCommittedPacksUntilOwnerClosesCore);

        private async Task FinalRosterReleasesBannedWarmPackAndKeepsCommittedPacksUntilOwnerClosesCore()
        {
            using var fixture = new Fixture();
            await fixture.Prepare("c1001", "c1062");
            await fixture.Select("c1001");
            Assert.That(fixture.Provider.Released, Is.EqualTo(new[] { Second }));
            fixture.Owner.Dispose();
            ((IDisposable)fixture.Roster).Dispose();
            Assert.That(fixture.Provider.Released, Is.EquivalentTo(fixture.Provider.Requested));
            Assert.That(fixture.Provider.Released.GroupBy(value => value).All(group => group.Count() == 1), Is.True);
        }

        [UnityTest]
        public IEnumerator CurrentAndHistoricalProvidersNeverSharePackObjectsOrCache() => Complete(CurrentAndHistoricalProvidersNeverSharePackObjectsOrCacheCore);

        private async Task CurrentAndHistoricalProvidersNeverSharePackObjectsOrCacheCore()
        {
            using var current = new Fixture();
            using var archived = new Fixture();
            await current.Select("c1001");
            await archived.Select("c1001");
            Assert.That(current.Hero("c1001"), Is.SameAs(current.Provider.Values[First]));
            Assert.That(archived.Hero("c1001"), Is.SameAs(archived.Provider.Values[First]));
            Assert.That(archived.Hero("c1001"), Is.Not.SameAs(current.Hero("c1001")));
            current.Owner.Dispose();
            Assert.That(archived.Provider.Released, Is.Empty);
        }

        [UnityTest]
        public IEnumerator ParentCancellationRejectsLateLoadAndReleasesAlreadyLoadedSharedPack() => Complete(ParentCancellationRejectsLateLoadAndReleasesAlreadyLoadedSharedPackCore);

        private async Task ParentCancellationRejectsLateLoadAndReleasesAlreadyLoadedSharedPackCore()
        {
            using var fixture = new Fixture();
            fixture.Provider.Block = First;
            var pending = fixture.Prepare("c1001");
            Assert.That(pending.IsCompleted, Is.False);
            fixture.Owner.Dispose();
            fixture.Provider.Gate.TrySetResult(true);
            await RejectsAsync<OperationCanceledException>(async () => await pending);
            Assert.That(fixture.Provider.Released.Count(value => value == Shared), Is.EqualTo(1));
            Assert.That(fixture.Provider.Released.Count(value => value == First), Is.EqualTo(0));
            await Task.CompletedTask;
        }

        [UnityTest]
        public IEnumerator FailedPackCanRetryAndFailureNeverPoisonsAnotherProvider() => Complete(FailedPackCanRetryAndFailureNeverPoisonsAnotherProviderCore);

        private async Task FailedPackCanRetryAndFailureNeverPoisonsAnotherProviderCore()
        {
            using var fixture = new Fixture();
            fixture.Provider.Fail = First;
            await RejectsAsync<IOException>(async () => await fixture.Prepare("c1001"));
            fixture.Provider.Fail = null;
            await fixture.Prepare("c1001");
            Assert.That(fixture.Provider.Requested.Count(value => value == First), Is.EqualTo(2));
            Assert.That(fixture.Hero("c1001"), Is.SameAs(fixture.Provider.Values[First]));
        }

        [UnityTest]
        public IEnumerator WrongPackIdentityFailsAndReleasesItsHandle() => Complete(WrongPackIdentityFailsAndReleasesItsHandleCore);

        private async Task WrongPackIdentityFailsAndReleasesItsHandleCore()
        {
            using var fixture = new Fixture();
            fixture.Provider.Values[First] = fixture.Provider.Values[Second];
            await RejectsAsync<InvalidOperationException>(async () => await fixture.Prepare("c1001"));
            Assert.That(fixture.Provider.Released.Count(value => value == First), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator DuplicateCommonSourceUsesTheSameAssetIdentityAndConflictingRowsFail() => Complete(DuplicateCommonSourceUsesTheSameAssetIdentityAndConflictingRowsFailCore);

        private async Task DuplicateCommonSourceUsesTheSameAssetIdentityAndConflictingRowsFailCore()
        {
            using var fixture = new Fixture();
            var document = new TextAsset("{}");
            var conflicting = new TextAsset("{\"other\":true}");
            try
            {
                SetRows(fixture.Provider.Values[Shared], document);
                SetRows(fixture.Provider.Values[First], document);
                await fixture.Select("c1001");
                var property = fixture.Roster.GetType().GetProperty("SkillAssets");
                Assert.That(property, Is.Not.Null, "Merged session skill rows must expose their complete common+hero closure.");
                Assert.That(((System.Collections.IEnumerable)property.GetValue(fixture.Roster)).Cast<object>().Count(), Is.EqualTo(1));
                using var other = new Fixture();
                SetRows(other.Provider.Values[Shared], document);
                SetRows(other.Provider.Values[First], conflicting);
                await RejectsAsync<InvalidOperationException>(async () => await other.Select("c1001"));
            }
            finally { Object.DestroyImmediate(document); Object.DestroyImmediate(conflicting); }

            void SetRows(Object pack, TextAsset value)
            {
                var rowType = RequiredType("BattleSkillPresentationAsset");
                var row = Activator.CreateInstance(rowType);
                rowType.GetField("source").SetValue(row, "effect/common-test.cfx");
                rowType.GetField("document").SetValue(row, value);
                var rows = Array.CreateInstance(rowType, 1);
                rows.SetValue(row, 0);
                var field = pack.GetType().GetField("skillAssets", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                Assert.That(field, Is.Not.Null);
                field.SetValue(pack, rows);
            }
        }

        [UnityTest]
        public IEnumerator ReplayMergesDistinctCopiesWithIdenticalPixelsAndRejectsChangedBytes() => Complete(async () =>
        {
            using var fixture = new Fixture();
            var original = new TextAsset("{}"){name = "shared"};
            var copy = new TextAsset("{}"){name = "shared"};
            var changed = new TextAsset("{\"different\":1}"){name = "shared"};
            var red = MakeTexture(Color.red);
            var identical = MakeTexture(Color.red);
            var blue = MakeTexture(Color.blue);
            try
            {
                Row(Shared, original, red);
                Row(First, copy, identical);
                Row(Second, copy, blue);
                await RejectsAsync<InvalidOperationException>(() => fixture.Select("c1001"));
                await fixture.Replay("c1001");
                var assets = (IEnumerable)fixture.Roster.GetType().GetProperty("SkillAssets").GetValue(fixture.Roster);
                Assert.That(assets.Cast<object>().Count(), Is.EqualTo(1));
                await RejectsAsync<InvalidOperationException>(() => fixture.Replay("c1062"));
                Row(Second, changed, identical);
                await RejectsAsync<InvalidOperationException>(() => fixture.Replay("c1062"));
            }
            finally
            {
                foreach (var asset in new Object[] { original, copy, changed, red, identical, blue }) Object.DestroyImmediate(asset);
            }

            void Row(string address, TextAsset document, Texture2D texture)
            {
                var type = RequiredType("BattleSkillPresentationAsset");
                var value = Activator.CreateInstance(type);
                type.GetField("source").SetValue(value, "effect/shared.scsp");
                type.GetField("document").SetValue(value, document);
                type.GetField("pages").SetValue(value, new[] { texture });
                type.GetField("pageNames").SetValue(value, new[] { "shared" });
                var rows = Array.CreateInstance(type, 1);
                rows.SetValue(value, 0);
                var pack = fixture.Provider.Values[address];
                pack.GetType().GetField("skillAssets", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(pack, rows);
            }

            Texture2D MakeTexture(Color pixel)
            {
                var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false, true) { name = "shared" };
                texture.SetPixel(0, 0, pixel);
                texture.Apply(false);
                return texture;
            }
        });

        [UnityTest]
        public IEnumerator UnknownHeroFailsBeforeLoadingAnyPack() => Complete(UnknownHeroFailsBeforeLoadingAnyPackCore);

        private async Task UnknownHeroFailsBeforeLoadingAnyPackCore()
        {
            using var fixture = new Fixture();
            await RejectsAsync<InvalidOperationException>(async () => await fixture.Select("c999999"));
            Assert.That(fixture.Provider.Requested, Is.Empty);
        }

        [Test]
        public void RuntimeHostRequiresExplicitProviderAndSupportsAnAwaitableOfflineEntry()
        {
            var host = RequiredType("BattleHudPreview");
            Assert.That(host.GetMethod("BindRosterAssets", new[] { typeof(IAssetService), typeof(BindingScope) }), Is.Not.Null);
            var preview = host.GetMethod("StartPreviewAsync", new[] { typeof(IAssetService), typeof(CancellationToken) });
            Assert.That(preview, Is.Not.Null, "Offline tests/developer preview need an explicit provider, not a hidden current-package fallback.");
            Assert.That(preview.ReturnType, Is.EqualTo(typeof(Task)));
        }

        // Yield to Unity's main-thread synchronization context until async assertions finish.
        // GetResult is called only after completion; faults keep their original exception type.
        private static IEnumerator Complete(Func<Task> action)
        {
            var task = action();
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        private static async Task RejectsAsync<T>(Func<Task> action) where T : Exception
        {
            try { await action(); }
            catch (Exception error)
            {
                Assert.That(error, Is.InstanceOf<T>());
                return;
            }
            Assert.Fail("Expected " + typeof(T).Name + " from the rejected asynchronous operation.");
        }

        private static Type RequiredType(string name)
        {
            var type = Type.GetType("AstralOath.Client.BattleScene." + name + ", " + AssemblyName);
            Assert.That(type, Is.Not.Null, "Missing owned battle roster implementation: " + name);
            return type;
        }
        private static Task Call(object target, string name, string[] ids, CancellationToken token)
        {
            var method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null, new[] { typeof(IEnumerable<string>), typeof(CancellationToken) }, null);
            Assert.That(method, Is.Not.Null, "Missing cancellable roster preparation contract: " + name);
            try { return (Task)method.Invoke(target, new object[] { ids, token }); }
            catch (TargetInvocationException error) when (error.InnerException != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                throw;
            }
        }
    }
}
