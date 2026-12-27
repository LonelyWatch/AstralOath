using System;
using AstralOath.Client.CharacterPresentation;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Arena
{
    public static class SpectatorFlow
    {
        public static async Task OpenAsync(SpectatorSession session, IAssetService assets, ISceneAssetService scenes, CharacterUiArt characterArt,
            Transform parent, ILocaleService locale, Func<Func<BindingScope, Task>, Task> showPage,
            Func<Task> returnToRoom, CancellationToken token, Func<string, string> realmName = null)
        {
            BindingScope loading = new BindingScope(token);
            try
            {
                var registry = new UIViewRegistry();
                registry.Register<ArenaDraft>();
                var view = await registry.CreateAsync<ArenaDraft>(assets, parent, loading);
                var art = await assets.LoadAsync<ArenaDraftArt>(ArenaDraftArt.Address, loading);
                token.ThrowIfCancellationRequested();
                var owned = loading;
                await showPage(scope =>
                {
                    scope.Add(owned.Dispose);
                    return ArenaDraftBinder.OpenSpectatorAsync(view, art, characterArt, locale, session, scope, returnToRoom,
                        (observer, players, cancellation) =>
                        {
                            string realm = observer.Current.RealmId;
                            players.RealmName = realm != null ? realmName?.Invoke(realm) : null;
                            return BattleOnlineLaunch.LoadSpectatorAsync(assets, scenes, observer, cancellation, players);
                        }, assets);
                });
                loading = null;
            }
            finally { loading?.Dispose(); }
        }
    }
}
