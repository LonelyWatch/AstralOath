using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public sealed class RewardNotice : UIPanelBase
    {
        public const string Address = "common/reward-notice";
        public override string PrefabPath => Address;
        internal BindingMap Map => Bindings;

        // The short receipt uses the same plate and icons, with its own margins.
        // Restore authored geometry before reusing this window for a full receipt.
        internal void CompactItems(BindingScope owner)
        {
            var shade=Bindings.Require<GameButton>("dismiss").targetGraphic;
            var original=shade.color;
            shade.color=new Color32(0,0,0,226);
            owner.Add(()=>{if(shade)shade.color=original;});
            var banner=Bindings.Require<Image>("banner").rectTransform;
            void Place(RectTransform rect,float y,float? height=null)
            {
                var position=rect.anchoredPosition;
                var size=rect.sizeDelta;
                rect.anchoredPosition=new Vector2(position.x,y);
                if(height.HasValue)rect.sizeDelta=new Vector2(size.x,height.Value);
                owner.Add(()=>{if(rect){rect.anchoredPosition=position;rect.sizeDelta=size;}});
            }
            Place(banner,-1.5f,696);
            Place((RectTransform)Bindings.Require<GameText>("title").transform.parent,292);
            Place((RectTransform)Bindings.Require<GameText>("message").transform.parent,178);
            Place((RectTransform)Bindings.Require<GameText>("closeLabel").transform.parent,-250);
            Place((RectTransform)banner.Find("UpperRule"),238);
            Place((RectTransform)banner.Find("LowerRule"),-211);
            Place((RectTransform)banner.Find("CloseArrow"),-305);
            Place((RectTransform)Bindings.Require<GameObject>("gridRoot").transform,-27);
            var grid=Bindings.Require<RectTransform>("grid").GetComponent<GridLayoutGroup>();
            var gap=grid.spacing;
            var cell=grid.cellSize;
            grid.cellSize=new Vector2(160,180);
            grid.spacing=Vector2.zero;
            owner.Add(()=>{if(grid){grid.spacing=gap;grid.cellSize=cell;}});
        }

        public override void Validate()
        {
            Bindings.Require<GameButton>("dismiss").KeepBrightnessOnPress = true;
            Bindings.Require<Image>("banner");
            Bindings.Require<BindingMap>("avatar");
            Bindings.Require<BindingMap>("itemTemplate");
            Bindings.Require<AudioSource>("audio");
            foreach(string key in new[]{"title","message","quantity","progress","progressCaption","closeLabel"})
                Bindings.Require<GameText>(key);
        }
    }
}
