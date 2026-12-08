using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class GmPanelLayout:UIBehaviour,ILayoutController
    {
        [SerializeField] private BindingMap bindings;
        private bool applying;
        private bool entryMoved;
        private Vector2 entryTravel;
        private DrivenRectTransformTracker tracker;
        private static readonly string[] Commands={"resources","inventory","forge","mail","diagnostics","hero","artifact","equipment","row","submit","copy","close","refresh","forgeSlot","forgeTier","forgeGrade","forgeSet","forgeMain","forgeMake","forgeSub0","forgeSub1","forgeSub2","forgeSub3","mailType","mailSender","mailPreviewMake","mailCategory","mailAdd","mailEdit","mailSend","mailAnother"};
        private static readonly string[] Inputs={"amount","filter","forgeEnhance","forgeCount","forgeRolls0","forgeRolls1","forgeRolls2","forgeRolls3","forgeValue0","forgeValue1","forgeValue2","forgeValue3","mailTitle","mailBody","mailExpiry","mailQuantity","mailSearch"};
        public void Configure(BindingMap map){if(!map||map.transform!=transform)throw new InvalidOperationException("GM layout must own its existing root map.");bindings=map;OwnedRects();Refresh();}
        public RectTransform[] OwnedRects()=>Layout(false);
        public void RequestLayout(){if(IsActive())LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);}
        public void MoveEntry(Vector2 travel)
        {
            entryMoved=true;entryTravel=new Vector2(Mathf.Clamp01(travel.x),Mathf.Clamp01(travel.y));ApplyEntry();
        }
        public void SetLayoutHorizontal()=>Refresh();
        public void SetLayoutVertical()=>Refresh();
        protected override void OnEnable(){base.OnEnable();Refresh();RequestLayout();}
        protected override void OnDisable(){tracker.Clear();base.OnDisable();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Refresh();}
        private void Refresh()
        {
            if(applying||!bindings||!gameObject.scene.IsValid()||((RectTransform)transform).rect.width<=0||((RectTransform)transform).rect.height<=0)return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this)||UnityEditor.EditorUtility.IsPersistent(bindings))return;
#endif
            applying=true;try{ApplyEntry();tracker.Clear();Layout(true);}finally{applying=false;}
        }
        private void ApplyEntry()
        {
            if(!bindings||!gameObject.scene.IsValid())return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this)||UnityEditor.EditorUtility.IsPersistent(bindings))return;
