using System;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;

namespace AstralOath.Client.FoundationDemo
{
    public sealed class RankUpBinder
    {
        private readonly RankUp view;

        public RankUpBinder(RankUp view) => this.view = view;

        // scope（BindingScope）管理弹板与提示音，rank（int）和 energyCredit（int?）为等级和补发体力。
        // art（RankUpArt）提供素材，onContinue（Func<Task>）在关闭后异步执行。无返回值。
        public void Open(BindingScope scope, int rank, int? energyCredit, RankUpArt art, Func<Task> onContinue)
        {
            scope.Token.ThrowIfCancellationRequested();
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
            _ = new RankUpPlayback(art, view.Background, rank, scope);
            view.OpenScoped(new UIPanelBase.Panels(scope.Token), scope);
            ScopedUiAudio.For(scope).Play(view.Audio, art.cue);
        }
    }
}
