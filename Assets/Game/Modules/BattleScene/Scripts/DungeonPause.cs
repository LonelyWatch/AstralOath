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
        public DungeonPause(GameObject root)
        {
            BindTo(root);
            ConfirmationLayout.Apply(Confirmation);
        }

        // 闯关的双方血条和暂停按钮使用独立画布。Unity 会在隐藏时重置嵌套画布的排序覆盖，每次显示后恢复。无参数和返回值。
        internal void RaiseOverlay()
        {
            var overlay = Root.GetComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = 31002;
        }

        // 对齐预制里四个按钮的纵向间距，移除闯关没有的重开和设置，缩短菜单并将标题与操作居中。无参数和返回值。
        internal void UseTowerLayout()
        {
            var first = (RectTransform)Abandon.transform;
            var second = (RectTransform)Restart.transform;
            float gap = first.anchoredPosition.y - second.anchoredPosition.y;
            var card = (RectTransform)Title.transform.parent;
            card.sizeDelta -= Vector2.up * (2f * gap);
            Title.rectTransform.anchoredPosition -= Vector2.up * gap;
            ((RectTransform)card.Find("Divider")).anchoredPosition -= Vector2.up * gap;
            first.anchoredPosition -= Vector2.up * gap;
            ((RectTransform)Resume.transform).anchoredPosition += Vector2.up * gap;
            Restart.gameObject.SetActive(false);
            Settings.gameObject.SetActive(false);
        }
        public override void Validate()
        {_=Abandon;_=Restart;_=Settings;_=Resume;_=Close;_=Title;_=Confirmation;}
    }
}
