using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    public sealed class BattleResult : UIBaseView
    {
        public override string PrefabPath => "battle/result";
        internal BindingMap Map => Bindings;
        internal void Bind(GameObject instance) => BindTo(instance);
        private Vector2 previousFrame;
        internal void FitEmblemLayout()
        {
            if(!Root)return;var frame=(RectTransform)Root.transform;var size=frame.rect.size;
            if(size.x<=0||size.y<=0||previousFrame==size)return;
            previousFrame=size;float y=size.y*(520f/720f-.5f);
            var emblem=Bindings.Require<RectTransform>("emblem");
            emblem.anchorMin=emblem.anchorMax=Vector2.one*.5f;emblem.anchoredPosition=new Vector2(0,y);
            var band=(RectTransform)frame.Find("EmblemBand");
            band.anchorMin=new Vector2(0,.5f);band.anchorMax=new Vector2(1,.5f);band.anchoredPosition=new Vector2(0,y);
        }

        public override void Validate()
        {
            foreach (string key in new[] { "details", "confirm", "close" })
                Bindings.Require<GameButton>(key);
            foreach (string key in new[] { "detailsLabel", "confirmLabel", "closeLabel", "title" })
                Bindings.Require<GameText>(key);
            Bindings.Require<RectTransform>("emblem");
            Bindings.Require<GameObject>("statistics");
            for (int i = 0; i < 4; i++)
            {
                Bindings.Require<GameObject>("hero" + i);
                Bindings.Require<Image>("face" + i);
                Bindings.Require<GameText>("friendship" + i);
            }
            for (int i = 0; i < 3; i++)
            {
                Bindings.Require<GameButton>("tab" + i);
                Bindings.Require<GameText>("tabLabel" + i);
                Bindings.Require<GameObject>("selected" + i);
            }
            for (int i = 0; i < 8; i++) Bindings.Require<BindingMap>("unit" + i);
            FitEmblemLayout();
        }
    }
}
