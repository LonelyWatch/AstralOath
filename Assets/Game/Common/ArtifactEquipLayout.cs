using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class ArtifactEquipLayout:LayoutGroup
    {
        [SerializeField] RectTransform header,headerTitle,candidates,capacity,capacityPlate,capacityClick,list;
        [SerializeField] RectTransform presentation,stateStripe,state,verticalCard,surround,filigree,emblem,wearer,zoom,zoomGlyph;
        [SerializeField] RectTransform cardName,ornament,attackSymbol,healthSymbol,attack,health,grade,title,story,role,skillTitle,level,skillDivider,body,status;
        [SerializeField] RectTransform[] rarity=Array.Empty<RectTransform>(),tracks=Array.Empty<RectTransform>(),breaks=Array.Empty<RectTransform>();
        bool applying;
        public IEnumerable<RectTransform> OwnedRects=>new[]{header,headerTitle,candidates,capacity,capacityPlate,capacityClick,list,presentation,stateStripe,state,verticalCard,surround,filigree,emblem,wearer,zoom,zoomGlyph,cardName,ornament,attackSymbol,healthSymbol,attack,health,grade,title,story,role,skillTitle,level,skillDivider,body,status}.Concat(rarity).Concat(tracks).Concat(breaks);
        public void Configure(RectTransform root)
        {
            if(root!=rectTransform)throw new InvalidOperationException("Artifact picker layout must own its original picker root.");
            RectTransform Find(string path)=>(RectTransform)root.Find(NodeLabel.Path(path));
            RectTransform Card(string path)=>Find("Artifact presentation/Vertical card/Card proportions/"+path);
            header=Find("Header");headerTitle=Find("Header/title");candidates=Find("Candidate background");capacity=Find("Candidate background/capacity");capacityPlate=Find("Candidate background/Capacity plate");capacityClick=Find("Candidate background/Inspect capacity");list=Find("Candidate background/Compatible artifacts");
            presentation=Find("Artifact presentation");stateStripe=Find("Artifact presentation/State stripe");state=Find("Artifact presentation/state");verticalCard=Find("Artifact presentation/Vertical card");
            surround=Card("Original card surround");filigree=Card("Emblem filigree");emblem=Card("Artifact emblem");wearer=Card("Wearing hero");zoom=Card("View illustration");zoomGlyph=Card("View illustration/Magnify");
            cardName=Card("cardName");ornament=Card("Name ornament");attackSymbol=Card("Attack symbol");healthSymbol=Card("Health symbol");attack=Card("cardAttack");health=Card("cardHealth");
            grade=Find("Artifact presentation/grade");title=Find("Artifact presentation/name");story=Find("Artifact presentation/story");role=Find("Artifact presentation/class");skillTitle=Find("Artifact presentation/skillTitle");level=Find("Artifact presentation/level");skillDivider=Find("Artifact presentation/Skill divider");body=Find("Artifact presentation/body");status=Find("status");
            rarity=Enumerable.Range(0,5).Select(i=>Card("Star "+i)).ToArray();tracks=Enumerable.Range(0,5).Select(i=>Card("Break slot "+i)).ToArray();breaks=Enumerable.Range(0,5).Select(i=>Card("Break "+i)).ToArray();
            if(OwnedRects.Count()!=47||OwnedRects.Any(rect=>!rect)||OwnedRects.Distinct().Count()!=47)throw new InvalidOperationException("Artifact picker requires its original47 semantic Rects.");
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
            if(applying||OwnedRects.Count()!=47||OwnedRects.Any(rect=>!rect)||rectTransform.rect.width<=0||rectTransform.rect.height<=0)return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            applying=true;
            try
            {
                m_Tracker.Clear();
                Bounds(header,0,0,1,.092f,new Vector2(0,1),Vector2.one);Box(headerTitle,.049f,0,.22f,1);
                // The replacement browser keeps its actual responsive right-hand column.
                Bounds(candidates,.677f,.092f,.323f,.908f,new Vector2(1,0),Vector2.one);
                Box(capacity,.423f,.028f,.34f,.068f);Box(capacityPlate,.423f,.031f,.32f,.061f);Box(capacityClick,.423f,.028f,.34f,.068f);
                Fill(list,.014f,.111f,.775f,.889f);
                Box(presentation,.106f,.103f,.567f,.872f);Box(stateStripe,0,0,.004f,.178f);Box(state,.012f,-.006f,.32f,.035f);Box(verticalCard,.014f,.033f,.45f,.955f);
                // CardProportions retains native FitInParent ownership. These roles use
                // its actual fitted dimensions; text and nine-slice transforms stay intact.
                Fill(surround,-.008f,-.003f,1.029f,1.018f);Box(filigree,0,0,.45f,.405f);Box(emblem,.005f,.002f,.22f,.16f);Box(wearer,-.015f,.078f,.096f,.066f);
                for(int i=0;i<5;i++){Box(rarity[i],.896f,.016f+.047f*i,.086f,.049f);float x=.313f+.078f*i;Box(tracks[i],x,.95f,.077f,.027f);Box(breaks[i],x,.95f,.077f,.027f);}
                Box(zoom,.735f,.014f,.129f,.079f);Fill(zoomGlyph,.13f,.13f,.74f,.74f);
                Box(cardName,.04f,.83f,.92f,.083f);Box(ornament,0,.749f,1,.249f);Box(attackSymbol,.052f,.938f,.065f,.046f);Box(healthSymbol,.77f,.938f,.065f,.046f);Box(attack,.122f,.925f,.18f,.066f);Box(health,.845f,.925f,.15f,.066f);
                Box(grade,.513f,.034f,.47f,.047f);Box(title,.513f,.084f,.474f,.067f);Box(story,.513f,.154f,.478f,.208f);Box(role,.523f,.392f,.46f,.067f);Box(skillTitle,.521f,.468f,.29f,.067f);Box(level,.74f,.467f,.247f,.069f);Box(skillDivider,.503f,.531f,.495f,.014f);Box(body,.517f,.55f,.477f,.218f);Box(status,.13f,.38f,.55f,.16f);
                // The picker retains its own sort, retry and presentation action columns.
                var bindings=transform.parent.GetComponent<BindingMap>();
                if(bindings)
                {
                    Action("sort",.125f,.03f,.29f,.062f);Action("retry",.315f,.57f,.16f,.068f);
                    Action("training",.727f,.78f,.247f,.091f);
                    Action("equip",.519f,.881f,.455f,.105f);Action("unequip",.519f,.881f,.455f,.105f);
                    void Action(string key,float x,float top,float width,float height)
                    {
                        var rect=(RectTransform)bindings.Require<GameButton>(key).transform;DirectoryLayout.Place(rect,(RectTransform)rect.parent,x,top,width,height);
                        rect.GetComponent<ButtonDefaultLayout>()?.SetLayoutHorizontal();
                    }
                }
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
