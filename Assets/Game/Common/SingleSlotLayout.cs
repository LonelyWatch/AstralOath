using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class SingleSlotLayout:LayoutGroup
    {
        [Serializable] sealed class Column
        {
            public RectTransform root,empty,emptyIcon,emptyText,stripe,state,artwork,grade,title,description,mainBand,mainIcon,stats,setBand,setIcon,setLabel;
            public IEnumerable<RectTransform> Rects=>new[]{root,empty,emptyIcon,emptyText,stripe,state,artwork,grade,title,description,mainBand,mainIcon,stats,setBand,setIcon,setLabel};
        }
        [SerializeField] RectTransform header,headerRule,headerTitle,body,currentShade,candidateShade,listEdge,sortCaption,capacity,list,rowTemplate,popupBounds,closeHint,feedback,retry,retryCaption,qualityDirectory;
        [SerializeField] Column current=new Column(),candidate=new Column();
        RectTransform currentStat,candidateStat;
        bool applying;
        public IEnumerable<RectTransform> OwnedRects=>new[]{header,headerRule,headerTitle,body,currentShade,candidateShade,listEdge,sortCaption,capacity,list,rowTemplate,popupBounds,closeHint,feedback,retry,retryCaption,qualityDirectory}.Concat(current.Rects).Concat(candidate.Rects);
        public void Configure(RectTransform root)
        {
            if(root!=rectTransform)throw new InvalidOperationException("Single slot page must retain its original root.");
            RectTransform Find(string path)=>(RectTransform)root.Find(NodeLabel.Path(path));
            RectTransform Compare(string path)=>Find("Single slot comparison/"+path);
            RectTransform Body(string path)=>Compare("Side by side comparison/"+path);
            Column Make(string name)
            {
                RectTransform Child(string path)=>Body(name+"/"+path);
                RectTransform Detail(string path)=>Child("Visible item/"+path);
                return new Column{root=Body(name),empty=Child("No equipment"),emptyIcon=Child("No equipment/Information"),emptyText=Child("No equipment/Empty message"),stripe=Detail("Selection side rule"),state=Detail("Item state"),artwork=Detail("Square equipment art"),grade=Detail("Quality and slot"),title=Detail("Equipment name"),description=Detail("Item description"),mainBand=Detail("Main property band"),mainIcon=Detail("Main property icon"),stats=Detail("Secondary properties and score"),setBand=Detail("Set band"),setIcon=Detail("Set icon"),setLabel=Detail("Equipped set pieces")};
            }
            header=Compare("Equipment title");headerRule=Compare("Equipment title/Header rule");headerTitle=Compare("Equipment title/Equipping");body=Compare("Side by side comparison");
            currentShade=Body("Current equipment shade");candidateShade=Body("Candidate list shade");listEdge=Body("Candidate list edge");sortCaption=Body("Current sorting");capacity=Body("Slot count");list=Body("Available equipment");rowTemplate=Body("Single slot candidate template");
            popupBounds=Find("Equipped item detail/Detail safe area");closeHint=Find("Equipped item detail/Close hint");feedback=Find("Request feedback");retry=Find("Reload inventory");retryCaption=Find("Reload inventory/Caption");qualityDirectory=Find("Popup quality graphics");current=Make("Currently equipped");candidate=Make("Selected candidate");
            if(OwnedRects.Count()!=49||OwnedRects.Any(rect=>!rect)||OwnedRects.Distinct().Count()!=49)throw new InvalidOperationException("Single slot page requires its49 original roles; native row inner4 have a separate owner.");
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
            if(applying||OwnedRects.Count()!=49||OwnedRects.Any(rect=>!rect)||rectTransform.rect.width<=0||rectTransform.rect.height<=0)return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            applying=true;try
            {
                m_Tracker.Clear();
                Bounds(header,0,0,1,.092f,new Vector2(0,1),Vector2.one);Fill(headerRule,0,.984f,1,.016f);Title();
                Fill(body,0,.091f,1,.909f);Fill(currentShade,.374f,0,.304f,1);Fill(candidateShade,.678f,0,.322f,1);Box(listEdge,.6775f,.015f,.001f,.974f);
                ArrangeColumn(current,.080f,.286f);ArrangeColumn(candidate,.381f,.284f);
                Box(sortCaption,.744f,.031f,.064f,.062f);Box(capacity,.838f,.031f,.076f,.062f);
                HeaderPlate("SortPlate",.721f,.091f);
                HeaderPlate("CapacityPlate",.818f,.099f);
                void HeaderPlate(string name,float x,float width)
                {
                    if(!(body.Find(name) is RectTransform plate))return;
                    Box(plate,x,.031f,width,.062f);
                    if(plate.Find("Symbol") is RectTransform symbol)Box(symbol,.065f,.20f,.17f,.60f);
                }
                Fill(list,.684f,.115f,.247f,.885f);
                // Only the original inactive prototype belongs to this page. Its clones
                // retain native VLayout root geometry and SlotRowLayout inner geometry.
                Box(rowTemplate,0,0,.26f,.14f);rowTemplate.GetComponent<SlotRowLayout>()?.Arrange();
                var bindings=GetComponent<BindingMap>();
                if(!currentStat)currentStat=(RectTransform)bindings.Require<BindingMap>("current").Require<BindingMap>("main").transform;
                if(!candidateStat)candidateStat=(RectTransform)bindings.Require<BindingMap>("candidate").Require<BindingMap>("main").transform;
                StatRowFrames.Comparison(currentStat);StatRowFrames.Comparison(candidateStat);
                // The lower action spans the column. Enhancement belongs to the smaller row above.
                foreach(string key in new[]{"unequip","equip"})Action(key,.016f,.889f,.968f,.110f);
                foreach(string key in new[]{"currentEnhance","candidateEnhance"})Action(key,.511f,.797f,.473f,.087f);
                void Action(string key,float left,float top,float width,float height)
                {
                    var rect=(RectTransform)bindings.Require<GameButton>(key).transform;DirectoryLayout.Place(rect,(RectTransform)rect.parent,left,top,width,height);
                    rect.GetComponent<ButtonDefaultLayout>()?.SetLayoutHorizontal();
                }
                Fill(popupBounds,.034f,.058f,.932f,.831f);Box(closeHint,.32f,.931f,.36f,.05f);Box(feedback,.315f,.77f,.39f,.07f);Box(retry,.437f,.841f,.126f,.06f);Fill(retryCaption,.03f,.04f,.94f,.92f);
                // This directory remains inactive and only supplies quality sprites.
                // Preserve its measured rectangle too; never use it as visible content.
                Box(qualityDirectory,0,0,.01f,.01f);
            }
            finally{applying=false;}
        }
        void ArrangeColumn(Column column,float x,float width)
        {
            Box(column.root,x,.009f,width,.975f);Box(column.empty,0,.39f,1,.15f);
            Box(column.emptyIcon,.473f,.052f,.054f,.25f);Fill(column.emptyText,0,.25f,1,.51f);
            Box(column.stripe,0,.003f,.008f,.188f);Box(column.state,.019f,0,.83f,.038f);
            Box(column.artwork,.013f,.041f,.225f,.154f);Box(column.grade,.255f,.051f,.745f,.049f);
            Box(column.title,.255f,.085f,.745f,.057f);Box(column.description,.023f,.206f,.95f,.097f);
            Box(column.mainBand,.011f,.315f,.979f,.069f);Box(column.mainIcon,.028f,.324f,.068f,.05f);
            Box(column.stats,.026f,.399f,.946f,.28f);Box(column.setBand,.011f,.698f,.979f,.066f);
            Box(column.setIcon,.022f,.704f,.082f,.056f);Box(column.setLabel,.107f,.698f,.771f,.066f);
        }
        void Title()
        {
            // Use the existing bound back instance, not a repeated sourceUID. The
            // original fixed99 click area reserves six further design units of space.
            var back=(RectTransform)GetComponent<BindingMap>().Require<GameButton>("back").transform;float inset=back.rect.width+6f;var size=((RectTransform)headerTitle.parent).rect.size;
            m_Tracker.Add(this,headerTitle,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
            headerTitle.anchorMin=new Vector2(0,0);headerTitle.anchorMax=new Vector2(0,1);headerTitle.sizeDelta=new Vector2(size.x*.4f-inset,0);headerTitle.anchoredPosition=new Vector2(size.x*.4f*headerTitle.pivot.x+inset*(1-headerTitle.pivot.x),0);
        }
        void Box(RectTransform rect,float x,float top,float width,float height)=>Bounds(rect,x,top,width,height,Vector2.one*.5f,Vector2.one*.5f);
        void Fill(RectTransform rect,float x,float top,float width,float height)=>Bounds(rect,x,top,width,height,Vector2.zero,Vector2.one);
        void Bounds(RectTransform rect,float x,float top,float width,float height,Vector2 min,Vector2 max)
        {
            var size=((RectTransform)rect.parent).rect.size;var lower=new Vector2(x,1-top-height);var upper=new Vector2(x+width,1-top);var reference=lower+Vector2.Scale(upper-lower,rect.pivot);var anchor=min+Vector2.Scale(max-min,rect.pivot);
            m_Tracker.Add(this,rect,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
            rect.anchorMin=min;rect.anchorMax=max;rect.anchoredPosition=Vector2.Scale(reference-anchor,size);rect.sizeDelta=Vector2.Scale(upper-lower-(max-min),size);
        }
    }
}
