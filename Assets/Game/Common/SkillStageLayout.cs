using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class SkillStageLayout : UIBehaviour,ILayoutController
    {
        public enum Stage { Detail, RosterSkills, PotionSkills }
        [SerializeField] private Stage stage;
        [SerializeField] private RectTransform[] buttons=Array.Empty<RectTransform>();
        private bool applying;
        private DrivenRectTransformTracker tracker;
        public void Configure(Stage value,GameButton[] entries)
        {
            if(entries==null||entries.Length!=(value==Stage.Detail?7:3))throw new InvalidOperationException("Original action/skill stage role count changed.");
            foreach(var button in entries)if(!button||!button.transform.IsChildOf(transform))throw new InvalidOperationException("Action escaped its original stage.");
            stage=value;buttons=new RectTransform[entries.Length];
            for(int i=0;i<entries.Length;i++)buttons[i]=(RectTransform)entries[i].transform;
            Apply();Dirty();
        }
        public void SetLayoutHorizontal()=>Apply();
        public void SetLayoutVertical()=>Apply();
        protected override void OnEnable(){base.OnEnable();Apply();Dirty();}
        protected override void OnDisable(){tracker.Clear();base.OnDisable();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        private void Dirty(){if(IsActive())LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);}
        private void Apply()
        {
            if(applying||buttons.Length!=(stage==Stage.Detail?7:3)||!gameObject.scene.IsValid())return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            applying=true;try
            {
                tracker.Clear();for(int i=0;i<buttons.Length;i++)
                {
                    var target=buttons[i];var parent=target.parent as RectTransform;if(!parent||parent.rect.width<=0||parent.rect.height<=0)continue;
                    Vector2 center,size;var available=parent.rect.size;
                    if(stage==Stage.Detail)
                    {
                        if(i<3){center=new Vector2(available.x*(.4565f+i*.071f),available.y*(89f/720f));size=new Vector2(142.5f,145.5f);}
                        else{int column=i-3;center=new Vector2(available.x*(.4195f+column*.073f),available.y*.123f);size=new Vector2(available.x*.065f,available.y*.134f);}
                    }
                    else if(stage==Stage.PotionSkills)
                    {center=new Vector2(available.x*(.1088f+i*.1135f),available.y*.369f);size=new Vector2(112,112);}
                    else
                    {
                        float xScale=.95f*1.07f/1280f,yScale=.95f*(i==2?1.07f:1f)/720f;
                        center=new Vector2(available.x*((74+2+(80+i*88)*.95f)/1280f),available.y*(1f-646.7f/1200f+yScale));size=new Vector2(available.x*80*xScale,available.y*80*yScale);
                    }
                    tracker.Add(this,target,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
                    target.anchorMin=target.anchorMax=Vector2.one*.5f;target.sizeDelta=size;target.anchoredPosition=parent.rect.min+center-parent.rect.center+Vector2.Scale(target.pivot-Vector2.one*.5f,size);
                }
            }finally{applying=false;}
        }
    }
}
