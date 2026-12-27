using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;
namespace AstralOath.Client.Mail
{
    public sealed class MailWindow : UIPanelBase
    {
        public const string Address = "mail/window";
        public override string PrefabPath => Address;
        public BindingMap Map => Bindings;

        // 对齐列表模板和详情页的寄件人圆形裁切区。无参数，返回 void，保留各自原有边框和 GM 标记的位置。
        internal void FitSenderPortraits()
        {
            var row = Bindings.Require<GameObject>("row").GetComponent<BindingMap>();
            foreach (var portrait in new[] { row.Require<Image>("avatar"), Bindings.Require<Image>("detailAvatar") })
            {
                var frame = portrait.GetComponentInParent<BindingMap>(true).Require<Image>("frame").rectTransform;
                var clip = (RectTransform)portrait.transform.parent;
                clip.anchorMin = frame.anchorMin;
                clip.anchorMax = frame.anchorMax;
                clip.pivot = frame.pivot;
                clip.anchoredPosition = frame.anchoredPosition;
                clip.sizeDelta = frame.sizeDelta;
                // 内圈直径约为框宽的九成，边缘藏在金属圈下。
                clip.localScale = new Vector3(.90f, .90f, 1);
                clip.GetComponent<Image>().enabled = true;
                clip.GetComponent<Mask>().enabled = true;
                var face = portrait.rectTransform;
                face.anchorMin = Vector2.zero;
                face.anchorMax = Vector2.one;
                face.sizeDelta = face.anchoredPosition = Vector2.zero;
                portrait.preserveAspect = true;
            }
        }

        public override void Validate()
        {
            foreach (string key in new[] { "back", "inbox", "history", "claimAll", "detailClaim", "detailClose", "tooltipClose", "confirmCancel", "confirmOk", "rewardClose" }) Bindings.Require<GameButton>(key);
            foreach (string key in new[] { "capacity", "empty", "message", "detailBody" }) Bindings.Require<GameText>(key);
            Bindings.Require<ScrollRect>("scroll"); Bindings.Require<GameObject>("row");
            foreach (string key in new[] { "detail", "tooltip", "confirmation", "reward" }) Bindings.Require<GameObject>(key);
        }
    }
}
