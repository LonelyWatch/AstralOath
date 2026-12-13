using System;
using System.Threading;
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
                var lease = use == CharacterSkeletonUse.Model
                    ? await art.AcquireModelPreviewAsync(id, request, PrepareModel)
                    : await art.AcquireSkeletonAsync(id, use, request);
                lease.BeforeRelease(() => { if (skeleton.IsCurrent(request)) skeleton.Clear(); });
                request.Token.ThrowIfCancellationRequested();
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

        // Only a throttle is shared. The preview and textures stay with their
        // actor's binding, including while parked or moving between slots.
        // Resolve hardware capabilities on the first main-thread acquisition, not
        // in a Unity loading-thread type initializer. At most one team can parse at once.
        static readonly Lazy<SemaphoreSlim> PreviewWorkers = new Lazy<SemaphoreSlim>(() =>
        {
            int capacity = SystemInfo.processorCount >= 8 && SystemInfo.systemMemorySize >= 8192 ? 4 : 2;
            return new SemaphoreSlim(capacity, capacity);
        });

        static async Task<SkeletonPlayerSource> PrepareModel(SkeletonPlayerSource source, CancellationToken token)
        {
            // Only a skeleton document can be prepared. Preserve the renderer's
            // existing handling of an empty or non-JSON reference.
            if (source == null || source.Json.IndexOf('{') < 0) return source;
            // CharacterUiArt's 20-second acquisition deadline now includes preparation.
            var workers = PreviewWorkers.Value;
            await workers.WaitAsync(token);
            try
            {
                string json = await Task.Run(() => IdleJson(source.Json), token);
                token.ThrowIfCancellationRequested();
                var preview = ReferenceEquals(json, source.Json) ? source :
                    new SkeletonPlayerSource(json, source.Atlas, source.Textures,
                        source.PremultipliedAlpha, source.Scale, source.TemplateMaterial);
                // Snapshot texture dimensions here on Unity's thread. The factory
                // parses managed data off thread and Create reuses that parse.
                await new SkeletonPlayerFactory().PrepareAsync(preview, token);
                token.ThrowIfCancellationRequested();
                return preview;
            }
            finally { workers.Release(); }
        }

        // Convert.py's compact 2.1.27 export ends with an animations map.
        // Skip entire timelines with native ordinal searches: an interpreted
        // character loop over several 30 MB files would stall the ready screen.
        const string Clips = ",\"animations\":{";
        const string Slots = ":{\"slots\":{";
        const string Draw = ",\"drawOrder\":[";
        const string Events = ",\"events\":[";
        const StringComparison Ordinal = StringComparison.Ordinal;

        static string IdleJson(string json)
        {
            if (!json.StartsWith("{\"skeleton\":{\"hash\":", Ordinal) ||
                json.IndexOf("\"spine\":\"2.1.27\"", 0, Math.Min(json.Length, 256), Ordinal) < 0 ||
                !json.EndsWith("]}}}", Ordinal) || json.IndexOf('\\') >= 0) return json;

            int map = json.IndexOf(Clips, Ordinal);
            if (map < 0) return json;
            int first = map + Clips.Length;
            // ArenaDraftPortrait prefers idle, then b_idle. Unknown shapes
            // (including extra root properties) keep the full source.
            int start = json.IndexOf("\"idle\":", first, Ordinal);
            if (start < 0) start = json.IndexOf("\"b_idle\":", first, Ordinal);
            if (start < 0 || (start != first && !At(json, start - 3, "]},"))) return json;
            int body = json.IndexOf('"', start + 1) + 1;
            if (!At(json, body, Slots)) return json;
            int draw = json.IndexOf(Draw, body, Ordinal);
            if (draw < 0 || json.IndexOf(Slots, body + 1, draw - body - 1, Ordinal) >= 0) return json;

            int end = ClipEnd(json, draw);
            if (end < 0) return json;
            if (end != json.Length - 2)
            {
                if (!At(json, end, ",\"")) return json;
                int next = json.IndexOf('"', end + 2) + 1;
                if (next == 0 || !At(json, next, Slots)) return json;
                int lastDraw = json.LastIndexOf(Draw, Ordinal);
                if (lastDraw <= next || ClipEnd(json, lastDraw) != json.Length - 2) return json;
            }
            if (start == first && end == json.Length - 2) return json;
            return json.Substring(0, first) + json.Substring(start, end - start) + "}}";
        }

        // Exported draw order frames contain a single offsets array. Events,
        // if present, are flat records. Require the exact end of this clip.
        static int ClipEnd(string json, int draw)
        {
            int tail = json.IndexOf("]}]", draw + Draw.Length, Ordinal);
            if (tail < 0) return -1;
            tail += 3;
            if (At(json, tail, Events))
            {
                int events = json.IndexOf(']', tail + Events.Length);
                if (events < 0) return -1;
                tail = events + 1;
            }
            return tail < json.Length && json[tail] == '}' ? tail + 1 : -1;
        }

        static bool At(string text, int offset, string pattern) =>
            offset >= 0 && offset <= text.Length - pattern.Length &&
            string.CompareOrdinal(text, offset, pattern, 0, pattern.Length) == 0;

        public void Dispose()
        {
            skeleton.Dispose();
            sprite?.Dispose();
        }
    }
}
