using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class DirectoryRowLayout:UIBehaviour,ILayoutController
    {
        [SerializeField] private BindingMap bindings;
        private bool applying;
        public void Configure(BindingMap map){if(!map||map.transform!=transform)throw new InvalidOperationException("Directory row requires its own actual map.");bindings=map;OwnedRects();Apply();}
        public RectTransform[] OwnedRects()=>Layout(false);
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();public void SetLayoutVertical()=>Apply();
        private void Apply(){if(applying||!bindings||!DirectoryLayout.CanWrite(this))return;applying=true;try
            {
                Layout(true);AvatarFrames.Directory((RectTransform)bindings.Require<BindingMap>("avatar").transform);
                var join=(RectTransform)bindings.Require<GameButton>("join").transform;
                // The original source row remains H0; native VLG supplies181 to its live clones.
                DirectoryLayout.Place(join,(RectTransform)transform,.801f,.29f,.188f,.56f);
                join.GetComponent<ButtonDefaultLayout>()?.SetLayoutHorizontal();
                var label=join.GetComponent<BindingMap>().Require<GameText>("label").rectTransform;
                DirectoryLayout.Place(label,(RectTransform)label.parent,.06f,.46f,.88f,.47f);
            }finally{applying=false;}}
        private RectTransform[] Layout(bool write)
        {
            var root=(RectTransform)transform;var owned=new List<RectTransform>();void Box(RectTransform r,float x,float y,float w,float h){if(!r||owned.Contains(r))throw new InvalidOperationException("Directory row role missing or duplicated.");owned.Add(r);if(write)DirectoryLayout.Place(r,root,x,y,w,h);}
            void Area(string name,float x,float y,float w,float h)=>Box(DirectoryLayout.Role(root,name),x,y,w,h);
            Box(bindings.Require<GameText>("name").rectTransform,0,.02f,.53f,.30f);Box(bindings.Require<Image>("lock").rectTransform,.50f,.045f,.032f,.20f);Area("Owner rank",.088f,.42f,.05f,.38f);Box(bindings.Require<GameText>("hostName").rectTransform,.163f,.32f,.29f,.43f);
            Area("Rule separator",.450f,.32f,.018f,.49f);Area("Rule caption",.47f,.34f,.24f,.21f);Box(bindings.Require<GameText>("rule").rectTransform,.47f,.55f,.28f,.29f);Area("Room state",.80f,.05f,.19f,.22f);Area("Player count icon",.842f,.353f,.035f,.21f);Box(bindings.Require<GameText>("count").rectTransform,.883f,.352f,.084f,.24f);
            var line=DirectoryLayout.Role(root,"Rule separator/Decoration").GetComponent<DirectoryLineLayout>();owned.Add(line.Line);if(write)line.SetLayoutHorizontal();if(owned.Count!=11)throw new InvalidOperationException("Original directory row11 role count changed.");return owned.ToArray();
        }
    }
}
