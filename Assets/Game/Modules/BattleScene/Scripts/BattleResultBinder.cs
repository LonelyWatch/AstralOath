using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    internal sealed class BattleResultBinder : IDisposable
    {
        private readonly BindingScope scope = new BindingScope(CancellationToken.None);
        private readonly ISkeletonPlayer emblem;
        private readonly string loop;

        internal sealed class Unit
        {
            internal readonly BattleSlot Slot;
            internal readonly string DefinitionId;
            internal readonly BattleContribution Contribution;

            internal Unit(BattleSlot slot, string id, BattleContribution contribution)
            {
                Slot = slot;
                DefinitionId = id;
                Contribution = contribution;
            }
        }

        internal BattleResultBinder(Transform parent, BattleOnlineTransitionAssets assets, BattleOnlineTransitionAssets.Copy copy,
            BattleSnapshot snapshot, IReadOnlyDictionary<string, Sprite> sprites, Action confirm, bool partyOnly=false)
            : this(parent, assets, copy, snapshot.Outcome, snapshot.Units.Select(u => new Unit(u.Slot, u.DefinitionId, u.Contribution)).ToArray(),
                id => sprites[id + "_s"], confirm, partyOnly, statisticsOnly:partyOnly) { }

        internal BattleResultBinder(Transform parent, BattleOnlineTransitionAssets assets, BattleOnlineTransitionAssets.Copy copy,
            BattleOutcome outcome, Unit[] participants, Func<string, Sprite> portrait, Action confirm, bool partyOnly, bool statisticsOnly)
        {
            if (outcome is not (BattleOutcome.AllyVictory or BattleOutcome.EnemyVictory or BattleOutcome.Draw))
                throw new ArgumentException("A terminal battle snapshot is required.");
            var instance = UnityEngine.Object.Instantiate(assets.resultPrefab, parent, false);
            instance.name = global::AstralOath.Client.Core.NodeLabel.Format(assets.resultPrefab.name);
            scope.Add(() =>
            {
                if (!instance) return;
                instance.SetActive(false);
                instance.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(instance);
            });
            try
            {
                var view = new BattleResult();
                view.Bind(instance);
                Canvas.willRenderCanvases += view.FitEmblemLayout;
                scope.Add(() => Canvas.willRenderCanvases -= view.FitEmblemLayout);
                var map = view.Map;
                var owner = parent.GetComponentInParent<Canvas>();
                var canvas = instance.GetComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingLayerID = owner.sortingLayerID;
                canvas.sortingOrder = 31002;
                if (!statisticsOnly && outcome != BattleOutcome.Draw)
                {
                    bool won = outcome == BattleOutcome.AllyVictory;
                    string prefix = won ? "victory" : "defeat";
                    loop = prefix + "_loop";
                    // The atlas export is double-size. Match result_base's top anchor and P2's
                    // settled VICTORY word (about 27% of the frame width at 08:47).
                    emblem = assets.resultEmblem.Create(map.Require<RectTransform>("emblem"), "Battle Result Emblem",
                        .75f * (won ? .85f : .9f), canvas.sortingOrder + 1);
                    scope.Add(emblem.Dispose);
                    emblem.Root.SetActive(true);
                    emblem.Play(prefix + "_instant", false);
                    emblem.Tick(0);
                    var audio = instance.GetComponent<AudioSource>();
                    audio.clip = won ? assets.resultVictory : assets.resultDefeat;
                    var resultSound = UiAudioPlayback.Play(audio, audio.clip, AudioBus.Battle);
                    if (resultSound) scope.Add(() => UiAudioPlayback.End(ref resultSound));
                }
                var columns = new BattleResultColumn[8];
                var ordered = new Unit[8];
                float partySpacing=((RectTransform)map.Require<BindingMap>("unit1").transform).anchoredPosition.x-
                    ((RectTransform)map.Require<BindingMap>("unit0").transform).anchoredPosition.x;
                // result_stat's four-party layout occupies the full same panel; the
                // eight-unit Arena source keeps its authored 110-source-unit pitch.
                if(partyOnly)partySpacing*=2;
                BindTeam(BattleSide.Ally, 0);
                if (!partyOnly) BindTeam(BattleSide.Enemy, 4);
                else for(int i=4;i<8;i++)map.Require<BindingMap>("unit"+i).gameObject.SetActive(false);
                map.Require<GameText>("title").text = outcome == BattleOutcome.Draw ? copy.resultDraw : copy.resultDetails;
                map.Require<GameText>("detailsLabel").text = copy.resultDetails;
                map.Require<GameText>("confirmLabel").text = copy.resultConfirm;
                map.Require<GameText>("closeLabel").text = copy.resultClose;
                var statistics = map.Require<GameObject>("statistics");
                var overlay = statistics.GetComponent<Canvas>();
                overlay.overrideSorting = true;
                overlay.sortingLayerID = canvas.sortingLayerID;
                overlay.sortingOrder = canvas.sortingOrder + 2;
                var tabLabels = new[] { copy.resultAll, copy.resultAmounts, copy.resultSupport };
                for (int i = 0; i < tabLabels.Length; i++)
                {
                    int tab = i;
                    map.Require<GameText>("tabLabel" + tab).text = tabLabels[tab];
                    Bind(map.Require<GameButton>("tab" + tab), () => SelectTab(tab));
                }
                if (!statistics.TryGetComponent<CanvasGroup>(out var group))
                    group = statistics.AddComponent<CanvasGroup>();
                var emblemMeshes = emblem?.Root.GetComponentsInChildren<MeshRenderer>(true);
                var meshProperties = new MaterialPropertyBlock();
                int opacity = Shader.PropertyToID("_PresentationOpacity");
                var fade = new WindowFade(group, scope.Token, alpha =>
                {
                    if (emblemMeshes == null) return;
                    // The Spine renderer draws outside the UGUI group. Match the dim emblem
                    // in the capture, including its residual light after the paper settles.
                    float transmission = Mathf.GammaToLinearSpace(Mathf.Lerp(1f,.068f,alpha));
                    foreach (var mesh in emblemMeshes)
                    {
                        if (!mesh) continue;
                        mesh.GetPropertyBlock(meshProperties);
                        meshProperties.SetFloat(opacity,transmission);
                        mesh.SetPropertyBlock(meshProperties);
                    }
                });
                var visibleColumns = columns.Where(column => column != null).ToArray();
                statistics.SetActive(false);
                bool showing = false;
                int transition = 0;
                Bind(map.Require<GameButton>("details"), () => _ = Toggle(true));
                Bind(map.Require<GameButton>("close"), () => {if(statisticsOnly)confirm();else _ = Toggle(false);});
                Bind(map.Require<GameButton>("confirm"), () => { if (!statistics.activeSelf) confirm(); });
                view.Show();
                if(statisticsOnly)
                {
                    map.Require<RectTransform>("emblem").gameObject.SetActive(false);
                    map.Require<GameButton>("details").gameObject.SetActive(false);
                    map.Require<GameButton>("confirm").gameObject.SetActive(false);
                    for(int i=0;i<4;i++)map.Require<GameObject>("hero"+i).SetActive(false);
                    _ = Toggle(true);
                }

                async Task Toggle(bool open)
                {
                    if (open == showing) return;
                    showing = open;
                    int revision = ++transition;
                    if (open)
                    {
                        for (int i = 0; i < visibleColumns.Length; i++) visibleColumns[i].Reveal(0f,i);
                        SelectTab(0);
                        statistics.SetActive(true);
                        if (!await fade.EnterAtAsync(Time.realtimeSinceStartupAsDouble,.20f)) return;
                        double start = Time.realtimeSinceStartupAsDouble;
                        const float step = .045f, duration = .22f;
                        while (!scope.Token.IsCancellationRequested && transition == revision)
                        {
                            float elapsed = (float)(Time.realtimeSinceStartupAsDouble-start);
                            for (int i = 0; i < visibleColumns.Length; i++)
                                visibleColumns[i].Reveal((elapsed-i*step)/duration,i);
                            if (elapsed >= duration + (visibleColumns.Length-1)*step) break;
                            await Task.Yield();
                        }
                    }
                    else
                    {
                        if (await fade.ExitAsync(.20f)) statistics.SetActive(false);
                    }
                }
                void SelectTab(int tab)
                {
                    for (int i = 0; i < 3; i++) map.Require<GameObject>("selected" + i).SetActive(i == tab);
                    var values = ordered.Select(unit => unit == null ? Array.Empty<long>() : Values(unit.Contribution, tab)).ToArray();
                    long maximum = values.SelectMany(items => items).DefaultIfEmpty().Max();
                    for (int side = 0; side < 2; side++)
                    {
                        long total = values.Skip(side * 4).Take(4).Sum(items => items.Sum());
                        for (int i = side * 4; i < side * 4 + 4; i++)
                        {
                            if (columns[i] == null) continue;
                            int share = total == 0 ? 0 : (int)Math.Round(100d * values[i].Sum() / total, MidpointRounding.AwayFromZero);
                            columns[i].SetValues(values[i], tab == 0 ? 0 : tab == 1 ? 2 : 5, assets.resultStatIcons, maximum, share);
                        }
                    }
                }
                void BindTeam(BattleSide side, int start)
                {
                    var units = participants.Where(unit => unit.Slot.Side == side).OrderBy(unit => unit.Slot.Position).ToArray();
                    for (int i = 0; i < 4; i++)
                    {
                        var node = map.Require<BindingMap>("unit" + (start + i));
                        node.gameObject.SetActive(i < units.Length);
                        if (side == BattleSide.Ally) map.Require<GameObject>("hero" + i).SetActive(i < units.Length);
                        if (i >= units.Length) continue;
                        var unit = units[i];
                        if(partyOnly)
                        {
                            var rect=(RectTransform)node.transform;
                            rect.anchoredPosition=new Vector2((i-(units.Length-1)*.5f)*partySpacing,rect.anchoredPosition.y);
                        }
                        ordered[start + i] = unit;
                        var column = columns[start + i] = new BattleResultColumn();
                        column.Bind(node.gameObject);
                        long best = units.Max(u => Values(u.Contribution, 0).Sum());
                        bool winningSide = side == BattleSide.Ally ? outcome == BattleOutcome.AllyVictory : outcome == BattleOutcome.EnemyVictory;
                        bool mvp = winningSide && best > 0 && unit == units.First(u => Values(u.Contribution, 0).Sum() == best);
                        var sprite = portrait(unit.DefinitionId);
                        column.SetHero(unit, sprite, mvp, assets, copy);
                        if (statisticsOnly || side != BattleSide.Ally) continue;
                        var face = map.Require<Image>("face" + i);
                        face.sprite = sprite;
                        map.Require<GameText>("friendship" + i).text = "1";
                    }
                }
            }
            catch { scope.Dispose(); throw; }
        }

        private void Bind(GameButton button, UnityAction action)
        {
            button.onClick.AddListener(action);
            scope.Add(() => button.onClick.RemoveListener(action));
        }

        internal void Tick(float delta)
        {
            if (emblem == null || !emblem.Root.activeSelf) return;
            float remaining = emblem.Duration - emblem.Time;
            if (emblem.CurrentAnimation != loop && delta >= remaining)
            {
                emblem.Play(loop, true);
                delta -= Mathf.Max(0, remaining);
            }
            emblem.Tick(delta);
        }

        public void Dispose() => scope.Dispose();

        private static long[] Values(BattleContribution stats, int tab)
        {
            if (tab == 1) return new[] { stats.Damage, stats.DamageTaken, stats.Healing };
            if (tab == 2) return new long[] { stats.Debuffs, stats.Buffs, stats.Revives };
            return new[] { stats.Damage + stats.Debuffs, stats.DamageTaken + stats.Healing + stats.Buffs + stats.Revives };
        }
    }
}
