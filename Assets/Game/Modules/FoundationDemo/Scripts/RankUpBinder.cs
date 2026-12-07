using System;
using System.Globalization;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;

namespace AstralOath.Client.FoundationDemo
{
    public sealed class RankUpBinder
    {
        private readonly RankUp view;

        public RankUpBinder(RankUp view) => this.view = view;

        public void Open(BindingScope scope, int rank, int? energyCredit, Func<Task> onContinue)
        {
            scope.Token.ThrowIfCancellationRequested();
            view.Title.text = SocialLabels.Text("rank.up");
            view.Rank.text = rank.ToString(CultureInfo.InvariantCulture);
            view.Energy.gameObject.SetActive(energyCredit.HasValue);
            view.Energy.text = energyCredit.HasValue ? string.Format(SocialLabels.Text("rank.up.energy"), energyCredit.Value) : "";
            view.ContinueLabel.text = SocialLabels.Text("rank.up.continue");

            view.Continue.KeepBrightnessOnPress = true;
            view.Continue.FeedbackSound = GameUiFeedback.Sound.Cancel;
            bool dismissed = false;
            view.Continue.BindBack(scope, async () =>
            {
                if (dismissed) return;
                dismissed = true;
                await view.SetVisibleAsync(false);
                if (!scope.Token.IsCancellationRequested) await onContinue();
            });
            view.OpenScoped(new UIPanelBase.Panels(scope.Token), scope);
        }
    }
}
