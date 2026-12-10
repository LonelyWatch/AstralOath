#if UNITY_EDITOR
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.TestTools;
using TestArt = global::AstralOath.Editor.TestCharacterArt;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // The frozen anchor captures intentionally exercise sprite fallbacks and forbid creating a native stage.
    internal sealed class ArenaGeometryArt : IAssetService
    {
        internal static CharacterUiArt Open(BindingScope owner) =>
            CharacterUiArt.CreateAsync(new ArenaGeometryArt(), owner).GetAwaiter().GetResult();

        public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
        {
            scope.Token.ThrowIfCancellationRequested();
            if (typeof(T) == typeof(CharacterSkeletonArt))
            {
                string error = "Geometry fixture excludes " + address;
                LogAssert.Expect(LogType.Exception, new Regex(Regex.Escape(error)));
                throw new FileNotFoundException(error);
            }
            return Task.FromResult(TestArt.Read<T>(address));
        }
    }
}
#endif
