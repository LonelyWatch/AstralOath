using System.Text.Json.Serialization;

namespace AstralOath.Server.Social;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record FriendSearch(string? Mode, string? Query);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record FriendAction(string? RequestId, string? Kind, string? PlayerId, string? RelationId = null);

internal sealed record FriendReceipt(string PlayerId, string Relation, string RelationId);

internal sealed record FriendRow(string PlayerId, string Uid, string DisplayName, string AvatarId,
    string Greeting, int Rank, string Relation, string RelationId, bool Online,
    long LastActiveSeconds, long AddedAtUnixSeconds);

internal sealed record FriendPage(int Capacity, int RequestCapacity, FriendRow[] Friends, FriendRow[] Incoming,
    FriendRow[] Outgoing, FriendRow[] Recommendations);
