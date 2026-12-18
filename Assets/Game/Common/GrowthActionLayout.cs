using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class GrowthActionLayout:UIBehaviour,ILayoutController
    {
        public enum Part { Training,Awakening,Skill }
        [SerializeField] private Part part;
        [SerializeField] private RectTransform[] actions=Array.Empty<RectTransform>();
        private bool applying,promotion,offerPromotion;
        public void Configure(Part value,GameButton[] buttons)
        {
            int expected=value==Part.Training?3:value==Part.Awakening?2:1;
            if(buttons==null||buttons.Length!=expected||buttons.Any(button=>!button||button.transform.parent!=transform)||buttons.Distinct().Count()!=expected)throw new InvalidOperationException("Growth action group must retain its original direct-child roles.");
            part=value;actions=buttons.Select(button=>(RectTransform)button.transform).ToArray();Apply();if(IsActive())LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);
        }
        public void SetPromotion(bool value) => SetPromotion(value,false);
        public void SetPromotion(bool value,bool offer)
        {
            if(part!=Part.Training)throw new InvalidOperationException("Promotion belongs to the training action group.");promotion=value;offerPromotion=offer;Apply();
        }
        public void SetLayoutHorizontal()=>Apply();
        public void SetLayoutVertical()=>Apply();
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        private void Apply()
        {
            if(applying||!DirectoryLayout.CanWrite(this)||actions==null||actions.Length!=(part==Part.Training?3:part==Part.Awakening?2:1)||actions.Any(rect=>!rect))return;
            var surface=(RectTransform)transform;if(surface.rect.width<=0||surface.rect.height<=0)return;
            applying=true;try
            {
                void Slot(int index,float left,float top,float width,float height)
                {
                    var rect=actions[index];DirectoryLayout.Place(rect,surface,left,top,width,height);
                    rect.GetComponent<ButtonDefaultLayout>()?.SetLayoutHorizontal();
                }
                if(part==Part.Training)
                {
                    // At the level cap the blue action moves to the centre to open the flower page.
                    Slot(0,.337f,.86f,.13f,.10f);Slot(1,offerPromotion?.398f:.773f,.86f,.205f,.10f);Slot(2,promotion?.398f:.475f,.86f,.205f,.10f);
                }
                else if(part==Part.Awakening)
                {
                    // The unavailable native action and the potion action are separate rows.
                    Slot(0,.766f,.86f,.206f,.10f);Slot(1,.766f,.748f,.206f,.097f);
                }
                else Slot(0,.322f,.855f,.594f,.108f);
            }
            finally{applying=false;}
        }
    }
}
