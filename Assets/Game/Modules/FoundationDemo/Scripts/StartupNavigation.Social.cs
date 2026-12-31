using System;
using AstralOath.Client.CharacterPresentation;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.ChannelChat;
using AstralOath.Client.PlayerProfile;
using UnityEngine;
using ProfileView = AstralOath.Client.PlayerProfile.PlayerProfile;
using ChatView = AstralOath.Client.ChannelChat.ChannelChat;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        private PlayerProfileSession profileSession;
        private ChannelChatSession chatSession;
        private ChatNoticeHost chatNotices;
        private AstralOath.Client.Arena.RoomNoticeFeed roomNotices;
        private string noticeRoomId;
        private SocialPanel profilePanel, chatPanel, noticePanel;
        private SocialPanel informationPanel;
        private string loginPlayerId;
        private Func<CancellationToken, Task<string>> socialBearer;
        private bool openedHome;
        private CharacterArtBinding<Sprite> headerAvatar;
        private Sprite headerSprite;

        private async Task OpenHomeWithProfileAsync(BindingScope scope)
        {
            await home.OpenAsync(scope);
            if (openedHome || profileSession.Self == null)
                _ = OptionalSocial(() => profileSession.ReadAsync(null,scope.Token));
            bool firstHome = !openedHome;
            openedHome = true;
            ObserveSocial(OpenAttendanceAsync(scope.Token, automatic: true, includeMerurin: firstHome));
        }

        // 绑定当前登录的社交服务。bearer 为 Func<CancellationToken,Task<string>> 登录凭据提供器，
        // account 为 GameAccountSession 当前账号，返回 void，退出登录时统一释放。
        private void InstallSocial(Func<CancellationToken, Task<string>> bearer, GameAccountSession account)
        {
            views.Register<ProfileView>();
            views.Register<FriendWindow>();
            views.Register<ChatView>();
            views.Register<HeroInformation>();
            views.Register<ArtifactInformation>();
            views.Register<FeatureNotice>();
            views.Register<RankUp>();
            views.Register<MerurinAttendance>();
            views.Register<RookieCalendar>();
            loginPlayerId = account?.PlayerId;
            socialBearer = bearer;
            var socialApi = new PlayerProfileApi(endpoint, bearer);
            profileSession = new PlayerProfileSession(socialApi);
            friends = new FriendSession(socialApi);
            var channelApi = new ChannelChatApi(endpoint, bearer);
            channelApi.FriendsInvalidated += friends.Invalidate;
            lifetime.Add(() => channelApi.FriendsInvalidated -= friends.Invalidate);
            chatSession = new ChannelChatSession(channelApi, token, () => loginPlayerId);
            chatNotices = new ChatNoticeHost(views, assets, lifetime, () => chatPanel?.IsOpen == true || room.IsReadingPublicChat)
            { RewardNameAsync=ResolveRewardNameAsync };
            chatSession.MessageReceived += chatNotices.Receive;
            lifetime.Add(() => chatSession.MessageReceived -= chatNotices.Receive);
            lifetime.Add(() => roomNotices?.Dispose());
            room.ConfigurePublicChannel(OpenRoomChannelAsync, (badge, scope) => ChatEntry.BindUnread(badge, chatSession, scope));
            lifetime.Add(profileSession.Dispose);
            lifetime.Add(friends.Dispose);
            lifetime.Add(chatSession.Dispose);
            profileSession.Changed += ApplyProfileHeader;
            lifetime.Add(() =>
            {
                profileSession.Changed -= ApplyProfileHeader;
                informationPanel?.Dispose();
                noticePanel?.Dispose();
                profilePanel?.Dispose();
                chatPanel?.Dispose();
            });
            home.ConfigureNavigation(ct => OpenPlayerProfileAsync(null, ct), OpenSummon, OpenUnavailableAsync);
            home.OpenAttendance = ct => OpenAttendanceAsync(ct, automatic: false);
            home.ApplyPlayerHeader(account?.DisplayName, null);
            headerAvatar = new CharacterArtBinding<Sprite>(lifetime, image =>
            {
                headerSprite = image;
                var data = profileSession.Self;
                home.ApplyPlayerHeader(data?.displayName ?? account?.DisplayName, image,
                    rank: data?.rank?.available == true ? data.rank.value : (int?)null, experience: data?.rank?.Progress);
            }, error => Debug.LogWarning("Header avatar: " + error.GetType().Name));
            BindHeaderAvatar(account?.AvatarId);
        }

        private void BindHeaderAvatar(string id)
        {
            if (string.IsNullOrEmpty(id)) { headerAvatar?.Clear(); return; }
            _ = headerAvatar.BindAsync(id, async scope =>
            {
                var art = await pages.CharacterArt.Get();
                var images = await art.AcquireThumbnailsAsync(new[] { id }, scope);
                images.BeforeRelease(() => { if (headerAvatar.IsCurrent(scope)) headerAvatar.Clear(); });
                return images.Get(id);
            });
        }

        private void StartRoomNotices(string id)
        {
            if(noticeRoomId==id)return;
            roomNotices?.Dispose();roomNotices=null;noticeRoomId=id;
            if(string.IsNullOrEmpty(id))return;
            roomNotices=new AstralOath.Client.Arena.RoomNoticeFeed((after,wait,ct)=>api.ReadMessagesAsync(id,after,ct,wait),message=>
            {
                if(room.IsReadingRoomChat||chatSession.Preferences?.notifications?.generalChat==false)return;
                chatNotices.Receive(new ChatMessage{id=message.id.ToString(),kind=message.kind,text=message.text,stickerId=message.stickerId,
                    player=new ChatSender{id=message.player.id,displayName=message.player.displayName,avatarId=message.player.avatarId}});
            },()=>loginPlayerId,token);
            _=roomNotices.ObserveAsync();
        }

        private void ApplyProfileHeader(PlayerProfileData data)
        {
            if (token.IsCancellationRequested || data == null) return;
            loginPlayerId = data.playerId;
            home.ApplyPlayerHeader(data.displayName, headerSprite, rank:
                data.rank?.available == true ? data.rank.value : (int?)null, experience: data.rank?.Progress);
            BindHeaderAvatar(data.avatarId);
        }

        // signal 为本次登录独占的返回信号，返回 void。只响应服务端明确给出的换端原因。
        private void WatchSession(LoginReturn signal)
        {
            bool showing = false;
            void Fault(string code)
            {
                if (code != "session_replaced" || showing || lifetime.Token.IsCancellationRequested) return;
                showing = true;
                chatNotices?.Clear();
                ObserveSocial(ShowReplacementAsync(signal));
            }
            chatSession.Faulted += Fault;
            lifetime.Add(() => chatSession.Faulted -= Fault);
        }

        // signal 为 LoginReturn，返回 Task。登录级画布独立于战斗期间暂停的大厅，遮罩保持到账号关闭。
        private async Task ShowReplacementAsync(LoginReturn signal)
        {
            var scope = new BindingScope(lifetime.Token);
            scope.Add(lifetime.Add(scope.Dispose));
            var layer = new GameObject("SessionNoticeLayer", typeof(RectTransform), typeof(Canvas),
                typeof(UnityEngine.UI.CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster), typeof(UnityEngine.UI.Image));
            UnityEngine.Object.DontDestroyOnLoad(layer);
            scope.Add(() => { if (layer) { layer.SetActive(false); UnityEngine.Object.Destroy(layer); } });
            var canvas = layer.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;
            var scaler = layer.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920,1080);
            scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand;
            layer.GetComponent<UnityEngine.UI.Image>().color = Color.clear;
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
            try
            {
                var view = await views.CreateAsync<FeatureNotice>(assets, layer.transform, scope);
                scope.Token.ThrowIfCancellationRequested();
                new FeatureNoticeBinder(view).Open(scope, SocialLabels.Text("session.title"),
                    SocialLabels.Text("session.replaced"), SocialLabels.Text("session.confirm"), signal.Confirm);
            }
            catch (OperationCanceledException) when (scope.Token.IsCancellationRequested) { }
            catch (Exception error)
            {
                Debug.LogError("Session notice could not open: " + error.GetType().Name);
                if (!scope.Token.IsCancellationRequested) signal.Confirm();
            }
        }

        private async Task PrepareSocialAsync()
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            await Task.WhenAll(OptionalSocial(() => profileSession.ReadAsync(null, deadline.Token)), PrepareChat());
            if (!token.IsCancellationRequested)
            {
                ApplyProfileHeader(profileSession.Self);
                _ = chatSession.ObserveAsync(token);
            }

            async Task PrepareChat()
            {
                await OptionalSocial(() => chatSession.RefreshPreferencesAsync(deadline.Token));
                await OptionalSocial(() => chatSession.JoinAsync(chatSession.Preferences?.favoriteChannel ?? 1, deadline.Token));
            }
        }

        private async Task OptionalSocial(Func<Task> operation)
        {
            try { await operation(); }
            catch (OperationCanceledException) { }
            catch (Exception error) when (!token.IsCancellationRequested)
            { Debug.LogWarning("Social preparation: " + error.GetType().Name); }
        }

        private async Task OpenPlayerProfileAsync(string playerId, CancellationToken owner)
        {
            if (profilePanel?.IsOpen == true) return;
            var panel = ChatLayer(180, owner);
            profilePanel = panel;
            await panel.OpenAsync(async scope =>
            {
                var view = await panel.CreateViewAsync<ProfileView>(views, assets, scope);
                var art = await pages.Heroes.Get();
                var characterArt = await pages.CharacterArt.Get();
                scope.Token.ThrowIfCancellationRequested();
                var binder = new PlayerProfileBinder(view, scope, profileSession, panel.Close,
                    key => ObserveSocial(OpenUnavailableAsync(key, scope.Token)), art, characterArt,
                    realmName: SocialLabels.Realm);
                binder.FriendAction=(player,kind,ct)=>ProfileFriendAsync(view.Map,scope,player,kind,ct);
                await binder.OpenAsync(playerId, scope.Token);
            });
        }

        // order 为大厅层级，owner 为窗口生命周期，fade 控制淡入。返回与当前聊天同画布的子窗口。
        private SocialPanel ChatLayer(int order, CancellationToken owner, bool fade = true)
        {
            var root = chatPanel?.IsOpen == true ? chatPanel.Parent.parent : parent;
            return new SocialPanel(root, root == parent ? order : 31000 + order, owner, fade);
        }

        // owner 为大厅生命周期。返回聊天打开任务，大厅导航无需等待关闭。
        private Task OpenChatAsync(CancellationToken owner) => OpenChannelAsync(null, owner);

        // battleRoot 为可选战斗画布，owner 为入口生命周期。战斗中等待窗口关闭才交还操作权。
        private async Task OpenChannelAsync(Transform battleRoot, CancellationToken owner)
        {
            if (chatPanel?.IsOpen == true) return;
            chatNotices?.Clear();
            var closed = battleRoot ? new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously) : null;
            var panel = new SocialPanel(battleRoot ? battleRoot : parent, battleRoot ? 31160 : 160, owner);
            if (battleRoot) panel.Parent.GetComponent<CanvasGroup>().ignoreParentGroups = true;
            chatPanel = panel;
            await panel.OpenAsync(async scope =>
            {
                if (closed != null) scope.Add(() => closed.TrySetResult(true));
                var view = await panel.CreateViewAsync<ChatView>(views, assets, scope);
                await Task.WhenAll(pages.Heroes.Get(),pages.Artifacts.Get(),pages.CharacterArt.Get());
                scope.Token.ThrowIfCancellationRequested();
                var binder = new ChannelChatBinder(view, scope, chatSession, panel.Close,
                    key => ObserveSocial(OpenUnavailableAsync(key, scope.Token)),
                    id => ObserveSocial(OpenPlayerProfileAsync(id, scope.Token)),
                    () => loginPlayerId, characterArt: pages.CharacterArt.Loaded);
                ConfigureRewardLinks(binder,scope);
                await binder.OpenAsync(scope.Token);
            });
            if (closed != null) await closed.Task;
        }

        private async Task OpenRoomChannelAsync(BindingScope scope, RectTransform host)
        {
            var view = await views.CreateAsync<ChatView>(assets, host, scope);
            await Task.WhenAll(pages.Heroes.Get(),pages.Artifacts.Get(),pages.CharacterArt.Get());
            scope.Token.ThrowIfCancellationRequested();
            var binder = new ChannelChatBinder(view, scope, chatSession, null,
                key => ObserveSocial(OpenUnavailableAsync(key, scope.Token)),
                id => ObserveSocial(OpenPlayerProfileAsync(id, scope.Token)),
                () => loginPlayerId, embedded: true, characterArt: pages.CharacterArt.Loaded);
            ConfigureRewardLinks(binder,scope);
            await binder.OpenAsync(scope.Token);
        }

        // 按需加载对应图鉴。kind、id 为 string 奖励类型和模板 ID，返回 Task<string> 为当前语言的物品名。
        private async Task<string> ResolveRewardNameAsync(string kind, string id)
        {
            if(kind=="hero5")await pages.Heroes.Get();
            else await pages.Artifacts.Get();
            lifetime.Token.ThrowIfCancellationRequested();
            return RewardTitle(kind,id);
        }

        // 在已加载图鉴查名。kind、id 为 string 奖励类型和模板 ID，返回 string 显示名，未登记返回 null。
        private string RewardTitle(string kind,string id) => kind=="hero5"
            ? pages.Heroes.Loaded?.heroes.FirstOrDefault(h=>h.id==id)?.name
            : pages.Artifacts.Loaded?.Find(id)?.template.Name;

        // 绑定频道图鉴。binder 为 ChannelChatBinder，scope 为 BindingScope 当前窗口作用域，返回 void。
        private void ConfigureRewardLinks(ChannelChatBinder binder,BindingScope scope)
        {
            binder.RewardIcon=(kind,id)=>kind=="hero5"?null:pages.Artifacts.Loaded?.Find(id)?.combatIcon;
            binder.RewardName=RewardTitle;
            binder.RewardSelected=(kind,id)=>ObserveSocial(OpenCatalogInformationAsync(kind=="hero5",id,scope.Token));
        }

        // showHero 选择英雄或神器，id 为模板，owner 负责取消，heroLevel、heroStars、awakenings 是实例面板显示值。
        // showArtifactMaximum 控制神器最高性能预览，heroInstanceId 非空时按本人实例查询已强化技能。
        // infoRoot 为可选的副本浮层，未指定时沿用大厅画布。返回 Task 表示页面打开完成。
        private async Task OpenCatalogInformationAsync(bool showHero,string id,CancellationToken owner,int heroLevel=1,int heroStars=0,int awakenings=0,bool showArtifactMaximum=false,string heroInstanceId=null, Transform infoRoot=null)
        {
            if(informationPanel?.IsOpen==true) return;
            var panel = infoRoot ? new SocialPanel(infoRoot, 220, owner) : ChatLayer(185, owner);
            informationPanel=panel;
            await panel.OpenAsync(async scope=>
            {
                if(showHero)
                {
                    var art=await pages.Heroes.Get();
                    var hero=art.heroes.FirstOrDefault(item=>item.id==id);
                    if(hero==null) throw new InvalidOperationException("Unknown hero template.");
                    var view=panel.CreateViewAsync<HeroInformation>(views,assets,scope);
                    var characterArt=pages.CharacterArt.Get();
                    var growth=string.IsNullOrEmpty(heroInstanceId)
                        ?Task.FromResult<HeroGrowthState>(null)
                        :heroInventory.FetchGrowthAsync(heroInstanceId,scope.Token);
                    await Task.WhenAll(view,characterArt,growth);
                    scope.Token.ThrowIfCancellationRequested();
                    var state=await growth;
                    if(state!=null && (state.instanceId!=heroInstanceId || state.heroId!=id)) state=null;
                    bool self=state?.imprintSelf==true && state.imprintRank>0;
                    Sprite focus=null;
                    if(self)
                    {
                        var inventory=await pages.Inventory.Get();
                        scope.Token.ThrowIfCancellationRequested();
                        focus=inventory.Root.GetComponent<BindingMap>().Require<BindingMap>("growth").Require<UnityEngine.UI.Image>("focusMark").sprite;
                    }
                    new HeroInformationBinder(await view,hero,await characterArt,locale,scope,panel.Close,heroLevel,heroStars,awakenings,
                        state?.skills,state?.imprintRank??0,self,focus);
                }
                else
                {
                    var art=await pages.Artifacts.Get();
                    var item=art.Find(id)??throw new InvalidOperationException("Unknown summon artifact template.");
                    var view=await panel.CreateViewAsync<ArtifactInformation>(views,assets,scope);
                    scope.Token.ThrowIfCancellationRequested();
                    new ArtifactInformationBinder(view,item,locale,scope,panel.Close,showArtifactMaximum);
                }
            });
        }

        private Task OpenUnavailableAsync(string key, CancellationToken owner) =>
            ShowFeatureNoticeAsync(SocialLabels.Title(key),SocialLabels.Text("unavailable"),owner);

        [Serializable, UnityEngine.Scripting.Preserve]
        private sealed class RankUpReceipt
        {
            public int previousRank, currentRank, previousCap, currentCap, energyCredit;

            internal bool IsValid => previousRank > 0 && currentRank > previousRank &&
                previousCap > 0 && currentCap > 0 && energyCredit >= 0;
        }

        private async Task RefreshRankNoticeAsync(string battleId, ProfileRank previous, long? previousCap)
        {
            if (token.IsCancellationRequested) return;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            var account = RefreshRankAccountAsync(deadline.Token);
            RankUpReceipt receipt = null;
            bool legacy = false;
            try
            {
                receipt = await ReadFeature<RankUpReceipt>("/api/arena/tower/battles/" + Uri.EscapeDataString(battleId) + "/rank-up",
                    null, deadline.Token);
            }
            catch (System.IO.IOException error) when (error.Message == "rank_up_not_found") { }
            catch (System.IO.IOException error) when (error.Message == "request_failed") { legacy = true; }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                Debug.LogWarning("Account rank receipt: " + error.GetType().Name);
            }

            await account;
            if (token.IsCancellationRequested) return;
            if (receipt?.IsValid == true)
            {
                await ShowRankNoticeAsync(receipt.currentRank, receipt.energyCredit, receipt.previousCap, receipt.currentCap);
                return;
            }
            var current = profileSession.Self?.rank;
            if (legacy && previous?.available == true && current?.available == true && current.value > previous.value)
                await ShowRankNoticeAsync(current.value, null, previousCap, mailSession?.Summary?.energy?.naturalCap);
        }

        private async Task RefreshRankAccountAsync(CancellationToken request)
        {
            try { await Task.WhenAll(profileSession.ReadAsync(null, request), RefreshAccountWalletAsync(request)); }
            catch (OperationCanceledException) { }
            catch (Exception error) { Debug.LogWarning("Account rank refresh: " + error.GetType().Name); }
        }

        private async Task ShowRankNoticeAsync(int rank, int? credit, long? previousCap, long? currentCap)
        {
            var panel = new SocialPanel(parent, 220, token, fadePortal:false);
            noticePanel = panel;
            await panel.OpenAsync(async scope =>
            {
                var view = await panel.CreateViewAsync<RankUp>(views, assets, scope);
                var art = await assets.LoadAsync<RankUpArt>(RankUpArt.Address, scope);
                scope.Token.ThrowIfCancellationRequested();
                new RankUpBinder(view).Open(scope, rank, credit, art, async () =>
                {
                    panel.Dispose();
                    if (previousCap.HasValue && currentCap.HasValue && currentCap.Value > previousCap.Value && !token.IsCancellationRequested)
                        await ShowRankCapNoticeAsync(previousCap.Value, currentCap.Value);
                });
            });
        }

        private async Task ShowRankCapNoticeAsync(long previous, long current)
        {
            var panel = new SocialPanel(parent, 220, token, fadePortal:false);
            noticePanel = panel;
            await panel.OpenAsync(async scope =>
            {
                var view = await panel.CreateViewAsync<FeatureNotice>(views, assets, scope);
                scope.Token.ThrowIfCancellationRequested();
                new FeatureNoticeBinder(view).OpenRankCap(scope,previous,current,panel.Dispose);
            });
        }

        private async Task ShowFeatureNoticeAsync(string title, string message, CancellationToken owner)
        {
            if (noticePanel?.IsOpen == true) return;
            var panel = ChatLayer(220, owner, fade:false);
            noticePanel = panel;
            await panel.OpenAsync(async scope =>
            {
                var view = await views.CreateAsync<FeatureNotice>(assets, panel.Parent, scope);
                scope.Token.ThrowIfCancellationRequested();
                new FeatureNoticeBinder(view).Open(scope, title, message, SocialLabels.Text("dismiss"), panel.Dispose);
            });
        }

        private static async void ObserveSocial(Task operation)
        {
            try { await operation; }
            catch (OperationCanceledException) { }
            catch (Exception error) { Debug.LogWarning("Social window: " + error.GetType().Name); }
        }

        // Cached header entries keep a page-owned listener while the More drawer is hidden.
        private void BindChatEntries(BindingMap[] entries, BindingScope scope, HashSet<BindingMap> bound, bool pageHeaders = true)
        {
            if (chatSession == null) return;
            foreach (var map in entries)
            {
                if (map.name != global::AstralOath.Client.Core.NodeLabel.Format("ChatEntry") || (pageHeaders && mailPortal && map.transform.IsChildOf(mailPortal.transform)) || !bound.Add(map)) continue;
                var button = map.Require<GameButton>("button");
                chatNotices?.Bind(map, scope);
                ChatEntry.BindUnread(map.Require<BindingMap>("unreadBadge"), chatSession, scope);
                bool opening = false;
                async void Click()
                {
                    if (opening || scope.Token.IsCancellationRequested) return;
                    opening = true;
                    try { await OpenChatAsync(scope.Token); }
                    catch (OperationCanceledException) { }
                    catch (Exception error) { Debug.LogWarning("Chat entry: " + error.GetType().Name); }
                    finally { opening = false; }
                }
                button.onClick.AddListener(Click);
                scope.Add(() => { if (button) button.onClick.RemoveListener(Click); });
            }
        }
    }

    internal static class SocialLabels
    {
        private static readonly Dictionary<string, string> Zh = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["session.title"] = "登录提示", ["session.confirm"] = "点击返回登录页面",
            ["session.replaced"] = "您的账号已在其他设备上登录。",
            ["unavailable"] = "功能尚未完成。", ["dismiss"] = "点击关闭", ["feature"] = "功能尚未完成",
            ["realm.undying-memory"] = "不凋零回忆", ["realm"] = "区服", ["chat.guild"] = "骑士团",
            ["chat.guildNotifications"] = "骑士团通知", ["chat.notices"] = "聊天通知",
            ["rank.up.energy"] = "账号Rank提升，已恢复{0}点行动力。",
            ["rank.up.continue"] = "请继续您的旅程吧！",
            ["rank.up.cap"] = "升级！",
            ["rank.up.cap.body"] = "账号升等，行动力上限已提升。",
        };
        internal static string Text(string key) => Zh.TryGetValue(key ?? "", out var text) ? text : Zh["feature"];
        internal static string Realm(string id) => Zh.TryGetValue("realm." + id, out var name) ? name : Text("realm");
        internal static string Title(string key)
        {
            if (key != null && key.StartsWith(HomeFeatureLabels.Prefix, StringComparison.Ordinal)) return HomeFeatureLabels.Text(key);
            if (key != null && key.StartsWith("profile.", StringComparison.Ordinal)) return PlayerProfileLabels.Text(key.Substring(8));
            return Text(key);
        }
    }
}
