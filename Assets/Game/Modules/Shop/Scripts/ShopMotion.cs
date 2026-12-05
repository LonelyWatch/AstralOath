using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Shop
{
    public sealed partial class ShopWindowBinder
    {
        IAssetService motionAssets;
        SkeletonSurface cashMotion;

        public void ConfigureMotion(IAssetService assets) => motionAssets = assets ?? throw new ArgumentNullException(nameof(assets));

        async Task OpenMotionAsync(BindingScope owner)
        {
            if (motionAssets == null) return;
            var resources = new BindingScope(owner.Token);
            owner.Add(resources.Dispose);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(owner.Token);
            var load = motionAssets.LoadAsync<ShopMotionArt>(ShopMotionArt.Address, resources);
            var timeout = Task.Delay(TimeSpan.FromSeconds(15), deadline.Token);
            if (await Task.WhenAny(load, timeout) != load)
            {
                resources.Dispose();
                _ = load.ContinueWith(task => { _ = task.Exception; }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                owner.Token.ThrowIfCancellationRequested();
                throw new IOException("shop_motion_timeout");
            }
            deadline.Cancel();
            var art = await load;
            owner.Token.ThrowIfCancellationRequested();
            if (!art || !art.skeleton || !art.atlas || !art.page || !art.composite || string.IsNullOrEmpty(art.pageName))
                throw new InvalidDataException("invalid_shop_motion_source");
            var source = new SkeletonPlayerSource(art.skeleton.text, art.atlas.text,
                new Dictionary<string, Texture2D> { [art.pageName] = art.page }, premultipliedAlpha: true);
            var surface = new SkeletonSurface(new SkeletonPlayerFactory(), source, view.Get<RawImage>("commerceMotion"), art.composite, art.bounds, owner);
            cashMotion = surface;
            surface.Play(art.animationName, true);
            int frame = -1;
            void Tick()
            {
                if (owner.Token.IsCancellationRequested) { Canvas.willRenderCanvases -= Tick; surface.Dispose(); return; }
                if (frame == Time.frameCount) return;
                frame = Time.frameCount;
                try { surface.Tick(Time.unscaledDeltaTime); }
                catch
                {
                    Canvas.willRenderCanvases -= Tick; surface.Dispose(); cashMotion = null;
                    if (view.Root) view.Get<GameObject>("commerceMotionRoot").SetActive(false);
                    throw;
                }
            }
            Canvas.willRenderCanvases += Tick;
            owner.Add(() => { Canvas.willRenderCanvases -= Tick; surface.Dispose(); if (cashMotion == surface) cashMotion = null; });
        }

        void PaintMotion()
        {
            if (motionAssets == null) return;
            view.Get<GameObject>("commerceMotionRoot").SetActive(cashMotion != null && commerceCategory == "skystones");
        }
    }
}
