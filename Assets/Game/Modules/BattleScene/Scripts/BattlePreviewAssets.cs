#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // Explicit per-host Editor offline adapter. Never used by an injected online/archive host.
    internal sealed class BattlePreviewAssets : IAssetService
    {
        private readonly Dictionary<string, string> paths;
        internal BattlePreviewAssets(TextAsset index)
        {
            if (!index) throw new InvalidOperationException("Generate BattleRoster.json before the offline preview.");
            var root = JObject.Parse(index.text);
            paths = root["heroes"].ToDictionary(row => (string)row["address"], row => (string)row["path"], StringComparer.Ordinal);
            paths.Add((string)root["sharedAddress"], (string)root["sharedPath"]);
        }
        public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object
        {
            scope.Token.ThrowIfCancellationRequested();
            if (!paths.TryGetValue(address, out string path)) throw new InvalidOperationException("Unknown offline battle address: " + address);
            var value = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(path);
            if (!value) throw new InvalidOperationException("Missing offline battle asset: " + path);
            // AssetDatabase owns the imported source. Dropping references + the scene lease is sufficient;
            // UnloadAsset here could invalidate another Editor user's separate lease of the same object.
            return Task.FromResult(value);
        }
    }
}
#endif
