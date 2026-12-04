using System;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(BindingMap))]
    public sealed class OfferingLayout:UIBehaviour,ILayoutController
    {
        [SerializeField] BindingMap bindings;
        bool applying;
        public void Configure(BindingMap map){bindings=map;RefreshGeometry();}
        public void RefreshGeometry()
        {
            if(applying||!bindings||!gameObject.scene.IsValid())return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this)||UnityEditor.EditorUtility.IsPersistent(bindings))return;
#endif
            var root=(RectTransform)transform;if(root.rect.width<=0||root.rect.height<=0)return;
            applying=true;
            try
            {
                // Native unit_up artwork uses a520x275 frame. The existing root ARF
                // controls its proportions; children keep the same source pixel geometry.
                Place(Find("Halo"),0,303,273,275);
                Place(bindings.Require<Image>("item").rectTransform,0,306,104,104);
                Place(Find("Star frame"),0,311,170,161);
                Place(Find("Left ornament"),-163.5f,303,175,30);
                Place(Find("Right ornament"),163.5f,303,175,30);
                foreach(var p in new[]{(13,395,180),(72,360,225),(89,293,270),(54,233,315),(-14,220,360),(-53,378,135),(-89,320,90),(-72,253,45)})Place(Find("Jewel "+p.Item3),p.Item1,p.Item2,16,23);
                Place(Find("Caption shadow"),0,213,164*2.24f,167*.55f);
                Place(bindings.Require<RawImage>("light").rectTransform,0,306,600,600);
            }
            finally{applying=false;}
            RectTransform Find(string name)
            {
                var child=transform.Find(NodeLabel.Path(name)) as RectTransform;
                if(!child||child.parent!=transform)throw new InvalidOperationException("Offering artwork role missing: "+name);
                return child;
            }
            void Place(RectTransform r,float x,float y,float width,float height)
            {
                var scale=new Vector2(root.rect.width/520f,root.rect.height/275f);
                var size=Vector2.Scale(new Vector2(width,height),scale);
                var center=Vector2.Scale(new Vector2(9+x,y-303),scale);
                r.anchorMin=r.anchorMax=Vector2.one*.5f;r.sizeDelta=size;
                r.anchoredPosition=center+Vector2.Scale(r.pivot-Vector2.one*.5f,size);
            }
        }
        public void SetLayoutHorizontal()=>RefreshGeometry();
        public void SetLayoutVertical()=>RefreshGeometry();
        protected override void OnEnable(){base.OnEnable();RefreshGeometry();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();RefreshGeometry();}
    }
}
