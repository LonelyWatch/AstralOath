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
        public Image Frame => frame.GetComponent<Image>();
        public Image ZoomGlyph => zoomGlyph.GetComponent<Image>();
        public GameText AttackHeading => attackHeading.GetComponent<GameText>();
        public GameText HealthHeading => healthHeading.GetComponent<GameText>();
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
        // 无参数，返回 void。随详情栏尺寸重新排列立绘、右上角竖排星星及技能说明。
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
                Fill(frame,-.057f,-.052f,1.114f,1.118f);Box(illustration,.061f,.043f,.533f,.572f);
                Fill(surround,-.008f,-.003f,1.029f,1.018f);Box(filigree,0,0,.44f,.40f);Box(emblem,-.033f,-.032f,.267f,.195f);
                Box(wearer,-.046f,.061f,.126f,.084f);Fill(wearerPortrait,.07f,.07f,.86f,.86f);Box(role,.806f,.883f,.159f,.102f);
                for(int i=0;i<5;i++){Box(rarity[i],.862f,.026f+i*.050f,.092f,.047f);float x=.612f+i*.059f;Box(tracks[i],x,.297f,.063f,.019f);Box(breaks[i],x,.297f,.063f,.019f);}
                Box(zoom,.061f,.853f,.205f,.12f);Fill(zoomGlyph,.19f,.12f,.62f,.76f);
                Box(lockButton,.793f,.044f,.122f,.064f);
                Fill(locked,.205f,.155f,.59f,.69f);
                Fill(unlocked,.235f,.165f,.53f,.67f);
                Fill(lockCaption,.03f,.04f,.94f,.92f);
                Box(sell,.761f,.536f,.16f,.090f);Fill(sellGlyph,.275f,.22f,.45f,.56f);Fill(sellCaption,.03f,.04f,.94f,.92f);
                Box(grade,.610f,.125f,.354f,.052f);Box(title,.609f,.163f,.354f,.093f);Box(level,.615f,.260f,.355f,.059f);
                Box(attackHeading,.620f,.321f,.344f,.045f);Box(attack,.620f,.365f,.342f,.055f);Box(healthHeading,.620f,.400f,.344f,.048f);Box(health,.620f,.45f,.342f,.057f);Box(wearerName,.618f,.518f,.35f,.052f);
                Box(skill,.060f,.631f,.44f,.067f);
                // 闪电和文字分别占据独立区域，窄屏下文字缩小后也不会贴到图标。
                Box(skillGlyph,.173f,.16f,.13f,.68f);
                Fill(skillCaption,.304f,0,.456f,1);
                Box(story,.501f,.631f,.44f,.067f);Fill(storyCaption,.03f,.04f,.94f,.92f);
                // The ScrollRect keeps native content/fitter ownership; the existing
                // HorizontalLayoutGroup keeps each active shared action button's width.
                Fill(description,.078f,.712f,.863f,.165f);
                Bounds(actions,.074f,.879f,.855f,.094f,new Vector2(0,0),new Vector2(1,0));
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
