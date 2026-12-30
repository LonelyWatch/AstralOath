using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    public sealed class ArenaDraftBinder
    {
        public BattleHudActions BattleActions { get; set; }
        public Func<int, int, Sprite> ImprintIcon { private get; set; }
        public Sprite RosterLock { private get; set; }
        private readonly HashSet<string> eligible = new(StringComparer.Ordinal);
        private const string RecentKey = "arena.draft.recent";
        private static readonly string[] Empty = Array.Empty<string>();
        private readonly ArenaDraft view;
        private readonly ArenaApi api;
        private readonly ILocaleService locale;
        private readonly IAssetService assets;
        private readonly ISceneAssetService scenes;
        private readonly Func<Task> returnToRoom;
        private readonly ArenaDraftRosterFilter rosterFilter, prebanFilter;
        private readonly ScrollRect rosterScroll;
        private Choice[] visibleRoster = Array.Empty<Choice>();
        private float lastRosterOffset = float.NaN, lastRosterWidth, lastRosterHeight, lastRosterStep;
        private int? localLatency;
        private int lastRosterFocus = -1;
        private FocusedRosterScroll rosterScrollController;
        private int previewSequence;
        private readonly Dictionary<string, ArenaDraftArt.Hero> art;
        private readonly ArenaDraftArt artwork;
        private readonly CharacterUiArt characterArt;
        private readonly Dictionary<Image, CharacterArtBinding<Sprite>> avatarArt = new();
        private readonly ArenaHeroSurface[] formationArt = new ArenaHeroSurface[4];
        private ArenaHeroSurface featureArt;
        private Task featureReady = Task.CompletedTask;
        private readonly bool observing;
        private readonly RectTransform gridViewport, recentGrid;
        private readonly GridLayoutGroup prebanLayout, recentLayout;
        private readonly GameText timerText, preTimerText;
        private readonly Image[] digits, preDigits;
        private int lastSecond = int.MinValue;
        private int lastPickCount = -1, pickWindowSeconds = 30;
        private string lastPickSide;
        private readonly List<Choice> roster = new List<Choice>(), grid = new List<Choice>(),
            selected = new List<Choice>(), revealedOwn = new List<Choice>(), revealedEnemy = new List<Choice>(), recent = new List<Choice>();
        private readonly ArenaPrebanReveal prebanReveal;
        private readonly List<string> prebans = new List<string>();
        private readonly Choice[] left = new Choice[5], right = new Choice[5], positions = new Choice[4];
        private readonly ArenaDraftPortrait[] modelSurfaces = new ArenaDraftPortrait[4];
        private readonly ArenaDraftPortrait feature, banFeedback;
        private readonly ArenaDraftPortrait blueGuide, redGuide;
        private readonly ArenaDraftPortrait[] blueFeedback = new ArenaDraftPortrait[5], redFeedback = new ArenaDraftPortrait[5];
        private readonly Dictionary<string, Texture2D> particleTextures;
        private static readonly int[] NativeSlotWidths = { 291, 226, 196, 196, 226 };
        private float lastPickFeedbackUntil;
        private bool banIntroPlaying, revealBanCards;

        private BindingScope scope, visibleArt;
        private BattleOnlineLaunch.Preparation battlePreload;
        private readonly ArenaPickVoice pickVoice;
        private ArenaDraftState draft;
        private string candidate, featured, featuredBan, loadedBattle;
        private string[] formation = Empty;
        private int swapIndex;
        private bool sending, launching;
        private DateTimeOffset deadline;

        public ArenaDraftBinder(ArenaDraft view, ArenaApi api, ILocaleService locale, ArenaDraftArt artwork, CharacterUiArt characterArt,
            WindowCoordinator windows, IAssetService assets, ISceneAssetService scenes, Func<Task> returnToRoom)
            : this(view, api, locale, artwork, characterArt, windows, assets, scenes, returnToRoom, false) { }

        private ArenaDraftBinder(ArenaDraft view, ArenaApi api, ILocaleService locale, ArenaDraftArt artwork, CharacterUiArt characterArt,
            WindowCoordinator windows, IAssetService assets, ISceneAssetService scenes, Func<Task> returnToRoom, bool observing)
        {
            this.view = view;
            this.api = api;
            this.locale = locale;
            this.assets = assets;
            pickVoice = new ArenaPickVoice(assets);
            this.scenes = scenes;
            this.returnToRoom = returnToRoom;
            this.observing = observing;
            rosterFilter = new ArenaDraftRosterFilter(view, locale, windows, ApplySearch);
            prebanFilter = new ArenaDraftRosterFilter(view, locale, windows, ApplySearch, preban: true);
            rosterScroll = view.Scroll("roster");
            this.characterArt = characterArt ?? throw new ArgumentNullException(nameof(characterArt));
            this.artwork = artwork;
            art = artwork.Heroes.ToDictionary(hero => hero.Id, StringComparer.Ordinal);
            gridViewport = view.Scroll("grid").viewport;
            prebanLayout = view.Scroll("grid").content.GetComponent<GridLayoutGroup>();
            recentGrid = (RectTransform)view.Node("recent").transform;
            recentLayout = recentGrid.GetComponent<GridLayoutGroup>();
            timerText = view.Label("timer");
            preTimerText = view.Label("preTimer");
            digits = Clock("timer");
            preDigits = Clock("preTimer");

            Image[] Clock(string key) => new[] { view.Picture(key + "Tens"), view.Picture(key + "Units"), view.Picture(key + "Single") };
            feature = new ArenaDraftPortrait(view.Surface("featured"), watching: observing);
            ArenaDraftPortrait Guide(string key)
            {
                var output = view.Surface(key);
                var rect = output.rectTransform;
                var parent = (RectTransform)rect.parent;
                if (parent.rect.width <= 0 || parent.rect.height <= 0)
                    throw new InvalidOperationException("Draft guide requires its actual positive native stage.");
                var span = new Vector2(rect.rect.width / parent.rect.width, rect.rect.height / parent.rect.height);
                var nativeSize = Vector2.Scale(span, new Vector2(998f, 720f)) * 2.24f;
                return new ArenaDraftPortrait(output, nativeEffectSize: nativeSize, turnGuide: true);
            }
            blueGuide = Guide("blueGuide");
            redGuide = Guide("redGuide");
            var banSurface = view.Surface("banFeedback");
            banSurface.color = Color.white;
            banFeedback = new ArenaDraftPortrait(banSurface,
                nativeEffectSize: new Vector2(1040, 620) * 2.60f, centralBanLight: true);
            particleTextures = artwork.ParticleTextures.ToDictionary(texture => SourceAssetKey.Of(texture), StringComparer.Ordinal);
            prebanReveal = new ArenaPrebanReveal(view.Node("reveal"), view.Node("revealHeroes"));
            for (int index = 0; index < 5; index++)
            {
                var blue = view.Card("blue", index);
                var red = view.Card("red", index);
                left[index] = new Choice(blue, artwork, teamSlot: true, protectedSlot: index == 2);
                right[index] = new Choice(red, artwork, teamSlot: true, protectedSlot: index == 2);
                // The rendered gutter lets the original additive glows and sparks fade beyond the card.
                float width = NativeSlotWidths[index] + 208;
                var effectSize = new Vector2(width, 293) * 2.24f;
                blueFeedback[index] = new ArenaDraftPortrait(blue.Require<RawImage>("confirm"),
                    nativeEffectSize: effectSize, blendCardLight: true);
                // The source outline extends past the card. Fade the wide glow into the
                // roster rather than cutting off the outline at the edge of the card.
                var rightFade = new Vector2((width - 91) / width, (width - 43) / width);
                redFeedback[index] = new ArenaDraftPortrait(red.Require<RawImage>("confirm"),
                    nativeEffectSize: effectSize, effectRightFade: rightFade, blendCardLight: true);
            }
            for (int index = 0; index < 4; index++)
            {
                var card = view.Card("formation", index);
                positions[index] = new Choice(card, artwork, miniature: true);
                positions[index].Model = card.Require<RawImage>("model");
                modelSurfaces[index] = new ArenaDraftPortrait(positions[index].Model, miniature: true);
            }
            FitFormationHits();
        }

        // 按同一阵型父节点下的实际脚位分隔透明点击区，保留小人、地圈和前后遮挡。无参数，无返回值。
        private void FitFormationHits()
        {
            Image Hit(int index) => positions[index].Button.GetComponent<Image>();
            var front = Hit(0);
            var lower = Hit(1);
            var upper = Hit(2);
            var back = Hit(3);
            var f = front.rectTransform.anchoredPosition;
            var b = back.rectTransform.anchoredPosition;
            var l = lower.rectTransform.anchoredPosition;
            var u = upper.rectTransform.anchoredPosition;
            float leftEdge = (b.x + Mathf.Min(l.x, u.x)) * .5f;
            float rightEdge = (f.x + Mathf.Max(l.x, u.x)) * .5f;
            // 下方角色在前，头部与上方角色脚部重叠，分界保留下方角色的肩部和上方角色的换位按钮。
            float split = Mathf.Lerp(l.y, u.y, 2f / 3f);
            var half = front.rectTransform.rect.size * .5f;
            front.raycastPadding = new Vector4(half.x + rightEdge - f.x, 0, 0, 0);
            back.raycastPadding = new Vector4(0, 0, half.x + b.x - leftEdge, 0);
            lower.raycastPadding = new Vector4(half.x + leftEdge - l.x, 0, half.x + l.x - rightEdge, half.y + l.y - split);
            upper.raycastPadding = new Vector4(half.x + leftEdge - u.x, half.y + split - u.y, half.x + u.x - rightEdge, 0);
        }

        public Task OpenAsync(ArenaDraftState initial, BindingScope owner)
        {
            if (observing) throw new InvalidOperationException("An observer cannot open the participant control path.");
            scope = owner;
            draft = null;
            candidate = featured = featuredBan = loadedBattle = null;
            formation = Empty;
            swapIndex = -1;
            lastPickFeedbackUntil = 0f;
            sending = launching = banIntroPlaying = revealBanCards = false;
            localLatency = null;
            prebans.Clear();
            lastSecond = int.MinValue;
            lastPickCount = -1;
            lastPickSide = null;
            view.Show();
            view.FitLayout();
            owner.Add(Close);
            visibleArt = new BindingScope(owner.Token);
            owner.Add(visibleArt.Dispose);
            featureArt = new ArenaHeroSurface(characterArt, visibleArt, feature, view.Picture("featuredFallback"), CharacterSkeletonUse.Portrait);
            BindClocks(owner);
            view.Label("status").text = "";
            view.Search("search").SetTextWithoutNotify("");
            view.Search("preSearch").SetTextWithoutNotify("");
            rosterScroll.StopMovement();
            rosterScroll.content.anchoredPosition = Vector2.zero;
            rosterScrollController = FocusedRosterScroll.Bind(rosterScroll, owner, CanFocusRosterIndex, FocusRosterIndex);
            previewSequence = 0;
            WatchSearch("search");
            WatchSearch("preSearch");
            Listen(view.Button("action"), SubmitAsync);
            Listen(view.Button("preAction"), SubmitAsync);
            rosterFilter.Bind(owner);
            prebanFilter.Bind(owner);
            for (int index = 0; index < 5; index++)
            {
                int slot = index;
                Listen(left[index].Button, () => { SelectTeamHero(left[slot].Id, false); return Task.CompletedTask; });
                Listen(right[index].Button, () => { SelectTeamHero(right[slot].Id, true); return Task.CompletedTask; });
            }
            for (int index = 0; index < positions.Length; index++)
            {
                int slot = index;
                Listen(positions[index].Button, () => { Swap(slot); return Task.CompletedTask; });
            }
            ApplyStats(initial.ownedHeroes);
            foreach (string id in initial.eligibleHeroIds ?? Empty)
            {
                if (!art.ContainsKey(id) || !eligible.Add(id)) continue;
                AddHero(roster, "row", view.Scroll("roster").content, id);
                AddHero(grid, "gridCell", view.Scroll("grid").content, id);
            }
            foreach (string id in PlayerPrefs.GetString(RecentKey, "").Split(',').Where(eligible.Contains).Take(8))
                AddHero(recent, "gridCell", view.Node("recent").transform, id);

            Adopt(initial);
            _ = WatchAsync(initial.roomId, owner.Token);
            _ = AnimateAsync(owner.Token);
            return Task.CompletedTask;
        }

        public static Task OpenSpectatorAsync(ArenaDraft view, ArenaDraftArt artwork, CharacterUiArt characterArt, ILocaleService locale,
            SpectatorSession session, BindingScope owner, Func<Task> returnToRoom,
            Func<SpectatorSession, BattleOnlinePlayers, CancellationToken, Task> launch)
            => OpenSpectatorAsync(view, artwork, characterArt, locale, session, owner, returnToRoom, launch, null);

        // 观战复用原有只读入口，formationAssets 仅按需加载编队挂件。返回 Task，随 owner 取消。
        internal static Task OpenSpectatorAsync(ArenaDraft view, ArenaDraftArt artwork, CharacterUiArt characterArt, ILocaleService locale,
            SpectatorSession session, BindingScope owner, Func<Task> returnToRoom,
            Func<SpectatorSession, BattleOnlinePlayers, CancellationToken, Task> launch, IAssetService formationAssets)
        {
            owner.Token.ThrowIfCancellationRequested();
            var windows = new WindowCoordinator(owner.Token);
            owner.Add(windows.Dispose);
            var display = new ArenaDraftBinder(view, null, locale, artwork, characterArt, windows, formationAssets, null, returnToRoom, observing: true);
            var observer = new SpectatorBinder(view, display, locale, session, returnToRoom, launch);
            owner.Add(observer.Dispose);
            return observer.OpenAsync(owner);
        }

        internal void OpenObservation(BindingScope owner)
        {
            if (!observing || scope != null) throw new InvalidOperationException("Observer display has one owner.");
            scope = owner;
            owner.Add(Close);
            visibleArt = new BindingScope(owner.Token);
            owner.Add(visibleArt.Dispose);
            featureArt = new ArenaHeroSurface(characterArt, visibleArt, feature, view.Picture("featuredFallback"), CharacterSkeletonUse.Portrait);
            owner.Add(view.UseWatchLayout().Dispose);
            view.Show();
            view.FitLayout();
            BindClocks(owner);
            // The same cards remain visible. Disabled Selectables must not apply the
            // participant's recursive disabled tint, nor retain selection handlers.
            foreach (var button in view.Root.GetComponentsInChildren<GameButton>(true))
                if (button != view.Button("watchExit"))
                {
                    bool enabled = button.enabled, interactable = button.interactable;
                    var navigation = button.navigation;
                    button.enabled = false; button.interactable = false;
                    button.navigation = new Navigation { mode = Navigation.Mode.None };
                    owner.Add(() => { if (button) { button.interactable = interactable; button.navigation = navigation; button.enabled = enabled; } });
                }
            _ = AnimateAsync(owner.Token);
        }

        internal void Observe(SpectatorState next)
        {
            if (!observing || scope == null) throw new InvalidOperationException("Observer display is not open.");
            if (next.Draft == null) return;
            var incoming = next.Draft.ToObject<ArenaDraftState>();
            if (incoming.mySide != "spectator") throw new InvalidOperationException("A public display cannot assume a match seat.");
            if (draft != null && (incoming.id != draft.id || incoming.version < draft.version)) return;
            var prior = draft;
            draft = incoming;
            deadline = DateTimeOffset.TryParse(draft.deadlineAt, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var end) ? end : default;
            bool initial = prior == null;
            int oldHost = Count(prior?.host?.picks), oldGuest = Count(prior?.guest?.picks);
            bool hostPicked = !initial && Count(draft.host.picks) > oldHost;
            bool guestPicked = !initial && Count(draft.guest.picks) > oldGuest;
            if (hostPicked || guestPicked)
                featured = (hostPicked && (!guestPicked || draft.activeSide != "host") ? draft.host.picks : draft.guest.picks).Last();
            SyncChips(revealedOwn, "revealedOwn", draft.host.prebans ?? Empty);
            SyncChips(revealedEnemy, "revealedEnemy", draft.guest.prebans ?? Empty);
            RenderObservation();
            // Initial history is silent. All new public feedback uses the original
            // participant presenters and native effect assets, without preban flips.
            if (hostPicked) PlayPicks(true, oldHost, Count(draft.host.picks));
            if (guestPicked) PlayPicks(false, oldGuest, Count(draft.guest.picks));
            if (hostPicked || guestPicked)
            {
                _ = PlayFeatureSelectionAsync();
                if (prior.phase == "pick") AnnouncePick(Count(draft.host.picks) + Count(draft.guest.picks) - oldHost - oldGuest);
            }
            bool hostBan = !initial && draft.host.ban != null && draft.host.ban != prior.host.ban;
            bool guestBan = !initial && draft.guest.ban != null && draft.guest.ban != prior.guest.ban;
            if (hostBan || guestBan)
            {
                PlayEffect(banFeedback, artwork.FinalBan, "intro", .10f, 7f);
                if (guestBan) PlayBanCard(left, blueFeedback, draft.guest.ban);
                if (hostBan) PlayBanCard(right, redFeedback, draft.host.ban);
            }
        }

        internal Task<BattleOnlinePlayers> ObserverPlayersAsync(SpectatorState state) =>
            PlayerArtAsync(state.Host.DisplayName, state.Guest.DisplayName, state.Host.AvatarId, state.Guest.AvatarId);

        private async Task<BattleOnlinePlayers> PlayerArtAsync(string ownName, string otherName, string own, string other)
        {
            var page = scope;
            page.Token.ThrowIfCancellationRequested();
            var avatars = new BindingScope(CancellationToken.None);
            // Until the identities are ready, a page close can release the in-flight load.
            var detach = page.Add(avatars.Dispose);
            try
            {
                var ids = new[] { own, other }.Where(id => GetArt(id) != null);
                var faces = await characterArt.AcquireThumbnailsAsync(ids, avatars);
                page.Token.ThrowIfCancellationRequested();
                return new BattleOnlinePlayers(ownName, otherName, own, other, faces.Get(own), faces.Get(other))
                    .OwnArtwork(avatars);
            }
            catch
            {
                avatars.Dispose();
                throw;
            }
            finally { detach(); }
        }

        internal void BeginObservedBattle()
        {
            if (!observing) throw new InvalidOperationException("Only an observer can transfer this display.");
            launching = true;
            visibleArt.Dispose();
            feature.Clear(); blueGuide.Clear(); redGuide.Clear(); banFeedback.Clear();
            foreach (var effect in blueFeedback) effect.Clear();
            foreach (var effect in redFeedback) effect.Clear();
        }

        private void RenderObservation()
        {
            foreach (string key in new[] { "preban", "formation", "reveal", "row", "gridCell", "chip", "rosterFilters" })
                view.Node(key).SetActive(false);
            view.Scroll("roster").transform.parent.gameObject.SetActive(false);
            view.Button("action").gameObject.SetActive(false);
            view.Node("preHeader").SetActive(revealedOwn.Count + revealedEnemy.Count > 0);
            ArenaArt.SetText(view.Label("host"), draft.host.player.displayName);
            ArenaArt.SetText(view.Label("guest"), draft.guest.player.displayName);
            SetAvatar(view.Avatar("host"), draft.host.player);
            SetAvatar(view.Avatar("guest"), draft.guest.player);
            view.Node("hostPing").SetActive(false);
            view.Node("guestPing").SetActive(false);
            view.Label("title").text = L("arena.spectate." + (draft.phase == "battle" ? "formation" : draft.phase));
            view.Label("title").color = Color.white;
            bool picking = draft.phase == "pick", banning = draft.phase == "ban";
            view.Picture("blue").enabled = !picking || draft.activeSide == "host";
            view.Picture("red").enabled = !picking || draft.activeSide == "guest";
            blueGuide.Show(picking && draft.activeSide == "host" ? artwork.BlueGuide.MakeSource() : null, animation: "intro");
            redGuide.Show(picking && draft.activeSide == "guest" ? artwork.RedGuide.MakeSource() : null, animation: "intro");
            view.Picture("banMark").enabled = banning && !banFeedback.IsVisible;
            view.Picture("banGlow").enabled = banning;
            RenderTeam(left, draft.host, draft.guest, picking && draft.activeSide == "host", false, banning, readOnly: true);
            RenderTeam(right, draft.guest, draft.host, picking && draft.activeSide == "guest", true, banning, readOnly: true);
            string id = draft.previewHeroId ?? featured ?? draft.host.picks?.LastOrDefault() ?? draft.guest.picks?.LastOrDefault();
            SetFeatured(id, false);
            view.Label("hint").text = GetArt(id)?.Name ?? "";
            view.Label("hint").color = draft.activeSide == "host" ? (Color)new Color32(68, 148, 255, 255) : new Color32(254, 30, 30, 255);
            UpdateGridArt();
            UpdateTimer();
        }

        private void Tick(float seconds)
        {
            if (scope == null || launching || !view.Root || !view.Root.activeInHierarchy) return;
            var preview = draft?.phase == "pick" ? (observing || !draft.OwnTurn ? draft.previewHeroId : candidate) : null;
            pickVoice.Tick(preview, battlePreload, scope.Token);
            view.FitLayout();
            if (observing)
            {
                UpdateTimer();
                feature.Tick(seconds); blueGuide.Tick(seconds); redGuide.Tick(seconds);
                foreach (var effect in blueFeedback) effect.Tick(seconds);
                foreach (var effect in redFeedback) effect.Tick(seconds);
                banFeedback.Tick(seconds);
                return;
            }
            if (prebanReveal.Tick(seconds))
            {
                Render();
                WarmBattleRoster();
            }
            UpdateTimer();
            if (draft?.phase == "preban")
            {
                foreach (var card in grid) card.AdvancePreban(seconds);
                foreach (var card in recent) card.AdvancePreban(seconds);
            }
            LayoutRoster();
            FitGrid(prebanLayout, gridViewport.rect.width);
            FitGrid(recentLayout, recentGrid.rect.width);
            UpdateGridArt();
            feature.Tick(seconds);
            blueGuide.Tick(seconds);
            redGuide.Tick(seconds);
            foreach (var model in modelSurfaces) model.Tick(seconds);
            foreach (var effect in blueFeedback) effect.Tick(seconds);
            foreach (var effect in redFeedback) effect.Tick(seconds);
            banFeedback.Tick(seconds);
            if (lastPickFeedbackUntil > 0f && Time.unscaledTime >= lastPickFeedbackUntil)
            {
                lastPickFeedbackUntil = 0f;
                if (draft.phase == "ban" && candidate == null) Render();
            }
            if (banIntroPlaying && !banFeedback.IsVisible)
            {
                banIntroPlaying = false;
                if (draft.phase == "ban" && draft.Own.submitted)
                    banFeedback.Show(artwork.FinalBan.MakeSource(), animation: "loop");
                Render();
            }
        }

        private async Task AnimateAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                Tick(Time.unscaledDeltaTime);
                await Task.Yield();
            }
        }

        private async Task WatchAsync(string roomId, CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    if (draft.phase == "cancelled") { await returnToRoom(); return; }
                    if (draft.phase == "battle" && loadedBattle != draft.battleId)
                    {
                        await LaunchAsync(token);
                        if (loadedBattle == draft.battleId) return;
                    }
                    await Task.Delay(650, token);
                    try
                    {
                        double started = Time.realtimeSinceStartupAsDouble;
                        var next = await api.DraftAsync(roomId, token);
                        localLatency = Mathf.RoundToInt((float)(Time.realtimeSinceStartupAsDouble - started) * 1000);
                        if (next == null) { await returnToRoom(); return; }
                        Adopt(next);
                    }
                    catch (ArenaRequestException error) when (!token.IsCancellationRequested)
                    {
                        if (error.Code is "not_in_room" or "room_not_found" or "draft_not_seated")
                        { await returnToRoom(); return; }
                        localLatency = null;
                        ShowConnection();
                        view.Label("status").text = ArenaError.Text(locale, error);
                        await Task.Delay(900, token);
                    }
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                Debug.LogException(error);
                if (!token.IsCancellationRequested) view.Label("status").text = L("arena.error.request_failed");
            }
        }

        private async Task LaunchAsync(CancellationToken token)
        {
            if (launching || string.IsNullOrEmpty(draft.battleId)) return;
            launching = true;
            pickVoice.Stop();
            Render();
            var match = draft;
            var prepared = battlePreload;
            battlePreload = null;
            try
            {
                var own = match.Own.player;
                var opponent = match.Opponent.player;
                using var identities = await PlayerArtAsync(own.displayName, opponent.displayName, own.avatarId, opponent.avatarId);
                token.ThrowIfCancellationRequested();
                await BattleOnlineLaunch.LoadAsync(assets, scenes, api.Endpoint, match.roomId, match.battleId, match.contentHash,
                    api.Bearer, match.IsHost, token, identities, prepared, api.Presentation, BattleActions);
                loadedBattle = match.battleId;
                if (!token.IsCancellationRequested)
                {
                    view.Hide();
                    visibleArt.Dispose();
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { prepared?.Dispose(); }
            catch (Exception error)
            {
                prepared?.Dispose();
                Debug.LogException(error);
                if (!token.IsCancellationRequested) view.Label("status").text = L("arena.draft.launch_failed");
                await Task.Delay(2500, token);
            }
            finally { launching = false; }
        }

        private void Adopt(ArenaDraftState next)
        {
            if (draft != null && (next.id != draft.id || next.version < draft.version)) return;
            if (draft != null && next.version == draft.version)
            {
                if (next.previewSequence <= draft.previewSequence) return;
                draft.previewSequence = next.previewSequence;
                draft.previewHeroId = next.previewHeroId;
                if (!draft.OwnTurn && draft.phase == "pick") Render();
                return;
            }
            previewSequence = next.previewSequence;
            string previousPhase = draft?.phase;
            string previousBan = draft?.Own.ban;
            bool changedPhase = previousPhase != next.phase;
            bool revealPreban = previousPhase == "preban" && next.phase == "pick";
            int priorHostPicks = Count(draft?.host?.picks);
            int priorGuestPicks = Count(draft?.guest?.picks);
            draft = next;
            deadline = DateTimeOffset.TryParse(draft.deadlineAt, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var end) ? end : default;
            if (changedPhase)
            {
                candidate = null;
                swapIndex = -1;
                if (draft.phase == "formation") formation = DraftFormation();
            }
            bool hostPicked = previousPhase == "pick" && Count(draft.host.picks) > priorHostPicks;
            bool guestPicked = previousPhase == "pick" && Count(draft.guest.picks) > priorGuestPicks;
            if (hostPicked || guestPicked)
            {
                candidate = null;
                bool showHost = hostPicked && (!guestPicked || draft.activeSide != "host");
                featured = (showHost ? draft.host.picks : draft.guest.picks).Last();
                if (draft.phase == "ban") lastPickFeedbackUntil = Time.unscaledTime + .30f;
            }
            if (previousPhase == "ban" && draft.Own.ban != null && previousBan != draft.Own.ban)
                banIntroPlaying = PlayEffect(banFeedback, artwork.FinalBan, "intro", .10f, 7f);
            else if (previousPhase == null && draft.phase == "ban" && draft.Own.submitted)
                banFeedback.Show(artwork.FinalBan.MakeSource(), animation: "loop");
            if (previousPhase == "ban" && draft.phase == "formation") revealBanCards = true;
            if (changedPhase && draft.phase != "ban" && !banIntroPlaying)
                banFeedback.Clear();
            if (draft.phase == "preban" && draft.Own.submitted)
            {
                prebans.Clear();
                prebans.AddRange(draft.Own.prebans ?? Empty);
            }
            if (draft.phase == "formation" && draft.Own.submitted && Count(draft.Own.formation) == 4)
                formation = draft.Own.formation.ToArray();

            SyncChips(selected, "preSelected", prebans);
            SyncChips(revealedOwn, "revealedOwn", draft.Own.prebans ?? Empty);
            SyncChips(revealedEnemy, "revealedEnemy", draft.Opponent.prebans ?? Empty);
            if (revealPreban)
                prebanReveal.Start(RevealHeroes(draft.Own.prebans), RevealHeroes(draft.Opponent.prebans),
                    artwork.FinalBan, particleTextures, characterArt, visibleArt);
            else if (draft.phase != "pick" && prebanReveal.IsPlaying)
                prebanReveal.Clear();
            if (!prebanReveal.IsPlaying && (changedPhase || hostPicked || guestPicked)) WarmBattleRoster();
            view.Label("status").text = "";
            Render();
            if (hostPicked || guestPicked)
            {
                _ = PlayFeatureSelectionAsync();
                AnnouncePick(Count(draft.host.picks) + Count(draft.guest.picks) - priorHostPicks - priorGuestPicks);
            }
            if (hostPicked) PlayPicks(draft.IsHost, priorHostPicks, draft.host.picks.Length);
            if (guestPicked) PlayPicks(!draft.IsHost, priorGuestPicks, draft.guest.picks.Length);
        }

        // added 是本次状态新增的锁定人数，返回 void。初始快照、预选和跨多手补帧不播报。
        private void AnnouncePick(int added)
        {
            string hero = added == 1 && draft.phase is "pick" or "ban" ? featured : null;
            pickVoice.Confirm(hero, battlePreload, scope.Token);
        }

        private void WarmBattleRoster()
        {
            if (scope == null || draft == null || !(draft.phase is "pick" or "ban" or "formation")) return;
            battlePreload ??= BattleOnlineLaunch.BeginPreload(assets, scenes, scope.Token);
            string ownBan = draft.phase == "formation" ? draft.Opponent.ban : null;
            string enemyBan = draft.phase == "formation" ? draft.Own.ban : null;
            battlePreload?.WarmRoster((draft.Own.picks ?? Empty).Where(id => !string.IsNullOrEmpty(id) && id != ownBan)
                .Concat((draft.Opponent.picks ?? Empty).Where(id => !string.IsNullOrEmpty(id) && id != enemyBan)));
        }

        private void PlayPicks(bool own, int first, int count)
        {
            var targets = own ? blueFeedback : redFeedback;
            var effects = own ? artwork.BluePick : artwork.RedPick;
            string animation = own ? "blue_set" : "red_set";
            for (int index = first; index < Mathf.Min(count, targets.Length); index++)
                PlayEffect(targets[index], effects[index], animation);
        }

        private bool PlayEffect(ArenaDraftPortrait target, ArenaDraftArt.NativeEffect effect, string animation,
            float particleDelay = 0f, float particleRotation = 0f, RectTransform placement = null, float scale = 1f)
        {
            if (!target.PlayOneShot(effect.MakeSource(), animation, placement, scale)) return false;
            target.AddParticles(effect.Particles, particleTextures, particleDelay, particleRotation);
            return true;
        }

        private void PlayBanCard(Choice[] team, ArenaDraftPortrait[] effects, string bannedHero)
        {
            int index = Array.FindIndex(team, card => card.Id == bannedHero && card.Mark.enabled);
            if (index >= 0)
                PlayEffect(effects[index], artwork.FinalBan, "intro", .10f, 7f, team[index].Mark.rectTransform, .30f);
        }

        private string[] DraftFormation() => Count(draft.Own.formation) == 4
            ? draft.Own.formation.ToArray()
            : (draft.Own.picks ?? Empty).Where(id => id != draft.Opponent.ban).ToArray();

        private void Render()
        {
            bool pre = draft.phase == "preban";
            bool finishingBan = draft.phase == "formation" && banIntroPlaying;
            bool arrange = !finishingBan && (draft.phase == "formation" || draft.phase == "battle");
            bool showingReveal = prebanReveal.IsPlaying;
            bool canAct = !sending && !launching && !showingReveal && !finishingBan && !draft.Own.submitted;
            bool pick = draft.phase == "pick";
            bool ban = draft.phase == "ban" || finishingBan;
            if (pick) canAct &= draft.OwnTurn;
            view.Node("preban").SetActive(pre);
            view.Node("formation").SetActive(arrange);
            view.Node("preHeader").SetActive(!pre && !showingReveal && !arrange && (revealedOwn.Count + revealedEnemy.Count) > 0);
            bool filtersAllowed = !pre && !showingReveal && draft.phase != "battle";
            view.Button("openRosterFilters").interactable = filtersAllowed;
            if (!filtersAllowed) rosterFilter.Close();
            if (!pre) prebanFilter.Close();
            var own = draft.Own.player;
            var opponent = draft.Opponent.player;
            ArenaArt.SetText(view.Label("host"), own.displayName);
            ArenaArt.SetText(view.Label("guest"), opponent.displayName);
            SetAvatar(view.Avatar("host"), own);
            SetAvatar(view.Avatar("guest"), opponent);
            ShowConnection();
            view.Label("title").text = L(pick ? draft.OwnTurn ? "arena.draft.own_turn" : "arena.draft.other_turn"
                : ban ? "arena.draft.ban" : "arena.draft." + draft.phase);
            view.Label("title").color = pick && !draft.OwnTurn ? new Color32(254, 30, 30, 255) : new Color32(68, 148, 255, 255);
            view.Label("hint").text = L(pick ? "arena.draft.pick_hint" : ban ? "arena.draft.ban_hint"
                : arrange ? "arena.draft.formation_hint" : "arena.draft.preban_hint");
            view.Label("preCount").text = GameText.Format(locale, "arena.draft.preban_count", prebans.Count, draft.prebanCount);
            RenderActions(canAct, pick, ban, arrange, finishingBan);
            view.Picture("blue").enabled = !pick || draft.OwnTurn;
            view.Picture("red").enabled = !pick || !draft.OwnTurn;
            bool showGuide = pick && !showingReveal;
            blueGuide.Show(showGuide && draft.OwnTurn ? artwork.BlueGuide.MakeSource() : null, animation: "intro");
            redGuide.Show(showGuide && !draft.OwnTurn ? artwork.RedGuide.MakeSource() : null, animation: "intro");
            view.Picture("banMark").enabled = ban && !banFeedback.IsVisible;
            view.Picture("banGlow").enabled = ban;
            // Keep the final-ban instruction below the stamp and its brightest sparks.
            var hintRect = view.Label("hint").rectTransform;
            var hintParent = ((RectTransform)hintRect.parent).rect.size;
            float hintBottom = ban ? .139f : arrange ? .161f : .244f;
            float hintTop = ban ? .206f : arrange ? .234f : .317f;
            hintRect.anchorMin = hintRect.anchorMax = Vector2.one * .5f;
            hintRect.sizeDelta = Vector2.Scale(hintParent, new Vector2(.713f - .285f, hintTop - hintBottom));
            hintRect.anchoredPosition = Vector2.Scale(hintParent, new Vector2((.285f + .713f) * .5f - .5f,
                (hintBottom + hintTop) * .5f - .5f));

            RenderTeam(left, draft.Own, draft.Opponent, pick && draft.OwnTurn, false, ban);
            RenderTeam(right, draft.Opponent, draft.Own, pick && !draft.OwnTurn, true, ban);
            foreach (var choice in roster)
            {
                bool valid = CanSelect(choice.Id);
                choice.Button.interactable = pick && valid && canAct && draft.OwnTurn;
                choice.Selection.enabled = choice.Id == candidate && pick;
                bool taken = Used(choice.Id);
                bool banned = IsPrebanned(choice.Id);
                choice.SetState(taken ? L("arena.draft.picked") :
                    banned ? L("arena.draft.banned") : null, banned);
            }
            bool canEditPrebans = pre && !draft.Own.submitted && !sending;
            foreach (var choice in grid.Concat(recent))
            {
                choice.SetPrebanMark(pre && prebans.Contains(choice.Id));
                choice.Button.interactable = canEditPrebans;
            }
            foreach (var choice in selected) choice.Button.interactable = canEditPrebans;
            foreach (var choice in revealedOwn.Concat(revealedEnemy)) choice.Button.interactable = false;

            if (arrange) RenderFormation(canAct);
            else foreach (var surface in formationArt) if (surface != null) _ = surface.ShowAsync(null, null);
            if (arrange && draft.phase == "formation" && revealBanCards)
            {
                revealBanCards = false;
                PlayBanCard(left, blueFeedback, draft.Opponent.ban);
                PlayBanCard(right, redFeedback, draft.Own.ban);
            }
            string activeCandidate = draft.OwnTurn ? candidate : draft.previewHeroId;
            string portraitId = pre || arrange ? null : ban
                ? candidate ?? draft.Own.ban ?? (lastPickFeedbackUntil > 0f ? featured : null)
                : !string.IsNullOrEmpty(activeCandidate) ? activeCandidate
                : featured ?? draft.Own.picks?.LastOrDefault() ?? draft.Opponent.picks?.LastOrDefault();
            SetFeatured(portraitId, ban && (candidate != null || draft.Own.ban != null));
            UpdateTimer();
            ApplySearch();
            FitGrid(prebanLayout, gridViewport.rect.width);
            UpdateGridArt();
        }

        private void RenderActions(bool canAct, bool pick, bool ban, bool arrange, bool finishingBan)
        {
            var action = view.Button("action");
            var label = view.Label("actionLabel");
            bool waiting = draft.Own.submitted || finishingBan || (pick && !draft.OwnTurn);
            bool enabled = canAct && (pick || ban ? CanSelect(candidate) : draft.phase == "formation" && formation.Length == 4);
            label.text = L(launching ? "arena.draft.entering" : waiting ? "arena.draft.waiting"
                : arrange ? "arena.draft.battle" : ban ? "arena.draft.complete" : "arena.draft.choose");
            var position = label.rectTransform.anchoredPosition;
            position.x = pick ? -22f : 0f;
            label.rectTransform.anchoredPosition = position;
            var arrow = view.Picture("actionArrow");
            arrow.enabled = pick;
            arrow.color = new Color(.42f, .76f, .106f, enabled ? 1f : .28f);
            ((Image)action.targetGraphic).sprite = ban ? artwork.ActionRed : artwork.ActionGreen;
            var states = action.spriteState;
            states.pressedSprite = ban ? artwork.ActionRedPressed : artwork.ActionGreenPressed;
            action.spriteState = states;
            SetActionState(action, label, enabled, pick && waiting
                ? new Color(.62f, .62f, .62f, .29f) : new Color(.48f, .48f, .48f, .55f));

            var preAction = view.Button("preAction");
            var preLabel = view.Label("preActionLabel");
            preLabel.text = L("arena.draft.choose");
            SetActionState(preAction, preLabel, canAct && prebans.Count == draft.prebanCount,
                new Color(.34f, .34f, .34f, .96f));
        }

        private static void SetActionState(GameButton button, GameText label, bool enabled, Color disabled)
        {
            button.interactable = enabled;
            button.targetGraphic.color = enabled ? Color.white : disabled;
            label.color = enabled ? Color.white : new Color32(132, 126, 130, 255);
        }

        private void ShowConnection()
        {
            view.Node("hostPing").SetActive(localLatency.HasValue);
            int level = localLatency < 120 ? 3 : localLatency < 250 ? 2 : 1;
            for (int i = 1; i <= 3; i++) view.Picture("hostPing" + i).enabled = i == level;
        }

        private void SetAvatar(BindingMap avatar, ArenaPlayer player)
        {
            var portrait = avatar.Require<Image>("portrait");
            var hero = GetArt(player.avatarId);
            if (!avatarArt.TryGetValue(portrait, out var binding))
                avatarArt.Add(portrait, binding = new CharacterArtBinding<Sprite>(visibleArt, sprite =>
                {
                    if (portrait) { portrait.sprite = sprite; portrait.enabled = sprite; }
                }, Debug.LogException));
            if (hero == null) binding.Clear();
            else _ = ArenaArt.BindPortrait(binding, characterArt, hero.Id, card: false);
            ArenaArt.SetAvatar(avatar, player, false);
        }

        private void RenderTeam(Choice[] team, ArenaDraftSeat seat, ArenaDraftSeat opponent, bool active, bool enemy, bool ban, bool readOnly = false)
        {
            int taken = Count(seat.picks);
            for (int index = 0; index < team.Length; index++)
            {
                string id = index < taken ? seat.picks[index] : null;
                var item = team[index];
                string preview = active && index == taken && draft.picksRemainingInWindow > 0
                    ? readOnly || enemy ? draft.previewHeroId : candidate
                    : null;
                var hero = GetArt(id ?? preview);
                if (hero != null && id != null && (enemy || readOnly) && seat.pickedHeroes != null &&
                    index < seat.pickedHeroes.Length && seat.pickedHeroes[index]?.heroId == id)
                    hero = hero.WithStats(seat.pickedHeroes[index]);
                bool provisional = id == null && hero != null;
                item.Set(id, hero, asCard: true, tags: true, levelLabel: true);
                item.UpdateArt(characterArt, visibleArt, !prebanReveal.IsPlaying && draft.phase != "preban");
                item.SetProvisional(provisional);
                bool protect = id != null && id == seat.protectedHeroId;
                bool isBanned = id != null && !ban && (draft.phase is "formation" or "battle") && id == opponent.ban;
                bool highlightedBan = !readOnly && ban && enemy && id != null && id == (candidate ?? draft.Own.ban);
                item.Button.interactable = !readOnly && id != null && (!ban || (enemy && CanSelect(id) && !sending));
                item.Pending.enabled = active && index >= taken && index < taken + draft.picksRemainingInWindow;
                item.Selection.enabled = false;
                bool showSlotProtection = draft.banProtection && index == 2 && hero == null;
                item.Guard.enabled = showSlotProtection;
                if (item.GuardPlate)
                {
                    item.FilledGuard.enabled = protect;
                    item.GuardPlate.enabled = item.GuardCaption.enabled = showSlotProtection;
                    item.GuardCaption.text = L("arena.draft.safeguard");
                }
                item.Mark.enabled = isBanned;
                item.SetState(null, isBanned || highlightedBan);
                item.SetBanTint(isBanned || highlightedBan);
                var plate = (Image)item.Button.targetGraphic;
                plate.overrideSprite = id == null ? null : item.Filled.sprite;
                plate.color = id == null ? new Color32(146, 146, 146, 255) : Color.white;
            }
        }

        private void RenderFormation(bool canAct)
        {
            for (int index = 0; index < positions.Length; index++)
            {
                var item = positions[index];
                string id = index < formation.Length ? formation[index] : null;
                var hero = GetArt(id);
                item.Set(id, hero, asCard: false, tags: true);
                item.SetFormationLevel(hero);
                item.Button.interactable = draft.phase == "formation" && canAct && hero != null;
                item.Selection.enabled = index == swapIndex;
                item.Change.enabled = canAct && swapIndex >= 0 && swapIndex != index;
                formationArt[index] ??= new ArenaHeroSurface(characterArt, visibleArt, modelSurfaces[index],
                    item.Portrait, CharacterSkeletonUse.Model) { FormationAssets = assets };
                _ = formationArt[index].ShowAsync(hero?.Id, hero?.Element);
            }
        }

        private void SetFeatured(string id, bool ban)
        {
            string filter = ban ? "ban" : "";
            if (string.IsNullOrEmpty(id)) id = "";
            if (featuredBan == id + filter) return;
            featuredBan = id + filter;
            var hero = GetArt(id);
            var fallback = view.Picture("featuredFallback");
            var surface = view.Surface("featured");
            Color tone = ban ? new Color(.43f, .43f, .43f, 1) : Color.white;
            surface.color = fallback.color = tone;
            featureReady = ShowFeatureAsync(featureArt, hero, featuredBan, ban);
        }

        private async Task ShowFeatureAsync(ArenaHeroSurface slot, ArenaDraftArt.Hero hero, string key, bool ban)
        {
            await slot.ShowAsync(hero?.Id, null);
            if (featureArt == slot && featuredBan == key) feature.SetDesaturation(ban ? .72f : 0f);
        }

        private async Task PlayFeatureSelectionAsync()
        {
            var ready = featureReady;
            var owner = visibleArt;
            await ready;
            if (ready == featureReady && owner != null && !owner.Token.IsCancellationRequested)
                feature.PlaySelectionFeedback();
        }

        private void Select(string id, Choice clicked = null)
        {
            if (observing) return;
            if (!CanSelect(id) || sending || (draft.phase == "pick" && !draft.OwnTurn)) return;
            if (draft.phase == "preban")
            {
                if (!prebans.Remove(id))
                {
                    if (prebans.Count == draft.prebanCount) { GameUiFeedback.Play(view.Button("preAction"), GameUiFeedback.Sound.Blocked); return; }
                    prebans.Add(id);
                    clicked?.SetPrebanMark(true, impact: true);
                }
                SyncChips(selected, "preSelected", prebans);
            }
            else
            {
                candidate = id; featured = id;
                int selectedIndex = Array.FindIndex(visibleRoster, row => row.Id == id);
                if (draft.phase == "pick" && selectedIndex >= 0)
                {
                    rosterScrollController.Focus(selectedIndex);
                    PublishPreview(id);
                }
            }
            Render();
        }

        private void SelectTeamHero(string id, bool enemy)
        {
            if (id == null) return;
            if (enemy && draft.phase == "ban") { Select(id); return; }
            if (draft.phase == "pick" && candidate == null) { featured = id; Render(); }
        }

        private bool CanSelect(string id)
        {
            if (string.IsNullOrEmpty(id) || draft == null || draft.Own.submitted) return false;
            return draft.phase switch
            {
                "preban" => eligible.Contains(id),
                "pick" => eligible.Contains(id) && !Used(id) && !IsPrebanned(id),
                "ban" => (draft.Opponent.picks ?? Empty).Contains(id) && draft.Opponent.protectedHeroId != id,
                _ => false
            };
        }

        private bool IsPrebanned(string id) => (draft.Own.prebans ?? Empty).Contains(id) ||
            (draft.Opponent.prebans ?? Empty).Contains(id);

        private bool Used(string id) => (draft.Own.picks ?? Empty).Contains(id) || (draft.Opponent.picks ?? Empty).Contains(id);

        private void Swap(int index)
        {
            if (observing) return;
            if (sending || draft.Own.submitted || index >= formation.Length) return;
            if (swapIndex < 0) swapIndex = index;
            else
            {
                (formation[swapIndex], formation[index]) = (formation[index], formation[swapIndex]);
                swapIndex = -1;
            }
            Render();
        }

        private async Task SubmitAsync()
        {
            if (observing) return;
            if (sending || launching || prebanReveal.IsPlaying || draft.Own.submitted || (draft.phase == "formation" && banIntroPlaying)) return;
            string phase = draft.phase;
            var ids = phase switch
            {
                "preban" when prebans.Count == draft.prebanCount => prebans.ToArray(),
                "pick" when draft.OwnTurn && CanSelect(candidate) => new[] { candidate },
                "ban" when CanSelect(candidate) => new[] { candidate },
                "formation" when formation.Length == 4 => formation.ToArray(),
                _ => null
            };
            if (ids == null) return;
            var owner = scope;
            var action = new ArenaDraftAction { requestId = Guid.NewGuid().ToString("N"), draftId = draft.id,
                kind = phase, heroIds = ids, version = draft.version };
            sending = true;
            Render();
            try
            {
                var next = await api.SubmitDraftAsync(draft.roomId, action, owner.Token);
                owner.Token.ThrowIfCancellationRequested();
                if (phase == "preban" && next != null)
                {
                    var history = ids.Concat(PlayerPrefs.GetString(RecentKey, "").Split(','))
                        .Where(art.ContainsKey).Distinct().Take(8);
                    PlayerPrefs.SetString(RecentKey, string.Join(",", history));
                }
                if (phase == "pick") candidate = null;
                Adopt(next ?? throw new ArenaRequestException("invalid_response"));
            }
            catch (OperationCanceledException) when (owner.Token.IsCancellationRequested) { }
            catch (ArenaRequestException error)
            {
                if (!owner.Token.IsCancellationRequested) view.Label("status").text = ArenaError.Text(locale, error);
            }
            finally
            {
                if (scope == owner) { sending = false; Render(); }
            }
        }

        private void UpdateTimer()
        {
            float now = Time.unscaledTime;
            float pulse = Mathf.SmoothStep(0f, 1f, Mathf.Abs(Mathf.Repeat(now, 1f) * 2f - 1f));
            foreach (var card in left) card.AnimatePick(pulse);
            foreach (var card in right) card.AnimatePick(pulse);

            double remaining = deadline == default ? -1 : (deadline - DateTimeOffset.UtcNow).TotalSeconds;
            int picksTaken = Count(draft?.Own.picks) + Count(draft?.Opponent.picks);
            // Opening and closing single picks use 30 seconds; the shared two-pick window is 60.
            if (draft?.phase == "pick" && picksTaken != lastPickCount)
            {
                if (draft.activeSide != lastPickSide || lastPickCount < 0)
                    pickWindowSeconds = picksTaken == 0 || picksTaken == 9 ? 30 : 60;
                lastPickCount = picksTaken;
                lastPickSide = draft.activeSide;
            }
            float fraction = remaining < 0 ? 0 : Mathf.Clamp01((float)(remaining / (draft?.phase == "pick" ? pickWindowSeconds : 30)));
            view.Picture("blue").fillAmount = view.Picture("red").fillAmount = fraction;
            int seconds = deadline == default ? -1 : Math.Max(0, (int)Math.Ceiling(remaining));
            if (seconds == lastSecond) return;
            lastSecond = seconds;
            int shown = seconds < 100 ? seconds : 90 + seconds % 10;
            timerText.text = preTimerText.text = seconds < 0 ? "" : shown.ToString(CultureInfo.InvariantCulture);
        }

        private void BindClocks(BindingScope owner)
        {
            var font = artwork.ScoreFont;
            if (!font) throw new InvalidOperationException("Missing the draft score clock font.");
            Bind(timerText, digits);
            Bind(preTimerText, preDigits);

            void Bind(GameText label, Image[] original)
            {
                BitmapDigitLayout.Configure(label, font);
                var positions = new Rect[2];
                foreach (var image in original) image.enabled = false;
                void Fit(TMPro.TMP_TextInfo text)
                {
                    for (int index = 0; index < text.characterCount; index++)
                    {
                        var slot = original[text.characterCount == 1 ? 2 : index];
                        var source = font.characterLookupTable[text.characterInfo[index].character].glyph.glyphRect;
                        var bounds = slot.GetPixelAdjustedRect();
                        float scale = Mathf.Min(bounds.width / source.width, bounds.height / source.height);
                        var size = new Vector2(source.width, source.height) * scale;
                        var corner = bounds.min + Vector2.Scale(bounds.size - size, slot.rectTransform.pivot);
                        Vector2 lowerLeft = label.rectTransform.InverseTransformPoint(slot.rectTransform.TransformPoint(corner));
                        Vector2 upperRight = label.rectTransform.InverseTransformPoint(slot.rectTransform.TransformPoint(corner + size));
                        positions[index] = Rect.MinMaxRect(lowerLeft.x, lowerLeft.y, upperRight.x, upperRight.y);
                    }
                    BitmapDigitLayout.Place(text, positions);
                }
                label.OnPreRenderText += Fit;
                owner.Add(() => { if (label) label.OnPreRenderText -= Fit; });
            }
        }

        private static void FitGrid(GridLayoutGroup layout, float width)
        {
            if (width <= 0f || !layout.gameObject.activeInHierarchy) return;
            var columns = layout.constraintCount;
            float cell = (width - (columns - 1) * layout.spacing.x) / columns;
            if (Mathf.Abs(layout.cellSize.x - cell) > .5f)
                layout.cellSize = new Vector2(cell, cell * 1.035f);
        }

        private void ApplySearch()
        {
            Filter(roster, view.Search("search").text);
            var filtered = rosterFilter.Order(roster.Where(row => row.Button.gameObject.activeSelf), row => art[row.Id]).ToArray();
            bool changed = !visibleRoster.SequenceEqual(filtered);
            if (changed)
            {
                visibleRoster = filtered;
                lastRosterOffset = float.NaN;
                lastRosterFocus = -1;
            }
            view.Node("rosterEmpty").SetActive(visibleRoster.Length == 0);
            LayoutRoster();
            if (changed) rosterScrollController.ResetMotion();
            Filter(grid, view.Search("preSearch").text);
            int index = 0;
            gridLayoutDirty = true;
            foreach (var choice in prebanFilter.Order(grid, row => art[row.Id]))
            {
                var row = choice.Button.transform;
                if (row.GetSiblingIndex() != index) row.SetSiblingIndex(index);
                index++;
            }
        }

        private void Filter(List<Choice> list, string query)
        {
            string term = query?.Trim() ?? "";
            foreach (var choice in list)
            {
                var hero = art[choice.Id];
                bool matches = term.Length == 0 || hero.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    hero.Id.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
                if (ReferenceEquals(list, roster)) matches &= rosterFilter.Matches(hero);
                if (ReferenceEquals(list, grid)) matches &= prebanFilter.Matches(hero);
                if (!matches) choice.DropArt();
                if (choice.Button.gameObject.activeSelf != matches) choice.Button.gameObject.SetActive(matches);
            }
        }

        private void LayoutRoster()
        {
            var scroll = rosterScroll;
            float width = scroll.viewport.rect.width, height = scroll.viewport.rect.height;
            if (width <= 8f || height <= 0f || rosterScrollController == null) return;
            float step = rosterScrollController.LayoutCards(visibleRoster.Length, view.Layout.rect.height, rosterFilter.Compact);
            float offset = scroll.content.anchoredPosition.y;
            bool showing = (draft?.phase is "pick" or "ban") && !prebanReveal.IsPlaying && scroll.gameObject.activeInHierarchy;
            if (lastShowingRoster == showing && Mathf.Abs(lastRosterOffset - offset) < .02f && lastRosterWidth == width && lastRosterHeight == height &&
                lastRosterStep == step) return;
            lastShowingRoster = showing;
            lastRosterOffset = offset;
            lastRosterWidth = width;
            lastRosterHeight = height;
            lastRosterStep = step;
            int nearest = rosterScrollController.Nearest;
            for (int i = 0; i < visibleRoster.Length; i++)
            {
                var row = visibleRoster[i];
                var rect = (RectTransform)row.Button.transform;
                FocusedRosterPresentation.Place(rosterScrollController, rect, i, step);
                row.UpdateArt(characterArt, visibleArt, showing && InViewport(rect, scroll.viewport, step));
            }
            if (visibleRoster.Length == 0 || nearest == lastRosterFocus) return;
            lastRosterFocus = nearest;
            FocusedRosterScroll.RaiseNearest(visibleRoster.Length, nearest, RaiseRosterCard);
        }

        private bool lastShowingRoster;
        internal static bool InsideViewport(float bottom, float top, float min, float max, float buffer) =>
            top >= min - buffer && bottom <= max + buffer;

        private static bool InViewport(RectTransform rect, RectTransform viewport, float buffer)
        {
            var bounds = rect.rect;
            float bottom = viewport.InverseTransformPoint(rect.TransformPoint(new Vector2(0, bounds.yMin))).y;
            float top = viewport.InverseTransformPoint(rect.TransformPoint(new Vector2(0, bounds.yMax))).y;
            return InsideViewport(bottom, top, viewport.rect.yMin, viewport.rect.yMax, buffer);
        }

        private bool gridLayoutDirty;
        private Vector2 measuredGridCell, measuredGridViewport;
        private float lastGridOffset = float.NaN;
        private bool showingGrid;

        private void UpdateGridArt()
        {
            bool pre = draft?.phase == "preban" && prebanLayout.gameObject.activeInHierarchy;
            var content = (RectTransform)prebanLayout.transform;
            bool rebuild = gridLayoutDirty || measuredGridCell != prebanLayout.cellSize || measuredGridViewport != gridViewport.rect.size;
            if (pre && rebuild)
            {
                // Newly instantiated grid cells share the template position until the layout pass.
                LayoutRebuilder.ForceRebuildLayoutImmediate(content);
                measuredGridCell = prebanLayout.cellSize;
                measuredGridViewport = gridViewport.rect.size;
                gridLayoutDirty = false;
            }
            float offset = content.anchoredPosition.y;
            if (showingGrid != pre || pre && (rebuild || !Mathf.Approximately(lastGridOffset, offset)))
            {
                showingGrid = pre;
                lastGridOffset = offset;
                float buffer = prebanLayout.cellSize.y + prebanLayout.spacing.y;
                foreach (var row in grid)
                    row.UpdateArt(characterArt, visibleArt, pre && row.Button.gameObject.activeInHierarchy &&
                        InViewport((RectTransform)row.Button.transform, gridViewport, buffer));
            }
            foreach (var row in recent) row.UpdateArt(characterArt, visibleArt, draft?.phase == "preban");
            foreach (var row in selected) row.UpdateArt(characterArt, visibleArt, draft?.phase == "preban");
            foreach (var row in revealedOwn) row.UpdateArt(characterArt, visibleArt, true);
            foreach (var row in revealedEnemy) row.UpdateArt(characterArt, visibleArt, true);
        }

        private void RaiseRosterCard(int index) => visibleRoster[index].Button.transform.SetAsLastSibling();

        private bool CanFocusRosterIndex(int index) => !CanPreviewRoster || CanSelect(visibleRoster[index].Id);

        private void FocusRosterIndex(int index)
        {
            if (CanPreviewRoster) Select(visibleRoster[index].Id);
        }

        private bool CanPreviewRoster => draft?.phase == "pick" && draft.OwnTurn && !sending && !prebanReveal.IsPlaying;

        private void PublishPreview(string heroId)
        {
            if (observing) return;
            if (!CanPreviewRoster || scope.Token.IsCancellationRequested) return;
            previewSequence = Math.Max(previewSequence, draft.previewSequence) + 1;
            var request = new ArenaDraftPreview
            {
                draftId = draft.id, version = draft.version, sequence = previewSequence, heroId = heroId
            };
            _ = PublishPreviewAsync(draft.roomId, request, scope.Token);
        }

        private async Task PublishPreviewAsync(string roomId, ArenaDraftPreview request, CancellationToken token)
        {
            try
            {
                var next = await api.PreviewDraftAsync(roomId, request, token);
                if (!token.IsCancellationRequested && next != null) Adopt(next);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (ArenaRequestException) { } // A preview may race a turn change; the authoritative poll still runs.
            catch (Exception error) { Debug.LogException(error); }
        }

        private void WatchSearch(string key)
        {
            var input = view.Search(key);
            UnityAction<string> changed = _ => ApplySearch();
            input.onValueChanged.AddListener(changed);
            scope.Add(() => { if (input) input.onValueChanged.RemoveListener(changed); });
        }

        private void AddHero(List<Choice> list, string template, Transform parent, string id)
        {
            var row = UnityEngine.Object.Instantiate(view.Node(template), parent, false);
            row.name = global::AstralOath.Client.Core.NodeLabel.Format(id);
            bool rosterCard = template == "row";
            var card = new Choice(row.GetComponent<BindingMap>(), artwork, rosterCard: rosterCard,
                prebanArt: template == "gridCell" ? artwork : null);
            card.Set(id, GetArt(id), asCard: rosterCard, tags: template != "chip");
            UnityAction select = () => Select(card.Id, card);
            if (!observing) card.Button.onClick.AddListener(select);
            else { card.Button.enabled = false; card.Button.interactable = false; }
            list.Add(card);
            row.SetActive(true);
        }

        private void SyncChips(List<Choice> chips, string parent, IReadOnlyList<string> heroes)
        {
            if (chips.Select(item => item.Id).SequenceEqual(heroes)) return;
            Release(chips);
            string template = parent == "preSelected" ? "gridCell" : "chip";
            foreach (string id in heroes) if (art.ContainsKey(id)) AddHero(chips, template, view.Node(parent).transform, id);
        }

        private void Listen(GameButton button, Func<Task> handler)
        {
            UnityAction click = async () =>
            {
                try { await handler(); }
                catch (Exception error) { Debug.LogException(error); }
            };
            button.onClick.AddListener(click);
            scope.Add(() => { if (button) button.onClick.RemoveListener(click); });
        }

        public void Dispose()
        {
            pickVoice.Stop();
            foreach (var card in grid) card.ReleasePreban();
            foreach (var card in recent) card.ReleasePreban();
            featureArt?.Dispose();
            foreach (var slot in formationArt) slot?.Dispose();
            feature.Dispose();
            blueGuide.Dispose();
            redGuide.Dispose();
            banFeedback.Dispose();
            prebanReveal.Dispose();
            foreach (var effect in blueFeedback) effect.Dispose();
            foreach (var effect in redFeedback) effect.Dispose();
            foreach (var model in modelSurfaces) model.Dispose();
        }

        private void Close()
        {
            pickVoice.Stop();
            rosterFilter.Close();
            prebanFilter.Close();
            battlePreload?.Dispose();
            battlePreload = null;
            visibleArt?.Dispose();
            visibleArt = null;
            scope = null;
            visibleRoster = Array.Empty<Choice>();
            feature.Clear();
            blueGuide.Clear();
            redGuide.Clear();
            banFeedback.Clear();
            foreach (var effect in blueFeedback) effect.Clear();
            foreach (var effect in redFeedback) effect.Clear();
            foreach (var model in modelSurfaces) model.Clear();
            featureArt?.Dispose();
            featureArt = null;
            for (int i = 0; i < formationArt.Length; i++) { formationArt[i]?.Dispose(); formationArt[i] = null; }
            avatarArt.Clear();
            foreach (var card in left.Concat(right)) card.DropArt();
            prebanReveal.Clear();
            Release(roster); Release(grid); Release(selected); Release(revealedOwn); Release(revealedEnemy); Release(recent);
            if (view.Root) view.Hide();
        }

        private static void Release(List<Choice> list)
        {
            foreach (var item in list)
            {
                item.DropArt();
                item.ReleasePreban();
                if (!item.Button) continue;
                item.Button.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(item.Button.gameObject);
            }
            list.Clear();
        }

        private ArenaDraftArt.Hero[] RevealHeroes(string[] ids) =>
            (ids ?? Empty).Select(GetArt).Where(hero => hero != null).ToArray();

        // heroes（ArenaDraftHeroInfo[]）为己方持有英雄的冻结快照。返回 void，仅本人名册显示实例的刻印和保护标记。
        private void ApplyStats(ArenaDraftHeroInfo[] heroes)
        {
            if (heroes == null) return;
            foreach (var stats in heroes)
                if (stats?.heroId != null && art.TryGetValue(stats.heroId, out var hero))
                    art[stats.heroId] = hero.WithStats(stats, stats.imprintRank > 0
                        ? ImprintIcon?.Invoke(hero.BaseStars, stats.imprintRank) : null, stats.locked ? RosterLock : null);
        }

        private ArenaDraftArt.Hero GetArt(string id) => id != null && art.TryGetValue(id, out var hero) ? hero : null;
        private string L(string key) => locale.Resolve(key);
        private static int Count(string[] items) => items?.Length ?? 0;

        private sealed class Choice
        {
            internal string Id { get; private set; }
            internal readonly GameButton Button;
            internal readonly Image Portrait, Selection, Guard, Mark, Filled;
            internal RawImage Model;
            private readonly Image element, role, dim;
            internal readonly Image GuardPlate, FilledGuard, Change, Pending;
            internal readonly GameText GuardCaption;
            private readonly CanvasGroup levelVisibility, starVisibility;
            private readonly GameText levelValue, speed;
            private readonly ArenaDraftArt gradeArt;
            private readonly Image[] grade;
            private readonly Image pickedIcon, bannedIcon;
            private readonly GameText title, stars, state;
            private readonly RawImage prebanSurface;
            private readonly ArenaDraftArt prebanArt;
            private ArenaDraftPortrait prebanEffect;
            private bool marked;
            private const float StampImpactSeconds = .20f;
            private static readonly int StampFlash = Shader.PropertyToID("_WhiteFlash");
            private float stampElapsed = StampImpactSeconds;
            private ArenaDraftArt.Hero displayedHero;
            private bool provisional, cardArt;
            private string boundArtId;
            private CharacterArtBinding<Sprite> binding;

            internal void DropArt()
            {
                binding?.Dispose();
                binding = null;
                boundArtId = null;
                if (Portrait) { Portrait.sprite = null; Portrait.enabled = false; }
            }

            internal void UpdateArt(CharacterUiArt art, BindingScope owner, bool visible)
            {
                if (!visible || !Button.gameObject.activeInHierarchy || displayedHero == null)
                {
                    if (binding != null) DropArt();
                    return;
                }
                if (boundArtId == displayedHero.Id) return;
                binding ??= new CharacterArtBinding<Sprite>(owner, sprite =>
                {
                    if (!Portrait) return;
                    Portrait.sprite = sprite;
                    Portrait.enabled = sprite;
                    if (!sprite) return;
                    // 名册横卡的原图宽度各不相同。首次加载和重新入屏均在贴图就绪后保持右边缘。
                    if (speed) HeroRosterCard.FitPortrait(Portrait);
                    else if (levelVisibility)
                    {
                        var rect = Portrait.rectTransform;
                        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                            rect.rect.height * sprite.rect.width / sprite.rect.height);
                    }
                }, error => { boundArtId = null; Debug.LogException(error); });
                string id = boundArtId = displayedHero.Id;
                _ = ArenaArt.BindPortrait(binding, art, id, cardArt);
            }
            internal Choice(BindingMap map, ArenaDraftArt artwork, bool teamSlot = false, bool protectedSlot = false,
                bool miniature = false, bool rosterCard = false, ArenaDraftArt prebanArt = null)
            {
                map.GetComponent<DraftCardLayout>()?.Arrange();
                gradeArt = artwork;
                Button = map.Require<GameButton>("button");
                Portrait = map.Require<Image>("portrait");
                Portrait.sprite = null;
                Portrait.enabled = false;
                Selection = map.Require<Image>("selection");
                Guard = map.Require<Image>("guard");
                Mark = map.Require<Image>("mark");
                Filled = map.Require<Image>("filled");
                element = map.Require<Image>("element");
                role = map.Require<Image>("role");
                title = map.Require<GameText>("name");
                stars = map.Require<GameText>("stars");
                state = map.Require<GameText>("state");
                dim = map.Require<Image>("dim");
                if (teamSlot)
                {
                    levelVisibility = map.Require<GameObject>("levelRoot").GetComponent<CanvasGroup>();
                    starVisibility = map.Require<GameObject>("starRoot").GetComponent<CanvasGroup>();
                    levelValue = map.Require<GameText>("levelValue");
                    grade = Enumerable.Range(0, 6).Select(index => map.Require<Image>("star" + index)).ToArray();
                    Pending = map.Require<Image>("pending");
                    if (protectedSlot)
                    {
                        GuardPlate = map.Require<Image>("guardPlate");
                        FilledGuard = map.Require<Image>("filledGuard");
                        GuardCaption = map.Require<GameText>("guardCaption");
                    }
                }
                if (miniature) Change = map.Require<Image>("change");
                if (rosterCard)
                {
                    speed = map.Require<GameText>("speed");
                    speed.enabled = true;
                    map.Require<GameText>("power").enabled = false;
                    map.Require<GameText>("rosterLevel").enabled = false;
                    grade = Enumerable.Range(0, 6).Select(index => map.Require<Image>("star" + index)).ToArray();
                    pickedIcon = map.Require<Image>("pickedIcon");
                    bannedIcon = map.Require<Image>("bannedIcon");
                }
                if (prebanArt)
                {
                    this.prebanArt = prebanArt;
                    prebanSurface = map.Require<RawImage>("prebanEffect");
                    grade = Enumerable.Range(0, 6).Select(index => map.Require<Image>("star" + index)).ToArray();
                }
            }

            // id（string）和 hero（ArenaDraftArt.Hero）标识当前英雄。asCard、tags、levelLabel（bool）
            // 分别控制横卡、职业属性标签与等级标题。返回 void，复用横卡时同步清理空档位。
            internal void Set(string id, ArenaDraftArt.Hero hero, bool asCard, bool tags, bool levelLabel = false)
            {
                if (Id == id && displayedHero == hero) return;
                Id = id;
                displayedHero = hero;
                if (levelVisibility)
                {
                    levelVisibility.gameObject.SetActive(hero != null);
                    starVisibility.gameObject.SetActive(hero != null);
                    if (hero != null)
                    {
                        levelValue.text = Mathf.Clamp(hero.Level, 0, 99).ToString(CultureInfo.InvariantCulture);
                        PaintGrade(hero.Stars, hero.Awakenings);
                    }
                }
                cardArt = asCard;
                title.text = levelLabel && hero != null ? "Lv." + hero.Level : asCard ? hero?.Name ?? "" : "";
                element.sprite = hero?.ElementIcon;
                role.sprite = hero?.ClassIcon;
                element.enabled = tags && element.sprite;
                role.enabled = tags && role.sprite;
                stars.text = "";
                if (speed)
                {
                    if (hero != null) SetRosterDetails(hero);
                    var map = Button.GetComponent<BindingMap>();
                    HeroGradeStars.ShowImprint(map, hero?.ImprintBadge);
                    HeroGradeStars.ShowLock(map, hero?.LockBadge);
                }
                if (prebanSurface && hero != null) SetPrebanGrade(hero);
            }

            private void PaintGrade(int stars, int awakenings)
            {
                for (int index = 0; index < grade.Length; index++)
                    HeroGradeStars.Paint(grade[index], index, stars, awakenings, gradeArt.GradeGold, gradeArt.GradeAwakened);
            }

            private void SetPrebanGrade(ArenaDraftArt.Hero hero)
            {
                int count = Mathf.Clamp(hero.BaseStars > 0 ? hero.BaseStars : hero.Stars, 1, grade.Length);
                for (int index = 0; index < grade.Length; index++)
                {
                    var star = grade[index];
                    HeroGradeStars.Paint(star, index, count, 0, gradeArt.GradeGold, gradeArt.GradeAwakened);
                }
                var layout = Button.GetComponent<DraftCardLayout>();
                if (!layout) throw new InvalidOperationException("Preban card requires its native-size semantic content owner.");
                layout.ShowGrade(count);
            }

            internal void SetPrebanMark(bool visible, bool impact = false)
            {
                if (marked == visible) return;
                marked = visible;
                if (marked)
                {
                    stampElapsed = impact ? 0f : StampImpactSeconds;
                    AdvancePreban(0f);
                }
                else ReleasePreban();
            }

            internal void AdvancePreban(float seconds)
            {
                if (!marked) return;
                if (!prebanSurface.gameObject.activeInHierarchy) { ReleasePreban(); return; }
                if (prebanEffect == null)
                {
                    prebanEffect = new ArenaDraftPortrait(prebanSurface, nativeEffectSize: new Vector2(660f, 684f),
                        centralBanLight: true, prebanCell: true);
                    if (!prebanEffect.Show(prebanArt.Preban.MakeSource(), animation: "loop")) return;
                }
                prebanEffect.Tick(seconds);
                if (stampElapsed >= StampImpactSeconds) return;
                stampElapsed = Mathf.Min(StampImpactSeconds, stampElapsed + seconds);
                float t = stampElapsed / StampImpactSeconds;
                float scale = t < .32f ? Mathf.SmoothStep(.88f, 1.04f, t / .32f)
                    : Mathf.SmoothStep(1.04f, 1f, (t - .32f) / .68f);
                // Zoom the sampled stamp inside a fixed target so the short pulse allocates no new textures.
                float span = 1f / scale;
                prebanSurface.uvRect = new Rect((1f - span) * .5f, (1f - span) * .5f, span, span);
                prebanSurface.material.SetFloat(StampFlash, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.15f, .8f, t)));
            }

            internal void ReleasePreban()
            {
                prebanEffect?.Dispose();
                prebanEffect = null;
                stampElapsed = StampImpactSeconds;
                if (prebanSurface) prebanSurface.uvRect = new Rect(0f, 0f, 1f, 1f);
            }

            internal void SetProvisional(bool value)
            {
                if (provisional == value) return;
                provisional = value;
                SetPickCardOpacity(value ? .18f : 1f);
            }

            internal void AnimatePick(float pulse)
            {
                // Native blue_idle/red_idle fade from 255 to about 53 and back in one second.
                if (Pending.enabled) SetOpacity(Pending, Mathf.Lerp(.207f, 1f, pulse));
                if (provisional) SetPickCardOpacity(Mathf.Lerp(.17f, .48f, pulse));
            }

            internal void SetBanTint(bool banned)
            {
                Button.targetGraphic.color = banned ? new Color(.37f, .37f, .37f) : Color.white;
                if (provisional) return;
                Portrait.color = role.color = element.color = banned ? new Color(.34f, .34f, .34f) : Color.white;
                levelVisibility.alpha = starVisibility.alpha = banned ? .46f : 1f;
            }

            private void SetPickCardOpacity(float opacity)
            {
                SetOpacity(Portrait, opacity);
                SetOpacity(role, opacity);
                SetOpacity(element, opacity);
                levelVisibility.alpha = starVisibility.alpha = opacity;
            }

            private static void SetOpacity(Graphic graphic, float opacity)
            {
                var color = graphic.color;
                color.a = opacity;
                graphic.color = color;
            }

            private void SetRosterDetails(ArenaDraftArt.Hero hero)
            {
                int value = Mathf.Clamp(hero.Speed, 0, 999);
                speed.text = value.ToString(CultureInfo.InvariantCulture);
                PaintGrade(hero.Stars, hero.Awakenings);
            }

            internal void SetFormationLevel(ArenaDraftArt.Hero hero)
            {
                stars.text = "";
                title.text = hero == null ? "" : hero.Level.ToString(CultureInfo.InvariantCulture);
            }

            internal void SetState(string value, bool banned = false)
            {
                bool caption = !string.IsNullOrEmpty(value);
                state.text = value ?? "";
                state.color = banned ? new Color32(255, 145, 134, 255) : new Color32(140, 205, 94, 255);
                state.gameObject.SetActive(caption);
                dim.gameObject.SetActive(caption || banned);
                dim.color = banned ? new Color(.22f, .040f, .041f, .72f) : new Color(.012f, .022f, .055f, .62f);
                title.enabled = !caption;
                role.enabled = role.sprite && !caption;
                if (pickedIcon) pickedIcon.gameObject.SetActive(caption && !banned);
                if (bannedIcon) bannedIcon.gameObject.SetActive(banned);
            }
        }
    }
}
