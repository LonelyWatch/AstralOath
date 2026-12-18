using System.Collections.Generic;
using System.Globalization;

namespace AstralOath.Client.PlayerProfile
{
    public static class FriendLabels
    {
        private static readonly Dictionary<string, string> Zh = new Dictionary<string, string>
        {
            ["title"]="好友", ["directory"]="好友目录", ["suggest"]="推荐好友", ["results"]="搜索结果",
            ["tab0"]="我的好友目录", ["tab1"]="寻找好友", ["tab2"]="已发出的好友申请", ["tab3"]="已收到的好友申请",
            ["total"]="我的好友：{0}/{1}", ["empty"]="列表中无可显示的玩家。", ["notFound"]="未找到玩家。",
            ["account"]="账号管理", ["profile"]="玩家信息", ["greeting"]="修改问候语", ["code"]="UID  {0}",
            ["accountHint"]="通过昵称或 UID 寻找好友。\n点击头像可查看玩家资料。", ["exp"]="exp {0:0.#}%",
            ["rank"]="{0}", ["invite"]="好友申请", ["search"]="搜索", ["refresh"]="刷新",
            ["mode0"]="昵称", ["mode1"]="UID", ["sort0"]="等级", ["sort1"]="上线时间", ["sort2"]="添加时间",
            ["oldest"]="↑", ["newest"]="↓", ["choose"]="▼", ["cancel"]="取消", ["confirm"]="确认",
            ["accept"]="接受", ["remove"]="删除好友", ["removeBody"]="要将「{0}」从好友目录中删除吗？",
            ["request.ok"]="已发送好友申请。", ["accept.ok"]="已成为好友。", ["cancel.ok"]="已取消好友申请。",
            ["remove.ok"]="已删除好友。", ["decline.ok"]="已拒绝好友申请。", ["retry"]="重试",
            ["friend_capacity"]="好友人数已达到上限。", ["friend_target_capacity"]="对方的好友人数已达到上限。",
            ["friend_request_capacity"]="已发出的申请数量已达到上限。", ["friend_inbox_full"]="对方收到的申请已满。",
            ["friend_self"]="无法添加自己。", ["friend_changed"]="好友关系已改变，请重新查看。",
            ["profile_not_found"]="未找到玩家。", ["invalid_friend_query"]="请输入有效的昵称或 UID。",
            ["invalid_player_uid"]="请输入 10 位数字 UID。", ["sync"]="已更新好友信息。",
            ["pending"]="上次操作结果待确认，请到好友目录点击重试。", ["failure"]="暂时无法更新好友信息，请稍后重试。"
        };
        public static string Get(string key) => Zh.TryGetValue(key ?? "", out var value) ? value : Zh["failure"];
        public static string Format(string key, params object[] args) =>
            string.Format(CultureInfo.InvariantCulture, Get(key), args);

        internal static string Activity(FriendRow row)
        {
            string elapsed = PlayerProfileLabels.Activity(row.online,row.lastActiveSeconds);
            return row.online || elapsed.Length == 0 ? elapsed : PlayerProfileLabels.Text("lastSeen") + "\n" + elapsed;
        }
    }
}
