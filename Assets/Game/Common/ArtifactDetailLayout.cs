using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class ArtifactDetailLayout:LayoutGroup
    {
        [SerializeField] RectTransform frame,illustration,surround,filigree,emblem,wearer,wearerPortrait,role,zoom,zoomGlyph;
        [SerializeField] RectTransform lockButton,locked,unlocked,lockCaption,sell,sellGlyph,sellCaption;
        [SerializeField] RectTransform grade,title,level,attackHeading,attack,healthHeading,health,wearerName;
        [SerializeField] RectTransform skill,skillCaption,skillGlyph,story,storyCaption,description,actions;
        [SerializeField] RectTransform[] rarity=Array.Empty<RectTransform>(),tracks=Array.Empty<RectTransform>(),breaks=Array.Empty<RectTransform>();
        bool applying;
        public IEnumerable<RectTransform> OwnedRects=>new[]{rectTransform,frame,illustration,surround,filigree,emblem,wearer,wearerPortrait,role,zoom,zoomGlyph,lockButton,locked,unlocked,lockCaption,sell,sellGlyph,sellCaption,grade,title,level,attackHeading,attack,healthHeading,health,wearerName,skill,skillCaption,skillGlyph,story,storyCaption,description,actions}.Concat(rarity).Concat(tracks).Concat(breaks);
        public void Configure(RectTransform root)
        {
            if(root!=rectTransform)throw new InvalidOperationException("Artifact detail layout must own its original detail root.");
            RectTransform Find(string path)=>(RectTransform)root.Find(NodeLabel.Path(path));
            frame=Find("Detail frame");illustration=Find("Artifact illustration");surround=Find("Artifact illustration/Original card surround");filigree=Find("Artifact illustration/Card filigree");emblem=Find("Artifact illustration/Emblem");
            wearer=Find("Artifact illustration/Wearer portrait medallion");wearerPortrait=Find("Artifact illustration/Wearer portrait medallion/Hero");role=Find("Artifact illustration/Class");zoom=Find("Artifact illustration/Open illustration");zoomGlyph=Find("Artifact illustration/Open illustration/Zoom");
            lockButton=Find("lock");locked=Find("lock/Locked");unlocked=Find("lock/Unlocked");lockCaption=Find("lock/Caption");sell=Find("sell");sellGlyph=Find("sell/Sell");sellCaption=Find("sell/Caption");
            grade=Find("DetailGrade");title=Find("Title");level=Find("Level");attackHeading=Find("Attack heading");attack=Find("Attack");healthHeading=Find("Health heading");health=Find("Health");wearerName=Find("Wearer");
            skill=Find("Skill");skillCaption=Find("Skill/Caption");skillGlyph=Find("Skill/Artifact skill");story=Find("Story");storyCaption=Find("Story/Caption");description=Find("Description");actions=Find("Actions");
            rarity=Enumerable.Range(0,5).Select(i=>Find("Artifact illustration/Rarity "+i)).ToArray();tracks=Enumerable.Range(0,5).Select(i=>Find("Breakthrough track "+i)).ToArray();breaks=Enumerable.Range(0,5).Select(i=>Find("Breakthrough "+i)).ToArray();
            if(OwnedRects.Any(rect=>!rect)||OwnedRects.Distinct().Count()!=48)throw new InvalidOperationException("Artifact detail requires its original48 semantic Rects.");
            Arrange();SetDirty();
        }
        public override void CalculateLayoutInputHorizontal(){base.CalculateLayoutInputHorizontal();SetLayoutInputForAxis(0,0,0,0);}
        public override void CalculateLayoutInputVertical()=>SetLayoutInputForAxis(0,0,0,1);
        public override void SetLayoutHorizontal()=>Arrange();
        public override void SetLayoutVertical()=>Arrange();
        protected override void OnEnable(){base.OnEnable();Arrange();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Arrange();}
        public void Arrange()
        {
            if(applying||OwnedRects.Any(rect=>!rect)||OwnedRects.Count()!=48||rectTransform.rect.width<=0||rectTransform.rect.height<=0)return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            applying=true;
            try
            {
                m_Tracker.Clear();
                // LayoutBrowser owns this root's right-edge/clamped width. Only its
                // original children follow the actual detail dimensions here.
                Fill(frame,-.06f,-.055f,1.12f,1.12f);Box(illustration,.051f,.04f,.55f,.576f);
                Fill(surround,-.008f,-.003f,1.029f,1.018f);Box(filigree,0,0,.44f,.40f);Box(emblem,-.027f,-.035f,.245f,.195f);
                Box(wearer,-.046f,.061f,.126f,.084f);Fill(wearerPortrait,.07f,.07f,.86f,.86f);Box(role,.806f,.883f,.159f,.102f);
                for(int i=0;i<5;i++){Box(rarity[i],.856f,.025f+i*.052f,.096f,.051f);float x=.622f+i*.061f;Box(tracks[i],x,.293f,.063f,.019f);Box(breaks[i],x,.293f,.063f,.019f);}
                Box(zoom,.027f,.857f,.217f,.119f);Fill(zoomGlyph,.19f,.12f,.62f,.76f);
                Box(lockButton,.815f,.039f,.117f,.063f);Fill(locked,.18f,.11f,.64f,.78f);Fill(unlocked,.18f,.11f,.64f,.78f);Fill(lockCaption,.03f,.04f,.94f,.92f);
                Box(sell,.779f,.536f,.164f,.086f);Fill(sellGlyph,.22f,.14f,.56f,.72f);Fill(sellCaption,.03f,.04f,.94f,.92f);
                Box(grade,.618f,.11f,.354f,.052f);Box(title,.618f,.157f,.354f,.093f);Box(level,.620f,.242f,.355f,.059f);
                Box(attackHeading,.624f,.324f,.344f,.045f);Box(attack,.625f,.357f,.342f,.055f);Box(healthHeading,.624f,.406f,.344f,.048f);Box(health,.625f,.441f,.342f,.057f);Box(wearerName,.618f,.518f,.35f,.052f);
                Box(skill,.046f,.628f,.461f,.063f);Fill(skillCaption,.33f,0,.42f,1);Box(skillGlyph,.24f,.16f,.13f,.68f);Box(story,.508f,.628f,.461f,.063f);Fill(storyCaption,.03f,.04f,.94f,.92f);
                // The ScrollRect keeps native content/fitter ownership; the existing
                // HorizontalLayoutGroup keeps each active shared action button's width.
                Fill(description,.055f,.705f,.903f,.173f);
                Bounds(actions,.059f,.883f,.887f,.086f,new Vector2(0,0),new Vector2(1,0));
            }
            finally{applying=false;}
        }
        void Box(RectTransform rect,float x,float top,float width,float height)=>Bounds(rect,x,top,width,height,Vector2.one*.5f,Vector2.one*.5f);
        void Fill(RectTransform rect,float x,float top,float width,float height)=>Bounds(rect,x,top,width,height,Vector2.zero,Vector2.one);
        void Bounds(RectTransform rect,float x,float top,float width,float height,Vector2 min,Vector2 max)
        {
            var size=((RectTransform)rect.parent).rect.size;var lower=new Vector2(x,1-top-height);var upper=new Vector2(x+width,1-top);
            var reference=lower+Vector2.Scale(upper-lower,rect.pivot);var anchor=min+Vector2.Scale(max-min,rect.pivot);
            m_Tracker.Add(this,rect,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
            rect.anchorMin=min;rect.anchorMax=max;rect.anchoredPosition=Vector2.Scale(reference-anchor,size);rect.sizeDelta=Vector2.Scale(upper-lower-(max-min),size);
        }
    }
}
