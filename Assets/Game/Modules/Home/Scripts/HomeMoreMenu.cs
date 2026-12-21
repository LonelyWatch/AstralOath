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
        private Image FriendsIcon => Bindings.Require<Image>("friendsIcon");
        private GameText FriendsCaption => Bindings.Require<GameText>("friendsCaption");
        private GameObject FriendsLock => Bindings.Require<GameObject>("friendsLock");

        internal void ShowFriendsAvailable(bool available)
        {
            Feature("friends").FeedbackSound = available ? Heroes.FeedbackSound : GameUiFeedback.Sound.Silent;
            FriendsIcon.color = available ? Color.white : (Color)new Color32(180,180,180,100);
            var caption = FriendsCaption;
            var color = caption.color;
            color.a = available ? 1f : 100f / 255f;
            caption.color = color;
            FriendsLock.SetActive(!available);
        }

        private RectTransform Drawer => Bindings.Require<RectTransform>("drawer");
        private CanvasGroup Shade => Bindings.Require<CanvasGroup>("shade");
        private Vector2 DrawerTravel => Vector2.right * (Drawer.rect.height * (377f / 720f));
        private BindingScope motion;
        private RectTransform lobby;
        private GraphicRaycaster lobbyInput;
        private Vector2 restingPosition;
        private float openness;
        private int revision;
        private bool shadeCalibrated;

        public override void Validate()
        {
            _ = Heroes; _ = Summon; _ = HeroesLabel; _ = Close; _ = Outside;
            _ = Drawer; _ = Shade;
            _ = Bag; _ = FriendsIcon; _ = FriendsCaption; _ = FriendsLock;
            foreach(var id in HomeFeatureLabels.Main)_=Feature(id);
            foreach(var id in HomeFeatureLabels.Drawer)_=Feature(id);
            foreach(var id in HomeFeatureLabels.Bottom)_=Feature(id);
        }

        internal void OpenDrawer(UIPanelBase.Panels panels, BindingScope opening, RectTransform navigation)
        {
            if (opening.Token.IsCancellationRequested || panels.Lifetime.IsCancellationRequested) return;
            if (motion != null && lobby != navigation) ReleaseMotion();
            // The recorded lobby retains about 76% of its display brightness at rest.
            // Convert the prefab's authored coverage once, independently of the panel fade.
            if (!shadeCalibrated && QualitySettings.activeColorSpace == ColorSpace.Linear)
            {
                var image = Shade.GetComponent<Image>();
                var tint = image.color;
                tint.a = 1f - Mathf.GammaToLinearSpace(1f - tint.a);
                image.color = tint;
                shadeCalibrated = true;
            }

            // The logical overlay releases input immediately. Keep the shared strip joined
            // until the fade ends, including when a fresh opening reverses the same exit.
            if (motion == null)
            {
                motion = new BindingScope(panels.Lifetime);
                motion.Add(panels.Lifetime.Register(ReleaseMotion).Dispose);
                lobby = navigation;
                if (lobby)
                {
                    restingPosition = lobby.anchoredPosition;
                    lobbyInput = AttachHomeNavigation(lobby, motion);
                }
            }
            int mine = ++revision;
            if (lobbyInput) lobbyInput.enabled = true;
            opening.Add(() =>
            {
                if (revision != mine) return;
                if (!Root || !Root.activeSelf) { ReleaseMotion(); return; }
                if (lobbyInput) lobbyInput.enabled = false;
                _ = SlideAsync(false, ++revision);
            });
            OpenScoped(panels, opening);
            _ = SlideAsync(true, mine);
        }

        private GraphicRaycaster AttachHomeNavigation(RectTransform navigation, BindingScope scope)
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
            return raycaster;

            void HideDuplicate(GameObject item)
            {
                bool shown = item.activeSelf;
                item.SetActive(false);
                scope.Add(() => { if (item) item.SetActive(shown); });
            }
        }

        private async Task SlideAsync(bool opening, int mine)
        {
            var drawer = Drawer;
            float from = openness, to = opening ? 1f : 0f;
            float duration = .16f * Mathf.Abs(to - Root.GetComponent<CanvasGroup>().alpha);
            double started = Time.unscaledTimeAsDouble;
            float t = 0f;
            while (mine == revision && drawer && Root.activeSelf)
            {
                if (lobby && !lobby.gameObject.activeInHierarchy)
                {
                    Root.SetActive(false);
                    break;
                }
                float elapsed = (float)(Time.unscaledTimeAsDouble - started);
                t = duration > 0f ? WindowFade.CurtainProgress(t, elapsed / duration) : 1f;
                float remaining = 1f - t;
                openness = Mathf.Lerp(from, to, opening ? 1f - remaining * remaining * remaining : t);
                var travel = DrawerTravel;
                drawer.anchoredPosition = travel * (1f - openness);
                if (lobby) lobby.anchoredPosition = restingPosition - travel * openness;
                if (opening && t >= 1f) return;
                await Task.Yield();
            }
            if (mine == revision) ReleaseMotion();
        }

        private void ReleaseMotion()
        {
            ++revision;
            motion?.Dispose();
            motion = null;
            lobby = null;
            lobbyInput = null;
            openness = 0f;
        }
    }
}
