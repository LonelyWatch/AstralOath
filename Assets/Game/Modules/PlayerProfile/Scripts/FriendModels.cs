using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.Scripting;

namespace AstralOath.Client.PlayerProfile
{
    [Serializable, Preserve]
    public sealed class FriendRow
    {
        public string playerId, uid, displayName, avatarId, greeting, relation, relationId;
        public int rank;
        public bool online;
        public long lastActiveSeconds, addedAtUnixSeconds;
    }

    [Serializable, Preserve]
    public sealed class FriendSnapshot
    {
        public int capacity, requestCapacity;
        public FriendRow[] friends = Array.Empty<FriendRow>();
        public FriendRow[] incoming = Array.Empty<FriendRow>();
        public FriendRow[] outgoing = Array.Empty<FriendRow>();
        public FriendRow[] recommendations = Array.Empty<FriendRow>();
    }

    [Serializable, Preserve]
    public sealed class FriendActionRequest
    {
        public string requestId, kind, playerId, relationId;
        [NonSerialized] public bool dispatched;
    }

    [Serializable, Preserve]
    public sealed class FriendReceipt
    {
        public string playerId, relation, relationId;
    }

    public interface IFriendApi
    {
        Task<FriendSnapshot> FriendsAsync(int page, CancellationToken token);
        Task<FriendRow[]> SearchFriendsAsync(string mode, string query, CancellationToken token);
        Task<FriendReceipt> ActFriendAsync(FriendActionRequest request, CancellationToken token);
    }
}
