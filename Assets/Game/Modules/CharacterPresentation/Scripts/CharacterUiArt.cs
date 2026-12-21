using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Client.CharacterPresentation
{
    public sealed class CharacterUiArt
    {
        readonly IAssetService assets;
        readonly BindingScope lifetime;
        readonly CharacterArtIndex index;

        CharacterUiArt(IAssetService assets, BindingScope lifetime, CharacterArtIndex index)
        {
            this.assets = assets;
            this.lifetime = lifetime;
            this.index = index;
        }

        public static async Task<CharacterUiArt> CreateAsync(IAssetService assets, BindingScope lifetime)
        {
            if (assets == null) throw new ArgumentNullException(nameof(assets));
            if (lifetime == null) throw new ArgumentNullException(nameof(lifetime));
            using var text = await Acquire(lifetime, lifetime, scope => Read<TextAsset>(assets, CharacterArtIndex.Address, scope));
            return new CharacterUiArt(assets, lifetime, CharacterArtIndex.Parse(text.Value.text));
        }

        public async Task<CharacterThumbLease> AcquireThumbnailsAsync(IEnumerable<string> heroIds, BindingScope owner)
        {
            if (heroIds == null) throw new ArgumentNullException(nameof(heroIds));
            return new CharacterThumbLease(await Acquire(owner, lifetime, async scope =>
            {
                var result = new Dictionary<string, Sprite>(StringComparer.Ordinal);
                var groups = heroIds.Distinct(StringComparer.Ordinal).Select(index.Get).GroupBy(hero => hero.thumbnailGroupAddress);
                foreach (var group in groups)
                {
                    var asset = await Read<CharacterThumbGroup>(assets, group.Key, scope);
                    foreach (var hero in group) result.Add(hero.id, asset.Find(hero.id));
                }
                return result;
            }));
        }

        public Task<CharacterArtLease<Sprite>> AcquireSpriteAsync(string heroId, CharacterSpriteUse use, BindingScope owner)
        {
            var hero = index.Get(heroId);
            string address = use switch
            {
                CharacterSpriteUse.Detail => hero.detailAddress,
                CharacterSpriteUse.Wide => hero.wideAddress,
                CharacterSpriteUse.Card => hero.cardAddress,
                _ => throw new ArgumentOutOfRangeException(nameof(use))
            };
            return Acquire(owner, lifetime, scope => Read<Sprite>(assets, address, scope));
        }

        public Task<CharacterArtLease<Sprite>> AcquireSkillIconAsync(string heroId, string skillId, BindingScope owner, string variant = "normal")
        {
            string address = index.Get(heroId).SkillAddress(skillId, variant);
            return Acquire(owner, lifetime, scope => Read<Sprite>(assets, address, scope));
        }

        public Task<CharacterArtLease<SkeletonPlayerSource>> AcquireSkeletonAsync(string heroId, CharacterSkeletonUse use, BindingScope owner)
        {
            var hero = index.Get(heroId);
            string address = use switch
            {
                CharacterSkeletonUse.Portrait => hero.portraitAddress,
                CharacterSkeletonUse.Model => hero.modelAddress,
                _ => throw new ArgumentOutOfRangeException(nameof(use))
            };
            return Acquire(owner, lifetime, async scope => (await Read<CharacterSkeletonArt>(assets, address, scope)).CreateSource());
        }

        // Keep the original entry point for callers that need the complete source.
        public Task<CharacterArtLease<SkeletonPlayerSource>> AcquireModelPreviewAsync(string heroId, BindingScope owner,
            Func<SkeletonPlayerSource, CancellationToken, Task<SkeletonPlayerSource>> prepare)
            => AcquireModelPreviewAsync(heroId, owner, null, prepare);

        // Bound the large byte snapshots as well as the parses. Only the throttle is shared.
        // Resolve hardware capabilities on the first main-thread acquisition.
        static readonly Lazy<SemaphoreSlim> PreviewWorkers = new Lazy<SemaphoreSlim>(() =>
        {
            int capacity = SystemInfo.processorCount >= 8 && SystemInfo.systemMemorySize >= 8192 ? 4 : 2;
            return new SemaphoreSlim(capacity, capacity);
        });

        // Decode works on a private byte copy off thread. Prepare starts on the UI thread
        // with the borrowed atlas pages held by this request's lease.
        public Task<CharacterArtLease<SkeletonPlayerSource>> AcquireModelPreviewAsync(string heroId, BindingScope owner,
            Func<byte[], string> decode, Func<SkeletonPlayerSource, CancellationToken, Task<SkeletonPlayerSource>> prepare)
            => AcquirePreviewAsync(index.Get(heroId).modelAddress, owner, decode, prepare);

        // A portrait can change poses. Keep the entire export, sharing the preview
        // worker budget with battle models rather than parsing in the UI click.
        public Task<CharacterArtLease<SkeletonPlayerSource>> AcquirePortraitPreviewAsync(string heroId, BindingScope owner)
            => AcquirePreviewAsync(index.Get(heroId).portraitAddress, owner, DecodePortrait, PreparePortrait);

        static string DecodePortrait(byte[] bytes)
        {
            if (bytes.Length > 0 && bytes[0] == '{') return Encoding.UTF8.GetString(bytes);
            using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true);
            return reader.ReadToEnd();
        }

        static async Task<SkeletonPlayerSource> PreparePortrait(SkeletonPlayerSource source, CancellationToken token)
        {
            await new SkeletonPlayerFactory().PrepareAsync(source, token);
            return source;
        }

        Task<CharacterArtLease<SkeletonPlayerSource>> AcquirePreviewAsync(string address, BindingScope owner,
            Func<byte[], string> decode, Func<SkeletonPlayerSource, CancellationToken, Task<SkeletonPlayerSource>> prepare)
        {
            if (prepare == null) throw new ArgumentNullException(nameof(prepare));
            return Acquire(owner, lifetime, async scope =>
            {
                var model = await Read<CharacterSkeletonArt>(assets, address, scope);
                var workers = PreviewWorkers.Value;
                await workers.WaitAsync(scope.Token);
                try
                {
                    var source = decode == null ? model.CreateSource() : await model.CreatePreviewAsync(decode, scope.Token);
                    scope.Token.ThrowIfCancellationRequested();
                    return await prepare(source, scope.Token)
                        ?? throw new InvalidDataException("Empty character preview: " + address);
                }
                finally { workers.Release(); }
            });
        }

        static async Task<T> Read<T>(IAssetService assets, string address, BindingScope scope) where T : Object
        {
            scope.Token.ThrowIfCancellationRequested();
            var value = await assets.LoadAsync<T>(address, scope);
            scope.Token.ThrowIfCancellationRequested();
            if (!value) throw new InvalidDataException("Empty character art asset: " + address);
            return value;
        }

        static async Task<CharacterArtLease<T>> Acquire<T>(BindingScope owner, BindingScope lifetime,
            Func<BindingScope, Task<T>> load) where T : class
        {
            var lease = new CharacterArtLease<T>(owner, lifetime);
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lease.Scope.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(20));
                var pending = load(lease.Scope);
                if (!pending.IsCompleted)
                {
                    var stop = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using var registration = deadline.Token.Register(() => stop.TrySetResult(true));
                    if (await Task.WhenAny(pending, stop.Task) != pending)
                    {
                        // A non-cooperative provider can still return or fault after this request.
                        // Its child scope immediately releases any handle registered after disposal.
                        _ = pending.ContinueWith(t => { _ = t.Exception; }, CancellationToken.None,
                            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                        deadline.Token.ThrowIfCancellationRequested();
                    }
                }
                T value = await pending;
                deadline.Token.ThrowIfCancellationRequested();
                lease.Value = value;
                return lease;
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }
    }
}
