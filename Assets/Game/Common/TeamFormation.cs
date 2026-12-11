using UnityEngine;
using UnityEngine.Scripting;

namespace AstralOath.Client.Common
{
    [Preserve]
    public sealed class TeamFormation : UIBaseView
    {
        public const string Address="common/team-formation";
        public override string PrefabPath=>Address;
        public TeamFormation() { }
        public TeamFormation(BindingMap map)=>BindTo(map.gameObject);
        public BindingMap Map=>Bindings;
        public override void Validate()
        {
            Bindings.Require<GameButton>("formationEffects");
            foreach(string key in new[]{"squads","list"})_ = Bindings.Require<UnityEngine.UI.ScrollRect>(key);
            for(int i=0;i<4;i++)
            {
                _=Bindings.Require<GameButton>("position"+i);
                _=Bindings.Require<RectTransform>("seat"+i);
                _=Bindings.Require<UnityEngine.UI.RawImage>("allyModel"+i);
                _=Bindings.Require<BindingMap>("allyLevel"+i);
                _=Bindings.Require<GameObject>("health"+i);
            }
        }
    }
}
