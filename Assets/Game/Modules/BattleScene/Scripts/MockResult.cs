using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    public sealed class MockResult : UIBaseView
    {
        public const string Address = "battle/mock-result";
        public override string PrefabPath => Address;
        internal BindingMap Map => Bindings;
        internal void Bind(GameObject instance) => BindTo(instance);
        internal void FitLayout()
        {
            var frame = (RectTransform)Root.transform;
            if (frame.rect.width <= 0 || frame.rect.height <= 0) return;
            var layout = Bindings.Require<RectTransform>("layout");
            float scale = Mathf.Min(frame.rect.width / 1920f, frame.rect.height / 1080f);
            layout.sizeDelta = new Vector2(frame.rect.width / Mathf.Max(.01f, scale), 1080);
            layout.localScale = Vector3.one * Mathf.Max(.01f, scale);
        }
        public override void Validate()
        {
            foreach (string key in new[] { "winnerLabel", "winnerName", "realmName", "confirmLabel", "drawTitle" })
                _ = Bindings.Require<GameText>(key);
            foreach (string key in new[] { "avatar", "rank" }) _ = Bindings.Require<Image>(key);
            _ = Bindings.Require<BindingMap>("avatarMap");
            _ = Bindings.Require<RectTransform>("avatarRoot");
            _ = Bindings.Require<RectTransform>("emblem");
            _ = Bindings.Require<Canvas>("winnerLayer");
            _ = Bindings.Require<GameButton>("confirm");
            FitLayout();
        }
    }
}
