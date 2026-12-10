using System;
using System.Collections.Generic;
using UnityEngine;

namespace AstralOath.Client.CharacterPresentation
{
    public sealed class CharacterThumbLease : IDisposable
    {
        readonly CharacterArtLease<Dictionary<string, Sprite>> lease;
        internal CharacterThumbLease(CharacterArtLease<Dictionary<string, Sprite>> lease) { this.lease = lease; }

        public Sprite Get(string heroId)
        {
            var images = lease.Value;
            return images != null && heroId != null && images.TryGetValue(heroId, out var sprite) ? sprite : null;
        }

        public void BeforeRelease(Action unbind) => lease.BeforeRelease(unbind);

        public void Dispose() => lease.Dispose();
    }
}
