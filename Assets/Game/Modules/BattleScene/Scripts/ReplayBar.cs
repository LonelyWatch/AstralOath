using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    public sealed class ReplayBar : UIBaseView
    {
        internal const int OverlayOrder=31005;
        public const string Address="battle/replay-bar";
        public override string PrefabPath=>Address;
        internal BindingMap Map=>Bindings;
        public override void Validate(){foreach(var k in new[]{"previous","next","previousTurn","nextTurn","pause"})Bindings.Require<GameButton>(k);foreach(var k in new[]{"progress","stepHint","pauseLabel"})Bindings.Require<GameText>(k);foreach(var k in new[]{"pauseIcon","playIcon"})Bindings.Require<GameObject>(k);Bindings.Require<RectTransform>("progressIcon");Bindings.Require<Image>("turnBar");}
        public static ReplayBar ForInstance(GameObject instance){var view=new ReplayBar();view.BindTo(instance);return view;}
    }
}
