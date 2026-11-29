using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class MerurinAttendanceDay : UIBaseView
    {
        public override string PrefabPath => "MerurinAttendanceDay";
        public override void Validate()
        {
            Bindings.Require<GameButton>("inspect");
            Bindings.Require<Image>("rewardIcon");
            Bindings.Require<GameObject>("stamp");
        }
    }
}
