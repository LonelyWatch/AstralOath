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
        // 无参数，返回 void。以经验条的左边缘对齐 Rank 图和数字，同一预制反复打开也不累积位移。
        internal void AlignRank()
        {
            var account = Get<BindingMap>("account");
            var progress = (RectTransform)account.Require<GameObject>("progressRoot").transform;
            var prefix = (RectTransform)account.transform.Find("RankPrefix");
            var rank = Get<GameText>("rank").rectTransform;
            float distance = progress.anchoredPosition.x + progress.rect.xMin - prefix.anchoredPosition.x - prefix.rect.xMin;
            prefix.anchoredPosition += Vector2.right * distance;
            rank.anchoredPosition += Vector2.right * distance;
        }

        // row 为英雄结算格，name 为完整名字。保持字号和高度，仅在头像至列边界放不下时横向缩放，返回 void。
        internal static void ShowHeroName(BindingMap row, string name)
        {
            var caption = row.Require<GameText>("name");
            var face = (RectTransform)row.Require<BindingMap>("avatar").transform;
            var rect = caption.rectTransform;
            float left = face.anchoredPosition.x + face.rect.xMax * face.localScale.x + 6f;
            float space = Mathf.Max(1f, ((RectTransform)row.transform).rect.xMax - left - 5f);
            caption.enableWordWrapping = false;
            caption.enableAutoSizing = false;
            caption.overflowMode = TMPro.TextOverflowModes.Overflow;
            caption.text = name ?? string.Empty;
            rect.pivot = new Vector2(0f, rect.pivot.y);
            rect.anchoredPosition = new Vector2(left, rect.anchoredPosition.y);
            float width = caption.GetPreferredValues(caption.text, Mathf.Infinity, Mathf.Infinity).x;
            rect.localScale = new Vector3(space / Mathf.Max(space, width + 2f), 1f, 1f);
        }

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
