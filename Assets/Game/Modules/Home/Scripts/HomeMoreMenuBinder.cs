using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Home
{
    public sealed class HomeMoreMenuBinder
    {
        private readonly HomeMoreMenu view;
        private readonly ILocaleService locale;
        private readonly Func<CancellationToken, Task> openHeroes, openSummon;
        private readonly Action close;
        private Func<CancellationToken,Task> openArena,openBag;
        private Func<string,CancellationToken,Task> unavailable;
        public Func<CancellationToken,Task> OpenShop { private get; set; }
        public Func<CancellationToken,Task> OpenFriends { private get; set; }
        public Func<CancellationToken,Task> OpenSettings { private get; set; }
        public Func<CancellationToken,Task> OpenDungeons { private get; set; }

        public HomeMoreMenuBinder(HomeMoreMenu view, ILocaleService locale,
            Func<CancellationToken, Task> openHeroes, Func<CancellationToken, Task> openSummon, Action close)
        {
            this.view = view;
            this.locale = locale;
            this.openHeroes = openHeroes;
            this.openSummon = openSummon;
            this.close = close;
        }

        public void ConfigureNavigation(Func<CancellationToken,Task> arena,Func<string,CancellationToken,Task> unavailable,Func<CancellationToken,Task> bag=null)
        {openArena=arena;this.unavailable=unavailable;openBag=bag;}

        // Standalone headers in shipped pages were authored as display-only.
        // AccountHeader and Shop already bind their own active menu buttons.
        public static GameButton BindHeader(BindingMap entry, BindingScope scope, Func<CancellationToken,Task> open)
        {
            if (entry.name != NodeLabel.Format("ActionMore")) return null;
            var button = entry.Require<GameButton>("button");
            if (button.enabled) return button;
            var glyph = button.targetGraphic;
            bool hit = glyph.raycastTarget;
            var tint = glyph.color;
            var sound = button.FeedbackSound;
            button.enabled = true;
            button.FeedbackSound = GameUiFeedback.Sound.Silent;
            glyph.raycastTarget = true;
            glyph.color = Color.white;
            scope.Add(() =>
            {
                if (!button) return;
                button.enabled = false;
                button.FeedbackSound = sound;
                glyph.raycastTarget = hit;
                glyph.color = tint;
            });
            button.BindBack(scope, () => open(scope.Token));
            return button;
        }

        public void Open(BindingScope scope, UIPanelBase.Panels panels, RectTransform homeNavigation = null,
            IEnumerable<GameButton> launchers = null)
        {
            view.OpenDrawer(panels, scope, homeNavigation, launchers);
            GameUiFeedback.Play(view.Close, GameUiFeedback.Sound.QuickMenuOpen);
            scope.Add(() =>
            {
                if (!view.Root) return;
                GameUiFeedback.Play(view.Close, GameUiFeedback.Sound.QuickMenuClose);
            });
            view.Close.FeedbackSound = view.Outside.FeedbackSound = GameUiFeedback.Sound.Silent;
            view.Heroes.Bind(scope, openHeroes);
            if (!homeNavigation)
            {
                view.Summon.Bind(scope, openSummon);
                view.Feature("shop").Bind(scope,OpenShop ?? (ct => Unavailable("shop",ct)));
                view.Feature("arena").Bind(scope,openArena??(token=>Unavailable("arena",token)));
                view.Feature("battle").Bind(scope,OpenDungeons??(ct=>Unavailable("battle",ct)));
                if(OpenDungeons!=null)HomeNavDisplay.Enable(view.Feature("battle"));
                foreach(var id in HomeFeatureLabels.Main)
                {if(HomeFeatureLabels.MainAvailable(id))continue;string feature=id;view.Feature(feature).Bind(scope,token=>Unavailable(feature,token));}
            }
            view.Bag.FeedbackSound=GameUiFeedback.Sound.InventoryOpen;view.Bag.Bind(scope,openBag??(token=>Unavailable("bag",token)));
            view.ShowFriendsAvailable(OpenFriends != null);
            foreach(var id in HomeFeatureLabels.Drawer)
            {
                if (id=="heroes") continue;
                var button = view.Feature(id);
                if (id=="friends" && OpenFriends!=null)
                {
                    button.Bind(scope,OpenFriends);
                }
                else button.Bind(scope,ct=>Unavailable(id,ct));
            }
            foreach(var id in HomeFeatureLabels.Bottom)
            {
                if (id == "settings" && OpenSettings != null)
                {
                    var settings = view.Feature(id);
                    settings.targetGraphic.color = Color.white;
                    settings.Bind(scope, OpenSettings);
                    continue;
                }
                string feature = id;
                view.Feature(feature).Bind(scope, token => Unavailable(feature, token));
            }
            view.Close.Bind(scope, CloseAsync);
            view.Outside.Bind(scope, CloseAsync);
        }

        private Task Unavailable(string id,CancellationToken token)=>unavailable?.Invoke(HomeFeatureLabels.Key(id),token)??Task.CompletedTask;

        private Task CloseAsync(CancellationToken token)
        {
            close();
            return Task.CompletedTask;
        }
    }
}
