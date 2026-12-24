using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class MailLayout:UIBehaviour,ILayoutController
    {
        public enum Section{Page,Row,Reward}
        [SerializeField] private BindingMap bindings;
        [SerializeField] private Section section;
        private bool applying;
        // PresentRewards writes only the first count tiles. The remaining authored tiles still
        // respond to their Items parent until that actual writer takes ownership of each tile.
        private uint arrangedTiles;
        public Section Part=>section;
        public void Configure(BindingMap map,Section part)
        {
            if(!map||(part!=Section.Reward&&map.transform!=transform)||(part==Section.Reward&&map.Require<GameObject>("reward").transform!=transform))throw new InvalidOperationException("Mail layout requires its actual existing surface map.");
            bindings=map;section=part;OwnedRects();Apply();
        }
        public RectTransform[] OwnedRects()=>Layout(false);
        public RectTransform[] AuthoredTiles()
        {
            if(section!=Section.Reward)throw new InvalidOperationException("Only the reward surface owns authored tile defaults.");
            var tiles=new RectTransform[20];for(int i=0;i<tiles.Length;i++)tiles[i]=(RectTransform)bindings.Require<GameObject>("rewardTile"+i).transform;return tiles;
        }
        public void PresentGrid(int count)
        {
            if(section!=Section.Reward||count<0||count>20)throw new InvalidOperationException("Invalid actual Mail reward grid.");
            arrangedTiles|=(1u<<count)-1u;Apply();
        }
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();public void SetLayoutVertical()=>Apply();
        private void Apply()
        {
            if(applying||!bindings||!DirectoryLayout.CanWrite(this)||((RectTransform)transform).rect.width<=0||((RectTransform)transform).rect.height<=0)return;
            applying=true;try{Layout(true);}finally{applying=false;}
        }
        // 根据邮箱页、邮件行或领奖区域计算布局。参数 write 决定是否写入实际位置。返回 RectTransform[]，列出本层持有的控件。
        private RectTransform[] Layout(bool write)
        {
            var owned=new List<RectTransform>();void Add(RectTransform r){if(!r||owned.Contains(r))throw new InvalidOperationException("Original Mail role is missing or duplicated.");owned.Add(r);}
            void Box(RectTransform r,RectTransform p,float x,float y,float w,float h,bool sx=false,bool sy=false,float ax=.5f,float ay=.5f){Add(r);if(write)DirectoryLayout.Place(r,p,x,y,w,h,sx,sy,ax,ay);}
            void Area(RectTransform p,string name,float x,float y,float w,float h,bool sx=false,bool sy=false)=>Box(DirectoryLayout.Role(p,name),p,x,y,w,h,sx,sy);
            RectTransform Button(string key)=>(RectTransform)bindings.Require<GameButton>(key).transform;
            RectTransform Image(string key)=>bindings.Require<Image>(key).rectTransform;
            RectTransform Text(string key)=>bindings.Require<GameText>(key).rectTransform;
            var root=(RectTransform)transform;
            switch(section)
            {
                case Section.Page:
                {
                    if(write)
                    {
                        var confirmation=(RectTransform)bindings.Require<GameText>("confirmTitle").GetComponentInParent<BindingMap>(true).transform;
                        DirectoryLayout.Place(confirmation,(RectTransform)confirmation.parent,0,.285f,1,.43f,true);
                    }
                    var header=DirectoryLayout.Role(root,"Header");Box(header,root,0,0,1,.092f,true,false,.5f,1);Box(Text("title"),header,.067f,0,.24f,1);
                    // The bright line sits 74% across TapSelectBlue. Its right glow crosses the divider.
                    const float rail=164f/1920f;
                    Area(root,"Header rule",0,.092f,1,.002f,true);var tabs=DirectoryLayout.Role(root,"Tabs");Box(tabs,root,0,.105f,rail,.87f,false,true,0);
                    Box(Image("inboxSelected"),tabs,0,0,1.35f,.10f,true);Box(Image("historySelected"),tabs,0,.124f,1.35f,.10f,true);
                    Box(Button("inbox"),tabs,0,0,1,.10f,true);Box(Button("history"),tabs,0,.124f,1,.10f,true);
                    Box(Image("inboxIcon"),tabs,.325f,.015f,.305f,.07f);Box(Image("historyIcon"),tabs,.325f,.139f,.305f,.07f);
                    Box(DirectoryLayout.Role(root,"Tab rule"),root,rail,.094f,.0007f,.906f,false,true,0);
                    var scroll=bindings.Require<ScrollRect>("scroll");
                    Box((RectTransform)scroll.transform,root,.09f,.142f,.895f,.717f,true,true);
                    // 录屏在 1200 像素高时，相邻附件中心相距约 208 像素。设计稿高 1080，邮件行高 168。
                    if(write)scroll.content.GetComponent<VerticalLayoutGroup>().spacing=19.5f;
                    Box(Text("empty"),root,.10f,.53f,.87f,.07f);Box(Image("emptyIcon"),root,.52f,.475f,.03f,.04f);
                    Area(root,"Footer rule",.085f,.862f,.9f,.002f,true);var sort=Button("sort");Box(sort,root,.09f,.902f,.139f,.055f,false,false,0,0);Box(Image("sortIcon"),sort,.05f,.25f,.15f,.5f);Box(Text("sortLabel"),sort,.22f,0,.75f,1);
                    Box(Text("capacity"),root,.43f,.89f,.40f,.075f,false,false,1,0);Box(Text("historyHint"),root,.09f,.89f,.70f,.09f,false,false,0,0);
                    var all=Button("claimAll");Box(all,root,.835f,.89f,.145f,.075f,false,false,1,0);Box(Image("allArrow"),all,.73f,.24f,.18f,.52f);Box(Text("claimAllLabel"),all,.02f,0,.71f,1);
                    if(write){bindings.Require<GameObject>("row").GetComponent<MailLayout>().SetLayoutVertical();bindings.Require<GameObject>("reward").GetComponent<MailLayout>().SetLayoutVertical();}
                    break;
                }
                case Section.Row:
                {
                    // Native VerticalLayoutGroup/LayoutElement retain their real168 height.
                    var face=DirectoryLayout.Role(root,"Face");Box(face,root,.012f,.09f,.07f,.82f);Box(Image("avatar"),face,.033f,.033f,.934f,.934f);Box((RectTransform)bindings.Require<GameObject>("gm").transform,face,.56f,-.04f,.50f,.34f);
                    Box(Text("sender"),root,.087f,.13f,.49f,.29f);Box(Text("title"),root,.087f,.41f,.49f,.43f);Area(root,"Time divider",.62f,.12f,.001f,.72f);
                    Box(Text("timeLabel"),root,.631f,.20f,.125f,.24f);Box(Text("time"),root,.65f,.46f,.107f,.30f);Area(root,"Timer",.631f,.46f,.017f,.29f);
                    var item=DirectoryLayout.Role(root,"Attachment");
                    Box(item,root,.756f,.105f,.068f,.79f);
                    // 邮件列表只定位整个格子，数量与图标间距由 RewardItem 的邮件实例维护。
                    var tile=(RectTransform)bindings.Require<BindingMap>("rewardItem").transform;
                    Add(tile);
                    if(write)
                    {
                        tile.anchoredPosition=new Vector2(0,-2);
                        tile.localScale=Vector3.one*Mathf.Min(1,item.rect.width/108f);
                    }
                    Box(Button("action"),root,.842f,.27f,.145f,.48f);
                    break;
                }
                case Section.Reward:
                {
                    var panel=DirectoryLayout.Role(root,"Reward");Box(panel,root,0,119f/720f,1,474f/720f,true);Box(Text("rewardTitle"),panel,.12f,.035f,.76f,.12f);Box(Text("rewardBody"),panel,.15f,.24f,.70f,.08f);
                    Line(DirectoryLayout.Role(panel,"Title rule"),panel,.285f,.8275f,.43f,18);Line(DirectoryLayout.Role(panel,"Close rule"),panel,.2835f,.202f,.433f,15);
                    var items=bindings.Require<RectTransform>("rewardItems");Box(items,panel,.22f,.43f,.56f,.25f,true);var cover=(RectTransform)bindings.Require<GameObject>("rewardCoverCard").transform;Point(cover,panel,new Vector2(.5f,.471f),new Vector2(337.5f,222));
                    Box(DirectoryLayout.Role(cover,"Original illustration viewport"),cover,4f/225,12.5f/148,217f/225,123f/148,true,true);
                    Box(Text("rewardCloseLabel"),panel,.25f,.8275f,.5f,.08f);Point(DirectoryLayout.Role(panel,"Close arrow"),panel,new Vector2(.5f,.075f),new Vector2(33.75f,22.5f));
                    Box(bindings.Require<RawImage>("effectTitle").rectTransform,root,0,.068f,1,.333f,true);
                    for(int i=0;i<20;i++)
                    {
                        var tile=(RectTransform)bindings.Require<GameObject>("rewardTile"+i).transform;
                        if(write&&(arrangedTiles&(1u<<i))==0)DirectoryLayout.Place(tile,items,0,0,.105f,1);
                        Box(Text("rewardQuantity"+i),tile,0,.70f,1,.36f,true,false,.5f,0);
                    }
                    break;
                }
                default:throw new InvalidOperationException("Unknown Mail layout section.");
            }
            if(owned.Count!=(section==Section.Page?23:section==Section.Row?12:31))throw new InvalidOperationException("Original Mail role scope changed: "+section+"/"+owned.Count);
            return owned.ToArray();
            void Point(RectTransform r,RectTransform parent,Vector2 point,Vector2 size){Add(r);if(!write)return;r.anchorMin=r.anchorMax=Vector2.one*.5f;r.anchoredPosition=Vector2.Scale(parent.rect.size,point-Vector2.one*.5f);r.sizeDelta=size;}
            void Line(RectTransform r,RectTransform parent,float x,float middle,float w,float height){Add(r);if(!write)return;DirectoryLayout.Place(r,parent,x,1-middle,w,0);r.sizeDelta=new Vector2(r.sizeDelta.x,height);}
        }
    }
}
