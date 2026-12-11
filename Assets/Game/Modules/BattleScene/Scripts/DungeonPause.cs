using AstralOath.Client.Common;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    public sealed class DungeonPause : UIBaseView
    {
        public override string PrefabPath=>"battle/dungeon-pause";
        public GameButton Abandon=>Bindings.Require<GameButton>("abandon");
        public GameButton Restart=>Bindings.Require<GameButton>("restart");
        public GameButton Settings=>Bindings.Require<GameButton>("settings");
        public GameButton Resume=>Bindings.Require<GameButton>("resume");
        public GameButton Close=>Bindings.Require<GameButton>("close");
        public BindingMap Confirmation=>Bindings.Require<BindingMap>("confirmation");
        public GameText Title=>Bindings.Require<GameText>("title");
        public DungeonPause(GameObject root){BindTo(root);}
        public override void Validate()
        {_=Abandon;_=Restart;_=Settings;_=Resume;_=Close;_=Title;_=Confirmation;}
    }
}
