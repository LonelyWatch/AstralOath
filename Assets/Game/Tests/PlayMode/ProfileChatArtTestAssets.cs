#if UNITY_EDITOR
using System.Collections.Generic;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using AstralOath.Editor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Exercise the generated assets and real provider with observable per-request scopes.
    internal sealed class ProfileChatArtTestAssets : IAssetService
    {
        public readonly List<string> Requested = new List<string>();
        public readonly List<string> Released = new List<string>();
        public TaskCompletionSource<bool> Gate;
        public string BlockedAddress;

        public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
        {
            Requested.Add(address);
            if (address == BlockedAddress) await Gate.Task;
            var value = TestCharacterArt.Read<T>(address);
            scope.Add(() => Released.Add(address));
            return value;
        }
    }
}
#endif
