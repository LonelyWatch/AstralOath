using System;
using System.Collections.Generic;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class RosterPageLayout:LayoutGroup
    {
        public enum Section { Composition,Detail,Header }
        [SerializeField] private BindingMap bindings;
        [SerializeField] private Section section;
        private bool applying,expanded,powerUsed,transferMode;
        private float rosterSortSize,rosterSearchSize;
        private static readonly string[] Stats={"attack","defense","health","speed","critChance","critDamage","effectiveness","resistance"};

        public void Configure(BindingMap value,Section mode)
        {
            string key=mode==Section.Composition?"rosterComposition":mode==Section.Detail?"rosterDetail":"rosterHeaderComposition";
            if(!value||value.Require<RectTransform>(key)!=GetComponent<RectTransform>())throw new InvalidOperationException("Roster layout must own its original stage.");
            bindings=value;section=mode;OwnedRects();Apply();SetDirty();
        }
        public void SetExpanded(bool value){if(section!=Section.Composition)throw new InvalidOperationException("Only composition owns sidebar state.");expanded=value;Apply();SetDirty();}
        public void SetTransferHeader(bool active)
        {
            if(section!=Section.Header)throw new InvalidOperationException("Only the header owns roster controls.");
            if(transferMode==active)return;
            transferMode=active;
            // Transfer hides the normal footer. Give that space back to the viewport,
            // keeping the same upper edge so the focused card stays anchored.
            var composition=bindings.Require<RectTransform>("rosterComposition").GetComponent<RosterPageLayout>();
            composition.transferMode=active;
            composition.Apply();
            composition.SetDirty();
            var controls=(RectTransform)bindings.Require<GameButton>("expand").transform.parent;
            Role(controls,"Capacity plus").gameObject.SetActive(!active);
            var filter=bindings.Require<GameButton>("rosterFilterButton");
            var search=bindings.Require<GameButton>("rosterSearchButton");
            // 01:41 keeps both hit areas live, with subdued ink and a border only on search.
            filter.image.color=active?Color.clear:Color.white;
            search.image.color=active?new Color32(104,104,104,255):Color.white;
            var sortLabel=bindings.Require<GameText>("rosterSortCaption");
            var searchLabel=bindings.Require<GameText>("rosterSearchCaption");
            if(active)
            {
                rosterSortSize=sortLabel.fontSize;
                rosterSearchSize=searchLabel.fontSize;
            }
            sortLabel.fontSize=active?26f:rosterSortSize;
            searchLabel.fontSize=active?27f:rosterSearchSize;
            float ink=active ? .52f : 1f;
            if(QualitySettings.activeColorSpace==ColorSpace.Linear)ink=Mathf.GammaToLinearSpace(ink);
            Role(filter.transform,"Filter icon").GetComponent<Graphic>().canvasRenderer.SetAlpha(ink);
            Role(search.transform,"Search icon").GetComponent<Graphic>().canvasRenderer.SetAlpha(ink);
            bindings.Require<Image>("rosterPowerIcon").canvasRenderer.SetAlpha(ink);
            sortLabel.canvasRenderer.SetAlpha(ink);
            searchLabel.canvasRenderer.SetAlpha(ink);
            Apply();
            SetDirty();
        }
        public void NotePowerLayout(bool value){if(section!=Section.Header)throw new InvalidOperationException("Only header owns its caption row.");powerUsed|=value;Apply();SetDirty();}
        public RectTransform[] OwnedRects()=>Layout(false);
        public RectTransform[] FixedRects()
        {
            if(section!=Section.Detail)throw new InvalidOperationException("Fixed markers belong to detail.");
            var result=new List<RectTransform>();for(int i=0;i<5;i++)result.Add(bindings.Require<Image>("artifactSlotStar"+i).rectTransform);
            result.Add(bindings.Require<Image>("artifactSlotLock").rectTransform);
            result.Add(Role(bindings.Require<Image>("detailIllustration").transform.parent,"Inspect equipment/Inspect icon"));
            return result.ToArray();
        }
        public override void CalculateLayoutInputHorizontal(){base.CalculateLayoutInputHorizontal();SetLayoutInputForAxis(0,0,0,0);}
        public override void CalculateLayoutInputVertical()=>SetLayoutInputForAxis(0,0,0,1);
        public override void SetLayoutHorizontal()=>Apply();
        public override void SetLayoutVertical()=>Apply();
        protected override void OnEnable(){base.OnEnable();Apply();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Apply();}
        private void Apply()
        {
            if(applying||!bindings||!gameObject.scene.IsValid())return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this)||UnityEditor.EditorUtility.IsPersistent(bindings))return;
