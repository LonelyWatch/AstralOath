using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // Main-thread, scene-owned cache. No package/global state is consulted.
    public sealed class BattleRosterAssets : IDisposable
    {
        private sealed class Entry
        {
            internal BindingScope Scope;
            internal BattleHeroAssets Pack;
        }
        private readonly IAssetService assets;
        private readonly BindingScope lifetime;
        private readonly Dictionary<string, string> addresses;
        private readonly Dictionary<string, Entry> loaded = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly SemaphoreSlim serial = new SemaphoreSlim(1);
        private readonly string sharedAddress;
        private bool disposed;
        internal CancellationToken Token => lifetime.Token;
        public BattleSkillPresentationAsset[] SkillAssets { get; private set; } = Array.Empty<BattleSkillPresentationAsset>();
        public TextAsset[] Graphs { get; private set; } = Array.Empty<TextAsset>();
        public Sprite[] Sprites { get; private set; } = Array.Empty<Sprite>();

        public BattleRosterAssets(IAssetService assets, TextAsset index, BindingScope owner)
        {
            this.assets = assets ?? throw new ArgumentNullException(nameof(assets));
            if (!index || owner == null) throw new ArgumentNullException(!index ? nameof(index) : nameof(owner));
            var root = JObject.Parse(index.text);
            if ((int?)root["schemaVersion"] != 1) throw new InvalidOperationException("Unsupported battle roster index.");
            addresses = root["heroes"].ToDictionary(row => Required((string)row["id"]), row => Required((string)row["address"]), StringComparer.Ordinal);
            if (addresses.ContainsKey("shared")) throw new InvalidOperationException("Reserved battle pack identity.");
            sharedAddress = Required((string)root["sharedAddress"]);
            lifetime = new BindingScope(owner.Token);
            owner.Add(Dispose);
        }
        private static string Required(string value) => !string.IsNullOrWhiteSpace(value)
            ? value : throw new InvalidOperationException("Incomplete battle roster address.");
        public Task PrepareAsync(IEnumerable<string> heroes, CancellationToken token) => Prepare(heroes, token, false);
        public Task SelectAsync(IEnumerable<string> heroes, CancellationToken token) => Prepare(heroes, token, true);
        public BattleHeroAssets GetHero(string id) => loaded.TryGetValue(id, out var entry) && entry.Pack
            ? entry.Pack : throw new InvalidOperationException("Battle hero is not prepared: " + id);

        private async Task Prepare(IEnumerable<string> heroes, CancellationToken token, bool select)
        {
            var ids = (heroes ?? throw new ArgumentNullException(nameof(heroes))).Distinct(StringComparer.Ordinal).ToArray();
            foreach (string id in ids)
                if (id == null || !addresses.ContainsKey(id)) throw new InvalidOperationException("Unknown battle hero: " + id);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            await serial.WaitAsync(deadline.Token);
            try
            {
                if (disposed) throw new ObjectDisposedException(nameof(BattleRosterAssets));
                await Load("shared", sharedAddress, deadline.Token);
                foreach (string id in ids) await Load(id, addresses[id], deadline.Token);
                deadline.Token.ThrowIfCancellationRequested();
                if (!select) return;
                // Build/validate before publishing or releasing the previous selected closure.
                var packs = new[] { GetHero("shared") }.Concat(ids.Select(GetHero)).ToArray();
                var rows = new Dictionary<string, BattleSkillPresentationAsset>(StringComparer.Ordinal);
                foreach (var row in packs.SelectMany(pack => pack.skillAssets ?? Array.Empty<BattleSkillPresentationAsset>()))
                {
                    if (row == null || string.IsNullOrWhiteSpace(row.source)) throw new InvalidOperationException("Invalid battle skill source.");
                    if (rows.TryGetValue(row.source, out var previous) && !Same(previous, row))
                        throw new InvalidOperationException("Conflicting battle skill source: " + row.source);
                    rows[row.source] = row;
                }
                SkillAssets = rows.Values.ToArray();
                Graphs = packs.SelectMany(pack => pack.graphs ?? Array.Empty<TextAsset>()).Where(value => value).Distinct().ToArray();
                Sprites = packs.SelectMany(pack => pack.sprites ?? Array.Empty<Sprite>()).Where(value => value).Distinct().ToArray();
                var retained = ids.Append("shared").ToHashSet(StringComparer.Ordinal);
                foreach (string id in loaded.Keys.Where(id => !retained.Contains(id)).ToArray())
                {
                    var old = loaded[id]; loaded.Remove(id); old.Scope.Dispose();
                }
            }
            finally { serial.Release(); }
        }

        private async Task Load(string id, string address, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (loaded.ContainsKey(id)) return;
            var entry = new Entry { Scope = new BindingScope(lifetime.Token) };
            try
            {
                var pending = assets.LoadAsync<BattleHeroAssets>(address, entry.Scope);
                var canceled = new TaskCompletionSource<bool>();
                using var cancel = token.Register(() => canceled.TrySetResult(true));
                if (await Task.WhenAny(pending, canceled.Task) != pending)
                {
                    _ = pending.ContinueWith(task => { _ = task.Exception; }, CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                    token.ThrowIfCancellationRequested();
                }
                entry.Pack = await pending;
                token.ThrowIfCancellationRequested();
                if (!entry.Pack || entry.Pack.heroId != id) throw new InvalidOperationException("Battle roster pack identity mismatch: " + id);
                if (disposed) throw new OperationCanceledException(lifetime.Token);
                loaded.Add(id, entry);
            }
            catch { entry.Scope.Dispose(); throw; }
        }
        private static bool Same(BattleSkillPresentationAsset a, BattleSkillPresentationAsset b) =>
            a.document == b.document && a.atlas == b.atlas && a.texture == b.texture && a.blackCurtainShader == b.blackCurtainShader &&
            a.premultipliedAlpha == b.premultipliedAlpha && a.scale.Equals(b.scale) &&
            (a.pageNames ?? Array.Empty<string>()).SequenceEqual(b.pageNames ?? Array.Empty<string>()) &&
            (a.pages ?? Array.Empty<Texture2D>()).SequenceEqual(b.pages ?? Array.Empty<Texture2D>());
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            var errors = new List<Exception>();
            try { lifetime.Dispose(); } catch (Exception error) { errors.Add(error); }
            foreach (var entry in loaded.Values)
                try { entry.Scope.Dispose(); } catch (Exception error) { errors.Add(error); }
            loaded.Clear();
            SkillAssets = Array.Empty<BattleSkillPresentationAsset>(); Graphs = Array.Empty<TextAsset>(); Sprites = Array.Empty<Sprite>();
            if (errors.Count > 0) throw new AggregateException("Battle roster cleanup failed.", errors);
        }
    }
}
