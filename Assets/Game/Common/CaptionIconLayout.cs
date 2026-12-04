using System;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class CaptionIconLayout:LayoutGroup
    {
        [SerializeField] private GameText label;
        [SerializeField] private Image icon;
        [SerializeField] private float side=39,gap=6;
        private bool applying;

        public bool Owns(Image value)=>icon==value;
        public void Configure(GameText caption,Image image)
        {
            if(!caption||!image||caption.transform.parent!=transform||image.transform.parent!=transform)
                throw new InvalidOperationException("Caption icon requires siblings under its actual row.");
            label=caption;icon=image;RefreshGeometry();SetDirty();
        }
        public void RefreshGeometry()
        {
            if(applying||!label||!icon)return;
#if UNITY_EDITOR
            if(EditorAssetBoundary())return;
#endif
            if(!gameObject.scene.IsValid())return;
            var parent=(RectTransform)transform;if(parent.rect.width<=0||parent.rect.height<=0)return;
            applying=true;
            try
            {
                // Identical text-end calculation to the existing real writer. No mesh
                // prewarm, width clamp, uniform scaling or dependency on anchor encoding.
                float width=label.GetPreferredValues(label.text,float.PositiveInfinity,float.PositiveInfinity).x;
                var end=parent.InverseTransformPoint(label.transform.TransformPoint(new Vector3(label.rectTransform.rect.xMin+label.margin.x+width,label.rectTransform.rect.center.y,0)));
                var rect=icon.rectTransform;m_Tracker.Clear();
                m_Tracker.Add(this,rect,DrivenTransformProperties.Anchors|DrivenTransformProperties.Pivot|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
                rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                rect.sizeDelta=new Vector2(side,side);rect.anchoredPosition=new Vector2(end.x+gap+side*.5f,end.y);
            }
            finally{applying=false;}
        }
        public override void CalculateLayoutInputHorizontal(){base.CalculateLayoutInputHorizontal();SetLayoutInputForAxis(0,0,0,0);}
        public override void CalculateLayoutInputVertical()=>SetLayoutInputForAxis(0,0,0,1);
        public override void SetLayoutHorizontal()=>RefreshGeometry();
        public override void SetLayoutVertical()=>RefreshGeometry();
#if UNITY_EDITOR
        private bool editorBoundaryLogged;
        private bool EditorAssetBoundary()
        {
            bool owner=UnityEditor.EditorUtility.IsPersistent(this),caption=UnityEditor.EditorUtility.IsPersistent(label),target=UnityEditor.EditorUtility.IsPersistent(icon);
            if(!editorBoundaryLogged&&Environment.GetEnvironmentVariable("ASTRAL_FILTER_ASSET_DIAG")=="1")
            {
                editorBoundaryLogged=true;
                Debug.Log("AOLayoutBoundary CaptionIcon owner="+GetInstanceID()+" ownerPersistent="+owner+" labelPersistent="+caption+" iconPersistent="+target+" sceneValid="+gameObject.scene.IsValid()+" scene="+gameObject.scene.name+" playing="+Application.IsPlaying(gameObject)+" path="+UnityEditor.AssetDatabase.GetAssetPath(this)+" ownerDirty="+UnityEditor.EditorUtility.IsDirty(this)+" goDirty="+UnityEditor.EditorUtility.IsDirty(gameObject)+" labelDirty="+UnityEditor.EditorUtility.IsDirty(label.rectTransform)+" iconDirty="+UnityEditor.EditorUtility.IsDirty(icon.rectTransform),this);
            }
            return owner||caption||target;
        }
#endif
        protected override void OnEnable(){base.OnEnable();RefreshGeometry();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();RefreshGeometry();}
    }
}
