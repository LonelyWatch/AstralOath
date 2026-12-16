using System;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    // The same authored preparation layout owns both PvP and PvE slots and roster regions.
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class FormationLayout:UIBehaviour,ILayoutController
    {
        [SerializeField] BindingMap bindings;
        [SerializeField] bool pve;
        bool applying,bound,headsPlaced;
        public void ConfigurePve(){pve=true;Arrange();}
        public void Configure(BindingMap map){bindings=map;Arrange();}
        public void BeginFormation(){bound=true;}
        public void SetLayoutHorizontal()=>Arrange();
        public void SetLayoutVertical()=>Arrange();
        protected override void OnEnable(){base.OnEnable();Arrange();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Arrange();}
        // The ready page scales its 1920 x 1080 design area as a unit. Position the
        // tools and their contents in one pass so the PvP layout cannot resize a child
        // after its parent has been calibrated by the PvE page.
        void ArrangeReadyTools(RectTransform sort, RectTransform search)
        {
            static void Place(RectTransform rect, Vector2 anchor, float x, float y, float width, float height)
            {
                rect.anchorMin = rect.anchorMax = anchor;
                rect.sizeDelta = new Vector2(width, height);
                rect.anchoredPosition = new Vector2(x, y) + Vector2.Scale(rect.pivot - Vector2.one * .5f, rect.sizeDelta);
            }
            var left = new Vector2(0, .5f);
            Place(sort, Vector2.up, 238, -36, 220, 60);
            Place(DirectoryLayout.Role(sort, "Filter icon"), left, 22, 0, 36, 36);
            Place(bindings.Require<GameText>("order").rectTransform, left, 109, 0, 126, 54);
            if (!bound) Place(bindings.Require<Image>("orderPowerIcon").rectTransform, left, 191, 0, 39, 39);
            Place(search, Vector2.one, -108, -36, 184, 60);
            Place(DirectoryLayout.Role(search, "Magnifier"), left, 30, 0, 36, 36);
            Place(bindings.Require<GameText>("searchCaption").rectTransform, left, 108, 0, 116, 54);
        }

        // formation.csb has four independent n_hp_info origins. Offsets are local to
        // the moving seat, in the same server order as the pads (right, bottom, top, left).
        // Calibrated against the 2348 x 1320 ready page, not the arena's nameplates.
        static readonly Vector2[] ReadyTags =
        {
            new Vector2(-53.16f,365), new Vector2(-33.9f,345.75f),
            new Vector2(-47.5f,321.7f), new Vector2(-53.35f,335.5f)
        };

        void ArrangeReadyHead(int slot)
        {
            var tag=(RectTransform)bindings.Require<GameObject>("allyTag"+slot).transform;
            tag.anchoredPosition=ReadyTags[slot];
            var role=bindings.Require<Image>("allyClass"+slot).rectTransform;
            var level=(RectTransform)bindings.Require<BindingMap>("allyLevel"+slot).transform;
            var bar=(RectTransform)bindings.Require<GameObject>("health"+slot).transform;
            // hp_bar.csb uses the 62x16 single rim with a 56x6 fill inset three
            // pixels on both axes. The reusable 30x27 badge covers its left seam.
            const float unit=1.5f;
            level.sizeDelta=new Vector2(30,27)*1.44f;
            level.anchoredPosition=role.anchoredPosition+new Vector2(39.1f,-1)*unit;
            bar.sizeDelta=new Vector2(62,16)*unit;
            bar.anchoredPosition=new Vector2(tag.rect.width*.5f+level.anchoredPosition.x+13.65f,
                level.anchoredPosition.y-tag.rect.height*.5f+4.5f*unit);
            var fill=DirectoryLayout.Role(bar,"FullHealth");
            fill.sizeDelta=new Vector2(56,6)*unit;
            fill.anchoredPosition=new Vector2(3,2)*unit;
            for(int n=1;n<10;n++)
            {
                var split=DirectoryLayout.Role(bar,"HealthSplit"+n);
                float height=n==5?6:4;
                split.sizeDelta=new Vector2(2,height)*unit;
                split.anchoredPosition=new Vector2(3+56*n*.1f,height*.5f-1)*unit;
            }
#if UNITY_EDITOR
            // A nested asset instance cannot be reordered while authoring the page.
            if (!Application.isPlaying && UnityEditor.PrefabUtility.IsPartOfPrefabInstance(bar)) return;
#endif
            if (bar.GetSiblingIndex()>level.GetSiblingIndex()) bar.SetSiblingIndex(level.GetSiblingIndex());
        }

        public void Arrange()
        {
            if(applying||!bindings||!DirectoryLayout.CanWrite(this))return;
            var root=(RectTransform)transform;if(root.rect.width<=0||root.rect.height<=0)return;
            applying=true;
            try
            {
                RectTransform Button(string key)=>(RectTransform)bindings.Require<GameButton>(key).transform;
                RectTransform Find(Transform parent,string name)=>DirectoryLayout.Role(parent,name);
                void Box(RectTransform rect,float x,float y,float w,float h,bool sx=false,bool sy=false,float ax=.5f,float ay=.5f)=>DirectoryLayout.Place(rect,(RectTransform)rect.parent,x,y,w,h,sx,sy,ax,ay);
                void Point(RectTransform rect,float x,float y,float w,float h)
                {var size=((RectTransform)rect.parent).rect.size;rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=new Vector2(w,h);rect.anchoredPosition=new Vector2(size.x*(x-.5f),size.y*(.5f-y));}
                var squads=bindings.Require<ScrollRect>("squads");var navigation=(RectTransform)squads.transform.parent;
                Box(navigation,0,.092f,pve?.121f:.096f,.908f,false,true,0);Box((RectTransform)squads.transform,0,0,1,.827f);
                Box((RectTransform)bindings.Require<GameObject>("squadRow").transform,0,0,1,.092f);
                Box(Find(navigation,"List end"),0,.834f,1,.012f,true);var add=Button("addSquad");Box(add,0,.838f,1,.159f,true);
                Box(Find(add,"Add"),.35f,.11f,.30f,.38f);Box(Find(add,"Add squad"),.02f,.53f,.96f,.35f);
                var list=bindings.Require<ScrollRect>("list");var roster=(RectTransform)list.transform.parent;
                Box(roster,pve?.706f:.817f,.092f,pve?.294f:.183f,.908f,false,true,1);Box((RectTransform)list.transform,0,.074f,1,.926f);
                if (pve) ArrangeReadyTools(Button("sort"), Button("search"));
                else
                {
                    var sort=Button("sort");Box(sort,.030f,.012f,.473f,.061f);Box(Find(sort,"Filter icon"),.01f,.16f,.17f,.68f);
                    Box(bindings.Require<GameText>("order").rectTransform,.20f,0,.61f,1);
                    if(!bound)Box(bindings.Require<Image>("orderPowerIcon").rectTransform,.78f,.18f,.18f,.64f);
                    var search=Button("search");Box(search,.52f,.01f,.46f,.072f);Box(Find(search,"Magnifier"),.037f,.13f,.21f,.74f);Box(bindings.Require<GameText>("searchCaption").rectTransform,.27f,0,.67f,1);
                }
                var power=bindings.Require<GameText>("teamSize").rectTransform;var footer=(RectTransform)power.parent;
                Box(footer,.109f,.693f,.701f,.297f,false,false,.5f,0);
                var symbol=Find(footer,"Formation symbol");Box(symbol,.239f,.125f,.072f,.316f);Box(Find(symbol,"Formation"),.13f,.13f,.74f,.74f);
                Box(Find(footer,"Combat power"),.35f,.10f,.31f,.16f);Box(Find(footer,"Team symbol"),.326f,.098f,.025f,.13f);Box(power,.326f,.218f,.40f,.26f);Box(bindings.Require<GameText>("feedback").rectTransform,.335f,.565f,.34f,.27f);
                // PvE uses the source formation.csb floor dimensions (.9*.98 scale), not a
                // scaled TeamFormation root. Fixed actor surfaces retain the Arena renderer.
                float[] x=pve?new[]{.454f,.352f,.345f,.232f}:new[]{.329f,.253f,.244f,.174f};
                float[] foot=pve?new[]{.608f,.720f,.507f,.624f}:new[]{.528f,.618f,.442f,.534f};
                for(int i=0;i<4;i++)
                {
                    Point((RectTransform)Button("position"+i).parent,x[i],foot[i],pve?341.334f:268,pve?161.406f:110);
                    Point((RectTransform)bindings.Require<GameObject>("commands"+i).transform,x[i],foot[i],268,110);
                    if(pve&&!headsPlaced)ArrangeReadyHead(i);
                }
                if(pve)
                {
                    headsPlaced=true;
                    Box(footer,.128f,.848f,.55f,.145f,false,false,.5f,0);
                    Box(symbol,0,.14f,.105f,.73f);Box(Find(footer,"Combat power"),.13f,.08f,.43f,.25f);Box(Find(footer,"Team symbol"),.105f,.10f,.035f,.19f);Box(power,.13f,.32f,.55f,.55f);Box(bindings.Require<GameText>("feedback").rectTransform,.69f,.1f,.28f,.8f);
                    for(int i=0;i<4;i++)bindings.Require<RawImage>("allyModel"+i).rectTransform.localScale=Vector3.one*1.20f;
                }
                var pen=Button("rename");Box(Find(pen,"Quill"),.10f,.10f,.80f,.80f);
                if(!bound){Point(pen,pve?.151f:.118f,.157f,68,68);Point(Button("rosterAction"),.772f,.387f,115,106);}
                var rename=bindings.Require<TMPro.TMP_InputField>("renameInput");Box((RectTransform)rename.transform,.124f,.25f,.75f,.143f);Box(rename.textViewport,.034f,.03f,.932f,.94f);
                var confirm=Button("confirm");Point((RectTransform)confirm.parent,pve?.831f:.677f,.92f,pve?405:378,pve?96:108);
                var local=confirm.GetComponent<BindingMap>();Box(local.Require<Image>("costIcon").rectTransform,.015f,.11f,.206f,.747f);Box(local.Require<GameText>("cost").rectTransform,.185f,.155f,.245f,.70f);Box(local.Require<Image>("costPlate").rectTransform,.119f,.21f,.338f,.605f);Box(local.Require<GameText>("label").rectTransform,.455f,0,.516f,1);
            }
            finally{applying=false;}
        }
    }
}
