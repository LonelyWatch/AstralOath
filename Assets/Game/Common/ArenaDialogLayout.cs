using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class ArenaDialogLayout:UIBehaviour,ILayoutController
    {
        public enum Section { CreateRoot,CreateFrame,PasswordRoot,PasswordCard,PasswordHint }
        [SerializeField] private BindingMap bindings;
        [SerializeField] private Section section;
        private bool applying;
        public Section Part=>section;
        public void Configure(BindingMap map,Section value)
        {
            if(!map)throw new InvalidOperationException("Dialog layout requires its saved root map.");var root=map.transform;Transform owner=value==Section.CreateRoot||value==Section.PasswordRoot?root:value==Section.CreateFrame?DirectoryLayout.Role(root,"Create dialog bounds/Create dialog frame"):value==Section.PasswordCard?DirectoryLayout.Role(root,"Password bounds/Password card"):DirectoryLayout.Role(root,"Dismiss hint/Centered hint");
            if(owner!=transform)throw new InvalidOperationException("Dialog section must own its original native surface.");bindings=map;section=value;OwnedRects();Apply();
        }
        public RectTransform[] OwnedRects()=>Layout(false);
        protected override void OnEnable(){base.OnEnable();Apply();if(bindings&&DirectoryLayout.CanWrite(this)&&IsActive())LayoutRebuilder.MarkLayoutForRebuild((RectTransform)transform);}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        public void SetLayoutHorizontal()=>Apply();public void SetLayoutVertical()=>Apply();
        private void Apply(){if(applying||!bindings||!DirectoryLayout.CanWrite(this))return;applying=true;try
            {
                Layout(true);
                if(section==Section.CreateFrame)
                {
                    var confirm=(RectTransform)bindings.Require<GameButton>("confirm").transform;
                    var cancel=(RectTransform)bindings.Require<GameButton>("cancel").transform;
                    DirectoryLayout.Place(confirm,(RectTransform)confirm.parent,.502f,.871f,.242f,.098f);
                    DirectoryLayout.Place(cancel,(RectTransform)cancel.parent,.246f,.871f,.242f,.098f);
                }
                if(section==Section.PasswordCard)
                {
                    var confirm=(RectTransform)bindings.Require<GameButton>("confirm").transform;
                    DirectoryLayout.Place(confirm,(RectTransform)confirm.parent,.646f,.407f,.305f,.282f);
                    confirm.GetComponent<ButtonDefaultLayout>()?.SetLayoutHorizontal();
                }
            }finally{applying=false;}}
        private RectTransform[] Layout(bool write)
        {
            var owned=new List<RectTransform>();void Box(RectTransform r,RectTransform p,float x,float y,float w,float h,bool sx=false,bool sy=false){if(!r||owned.Contains(r))throw new InvalidOperationException("Original dialog role is missing or duplicated.");owned.Add(r);if(write)DirectoryLayout.Place(r,p,x,y,w,h,sx,sy);}
            void Area(RectTransform p,string path,float x,float y,float w,float h,bool sx=false,bool sy=false)=>Box(DirectoryLayout.Role(p,path),p,x,y,w,h,sx,sy);
            var surface=(RectTransform)transform;
            if(section==Section.CreateRoot)Area(surface,"Create dialog bounds",.03f,.040f,.94f,.944f,true,true);
            else if(section==Section.PasswordRoot){Area(surface,"Password bounds",.03f,.332f,.94f,.292f,true);Area(surface,"Dismiss hint",.05f,.939f,.900f,.043f,true);}
            else if(section==Section.PasswordHint){Area(surface,"Close icon",.03f,.25f,.15f,.50f);Area(surface,"Close caption",.25f,0,.75f,1);}
            else if(section==Section.PasswordCard)
            {
                // The original keyboard component exclusively owns this focus's position.
                var focus=DirectoryLayout.Role(surface,"Password focus");Area(focus,"Title",.06f,.06f,.88f,.21f);Area(focus,"Divider left",.058f,.30f,.442f,.056f);Area(focus,"Divider right",.50f,.30f,.442f,.056f);
                var input=bindings.Require<TMP_InputField>("input");Box((RectTransform)input.transform,focus,.060f,.412f,.575f,.265f);Box(input.textViewport,(RectTransform)input.transform,.034f,.03f,.932f,.94f,true,true);Area(focus,"Hint",.06f,.735f,.88f,.18f);
            }
            else if(section==Section.CreateFrame)
            {
                var card=DirectoryLayout.Role(surface,"Create dialog");Box(card,surface,0,0,1,.942f,true);Area(card,"Create title",.057f,.022f,.88f,.07f);Area(card,"Header divider",.046f,.096f,.908f,.023f);Area(card,"Name label",.05f,.143f,.19f,.079f);
                var name=bindings.Require<TMP_InputField>("name");Box((RectTransform)name.transform,card,.262f,.132f,.685f,.084f);Box(name.textViewport,(RectTransform)name.transform,.034f,.03f,.932f,.94f,true,true);Area(card,"Room name hint",.262f,.221f,.68f,.054f);Area(card,"Public label",.05f,.298f,.19f,.079f);
                var locked=(RectTransform)bindings.Require<Toggle>("locked").transform;Box(locked,card,.260f,.301f,.246f,.072f);Area(locked,"Box",.008f,.16f,.174f,.68f);Area(locked,"Check",.008f,.16f,.174f,.68f);Area(locked,"Set password",.216f,.01f,.78f,.98f);
                var options=(RectTransform)bindings.Require<CanvasGroup>("passwordState").transform;Box(options,card,.517f,.287f,.43f,.101f);Area(options,"Privacy separator",0,.020f,.042f,.980f);Area(options,"Password hint",.077f,0,.395f,.861f);
                var input=bindings.Require<TMP_InputField>("password");Box((RectTransform)input.transform,options,.507f,.040f,.493f,.772f);Box(input.textViewport,(RectTransform)input.transform,.034f,.03f,.932f,.94f,true,true);
                Area(card,"Chat permission",.05f,.410f,.19f,.095f);var allow=(RectTransform)bindings.Require<GameButton>("allow").transform;var deny=(RectTransform)bindings.Require<GameButton>("deny").transform;Box(allow,card,.261f,.418f,.147f,.069f);Box(deny,card,.418f,.418f,.147f,.069f);Area(allow,"Caption",.03f,.04f,.94f,.92f);Area(deny,"Caption",.03f,.04f,.94f,.92f);Area(card,"Rules label",.05f,.638f,.19f,.070f);
                var rules=bindings.Require<ScrollRect>("rules");Box((RectTransform)rules.transform,card,.256f,.510f,.719f,.345f);
                // Finish the original HLG/fitter before reading each actual aspect-fitted tile.
                if(write&&rules.gameObject.activeInHierarchy)LayoutRebuilder.ForceRebuildLayoutImmediate(rules.content);
                foreach(string key in new[]{"wild","draft","round","no_duplicate_class","basic"}){var tile=(RectTransform)bindings.Require<GameButton>("rule_"+key).transform;Area(tile,"Selection",-.018f,-.018f,1.036f,1.036f);Area(tile,"Rule label",.073f,.053f,.81f,.28f);}
                Area(card,"Footer separator",.020f,.859f,.960f,.00125f);Box(bindings.Require<GameText>("status").rectTransform,card,.031f,.956f,.938f,.035f);
                var hint=DirectoryLayout.Role(surface,"Dismiss hint");Box(hint,surface,.432f,.950f,.136f,.048f);Area(hint,"Dismiss icon",0,.27f,.17f,.49f);Area(hint,"Dismiss caption",.225f,0,.775f,1);
                if(write)DirectoryLayout.Role(options,"Privacy separator/Decoration").GetComponent<DirectoryLineLayout>()?.SetLayoutHorizontal();
            }
            else throw new InvalidOperationException("Unknown dialog section.");
            int expected=section==Section.CreateRoot?1:section==Section.CreateFrame?39:section==Section.PasswordCard?6:2;if(owned.Count!=expected)throw new InvalidOperationException("Original dialog section role count changed.");return owned.ToArray();
        }
    }
}
