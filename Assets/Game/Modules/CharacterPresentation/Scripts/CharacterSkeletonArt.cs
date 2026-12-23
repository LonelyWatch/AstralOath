using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Skeletons;
using UnityEngine;

namespace AstralOath.Client.CharacterPresentation
{
    public sealed class CharacterSkeletonArt : ScriptableObject
    {
        public TextAsset skeleton, atlas;
        public string[] pageNames;
        public Texture2D[] pages;
        public bool premultipliedAlpha;
        public float scale = 0.01f;
        public Material materialTemplate;

        public SkeletonPlayerSource CreateSource() => CreateSource(null);

        // 获取预览数据。Func<byte[], string> decode 在后台解码独立字节副本，CancellationToken token 约束资源生命周期。
        // 返回 Task<SkeletonPlayerSource>，图集与材质仍由调用方的资源租约持有。
        internal async Task<SkeletonPlayerSource> CreatePreviewAsync(Func<byte[], string> decode, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!skeleton) throw new InvalidDataException("Incomplete character skeleton: " + name);
            var bytes = await TextAssetSnapshot.CopyAsync(skeleton, token);
            string json = await Task.Run(() => decode(bytes), token);
            token.ThrowIfCancellationRequested();
            return CreateSource(json ?? throw new InvalidDataException("Empty preview document: " + name));
        }

        SkeletonPlayerSource CreateSource(string json)
        {
            if (!skeleton || !atlas || pageNames == null || pages == null || pages.Length == 0 || pages.Length != pageNames.Length)
                throw new InvalidDataException("Incomplete character skeleton: " + name);
            var textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
            for (int i = 0; i < pages.Length; i++)
            {
                if (!pages[i] || string.IsNullOrWhiteSpace(pageNames[i]) || textures.ContainsKey(pageNames[i]))
                    throw new InvalidDataException("Invalid atlas page in " + name + ": " + pageNames[i]);
                textures.Add(pageNames[i], pages[i]);
            }
            return new SkeletonPlayerSource(json ?? skeleton.text, atlas.text, textures, premultipliedAlpha, scale, materialTemplate);
        }

        // 在 byte[] snapshot 独立副本上保留 2.1.27 导出的待机片段，返回 int 有效字节数。无法识别时原样返回完整长度。
        public static int CompactIdlePreview(byte[] snapshot)
        {
            ReadOnlySpan<byte> json = snapshot;
            if (!json.StartsWith(Header) || json.Slice(0, Math.Min(json.Length, 256)).IndexOf(Version) < 0 ||
                !json.EndsWith(Ending)) return json.Length;

            // 事件字符串的换行与制表不会改变键名或结构。引号、反斜杠、Unicode 等转义仍走完整解析。
            var remaining = json;
            int escape;
            while ((escape = remaining.IndexOf((byte)'\\')) >= 0)
            {
                if (escape + 1 >= remaining.Length) return json.Length;
                byte code = remaining[escape + 1];
                if (code != 'n' && code != 'r' && code != 't') return json.Length;
                remaining = remaining.Slice(escape + 2);
            }

            int map = json.IndexOf(Clips);
            if (map < 0) return json.Length;
            int first = map + Clips.Length;
            int start = Find(json, first, Idle);
            if (start < 0) start = Find(json, first, BattleIdle);
            if (start < 0 || (start != first && !At(json, start - 3, Separator))) return json.Length;
            int body = start + (At(json, start, Idle) ? Idle.Length : BattleIdle.Length) - 1;
            if (!At(json, body, Slots)) return json.Length;
            int draw = Find(json, body, Draw);
            if (draw < 0 || json.Slice(body + 1, draw - body - 1).IndexOf(Slots) >= 0) return json.Length;

            int end = ClipEnd(json, draw);
            if (end < 0) return json.Length;
            if (end != json.Length - 2)
            {
                if (!At(json, end, Next)) return json.Length;
                int quote = json.Slice(end + 2).IndexOf((byte)'"');
                if (quote < 0) return json.Length;
                int next = end + 2 + quote + 1;
                if (!At(json, next, Slots)) return json.Length;
                int lastDraw = json.LastIndexOf(Draw);
                if (lastDraw <= next || ClipEnd(json, lastDraw) != json.Length - 2) return json.Length;
            }
            if (start == first && end == json.Length - 2) return json.Length;
            if (start != first) Buffer.BlockCopy(snapshot, start, snapshot, first, end - start);
            int tail = first + end - start;
            snapshot[tail] = snapshot[tail + 1] = (byte)'}';
            return tail + 2;
        }

        static readonly byte[] Header = Encoding.ASCII.GetBytes("{\"skeleton\":{\"hash\":");
        static readonly byte[] Version = Encoding.ASCII.GetBytes("\"spine\":\"2.1.27\"");
        static readonly byte[] Ending = Encoding.ASCII.GetBytes("]}}}");
        static readonly byte[] Clips = Encoding.ASCII.GetBytes(",\"animations\":{");
        static readonly byte[] Idle = Encoding.ASCII.GetBytes("\"idle\":");
        static readonly byte[] BattleIdle = Encoding.ASCII.GetBytes("\"b_idle\":");
        static readonly byte[] Separator = Encoding.ASCII.GetBytes("]},");
        static readonly byte[] Slots = Encoding.ASCII.GetBytes(":{\"slots\":{");
        static readonly byte[] Draw = Encoding.ASCII.GetBytes(",\"drawOrder\":[");
        static readonly byte[] Events = Encoding.ASCII.GetBytes(",\"events\":[");
        static readonly byte[] Next = Encoding.ASCII.GetBytes(",\"");
        static readonly byte[] DrawEnd = Encoding.ASCII.GetBytes("]}]");

        static int Find(ReadOnlySpan<byte> json, int from, ReadOnlySpan<byte> pattern)
        {
            int index = json.Slice(from).IndexOf(pattern);
            return index < 0 ? -1 : from + index;
        }

        static bool At(ReadOnlySpan<byte> json, int offset, ReadOnlySpan<byte> pattern) =>
            offset >= 0 && offset <= json.Length - pattern.Length && json.Slice(offset).StartsWith(pattern);

        // Draw order has one offsets array. Optional events are flat records.
        static int ClipEnd(ReadOnlySpan<byte> json, int draw)
        {
            int tail = Find(json, draw + Draw.Length, DrawEnd);
            if (tail < 0) return -1;
            tail += DrawEnd.Length;
            if (At(json, tail, Events))
            {
                int events = json.Slice(tail + Events.Length).IndexOf((byte)']');
                if (events < 0) return -1;
                tail += Events.Length + events + 1;
            }
            return tail < json.Length && json[tail] == '}' ? tail + 1 : -1;
        }
    }
}
