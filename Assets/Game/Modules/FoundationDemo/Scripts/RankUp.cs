using AstralOath.Client.Common;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    public sealed class RankUp : UIPanelBase
    {
        public const string Address = "profile/rank-up";
        public override string PrefabPath => Address;
        public Image Background => Bindings.Require<Image>("background");
        public GameText Title => Bindings.Require<GameText>("title");
        public GameText Rank => Bindings.Require<GameText>("rank");
        public GameText Energy => Bindings.Require<GameText>("energy");
        public GameText ContinueLabel => Bindings.Require<GameText>("continueLabel");
        public GameButton Continue => Bindings.Require<GameButton>("continue");

        public override void Validate()
        {
            _ = Background;
            _ = Title;
            _ = Rank;
            _ = Energy;
            _ = ContinueLabel;
            _ = Continue;
        }
    }
}
