using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class RoomChatLayout:UIBehaviour,ILayoutController
    {
        public enum Section{Page,Chat,System}
        [SerializeField] private BindingMap bindings;
        [SerializeField] private Section section;
        private bool applying;
        public void Configure(BindingMap map,Section part){if(!map||map.transform!=transform)throw new InvalidOperationException("Chat layout requires its actual existing map.");bindings=map;section=part;OwnedRects();Apply();}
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
            var owned=new List<RectTransform>();void Add(RectTransform r){if(!r||owned.Contains(r))throw new InvalidOperationException("Original chat role missing or duplicated.");owned.Add(r);}
            void Box(RectTransform r,RectTransform p,float x,float y,float w,float h,bool sx=false,bool sy=false,float ax=.5f,float ay=.5f){Add(r);if(write)DirectoryLayout.Place(r,p,x,y,w,h,sx,sy,ax,ay);}
            void Area(RectTransform p,string name,float x,float y,float w,float h,bool sx=false,bool sy=false)=>Box(DirectoryLayout.Role(p,name),p,x,y,w,h,sx,sy);
            RectTransform Text(string key)=>bindings.Require<GameText>(key).rectTransform;var root=(RectTransform)transform;
            switch(section)
            {
                case Section.Page:
                {
                    var chat=DirectoryLayout.Role(root,"Arena chat");Box(chat,root,.605f,0,.395f,1,false,true,1);Area(chat,"Chat heading board",0,0,1,.147f,true);Area(chat,"Chat title",.044f,.008f,.91f,.066f);
                    Tab(false);Tab(true);Area(chat,"Channel separator",.03f,.136f,.94f,.022f,true);
                    var contents=(RectTransform)bindings.Require<GameObject>("roomChatContents").transform;
                    Area(contents,"Participant board",.021f,.149f,.958f,.079f,true);Area(contents,"Participants icon",.05f,.162f,.061f,.059f);Area(contents,"Member count caption",.119f,.157f,.31f,.037f);Box(Text("count"),contents,.119f,.187f,.55f,.041f);Area(contents,"Participant separator",.03f,.220f,.94f,.022f,true);Box((RectTransform)bindings.Require<ScrollRect>("messages").transform,contents,.035f,.245f,.93f,.613f,true);
                    var input=bindings.Require<TMPro.TMP_InputField>("message");var keyboard=input.GetComponentInParent<OnScreenKeyboardInset>(true);if(!keyboard)throw new InvalidOperationException("Original chat composer keyboard owner missing.");var footer=(RectTransform)keyboard.transform;Add(footer);
                    if(write)
                    {
                        // offsetMin.y is the existing IME writer's bottom lift in both the
                        // original proportional footer and this bottom-point footer. It is
                        // retained across resize; no cached position or keyboard polling.
                        float lift=footer.offsetMin.y,height=contents.rect.height*.147f;
                        footer.anchorMin=Vector2.zero;footer.anchorMax=Vector2.right;footer.sizeDelta=new Vector2(0,height);footer.anchoredPosition=new Vector2(0,height*footer.pivot.y+lift);
                    }
                    Area(footer,"Composer shade",.016f,.19f,.968f,.79f,true);var status=(RectTransform)bindings.Require<GameObject>("statusBoard").transform;Box(status,footer,.035f,-.144f,.93f,.264f,true);Box(Text("status"),status,.03f,0,.94f,1,true,true);Area(footer,"Message divider",.03f,.134f,.94f,.143f,true);
                    var emoji=(RectTransform)bindings.Require<GameButton>("emoji").transform;Box(emoji,footer,.032f,.325f,.089f,.538f);Area(emoji,"Emoji icon",.16f,.16f,.68f,.68f);
                    Box((RectTransform)input.transform,footer,.132f,.325f,.558f,.538f);Box(input.textViewport,(RectTransform)input.transform,.034f,.03f,.932f,.94f,true,true);Box((RectTransform)bindings.Require<GameButton>("send").transform,footer,.707f,.325f,.26f,.538f);
                    Box(bindings.Require<RectTransform>("publicChannelHost"),chat,0,.147f,1,.853f,true,true);
                    if(write){bindings.Require<GameObject>("chatRow").GetComponent<RoomChatLayout>().SetLayoutHorizontal();bindings.Require<GameObject>("systemRow").GetComponent<RoomChatLayout>().SetLayoutHorizontal();}
                    void Tab(bool isPublic){var tab=(RectTransform)bindings.Require<GameButton>(isPublic?"channelTab":"arenaTab").transform;Box(tab,chat,isPublic?.312f:.586f,.079f,.272f,.069f);Area(tab,isPublic?"Channel symbol":"Arena symbol",.12f,.18f,.19f,.64f);Area(tab,isPublic?"Channel label":"Channel name",.29f,0,.62f,1,true,true);}
                    break;
                }
                case Section.Chat:
                {
                    float width=root.rect.width;var avatar=(RectTransform)bindings.Require<BindingMap>("avatar").transform;Add(avatar);
                    var heading=(RectTransform)bindings.Require<GameText>("sender").transform.parent;Add(heading);var body=Text("body");Add(body);var sticker=bindings.Require<Image>("sticker").rectTransform;Add(sticker);
                    if(write)
                    {
                        // Native VLG owns root height; the hidden template legitimately has H0.
                        // Avatar/heading/sticker retain fixed vertical design units. Body fills
                        // the remaining sender column and its actual width drives TMP measure.
                        avatar.anchorMin=avatar.anchorMax=Vector2.up;avatar.sizeDelta=new Vector2(width*.132f,100);avatar.anchoredPosition=new Vector2(avatar.sizeDelta.x*avatar.pivot.x,-100*(1-avatar.pivot.y));
                        heading.anchorMin=Vector2.up;heading.anchorMax=Vector2.one;heading.offsetMin=new Vector2(width*.146f,-46);heading.offsetMax=new Vector2(-width*(1-(.146f+.825f)),-4);
                        body.anchorMin=Vector2.zero;body.anchorMax=Vector2.one;body.offsetMin=new Vector2(width*.146f,6);body.offsetMax=new Vector2(-width*(1-(.146f+.832f)),-51);
                        sticker.anchorMin=sticker.anchorMax=Vector2.up;sticker.anchoredPosition=new Vector2(width*.146f,-48);sticker.sizeDelta=new Vector2(142,114);
                    }
                    break;
                }
                case Section.System:
                {
                    var body=Text("body");Add(body);if(write){body.anchorMin=Vector2.zero;body.anchorMax=Vector2.one;body.offsetMin=new Vector2(root.rect.width*.03f,0);body.offsetMax=new Vector2(-root.rect.width*(1-(.03f+.94f)),0);}break;
                }
                default:throw new InvalidOperationException("Unknown chat layout section.");
            }
            if(owned.Count!=(section==Section.Page?27:section==Section.Chat?4:1))throw new InvalidOperationException("Original chat32 role count changed: "+owned.Count);return owned.ToArray();
        }
    }
}
