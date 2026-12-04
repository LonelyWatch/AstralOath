using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class ReplayControlsLayout:UIBehaviour,ILayoutController
    {
        [SerializeField] private BindingMap bindings;
        private bool applying;
        public void Configure(BindingMap map){if(!map||map.transform!=transform)throw new InvalidOperationException("Replay controls require their original root binding map.");bindings=map;Apply();}
        public RectTransform[] OwnedRects()=>Layout(false);
        protected override void OnEnable(){base.OnEnable();Apply();if(bindings&&DirectoryLayout.CanWrite(this)&&IsActive())LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();
        public void SetLayoutVertical()=>Apply();
        private void Apply(){if(applying||!bindings||!DirectoryLayout.CanWrite(this))return;var size=((RectTransform)transform).rect.size;if(size.x<=0||size.y<=0)return;applying=true;try{Layout(true);}finally{applying=false;}}
        private RectTransform[] Layout(bool write)
        {
            var list=new List<RectTransform>();
            void Box(RectTransform r,RectTransform parent,float x,float y,float w,float h,bool fillX=false,float ay=.5f){if(!r||r.parent!=parent||list.Contains(r))throw new InvalidOperationException("Replay control ownership changed.");list.Add(r);if(write)DirectoryLayout.Place(r,parent,x,y,w,h,fillX,false,.5f,ay);}
            var root=(RectTransform)transform;var bar=(RectTransform)bindings.Require<GameText>("progress").transform.parent;
            Box(bar,root,0,1-120f/720f,1,120f/720f,true,0);
            Box(DirectoryLayout.Role(bar,"TurnFrame"),bar,0,-1f/120f,1,53f/120f,true,1);
            Box(DirectoryLayout.Role(bar,"TurnBar"),bar,0,0,1,51f/120f,true,1);
            Box(bindings.Require<GameText>("progress").rectTransform,bar,.20f,-10f/120f,.60f,32f/120f);
            Box(DirectoryLayout.Role(bar,"ReplayIcon"),bar,.17f,-6f/120f,.025f,26f/120f);
            var pause=(RectTransform)bindings.Require<GameButton>("pause").transform;var speed=(RectTransform)bindings.Require<GameButton>("speed").transform;var exit=(RectTransform)bindings.Require<GameButton>("exit").transform;
            Box(pause,bar,.46f,42f/120f,.08f,76f/120f);Box(speed,bar,.56f,42f/120f,.16f,76f/120f);Box(exit,bar,.82f,42f/120f,.15f,76f/120f);
            Box((RectTransform)bindings.Require<GameObject>("pauseIcon").transform,pause,.28f,.05f,.44f,.59f);
            Box((RectTransform)bindings.Require<GameObject>("playIcon").transform,pause,.28f,.05f,.44f,.59f);
            Box(DirectoryLayout.Role(speed,"WaitArrow"),speed,.02f,.20f,.14f,.52f);
            Box(bindings.Require<GameText>("pauseLabel").rectTransform,pause,0,.70f,1,.28f,true);
            Box(bindings.Require<GameText>("speedLabel").rectTransform,speed,.19f,.02f,.79f,.96f,true);
            Box(bindings.Require<GameText>("exitLabel").rectTransform,exit,.04f,.10f,.92f,.80f,true);
            return list.ToArray();
        }
    }
}
