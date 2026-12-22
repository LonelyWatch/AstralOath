using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.PlayerProfile;
using AstralOath.Client.Home;
using UnityEngine;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        private FriendSession friends;
        private bool openingFriends;

        private async Task OpenFriendsAsync(CancellationToken request)
        {
            if (openingFriends || windows.IsOverlayOpen(FriendWindow.Address)) return;
            openingFriends = true;
            try { await fade.RunAsync(() => ShowFriendsAsync(request), request); }
            finally { openingFriends = false; }
        }

        private async Task ShowFriendsAsync(CancellationToken request)
        {
            var display = new BindingScope(token);
            bool handedOff = false;
            try
            {
                var art = pages.CharacterArt.Get();
                var window = views.CreateAsync<FriendWindow>(assets,parent,display);
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(request,token))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(15));
                    await WaitForPageLoadAsync(Task.WhenAll(art,window),deadline.Token);
                }
                var characterArt = await art;
                var view = await window;
                async Task<Sprite> Portrait(string id,BindingScope owner)
                {
                    var images=await characterArt.AcquireThumbnailsAsync(new[]{id},owner);
                    return images.Get(id);
                }
                Task opening=Task.CompletedTask;
                // Replacing the drawer cancels its button token. From here on the friends
                // overlay owns the initial read, the final layout and the view lifetime.
                windows.ShowOverlay(FriendWindow.Address,scope=>
                {
                    scope.Add(display.Dispose);
                    handedOff=true;
                    var binder = new FriendWindowBinder(view,friends,scope,OpenPlayerProfileAsync,Portrait);
                    profileSession.Changed+=binder.ShowPlayer;
                    scope.Add(()=>profileSession.Changed-=binder.ShowPlayer);
                    var entries=view.Root.GetComponentsInChildren<BindingMap>(true);
                    BindMailEntries(entries,scope,new HashSet<BindingMap>());
                    BindChatEntries(entries,scope,new HashSet<BindingMap>());
                    BindAccountHeaders(scope,entries);
                    opening=binder.OpenAsync(menus,()=>windows.CloseOverlay(FriendWindow.Address),profileSession.Self,OpenFriendAccountAsync);
                    _=OptionalSocial(()=>profileSession.ReadAsync(null,scope.Token));
                });
                await opening;
                if (handedOff) await WaitForReadyFrameAsync(display.Token);
            }
            catch
            {
                if (handedOff && !display.Token.IsCancellationRequested)
                    windows.CloseOverlay(FriendWindow.Address);
                throw;
            }
            finally { if (!handedOff) display.Dispose(); }
        }

        private async Task OpenFriendAccountAsync(CancellationToken owner)
        {
            var panel=new SocialPanel(parent,140,owner);
            await panel.OpenAsync(async scope=>
            {
                var page=await panel.CreateViewAsync<GameSettings>(views,assets,scope);
                var settings=new GameSettingsBinder(page,locale,desktopDisplay,profileSession.Self?.displayName ?? displayName);
                settings.Open(scope,new UIPanelBase.Panels(scope.Token),panel.Close,openAccount:true);
            });
        }

        private async Task<bool> ProfileFriendAsync(BindingMap map,BindingScope scope,PlayerProfileData data,
            string kind,CancellationToken owner)
        {
            if(kind=="remove" && !await FriendWindowBinder.ConfirmRemoval(
                map.Require<BindingMap>("friendConfirm"),data.displayName,owner)) return false;
            var row = new FriendRow {playerId=data.playerId,relation=data.friendRelation,relationId=data.friendRelationId};
            void Notice(string key)
            {
                if(owner.IsCancellationRequested) return;
                var toast=GameToast.ForInstance(map.Require<GameObject>("messageChrome"));
                new GameToastBinder(toast).Show(FriendLabels.Get(key),scope);
            }
            try
            {
                if(friends.HasPending)
                {
                    // Only the directory's explicit Retry may replay an unrelated request.
                    Notice("pending");
                    return false;
                }
                await friends.ActAsync(kind,row,owner);
                _=OptionalSocial(()=>profileSession.ReadAsync(null,token));
                return true;
            }
            catch(OperationCanceledException) when(owner.IsCancellationRequested) { return false; }
            catch(PlayerProfileRequestException error) { Notice(error.Code); }
            catch(Exception error)
            {
                Debug.LogWarning("Profile relationship: "+error.GetType().Name);
                Notice(friends.HasPending?"pending":"failure");
            }
            return false;
        }
    }
}
