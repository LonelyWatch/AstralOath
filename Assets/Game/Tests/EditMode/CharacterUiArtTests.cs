using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class CharacterUiArtTests
    {
        const string Index = "character/ui/index", Group = "character/ui/thumbs/g0031";
        const string GuidB = "22222222222222222222222222222222";
        const string SpriteA = "character/ui/sprite/" + CharacterArtIndexTests.GuidA, SpriteB = "character/ui/sprite/" + GuidB;
        readonly Dictionary<string, Object> values = new Dictionary<string, Object>();
        readonly List<Object> owned = new List<Object>();
        readonly List<string> requests = new List<string>(), releases = new List<string>();
        BindingScope lifetime, owner;
        GateAssets assets;
        Sprite first, second;

        sealed class GateAssets : IAssetService
        {
            readonly CharacterUiArtTests test;
            internal string block;
            internal readonly TaskCompletionSource<bool> gate = new TaskCompletionSource<bool>();
            internal GateAssets(CharacterUiArtTests test) { this.test = test; }
            public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                test.requests.Add(address);
                if (address == block) await gate.Task;
                T value = (T)test.values[address];
                scope.Add(() => test.releases.Add(address));
                return value;
            }
        }

        T Own<T>(T item) where T : Object { owned.Add(item); return item; }

        [SetUp]
        public void SetUp()
        {
            lifetime = new BindingScope(default);
            owner = new BindingScope(default);
            assets = new GateAssets(this);
            var texture = Own(new Texture2D(2, 2));
            first = Own(Sprite.Create(texture, new Rect(0, 0, 1, 1), Vector2.zero));
            second = Own(Sprite.Create(texture, new Rect(1, 1, 1, 1), Vector2.zero));
            string skill = "{\"id\":\"c1001.s1\",\"variant\":\"speedUp\",\"address\":\"" + SpriteB + "\"}";
            string row = CharacterArtIndexTests.Row("c1001").Replace("[]", "[" + skill + "]")
                .Replace("\"detailAddress\":\"" + SpriteA, "\"detailAddress\":\"character/ui/sprite/33333333333333333333333333333333")
                .Replace("\"wideAddress\":\"" + SpriteA, "\"wideAddress\":\"character/ui/sprite/44444444444444444444444444444444");
            values[Index] = Own(new TextAsset(CharacterArtIndexTests.Index(row, CharacterArtIndexTests.Row("c1002").Replace(CharacterArtIndexTests.GuidA, GuidB),
                CharacterArtIndexTests.Row("c1062").Replace("g0031", "g0033"))));
            values[SpriteA] = first;
            values[SpriteB] = second;
            var group = Own(ScriptableObject.CreateInstance<CharacterThumbGroup>());
            group.heroes = new[] { new CharacterThumbGroup.Entry { id = "c1001", sprite = first }, new CharacterThumbGroup.Entry { id = "c1002", sprite = second } };
            values[Group] = group;
        }

        [TearDown]
        public void TearDown()
        {
            owner.Dispose(); lifetime.Dispose();
            for (int i = owned.Count - 1; i >= 0; i--) Object.DestroyImmediate(owned[i]);
            owned.Clear(); values.Clear(); releases.Clear(); requests.Clear();
        }

        [UnityTest]
        public IEnumerator OpeningLoadsOnlyLightweightIndex() => Complete(OpeningLoadsOnlyLightweightIndexCore());

        async Task OpeningLoadsOnlyLightweightIndexCore()
        {
            await CharacterUiArt.CreateAsync(assets, lifetime);
            Assert.That(requests, Is.EqualTo(new[] { Index }));
        }

        [UnityTest]
        public IEnumerator RequestedThumbnailsShareOneGroupAndReleaseExactlyOnce() => Complete(RequestedThumbnailsShareOneGroupAndReleaseExactlyOnceCore());

        async Task RequestedThumbnailsShareOneGroupAndReleaseExactlyOnceCore()
        {
            var art = await CharacterUiArt.CreateAsync(assets, lifetime);
            using var thumbnails = await art.AcquireThumbnailsAsync(new[] { "c1002", "c1001", "c1002" }, owner);
            Assert.That(requests, Is.EqualTo(new[] { Index, Group }));
            Assert.That(thumbnails.Get("c1001"), Is.SameAs(first));
            Assert.That(thumbnails.Get("c1002"), Is.SameAs(second));
            thumbnails.Dispose();
            owner.Dispose();
            Assert.That(thumbnails.Get("c1002"), Is.Null);
            Assert.That(releases.FindAll(x => x == Group), Has.Count.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator SpriteAndSkillResolveOnlyTheirDeclaredAddresses() => Complete(SpriteAndSkillResolveOnlyTheirDeclaredAddressesCore());

        async Task SpriteAndSkillResolveOnlyTheirDeclaredAddressesCore()
        {
            var art = await CharacterUiArt.CreateAsync(assets, lifetime);
            using var card = await art.AcquireSpriteAsync("c1001", CharacterSpriteUse.Card, owner);
            using var icon = await art.AcquireSkillIconAsync("c1001", "c1001.s1", owner, "speedUp");
            Assert.That(requests, Is.EqualTo(new[] { Index, SpriteA, SpriteB }));
            Assert.That(card.Value, Is.SameAs(first));
            Assert.That(icon.Value, Is.SameAs(second));
            lifetime.Dispose();
            Assert.That(card.Value, Is.Null);
            Assert.That(icon.Value, Is.Null);
            Assert.That(releases, Is.EquivalentTo(requests));
        }

        [UnityTest]
        public IEnumerator PortraitPreservesSourcePagesAndLoadBoundary() =>
            Complete(SkeletonPreservesSourcePagesAndLoadBoundaryCore(CharacterSkeletonUse.Portrait, "portrait"));

        [UnityTest]
        public IEnumerator ModelPreservesSourcePagesAndLoadBoundary() =>
            Complete(SkeletonPreservesSourcePagesAndLoadBoundaryCore(CharacterSkeletonUse.Model, "model"));

        CharacterSkeletonArt SkeletonAsset(string address)
        {
            var data = Own(ScriptableObject.CreateInstance<CharacterSkeletonArt>());
            data.skeleton = Own(new TextAsset("skeleton"));
            data.atlas = Own(new TextAsset("atlas"));
            data.pageNames = new[] { "Hero (A).png", "part-2.png" };
            data.pages = new[] { Own(new Texture2D(2,2)), Own(new Texture2D(1,1)) };
            data.scale = 0.7f; data.premultipliedAlpha = true;
            values[address] = data;
            return data;
        }

        async Task SkeletonPreservesSourcePagesAndLoadBoundaryCore(CharacterSkeletonUse use, string suffix)
        {
            string address = "character/ui/skeleton/c1001/" + suffix;
            var data = SkeletonAsset(address);
            var art = await CharacterUiArt.CreateAsync(assets, lifetime);
            using var lease = await art.AcquireSkeletonAsync("c1001", use, owner);
            Assert.That(requests, Is.EqualTo(new[] { Index, address }));
            Assert.That(lease.Value.Json, Is.EqualTo(data.skeleton.text));
            Assert.That(lease.Value.Atlas, Is.EqualTo(data.atlas.text));
            Assert.That(lease.Value.Scale, Is.EqualTo(data.scale));
            Assert.That(lease.Value.PremultipliedAlpha, Is.True);
            for (int i = 0; i < data.pages.Length; i++)
                Assert.That(lease.Value.Textures[data.pageNames[i]], Is.SameAs(data.pages[i]));
        }

        [UnityTest]
        public IEnumerator PortraitPreviewPreservesAllPosesAndReleasesExactlyOnce() => Complete(PreparePortrait());

        async Task PreparePortrait()
        {
            const string address = "character/ui/skeleton/c1001/portrait";
            var asset = global::AstralOath.Editor.TestCharacterArt.Read<CharacterSkeletonArt>(address);
            values[address] = asset;
            var art = await CharacterUiArt.CreateAsync(assets, lifetime);
            using var lease = await art.AcquirePortraitPreviewAsync("c1001", owner);
            Assert.That(requests, Is.EqualTo(new[] { Index, address }));
            Assert.That(lease.Value.Json, Is.EqualTo(asset.skeleton.text));
            Assert.That(lease.Value.Textures[asset.pageNames[0]], Is.SameAs(asset.pages[0]));
            owner.Dispose();
            Assert.That(lease.Value, Is.Null);
            Assert.That(releases.Count(a => a == address), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator PreviewDecodesBytesOffThreadAndPreparesTexturesOnTheCaller() => Complete(DecodePreview());

        async Task DecodePreview()
        {
            const string address = "character/ui/skeleton/c1001/model";
            var model = SkeletonAsset(address);
            var art = await CharacterUiArt.CreateAsync(assets, lifetime);
            int caller = Thread.CurrentThread.ManagedThreadId, worker = 0, prepare = 0;
            using var lease = await art.AcquireModelPreviewAsync("c1001", owner, bytes =>
            {
                worker = Thread.CurrentThread.ManagedThreadId;
                return System.Text.Encoding.UTF8.GetString(bytes) + "-idle";
            }, (source, token) =>
            {
                prepare = Thread.CurrentThread.ManagedThreadId;
                return Task.FromResult(source);
            });
            Assert.That(worker, Is.Positive.And.Not.EqualTo(caller));
            Assert.That(prepare, Is.EqualTo(caller));
            Assert.That(lease.Value.Json, Is.EqualTo("skeleton-idle"));
            Assert.That(lease.Value.Atlas, Is.EqualTo(model.atlas.text));
            Assert.That(lease.Value.Textures[model.pageNames[0]], Is.SameAs(model.pages[0]));
            Assert.That(model.CreateSource().Json, Is.EqualTo("skeleton"));
            Assert.That(requests, Is.EqualTo(new[] { Index, address }));
            owner.Dispose();
            Assert.That(releases.Count(a => a == address), Is.EqualTo(1));
        }

        // 验证待机解析只在同页、同版资源上复用，且每次独立归还图集租约。无参数，返回 IEnumerator 驱动异步检查。
        [UnityTest]
        public IEnumerator CachedIdleRevalidatesTextureAndDocumentOnEveryLease()
        {
            const string address = "character/ui/skeleton/c1001/model";
            var model = SkeletonAsset(address);
            var loading = CharacterUiArt.CreateAsync(assets, lifetime);
            yield return Complete(loading);
            var art = loading.Result;
            using var page = new BindingScope(default);
            int prepares = 0;
            var cache = new CharacterUiArt.ModelPreviewCache(page, bytes => "idle",
                (source, token) => { prepares++; return Task.FromResult(source); });
            for (int i = 0; i < 5; i++)
            {
                if (i == 2) model.pages[1] = Own(new Texture2D(3, 3));
                if (i == 3) model.skeleton = Own(new TextAsset("new-skeleton"));
                if (i == 4) page.Dispose();
                var pending = art.AcquireModelPreviewAsync("c1001", owner, cache);
                yield return Complete(pending);
                using (var lease = pending.Result)
                {
                    Assert.That(lease.Value.Textures[model.pageNames[1]], Is.SameAs(model.pages[1]));
                    Assert.That(prepares, Is.EqualTo(Math.Max(1, i)));
                }
                Assert.That(requests.Count(a => a == address), Is.EqualTo(i + 1));
                Assert.That(releases.Count(a => a == address), Is.EqualTo(i + 1));
            }
        }

        [UnityTest]
        public IEnumerator CancelledPreviewCannotPrepareALateByteSnapshot() => Complete(CancelDecode());

        async Task CancelDecode()
        {
            const string address = "character/ui/skeleton/c1001/model";
            SkeletonAsset(address);
            var art = await CharacterUiArt.CreateAsync(assets, lifetime);
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            bool prepared = false;
            var pending = art.AcquireModelPreviewAsync("c1001", owner, bytes =>
            {
                started.TrySetResult(true);
                try
                {
                    if (!assets.gate.Task.Wait(TimeSpan.FromSeconds(3))) throw new TimeoutException();
                    return System.Text.Encoding.UTF8.GetString(bytes);
                }
                finally { finished.TrySetResult(true); }
            }, (source, token) => { prepared = true; return Task.FromResult(source); });
            try
            {
                await started.Task;
                owner.Dispose();
                await AssertCancelled(pending);
                Assert.That(releases.Count(a => a == address), Is.EqualTo(1));
            }
            finally { assets.gate.TrySetResult(true); }
            await finished.Task;
            await Task.Yield();
            Assert.False(prepared);
            Assert.That(releases.Count(a => a == address), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator PreviewCancelledDuringPreparationReleasesTheModelExactlyOnce() => Complete(CancelPreview());

        async Task CancelPreview()
        {
            const string address = "character/ui/skeleton/c1001/model";
            SkeletonAsset(address);
            var art = await CharacterUiArt.CreateAsync(assets, lifetime);
            CancellationToken preparing = default;
            var pending = art.AcquireModelPreviewAsync("c1001", owner, async (source, token) =>
            {
                preparing = token;
                await assets.gate.Task;
                token.ThrowIfCancellationRequested();
                return source;
            });
            Assert.That(preparing.CanBeCanceled, Is.True);
            Assert.That(releases, Does.Not.Contain(address));
            owner.Dispose();
            Assert.That(preparing.IsCancellationRequested, Is.True);
            await AssertCancelled(pending);
            assets.gate.SetResult(true);
            await Task.Yield();
            Assert.That(releases.Count(a => a == address), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator FailedGroupReleasesAlreadyLoadedHandles() => Complete(FailedGroupReleasesAlreadyLoadedHandlesCore());

        async Task FailedGroupReleasesAlreadyLoadedHandlesCore()
        {
            var art = await CharacterUiArt.CreateAsync(assets, lifetime);
            try
            {
                await art.AcquireThumbnailsAsync(new[] { "c1001", "c1062" }, owner);
                Assert.Fail("Missing second group must reject the entire list.");
            }
            catch (KeyNotFoundException) { }
            Assert.That(requests, Is.EqualTo(new[] { Index, Group, "character/ui/thumbs/g0033" }));
            Assert.That(releases.FindAll(x => x == Group), Has.Count.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator UnrequestedMemberOfLoadedGroupIsHidden() => Complete(UnrequestedMember());

        async Task UnrequestedMember()
        {
            var art = await CharacterUiArt.CreateAsync(assets, lifetime);
            using var thumbnails = await art.AcquireThumbnailsAsync(new[] { "c1001" }, owner);
            Assert.That(thumbnails.Get("c1001"), Is.SameAs(first));
            Assert.That(thumbnails.Get("c1002"), Is.Null);
        }

        [UnityTest]
        public IEnumerator ExternalCancellationReleasesEvenWithoutOwnerDispose() => Complete(ExternalCancellation());

        async Task ExternalCancellation()
        {
            using var token = new CancellationTokenSource();
            using var externalOwner = new BindingScope(token.Token);
            var art = await CharacterUiArt.CreateAsync(assets, lifetime);
            using var card = await art.AcquireSpriteAsync("c1001", CharacterSpriteUse.Card, externalOwner);
            token.Cancel();
            for (int frame = 0; frame < 8 && card.Value != null; frame++) await Task.Yield();
            Assert.That(card.Value, Is.Null);
            Assert.That(releases.FindAll(x => x == SpriteA), Has.Count.EqualTo(1));
        }
        [UnityTest]
        public IEnumerator ReboundRowRejectsLateSuccess() => Complete(Rebind());

        async Task Rebind()
        {
            var art = await CharacterUiArt.CreateAsync(assets, lifetime);
            assets.block = SpriteA;
            var old = art.AcquireSpriteAsync("c1001", CharacterSpriteUse.Card, owner);
            Assert.That(requests, Does.Contain(SpriteA));
            owner.Dispose();
            using var next = new BindingScope(default);
            using var current = await art.AcquireSpriteAsync("c1002", CharacterSpriteUse.Card, next);
            // The owner stops waiting even when the provider ignores cancellation.
            await AssertCancelled(old);
            assets.gate.SetResult(true);
            for (int frame = 0; frame < 8 && !releases.Contains(SpriteA); frame++) await Task.Yield();
            Assert.That(releases.FindAll(x => x == SpriteA), Has.Count.EqualTo(1));
            Assert.That(current.Value, Is.SameAs(second));
            Assert.That(releases, Does.Not.Contain(SpriteB));
        }

        static async Task AssertCancelled(Task task)
        {
            try { await task; Assert.Fail("Closed owner returned a lease."); }
            catch (OperationCanceledException) { }
        }

        static IEnumerator Complete(Task work)
        {
            float limit = Time.realtimeSinceStartup + 5;
            while (!work.IsCompleted && Time.realtimeSinceStartup < limit) yield return null;
            Assert.That(work.IsCompleted, Is.True, "Owner cancellation did not complete promptly.");
            work.GetAwaiter().GetResult();
        }
    }
}
