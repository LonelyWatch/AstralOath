using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    // Portraits may use detail art while loading; formation actors wait for their real model.
    internal sealed class ArenaHeroSurface : IDisposable
    {
        readonly CharacterUiArt art;
        readonly CharacterSkeletonUse use;
        sealed class Preview
        {
            internal SkeletonPlayerSource Body;
            internal BattleHeroAssets Effects;
        }
        readonly CharacterArtBinding<Preview> skeleton;
        internal IAssetService FormationAssets { get; set; }
        readonly CharacterArtBinding<Sprite> sprite;
        string element;
        internal bool HasSkeleton { get; private set; }
        internal FormationPresenter.PreviewCache ModelCache { get; set; }

        internal ArenaHeroSurface(CharacterUiArt art, BindingScope owner, ArenaDraftPortrait renderer,
            Image fallback, CharacterSkeletonUse use)
        {
            this.art = art;
            this.use = use;
            if (use == CharacterSkeletonUse.Model)
            {
                if (fallback) { fallback.sprite = null; fallback.enabled = false; }
            }
            else sprite = new CharacterArtBinding<Sprite>(owner, value =>
            {
                if (!fallback) return;
                fallback.sprite = value;
                fallback.enabled = value && !HasSkeleton;
            }, Debug.LogException);
            skeleton = new CharacterArtBinding<Preview>(owner, source =>
            {
                if (source?.Body == null)
                {
                    renderer.Clear();
                    HasSkeleton = false;
                }
                else HasSkeleton = use == CharacterSkeletonUse.Model
                    ? renderer.ShowModel(source.Body, element, source.Effects)
                    : renderer.Show(source.Body, element);
                if (fallback) fallback.enabled = use != CharacterSkeletonUse.Model && !HasSkeleton && fallback.sprite;
            }, Debug.LogException);
        }

        // 应用 string id 对应的模板与 string skin 指定的皮肤。返回 Task，在展示就绪或本次绑定失效后结束。
        internal Task ShowAsync(string id, string skin)
        {
            if (string.IsNullOrEmpty(id))
            {
                skeleton.Clear();
                sprite?.Clear();
                return Task.CompletedTask;
            }
            element = use == CharacterSkeletonUse.Model ? skin : null;
            var model = skeleton.BindAsync(id, async request =>
            {
                var lease = use == CharacterSkeletonUse.Model
                    ? ModelCache != null
                        ? await ModelCache.AcquireAsync(art, id, request)
                        : await art.AcquireModelPreviewAsync(id, request, DecodeModel, PrepareModel, idleOnly: true)
                    : await art.AcquireSkeletonAsync(id, use, request);
                lease.BeforeRelease(() => { if (skeleton.IsCurrent(request)) skeleton.Clear(); });
                request.Token.ThrowIfCancellationRequested();
                var result = new Preview { Body = lease.Value };
                var assets = ModelCache?.Effects ?? FormationAssets;
                string address = use == CharacterSkeletonUse.Model ? FormationFx.Address(id) : null;
                if (assets != null && address != null)
                {
                    // YooAsset 对该席位的读取设有超时，换人或关页会取消并回收句柄。缺挂件时保留身体。
                    try { result.Effects = await assets.LoadAsync<BattleHeroAssets>(address, request); }
                    catch (Exception error) when (!request.Token.IsCancellationRequested)
                    {
                        Debug.LogWarning($"Formation attachment {id}: {error.Message}");
                    }
                    request.Token.ThrowIfCancellationRequested();
                }
                return result;
            });
            if (use == CharacterSkeletonUse.Model) return model;
            var image = sprite.BindAsync(id, async request =>
            {
                void Unbind() { if (sprite.IsCurrent(request)) sprite.Clear(); }
                var detail = await art.AcquireSpriteAsync(id, CharacterSpriteUse.Detail, request);
                detail.BeforeRelease(Unbind);
                return detail.Value;
            });
            return Task.WhenAll(model, image);
        }

        // 从 byte[] bytes 独立副本中提取待机片段，返回 string 格式的骨骼 JSON，未知格式保留全文。
        internal static string DecodeModel(byte[] bytes)
        {
            // Normal exports are UTF-8 without a BOM. Keep other encodings on the
            // text path so a BOM is detected and Unicode offsets stay valid.
            if (bytes.Length > 0 && bytes[0] == '{')
                return Encoding.UTF8.GetString(bytes, 0, CharacterSkeletonArt.CompactIdlePreview(bytes));
            using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, true);
            return IdleJson(reader.ReadToEnd());
        }

        static string IdleJson(string json)
        {
            if (!json.StartsWith("{\"skeleton\":{\"hash\":", StringComparison.Ordinal)) return json;
            var bytes = Encoding.UTF8.GetBytes(json);
            int length = CharacterSkeletonArt.CompactIdlePreview(bytes);
            return length == bytes.Length ? json : Encoding.UTF8.GetString(bytes, 0, length);
        }

        // 解析 SkeletonPlayerSource source 中的待机动作，CancellationToken token 控制取消，返回 Task<SkeletonPlayerSource> 供播放器使用。
        internal static async Task<SkeletonPlayerSource> PrepareModel(SkeletonPlayerSource source, CancellationToken token)
        {
            if (source == null || source.Json.IndexOf('{') < 0) return source;
            // Snapshot texture dimensions here on Unity's thread. The factory
            // parses managed data off thread and Create reuses that parse.
            await new SkeletonPlayerFactory().PrepareAsync(source, token);
            token.ThrowIfCancellationRequested();
            return source;
        }

        public void Dispose()
        {
            skeleton.Dispose();
            sprite?.Dispose();
        }
    }
}
