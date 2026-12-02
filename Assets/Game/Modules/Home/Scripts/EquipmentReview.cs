using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class EquipmentReview : UIPanelBase
    {
        public override string PrefabPath => "home/equipment-review";
        internal BindingMap Map => Bindings;
        public EquipmentReview() { }
        public EquipmentReview(BindingMap map) => BindTo(map.gameObject);

        public override void Validate()
        {
            Bindings.Require<RectTransform>("body");Bindings.Require<Image>("surface");
            foreach(string key in new[]{"close","dismiss","refresh","skip"})Bindings.Require<GameButton>(key);
            foreach(string key in new[]{"title","notice","empty"})Bindings.Require<GameText>(key);
            for(int i=0;i<3;i++)
            {
                var column=Bindings.Require<BindingMap>("column"+i);
                foreach(string key in new[]{"card","main","score","sub0","sub1","sub2","sub3"})column.Require<BindingMap>(key);
                foreach(string key in new[]{"name","grade","set"})column.Require<GameText>(key);
                column.Require<Image>("setIcon");
                foreach(string key in new[]{"lock","remove","delete","extract","keep"})column.Require<GameButton>(key);
            }
        }
    }
}
