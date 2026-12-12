using System;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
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
        readonly CharacterArtBinding<SkeletonPlayerSource> skeleton;
        readonly CharacterArtBinding<Sprite> sprite;
        string element;
        internal bool HasSkeleton { get; private set; }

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
            skeleton = new CharacterArtBinding<SkeletonPlayerSource>(owner, source =>
            {
                if (source == null)
                {
                    renderer.Clear();
                    HasSkeleton = false;
                }
                else HasSkeleton = renderer.Show(source, element);
                if (fallback) fallback.enabled = use != CharacterSkeletonUse.Model && !HasSkeleton && fallback.sprite;
            }, Debug.LogException);
        }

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
                var lease = await art.AcquireSkeletonAsync(id, use, request);
                lease.BeforeRelease(() => { if (skeleton.IsCurrent(request)) skeleton.Clear(); });
                return lease.Value;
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

        public void Dispose()
        {
            skeleton.Dispose();
            sprite?.Dispose();
        }
    }
}
