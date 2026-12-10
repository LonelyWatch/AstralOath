using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Dungeons
{
    public sealed class DungeonMenu : UIBaseView
    {
        public const string Address = "dungeons/menu";
        public override string PrefabPath => Address;
        public DungeonMenu() { }
        public DungeonMenu(BindingMap map) => BindTo(map.gameObject);
        internal T Get<T>(string key) where T : Object => Bindings.Require<T>(key);
        public override void Validate()
        {
            Get<GameButton>("back"); Get<BindingMap>("header"); Get<RectTransform>("layout");
            foreach (string key in new[] { "status", "title", "subtypeLabel0", "subtypeLabel1" }) Get<GameText>(key);
            foreach (string key in new[] { "categoryPanel", "stagePanel" }) Get<GameObject>(key);
            foreach (string key in new[] { "categoryScroll", "stageScroll" }) Get<ScrollRect>(key);
            foreach (string key in new[] { "categoryTemplate", "stageTemplate" }) Get<BindingMap>(key);
            Get<Image>("categoryArt");
            for (int i = 0; i < 2; i++) Get<GameButton>("subtype" + i);
        }
    }
}
