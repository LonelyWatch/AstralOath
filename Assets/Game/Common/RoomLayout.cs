using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class RoomLayout:UIBehaviour,ILayoutController
    {
        public enum Section{Page,Member}
        [SerializeField] private BindingMap bindings;
        [SerializeField] private Section section;
        private bool applying;
        public Section Part=>section;
        public void Configure(BindingMap map,Section part){if(!map||map.transform!=transform)throw new InvalidOperationException("Room layout requires its actual existing map.");bindings=map;section=part;OwnedRects();Apply();}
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
            var owned=new List<RectTransform>();void Box(RectTransform r,RectTransform p,float x,float y,float w,float h,bool sx=false,bool sy=false,float ax=.5f){if(!r||owned.Contains(r))throw new InvalidOperationException("Original Room role is missing or duplicated.");owned.Add(r);if(write)DirectoryLayout.Place(r,p,x,y,w,h,sx,sy,ax);}
            void Area(RectTransform p,string name,float x,float y,float w,float h,bool sx=false,bool sy=false)=>Box(DirectoryLayout.Role(p,name),p,x,y,w,h,sx,sy);
            RectTransform Text(string key)=>bindings.Require<GameText>(key).rectTransform;RectTransform Button(string key)=>(RectTransform)bindings.Require<GameButton>(key).transform;
            var root=(RectTransform)transform;
            switch(section)
            {
                case Section.Page:
                {
                    var left=DirectoryLayout.Role(root,"Room contents");Box(left,root,0,0,.604f,1,false,true,0);Area(left,"Room header shading",0,-.020f,1,.266f,true);
                    var leave=Button("leave");Box(leave,left,.024f,.012f,.077f,.065f);Area(leave,"Leave icon",0,-.17f,1,1.34f,true);Area(left,"Room heading",.12f,.007f,.80f,.074f);
                    Area(left,"Top rule",.024f,.079f,.954f,.023f,true);Area(left,"Rule board",.330f,.128f,.35f,.190f);Area(left,"Battle rule icon",.446f,.184f,.034f,.035f);Area(left,"Battle rule caption",.481f,.183f,.21f,.043f);Area(left,"Rule accent",.39f,.221f,.22f,.021f);Box(Text("rule"),left,.37f,.236f,.27f,.045f);
                    var host=(RectTransform)bindings.Require<BindingMap>("host").transform;var guest=(RectTransform)bindings.Require<BindingMap>("guest").transform;Box(host,left,.148f,.251f,.155f,.197f);Box(guest,left,.651f,.251f,.155f,.197f);Area(host,"Host rank",.943f,.326f,.52f,.49f);Area(guest,"Guest rank",.943f,.326f,.52f,.49f);
                    Box(bindings.Require<Image>("vacant").rectTransform,left,.621f,.431f,.242f,.136f);var empty=(RectTransform)bindings.Require<GameObject>("emptyInfo").transform;Box(empty,left,.552f,.254f,.38f,.115f);Area(empty,"Info",.42f,.02f,.16f,.37f);Area(empty,"Empty label",0,.42f,1,.47f,true);
                    Box(Text("hostName"),left,.076f,.443f,.37f,.048f);Box(Text("guestName"),left,.548f,.443f,.38f,.048f);Area(left,"Versus",.424f,.311f,.17f,.192f);Box(Button("start"),left,.405f,.518f,.19f,.078f);Box(Text("guestReady"),left,.651f,.55f,.155f,.042f);
                    Area(left,"Member list shade",-.246f,.523f,1.481f,.612f,true);Area(left,"Members divider",.024f,.628f,.954f,.026f,true);Box((RectTransform)bindings.Require<ScrollRect>("members").transform,left,.024f,.655f,.946f,.310f,true);
                    var settings=(RectTransform)bindings.Require<GameObject>("draftSettings").transform;DraftButton(true);DraftButton(false);FirstPick(false);FirstPick(true);
                    Box(DirectoryLayout.Role(root,"Chat separator"),root,.602f,0,.0022f,1,false,true);
                    Picker(true);Picker(false);if(write)bindings.Require<GameObject>("memberRow").GetComponent<RoomLayout>().SetLayoutVertical();
                    void DraftButton(bool protection)
                    {
                        const float roomWidth=1280f*.604f,height=51;float width=protection?100:64;var r=Button(protection?"banProtection":"prebanCount");Box(r,settings,.537f+(protection?0:101f/roomWidth),(720-594-height)/720,width/roomWidth,height/720);
                        float size=protection?48:43,x=protection?28:28.8f,y=protection?27:28;Box(DirectoryLayout.Role(r,"Icon"),r,(x-size/2)/width,(height-y-size/2)/height,size/width,size/height);
                        float valueWidth=protection?46:21,valueX=protection?68:48;Box(Text(protection?"protectionLabel":"prebanLabel"),r,(valueX-valueWidth/2)/width,0,valueWidth/width,1);
                    }
                    void FirstPick(bool visiting)
                    {
                        var r=Button(visiting?"guestFirstPick":"firstPick");Box(r,settings,visiting?.681f:.190f,.489f,.190f,.054f);Area(r,"Check box",.02f,.07f,.22f,.86f);Box(bindings.Require<Image>(visiting?"guestFirstPickCheck":"firstPickCheck").rectTransform,r,.02f,.07f,.22f,.86f);Box(Text(visiting?"guestFirstPickLabel":"firstPickLabel"),r,.258f,0,.74f,1);
                    }
                    void Picker(bool preban)
                    {
                        var picker=bindings.Require<GameObject>(preban?"prebanPicker":"protectionPicker");var map=picker.GetComponent<BindingMap>();var panel=DirectoryLayout.Role(picker.transform,"Panel");Box(panel,(RectTransform)picker.transform,preban?.357f:.179f,preban?.187f:.175f,.228f,preban?.328f:.295f);
                        Area(panel,"Title",.04f,.057f,.92f,.125f);Area(panel,"Divider",preban?.063f:.055f,preban?.218f:.253f,preban?.874f:.89f,preban?.044f:.015f,true);Area(panel,"Description",.055f,.311f,.89f,.205f);
                        int count=preban?4:2;for(int i=0;i<count;i++){int column=preban?i:1-i;Box((RectTransform)map.Require<GameButton>("choice"+i).transform,panel,preban?.063f+.231f*column:.073f+.439f*column,preban?.642f:.713f,preban?.191f:.399f,preban?.241f:.187f);}
                    }
                    break;
                }
                case Section.Member:
                {
                    // The hidden authoring template really has H0. Native Grid clones acquire
                    // their420x100 cell before this same dimension callback lays out their content.
                    var avatar=(RectTransform)bindings.Require<BindingMap>("avatar").transform;Box(avatar,root,.002f,.024f,.245f,.95f);Area(avatar,"Member rank",.67f,.58f,.36f,.40f);Box(Text("name"),root,.263f,.12f,.727f,.72f);break;
                }
                default:throw new InvalidOperationException("Unknown Room layout section.");
            }
            if(owned.Count!=(section==Section.Page?56:3))throw new InvalidOperationException("Original Room59 role count changed: "+owned.Count);return owned.ToArray();
        }
    }
}
