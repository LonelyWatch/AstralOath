using AstralOath.Client.Common;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    public sealed class ReplayBar : UIBaseView
    {
        public const string Address="battle/replay-bar";
        public override string PrefabPath=>Address;
        internal BindingMap Map=>Bindings;
        public override void Validate(){foreach(var k in new[]{"previous","next","pause","speed","exit"})Bindings.Require<GameButton>(k);foreach(var k in new[]{"progress","pauseLabel","speedLabel","exitLabel"})Bindings.Require<GameText>(k);foreach(var k in new[]{"pauseIcon","playIcon"})Bindings.Require<GameObject>(k);}
        public static ReplayBar ForInstance(GameObject instance){var view=new ReplayBar();view.BindTo(instance);return view;}
    }
}
