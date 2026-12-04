using System;
using System.Collections.Generic;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class DirectoryLayout:UIBehaviour,ILayoutController
    {
        [SerializeField] private BindingMap bindings;
        private bool applying;
        public void Configure(BindingMap map){if(!map||map.transform!=transform)throw new InvalidOperationException("Directory layout requires its actual root map.");bindings=map;OwnedRects();Apply();}
        public RectTransform[] OwnedRects()=>Layout(false);
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();public void SetLayoutVertical()=>Apply();
        private void Apply()
        {
            if(applying||!bindings||!CanWrite(this)||((RectTransform)transform).rect.width<=0||((RectTransform)transform).rect.height<=0)return;
            applying=true;try
            {
                Layout(true);
                var create=(RectTransform)bindings.Require<GameButton>("create").transform;
                Place(create,(RectTransform)create.parent,.818f,.022f,.175f,.083f);
                var submit=(RectTransform)bindings.Require<GameButton>("submitSearch").transform;
                Place(submit,(RectTransform)submit.parent,.68f,.10f,.295f,.46f);
                create.GetComponent<ButtonDefaultLayout>()?.SetLayoutHorizontal();submit.GetComponent<ButtonDefaultLayout>()?.SetLayoutHorizontal();
                var label=create.GetComponent<BindingMap>().Require<GameText>("label").rectTransform;
                Place(label,(RectTransform)label.parent,.04f,0,.90f,.92f);
            }finally{applying=false;}
        }
        private RectTransform[] Layout(bool write)
        {
            var owned=new List<RectTransform>();void Add(RectTransform r){if(!r||owned.Contains(r))throw new InvalidOperationException("Original directory role is missing or duplicated.");owned.Add(r);}
            void Box(RectTransform r,RectTransform p,float x,float y,float w,float h,bool sx=false,bool sy=false,float ax=.5f,float ay=.5f){Add(r);if(write)Place(r,p,x,y,w,h,sx,sy,ax,ay);}
            void Area(RectTransform p,string name,float x,float y,float w,float h,bool sx=false,bool sy=false)=>Box(Role(p,name),p,x,y,w,h,sx,sy);
            RectTransform Button(string key)=>(RectTransform)bindings.Require<GameButton>(key).transform;
            var root=(RectTransform)transform;var header=Role(root,"Header");Box(header,root,0,0,1,.092f,true,false,.5f,1);Area(header,"Bottom border",0,.98f,1,.015f,true);
            var season=Role(root,"Season profile");Box(season,root,0,.092f,.193f,.908f,false,true,0);
            Area(season,"Season shadow",0,0,.93f,1,true,true);Area(season,"Season edge",0,.007f,1,1.009f,true,true);
            Area(season,"Season",.075f,.035f,.80f,.066f);Area(season,"Season separator left",.068f,.127f,.40f,.013f);Area(season,"Season separator right",.468f,.127f,.40f,.013f);
            Area(season,"Placement emblem",.207f,.156f,.535f,.215f);Area(season,"Placement",.078f,.382f,.79f,.055f);Area(season,"Placement count",.09f,.46f,.77f,.055f);
            Area(season,"Profile separator left",.080f,.532f,.395f,.019f);Area(season,"Profile separator right",.475f,.532f,.395f,.019f);Area(season,"Win rate",.07f,.564f,.81f,.06f);Area(season,"Win streak",.07f,.622f,.81f,.05f);
            for(int i=0;i<3;i++){float x=.16f+.213f*i;Area(season,"Outcome icon "+i,x,.706f,.19f,.086f);Area(season,"Outcome count "+i,x,.788f,.19f,.043f);}
            Area(season,"Global restrictions icon",.413f,.840f,.12f,.041f);Area(season,"Global restrictions",.027f,.886f,.89f,.054f);
            var navigation=Role(root,"Mode navigation");Box(navigation,root,.814f,.092f,.186f,.908f,false,true,1);
            var tower=Button("tower");Box(tower,navigation,0,0,1,.144f,true);Area(tower,"Opponent swords",.075f,.23f,.14f,.54f);Area(tower,"Arena",.245f,.05f,.71f,.90f);
            var records=Button("records");Box(records,navigation,0,.288f,1,.144f,true);Area(records,"History icon",.075f,.23f,.14f,.54f);Area(records,"History",.245f,.05f,.71f,.90f);
            var selected=Role(navigation,"Selected mock battle");Box(selected,navigation,0,.144f,1,.144f,true);Area(selected,"Mock battle icon",.075f,.23f,.14f,.54f);Area(selected,"Mock battle tab",.245f,.05f,.71f,.90f);
            var body=Role(root,"Directory");Box(body,root,.203f,.096f,.597f,.89f,true,true);Area(body,"Mock battle title",0,.010f,.60f,.10f);Area(body,"Top rule",0,.098f,1,.012f,true);Area(body,"Toolbar rule",0,.181f,1,.012f,true);
            var filter=Button("filter");Box(filter,body,0,.116f,.235f,.061f);Area(filter,"Caption",.06f,.04f,.88f,.92f);Area(filter,"Icon",.05f,.17f,.16f,.66f);
            var search=Button("search");Box(search,body,.246f,.116f,.175f,.061f);Area(search,"Caption",.06f,.04f,.88f,.92f);Area(search,"Icon",.05f,.17f,.16f,.66f);
            var refresh=Button("refresh");Box(refresh,body,.818f,.116f,.175f,.061f);Area(refresh,"Caption",.23f,0,.756f,.85f);Area(refresh,"Icon",.048f,.11f,.245f,.66f);
            var list=bindings.Require<ScrollRect>("list");Box((RectTransform)list.transform,body,0,.210f,1,.775f,true);Box(bindings.Require<GameText>("status").rectTransform,body,.06f,.46f,.88f,.08f);
            var popup=(RectTransform)bindings.Require<GameObject>("searchPanel").transform;Box(popup,root,.203f,.280f,.34f,.16f);Area(popup,"Popup dark fill",.008f,.033f,.984f,.934f,true,true);
            var query=bindings.Require<TMP_InputField>("query");Box((RectTransform)query.transform,popup,.022f,.10f,.645f,.46f);Box(query.textViewport,(RectTransform)query.transform,.034f,.03f,.932f,.94f,true,true);Area(popup,"Search hint",.027f,.61f,.90f,.31f);
            var choice=bindings.Require<GameObject>("choice").GetComponent<BindingMap>().Require<RectTransform>("body");
            if(write)Place(choice,(RectTransform)choice.parent,.203f,1-.72099996f,.573f-.203f,.72099996f-.45099998f);
            var choices=choice.GetComponent<BindingMap>();Area(choice,"Popup dark fill",.007f,.025f,.986f,.95f,true,true);
            string[] visibility={"all","public","private"};for(int i=0;i<3;i++)
            {var row=(RectTransform)choices.Require<GameButton>(visibility[i]).transform;Box(row,choice,.045f,.09f+i*.277f,.32f,.229f);Area(row,"Caption",.26f,.04f,.68f,.92f);Area(row,"Box",.04f,.14f,.18f,.72f);Area(row,"Check",.04f,.14f,.18f,.72f);}
            Area(choice,"Visibility divider",.023f,.357f,.354f,.025f);var divider=Role(choice,"Column divider");Box(divider,choice,.38f,.07f,.027f,.85f);
            foreach(var pair in new[]{("players",.09f),("recent",.367f)}){var row=(RectTransform)choices.Require<GameButton>(pair.Item1).transform;Box(row,choice,.417f,pair.Item2,.535f,.229f);Area(row,"Caption",.07f,.04f,.72f,.92f);Area(row,"Ascending",.706f,-.08f,.285f,1.16f);Area(row,"Descending",.706f,-.08f,.285f,1.16f);}
            var line=Role(divider,"Decoration").GetComponent<DirectoryLineLayout>();Add(line.Line);if(write)line.SetLayoutHorizontal();
            var room=bindings.Require<GameObject>("row").GetComponent<DirectoryRowLayout>();foreach(var r in room.OwnedRects())Add(r);if(write)room.SetLayoutHorizontal();
            if(owned.Count!=88)throw new InvalidOperationException("Original directory88 role count changed: "+owned.Count);return owned.ToArray();
        }
        internal static RectTransform Role(Transform parent,string path){var r=parent.Find(NodeLabel.Path(path)) as RectTransform;if(!r)throw new InvalidOperationException("Missing original directory role: "+path);return r;}
        internal static bool CanWrite(Component owner)
        {
            if(!owner.gameObject.scene.IsValid())return false;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(owner))return false;
#endif
            return true;
        }
        internal static void Place(RectTransform r,RectTransform p,float x,float y,float w,float h,bool sx=false,bool sy=false,float ax=.5f,float ay=.5f)
        {
            // Zero height is an observed template state, never a reference height for the native row.
            var available=p.rect.size;if(available.x<0||available.y<0)return;var size=Vector2.Scale(available,new Vector2(w,h));var center=p.rect.min+Vector2.Scale(available,new Vector2(x+w*.5f,1-y-h*.5f));
            var min=new Vector2(sx?0:ax,sy?0:ay);var max=new Vector2(sx?1:ax,sy?1:ay);var reference=p.rect.min+Vector2.Scale(available,min+Vector2.Scale(max-min,r.pivot));r.anchorMin=min;r.anchorMax=max;r.sizeDelta=size-Vector2.Scale(available,max-min);r.anchoredPosition=center+Vector2.Scale(r.pivot-Vector2.one*.5f,size)-reference;
        }
    }
}
