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
        private CanvasGroup strip;
        private GameObject nearGradient,farGradient;
        internal DungeonPause Options { get; private set; }
        public override void Validate()
        {
            foreach(var k in new[]{"previous","next","previousTurn","nextTurn","pause"})Bindings.Require<GameButton>(k);
            foreach(var k in new[]{"progress","stepHint","pauseLabel"})Bindings.Require<GameText>(k);
            foreach(var k in new[]{"pauseIcon","playIcon","controls","nearGradient","farGradient"})Bindings.Require<GameObject>(k);
            Bindings.Require<RectTransform>("progressIcon");
            Bindings.Require<Image>("turnBar");
            Bindings.Require<BindingMap>("options");
        }

        internal void Configure(Canvas canvas)
        {
            // Keep the strip alive while hidden. GameButton releases ordinary bindings on disable.
            strip=Bindings.Require<GameObject>("controls").AddComponent<CanvasGroup>();
            nearGradient=Bindings.Require<GameObject>("nearGradient");
            farGradient=Bindings.Require<GameObject>("farGradient");
            Options=new DungeonPause(Bindings.Require<BindingMap>("options").gameObject);
            var overlay=Options.Root.GetComponent<Canvas>();
            overlay.overrideSorting=true;
            overlay.worldCamera=canvas.worldCamera;
            overlay.sortingLayerID=canvas.sortingLayerID;
            overlay.sortingOrder=OverlayOrder+1;
            Options.Root.name="ReplayOptions";
            Options.Abandon.name="ReplayExit";
            Options.Restart.name="ReplayWaitSpeed";
            Options.Resume.name="ReplayContinue";
            Options.Settings.gameObject.SetActive(false);
            ((RectTransform)Options.Restart.transform).anchoredPosition=Vector2.Lerp(
                ((RectTransform)Options.Abandon.transform).anchoredPosition,
                ((RectTransform)Options.Resume.transform).anchoredPosition,.5f);
            Options.Hide();
        }

        internal bool ContainsPress(Vector2 point,Camera camera) =>
            strip.blocksRaycasts && (RectTransformUtility.RectangleContainsScreenPoint((RectTransform)strip.transform,point,camera) ||
                RectTransformUtility.RectangleContainsScreenPoint(Bindings.Require<GameText>("progress").rectTransform,point,camera) ||
                RectTransformUtility.RectangleContainsScreenPoint(Bindings.Require<RectTransform>("progressIcon"),point,camera));

        internal void ShowControls(bool visible)
        {
            if(strip.blocksRaycasts==visible)return;
            strip.alpha=visible?1:0;
            strip.blocksRaycasts=strip.interactable=visible;
            nearGradient.SetActive(visible);
            farGradient.SetActive(visible);
        }
        public static ReplayBar ForInstance(GameObject instance){var view=new ReplayBar();view.BindTo(instance);return view;}
    }
}
