using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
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

        // string heroId 指定英雄，BindingScope owner 持有资源，decode 和 prepare 分别解码、预处理。
        // bool idleOnly 只在待机预览时显式启用，返回 Task<CharacterArtLease<SkeletonPlayerSource>> 模型租约。
        public Task<CharacterArtLease<SkeletonPlayerSource>> AcquireModelPreviewAsync(string heroId, BindingScope owner,
            Func<byte[], string> decode, Func<SkeletonPlayerSource, CancellationToken, Task<SkeletonPlayerSource>> prepare,
            bool idleOnly = false)
            => AcquirePreviewAsync(index.Get(heroId).modelAddress, owner, decode, prepare, idleOnly: idleOnly);

        // 页面独享的待机解析结果。弱键不延长导入资源的生命周期，每次展示仍须重新取得有效租约。
        public sealed class ModelPreviewCache
        {
            const int MaxModels = 12, MaxCharacters = 24 * 1024 * 1024;
            sealed class Entry
            {
                internal TextAsset Skeleton, Atlas;
                internal SkeletonPlayerSource Source;
            }

            readonly ConditionalWeakTable<CharacterSkeletonArt, Entry> entries = new();
            readonly List<(WeakReference<CharacterSkeletonArt> Key, int Length)> order = new(MaxModels);
            readonly CancellationToken lifetime;
            internal readonly Dictionary<CharacterSkeletonArt, TaskCompletionSource<bool>> Pending = new();
            int characters;
            internal readonly Func<byte[], string> Decode;
            internal readonly Func<SkeletonPlayerSource, CancellationToken, Task<SkeletonPlayerSource>> Prepare;

            // 创建同一套解码规则的页面缓存。BindingScope page 是配队页所有者，Func<byte[], string> decode 提取待机片段，
            // Func<SkeletonPlayerSource, CancellationToken, Task<SkeletonPlayerSource>> prepare 负责可取消的解析。构造无返回值。
            public ModelPreviewCache(BindingScope page, Func<byte[], string> decode,
                Func<SkeletonPlayerSource, CancellationToken, Task<SkeletonPlayerSource>> prepare)
            {
                Decode = decode ?? throw new ArgumentNullException(nameof(decode));
                Prepare = prepare ?? throw new ArgumentNullException(nameof(prepare));
                lifetime = page.Token;
                page.Add(() =>
                {
                    foreach (var item in order)
                        if (item.Key.TryGetTarget(out var model)) entries.Remove(model);
                    order.Clear();
                    characters = 0;
                });
            }

            // 用当前租约的 CharacterSkeletonArt model 检查文档、图集、材质及每张贴图，返回仍可用的 SkeletonPlayerSource 或 null。
            internal SkeletonPlayerSource Find(CharacterSkeletonArt model)
            {
                if (lifetime.IsCancellationRequested || !entries.TryGetValue(model, out var entry)) return null;
                var saved = entry.Source;
                if (!entry.Skeleton || entry.Skeleton != model.skeleton || !entry.Atlas || entry.Atlas != model.atlas ||
                    saved.TemplateMaterial != model.materialTemplate || saved.Scale != model.scale ||
                    saved.PremultipliedAlpha != model.premultipliedAlpha || model.pages?.Length != saved.Textures.Count ||
                    model.pageNames?.Length != model.pages.Length) return null;
                for (int i = 0; i < model.pages.Length; i++)
                    if (!model.pages[i] || !saved.Textures.TryGetValue(model.pageNames[i], out var page) || page != model.pages[i])
                        return null;
                return saved;
            }

            // 记录 CharacterSkeletonArt model 对应的 SkeletonPlayerSource source。返回 void，只缓存裁剪后的待机源，正文合计至多 48 MiB。
            internal void Remember(CharacterSkeletonArt model, SkeletonPlayerSource source)
            {
                int length = source.Json.Length;
                if (lifetime.IsCancellationRequested || length > MaxCharacters / 4 ||
                    Encoding.UTF8.GetByteCount(source.Json) >= model.skeleton.GetData<byte>().Length) return;
                for (int i = order.Count - 1; i >= 0; i--)
                {
                    if (order[i].Key.TryGetTarget(out var prior) && prior && prior != model) continue;
                    if (!ReferenceEquals(prior, null)) entries.Remove(prior);
                    characters -= order[i].Length;
                    order.RemoveAt(i);
                }
                while (order.Count >= MaxModels || characters + length > MaxCharacters)
                {
                    if (order[0].Key.TryGetTarget(out var oldest)) entries.Remove(oldest);
                    characters -= order[0].Length;
                    order.RemoveAt(0);
                }
                entries.Add(model, new Entry { Skeleton = model.skeleton, Atlas = model.atlas, Source = source });
                order.Add((new WeakReference<CharacterSkeletonArt>(model), length));
                characters += length;
            }
        }

        // 获取待机模型。string heroId 是模板标识，BindingScope owner 负责单次租约，ModelPreviewCache cache 由同页席位共用。
        // 返回 Task<CharacterArtLease<SkeletonPlayerSource>>，缓存中不保存播放器、相机或渲染纹理。
        public Task<CharacterArtLease<SkeletonPlayerSource>> AcquireModelPreviewAsync(string heroId, BindingScope owner,
            ModelPreviewCache cache) => AcquirePreviewAsync(index.Get(heroId).modelAddress, owner, cache.Decode, cache.Prepare, cache, idleOnly: true);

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

        // 按 string address 获取资源，BindingScope owner 管理租约，Func<byte[], string> decode 与
        // Func<SkeletonPlayerSource, CancellationToken, Task<SkeletonPlayerSource>> prepare 分别解码和解析，
        // ModelPreviewCache cache 仅供同页待机复用，bool idleOnly 开启分段读取。返回 Task<CharacterArtLease<SkeletonPlayerSource>>，取消时自动释放。
        Task<CharacterArtLease<SkeletonPlayerSource>> AcquirePreviewAsync(string address, BindingScope owner,
            Func<byte[], string> decode, Func<SkeletonPlayerSource, CancellationToken, Task<SkeletonPlayerSource>> prepare,
            ModelPreviewCache cache = null, bool idleOnly = false)
        {
            if (prepare == null) throw new ArgumentNullException(nameof(prepare));
            return Acquire(owner, lifetime, async scope =>
            {
                var model = await Read<CharacterSkeletonArt>(assets, address, scope);
                var cached = cache?.Find(model);
                if (cached != null) return cached;
                // 两侧相同英雄、预热转前台只解析一次。每个调用仍独立持有资源句柄。
                while (cache != null && cache.Pending.TryGetValue(model, out var pending))
                {
                    var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using var stop = scope.Token.Register(() => cancelled.TrySetResult(false));
                    await Task.WhenAny(pending.Task, cancelled.Task);
                    scope.Token.ThrowIfCancellationRequested();
                    cached = cache.Find(model);
                    if (cached != null) return cached;
                }
                var workers = PreviewWorkers.Value;
                var ready = cache == null ? null : new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                cache?.Pending.Add(model, ready);
                bool entered = false;
                try
                {
                    await workers.WaitAsync(scope.Token);
                    entered = true;
                    var source = decode == null ? model.CreateSource() : await model.CreatePreviewAsync(decode, scope.Token, idleOnly);
                    scope.Token.ThrowIfCancellationRequested();
                    var prepared = await prepare(source, scope.Token)
                        ?? throw new InvalidDataException("Empty character preview: " + address);
                    scope.Token.ThrowIfCancellationRequested();
                    cache?.Remember(model, prepared);
                    return prepared;
                }
                finally
                {
                    if (entered) workers.Release();
                    cache?.Pending.Remove(model);
                    ready?.TrySetResult(true);
                }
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
