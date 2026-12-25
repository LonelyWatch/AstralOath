using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Dungeons
{
    public sealed class DungeonReward : UIBaseView
    {
        public const string Address = "dungeons/reward";
        public override string PrefabPath => Address;
        public DungeonReward() { }
        public DungeonReward(BindingMap map) => BindTo(map.gameObject);
        internal T Get<T>(string key) where T : Object => Bindings.Require<T>(key);
        public override void Validate()
        {
            Get<RectTransform>("layout"); Get<RawImage>("mvpImage"); Get<BindingMap>("rewardTemplate");
            Get<ScrollRect>("rewardScroll");
            Get<BindingMap>("itemTemplate").Require<BindingMap>("item");
            foreach (string key in new[] { "status", "mvpLabel", "mvpName", "rewardTitle", "rank", "accountExp", "title", "detailsLabel", "confirmLabel" }) Get<GameText>(key);
            Get<GameButton>("details"); Get<GameButton>("confirm");
            var account=Get<BindingMap>("account");account.Require<Image>("face");account.Require<Image>("progress");account.Require<GameObject>("progressRoot");account.Require<GameText>("percent");
            foreach(string key in new[]{"arrange","inventory","sell"})Get<GameButton>(key);
            foreach(string key in new[]{"arrangeLabel","selectedCount","sellLabel","rewardCount"})Get<GameText>(key);
            foreach(string key in new[]{"normalActions","sellActions","backdrop","leftDecor","rightDecor","rewardPane"})Get<GameObject>(key);
            Get<Image>("arrangeWhite");
            Get<GameObject>("notice");
            for (int i = 0; i < 4; i++)
            {
                var row = Get<BindingMap>("hero" + i);
                row.Require<BindingMap>("avatar"); row.Require<GameText>("name"); row.Require<GameText>("level");row.Require<GameText>("experience");row.Require<GameObject>("mvp");
            }
        }
    }
}
