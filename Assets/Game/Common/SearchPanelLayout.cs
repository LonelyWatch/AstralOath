using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class SearchPanelLayout:LayoutGroup
    {
        public enum Profile { Shared,Formation }
        [SerializeField] Profile profile;
        [SerializeField] RectTransform panel,input,viewport,clear,clearIcon,submit,submitLabel,divider,recent,empty,searchIcon;
        bool applying;
        public Profile Style=>profile;
        public IEnumerable<RectTransform> OwnedRects=>new[]{panel,input,viewport,clear,clearIcon,submit,submitLabel,divider,recent,empty,searchIcon};
        public void Configure(BindingMap map,bool formation)
        {
            if(!map||map.transform!=transform)throw new InvalidOperationException("Search layout must own its original root bindings.");
            profile=formation?Profile.Formation:Profile.Shared;
            panel=map.Require<RectTransform>("panel");var field=map.Require<TMP_InputField>("input");input=(RectTransform)field.transform;viewport=field.textViewport;
            clear=(RectTransform)map.Require<GameButton>("clear").transform;clearIcon=(RectTransform)clear.Find(NodeLabel.Format("Clear"));
            submit=(RectTransform)map.Require<GameButton>("submit").transform;submitLabel=(RectTransform)submit.Find(NodeLabel.Format("Caption"));
            divider=(RectTransform)panel.Find(NodeLabel.Format("History divider"));recent=(RectTransform)panel.Find(NodeLabel.Format("Recent searches"));empty=(RectTransform)panel.Find(NodeLabel.Format("Empty search history"));
            searchIcon=(RectTransform)input.Find(NodeLabel.Format("Search icon"));
            if(OwnedRects.Any(rect=>!rect)||OwnedRects.Distinct().Count()!=11)throw new InvalidOperationException("Search requires exactly11 original semantic roles.");
            Arrange();SetDirty();
        }
        public void SetFormation(bool value){profile=value?Profile.Formation:Profile.Shared;Arrange();SetDirty();}
        public override void CalculateLayoutInputHorizontal(){base.CalculateLayoutInputHorizontal();SetLayoutInputForAxis(0,0,0,0);}
        public override void CalculateLayoutInputVertical()=>SetLayoutInputForAxis(0,0,0,1);
        public override void SetLayoutHorizontal()=>Arrange();
        public override void SetLayoutVertical()=>Arrange();
        protected override void OnEnable(){base.OnEnable();Arrange();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Arrange();}
        public void Arrange()
        {
            if(applying||OwnedRects.Any(rect=>!rect)||rectTransform.rect.width<=0||rectTransform.rect.height<=0)return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            applying=true;
            try
            {
                m_Tracker.Clear();
                // Roster tools share the source panel; formation has its own declared page column.
                if(profile==Profile.Formation)Box(panel,.510f,.164f,.326f,.545f);
                else Box(panel,.617f,.161f,.30f,.55f);
                Box(input,.035f,.04f,.66f,.145f);
                Box(viewport,.045f,.03f,.80f,.94f,Vector2.zero,Vector2.one); // Native input clipping inset, not a fixed-size text hierarchy.
                Box(searchIcon,.06f,.135f,.235f,.73f,new Vector2(0,.5f),new Vector2(0,.5f));
                Box(clear,.603f,.04f,.085f,.145f);Box(clearIcon,.20f,.2f,.60f,.60f);
                Box(submit,.715f,.04f,.25f,.145f);Box(submitLabel,.03f,.04f,.94f,.92f,Vector2.zero,Vector2.one);
                Box(divider,.035f,.205f,.93f,.008f,new Vector2(0,.5f),new Vector2(1,.5f));
                Box(recent,.045f,.22f,.79f,.08f);Box(empty,.06f,.55f,.88f,.15f);
            }
            finally{applying=false;}
        }
        void Box(RectTransform rect,float x,float top,float width,float height)=>Box(rect,x,top,width,height,Vector2.one*.5f,Vector2.one*.5f);
        void Box(RectTransform rect,float x,float top,float width,float height,Vector2 min,Vector2 max)
        {
            var parent=(RectTransform)rect.parent;var size=parent.rect.size;
            var lower=new Vector2(x,1-top-height);var upper=new Vector2(x+width,1-top);
            var reference=lower+Vector2.Scale(upper-lower,rect.pivot);var anchor=min+Vector2.Scale(max-min,rect.pivot);
            m_Tracker.Add(this,rect,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
            rect.anchorMin=min;rect.anchorMax=max;rect.anchoredPosition=Vector2.Scale(reference-anchor,size);rect.sizeDelta=Vector2.Scale(upper-lower-(max-min),size);
        }
    }
}
