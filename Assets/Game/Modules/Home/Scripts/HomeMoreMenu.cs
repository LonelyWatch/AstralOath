using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class HomeMoreMenu : UIPanelBase
    {
        public const string Address = "home/more-menu";
        public override string PrefabPath => Address;
        internal GameButton Summon => Bindings.Require<GameButton>("summon");
        internal GameButton Heroes => Bindings.Require<GameButton>("heroes");
        internal GameText HeroesLabel => Bindings.Require<GameText>("heroesLabel");
        internal GameButton Close => Bindings.Require<GameButton>("close");
        internal GameButton Outside => Bindings.Require<GameButton>("outside");
        public GameButton Feature(string id)=>Bindings.Require<GameButton>("feature."+id);
        public GameButton Bag=>Bindings.Require<GameButton>("bag");
        private RectTransform Drawer => Bindings.Require<RectTransform>("drawer");
        private CanvasGroup Shade => Bindings.Require<CanvasGroup>("shade");
        private Vector2 DrawerTravel => Vector2.right * (Drawer.rect.height * (377f / 720f));

        public override void Validate()
        {
            _ = Heroes; _ = Summon; _ = HeroesLabel; _ = Close; _ = Outside;
            _ = Drawer; _ = Shade;
            _ = Bag;
            foreach(var id in HomeFeatureLabels.Main)_=Feature(id);
            foreach(var id in HomeFeatureLabels.Drawer)_=Feature(id);
            foreach(var id in HomeFeatureLabels.Bottom)_=Feature(id);
        }

        internal void AttachHomeNavigation(RectTransform navigation, BindingScope scope)
        {
            var position = navigation.anchoredPosition;
            var parentCanvas = navigation.parent.GetComponentInParent<Canvas>();
            var canvas = navigation.GetComponent<Canvas>();
            if (!canvas) canvas = navigation.gameObject.AddComponent<Canvas>();
            var raycaster = navigation.GetComponent<GraphicRaycaster>();
            if (!raycaster) raycaster = navigation.gameObject.AddComponent<GraphicRaycaster>();
            bool overrideSorting = canvas.overrideSorting;
            int sortingOrder = canvas.sortingOrder;
            int sortingLayer = canvas.sortingLayerID;
            bool raycasts = raycaster.enabled;
            if (parentCanvas)
            {
                canvas.overrideSorting = true;
                canvas.sortingLayerID = parentCanvas.sortingLayerID;
                canvas.sortingOrder = parentCanvas.sortingOrder + 1;
            }
            raycaster.enabled = true;
            scope.Add(() =>
            {
                if (!navigation) return;
                navigation.anchoredPosition = position;
                canvas.sortingLayerID = sortingLayer;
                canvas.sortingOrder = sortingOrder;
                canvas.overrideSorting = overrideSorting;
                raycaster.enabled = raycasts;
            });

            foreach (string key in HomeFeatureLabels.Main)
            {
                HideDuplicate(Feature(key).gameObject);
                var backing = Drawer.Find(NodeLabel.Path(key + " backing"));
                if (backing) HideDuplicate(backing.gameObject);
            }

            void HideDuplicate(GameObject item)
            {
                bool shown = item.activeSelf;
                item.SetActive(false);
                scope.Add(() => { if (item) item.SetActive(shown); });
            }
        }

        internal async Task AnimateOpeningAsync(CancellationToken token, RectTransform navigation)
        {
            const float duration = .16f;
            var drawer = Drawer;
            Shade.alpha = 1f;
            var hidden = DrawerTravel;
            var position = navigation ? navigation.anchoredPosition : Vector2.zero;
            double started = Time.realtimeSinceStartupAsDouble;
            float elapsed = 0;
            while (!token.IsCancellationRequested && drawer)
            {
                float progress = Mathf.Clamp01(elapsed / duration);
                float remaining = 1 - progress;
                drawer.anchoredPosition = hidden * (remaining * remaining * remaining);
                if (navigation) navigation.anchoredPosition = position + drawer.anchoredPosition - hidden;
                if (progress >= 1) return;
                await Task.Yield();
                elapsed = (float)(Time.realtimeSinceStartupAsDouble - started);
            }
        }
    }
}