#endif
            var entry=(RectTransform)bindings.Require<GameButton>("entry").transform;var parent=(RectTransform)entry.parent;
            if(parent!=transform)throw new InvalidOperationException("GM entry must remain under its actual display owner.");
            var bounds=parent.rect;if(bounds.width<=0||bounds.height<=0)return;
            var size=entry.rect.size;var lower=bounds.min+Vector2.Scale(size,entry.pivot);var upper=bounds.max-Vector2.Scale(size,Vector2.one-entry.pivot);
            // Untouched entry keeps its original edge inset; a drag stores available-travel fraction.
            var position=entryMoved?lower+Vector2.Scale(upper-lower,entryTravel):new Vector2(upper.x-8,bounds.yMin+bounds.height*.67f);
            entry.anchorMin=entry.anchorMax=Vector2.one*.5f;entry.anchoredPosition=position-bounds.center;
        }
        private RectTransform[] Layout(bool write)
        {
            var owned=new List<RectTransform>();
            void Add(RectTransform r){if(!r||owned.Contains(r))throw new InvalidOperationException("Original GM role is missing or duplicated.");owned.Add(r);}
            RectTransform Obj(string key)=>(RectTransform)bindings.Require<GameObject>(key).transform;
            RectTransform Button(string key)=>(RectTransform)bindings.Require<GameButton>(key).transform;
            RectTransform Field(string key)=>(RectTransform)bindings.Require<TMP_InputField>(key).transform;
            RectTransform Label(string key)=>bindings.Require<GameText>(key).rectTransform;
            void Box(RectTransform r,RectTransform parent,float left,float top,float width,float height,bool spanX=false,bool spanY=false)
            {
                Add(r);if(!write)return;var available=parent.rect.size;if(available.x<=0||available.y<=0)return;
                var size=Vector2.Scale(available,new Vector2(width,height));var center=parent.rect.min+Vector2.Scale(available,new Vector2(left+width*.5f,1f-top-height*.5f));
                Place(r,parent,size,center,spanX,spanY);
            }
            void Area(RectTransform p,string path,float x,float y,float w,float h,bool sx=false,bool sy=false)=>Box(Role(p,path),p,x,y,w,h,sx,sy);
            void Caption(GameButton b,bool declared)
            {
                var rect=Role(b.transform,"Caption");if(declared)Add(rect);
                if(!write)return;
                if(b==bindings.Require<GameButton>("row"))b.GetComponent<GmRowLayout>()?.SetLayoutHorizontal();
                else Inset(rect,(RectTransform)b.transform,.03f,.04f);
            }
            void Rebuild(RectTransform r){if(write&&r.gameObject.activeInHierarchy)LayoutRebuilder.ForceRebuildLayoutImmediate(r);}

            // The entry's86x74 surface and its drag owner are independent of this dialog.
            var entry=Button("entry");Area(entry,"GM",.04f,.57f,.92f,.36f);Area(entry,"Help glyph",.18f,.07f,.64f,.55f);
            var overlay=Obj("panel");var dialog=Role(overlay,"Dialog");Box(dialog,overlay,0,.06f,1,.88f,true);
            Area(dialog,"Readable interior",.006f,.009f,.988f,.982f,true,true);
            Area(dialog,"Title",.23f,.014f,.54f,.082f);Area(dialog,"Title line",.21f,.105f,.58f,.0025f,true);
            // Main categories share one left column; each module keeps its existing internal controls.
            string[] tabs={"resources","inventory","forge","mail","diagnostics"};for(int i=0;i<tabs.Length;i++)Box(Button(tabs[i]),dialog,.04f,.145f+i*.125f,.16f,.095f);
            var editor=Obj("editor");Box(editor,dialog,.23f,.14f,.72f,.65f);
            var kinds=Obj("kinds");
            // Existing VLayout owns the58-unit kinds row and the flexible body.
            Rebuild(editor);string[] types={"hero","artifact","equipment"};for(int i=0;i<types.Length;i++)Box(Button(types[i]),kinds,i*.35f,0,.30f,1);
            var body=Role(editor,"Selection and action");var candidates=Role(body,"Candidates");Box(candidates,body,0,0,.55f,1,false,true);
            Rebuild(candidates);Box(Button("row"),body,0,0,.45f,.1f);
            Box(Label("selection"),body,.59f,.02f,.41f,.30f);Box(Label("amountLabel"),body,.63f,.36f,.33f,.11f);Box(Field("amount"),body,.63f,.48f,.33f,.17f);Box(Button("submit"),body,.63f,.70f,.33f,.18f);

            var forge=Obj("forgePanel");Box(forge,dialog,.23f,.14f,.72f,.65f);
            Box(Button("forgeSlot"),forge,0,0,.19f,.15f);Box(Button("forgeTier"),forge,.20f,0,.19f,.15f);Box(Button("forgeGrade"),forge,0,.18f,.19f,.15f);Box(Button("forgeSet"),forge,.20f,.18f,.19f,.15f);Box(Button("forgeMain"),forge,0,.36f,.39f,.16f);
            Box(Heading(forge,"forgeEnhance"),forge,0,.56f,.185f,.10f);Box(Heading(forge,"forgeCount"),forge,.205f,.56f,.185f,.10f);Box(Field("forgeEnhance"),forge,0,.67f,.185f,.15f);Box(Field("forgeCount"),forge,.205f,.67f,.185f,.15f);
            var stats=Role(forge,"Substats");Box(stats,forge,.425f,0,.575f,1,false,true);
            string[] columns={"forgeSub","forgeRolls","forgeValue","forgeRange"};float[] left={0,.32f,.49f,.68f},width={.31f,.15f,.18f,.32f};
            for(int i=0;i<4;i++)Box(Heading(stats,columns[i]),stats,left[i],0,width[i],.11f);
            for(int row=0;row<4;row++)
            {
                var r=(RectTransform)bindings.Require<CanvasGroup>("forgeRow"+row).transform;Box(r,stats,0,.14f+row*.17f,1,.14f,true);
                Box(Button("forgeSub"+row),r,0,0,.31f,1);Box(Field("forgeRolls"+row),r,.32f,0,.15f,1);Box(Field("forgeValue"+row),r,.49f,0,.18f,1);Box(Label("forgeRange"+row),r,.68f,0,.32f,1);
            }
            Box(Label("forgeBudget"),forge,0,.84f,.56f,.15f);Box(Button("forgeMake"),forge,.67f,.83f,.33f,.16f);

            var mail=Obj("mailPanel");Box(mail,dialog,.23f,.14f,.72f,.65f);Box(Label("mailRecipient"),mail,0,0,1,.065f,true);
            var compose=Obj("mailCompose");Box(compose,mail,0,.08f,1,.92f,true);
            Area(compose,"Templates heading",0,0,.235f,.075f);Box((RectTransform)bindings.Require<ScrollRect>("mailTemplates").transform,compose,0,.09f,.235f,.91f);
            var draft=Role(compose,"Draft");Box(draft,compose,.255f,0,.39f,1,false,true);
            Box(Button("mailType"),draft,0,0,.48f,.11f);Box(Button("mailSender"),draft,.52f,0,.48f,.11f);Box(Field("mailTitle"),draft,0,.14f,1,.10f,true);Box(Field("mailBody"),draft,0,.27f,1,.18f,true);
            Area(draft,"Expiry label",0,.47f,.57f,.08f);Box(Field("mailExpiry"),draft,.6f,.47f,.4f,.09f);Area(draft,"Attachments heading",0,.58f,1,.07f,true);Box((RectTransform)bindings.Require<ScrollRect>("mailAttachments").transform,draft,0,.66f,1,.21f,true);Box(Button("mailPreviewMake"),draft,0,.89f,1,.11f,true);
            var catalog=Role(compose,"Reward catalog");Box(catalog,compose,.67f,0,.33f,1,false,true);Box(Button("mailCategory"),catalog,0,0,1,.11f,true);Box(Field("mailSearch"),catalog,0,.14f,1,.1f,true);Box((RectTransform)bindings.Require<ScrollRect>("mailResources").transform,catalog,0,.27f,1,.50f,true);Box(Field("mailQuantity"),catalog,0,.81f,.37f,.11f);Box(Button("mailAdd"),catalog,.41f,.81f,.59f,.11f);Area(catalog,"Catalog hint",0,.94f,1,.06f,true);
            var preview=Obj("mailPreview");Box(preview,mail,0,.08f,1,.92f,true);Box((RectTransform)bindings.Require<ScrollRect>("mailFrozen").transform,preview,0,0,1,.77f,true);Box(Label("mailReceipt"),preview,0,.79f,1,.075f,true);Box(Button("mailEdit"),preview,.16f,.89f,.30f,.11f);Box(Button("mailSend"),preview,.54f,.89f,.30f,.11f);Box(Button("mailAnother"),preview,.35f,.89f,.30f,.11f);
            Box(Label("report"),dialog,.23f,.20f,.72f,.40f);Box(Button("copy"),dialog,.49f,.66f,.20f,.10f);Box(Label("status"),dialog,.10f,.815f,.80f,.06f);Box(Button("close"),dialog,.31f,.883f,.18f,.09f);Box(Button("refresh"),dialog,.51f,.883f,.18f,.09f);

            // Normal scroll/fitter controllers keep ownership of content and row sizes.
            foreach(string key in new[]{"items","mailTemplates","mailResources","mailAttachments","mailFrozen"})Rebuild((RectTransform)bindings.Require<ScrollRect>(key).transform);
            foreach(string key in Commands)Caption(bindings.Require<GameButton>(key),true);
            foreach(string key in Inputs){var input=bindings.Require<TMP_InputField>(key);Add(input.textViewport);if(write)Inset(input.textViewport,(RectTransform)input.transform,.034f,.03f);}
            if(owned.Count!=139)throw new InvalidOperationException("Original139 GM semantic role count changed: "+owned.Count);return owned.ToArray();
        }
        private void Inset(RectTransform r,RectTransform p,float x,float y)
        {var size=p.rect.size;if(size.x<=0||size.y<=0)return;Place(r,p,new Vector2(size.x*(1-2*x),size.y*(1-2*y)),p.rect.center,true,true);}
        private void Place(RectTransform r,RectTransform p,Vector2 size,Vector2 center,bool spanX,bool spanY)
        {
            tracker.Add(this,r,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
            Vector2 min=new Vector2(spanX?0:.5f,spanY?0:.5f),max=new Vector2(spanX?1:.5f,spanY?1:.5f);var reference=p.rect.min+Vector2.Scale(p.rect.size,min+Vector2.Scale(max-min,r.pivot));
            r.anchorMin=min;r.anchorMax=max;r.sizeDelta=size-Vector2.Scale(p.rect.size,max-min);r.anchoredPosition=center+Vector2.Scale(r.pivot-Vector2.one*.5f,size)-reference;
        }
        private static RectTransform Role(Transform parent,string path){var rect=parent.Find(NodeLabel.Path(path)) as RectTransform;if(!rect)throw new InvalidOperationException("Missing original GM role: "+path);return rect;}
        private static RectTransform Heading(Transform parent,string name)
        {var found=parent.Cast<Transform>().Where(t=>t.name==NodeLabel.Format(name)&&t.GetComponent<GameText>()).ToArray();if(found.Length!=1)throw new InvalidOperationException("Original GM heading identity is not unique: "+name);return (RectTransform)found[0];}
    }
}
