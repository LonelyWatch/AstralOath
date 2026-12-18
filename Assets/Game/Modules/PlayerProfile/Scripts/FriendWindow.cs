using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.PlayerProfile
{
    public sealed class FriendWindow : UIPanelBase
    {
        public const string Address = "profile/friends";
        public override string PrefabPath => Address;
        public T At<T>(string key) where T : Object => Bindings.Require<T>(key);

        public override void Validate()
        {
            foreach (var key in new[] { "back", "profile", "account", "refresh", "search", "mode",
                "sort", "retry", "dismiss", "mode0", "mode1", "sort0", "sort1", "sort2" }) At<GameButton>(key);
            foreach (var key in new[] { "name", "rank", "exp", "message", "code", "title", "total",
                "sortText", "modeText", "emptyText", "count2", "count3" }) At<GameText>(key);
            for (int i = 0; i < 4; i++)
            {
                At<GameButton>("tab" + i);
                At<GameObject>("selected" + i);
            }
            for(int i=0;i<3;i++)
            {
                At<Image>("sort"+i+"Up");
                At<Image>("sort"+i+"Down");
                At<GameButton>("sort"+i+"Asc");
                At<GameButton>("sort"+i+"Desc");
            }
            At<TMP_InputField>("query");
            At<ScrollRect>("list");
            At<CanvasGroup>("scrollHint");
            At<RectTransform>("rail");
            At<Image>("progress");
            At<Image>("avatar");
            At<AudioSource>("success");
            var row = At<BindingMap>("row");
            foreach (var key in new[] { "avatarButton", "profile", "request", "cancel", "accept" }) row.Require<GameButton>(key);
            foreach (var key in new[] { "name", "rank", "message", "activity" }) row.Require<GameText>(key);
        }
    }
}
