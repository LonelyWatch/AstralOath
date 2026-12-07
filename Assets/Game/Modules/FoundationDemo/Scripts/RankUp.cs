using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    public sealed class RankUp : UIPanelBase
    {
        public const string Address = "profile/rank-up";
        public override string PrefabPath => Address;
        public RawImage Background => Bindings.Require<RawImage>("background");
        public Image Arrow => Bindings.Require<Image>("arrow");
        public AudioSource Audio => Bindings.Require<AudioSource>("audio");
        public GameText Energy => Bindings.Require<GameText>("energy");
        public GameText ContinueLabel => Bindings.Require<GameText>("continueLabel");
        public GameButton Continue => Bindings.Require<GameButton>("continue");

        public override void Validate()
        {
            _ = Background;
            _ = Arrow;
            _ = Audio;
            _ = Energy;
            _ = ContinueLabel;
            _ = Continue;
        }
    }
}
