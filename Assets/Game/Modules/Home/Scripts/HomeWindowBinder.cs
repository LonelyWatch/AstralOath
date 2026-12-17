using System;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class HomeWindowBinder
    {
        private readonly HomeWindow view;
        private readonly ILocaleService locale;
        private readonly Func<CancellationToken, Task> openArena;
        private readonly Func<CancellationToken, Task> openMore;
        private readonly Func<CancellationToken, Task> openBag;
        private readonly DesktopDisplayMode display;
        private readonly Sprite defaultFrame;
        private Func<CancellationToken,Task> openProfile,openSummon;
        private Func<string,CancellationToken,Task> unavailable;
        public Func<CancellationToken,Task> OpenShop { private get; set; }
        public Func<CancellationToken,Task> OpenAttendance { private get; set; }
        public Func<CancellationToken,Task> OpenDungeons { private get; set; }

        public HomeWindowBinder(HomeWindow view, ILocaleService locale, Func<CancellationToken, Task> openArena,
            Func<CancellationToken, Task> openMore, Func<CancellationToken, Task> openBag, DesktopDisplayMode display)
        {
            this.view = view;
            this.locale = locale;
            this.openArena = openArena;
            this.openMore = openMore;
            this.openBag = openBag;
            this.display = display;
            defaultFrame=view.ProfileFrame.sprite;
        }

        public void ConfigureNavigation(Func<CancellationToken,Task> profile,Func<CancellationToken,Task> summon,Func<string,CancellationToken,Task> unavailable)
        {openProfile=profile;openSummon=summon;this.unavailable=unavailable;}

        public void ApplyPlayerHeader(string displayName,Sprite avatar,Sprite frame=null,int? rank=null,float? experience=null)
        {
            // Avatar leases can clear after the scene has already destroyed the home canvas.
            if (!view.Root) return;
            view.Profile.text=displayName??"";view.Profile.richText=false;view.ProfileAvatar.sprite=avatar;view.ProfileAvatar.enabled=avatar;
            var mark=view.ProfileAccountMark.rectTransform;
            mark.anchoredPosition=new Vector2(Mathf.Min(view.Profile.preferredWidth,view.Profile.rectTransform.rect.width)+24f,0);
            view.ProfileFrame.sprite=frame?frame:defaultFrame;
            view.ShowRank(rank);
            view.ProfileExperienceFill.enabled=experience.HasValue;
            view.ProfileExperienceFill.fillAmount=experience.HasValue?Mathf.Clamp01(experience.Value):0;
            view.ProfileExperiencePercent.text=experience.HasValue?(Mathf.Clamp01(experience.Value)*100).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+"%":"";
        }

        private BindingScope stage;
        private int stageUsers;

        // Only the portrait and its sizing callback survive the brief bag overlap.
        // Input, network subscriptions and menu bindings remain owned by the page.
        public void KeepStage(BindingScope owner)
        {
            owner.Token.ThrowIfCancellationRequested();
            if (stage == null)
            {
                stage = new BindingScope(CancellationToken.None);
                ShowStage(stage);
            }
            ++stageUsers;
            owner.Add(() =>
            {
                if (--stageUsers != 0) return;
                var previous = stage;
                stage = null;
                previous.Dispose();
            });
        }

        private void ShowStage(BindingScope screen)
        {
            view.Show();
            screen.Add(() => { if (view.Root) view.Hide(); });
            var actor = view.LobbyPortrait;
            var portraitRect = actor.rectTransform;
            var stageRect = (RectTransform)portraitRect.parent;
            var portraitFitter = actor.GetComponent<AspectRatioFitter>();
            float originalAspect = portraitFitter.aspectRatio;
            void FitPortrait(ScriptableRenderContext _, Camera camera)
            {
                var target = camera.targetTexture;
                if (!target || target != actor.texture) return;
                var height = portraitRect.rect.height;
                if (height <= 0f || stageRect.rect.width <= 0f) return;

                // The fish travels outside the old square. Match the stage width around
                // the original portrait center while retaining the authored camera height.
                float visibleWidth = stageRect.rect.width + 2f * Mathf.Abs(portraitRect.anchoredPosition.x);
                float aspect = Mathf.Max(originalAspect, visibleWidth / height);
                if (!Mathf.Approximately(portraitFitter.aspectRatio, aspect)) portraitFitter.aspectRatio = aspect;
                var displaySize = UiRenderSurface.ScreenPixels(actor);
                int maxSide = Mathf.Max(displaySize.x, displaySize.y);
                if (maxSide <= 0) return;
                float scale = Mathf.Min(1f, (float)UiRenderSurface.MaxDimension / maxSide);
                int widthPixels = Mathf.Max(1, Mathf.RoundToInt(displaySize.x * scale));
                int heightPixels = Mathf.Max(1, Mathf.RoundToInt(displaySize.y * scale));
                camera.aspect = aspect;
                if (target.width == widthPixels && target.height == heightPixels) return;
                // The prefab's existing player releases this target when hidden. Keep its identity and framing.
                camera.targetTexture = null;
                target.Release();
                target.width = widthPixels;
                target.height = heightPixels;
                target.Create();
                camera.targetTexture = target;
            }
            RenderPipelineManager.beginCameraRendering += FitPortrait;
            screen.Add(() =>
            {
                RenderPipelineManager.beginCameraRendering -= FitPortrait;
                if (portraitFitter) portraitFitter.aspectRatio = originalAspect;
            });
        }

        public Task OpenAsync(BindingScope screen)
        {
            KeepStage(screen);
            // The home window owns these actions while the same navigation moves with the drawer.
            void BindNavigation(GameButton navigation,Func<CancellationToken,Task> action) =>
                navigation.BindBack(screen,()=>action(screen.Token));
            BindNavigation(view.Arena,openArena);
            BindNavigation(view.Feature("shop"),OpenShop ?? (ct => Unavailable("shop",ct)));
            BindNavigation(view.Summon,openSummon??(token=>Unavailable("summon",token)));
            BindNavigation(view.Feature("battle"),OpenDungeons??(ct=>Unavailable("battle",ct)));
            if(OpenDungeons!=null)HomeNavDisplay.Enable(view.Feature("battle"));
            view.ProfileOpen.Bind(screen,openProfile??(token=>Unavailable("profile",token)));
            foreach(var id in HomeFeatureLabels.Main)
            {if(HomeFeatureLabels.MainAvailable(id))continue;string feature=id;BindNavigation(view.Feature(feature),token=>Unavailable(feature,token));}
            foreach(var id in HomeFeatureLabels.Rail)
            {
                string feature=id;
                if(feature=="events" && OpenAttendance!=null) view.Feature(feature).Bind(screen, OpenAttendance);
                else view.Feature(feature).Bind(screen,ct=>Unavailable(feature,ct));
            }
            foreach(var id in new[]{"notifications","boost"})
            {string feature=id;view.Feature(feature).Bind(screen,token=>Unavailable(feature,token));}
            view.More.FeedbackSound = GameUiFeedback.Sound.Silent;
            view.More.Bind(screen, openMore);
            view.Bag.FeedbackSound = GameUiFeedback.Sound.InventoryOpen;
            view.Bag.Bind(screen, openBag);
            var button = view.DisplayMode;
            // DesktopDisplayMode still owns F11; the original lobby has no visible debug plate.
            button.gameObject.SetActive(false);
            if (button.gameObject.activeSelf)
            {
                UpdateDisplayLabel();
                display.Changed += UpdateDisplayLabel;
                screen.Add(() => { if (display) display.Changed -= UpdateDisplayLabel; });
                button.Bind(screen, ignored => { display.Toggle(); return Task.CompletedTask; });
            }
            return Task.CompletedTask;
        }

        private Task Unavailable(string id,CancellationToken token)=>unavailable?.Invoke(HomeFeatureLabels.Key(id),token)??Task.CompletedTask;

        public RectTransform ActiveNavigation => view.Root && view.Root.activeInHierarchy ? view.ArenaNavigation : null;

        public void HideArenaWhile(BindingScope overlay)
        {
            var navigation = view.ArenaNavigation.gameObject;
            bool wasActive = navigation.activeSelf;
            navigation.SetActive(false);
            overlay.Add(() => { if (navigation) navigation.SetActive(wasActive); });
        }

        private void UpdateDisplayLabel() => view.DisplayModeLabel.text = locale.Resolve(display.FullScreen
            ? "home.window.windowed" : "home.window.fullscreen");
    }
}