#endif
            var stage=GetComponent<RectTransform>();if(stage.rect.width<=0||stage.rect.height<=0)return;applying=true;
            try
            {
                m_Tracker.Clear();Layout(true);
                if(section==Section.Composition)bindings.Require<RectTransform>("rosterDetail").GetComponent<RosterPageLayout>()?.Apply();
            }
            finally{applying=false;}
        }
        // 计算英雄页各分区占用的控件。write（bool）为真时写入布局，返回 RectTransform[] 供布局所有权校验。
        private RectTransform[] Layout(bool write)
        {
            if(!bindings)throw new InvalidOperationException("Roster layout bindings are missing.");
            var owned=new List<RectTransform>();var root=GetComponent<RectTransform>();
            void Add(RectTransform target){if(!target||owned.Contains(target))throw new InvalidOperationException("Roster role identity changed.");owned.Add(target);}
            void Rect(RectTransform target,RectTransform parent,float left,float top,float width,float height,Vector2? minimum=null,Vector2? maximum=null)
            {
                Add(target);if(!write)return;
                Vector2 available=parent.rect.size;if(available.x<=0||available.y<=0)return;
                Vector2 size=new Vector2(available.x*width,available.y*height);
                Vector2 center=parent.rect.min+new Vector2(available.x*(left+width*.5f),available.y*(1f-top-height*.5f));
                Place(target,parent,size,center,minimum??Vector2.one*.5f,maximum??minimum??Vector2.one*.5f);
            }
            void Area(RectTransform parent,string name,float left,float top,float width,float height,Vector2? min=null,Vector2? max=null)=>Rect(Role(parent,name),parent,left,top,width,height,min,max);
            RectTransform R(string key)=>bindings.Require<RectTransform>(key);
            RectTransform Image(string key)=>bindings.Require<UnityEngine.UI.Image>(key).rectTransform;
            RectTransform Text(string key)=>bindings.Require<GameText>(key).rectTransform;
            RectTransform Button(string key)=>(RectTransform)bindings.Require<GameButton>(key).transform;
            if(section==Section.Composition)
            {
                if(expanded)Rect(R("rosterSidebar"),root,.012f,.19f,.808f,.81f,Vector2.zero,Vector2.one);
                else Rect(R("rosterSidebar"),root,.780f,.16f,.22f,transferMode ? .84f : .711f,Vector2.zero,Vector2.one);
                // unit_detail.csb 的 RIGHT 组以 1280×720 右下角为基准，页脚随卡片等比缩放，宽屏不拉长按钮。
                float scale=Mathf.Min(root.rect.height/720f,root.rect.width/1152f);
                var footer=R("rosterCollapsedFooter");
                Add(footer);
                if(write)
                {
                    var anchor=new Vector2(1f,0f);
                    var size=new Vector2(287f,99f)*scale;
                    Place(footer,root,size,new Vector2(root.rect.xMax-size.x*.5f,root.rect.yMin+size.y*.5f),anchor,anchor);
                }
                // parent（RectTransform）为父节点，name（string）为子节点名，x、y（float）为距父节点左下角的中心坐标，
                // width、height（float）为含透明边的源图尺寸。返回 RectTransform，供子节点定位和调整显示。
                RectTransform FooterPart(RectTransform parent,string name,float x,float y,float width,float height)
                {
                    var part=Role(parent,name);
                    Add(part);
                    if(write)Place(part,parent,new Vector2(width,height)*scale,parent.rect.min+new Vector2(x,y)*scale,
                        Vector2.one*.5f,Vector2.one*.5f);
                    return part;
                }
                var divider=FooterPart(footer,"Footer divider",163.5f,93f,325f,12f);
                var reset=FooterPart(footer,"Reset equipment",31.5f,49.5f,63f,59f);
                var undoIcon=FooterPart(reset,"Reset icon",32f,31f,50f,50f);
                var transfer=FooterPart(footer,"Transfer hero",168.5f,49.5f,205f,59f);
                var arrows=FooterPart(transfer,"Transfer icon",28f,23f,60f,57f);
                var caption=FooterPart(transfer,"Transfer caption",122f,32f,145f,32f);
                if(write)
                {
                    // 原图九宫格包括透明边。按 01:33 的可见亮度保留未启用的装备回退和传送入口的层级差。
                    var undoPlate=reset.GetComponent<UnityEngine.UI.Image>();
                    var sendPlate=transfer.GetComponent<UnityEngine.UI.Image>();
                    undoPlate.pixelsPerUnitMultiplier=sendPlate.pixelsPerUnitMultiplier=1f/scale;
                    undoPlate.color=new Color32(60,60,60,255);
                    sendPlate.color=new Color32(98,98,98,255);
                    undoIcon.GetComponent<UnityEngine.UI.Image>().color=new Color32(82,82,82,255);
                    arrows.GetComponent<UnityEngine.UI.Image>().color=new Color32(128,128,128,255);
                    divider.GetComponent<UnityEngine.UI.Image>().color=new Color32(100,100,100,76);
                    var label=caption.GetComponent<GameText>();
                    label.fontSize=24f*.72f*scale;
                    label.color=new Color32(128,128,128,255);
                }
            }
            else if(section==Section.Header)
            {
                Area(root,"Hero header shade",0,0,1,.092f,new Vector2(0,1),Vector2.one);
                var expand=Button("expand");var controls=(RectTransform)expand.parent;Rect(controls,root,0,.093f,1,.071f,new Vector2(0,1),Vector2.one);
                Rect(expand,controls,.706f,.102f,.029f,.76f);
                Area(bindings.Require<GameObject>("rosterExpandIcon").transform as RectTransform,"Folded arrow",.15f,.14f,.70f,.72f);
                Area(bindings.Require<GameObject>("rosterCollapseIcon").transform as RectTransform,"Unfolded arrow",.15f,.14f,.70f,.72f);
                var hint=bindings.Require<GameObject>("rosterExpandedHint").GetComponent<RectTransform>();Rect(hint,controls,.035f,.21f,.46f,.82f);Area(hint,"Info",0,.16f,.035f,.55f);Area(hint,"Expanded roster caption",.053f,.03f,.90f,.77f);
                Rect(Text("rosterCapacity"),controls,.935f,.09f,.061f,.78f);Area(controls,"Capacity plus",.919f,.19f,.017f,.58f);
                var search=Button("rosterSearchButton");
                var filter=Button("rosterFilterButton");
                if(transferMode)
                {
                    Rect(search,controls,.896f,.076f,.098f,.88f);
                    Area(search,"Search icon",.05f,.205f,.23f,.59f);
                    Rect(filter,controls,.791f,.102f,.098f,.76f);
                    Area(filter,"Filter icon",.05f,.215f,.19f,.57f);
                    // Keep short sort names by the funnel while allowing space for long stat names.
                    var sort=bindings.Require<GameText>("rosterSortCaption");
                    float width=write&&filter.rect.width>0?Mathf.Clamp((sort.preferredWidth+4f)/filter.rect.width,.30f,.72f):.72f;
                    Rect(sort.rectTransform,filter,.25f,.06f,width,.94f);
                }
                else
                {
                    Rect(search,controls,.738f,.102f,.084f,.76f);
                    Area(search,"Search icon",.065f,.18f,.23f,.64f);
                    Rect(filter,controls,.826f,.102f,.088f,.76f);
                    Area(filter,"Filter icon",.06f,.18f,.22f,.64f);
                    Rect(Text("rosterSortCaption"),filter,.29f,.03f,.66f,.94f);
                }
                Rect(Text("rosterSearchCaption"),search,.29f,.03f,.65f,.94f);
                var power=Image("rosterPowerIcon");
                if(!powerUsed)Rect(power,filter,.78f,.15f,.18f,.70f);
                else
                {
                    Add(power);
                    if(write&&power.GetComponent<UnityEngine.UI.Image>().enabled)
                    {
                        var caption=bindings.Require<GameText>("rosterSortCaption");float width=caption.GetPreferredValues(caption.text,float.PositiveInfinity,float.PositiveInfinity).x;
                        var end=filter.InverseTransformPoint(caption.transform.TransformPoint(new Vector3(caption.rectTransform.rect.xMin+caption.margin.x+width,caption.rectTransform.rect.center.y,0)));
                        Place(power,filter,new Vector2(39,39),new Vector2(end.x+25.5f,end.y),Vector2.one*.5f,Vector2.one*.5f);
                    }
                }
            }
            else
            {
                for(int i=0;i<Stats.Length;i++)
                {
                    string key=Stats[i];float top=.568f+i*.0315f;
                    Rect(Text("detailStatLabel_"+key),root,.072f,top,.10f,.036f);Rect(Text("detailStat_"+key),root,.170f,top,.047f,.036f);Rect(Text("detailBonus_"+key),root,.231f,top,.072f,.036f);
                    var arrow=Image("detailBonusArrow_"+key);Add(arrow);
                    if(write)Place(arrow,root,new Vector2(13.65f,9.45f),root.rect.min+new Vector2(root.rect.width*.224f,root.rect.height*(1-top-.018f)),Vector2.one*.5f,Vector2.one*.5f);
                }
                var sets=Role(root,"Active equipment sets");Rect(sets,root,.072f,.855f,.215f,.113f);
                // 三行共用同一比例，已激活与空槽居中对齐，徽章高度占行距的 93%。
                for(int i=0;i<3;i++)
                {
                    Rect(Image("heroSetIcon"+i),sets,0,(i+.035f)/3f,.098f,.31f);
                    Rect(Text("heroSetLabel"+i),sets,.118f,i/3f,.877f,.32f);
                }
                var name=(RectTransform)Text("detailName").parent;Rect(name,root,.072f,.155f,.338f,.062f);for(int i=0;i<6;i++)Add(Image("detailStar"+i));
                var level=bindings.Require<BindingMap>("overviewLevel");var levelRoot=(RectTransform)level.transform;Rect(levelRoot,root,.072f,.259f,.109f,.055f);Area(levelRoot,"Level prefix",0,0,.278f,1);Rect(level.Require<GameText>("value").rectTransform,levelRoot,.263f,0,.9f,1);
                var traits=(RectTransform)Image("detailElement").parent;Rect(traits,root,.0705f,.110f,.33f,.054f);
                Rect(Text("detailLevel"),root,.073f,.261f,.18f,.056f);Rect(Text("heroGrowthXp"),root,.07f,.307f,.171f,.048f);Area(root,"XP rail",.071f,.323f,.17f,.014f);Area(root,"Name divider",.068f,.231f,.180f,.013f);
                Area(root,"Hero detail sections",0,.092f,.058f,.908f,new Vector2(0,0),new Vector2(0,1));
                Area(root,"Equipment tab highlight",0,.197f,.078f,.087f);
                string[] icons={"icon_menu_hero","icon_menu_equip","icon_menu_profile","icon_menu_story"};for(int i=0;i<icons.Length;i++)Area(root,icons[i],.010f,.102f+i*.104f,.038f,.066f);
                Rect(Button("growthHeroTab"),root,0,.091f,.058f,.101f);Rect(Button("growthEquipmentTab"),root,0,.194f,.058f,.101f);
                Area(root,"Roster list vignette",.741f,-.178f,.48f,1.38f);Rect(Image("detailIllustration"),root,.24f,.14f,.54f,.80f);
                var inspect=Role(root,"Inspect equipment");Add(inspect);if(write)Place(inspect,root,new Vector2(90,90),root.rect.min+new Vector2(root.rect.width*.6725f,root.rect.height*(91f/720f)),Vector2.one*.5f,Vector2.one*.5f);Add(Role(inspect,"Inspect icon"));
                Rect(Image("growthImprintIcon"),root,.071f,.371f,.043f,.070f);Area(root,"Imprint locked",.099f,.408f,.013f,.036f);Area(root,"Imprint state",.125f,.350f,.105f,.044f);Rect(Text("growthImprintTitle"),root,.125f,.387f,.086f,.065f);
                var imprint=Button("growthInspectImprint");Rect(imprint,root,.214f,.367f,.034f,.066f);Area(imprint,"Inspect",.16f,.16f,.68f,.68f);
                var overview=bindings.Require<GameObject>("growthOverview").GetComponent<RectTransform>();
                Area(overview,"Selected hero category",0,.094f,.078f,.087f);Area(overview,"Hero",.010f,.102f,.038f,.066f);
                var shelter=Role(overview,"Growth sanctuary");Rect(shelter,overview,.071f,.612f,.172f,.074f);Area(shelter,"Sanctuary",-.092f,-.135f,.32f,1.48f);Area(shelter,"Caption",.20f,.05f,.61f,.90f);Area(shelter,"Right arrow",.90f,.30f,.073f,.39f);
                Area(overview,"Hero background collection",.070f,.824f,.030f,.057f);
                // The three preference marks now include their own active plate and inset glyph.
                // Keep the fourth utility artwork at its natural size.
                for(int i=0;i<4;i++)
                {
                    if(i<3)Area(overview,"Hero action "+i,.075f+i*.057f,.908f,.039f,.065f);
                    else Area(overview,"Hero action "+i,.253f,.915f,.025f,.052f);
                    if(i>0)Area(overview,"Action divider "+i,.066f+i*.057f,.923f,.00065f,.036f);
                }
                for(int i=0;i<5;i++)Add(Image("artifactSlotStar"+i));Add(Image("artifactSlotLock"));
            }
            int expected=section==Section.Composition?8:section==Section.Header?17:92;
            if(owned.Count!=expected||new HashSet<RectTransform>(owned).Count!=expected)throw new InvalidOperationException("Roster declared role set changed.");
            return owned.ToArray();
        }
        private void Place(RectTransform target,RectTransform parent,Vector2 size,Vector2 center,Vector2 min,Vector2 max)
        {
            m_Tracker.Add(this,target,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
            Vector2 span=Vector2.Scale(parent.rect.size,max-min);
            Vector2 reference=parent.rect.min+Vector2.Scale(parent.rect.size,min+Vector2.Scale(max-min,target.pivot));
            target.anchorMin=min;target.anchorMax=max;target.sizeDelta=size-span;
            target.anchoredPosition=center+Vector2.Scale(target.pivot-Vector2.one*.5f,size)-reference;
        }
        private static RectTransform Role(Transform parent,string path)
        {var value=parent.Find(NodeLabel.Path(path)) as RectTransform;if(!value)throw new InvalidOperationException("Missing original roster role: "+path);return value;}
    }
}
