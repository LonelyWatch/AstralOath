using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.BattleScene;
using AstralOath.Client.CharacterPresentation;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    public sealed class ArenaRoomBinder
    {
        private readonly ArenaRoom view;
        private readonly ILocaleService locale;
        private readonly ArenaApi api;
        private readonly Func<Task> goBack;
        private readonly Func<ArenaDraftState, Task> openDraft;
        private readonly Func<SpectatorSession, Task> openSpectator;
        private readonly WindowCoordinator windows;
        private readonly GameToastBinder toast;
        private const int ChatHistoryLimit = 100;
        private const string StickerWindow = "arena/stickers";
        private const string PrebanWindow = "arena/room-preban";
        private const string ProtectionWindow = "arena/room-protection";
        private const string EditWindow = "arena/room-settings";
        private readonly ArenaCreateRoomBinder editor;
        private readonly Func<CancellationToken, Task> openAudio;
        public Func<Task<CharacterUiArt>> LoadCharacterArt { private get; set; }
        private static readonly Color InactivePickColor = new Color32(150, 153, 157, 255);
        private static readonly Color SelectedChoiceColor = new Color32(20, 21, 23, 255);
        private static readonly Color UnselectedChoiceColor = new Color32(149, 149, 149, 255);
        private readonly Dictionary<string, Sprite> stickers = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private static readonly Color SelfNameColor = new Color32(137, 201, 62, 255);
        private readonly SortedList<long, MessageRow> messages = new SortedList<long, MessageRow>();

        // One binding per visible identity. The two arena seats borrow the roster
        // pictures so a swap never clears and refetches both thumbnails.
        internal sealed class Portrait : IDisposable
        {
            private readonly BindingMap avatar;
            private readonly Image image;
            private readonly Func<Task<CharacterUiArt>> load;
            private readonly CharacterArtBinding<Sprite> binding;
            internal Sprite Value => image.sprite;

            internal Portrait(BindingMap avatar, BindingScope owner, Func<Task<CharacterUiArt>> load,
                Action<Sprite> changed = null)
            {
                this.avatar = avatar;
                this.load = load;
                image = avatar.Require<Image>("portrait");
                if (load == null) return;
                binding = new CharacterArtBinding<Sprite>(owner, value =>
                {
                    if (image) { image.sprite = value; image.enabled = value; }
                    changed?.Invoke(value);
                }, error => Debug.LogWarning("Arena portrait: " + error.GetType().Name));
            }

            internal void Show(ArenaPlayer player, bool host)
            {
                ArenaArt.SetAvatar(avatar, player, host);
                if (binding == null) return;
                string id = player?.avatarId;
                if (string.IsNullOrEmpty(id))
                {
                    binding.Clear();
                    image.sprite = null;
                    image.enabled = false;
                    return;
                }
                _ = binding.BindAsync(id, async request =>
                {
                    var art = await load();
                    request.Token.ThrowIfCancellationRequested();
                    var lease = await art.AcquireThumbnailsAsync(new[] {id}, request);
                    lease.BeforeRelease(() => { if (binding.IsCurrent(request)) binding.Clear(); });
                    return lease.Get(id);
                });
            }

            public void Dispose() => binding?.Dispose();
        }

        private sealed class Member
        {
            internal BindingMap Map;
            internal BindingScope Scope;
            internal Portrait Portrait;
            internal GameObject Add;
        }

        private sealed class MessageRow
        {
            internal RectTransform Root { get; }
            internal GameText Age { get; }
            internal DateTimeOffset? CreatedAt { get; }
            internal Portrait Portrait;

            internal MessageRow(RectTransform root, GameText age, DateTimeOffset? createdAt)
            {
                Root = root;
                Age = age;
                CreatedAt = createdAt;
            }
        }
        private BindingScope screen;
        private UIPanelBase.Panels panels;
        private ArenaRoomState state;
        private ArenaPlayer left, right;
        private string selected;
        private readonly Dictionary<string, Member> roster = new Dictionary<string, Member>();
        private long cursor;
        private string roomError, actionError;
        private bool leaving, sending, starting, transitioning, savingSettings;
        private int settingsRevision;
        private TaskCompletionSource<bool> saved;
        private Func<BindingScope, RectTransform, Task> openPublicChannel;
        private Action<BindingMap, BindingScope> bindUnread;
        private WindowCoordinator publicChannelWindows;
        public bool IsReadingRoomChat => view.Root && view.Root.activeInHierarchy && view.RoomChatContents.activeInHierarchy;
        public bool IsReadingPublicChat => view.Root && view.Root.activeInHierarchy && view.PublicChannelHost.gameObject.activeInHierarchy;

        public void ConfigurePublicChannel(Func<BindingScope, RectTransform, Task> open, Action<BindingMap, BindingScope> unread)
        { openPublicChannel = open; bindUnread = unread; }

        public ArenaRoomBinder(ArenaRoom view, ILocaleService locale, ArenaApi api, WindowCoordinator windows, Func<Task> goBack,
            Func<ArenaDraftState, Task> openDraft = null, Func<SpectatorSession, Task> openSpectator = null,
            ArenaCreateRoom editView = null, Func<CancellationToken, Task> openAudio = null)
        {
            this.view = view;
            this.locale = locale;
            this.api = api;
            this.goBack = goBack;
            this.openDraft = openDraft;
            this.openSpectator = openSpectator;
            this.windows = windows;
            this.openAudio = openAudio;
            toast = new GameToastBinder(GameToast.ForInstance(view.Toast));
            if (editView != null)
                editor = new ArenaCreateRoomBinder(editView, locale, SaveRoomAsync, () => windows.CloseOverlay(EditWindow), toast);
            foreach (var picker in new[] { view.EmojiPicker, view.PrebanPicker, view.ProtectionPicker })
                picker.GetComponent<BindingMap>().Require<GameButton>("dismiss").KeepBrightnessOnPress = true;
            var choices = view.EmojiPicker.GetComponent<BindingMap>().Require<ScrollRect>("choices");
            foreach (var choice in choices.content.GetComponentsInChildren<GameButton>(true))
                stickers.Add(AstralOath.Client.Core.NodeLabel.Original(choice.name), choice.GetComponent<BindingMap>().Require<Image>("art").sprite);
        }

        public Task OpenAsync(ArenaRoomState initial, BindingScope owner)
        {
            screen = owner;
            panels = new UIPanelBase.Panels(owner.Token);
            view.Show();
            owner.Add(Close);
            ShowStatus();
            view.Message.SetTextWithoutNotify("");
            Render(initial);
            BindRoomTools(owner);
            view.Leave.Bind(screen, LeaveAsync);
            var start = view.Start;
            start.onClick.AddListener(StartClick);
            screen.Add(() => { if (start) start.onClick.RemoveListener(StartClick); });
            Listen(view.PrebanCount, OpenPrebanPicker);
            Listen(view.BanProtection, OpenProtectionPicker);
            Listen(view.FirstPick, () => ChangeFirstPick(view.FirstPick, "host"));
            Listen(view.GuestFirstPick, () => ChangeFirstPick(view.GuestFirstPick, "guest"));
            ShowArenaChat();
            Listen(view.ChannelTab, () => _ = ShowPublicChannelAsync());
            Listen(view.ArenaTab, ShowArenaChat);
            bindUnread?.Invoke(view.ChannelUnreadBadge, owner);
            // Both controls are hidden when viewing the public tab. Their bindings belong to the room.
            view.Send.BindBack(screen, () => SendAsync(owner.Token));
            view.Emoji.BindForWindow(screen, ToggleStickerPicker);
            _ = WatchRoomAsync(initial.room.id, screen.Token);
            return Task.CompletedTask;
        }

        private void BindRoomTools(BindingScope owner)
        {
            Listen(view.LeftSeat, () => SeatClicked(true));
            Listen(view.RightSeat, () => SeatClicked(false));
            Listen(view.SeatDismiss, () => SelectMember(null));
            Listen(view.Info, () => toast.Show(locale.Resolve("arena.draft.room_help"), owner));
            Listen(view.OpeningRule, () => toast.Show(locale.Resolve("arena.draft.room_opening"), owner));
            Listen(view.Invite, () =>
            {
                GUIUtility.systemCopyBuffer = state.room.name;
                toast.Show(locale.Resolve("arena.draft.room_invite"), owner);
            });
            view.Music.gameObject.SetActive(openAudio != null);
            if (openAudio != null) view.Music.Bind(owner, openAudio);
            view.Settings.gameObject.SetActive(editor != null);
            if (editor != null) Listen(view.Settings, () =>
            {
                if (!CanUseRoom) return;
                if (!IsDraftHost) { toast.Show(locale.Resolve("arena.error.room_settings_host_only"), owner); return; }
                SelectMember(null);
                windows.ShowOverlay(EditWindow, overlay => editor.Open(overlay, panels, state.room));
            });

            // Follow the existing RoomLayout row on a change in safe-area dimensions.
            var tools = view.Tools;
            var board = (RectTransform)tools.parent;
            var info = (RectTransform)view.Info.transform;
            var opening = (RectTransform)view.OpeningRule.transform;
            Vector2 last = Vector2.zero;
            void Arrange()
            {
                if (!board || !board.gameObject.activeInHierarchy || last == board.rect.size) return;
                var size = board.rect.size;
                if (size.x <= 0 || size.y <= 0) return;
                last = size;
                float height = size.y * 51 / 720;
                float centerY = size.y * (.5f - 100.5f / 720);
                float unit = size.x / (1280 * .604f);
                tools.sizeDelta = new Vector2(174 * unit, height);
                tools.anchoredPosition = new Vector2(-106 * unit, centerY);
                opening.sizeDelta = new Vector2(100 * unit, height);
                opening.anchoredPosition = new Vector2(size.x * .037f - 54 * unit, centerY);
                info.sizeDelta = new Vector2(52 * unit, height);
                info.anchoredPosition = new Vector2(-size.x * .476f + info.sizeDelta.x * .5f, centerY);
                // Both the avatar and the lower vacancy ring are valid seat targets.
                foreach (bool isLeft in new[] {true,false})
                {
                    var area = (RectTransform)(isLeft ? view.LeftSeat : view.RightSeat).transform;
                    area.sizeDelta = new Vector2(.242f * size.x, .32f * size.y);
                    area.anchoredPosition = new Vector2(0, .057f * size.y);
                    PlaceSeatIcons(isLeft);
                }
            }
            Canvas.willRenderCanvases += Arrange;
            owner.Add(() => Canvas.willRenderCanvases -= Arrange);
            Arrange();
        }

        private async Task SaveRoomAsync(ArenaCreateRequest edit, CancellationToken token)
        {
            if (!CanUseRoom || !IsDraftHost) return;
            var owner = screen;
            savingSettings = true;
            var completion = saved = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            ++settingsRevision;
            try
            {
                var updated = await api.EditRoomAsync(state.room.id, edit, token);
                token.ThrowIfCancellationRequested();
                Render(updated);
                windows.CloseOverlay(EditWindow);
            }
            finally
            {
                if (owner == screen) { ++settingsRevision; savingSettings = false; }
                completion.TrySetResult(true);
            }
        }

        private void PlaceSeatIcons(bool isLeft)
        {
            var ring = (isLeft ? view.LeftVacant : view.Vacant).rectTransform;
            var name = (isLeft ? view.HostName : view.GuestName).rectTransform;
            var empty = ring.TransformPoint(ring.rect.center);
            var occupied = name.TransformPoint(name.rect.center);
            view.SeatIcon(isLeft, "Add").transform.position = empty;
            view.SeatIcon(isLeft, "Remove").transform.position = occupied;
            view.SeatIcon(isLeft, "Swap").transform.position = (isLeft ? left : right) == null ? empty : occupied;
        }

        private void SelectMember(string id)
        {
            if (selected != null && roster.TryGetValue(selected, out var previous)) previous.Add.SetActive(false);
            selected = id == selected ? null : id;
            bool onLeft = selected != null && selected == left?.id;
            bool onRight = selected != null && selected == right?.id;
            bool adding = selected != null && !onLeft && !onRight;
            if (adding && roster.TryGetValue(selected, out var button)) button.Add.SetActive(true);
            if (selected != null)
            {
                PlaceSeatIcons(true);
                PlaceSeatIcons(false);
            }
            view.SeatDismiss.gameObject.SetActive(selected != null);
            view.SeatIcon(true, "Remove").SetActive(onLeft);
            view.SeatIcon(false, "Remove").SetActive(onRight);
            view.SeatIcon(true, "Swap").SetActive(onRight || adding && left != null);
            view.SeatIcon(false, "Swap").SetActive(onLeft || adding && right != null);
            view.SeatIcon(true, "Add").SetActive(adding && left == null);
            view.SeatIcon(false, "Add").SetActive(adding && right == null);
        }

        private void SeatClicked(bool targetLeft)
        {
            if (!CanEditDraftSettings) return;
            string current = targetLeft ? left?.id : right?.id;
            if (selected == null) { SelectMember(current); return; }
            string nextLeft = left?.id, nextRight = right?.id;
            if (selected == current)
            {
                if (targetLeft) nextLeft = null;
                else nextRight = null;
            }
            else if (selected == nextLeft || selected == nextRight)
                (nextLeft, nextRight) = (nextRight, nextLeft);
            else if (targetLeft) nextLeft = selected;
            else nextRight = selected;
            _ = SaveDraftSettingAsync(targetLeft ? view.LeftSeat : view.RightSeat,
                (roomId, token) => api.SetSeatsAsync(roomId, nextLeft, nextRight, token));
        }

        private async Task ShowPublicChannelAsync()
        {
            if (screen == null || screen.Token.IsCancellationRequested || publicChannelWindows != null || openPublicChannel == null) return;
            windows.TryCloseOverlay();
            var opening = new WindowCoordinator(screen.Token); publicChannelWindows = opening;
            view.RoomChatContents.SetActive(false); view.PublicChannelHost.gameObject.SetActive(true);
            view.ChannelSelected.enabled = true; view.ArenaSelected.enabled = false;
            try { await opening.ShowPageAsync(scope => openPublicChannel(scope, view.PublicChannelHost)); }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (ReferenceEquals(publicChannelWindows, opening)) ShowArenaChat();
                Debug.LogWarning("Public channel window: " + error.GetType().Name);
            }
        }

        private void ShowArenaChat()
        {
            var previous = publicChannelWindows; publicChannelWindows = null; previous?.Dispose();
            view.PublicChannelHost.gameObject.SetActive(false); view.RoomChatContents.SetActive(true);
            view.ChannelSelected.enabled = false; view.ArenaSelected.enabled = true;
        }

        private async Task WatchRoomAsync(string id, CancellationToken token)
        {
            var sinceSync = new System.Diagnostics.Stopwatch();
            int retrySeconds = 1;
            try
            {
                // Joining a running match cannot depend on the events stream, its
                // first sync, or the room chat backlog. The next sync closes the
                // gap between this read and subscription. Only the server assigns seats.
                if (openSpectator != null && !IsSeated)
                {
                    await Task.Yield();
                    token.ThrowIfCancellationRequested();
                    try { await EnterMatchAsync(id, token); }
                    catch (ArenaRequestException error)
                    {
                        token.ThrowIfCancellationRequested();
                        if (IsRoomClosed(error)) { await ReturnToDirectoryAsync(); return; }
                        roomError = ArenaError.Text(locale, error);
                        ShowStatus();
                    }
                }
                while (!token.IsCancellationRequested)
                {
                    var connected = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        await api.WatchRoomEventsAsync(id, Receive, token);
                    }
                    catch (ArenaRequestException error)
                    {
                        token.ThrowIfCancellationRequested();
                        if (IsRoomClosed(error)) { await ReturnToDirectoryAsync(); return; }
                        // A subscription can fail while ordinary reads still work (including older servers).
                        if (!sinceSync.IsRunning || sinceSync.Elapsed.TotalSeconds >= 30)
                        {
                            sinceSync.Restart();
                            try { await Receive("sync"); }
                            catch (ArenaRequestException snapshotError)
                            {
                                token.ThrowIfCancellationRequested();
                                if (IsRoomClosed(snapshotError)) { await ReturnToDirectoryAsync(); return; }
                                roomError = ArenaError.Text(locale, snapshotError);
                                ShowStatus();
                            }
                        }
                    }
                    if (connected.Elapsed.TotalSeconds >= 30) retrySeconds = 1;
                    await Task.Delay(TimeSpan.FromSeconds(retrySeconds), token);
                    retrySeconds = Math.Min(15, retrySeconds * 2);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { Debug.LogException(error); }

            async Task Receive(string kind)
            {
                token.ThrowIfCancellationRequested();
                bool sync = kind == "sync" || sinceSync.Elapsed.TotalMinutes >= 2;
                if (sync || kind == "room")
                {
                    // A room notification may carry a join or leave committed after
                    // the save. Read it again once the older response is settled.
                    while (true)
                    {
                        int revision = settingsRevision;
                        var current = await api.GetAsync(id, token);
                        token.ThrowIfCancellationRequested();
                        if (revision == settingsRevision && !savingSettings) { Render(current); break; }
                        if (savingSettings) await saved.Task;
                        token.ThrowIfCancellationRequested();
                    }
                }
                if (sync || kind == "room" || kind == "heartbeat" && openSpectator != null && !IsSeated)
                {
                    await EnterMatchAsync(id, token);
                    token.ThrowIfCancellationRequested();
                }
                if (sync || kind == "heartbeat") RefreshMessageAges();
                if (sync || kind == "chat")
                {
                    ArenaMessage[] incoming;
                    do
                    {
                        incoming = await api.ReadMessagesAsync(id, cursor, token);
                        token.ThrowIfCancellationRequested();
                        if (incoming.Length == 0) break;
                        AppendMessages(incoming);
                        cursor = incoming[incoming.Length - 1].id;
                    } while (incoming.Length == ChatHistoryLimit);
                }
                token.ThrowIfCancellationRequested();
                if (sync) sinceSync.Restart();
                roomError = null;
                ShowStatus();
            }
        }

        private void Render(ArenaRoomState next)
        {
            var previous = state;
            state = next;
            var members = next.members ?? Array.Empty<ArenaPlayer>();
            var host = next.room.host?.id;
            bool membersChanged = previous == null || previous.room.host?.id != host ||
                previous.members?.Length != members.Length;
            for (int i = 0; !membersChanged && i < members.Length; ++i)
            {
                var old = previous.members[i];
                var member = members[i];
                membersChanged = old.id != member.id || old.displayName != member.displayName || old.avatarId != member.avatarId;
            }
            if (previous == null || previous.room.name != next.room.name) ArenaArt.SetText(view.RoomName, next.room.name);
            if (previous?.room.requiresPassword != next.room.requiresPassword) view.RoomLock.gameObject.SetActive(next.room.requiresPassword);
            if (previous?.room.rule != next.room.rule) view.Rule.text = locale.Resolve("arena.rule." + next.room.rule);
            if (previous?.room.memberCount != next.room.memberCount || previous?.room.capacity != next.room.capacity)
                view.Count.text = $"{next.room.memberCount}/{next.room.capacity}";
            if (previous?.room.allowChat != next.room.allowChat)
            {
                view.Message.interactable = view.Send.interactable = view.Emoji.interactable = next.room.allowChat;
                if (!next.room.allowChat) windows.CloseOverlay(StickerWindow);
            }
            var oldLeft = left;
            var oldRight = right;
            left = next.seats == null ? next.room.host : members.FirstOrDefault(m => m.id == next.seats.left);
            right = next.seats == null ? members.FirstOrDefault(m => m.id != host) : members.FirstOrDefault(m => m.id == next.seats.right);
            bool seatsChanged = oldLeft?.id != left?.id || oldRight?.id != right?.id;
            if (membersChanged || seatsChanged)
            {
                if (membersChanged) RenderMembers(members, host);
                SetPlayerName(view.HostName, left);
                SetPlayerName(view.GuestName, right);
                view.Host.gameObject.SetActive(left != null);
                view.Guest.gameObject.SetActive(right != null);
                ShowSeat(view.Host, left, host);
                ShowSeat(view.Guest, right, host);
                view.LeftVacant.enabled = left == null;
                view.LeftInfo.SetActive(left == null);
                view.Vacant.enabled = right == null;
                view.EmptyInfo.SetActive(right == null);
                if (seatsChanged || !IsDraftHost || selected != null && !roster.ContainsKey(selected))
                    SelectMember(null);
            }
            if (previous?.room.rule != next.room.rule) SelectMember(null);
            RenderDraftSettings();
        }

        private void ShowSeat(BindingMap seat, ArenaPlayer player, string host)
        {
            var portrait = seat.Require<Image>("portrait");
            portrait.sprite = player != null && roster.TryGetValue(player.id, out var member) ? member.Portrait.Value : null;
            ArenaArt.SetAvatar(seat, player, player != null && player.id == host);
        }

        private void RenderMembers(ArenaPlayer[] members, string host)
        {
            foreach (var id in roster.Keys.Where(id => !members.Any(m => m.id == id)).ToArray())
            {
                roster[id].Scope.Dispose();
                roster.Remove(id);
            }
            for (int i = 0; i < members.Length; ++i)
            {
                var player = members[i];
                string id = player.id;
                if (!roster.TryGetValue(id, out var member))
                {
                    var row = UnityEngine.Object.Instantiate(view.MemberRow, view.Members.content, false);
                    var map = row.GetComponent<BindingMap>();
                    var lifetime = new BindingScope(screen.Token);
                    lifetime.Add(() => { if (row) { row.SetActive(false); UnityEngine.Object.Destroy(row); } });
                    var select = map.Require<GameButton>("select");
                    UnityAction action = () => { if (CanEditDraftSettings) SelectMember(id); };
                    select.onClick.AddListener(action);
                    lifetime.Add(() => { if (select) select.onClick.RemoveListener(action); });
                    member = new Member { Map = map, Scope = lifetime, Add = map.Require<GameObject>("add") };
                    member.Portrait = new Portrait(map.Require<BindingMap>("avatar"), lifetime, LoadCharacterArt, value =>
                    {
                        if (screen == null || !view.Root) return;
                        var seat = left?.id == id ? view.Host : right?.id == id ? view.Guest : null;
                        if (!seat) return;
                        var image = seat.Require<Image>("portrait");
                        image.sprite = value;
                        image.enabled = value;
                    });
                    roster.Add(id, member);
                    row.SetActive(true);
                }
                if (member.Map.transform.GetSiblingIndex() != i) member.Map.transform.SetSiblingIndex(i);
                member.Portrait.Show(player, id == host);
                SetPlayerName(member.Map.Require<GameText>("name"), player);
            }
        }

        private bool IsDraftHost => state?.room?.host?.id != null && state.room.host.id == api.Player?.id;

        private bool SupportsReady => state?.supportsDraftReady == true;
        private bool IsSeated => api.Player?.id is string id && (left?.id == id || right?.id == id);
        private bool CanReady => SupportsReady && IsSeated && !IsDraftHost;
        private bool IsReady(string id) => id != null && SupportsReady && state.readyPlayerIds != null &&
            Array.IndexOf(state.readyPlayerIds, id) >= 0;
        private bool ReadyForStart(ArenaPlayer player) => player != null &&
            (!SupportsReady || player.id == state.room.host?.id || IsReady(player.id));
        private bool CanUseRoom => screen != null &&
            !screen.Token.IsCancellationRequested && !savingSettings && !starting && !transitioning && !leaving;
        private static bool SupportsDraft(string rule) => rule == "basic" || rule == "draft";
        private bool CanUseDraftSettings => SupportsDraft(state?.room.rule) && CanUseRoom;
        private bool CanEditDraftSettings => CanUseDraftSettings && IsDraftHost;

        private void RenderDraftSettings()
        {
            var room = state.room;
            bool supported = SupportsDraft(room.rule);
            view.DraftSettings.SetActive(supported);
            view.FirstPick.gameObject.SetActive(supported && left != null);
            view.GuestFirstPick.gameObject.SetActive(supported && right != null);
            view.LeftReady.gameObject.SetActive(supported && IsReady(left?.id));
            view.GuestReady.gameObject.SetActive(supported && IsReady(right?.id));
            view.StartLabel.text = locale.Resolve(supported && CanReady
                ? IsReady(api.Player.id) ? "arena.draft.room_cancel_ready" : "arena.draft.room_ready"
                : "arena.start");
            bool canStart = IsDraftHost && ReadyForStart(left) && ReadyForStart(right);
            view.Start.GetComponent<CanvasGroup>().alpha =
                supported && (canStart || CanReady && left != null && right != null) ? 1f : .55f;
            if (!supported) return;

            // A pending save gates input in the handlers. Changing interactable here
            // would darken unrelated controls and then immediately brighten them again.
            view.FirstPick.interactable = IsDraftHost && left != null;
            view.GuestFirstPick.interactable = IsDraftHost && right != null;
            view.PrebanLabel.text = room.prebanCount.ToString(CultureInfo.InvariantCulture);
            view.ProtectionLabel.text = locale.Resolve(room.banProtection ? "arena.draft.room_on" : "arena.draft.room_off");

            bool hostFirst = room.firstPick == "host";
            bool guestFirst = room.firstPick == "guest";
            view.FirstPickCheck.enabled = hostFirst;
            view.GuestFirstPickCheck.enabled = guestFirst;
            view.FirstPickLabel.color = hostFirst ? SelfNameColor : InactivePickColor;
            view.GuestFirstPickLabel.color = guestFirst ? SelfNameColor : InactivePickColor;
        }

        private void Listen(GameButton button, UnityAction action)
        {
            button.onClick.AddListener(action);
            screen.Add(() => { if (button) button.onClick.RemoveListener(action); });
        }

        private void OpenPrebanPicker()
        {
            if (!CanUseDraftSettings) return;
            ShowDraftPicker(PrebanWindow, view.PrebanPicker, view.PrebanCount, state.room.prebanCount, 4,
                api.SetPrebanCountAsync);
        }

        private void OpenProtectionPicker()
        {
            if (!CanUseDraftSettings) return;
            ShowDraftPicker(ProtectionWindow, view.ProtectionPicker, view.BanProtection,
                state.room.banProtection ? 1 : 0, 2, (id, choice, token) => api.SetBanProtectionAsync(id, choice == 1, token));
        }

        private void ShowDraftPicker(string window, GameObject picker, GameButton source, int selected,
            int choices, Func<string, int, CancellationToken, Task<ArenaRoomState>> save)
        {
            windows.ShowOverlay(window, overlay =>
            {
                panels.OpenScoped(picker,overlay);
                var bindings = picker.GetComponent<BindingMap>();
                bindings.Require<GameButton>("dismiss").Bind(overlay, _ =>
                {
                    windows.CloseOverlay(window);
                    return Task.CompletedTask;
                });
                for (int i = 0; i < choices; i++)
                {
                    int choice = i;
                    string suffix = i.ToString(CultureInfo.InvariantCulture);
                    var button = bindings.Require<GameButton>("choice" + suffix);
                    button.interactable = CanEditDraftSettings;
                    bindings.Require<Image>("selected" + suffix).enabled = choice == selected;
                    bindings.Require<GameText>("choiceLabel" + suffix).color =
                        choice == selected ? SelectedChoiceColor : UnselectedChoiceColor;
                    button.Bind(overlay, _ =>
                    {
                        // Saving belongs to the room, so closing the popup does not cancel it.
                        windows.CloseOverlay(window);
                        return choice == selected ? Task.CompletedTask :
                            SaveDraftSettingAsync(source, (id, token) => save(id, choice, token));
                    });
                }
            });
        }

        private async void ChangeFirstPick(GameButton source, string seat)
        {
            if (!CanEditDraftSettings || state.room.firstPick == seat || (seat == "guest" ? right : left) == null) return;
            await SaveDraftSettingAsync(source, (id, token) => api.SetFirstPickAsync(id, seat, token));
        }

        private async Task SaveDraftSettingAsync(GameButton source,
            Func<string, CancellationToken, Task<ArenaRoomState>> save, bool guestReadiness = false)
        {
            if (!CanUseDraftSettings || (guestReadiness ? !CanReady : !IsDraftHost)) return;
            var owner = screen;
            savingSettings = true;
            var completion = saved = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            ++settingsRevision;
            SelectMember(null);
            try
            {
                var next = await save(state.room.id, owner.Token);
                if (StillOpen())
                {
                    Render(next);
                    actionError = null;
                    ShowStatus();
                }
            }
            catch (OperationCanceledException) when (owner.Token.IsCancellationRequested) { }
            catch (ArenaRequestException error) when (StillOpen())
            {
                toast.Show(error.Code == "draft_host_only" ? locale.Resolve("arena.error.room_settings_host_only") :
                    ArenaError.Text(locale, error), owner);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (StillOpen()) toast.Show(locale.Resolve("arena.error.request_failed"), owner);
            }
            finally
            {
                if (StillOpen())
                {
                    // A GET started while saving can still carry the pre-save settings.
                    ++settingsRevision;
                    savingSettings = false;
                }
                completion.TrySetResult(true);
            }

            bool StillOpen() => screen == owner && !owner.Token.IsCancellationRequested;
        }

        private void SetPlayerName(GameText label, ArenaPlayer player)
        {
            bool isSelf = player != null && player.id == api.Player?.id;
            string name = isSelf ? string.Format(locale.Resolve("arena.player_self"), player.displayName) : player?.displayName;
            ArenaArt.SetText(label, name);
            label.color = isSelf ? SelfNameColor : Color.white;
        }

        private async void StartClick()
        {
            var owner = screen;
            if (owner == null || starting || leaving || savingSettings || transitioning) return;
            if (SupportsDraft(state.room.rule) && CanReady)
            {
                if (left == null || right == null) { toast.Show(locale.Resolve("arena.no_player"), owner); return; }
                bool ready = !IsReady(api.Player.id);
                GameUiFeedback.Play(view.Start, GameUiFeedback.Sound.Confirm);
                await SaveDraftSettingAsync(view.Start, (id, token) => api.SetReadyAsync(id, ready, token), guestReadiness: true);
                return;
            }
            string denial = !SupportsDraft(state.room.rule) || openDraft == null ? "arena.error.draft_rule_unsupported"
                : state.room.host?.id != api.Player?.id ? "arena.error.draft_host_only"
                : left == null || right == null ? "arena.no_player"
                : !ReadyForStart(left) || !ReadyForStart(right) ? "arena.error.draft_guest_not_ready" : null;
            if (denial != null)
            {
                toast.Show(locale.Resolve(denial), owner);
                return;
            }
            starting = true;
            RenderDraftSettings();
            GameUiFeedback.Play(view.Start, GameUiFeedback.Sound.Confirm);
            try
            {
                var draft = await api.StartDraftAsync(state.room.id, owner.Token, requireReady: SupportsReady);
                if (!scopeStillOpen()) return;
                if (draft?.mySide == "spectator")
                {
                    starting = false;
                    if (openSpectator != null) await EnterSpectatorAsync(state.room.id, owner.Token);
                }
                else await EnterDraftAsync(draft);
            }
            catch (OperationCanceledException) when (owner.Token.IsCancellationRequested) { }
            catch (ArenaRequestException error) when (!owner.Token.IsCancellationRequested)
            {
                toast.Show(ArenaError.Text(locale, error), owner);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (scopeStillOpen()) toast.Show(locale.Resolve("arena.error.request_failed"), owner);
            }
            finally
            {
                starting = false;
                if (scopeStillOpen()) RenderDraftSettings();
            }

            bool scopeStillOpen() => screen == owner && !owner.Token.IsCancellationRequested;
        }

        private async Task EnterDraftAsync(ArenaDraftState draft)
        {
            if (draft == null || draft.phase == "cancelled" || transitioning || screen == null || screen.Token.IsCancellationRequested) return;
            var owner = screen;
            transitioning = true;
            RenderDraftSettings();
            windows.CloseOverlay(PrebanWindow);
            windows.CloseOverlay(ProtectionWindow);
            try { await openDraft(draft); }
            finally
            {
                transitioning = false;
                if (screen == owner && !owner.Token.IsCancellationRequested) RenderDraftSettings();
            }
        }

        private async Task EnterMatchAsync(string id, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!SupportsDraft(state.room.rule) || transitioning || starting || leaving) return;
            if (openSpectator != null && !await EnterSpectatorAsync(id, token)) return;
            if (openDraft == null) return;
            ArenaDraftState draft;
            try { draft = await api.DraftAsync(id, token); }
            catch (ArenaRequestException error) when (error.Code == "draft_not_seated") { return; }
            token.ThrowIfCancellationRequested();
            if (draft != null) await EnterDraftAsync(draft);
        }

        private async Task<bool> EnterSpectatorAsync(string id, CancellationToken token)
        {
            if (transitioning || screen == null || screen.Token.IsCancellationRequested) return false;
            var owner = screen;
            SpectatorSession observer = null;
            bool entering = false;
            try
            {
                // The new page takes ownership. The old room scope only cancels this
                // initial read; disposing it during navigation must not kill the match.
                observer = api.ObserveRoom(id);
                SpectatorState current;
                try { current = await observer.ReadAsync(0, token); }
                catch (System.IO.InvalidDataException error) { throw new ArenaRequestException("invalid_response", error); }
                catch (System.IO.IOException error) { throw new ArenaRequestException("unavailable", error); }
                token.ThrowIfCancellationRequested();
                if (current.Phase == "waiting" || current.Phase == "cancelled" || current.WinnerSide != null ||
                    transitioning || starting || leaving || screen != owner) return false;
                transitioning = entering = true;
                RenderDraftSettings();
                windows.CloseOverlay(PrebanWindow);
                windows.CloseOverlay(ProtectionWindow);
                await openSpectator(observer);
                observer = null;
                return false;
            }
            catch (SpectatorSeatException) { return true; }
            finally
            {
                observer?.Dispose();
                if (entering)
                {
                    transitioning = false;
                    if (screen == owner && !owner.Token.IsCancellationRequested) RenderDraftSettings();
                }
            }
        }

        private void ToggleStickerPicker()
        {
            if (windows.IsOverlayOpen(StickerWindow)) { windows.CloseOverlay(StickerWindow); return; }
            windows.ShowOverlay(StickerWindow, scope =>
            {
                var picker = view.EmojiPicker;
                panels.OpenScoped(picker,scope);
                var map = picker.GetComponent<BindingMap>();
                map.Require<GameButton>("dismiss").Bind(scope, ignored =>
                {
                    windows.CloseOverlay(StickerWindow);
                    return Task.CompletedTask;
                });
                var scroller = map.Require<ScrollRect>("choices");
                foreach (var choice in scroller.content.GetComponentsInChildren<GameButton>())
                    choice.Bind(scope, ignored => SendStickerAsync(AstralOath.Client.Core.NodeLabel.Original(choice.name)));
            });
        }

        private Task SendStickerAsync(string id) => SendChatAsync(id, isSticker: true, screen.Token);

        private Task SendAsync(CancellationToken token) => SendChatAsync(view.Message.text, isSticker: false, token);

        private async Task SendChatAsync(string value, bool isSticker, CancellationToken token)
        {
            if (leaving || sending || !state.room.allowChat || string.IsNullOrWhiteSpace(value)) return;
            sending = true;
            var owner = screen;
            try
            {
                var message = isSticker
                    ? await api.SendStickerAsync(state.room.id, value, token)
                    : await api.SendMessageAsync(state.room.id, value.Trim(), token);
                if (message == null || message.id <= 0) throw new ArenaRequestException("invalid_response");
                // The send response can arrive ahead of unseen messages from other players.
                // Only ascending history reads advance the cursor.
                AppendMessages(new[] { message });
                if (isSticker) windows.CloseOverlay(StickerWindow);
                else if (view.Message.text == value)
                    view.Message.SetTextWithoutNotify("");
                actionError = null;
                ShowStatus();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (ArenaRequestException error)
            {
                if (leaving || token.IsCancellationRequested) return;
                if (IsRoomClosed(error)) { await ReturnToDirectoryAsync(); return; }
                actionError = ArenaError.Text(locale, error);
                ShowStatus();
            }
            finally { if (screen == owner) sending = false; }
        }

        private void AppendMessages(ArenaMessage[] incoming)
        {
            if (incoming.Length == 0) return;
            var history = view.Messages;
            bool follow = messages.Count == 0 || history.content.rect.height <= history.viewport.rect.height ||
                history.verticalNormalizedPosition <= .04f;
            var viewport = history.viewport;
            var anchor = follow ? null : messages.Values.Select(row => row.Root).FirstOrDefault(row =>
            {
                var bottom = viewport.InverseTransformPoint(row.TransformPoint(0, row.rect.yMin, 0)).y;
                var top = viewport.InverseTransformPoint(row.TransformPoint(0, row.rect.yMax, 0)).y;
                return top >= viewport.rect.yMin && bottom <= viewport.rect.yMax;
            });
            var contentParent = history.content.parent;
            float anchorY = anchor ? contentParent.InverseTransformPoint(anchor.position).y : 0;
            bool changed = false;
            var now = DateTimeOffset.UtcNow;
            foreach (var message in incoming)
            {
                if (messages.ContainsKey(message.id) || messages.Count >= ChatHistoryLimit && message.id < messages.Keys[0])
                    continue;
                bool isSystem = message.kind == "system";
                var row = UnityEngine.Object.Instantiate(isSystem ? view.SystemRow : view.ChatRow, history.content, false);
                var map = row.GetComponent<BindingMap>();
                var body = map.Require<GameText>("body");
                Image sticker = null;
                Portrait portrait = null;
                if (isSystem)
                {
                    var text = message.systemCode switch
                    {
                        "first_pick_changed" => GameText.Format(locale, "arena.chat.first_pick_changed", message.text),
                        "preban_count_changed" => GameText.Format(locale, "arena.chat.preban_count_changed", message.text),
                        "ban_protection_enabled" => locale.Resolve("arena.chat.ban_protection_enabled"),
                        "ban_protection_disabled" => locale.Resolve("arena.chat.ban_protection_disabled"),
                        _ => message.text
                    };
                    ArenaArt.SetText(body, text);
                }
                else
                {
                    portrait = new Portrait(map.Require<BindingMap>("avatar"), screen, LoadCharacterArt);
                    portrait.Show(message.player, false);
                    SetPlayerName(map.Require<GameText>("sender"), message.player);
                    sticker = map.Require<Image>("sticker");
                    bool isSticker = message.kind == "sticker";
                    if (isSticker && message.stickerId != null && stickers.TryGetValue(message.stickerId, out var sprite))
                        sticker.sprite = sprite;
                    sticker.enabled = sticker.sprite;
                    ArenaArt.SetText(body, isSticker ? (sticker.enabled ? "" : locale.Resolve("arena.chat.sticker_missing")) : message.text);
                }
                DateTimeOffset? createdAt = DateTimeOffset.TryParse(message.createdAt, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var time) ? time : (DateTimeOffset?)null;

                row.SetActive(true);
                var size = row.GetComponent<LayoutElement>();
                float bodyWidth = Mathf.Max(1, body.rectTransform.rect.width - body.margin.x - body.margin.z);
                float padding = isSystem ? 12f : 58f;
                size.preferredHeight = sticker && sticker.enabled ? 176 :
                    Mathf.Max(size.minHeight, padding + body.GetPreferredValues(body.text, bodyWidth, 0).y);
                var rowRect = (RectTransform)row.transform;
                var entry = new MessageRow(rowRect, isSystem ? null : map.Require<GameText>("age"), createdAt) {Portrait=portrait};
                SetMessageAge(entry, now);
                messages.Add(message.id, entry);
                rowRect.SetSiblingIndex(messages.IndexOfKey(message.id));
                if (messages.Count > ChatHistoryLimit)
                {
                    messages.Values[0].Portrait?.Dispose();
                    var oldest = messages.Values[0].Root.gameObject;
                    oldest.SetActive(false);
                    oldest.transform.SetAsLastSibling();
                    UnityEngine.Object.Destroy(oldest);
                    messages.RemoveAt(0);
                }
                changed = true;
            }
            if (!changed) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(history.content);
            if (follow) history.verticalNormalizedPosition = 0;
            else if (anchor && anchor.gameObject.activeSelf)
            {
                var position = history.content.anchoredPosition;
                position.y += anchorY - contentParent.InverseTransformPoint(anchor.position).y;
                history.content.anchoredPosition = position;
            }
            else history.verticalNormalizedPosition = 1;
        }

        private void RefreshMessageAges()
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var row in messages.Values)
                SetMessageAge(row, now);
        }

        private void SetMessageAge(MessageRow row, DateTimeOffset now)
        {
            if (!row.Age) return;
            string text = row.CreatedAt.HasValue ? FormatMessageAge(now - row.CreatedAt.Value) : string.Empty;
            if (row.Age.text == text) return;
            ArenaArt.SetText(row.Age, text);
            if (row.Age.TryGetComponent<LayoutElement>(out var size))
                size.minWidth = row.Age.preferredWidth;
        }

        private string FormatMessageAge(TimeSpan elapsed)
        {
            if (elapsed.TotalMinutes < 1) return locale.Resolve("arena.chat.age_now");
            if (elapsed.TotalHours < 1)
                return string.Format(locale.Resolve("arena.chat.age_minutes"), (int)elapsed.TotalMinutes);
            if (elapsed.TotalDays < 1)
                return string.Format(locale.Resolve("arena.chat.age_hours"), (int)elapsed.TotalHours);
            return string.Format(locale.Resolve("arena.chat.age_days"), (int)elapsed.TotalDays);
        }

        private async Task LeaveAsync(CancellationToken token)
        {
            if (leaving) return;
            leaving = true;
            try
            {
                await api.LeaveAsync(state.room.id, token);
                await goBack();
            }
            catch (ArenaRequestException error) when (IsRoomClosed(error))
            {
                await goBack();
            }
            catch (ArenaRequestException error)
            {
                actionError = ArenaError.Text(locale, error);
                ShowStatus();
            }
            finally { leaving = false; }
        }

        private async Task ReturnToDirectoryAsync()
        {
            if (leaving) return;
            leaving = true;
            try { await goBack(); }
            finally { leaving = false; }
        }

        private static bool IsRoomClosed(ArenaRequestException error) =>
            error.Code == "not_in_room" || error.Code == "room_not_found" || error.Code == "unauthorized";

        private void ShowStatus()
        {
            string text = actionError ?? roomError ?? string.Empty;
            view.Status.text = text;
            view.StatusBoard.SetActive(text.Length != 0);
        }

        private void Close()
        {
            ShowArenaChat();
            toast.Hide();
            screen = null;
            sending = savingSettings = false;
            saved?.TrySetResult(false);
            saved = null;
            foreach (var member in roster.Values) member.Scope.Dispose();
            roster.Clear();
            view.Host.Require<Image>("portrait").sprite = null;
            view.Guest.Require<Image>("portrait").sprite = null;
            selected = null;
            left = right = null;
            foreach (var row in messages.Values)
                if (row.Root) { row.Root.gameObject.SetActive(false); UnityEngine.Object.Destroy(row.Root.gameObject); }
            messages.Clear();
            cursor = 0;
            roomError = actionError = null;
            state = null;
            if (view.Root) view.Hide();
        }
    }
}
