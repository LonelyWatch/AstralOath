using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class GmRowLayout:UIBehaviour,ILayoutController
    {
        [SerializeField] private RectTransform caption;
        [SerializeField] private bool card;
        [SerializeField] private RectTransform artwork;
        [SerializeField] private RectTransform quantity;
        public void Configure(RectTransform value)
        {
            if(!value||value.parent!=transform)throw new InvalidOperationException("GM row caption must belong to its actual template.");
            caption=value;card=false;artwork=null;quantity=null;Apply();
        }
        public void ConfigureCard(RectTransform title,RectTransform picture,RectTransform value)
        {
            if(!title||!picture||!value||title.parent!=transform||picture.parent!=transform||value.parent!=transform)
                throw new InvalidOperationException("Card graphics must belong to their actual template.");
            caption=title;artwork=picture;quantity=value;card=true;Apply();
        }
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();
        public void SetLayoutVertical()=>Apply();
        private void Apply()
        {
            if(!caption||!gameObject.scene.IsValid())return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this)||UnityEditor.EditorUtility.IsPersistent(caption))return;
#endif
            var size=((RectTransform)transform).rect.size;if(size.x<=0||size.y<=0)return;
            if(card)
            {
                float side=Mathf.Min(size.x,size.y);
                bool hasArt=artwork&&artwork.gameObject.activeSelf;
                Place(caption,new Vector2(side-16,side*(hasArt ? .22f : .58f)),new Vector2(0,side*(hasArt ? -.275f : .05f)));
                Place(quantity,new Vector2(side-16,side*.10f),new Vector2(0,-side*.435f));
                Place(artwork,Vector2.one*(side*.58f),new Vector2(0,side*.14f));
                return;
            }
            // The existing list groups own row width/height; its caption follows their final result.
            var margins=Vector2.Scale(size,new Vector2(.06f,.08f));
            caption.anchorMin=Vector2.zero;caption.anchorMax=Vector2.one;
            caption.sizeDelta=margins*-1;caption.anchoredPosition=Vector2.Scale(Vector2.one*.5f-caption.pivot,margins);
        }
        private static void Place(RectTransform rect,Vector2 size,Vector2 position)
        {
            if(!rect)return;
            rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
            rect.sizeDelta=size;rect.anchoredPosition=position;
        }
    }
}
