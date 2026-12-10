using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Dungeons
{
    public sealed class DungeonReady : UIBaseView
    {
        public const string Address = "dungeons/ready";
        public override string PrefabPath => Address;
        public DungeonReady() { }
        public DungeonReady(BindingMap map) => BindTo(map.gameObject);
        internal T Get<T>(string key) where T : Object => Bindings.Require<T>(key);
        public override void Validate()
        {
            foreach (string key in new[] { "back", "start", "rosterToggle" }) Get<GameButton>(key);
            foreach (string key in new[] { "title", "power", "powerLabel", "status", "startLabel", "startCost", "toggleLabel", "squadTitle", "enemyTitle", "rewardTitle" }) Get<GameText>(key);
            Get<RectTransform>("layout"); Get<RectTransform>("rosterTools"); Get<BindingMap>("header");
            Get<ScrollRect>("rosterScroll"); Get<ScrollRect>("squads");
            foreach (string key in new[] { "squadTemplate", "rosterTemplate", "enemyTemplate", "rewardTemplate" }) Get<BindingMap>(key);
            foreach (string key in new[] { "infoPanel", "rosterPanel" }) Get<GameObject>(key);
            for (int i = 0; i < 4; i++)
            {
                var seat = Get<BindingMap>("seat" + i);
                seat.Require<GameButton>("button"); seat.Require<GameButton>("remove");
                seat.Require<RawImage>("model"); seat.Require<BindingMap>("avatar");
                var head = seat.Require<BindingMap>("head"); head.Require<Image>("role"); head.Require<BindingMap>("badge");
                seat.Require<Image>("focus");
                seat.Require<GameText>("name"); seat.Require<GameText>("level");
            }
        }
    }
}
