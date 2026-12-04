using System;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class SkillButtonLayout : LayoutGroup
    {
        public enum Style { Skill, RosterSkill, PotionSkill, UpgradeSkill, Round, Imprint, Equipment }
        [SerializeField] private BindingMap bindings;
        [SerializeField] private Style style;
        private bool applying;
        public void Configure(BindingMap map,Style value){if(!map||map.transform!=transform)throw new InvalidOperationException("Button layout must own its original map.");bindings=map;style=value;Rects();Apply();SetDirty();}
        public RectTransform[] Rects()=>new[]{bindings.Require<Image>("icon").rectTransform,(int)style<4?bindings.Require<Image>("soul").rectTransform:bindings.Require<GameText>("caption").rectTransform};
        public override void CalculateLayoutInputHorizontal(){base.CalculateLayoutInputHorizontal();SetLayoutInputForAxis(0,0,0,0);}
        public override void CalculateLayoutInputVertical()=>SetLayoutInputForAxis(0,0,0,1);
        public override void SetLayoutHorizontal()=>Apply();
        public override void SetLayoutVertical()=>Apply();
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        private void Apply()
        {
            if(applying||!bindings||!gameObject.scene.IsValid()||rectTransform.rect.width<=0||rectTransform.rect.height<=0)return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this)||UnityEditor.EditorUtility.IsPersistent(bindings))return;
#endif
            applying=true;try
            {
                m_Tracker.Clear();var roles=Rects();
                if((int)style<4)
                {
                    // skill_icon uses an80-unit attachment; hud_skill uses100.
                    // Independent X/Y fitting preserves the original non-square slots.
                    if(style==Style.RosterSkill){Box(roles[0],80,80,2,-7,82,84);Box(roles[1],80,80,62.994f,.5785f,18.2f,25.35f);}
                    else
                    {
                        if(style==Style.UpgradeSkill)Box(roles[0],100,100,2.75f,-7.5f,102.5f,105);
                        else Box(roles[0],80,80,-4.8f,-8.16f,89.6f,89.6f);
                        if(style==Style.PotionSkill)Box(roles[1],80,80,62.8f,-2.8f,18.24f,28);
                        else Box(roles[1],80,80,67.2f,-4.8f,14.4f,23.2f);
                    }
                    // The parent still owns this attachment while its badge is hidden.
                    // A point-anchored inactive child does not receive its own layout pass.
                    bindings.Require<BindingMap>("enhancement").GetComponent<OwnedBadgeLayout>()?.SetLayoutHorizontal();
                }
                else
                {
                    if(style==Style.Equipment)Box(roles[0],95,97,14.5f,18.5f,65,65);
                    else if(style==Style.Imprint)Box(roles[0],100,100,21.5f,28.5f,56,49);
                    else Box(roles[0],100,100,16,20,67,67);
                    // Captions belong below the round plate, including their side outsets.
                    Box(roles[1],100,100,-22,-20.5f,144,35);
                }
            }finally{applying=false;}
        }
        private void Box(RectTransform target,float designWidth,float designHeight,float x,float y,float width,float height)
        {
            Vector2 unit=new Vector2(rectTransform.rect.width/designWidth,rectTransform.rect.height/designHeight);
            Vector2 size=Vector2.Scale(unit,new Vector2(width,height));
            Vector2 center=rectTransform.rect.min+Vector2.Scale(unit,new Vector2(x+width*.5f,y+height*.5f));
            m_Tracker.Add(this,target,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
            target.anchorMin=target.anchorMax=Vector2.one*.5f;target.sizeDelta=size;target.anchoredPosition=center-rectTransform.rect.center+Vector2.Scale(target.pivot-Vector2.one*.5f,size);
        }
    }
}
