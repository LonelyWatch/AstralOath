using System.Collections.Generic;
namespace AstralOath.Client.ChannelChat
{
    public static class ChannelChatLabels
    {
        private static readonly Dictionary<string,string> Values=new Dictionary<string,string>
        {
            ["stickerNotice"]="[表情]",
            ["reward.hero"]="玩家<color=#3579C1>{0}</color>召唤了<color=#D65D0C>{1}</color>英雄。",
            ["reward.artifact"]="玩家<color=#3579C1>{0}</color>召唤了<color=#23850C>{1}</color>神器。",
            ["channel"]="频道#{0}",["public"]="频道",["guild"]="骑士团",["input"]="点击此处并输入",["send"]="输入",
            ["entered"]="已进入#{0}频道。",["favoriteTitle"]="设置收藏频道",["channelTitle"]="切换频道",
            ["favoriteDescription"]="设置收藏频道后，登录游戏时将优先接入已设置的频道。",["channelDescription"]="输入要进入的频道。",
            ["favoriteValue"]="当前收藏频道：{0}",["none"]="无",["range"]="输入频道1-9999",["close"]="× 点击关闭",
            ["notificationTitle"]="聊天通知选项",["all"]="全部通知",["notification0"]="获得5★英雄通知",["notification1"]="获得5★神器通知",["notification2"]="骑士团宣传通知",["notification3"]="一般聊天通知",
            ["keywordPlaceholder"]="输入关键字",["keywordHelp"]="聊天内容中若出现被设为通知关键字的字眼，无论是否设置通知，都会通知聊天内容。",
            ["self"]="[me]",["justNow"]="刚才",["minutesAgo"]="{0}分钟前",["hoursAgo"]="{0}小时前",["saved"]="已保存",["error"]="网络连接失败，请重试。",
            ["pending"]="正在确认上次操作；请重试，不要重复提交。",["invalidChannel"]="请输入1至9999的频道。",["empty"]="请输入聊天内容。",["tooLong"]="聊天内容最多200个字符。",["keywordTooLong"]="每个关键字最多20个字符。",
            ["rate_limited"]="发送过于频繁，请稍后重试。",["chat_rate_limited"]="发送过于频繁，请稍后重试。",["chat_preferences_version_conflict"]="设置已更新，请重新操作。",["chat_version_conflict"]="设置已更新，请重新操作。",["chat_preferences_conflict"]="设置已更新，请重新操作。",["unknownSticker"]="无法使用该表情。"
        };
        public static string Text(string key)=>Values.TryGetValue(key,out var value)?value:Values["error"];

        // 生成频道和消息气泡共用的提示。kind、sender、item 均为 string，依次为奖励类型、玩家昵称、物品名。
        // 返回 string，仅模板中的固定颜色标记可生效。
        public static string Reward(string kind,string sender,string item)
        {
            // 过滤富文本和换行，value 为 string 外部名称，返回 string 单行显示名。
            string Safe(string value) => (value??"").Replace("<","＜").Replace(">","＞").Replace('\r',' ').Replace('\n',' ');
            return string.Format(Text(kind=="hero5"?"reward.hero":"reward.artifact"),Safe(sender),Safe(item));
        }
    }
}
