using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.PlayerProfile;
using UnityEngine;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        // 登录期间大厅常驻。借用其 ChatEntry 已嵌套的 NotificationBadge 预制，不共享聊天计数状态。
        private BindingMap friendDotTemplate;
        private BindingMap FriendDotTemplate => friendDotTemplate ? friendDotTemplate :
            friendDotTemplate = lobby.Root.GetComponentsInChildren<BindingMap>(true)
                .First(entry => entry.name == NodeLabel.Format("ChatEntry")).Require<BindingMap>("unreadBadge");

        private void BindFriendMenuDots(BindingMap[] entries, BindingScope scope)
        {
            foreach (var entry in entries)
                BindFriendDot(FriendDotTemplate, entry.Require<GameButton>("button").transform, friends, scope, false);
        }

        private void BindDrawerFriendDot(HomeMoreMenu menu, BindingScope scope) =>
            BindFriendDot(FriendDotTemplate, menu.Feature("friends").transform, friends, scope, true);

        // template 是通用红点，parent 是入口按钮，session 为好友状态，scope 持有订阅，drawer 区分抽屉与顶栏。
        // 返回本入口独占的红点。布局以 1080 高为基准，通用无数字标记占设计高度的 48%。
        internal static BindingMap BindFriendDot(BindingMap template, Transform parent, FriendSession session,
            BindingScope scope, bool drawer)
        {
            var badge = Object.Instantiate(template, parent, false);
            var rect = (RectTransform)badge.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            float height = drawer ? 30f : 40f;
            rect.sizeDelta = new Vector2(height * 31f / 30f, height);
            rect.anchoredPosition = drawer ? new Vector2(-33f, 56f) : new Vector2(-25f, 25f);
            var binder = new NotificationBadgeBinder(badge);
            void Paint()
            {
                if (badge && !scope.Token.IsCancellationRequested) binder.Set(session.HasIncoming);
            }
            session.Changed += Paint;
            scope.Add(() =>
            {
                session.Changed -= Paint;
                if (!badge) return;
                badge.gameObject.SetActive(false);
                Object.Destroy(badge.gameObject);
            });
            Paint();
            return badge;
        }
    }
}
