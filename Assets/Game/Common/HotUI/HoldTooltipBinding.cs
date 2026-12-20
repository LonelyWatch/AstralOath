using System;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public static class HoldTooltipBinding
    {
        public static void BindItem(BindingScope scope, GameObject target, RectTransform origin, BindingMap template,
            Sprite icon, string kind, string name, string description, string footer = null, Sprite frame = null)
        {
            BindingMap tip = null;
            void Hide() { if (tip) tip.gameObject.SetActive(false); }
            scope.Add(() => { if (tip) UnityEngine.Object.Destroy(tip.gameObject); });
            Bind(target, scope, () =>
            {
                if (!tip)
                {
                    // The tip is outside the scroll mask and cannot take the original pointer on its first frame.
                    tip = UnityEngine.Object.Instantiate(template, origin.GetComponentInParent<Canvas>().transform, false);
                    tip.name = template.name;
                    foreach (var graphic in tip.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
                    tip.Require<Image>("tooltipIcon").sprite = icon;
                    if (frame) tip.Require<Image>("tooltipItemBackground").sprite = frame;
                    foreach (string key in new[] { "tooltipKind", "tooltipName", "tooltipBody", "tooltipOwned" })
                        tip.Require<GameText>(key).richText = false;
                    var title=tip.Require<GameText>("tooltipName");
                    title.fontSizeMax=title.fontSize;
                    title.fontSizeMin=18;
                    title.enableAutoSizing=true;
                }
                tip.transform.SetAsLastSibling();
                tip.gameObject.SetActive(true);
                var body = tip.Require<GameText>("tooltipBody");
                float height = string.IsNullOrEmpty(description) ? 0 : body.GetPreferredValues(description,426,Mathf.Infinity).y;
                var box=(RectTransform)body.transform.parent;
                box.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,Mathf.Max(104,Mathf.Ceil(height)+2));
                var owned=(RectTransform)tip.Require<GameObject>("tooltipOwnedFrame").transform;
                owned.anchoredPosition=new Vector2(owned.anchoredPosition.x,-178-box.rect.height);
                ItemTooltipBinder.Show(tip, origin, kind ?? "", name ?? "", description ?? "",
                    string.IsNullOrEmpty(footer)?Mathf.Max(285,212+height):271+box.rect.height, footer, true);
            }, Hide);
        }

        public static GameLongPress Bind(GameObject source, BindingScope scope, Action show, Action hide = null)
        {
            scope.Token.ThrowIfCancellationRequested();
            if (!source.TryGetComponent<GameLongPress>(out var gesture))
                gesture = source.AddComponent<GameLongPress>();
            gesture.Cancel();
            gesture.Held = show;
            if (hide != null) gesture.HoldEnded += hide;
            scope.Add(() =>
            {
                if (!gesture) return;
                if (gesture.Held == show)
                {
                    gesture.Cancel();
                    gesture.Held = null;
                }
                if (hide != null) gesture.HoldEnded -= hide;
            });
            return gesture;
        }
    }
}
