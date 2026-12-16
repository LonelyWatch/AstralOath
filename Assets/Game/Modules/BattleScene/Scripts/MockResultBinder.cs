using System;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using AstralOath.Shared.Battle;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    internal sealed class MockResultBinder : IDisposable
    {
        readonly BindingScope scope = new BindingScope(CancellationToken.None);
        readonly ISkeletonPlayer emblem;
        readonly MockResult view;
        bool disposed;

        internal MockResultBinder(Transform parent, BattleOnlineTransitionAssets assets,
            BattleOnlineTransitionAssets.Copy copy, BattleSnapshot snapshot, BattleOnlinePlayers players,
            Action confirm, string realmName = null)
        {
            if (snapshot == null || snapshot.Outcome == BattleOutcome.InProgress)
                throw new ArgumentException("A terminal authoritative snapshot is required.");
            if (!assets.mockResultPrefab || string.IsNullOrWhiteSpace(copy.resultWinner))
                throw new InvalidOperationException("Mock-arena winner assets and localization are incomplete.");
            var instance = UnityEngine.Object.Instantiate(assets.mockResultPrefab, parent, false);
            instance.name = NodeLabel.Format("MockResult");
            scope.Add(() => { if (instance) { instance.SetActive(false); UnityEngine.Object.Destroy(instance); } });
            try
            {
                view = new MockResult();
                view.Bind(instance);
                var canvas = instance.GetComponent<Canvas>();
                var owner = parent.GetComponentInParent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingLayerID = owner.sortingLayerID;
                canvas.sortingOrder = 31002;
                Canvas.willRenderCanvases += view.FitLayout;
                scope.Add(() => Canvas.willRenderCanvases -= view.FitLayout);
                var map = view.Map;
                var winnerLayer = map.Require<Canvas>("winnerLayer");
                winnerLayer.overrideSorting = true;
                winnerLayer.sortingLayerID = canvas.sortingLayerID;
                winnerLayer.sortingOrder = canvas.sortingOrder + 2;
                bool draw = snapshot.Outcome == BattleOutcome.Draw;
                map.Require<GameText>("winnerLabel").text = draw ? copy.resultDraw : copy.resultWinner;
                var drawTitle = map.Require<GameText>("drawTitle");
                drawTitle.text = copy.resultDraw;
                drawTitle.gameObject.SetActive(draw);
                map.Require<GameText>("confirmLabel").text = copy.resultConfirm;
                map.Require<GameButton>("confirm").Bind(scope, ignored => { confirm(); return System.Threading.Tasks.Task.CompletedTask; });
                var avatarRoot = map.Require<RectTransform>("avatarRoot");
                avatarRoot.gameObject.SetActive(!draw);
                map.Require<UnityEngine.UI.Image>("rank").gameObject.SetActive(false);
                // No PvP tier exists in the account contract. Keep the real avatar centered.
                avatarRoot.anchoredPosition = new Vector2(0, avatarRoot.anchoredPosition.y);
                var name = map.Require<GameText>("winnerName");
                name.gameObject.SetActive(!draw);
                if (!draw)
                {
                    if (players == null) throw new InvalidOperationException("Authoritative match players are required.");
                    bool local = snapshot.Outcome == BattleOutcome.AllyVictory;
                    name.text = local ? players.LocalName : players.OpponentName;
                    PlayerAvatar.FromInstance(map.Require<BindingMap>("avatarMap").gameObject)
                        .Set(local ? players.LocalAvatar : players.OpponentAvatar);
                    emblem = assets.resultEmblem.Create(map.Require<RectTransform>("emblem"), "MockResultEmblem",
                        .75f * .90f, canvas.sortingOrder + 1);
                    scope.Add(emblem.Dispose);
                    emblem.Root.SetActive(true);
                    emblem.Play("victory_instant", false);
                    emblem.Tick(0);
                    var audio = instance.GetComponent<AudioSource>();
                    audio.clip = assets.resultVictory;
                    var playback = UiAudioPlayback.Play(audio, audio.clip, AudioBus.Battle);
                    if (playback) scope.Add(() => UiAudioPlayback.End(ref playback));
                }
                var realm = map.Require<GameText>("realmName");
                string actualRealm = realmName ?? players?.RealmName;
                realm.text = actualRealm ?? "";
                realm.gameObject.SetActive(!draw && !string.IsNullOrWhiteSpace(actualRealm));
                map.Require<UnityEngine.UI.Image>("realmIcon").gameObject.SetActive(realm.gameObject.activeSelf);
            }
            catch { scope.Dispose(); throw; }
        }

        internal void Tick(float delta)
        {
            if (disposed || emblem == null) return;
            emblem.Tick(Mathf.Max(0, delta));
            if (emblem.CurrentAnimation == "victory_instant" && emblem.Time >= emblem.Duration)
                emblem.Play("victory_loop", true);
        }
        public void Dispose() { if (disposed) return; disposed = true; scope.Dispose(); }
    }
}
