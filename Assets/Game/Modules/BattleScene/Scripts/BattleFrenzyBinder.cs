using System;
using System.Globalization;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    internal sealed class BattleFrenzyBinder : IDisposable
    {
        private readonly BindingScope scope;
        private readonly BattleFrenzy view;
        private readonly Func<string, string> label;
        private readonly Action detach;
        private readonly Vector2 panelRest;
        private Tween slide;
        private bool disposed;

        internal BattleFrenzyBinder(Transform parent, GameObject prefab, BindingScope owner, Func<string, string> label)
        {
            if (!prefab) throw new ArgumentNullException(nameof(prefab));
            owner.Token.ThrowIfCancellationRequested();
            this.label = label ?? throw new ArgumentNullException(nameof(label));
            scope = new BindingScope(owner.Token);
            var instance = UnityEngine.Object.Instantiate(prefab, parent, false);
            instance.name = "BattleFrenzy";
            scope.Add(() => { if (instance) { instance.SetActive(false); UnityEngine.Object.Destroy(instance); } });
            try
            {
                view = new BattleFrenzy();
                view.Bind(instance);
                panelRest = view.Map.Require<RectTransform>("panel").anchoredPosition;
                scope.Add(CancelSlide);
                Canvas.willRenderCanvases += view.FitLayout;
                scope.Add(() => Canvas.willRenderCanvases -= view.FitLayout);
                foreach (string key in new[] { "panelBlocker", "dismiss" })
                {
                    var button = view.Map.Require<GameButton>(key);
                    button.KeepBrightnessOnPress = true;
                    button.FeedbackSound = GameUiFeedback.Sound.Silent;
                }
                SetTooltip(false);
                view.Hide();
                detach = owner.Add(Dispose);
            }
            catch { scope.Dispose(); throw; }
        }

        internal void Update(BattleSnapshot snapshot)
        {
            if (disposed) return;
            BattleFrenzySnapshot state = snapshot?.Frenzy;
            if (state == null || snapshot.Outcome != BattleOutcome.InProgress)
            {
                SetTooltip(false);
                view.Hide();
                return;
            }
            if (!view.Root.activeSelf)
            {
                view.Show();
                view.Map.Require<GameButton>("toggle").Bind(scope, _ =>
                {
                    SetTooltip(!view.Map.Require<GameObject>("tooltip").activeSelf);
                    return Task.CompletedTask;
                });
            }
            var map = view.Map;
            map.Require<GameText>("stage").text = state.Stage.Stage.ToString(CultureInfo.InvariantCulture);
            map.Require<GameText>("remaining").text = state.TurnsUntilNextStage?.ToString(CultureInfo.InvariantCulture) ?? "0";
            int span = state.NextStage == null ? 0 : state.NextStage.CompletedTurnThreshold - state.Stage.CompletedTurnThreshold;
            map.Require<Image>("flame").fillAmount = span == 0 ? 1f :
                (float)(state.CompletedTurns - state.Stage.CompletedTurnThreshold) / span;
            map.Require<GameText>("title").text = string.Format(CultureInfo.InvariantCulture, label("battle.frenzy.stage"), state.Stage.Stage);
            map.Require<GameText>("nextTitle").text = state.NextStage == null ? label("battle.frenzy.maximum") :
                string.Format(CultureInfo.InvariantCulture, label("battle.frenzy.next"), state.NextStage.Stage);
            map.Require<GameObject>("nextClock").SetActive(state.NextStage != null);
            map.Require<GameText>("increase").text = label("battle.frenzy.increase");
            map.Require<GameText>("decrease").text = label("battle.frenzy.decrease");
            map.Require<GameText>("description").text = label("battle.frenzy.description");
            PaintRow("Attack", "attack", state.Stage.AttackBonusBp, state.NextStage?.AttackBonusBp);
            PaintRow("Effectiveness", "effectiveness", state.Stage.EffectivenessBonusBp, state.NextStage?.EffectivenessBonusBp);
            PaintRow("Health", "health", state.Stage.MaximumHealthReductionBp, state.NextStage?.MaximumHealthReductionBp);
            PaintRow("Healing", "healing", state.Stage.HealingReductionBp, state.NextStage?.HealingReductionBp);
            PaintRow("Barrier", "barrier", state.Stage.BarrierReductionBp, state.NextStage?.BarrierReductionBp);
            view.FitLayout();
        }

        private void PaintRow(string role, string key, int current, int? next)
        {
            view.Map.Require<GameText>("label" + role).text = label("battle.frenzy." + key);
            view.Map.Require<GameText>("current" + role).text = Percent(current);
            view.Map.Require<GameText>("next" + role).text = next.HasValue ? Percent(next.Value) : Percent(current);
        }

        private static string Percent(int basisPoints) => (basisPoints / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%";

        private void SetTooltip(bool visible)
        {
            var map = view.Map;
            CancelSlide();
            map.Require<GameObject>("tooltip").SetActive(visible);
            if (!visible) return;
            var panel = map.Require<RectTransform>("panel");
            panel.anchoredPosition = panelRest + Vector2.right * panel.rect.width;
            // Visible249.75..249.88 reference frames show translation, not fade/scale.
            // .15s linear is a fit to the sampled video, not a claimed original easing constant.
            slide = DOTween.To(() => panel.anchoredPosition, value => panel.anchoredPosition = value,
                panelRest, .15f).SetEase(Ease.Linear).SetUpdate(true).OnComplete(() =>
                {
                    if (panel) panel.anchoredPosition = panelRest;
                    slide = null;
                });
            // These controls unbind on disable. Each opening receives fresh scoped handlers.
            map.Require<GameButton>("panelBlocker").Bind(scope, _ => Task.CompletedTask);
            map.Require<GameButton>("dismiss").Bind(scope, _ => { SetTooltip(false); return Task.CompletedTask; });
        }

        private void CancelSlide()
        {
            slide?.Kill();
            slide = null;
            var panel = view.Map.Require<RectTransform>("panel");
            if (panel) panel.anchoredPosition = panelRest;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            detach?.Invoke();
            scope.Dispose();
        }
    }
}
