using System.Threading.Channels;

namespace AstralOath.Server.Social;

// DI-owned, bounded invalidations only. No message bodies or durable authority.
internal sealed class ChannelChatEvents
{
    private readonly object gate=new();
    private readonly Dictionary<(string,int),HashSet<Subscription>> channels=[];
    internal int SubscriptionCount { get { lock(gate)return channels.Values.Sum(x=>x.Count); } }
    private readonly Dictionary<(string Realm,string Player),int> connected = [];
    internal bool IsOnline(string realm, string player)
    {
        lock (gate) return connected.ContainsKey((realm, player));
    }
    internal Subscription Subscribe(string realm, int channel, string? player = null)
    {
        lock (gate)
        {
            var key = (realm, channel);
            if (!channels.TryGetValue(key, out var set)) channels.Add(key, set = []);
            var item = new Subscription(this, key, player);
            set.Add(item);
            if (player != null) connected[(realm, player)] = connected.GetValueOrDefault((realm, player)) + 1;
            return item;
        }
    }
    internal void Publish(string realm,int channel)
    {
        lock(gate)if(channels.TryGetValue((realm,channel),out var set))foreach(var item in set)item.Notify();
    }
    // player 为 string 玩家 ID。返回 void，唤醒这个账号的各频道连接复查凭据，避免误伤并发的新连接。
    internal void RefreshSession(string player)
    {
        lock (gate)
            foreach (var set in channels.Values)
                foreach (var item in set)
                    item.CheckSession(player);
    }

    // realm 为当前区服，player 为申请接收人。只唤醒其已连接的会话，不广播关系或账号数据。
    internal void RefreshFriends(string realm, string player)
    {
        lock (gate)
        {
            if (!connected.ContainsKey((realm, player))) return;
            foreach (var (key, set) in channels)
                if (key.Item1 == realm)
                    foreach (var item in set) item.CheckFriends(player);
        }
    }

    internal sealed class Subscription(ChannelChatEvents owner,(string Realm,int Channel) key,string? player):IDisposable
    {
        private readonly Channel<bool> queue=Channel.CreateBounded<bool>(new BoundedChannelOptions(1){FullMode=BoundedChannelFullMode.DropOldest});
        // 三种通知共用一个有界唤醒信号，独立保存变更，避免聊天高峰吞掉好友变更。
        private int chatChanged, friendsChanged;
        internal bool TakeChatChange() => Interlocked.Exchange(ref chatChanged, 0) != 0;
        internal bool TakeFriendChange() => Interlocked.Exchange(ref friendsChanged, 0) != 0;
        internal void Notify()
        {
            Interlocked.Exchange(ref chatChanged, 1);
            queue.Writer.TryWrite(true);
        }
        internal void CheckFriends(string id)
        {
            if (player != id) return;
            Interlocked.Exchange(ref friendsChanged, 1);
            queue.Writer.TryWrite(true);
        }
        internal async Task Wait(CancellationToken ct)=>await queue.Reader.ReadAsync(ct);
        private int changed;
        internal bool TakeSessionChange() => Interlocked.Exchange(ref changed, 0) != 0;

        // id 为 string 玩家 ID。返回 void，独立记录复查状态，不因消息合并而丢失。
        internal void CheckSession(string id)
        {
            if (player != id) return;
            Interlocked.Exchange(ref changed, 1);
            queue.Writer.TryWrite(true);
        }

        public void Dispose() => Disconnect();

        // 无参数。返回 bool，只有该玩家在本区最后一条有效连接关闭时为真。
        internal bool Disconnect()
        {
            lock (owner.gate)
            {
                if (!owner.channels.TryGetValue(key, out var set) || !set.Remove(this)) return false;
                if (set.Count == 0) owner.channels.Remove(key);
                queue.Writer.TryComplete();
                return player != null && --owner.connected[(key.Realm, player)] == 0 &&
                    owner.connected.Remove((key.Realm, player));
            }
        }
    }
}
