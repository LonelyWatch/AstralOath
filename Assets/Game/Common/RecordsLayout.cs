using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class RecordsLayout:UIBehaviour,ILayoutController
    {
        public enum Section{Page,Row}
        [SerializeField] private BindingMap bindings;
        [SerializeField] private Section section;
        private bool applying;
        public void Configure(BindingMap map,Section part){if(!map||map.transform!=transform)throw new InvalidOperationException("Records layout requires its actual existing map.");bindings=map;section=part;OwnedRects();Apply();}
        public RectTransform[] OwnedRects()=>Layout(false);
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();public void SetLayoutVertical()=>Apply();
        private void Apply()
        {
            if(applying||!bindings||!DirectoryLayout.CanWrite(this)||((RectTransform)transform).rect.width<=0)return;
            applying=true;try{Layout(true);}finally{applying=false;}
        }
        private RectTransform[] Layout(bool write)
        {
            var owned=new List<RectTransform>();void Box(RectTransform r,RectTransform p,float x,float y,float w,float h,bool sx=false,bool sy=false,float ax=.5f,float ay=.5f){if(!r||owned.Contains(r))throw new InvalidOperationException("Original records role missing or duplicated.");owned.Add(r);if(write)DirectoryLayout.Place(r,p,x,y,w,h,sx,sy,ax,ay);}
            void Area(RectTransform p,string name,float x,float y,float w,float h,bool sx=false,bool sy=false)=>Box(DirectoryLayout.Role(p,name),p,x,y,w,h,sx,sy);
            RectTransform Text(string key)=>bindings.Require<GameText>(key).rectTransform;RectTransform Button(string key)=>(RectTransform)bindings.Require<GameButton>(key).transform;var root=(RectTransform)transform;
            switch(section)
            {
                case Section.Page:
                {
                    Box(DirectoryLayout.Role(root,"Header"),root,0,0,1,.092f,true,false,.5f,1);var body=DirectoryLayout.Role(root,"Body");Box(body,root,.10f,.115f,.80f,.85f,true,true);
                    Area(body,"HistoryIcon",0,0,.035f,.075f);Box(Button("mine"),body,.05f,0,.19f,.085f,false,false,0);Box(Button("all"),body,.25f,0,.19f,.085f,false,false,0);Area(body,"Rule",0,.093f,1,.008f,true);Box((RectTransform)bindings.Require<ScrollRect>("list").transform,body,0,.12f,1,.72f,true,true);
                    Box(Text("status"),body,.12f,.4f,.76f,.09f);Box(Button("previous"),body,.235f,.89f,.18f,.085f);Box(Button("next"),body,.585f,.89f,.18f,.085f);Box(Text("page"),body,.43f,.89f,.14f,.085f);
                    // Match cards share one fixed design canvas. Fit the complete frame, including the fifth plates.
                    var detail=(RectTransform)bindings.Require<GameObject>("detail").transform;
                    var frame=detail.GetComponent<BindingMap>().Require<RectTransform>("body");
                    owned.Add(frame);
                    if(write)
                    {
                        frame.anchorMin=frame.anchorMax=frame.pivot=new Vector2(.5f,.5f);
                        frame.sizeDelta=new Vector2(935,703)*1.5f;
                        float scale=Mathf.Min(detail.rect.width/1500f,detail.rect.height/1080f);
                        frame.anchoredPosition=new Vector2(0,21.75f*scale);
                        frame.localScale=Vector3.one*Mathf.Max(scale,.01f);
                    }
                    Box(Text("detailTitle"),frame,.078f,.067f,.84f,.058f);
                    Area(frame,"TitleRule",.065f,.130f,.865f,.017f,true);
                    Box(Text("detailAlly"),frame,.062f,.165f,.42f,.57f);
                    Box(Text("detailEnemy"),frame,.518f,.165f,.42f,.57f);
                    if (Text("detailAlly").gameObject.activeSelf)
                    {
                        Box(Text("detailStatus"),frame,.07f,.755f,.86f,.056f);
                        Box(Button("detailReplay"),frame,.397f,.829f,.206f,.071f);
                    }
                    else
                    {
                        Box(Text("detailStatus"),frame,.329f,.594f,.342f,.080f);
                        Box(Button("detailReplay"),frame,.357f,.694f,.206f,.071f);
                    }
                    if(write)bindings.Require<GameObject>("row").GetComponent<RecordsLayout>().SetLayoutHorizontal();break;
                }
                case Section.Row:
                {
                    // Native VLG owns each live row's162 height. The inactive prototype
                    // really spans content height (including0), so use its actual rect too.
                    var ally=bindings.Require<Image>("allyFace").GetComponentInParent<BindingMap>(true);
                    var enemy=bindings.Require<Image>("enemyFace").GetComponentInParent<BindingMap>(true);
                    if(!ally||!enemy)throw new InvalidOperationException("Original records avatar maps missing.");
                    Box(Text("metadata"),root,.022f,.117f,.205f,.228f);
                    Box(Text("number"),root,.022f,.386f,.205f,.228f);
                    Box(Text("outcome"),root,.022f,.655f,.205f,.228f);
                    Box((RectTransform)ally.transform,root,.234f,.104f,.081f,.723f);
                    Box(Text("ally"),root,.322f,.32f,.146f,.36f);
                    Box(Text("enemy"),root,.568f,.32f,.146f,.36f);
                    Box((RectTransform)enemy.transform,root,.721f,.104f,.081f,.723f);
                    Box(bindings.Require<Image>("versus").rectTransform,root,.473f,.09f,.09f,.82f);
                    Box((RectTransform)bindings.Require<GameObject>("allyWin").transform,root,.2365f,.672f,.076f,.286f);
                    Box((RectTransform)bindings.Require<GameObject>("enemyWin").transform,root,.7235f,.672f,.076f,.286f);
                    Box(Button("result"),root,.825f,.10f,.16f,.36f);
                    Box(Button("replay"),root,.825f,.54f,.16f,.36f);
                    if(write)bindings.Require<GameButton>("result").GetComponent<ButtonDefaultLayout>()?.SetLayoutHorizontal();break;
                }
                default:throw new InvalidOperationException("Unknown records layout section.");
            }
            if(owned.Count!=(section==Section.Page?18:12))throw new InvalidOperationException("Battle records layout role count changed: "+owned.Count);return owned.ToArray();
        }
    }
}
