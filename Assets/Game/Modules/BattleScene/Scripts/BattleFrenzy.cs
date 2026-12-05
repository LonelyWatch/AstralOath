using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    public sealed class BattleFrenzy : UIBaseView
    {
        public const string Address = "battle/frenzy";
        public override string PrefabPath => Address;
        internal BindingMap Map => Bindings;
        private Vector2 previousSize;

        internal void Bind(GameObject instance) => BindTo(instance);

        internal void FitLayout()
        {
            var frame = (RectTransform)Root.transform;
            Vector2 size = frame.rect.size;
            if (size.x <= 0 || size.y <= 0 || size == previousSize) return;
            previousSize = size;
            // The native top bar and card share one 1280x720 design space (project scale 1.5).
            float scale = Mathf.Min(size.x / 1920f, size.y / 1080f);
            var layout = Bindings.Require<RectTransform>("layout");
            layout.sizeDelta = size / scale;
            layout.localScale = Vector3.one * scale;
        }

        public override void Validate()
        {
            foreach (string key in new[] { "toggle", "panelBlocker", "dismiss" }) Bindings.Require<GameButton>(key);
            foreach (string key in new[] { "remaining", "stage", "title", "nextTitle", "increase", "decrease", "description" })
                Bindings.Require<GameText>(key);
            foreach (string role in new[] { "Attack", "Effectiveness", "Health", "Healing", "Barrier" })
                foreach (string part in new[] { "label", "current", "next" }) Bindings.Require<GameText>(part + role);
            Bindings.Require<GameObject>("tooltip");
            Bindings.Require<Image>("flame");
            Bindings.Require<RectTransform>("layout");
            FitLayout();
        }
    }
}
