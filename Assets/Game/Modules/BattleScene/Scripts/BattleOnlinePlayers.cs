using System;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // The caller holds the optional art lease until launch accepts it.
    public sealed class BattleOnlinePlayers : IDisposable
    {
        public string LocalName { get; }
        public string OpponentName { get; }
        public string LocalAvatarId { get; }
        public string OpponentAvatarId { get; }
        public Sprite LocalAvatar { get; }
        public Sprite OpponentAvatar { get; }
        public string RealmName { get; set; }
        private IDisposable artwork;
        private bool handedOff;

        public BattleOnlinePlayers OwnArtwork(IDisposable owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            if (handedOff || artwork != null) throw new InvalidOperationException("Battle player art already has an owner.");
            artwork = owner;
            return this;
        }

        internal IDisposable TakeArtwork()
        {
            var owned = artwork;
            artwork = null;
            handedOff = true;
            return owned;
        }

        public void Dispose() => TakeArtwork()?.Dispose();

        public BattleOnlinePlayers(string localName, string opponentName, string localAvatarId,
            string opponentAvatarId, Sprite localAvatar = null, Sprite opponentAvatar = null, string realmName = null)
        {
            LocalName = localName;
            OpponentName = opponentName;
            LocalAvatarId = localAvatarId;
            OpponentAvatarId = opponentAvatarId;
            LocalAvatar = localAvatar;
            OpponentAvatar = opponentAvatar;
            RealmName = realmName;
        }
    }
}
