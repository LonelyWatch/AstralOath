using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class ShopLayout:UIBehaviour,ILayoutController
    {
        [SerializeField] private BindingMap bindings;
        private bool applying;
        public void Configure(BindingMap map){if(!map||map.transform!=transform)throw new InvalidOperationException("Shop layout requires its actual window map.");bindings=map;OwnedRects();Apply();}
        public RectTransform[] OwnedRects()=>Layout(false);
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();public void SetLayoutVertical()=>Apply();
        private void Apply()
        {
            if(applying||!bindings||!DirectoryLayout.CanWrite(this)||((RectTransform)transform).rect.width<=0||((RectTransform)transform).rect.height<=0)return;
            applying=true;try{Layout(true);}finally{applying=false;}
        }
        private RectTransform[] Layout(bool write)
        {
            if(write)
            {
                var confirmation=(RectTransform)bindings.Require<BindingMap>("confirmation").transform;
                DirectoryLayout.Place(confirmation,(RectTransform)confirmation.parent,0,.24f,1,.52f,true);
            }
            var owned=new List<RectTransform>();void Box(RectTransform r,RectTransform p,float x,float y,float w,float h,bool sx=false,float ay=.5f){if(!r||owned.Contains(r))throw new InvalidOperationException("Original Shop role is missing or duplicated.");owned.Add(r);if(write)DirectoryLayout.Place(r,p,x,y,w,h,sx,false,.5f,ay);}
            var root=(RectTransform)transform;var header=DirectoryLayout.Role(root,"Header");Box(header,root,0,0,1,55f/600,true,1);Box(DirectoryLayout.Role(header,"Bottom rule"),header,0,.984f,1,.016f,true);
            // ExchangeContent keeps its existing457.2 left inset; native2-row Grid owns cell sizes,
            // content extent and item positions. Only its responsive viewport and rules are ours.
            var content=DirectoryLayout.Role(root,"Exchange content");Box(DirectoryLayout.Role(content,"Tab divider"),content,0,115f/600,1,1f/600,true);
            Box((RectTransform)bindings.Require<ScrollRect>("list").transform,content,0,128f/600,1,399f/600,true);Box(DirectoryLayout.Role(content,"Footer rule"),content,0,538f/600,1,1f/600,true);
            Box(bindings.Require<GameText>("status").rectTransform,content,.29f,.912f,.40f,.068f);
            if(owned.Count!=6)throw new InvalidOperationException("Original Shop responsive6 role count changed.");return owned.ToArray();
        }
    }
}
