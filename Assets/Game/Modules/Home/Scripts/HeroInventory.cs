using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class HeroInventory : UIBaseView
    {
        public const string Address = "home/hero-inventory";
        public override string PrefabPath => Address;
        private Vector2 previousWindow;
        private bool rosterSized;
        private RectTransform inventoryHeader, rosterComposition, rosterHeader;
        private RectTransform equipmentBounds, managementComposition;
        private Vector2 previousEquipmentSize;
        private GameObject confirmationLayoutRoot;
        private Vector2 confirmationLayoutSize;
        private GameObject bagPageLayoutRoot;
        private Vector2 bagPageLayoutSize, bagPageHeaderSize;
        private BindingMap potionLayoutMap;
        private Vector2 potionLayoutSize;
        private BindingMap growthPageLayoutMap;
        private Vector2 growthPageLayoutSize;
        private float growthGradeOffset;
        private bool growthChartPlaced;

        internal void FitEquipmentLayout()
        {
            LayoutEquipmentSlots();
            LayoutConfirmations();
            LayoutBagPage();
            if (!Root || !equipmentBounds) return;
            Vector2 available = equipmentBounds.rect.size;
            if (available.x <= 0f || available.y <= 0f || previousEquipmentSize == available) return;
            previousEquipmentSize = available;
            var design = new Vector2(2217.6f,1080f);
            float scale = Mathf.Min(available.x / design.x,available.y / design.y);
            FitFrame(managementComposition,design,scale,.5f);
        }

        internal void LayoutEquipmentSlots()
        {
            if(!Root)return;
            foreach(var layout in Root.GetComponentsInChildren<EquipmentSlotLayout>(true))layout.EnsureLayout();
        }

        internal void ShowSpecialtyActions(bool showConfirm)
        {
            var prompt = Bindings.Require<BindingMap>("specialtyConfirm");
            var confirm = (RectTransform)prompt.Require<GameButton>("confirm").transform;
            var cancel = (RectTransform)prompt.Require<GameButton>("cancel").transform;
            confirm.gameObject.SetActive(showConfirm);
            // The common confirmation has a symmetric pair. Center its only action on rejection.
            cancel.anchoredPosition = new Vector2(showConfirm ? -confirm.anchoredPosition.x : 0f, cancel.anchoredPosition.y);
        }

        internal static void LayoutInventoryPrompt(BindingMap prompt, bool rewards)
        {
            var section = rewards ? BannerTextLayout.Section.Rewards : BannerTextLayout.Section.Confirmation;
            prompt.GetComponent<BannerTextLayout>().Configure(prompt,section);
            ((RectTransform)prompt.transform).sizeDelta = new Vector2(0,rewards ? 647 : 585);
            var title = prompt.Require<GameText>("title");
            title.color = new Color32(244,244,244,255);
            title.fontSize = rewards ? 47 : 39;
            title.fontStyle = FontStyles.Bold;
            var body = prompt.Require<GameText>("body");
            body.fontSize = 30;
            prompt.Require<GameText>("confirmLabel").margin = new Vector4(0,-4,0,4);
            prompt.Require<GameText>("cancelLabel").margin = new Vector4(0,-4,0,4);
        }

        // Confirmation overlays follow the actual window independently of the equipment stage cache.
        // Native hero-choice prototypes/content remain owned by their existing vertical layout.
        internal void LayoutConfirmations()
        {
            if(!Root)return;
            var window=((RectTransform)Root.transform).rect.size;
            if(window.x<=0||window.y<=0||(confirmationLayoutRoot==Root&&confirmationLayoutSize==window))return;
            var gear=Bindings.Require<BindingMap>("gearBrowser");
            RectTransform Field(BindingMap map,string key)
            {var value=map.Require<UnityEngine.Object>(key);return (RectTransform)(value is GameObject go?go.transform:((Component)value).transform);}
            RectTransform Child(Transform parent,string name)=>(RectTransform)parent.Find(name);
            void Region(RectTransform rect,float left,float top,float width,float height)
            {
                var size=((RectTransform)rect.parent).rect.size;float right=left+width,bottom=1-top-height,upper=1-top;
                var span=new Vector2(right-left,upper-bottom);
                rect.anchorMin=rect.anchorMax=Vector2.one*.5f;
                rect.sizeDelta=Vector2.Scale(size,span);
                rect.anchoredPosition=Vector2.Scale(size,new Vector2(left,bottom)+Vector2.Scale(span,rect.pivot)-Vector2.one*.5f);
            }
            void Caption(RectTransform button)=>Region(Child(button,"Caption"),.03f,.04f,.94f,.92f);
            void Control(BindingMap map,string key,float left,float top,float width,float height)
            {var button=Field(map,key);Region(button,left,top,width,height);Caption(button);}

            var ordinary=Field(gear,"ordinaryQuote");Region(ordinary,.26f,.18f,.48f,.65f);
            Region(Field(gear,"summary"),.065f,.055f,.87f,.24f);
            Region(Field(gear,"targets"),.065f,.31f,.87f,.46f);
            Region(Field(gear,"change"),.065f,.315f,.87f,.43f);
            Control(gear,"cancel",.10f,.81f,.36f,.13f);
            Control(gear,"confirm",.54f,.81f,.36f,.13f);

            var management=Field(gear,"managementQuote");
            Region(Field(gear,"manageQuoteTitle"),.25f,.058f,.50f,.10f);
            Region(Child(management,"SourceTitleOrnament"),.285f,.185f,.43f,.026f);
            gear.Require<GameText>("manageQuoteTitle").fontSize=45;
            Region(Field(gear,"manageSummary"),.12f,.305f,.76f,.10f);
            var comparison=(RectTransform)Field(gear,"manageQuoteBefore").parent;
            comparison.anchorMin=comparison.anchorMax=Vector2.one*.5f;
            comparison.sizeDelta=new Vector2(960,225);
            // In the 1200-high reference the two power columns start 480 pixels apart.
            // Keep a gap below the values for replacement and transfer warnings.
            comparison.anchoredPosition=new Vector2(0,-100);
            void PowerColumn(string column,float x)
            {
                var icon=Child(comparison,NodeLabel.Path(column+" combat power symbol"));
                Region(icon,x,.18f,.043f,.18f);
                Region(Field(gear,"manageQuote"+column+"Title"),x+.055f,.16f,.25f,.22f);
                Region(Field(gear,"manageQuote"+column),x,.32f,.29f,.43f);
            }
            PowerColumn("Before",.166f);
            PowerColumn("After",.616f);
            Region(Field(gear,"manageQuoteDirection"),.48f,.25f,.04f,.16f);
            Region(Field(gear,"manageQuoteDeltaArrow"),.436f,.524f,.021f,.07f);
            Region(Field(gear,"manageQuoteDelta"),.466f,.436f,.19f,.24f);
            gear.Require<GameText>("manageQuoteDelta").fontSize=27;
            Region(Field(gear,"manageChange"),.08f,.702f,.84f,.105f);
            Control(gear,"manageCancel",.36f,.807f,.135f,.145f);
            Control(gear,"manageConfirm",.505f,.807f,.162f,.145f);

            var artifact=(RectTransform)Field(Bindings,"artifactConfirmTitle").parent;
            Region(artifact,.23f,.22f,.54f,.56f);
            Region(Field(Bindings,"artifactConfirmTitle"),.06f,.041f,.88f,.13f);
            Region(Field(Bindings,"artifactConfirmText"),.06f,.18f,.88f,.25f);
            Region(Field(Bindings,"artifactMaterials"),.042f,.414f,.914f,.299f);
            var charms=new[]{"lesserCharm","greaterCharm","epicCharm","bottle"};
            for(int i=0;i<charms.Length;i++)Control(Bindings,"artifactAction_"+charms[i],i*.25f,0,.234f,.45f);
            Control(Bindings,"artifactAction_chooseCopy",.25f,.55f,.50f,.45f);
            Control(Bindings,"artifactAction_cancel",.12f,.773f,.356f,.15f);
            Control(Bindings,"artifactAction_confirm",.52f,.773f,.356f,.15f);

            var notice=(RectTransform)Field(Bindings,"artifactCapacityOk").parent;
            notice.anchorMin=new Vector2(0,.5f);notice.anchorMax=new Vector2(1,.5f);
            notice.sizeDelta=new Vector2(0,window.y*((1-.245f)-(1-.245f-.50f)));
            notice.anchoredPosition=new Vector2(0,window.y*((1-.245f-.50f)+.50f*notice.pivot.y-.5f));
            Region(Child(notice,"Title"),.2f,.10f,.6f,.18f);
            Region(Child(notice,"SourceTitleDivider"),.26f,.285f,.48f,.03f);
            Region(Child(notice,"Limit"),.1f,.37f,.8f,.18f);
            Control(Bindings,"artifactCapacityOk",.433f,.72f,.134f,.18f);
            confirmationLayoutRoot=Root;confirmationLayoutSize=window;
        }

        // Existing bag regions keep their responsive columns; native grids and card interiors
        // continue to own their contents. Header size can change without a window resize.
        internal void LayoutBagPage()
        {
            if(!Root||!inventoryHeader)return;
            var window=((RectTransform)Root.transform).rect.size;var headerSize=inventoryHeader.rect.size;
            if(window.x<=0||window.y<=0||headerSize.x<=0||headerSize.y<=0)return;
            if(bagPageLayoutRoot==Root&&bagPageLayoutSize==window&&bagPageHeaderSize==headerSize)return;
            RectTransform Field(BindingMap map,string key)
            {var value=map.Require<UnityEngine.Object>(key);return (RectTransform)(value is GameObject go?go.transform:((Component)value).transform);}
            RectTransform Child(Transform parent,string name)=>(RectTransform)parent.Find(name);
            void Region(RectTransform rect,float left,float top,float width,float height,bool stretchX=false,bool stretchY=false)
            {
                var size=((RectTransform)rect.parent).rect.size;float right=left+width,bottom=1-top-height,upper=1-top;
                var span=new Vector2(right-left,upper-bottom);
                rect.anchorMin=new Vector2(stretchX?0:.5f,stretchY?0:.5f);rect.anchorMax=new Vector2(stretchX?1:.5f,stretchY?1:.5f);
                rect.sizeDelta=Vector2.Scale(size,new Vector2(span.x-(stretchX?1:0),span.y-(stretchY?1:0)));
                rect.anchoredPosition=Vector2.Scale(size,new Vector2(left,bottom)+Vector2.Scale(span,rect.pivot)-Vector2.one*.5f);
            }
            void Caption(RectTransform button)=>Region(Child(button,"Caption"),.03f,.04f,.94f,.92f);
            var growth=Bindings.Require<BindingMap>("bagGrowth");var info=Field(growth,"detail");
            Region(info,.707f,.183f,.278f,.82f);
            Region(Child(info,"InsetDetailFrame"),-.050f,-.040f,1.10f,1.070f,true,true);
            var icon=(RectTransform)Field(growth,"icon").parent;icon.anchorMin=icon.anchorMax=Vector2.one*.5f;icon.sizeDelta=new Vector2(130,130);icon.anchoredPosition=Vector2.Scale(info.rect.size,new Vector2(.189f-.5f,1-.132f-.5f));
            Region(Field(growth,"icon"),.055f,.055f,.89f,.89f);
            Region(Field(growth,"category"),.327f,.059f,.64f,.052f);
            Region(Field(growth,"name"),.327f,.101f,.65f,.058f);
            Region(Field(growth,"owned"),.06f,.276f,.840f,.050f);
            Region(Child(info,"DescriptionDivider"),.075f,.326f,.845f,.010f);
            Region(Field(growth,"description"),.090f,.346f,.818f,.49f);
            Region((RectTransform)growth.Require<GridLayoutGroup>("grid").transform.parent.parent,.1022f,.2075f,.537f,.7925f);
            var organize=Field(growth,"organize");Region(organize,.900f,.123f,.085f,.050f);Caption(organize);
            Region(Field(growth,"status"),.14f,.44f,.52f,.075f);
            Region(Field(growth,"retry"),.27f,.51f,.18f,.07f);
            foreach(string key in new[]{"use","sell"})Region(Field(growth,key),.566f,.879f,.35f,.096f);

            var gear = Bindings.Require<BindingMap>("gearBrowser");
            var bag = gear.Require<BindingMap>("bagPane");
            EquipmentBagLayout.Apply(bag, this);
            EquipmentInfoStyle.LayoutBag(gear,bag);
            Region(Field(bag,"status"),.12f,.35f,.56f,.18f);
            var retry=Field(bag,"retry");Region(retry,.32f,.53f,.14f,.066f);Caption(retry);

            var toolbar=(RectTransform)Field(Bindings,"bagSortLabel").parent;
            Region(Field(Bindings,"bagSortLabel"),.27f,.04f,.49f,.88f);
            Region(Field(Bindings,"bagSortAttack"),.75f,.24f,.17f,.50f);
            Region(Child(toolbar,"NativeFilterIcon"),.082f,.23f,.16f,.50f);
            Region(Field(Bindings,"capacity"),.776f,.124f,.085f,.06f);
            var titleBar=Child(inventoryHeader,"TitleBar");float titleHeight=headerSize.y*(1-(1-.092f));
            titleBar.anchorMin=new Vector2(0,1);titleBar.anchorMax=Vector2.one;titleBar.sizeDelta=new Vector2(0,titleHeight);titleBar.anchoredPosition=new Vector2(0,-titleHeight*(1-titleBar.pivot.y));
            Region(Child(titleBar,"HeaderRule"),0,.985f,1,.015f,true);
            Region(Field(Bindings,"status"),.30f,.398f,.41f,.074f);
            retry=Field(Bindings,"retry");Region(retry,.432f,.486f,.145f,.060f);Caption(retry);
            var artifact=Bindings.Require<BindingMap>("artifactHeroEquipment");
            Region(Field(artifact,"rotate"),.594f,.706f,.104f,.066f);
            Region(Field(artifact,"rotateLabel"),.30f,0,.68f,1);
            bagPageLayoutRoot=Root;bagPageLayoutSize=window;bagPageHeaderSize=headerSize;
        }

        internal void LayoutWornSortCaption(bool ability)
        {
            // Keep the existing caption's left column and mode-dependent display width.
            // LayoutBagPage still supplies the original baseline when its size cache changes.
            GrowthPageRegion(BagCaption("Sort").rectTransform,.27f,.04f,.49f+(ability?.26f:.48f),.88f);
        }

        internal void FitInventoryLayout(bool roster)
        {
            if (!roster)
            {
                if (!rosterSized) return;
                inventoryHeader.anchorMin = Vector2.zero;
                inventoryHeader.anchorMax = Vector2.one;
                inventoryHeader.pivot = new Vector2(.5f, .5f);
                inventoryHeader.localScale = Vector3.one;
                inventoryHeader.offsetMin = inventoryHeader.offsetMax = Vector2.zero;
                rosterSized = false;
                return;
            }
            Vector2 window = ((RectTransform)Root.transform).rect.size;
            if (window.x <= 0f || window.y <= 0f || (rosterSized && previousWindow == window)) return;
            previousWindow = window;
            rosterSized = true;
            // Keep the original height-based density on landscape screens. On narrow
            // screens width limits the whole composition, including fonts and card pitch.
            float scale = Mathf.Min(window.y / 1080f, window.x / 1728f);
            Vector2 size = new Vector2(Mathf.Min(window.x / scale, 2430f), 1080f);
            // Spread the detail sections and their vignette over the available height.
            // Their fixed-size controls retain the same uniform scale as the top bar.
            FitFrame(rosterComposition, new Vector2(size.x, window.y / scale), scale, .5f);
            FitFrame(rosterHeader, size, scale, 1f);
            FitFrame(inventoryHeader, size, scale, 1f);
        }

        // Only presentation geometry; skill availability and prices remain in the Binder.
        internal void LayoutGrowthSkillCosts(BindingMap growth,bool allCosts,int stepCount)
        {
            var footer=growth.Require<RectTransform>("skillFooterRule");var column=(RectTransform)footer.parent;
            float width=column.rect.width,height=column.rect.height;
            void Box(RectTransform rect,float w,float h,float x,float y)
            {rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=new Vector2(w,h);rect.anchoredPosition=new Vector2(x,y);}
            void Item(string key,RectTransform row,float w,float h,float x,float y)
            {
                var value=growth.Require<UnityEngine.Object>(key);var r=(RectTransform)(value is GameObject go?go.transform:((Component)value).transform);
                for(;r&&r.parent!=row;r=r.parent as RectTransform){}
                if(!r)throw new System.InvalidOperationException("Skill cost field escaped its declared row.");
                Box(r,row.rect.width*w,row.rect.height*h,row.rect.width*x,row.rect.height*y);
            }
            // The 864 x 1092 reference column keeps the skill header and purchase controls fixed.
            Item("currentIcon",column,.158f,.126f,-.181f,.3975f);
            Item("skillDetails",column,.085f,.067f,.43f,.431f);
            Item("skillName",column,.454f,.074f,.129f,.435f);
            Item("skillSoul",column,.288f,.055f,.048f,.365f);
            Item("skillCooldown",column,.282f,.055f,.276f,.365f);
            Item("skillClock",column,.041f,.054f,.442f,.365f);
            Item("skillHeadDivider",column,.739f,.009f,.1175f,.318f);
            Item("skillText",column,.7f,.411f,.115f,.085f);
            Item("nextRank",column,.72f,.077f,.103f,-.181f);
            Item("molaIcon",column,.128f,.101f,.033f,-.271f);
            Item("molaCost",column,.20f,.064f,.033f,-.316f);
            Item("goldIcon",column,.128f,.101f,.194f,-.271f);
            Item("skillGold",column,.20f,.064f,.194f,-.316f);
            Item("skillSubmit",column,.594f,.108f,.118f,-.414f);
            Box(footer,width*.739f,height*.009f,width*.1175f,height*(allCosts?-.201f:-.134f));
            if(!allCosts)return;
            // Use the first two material slots for this project's MolaGora and gold.
            float stepHeight=height*.488f/System.Math.Max(stepCount,5);
            for(int i=0;i<7;i++)
            {
                var row=(RectTransform)growth.Require<GameObject>("costRow"+i).transform;if(!row.gameObject.activeSelf)continue;
                Box(row,width*.74f,stepHeight,width*.118f,height*.318f-stepHeight*(i+.5f));
                Item("costBadge"+i,row,.108f,.71f,-.445f,0f);
                Item("costRank"+i,row,.108f,.66f,-.445f,0f);
                Item("costEffect"+i,row,.39f,.89f,-.18f,0f);
                Item("costMolaIcon"+i,row,.102f,.69f,.059f,.035f);
                Item("costMola"+i,row,.09f,.42f,.059f,-.25f);
                Item("costGoldIcon"+i,row,.10f,.68f,.184f,.035f);
                Item("costGold"+i,row,.16f,.42f,.184f,-.25f);
            }
        }

        Image skillBurnHeader,skillBurnHeaderSecond,skillBurnCost,skillBurnRule;

        internal void LayoutGrowthSoul(BindingMap growth,int burnStart,bool allCosts,bool doubleSoul)
        {
            if(burnStart<0&&!skillBurnHeader)return;
            var icon=growth.Require<Image>("currentIcon").rectTransform;
            var text=growth.Require<GameText>("skillText");
            var body=text.rectTransform;
            // Reuse only the single-image leaves. Keep the ornaments for the lifetime of this inventory.
            Image Ornament(string key,RectTransform parent,string name)
            {
                var copy=Object.Instantiate(growth.Require<Image>(key),parent,false);
                copy.name=name;
                copy.raycastTarget=false;
                var rect=copy.rectTransform;
                rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                rect.localScale=Vector3.one;
                return copy;
            }
            if(!skillBurnHeader)
            {
                skillBurnHeader=Ornament("skillBurn0",icon,"SkillBurnHeader");
                skillBurnHeaderSecond=Ornament("skillBurn0",icon,"SkillBurnHeaderSecond");
                skillBurnCost=Ornament("skillBurn0",body,"SkillBurnCost");
                skillBurnRule=Ornament("skillHeadDivider",body,"SkillBurnRule");
                skillBurnRule.color=new Color32(203,199,193,42);
            }
            skillBurnCost.enabled=skillBurnRule.enabled=false;
            skillBurnHeader.enabled=burnStart>=0;
            skillBurnHeaderSecond.enabled=burnStart>=0&&doubleSoul;
            if(burnStart<0)return;
            float scale=icon.rect.height/138f;
            skillBurnHeader.rectTransform.sizeDelta=skillBurnHeaderSecond.rectTransform.sizeDelta=new Vector2(28,42)*scale;
            skillBurnHeader.rectTransform.anchoredPosition=new Vector2(50,-40)*scale;
            skillBurnHeaderSecond.rectTransform.anchoredPosition=new Vector2(31,-40)*scale;
            if(allCosts)return;
            // The title follows a wrapped and auto-sized description. Anchor to its actual first glyph.
            text.ForceMeshUpdate(true);
            var info=text.textInfo;
            for(int i=0;i<info.characterCount;i++)
            {
                var glyph=info.characterInfo[i];
                if(!glyph.isVisible||glyph.index<burnStart)continue;
                float y=(glyph.topLeft.y+glyph.bottomLeft.y)*.5f-body.rect.center.y;
                skillBurnRule.rectTransform.sizeDelta=new Vector2(body.rect.width+34*scale,10*scale);
                skillBurnRule.rectTransform.anchoredPosition=new Vector2(0,y+33*scale);
                skillBurnCost.rectTransform.sizeDelta=new Vector2(35,53)*scale;
                skillBurnCost.rectTransform.anchoredPosition=new Vector2(body.rect.width*.5f-31*scale,y+3*scale);
                skillBurnCost.enabled=skillBurnRule.enabled=true;
                break;
            }
        }

        internal void ReleaseGrowthSoul()
        {
            if(skillBurnHeader)Object.Destroy(skillBurnHeader.gameObject);
            if(skillBurnHeaderSecond)Object.Destroy(skillBurnHeaderSecond.gameObject);
            if(skillBurnCost)Object.Destroy(skillBurnCost.gameObject);
            if(skillBurnRule)Object.Destroy(skillBurnRule.gameObject);
            skillBurnHeader=skillBurnHeaderSecond=skillBurnCost=skillBurnRule=null;
        }

        // The result banner spans the current window; typography keeps its authored font/scale.
        internal void LayoutGrowthResult(BindingMap growth)
        {
            var result=(RectTransform)growth.Require<GameObject>("result").transform;
            if(result.rect.width<=0||result.rect.height<=0)return;
            RectTransform Field(string key)
            {var value=growth.Require<UnityEngine.Object>(key);return (RectTransform)(value is GameObject go?go.transform:((Component)value).transform);}
            RectTransform Child(Transform parent,string name)=>(RectTransform)parent.Find(name);
            void Region(RectTransform rect,float left,float top,float width,float height)
            {
                var parent=(RectTransform)rect.parent;var size=parent.rect.size;
                float right=left+width,bottom=1-top-height,upper=1-top;
                var span=new Vector2(right-left,upper-bottom);
                rect.anchorMin=rect.anchorMax=Vector2.one*.5f;
                rect.sizeDelta=Vector2.Scale(size,span);
                rect.anchoredPosition=Vector2.Scale(size,new Vector2(left,bottom)+Vector2.Scale(span,rect.pivot)-Vector2.one*.5f);
            }
            void Banner(RectTransform rect,float height,float y)
            {rect.anchorMin=new Vector2(0,.5f);rect.anchorMax=new Vector2(1,.5f);rect.sizeDelta=new Vector2(0,height);rect.anchoredPosition=new Vector2(0,y);}
            var strip=Child(result,"ResultStrip");Banner(strip,result.rect.height*(491f/720f),0);
            Banner(Child(strip,"SourceInset"),strip.rect.height*(473f/491f),0);
            var portraitStars=Child(result,"PortraitStars");
            Region(portraitStars,0,.18f,.32f,.65f);
            portraitStars.GetComponent<Image>().color=new Color32(255,255,255,84);
            // Reflect the corner artwork vertically: its glint sits just above
            // the lower rule at (1208,485) in the 1232 x 600 reference area.
            var corner=Child(result,"BottomStars");
            Region(corner,.731f,.694f,.269f,.156f);
            corner.localScale=new Vector3(1,-1,1);
            Region((RectTransform)Field("resultFace").parent,0,.012f,.367f,.821f);
            Region(Field("resultTitle"),.350f,.185f,.51f,.102f);
            Region(Child(result,"SectionDivider"),.345f,.275f,.42f,.006f);
            Region(Field("resultDescription"),.35f,.294f,.49f,.066f);
            var highlight=Child(result,"LevelHighlight");
            Region(highlight,.283f,.385f,.558f,.085f);
            highlight.GetComponent<Image>().color=new Color32(42,80,118,82);
            Region(Field("resultRankCaption"),.349f,.391f,.145f,.072f);
            Region(Field("resultRank"),.462f,.390f,.135f,.077f);
            var levels=Field("resultLevelArt");const float levelTop=296.5f/720f;
            // Keep the authored 81/15-unit offsets about the comparison chevron.
            // The strip stretches, but the horizontal pitch of the glyphs follows its height.
            const float split=.561f;
            float unit=result.rect.height/(720f*result.rect.width);
            foreach(var entry in new[]{("resultLevelBefore","ResultLevelBeforeTag",-81f),("resultLevelAfter","ResultLevelAfterTag",15f)})
            {
                float x=split+entry.Item3*unit;
                Region(Child(levels,entry.Item2),x,levelTop,43*.8f*unit,24f/720f);
                Region(Field(entry.Item1),x+43*.8f*unit,levelTop,64f*unit,24f/720f);
            }
            Region(Child(levels,"ResultLevelArrow"),split-15*.51f*.5f*unit,(720f-412.5f-24*.51f*.5f)/720f,15*.51f*unit,24*.51f/720f);
            if(!Child(levels,"ResultLevelBeforeTag").gameObject.activeSelf)
            {
                // Promotion shows the cap values without Lv. prefixes. Keep
                // the before/arrow/after columns aligned through resize.
                Region(Field("resultLevelBefore"),.469f,.390f,.078f,.077f);
                growth.Require<GameText>("resultLevelBefore").alignment=TMPro.TextAlignmentOptions.MidlineRight;
                Region(Field("resultLevelAfter"),.572f,.390f,.073f,.077f);
            }
            else growth.Require<GameText>("resultLevelBefore").alignment=TMPro.TextAlignmentOptions.MidlineLeft;
            Region(Field("resultRankArrow"),.630f,.412f,.009f,.025f);
            Region(Field("resultRankGain"),.646f,.390f,.093f,.077f);
            for(int i=0;i<4;i++)
            {
                // Both result states place the row centres at 319, 343, 367 and 391 in a 600px frame.
                float top=.5117f+i*.040f;
                Region(Child(result,"StatIcon"+i),.349f,top,.016f,.036f);
                Region(Field("resultName"+i),.368f,top,.099f,.04f);
                Region(Field("resultBefore"+i),.469f,top,.078f,.04f);
                Region(Field("resultAfter"+i),.559f,top,.070f,.04f);
                Region(Field("resultDeltaArrow"+i),.631f,top+.012f,.0065f,.016f);
                Region(Field("resultBonus"+i),.646f,top,.083f,.04f);
            }
            Region(Child(result,"Close"),.3f,.936f,.4f,.055f);
            const float lightTop=(720f-360f+245.5f-374f)/720f;
            Banner(Field("resultLightOrigin"),0,result.rect.height*(1-lightTop-.5f));
        }

        // Two imprint columns retain90-unit rows while their shared card follows the window.
        internal const float ImprintRowPitch = 84f;

        // growth（BindingMap）为养成页面。返回 void，统一刻印两列、按钮及滚动行间距。
        internal void LayoutGrowthImprint(BindingMap growth)
        {
            var scroll=growth.Require<ScrollRect>("imprintScroll");var face=(RectTransform)scroll.transform.parent;var card=(RectTransform)face.parent;
            if(((RectTransform)card.parent).rect.width<=0||((RectTransform)card.parent).rect.height<=0)return;
            RectTransform Field(string key)
            {var value=growth.Require<UnityEngine.Object>(key);return (RectTransform)(value is GameObject go?go.transform:((Component)value).transform);}
            RectTransform Under(RectTransform node,Transform parent)
            {for(;node&&node.parent!=parent;node=node.parent as RectTransform){}if(!node)throw new System.InvalidOperationException("Imprint field escaped its declared column.");return node;}
            RectTransform Child(Transform parent,string name)=>(RectTransform)parent.Find(name);
            void Region(RectTransform rect,float left,float top,float width,float height)
            {
                var size=((RectTransform)rect.parent).rect.size;float right=left+width,bottom=1-top-height,upper=1-top;
                var span=new Vector2(right-left,upper-bottom);rect.anchorMin=rect.anchorMax=Vector2.one*.5f;
                rect.sizeDelta=Vector2.Scale(size,span);rect.anchoredPosition=Vector2.Scale(size,new Vector2(left,bottom)+Vector2.Scale(span,rect.pivot)-Vector2.one*.5f);
            }
            // 录屏的内容区为 2464 × 1200。横屏宽度变化时保留弹窗比例，不拉伸两列间距。
            var host=((RectTransform)card.parent).rect.size;
            float width=Mathf.Min(.94f,1.032f*host.y/host.x);
            Region(card,.498f-width*.5f,.076f,width,.842f);
            Region(Child(face,"Title"),.04f,.030f,.92f,.085f);
            Child(face,"Title").GetComponent<GameText>().fontStyle = FontStyles.Bold;
            Region(Child(face,"Explanation"),.06f,.101f,.88f,.08f);
            Child(face,"Explanation").GetComponent<GameText>().color=new Color32(168,202,209,255);
            var rule=Child(face,"SectionDivider").GetComponent<Image>();
            rule.type=Image.Type.Sliced;
            Region(rule.rectTransform,.045f,.167f,.91f,.0175f);
            Region(Child(face,"SelectDedication"),.061f,.190f,.85f,.072f);
            var heading=Child(face,"SelectDedication").GetComponent<GameText>();
            heading.fontStyle=FontStyles.Bold;
            heading.fontSize=35;
            Region(Field("imprintSummary"),.066f,.241f,.88f,.078f);
            Region((RectTransform)scroll.transform,.038f,.563f,.919f,.425f);
            foreach(var column in new[]{("release","Release",.042f),("focus","Focus",.522f)})
            {
                string key=column.Item1;float x=column.Item3;
                // 两种阵型共用同一宽度与中心线，保留自身刻印图上下的透明留白。
                var mark = growth.Require<Image>(key + "Mark");
                mark.preserveAspect = true;
                float markHeight = .071f * face.rect.width / Mathf.Max(1f, face.rect.height) * (key == "release" ? 85f : 106f) / 104f;
                Region(Under(mark.rectTransform,face),x,.4065f - markHeight * .5f,.071f,markHeight);
                Region(Under(Field(key+"Lock"),face),x+.046f,.405f,.033f,.042f);
                var choice=Child(face,key=="release"?"MemoryRelease":"MemorySelf");
                Region(Child(face,column.Item2+"Title"),x+.082f,.368f,choice ? .16f : .34f,.075f);
                if(choice)Region(choice,x+.248f,.362f,.186f,.083f);
                Region(Child(face,column.Item2+"Description"),x,.464f,.44f,.089f);
                for(int i=0;i<7;i++)
                {
                    var row=Field(key+"Row"+i);
                    row.sizeDelta=new Vector2(-22,76);
                    row.anchoredPosition=new Vector2(key=="release"?-12:12,-ImprintRowPitch*i);
                    Region(Under(Field(key+"Rank"+i),row),.018f,.28f,.128f,.44f);
                    growth.Require<Image>(key+"Rank"+i).preserveAspect=true;
                    Region(Under(Field(key+"Stat"+i),row),.174f,.18f,.093f,.64f);
                    Region(Field(key+"Value"+i),.294f,.04f,.698f,.93f);
                    growth.Require<GameText>(key+"Value"+i).fontSize=26;
                }
            }
            Region(Child(card.parent,"Close"),.3f,.936f,.4f,.055f);
        }

        /// <summary>参数 picker 为药剂与自选箱共用的选人弹板。返回 void，根据可用尺寸对齐资料、头像和底部操作区。</summary>
        internal void LayoutPotionPicker(BindingMap picker)
        {
            var overlay=(RectTransform)picker.transform;var available=overlay.rect.size;
            if(available.x<=0||available.y<=0||potionLayoutMap==picker&&potionLayoutSize==available)return;
            RectTransform Field(string key)
            {var value=picker.Require<UnityEngine.Object>(key);return (RectTransform)(value is GameObject go?go.transform:((Component)value).transform);}
            RectTransform Child(Transform parent,string name)=>(RectTransform)parent.Find(name);
            void Region(RectTransform rect,float left,float top,float width,float height)
            {
                var size=((RectTransform)rect.parent).rect.size;float right=left+width,bottom=1-top-height,upper=1-top;var span=new Vector2(right-left,upper-bottom);
                rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=Vector2.Scale(size,span);
                rect.anchoredPosition=Vector2.Scale(size,new Vector2(left,bottom)+Vector2.Scale(span,rect.pivot)-Vector2.one*.5f);
            }
            void Shade(Transform parent,string name,float x,float y,float width,float height)=>Region(Child(parent,name),x/680f,1f-(y+height)/470f,width/680f,height/470f);
            var page=(RectTransform)Field("title").parent;var hero=(RectTransform)Field("name").parent;
            Region(page,.132f,.040f,.737f,.898f);
            picker.Require<GameText>("title").fontStyle = FontStyles.Bold;
            picker.Require<GameText>("hint").color = new Color32(168, 172, 176, 255);
            picker.Require<GameText>("intro").color = new Color32(208, 225, 230, 255);
            // 在头像列表和排序按钮之间复用资料分隔线，横竖比改变时只重新定位。
            var separator = Child(page, "PickerRule");
            if (!separator && Application.isPlaying)
            {
                separator = Object.Instantiate(Child(hero,"DetailLine"), page, false);
                separator.name = "PickerRule";
            }
            if (separator) Region(separator,.644f,.191f,.321f,.009f);
            Region(Field("title"),.0397f,.0395f,.35f,.060f);Region(Field("hint"),.48f,.034f,.48f,.055f);
            Region(Child(page,"TitleRule"),.029f,.101f,.937f,.017f);
            Region(hero,.006f,.116f,.623f,.726f);
            var sky=Child(hero,"SkyViewport");Region(Child(sky,"HeroBackdrop"),0,-8f/470f,681f/680f,478f/470f);Region(Child(sky,"HeroBackdropVignette"),0,-2f/470f,1f,472f/470f);
            Shade(sky,"BackdropRight",407,0,282.5f,471.4f);Shade(sky,"BackdropLowerLeft",-196,-145,392,300);Shade(sky,"BackdropLeft",0,0,282.5f,471.4f);
            Region(Field("illustration"),.292f,.018f,.70f,.977f);Region((RectTransform)Field("live").parent,.239f,0,.761f,1);
            var foreground=Child(hero,"PortraitShading");Shade(foreground,"OuterRight",599.6f,-1.4f,90.4f,471.4f);Shade(foreground,"LowerBlue",0,-156,680.6f,282.5f);
            Shade(foreground,"RightCentre",637,-23,226,596);Shade(foreground,"LowerRight",517,-277,392,600);Shade(foreground,"BottomBlue",0,-77,760,282.5f);
            Shade(foreground,"TopRight",514.25f,304,313.5f,298);Shade(foreground,"BehindHeroName",-52.32f,216.4f,452.64f,267.2f);
            Region(Child(hero,"Traits"),.054f,.051f,.87f,.068f);Region(Field("name"),.054f,.117f,.92f,.102f);
            var stars=Field("stars");if(stars.childCount!=6)throw new System.InvalidOperationException("Potion rarity must contain six original stars.");
            for(int i=0;i<6;i++)Region((RectTransform)stars.GetChild(i),i*.142f,0,.203f,1);
            Region(Child(hero,"DetailLine"),.044f,.255f,.352f,.012f);Region(Field("intro"),.054f,.300f,.40f,.18f);
            for(int i=0;i<3;i++)Region(Field("skillAnchor"+i),.05f+i*.115f,.962f,.105f,.029f);
            Region(Child(hero,"PowerDivider"),.043f,.872f,.35f,.011f);Region(Child(hero,"CombatPower"),.04f,.9035f,.344f,.083f);
            Region(Field("sort"),.837f,.120f,.124f,.065f);Region(Field("filterGlyph"),.063f,.18f,.20f,.64f);Region(Field("order"),.285f,.035f,.67f,.93f);
            Region(Child(page,"OwnedHeroes"),.644f,.198f,.329f,.644f);Region(Field("message"),.275f,.78f,.48f,.056f);
            Region(Field("cancel"),.264f,.876f,.210f,.094f);Region(Field("confirm"),.480f,.876f,.255f,.094f);
            potionLayoutMap=picker;potionLayoutSize=available;
        }

        private static RectTransform GrowthRect(BindingMap map,string key)
        {var value=map.Require<UnityEngine.Object>(key);return (RectTransform)(value is GameObject go?go.transform:((Component)value).transform);}
        private static void GrowthPageRegion(RectTransform rect,float left,float top,float width,float height,bool stretchX=false)
        {
            var size=((RectTransform)rect.parent).rect.size;float right=left+width,bottom=1-top-height,upper=1-top;var span=new Vector2(right-left,upper-bottom);
            rect.anchorMin=new Vector2(stretchX?0:.5f,.5f);rect.anchorMax=new Vector2(stretchX?1:.5f,.5f);rect.sizeDelta=new Vector2(stretchX?0:size.x*span.x,size.y*span.y);
            rect.anchoredPosition=new Vector2(stretchX?0:size.x*(left+span.x*rect.pivot.x-.5f),size.y*(bottom+span.y*rect.pivot.y-.5f));
        }
        private static void GrowthGradeStars(RectTransform row)
        {for(int i=0;i<6;i++)GrowthPageRegion((RectTransform)row.GetChild(i),i*20f/130f,0,30f/130f,1);}
        internal void LayoutGrowthPage(BindingMap growth)
        {
            var page=GrowthRect(growth,"page");var size=page.rect.size;if(size.x<=0||size.y<=0)return;
            if(growthPageLayoutMap!=growth){growthPageLayoutMap=growth;growthPageLayoutSize=Vector2.zero;growthGradeOffset=0;growthChartPlaced=false;}
            if(growthPageLayoutSize==size)return;
            RectTransform Child(Transform parent,string name)=>(RectTransform)parent.Find(name);
            var level=GrowthRect(growth,"training");var awake=GrowthRect(growth,"awakeningPage");var skill=GrowthRect(growth,"skillPage");
            foreach(var region in new[]{level,awake,skill})GrowthPageRegion(region,0,.09f,1,.91f,true);
            // Only the sky spans the header. Keep the constellation and its hit targets below it.
            var sky=growth.Require<RawImage>("zodiacSky").rectTransform;
            sky.offsetMax=new Vector2(0,size.y-awake.rect.height);
            GrowthPageRegion(Child(page,"GrowthHeaderBack"),0,0,1,.092f,true);GrowthPageRegion(GrowthRect(growth,"status"),.30f,.905f,.41f,.06f);
            var current=GrowthRect(growth,"currentGrade");var next=GrowthRect(growth,"nextGrade");GrowthPageRegion(current,.021f,.180f,.085f,.06f);GrowthPageRegion(next,.154f,.180f,.085f,.06f);GrowthGradeStars(current);GrowthGradeStars(next);
            GrowthPageRegion(GrowthRect(growth,"gradeArrow"),.123f,.185f,.012f,.05f);
            GrowthPageRegion(GrowthRect(growth,"promote"),.365f,.365f,.27f,.409f);GrowthPageRegion(GrowthRect(growth,"promotionCost"),0,.59f,1,.40f);
            GrowthPageRegion(Child(level,"Information"),.490f,.734f,.022f,.041f);GrowthPageRegion(GrowthRect(growth,"trainingHint"),.290f,.764f,.43f,.057f);
            GrowthPageRegion(GrowthRect(growth,"awakeningFace"),.014f,.030f,.064f,.151f);GrowthPageRegion(GrowthRect(growth,"awakeningIdentity"),.085f,.043f,.19f,.058f);
            GrowthPageRegion(GrowthRect(growth,"awakeningTitle"),.084f,.094f,.223f,.083f);PlaceGrowthGrade(growth,growthGradeOffset);
            GrowthPageRegion(Child(awake,"SectionDivider"),.014f,.195f,.215f,.006f);GrowthPageRegion(GrowthRect(growth,"awakeningSign"),.014f,.221f,.035f,.072f);GrowthPageRegion(GrowthRect(growth,"awakeningSignName"),.056f,.222f,.12f,.064f);
            GrowthPageRegion(GrowthRect(growth,"awakeningText"),.016f,.335f,.183f,.42f);GrowthPageRegion(GrowthRect(growth,"awakeningPotionIcon"),.774f,.753f,.042f,.085f);GrowthPageRegion(GrowthRect(growth,"awakeningPotionStock"),.809f,.762f,.052f,.061f);
            if(!growthChartPlaced)
            {
                for(int i=0;i<6;i++){GrowthPageRegion(GrowthRect(growth,"node"+i),0,0,.044f,.100f);GrowthPageRegion(GrowthRect(growth,"constellationMinor"+i),0,0,.018f,.04f);}
            }
            PlaceGrowthNodeDecor(growth);growthPageLayoutSize=size;
        }
        private static void PlaceGrowthGrade(BindingMap growth,float offset)
        {
            var grade=GrowthRect(growth,"awakeningGrade");GrowthPageRegion(grade,0,0,.36f,1);grade.anchoredPosition+=Vector2.right*offset;GrowthGradeStars(grade);
        }
        internal void LayoutGrowthGrade(BindingMap growth,float offset)
        {LayoutGrowthPage(growth);growthGradeOffset=offset;PlaceGrowthGrade(growth,offset);}
        private static void PlaceGrowthNodeDecor(BindingMap growth)
        {for(int i=0;i<6;i++)GrowthPageRegion(GrowthRect(growth,"nodeLock"+i),-.02f,.57f,.36f,.34f);GrowthPageRegion(GrowthRect(growth,"nodeSkill"),.60f,.55f,.60f,.52f);}
        internal void LayoutGrowthConstellation(BindingMap growth)
        {growthChartPlaced=true;PlaceGrowthNodeDecor(growth);}
        internal void LayoutGrowthMaterialName(GameText text,bool promote)
        {GrowthPageRegion(text.rectTransform,.314f,promote?.07f:.125f,.651f-.314f,promote?.93f-.07f:.875f-.443f);}

        internal void LayoutWornFilterDirection(BindingMap filters,float upper)
        {
            var reverse=(RectTransform)filters.Require<GameButton>("reverse").transform;var parent=(RectTransform)reverse.parent;
            reverse.anchoredPosition=new Vector2(reverse.anchoredPosition.x,parent.rect.height*(upper-.111f*.5f-.5f));
        }

        private static void FitFrame(RectTransform frame, Vector2 size, float scale, float verticalAnchor)
        {
            frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(.5f, verticalAnchor);
            frame.sizeDelta = size;
            frame.anchoredPosition = Vector2.zero;
            frame.localScale = new Vector3(scale, scale, 1f);
        }
        internal ArtifactInventoryBindings Artifacts => new ArtifactInventoryBindings(Bindings);
        internal GameObject Bag => Bindings.Require<GameObject>("bag");
        private Image BagBackground => Bag.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native inventory background")).GetComponent<Image>();
        internal void SetEquipmentBackdrop(bool active) =>
            BagBackground.color = active ? new Color32(246,244,248,255) : Color.white;

        internal GameObject Roster => Bindings.Require<GameObject>("roster");
        internal GameButton Back => Bindings.Require<GameButton>("back");
        internal GameText Title => Bindings.Require<GameText>("title");
        internal GameText Capacity => Bindings.Require<GameText>("capacity");
        internal GameText RosterCapacity => Bindings.Require<GameText>("rosterCapacity");
        internal GameObject RosterExpandIcon => Bindings.Require<GameObject>("rosterExpandIcon");
        internal GameObject RosterCollapseIcon => Bindings.Require<GameObject>("rosterCollapseIcon");
        internal GameObject RosterExpandedHint => Bindings.Require<GameObject>("rosterExpandedHint");
        internal RectTransform RosterCollapsedFooter => Bindings.Require<RectTransform>("rosterCollapsedFooter");
        internal GameText RosterSortCaption => Bindings.Require<GameText>("rosterSortCaption");
        internal BindingMap RosterTools => Bindings.Require<BindingMap>("rosterTools");
        internal GameButton RosterFilterButton => Bindings.Require<GameButton>("rosterFilterButton");
        internal GameButton RosterSearchButton => Bindings.Require<GameButton>("rosterSearchButton");
        internal GameText RosterSearchCaption => Bindings.Require<GameText>("rosterSearchCaption");
        internal GameObject EmptyEquipment => Bindings.Require<GameObject>("emptyEquipmentChrome");
        internal GameObject EmptyArtifacts => Bindings.Require<GameObject>("emptyArtifactChrome");
        internal GameText BagCaption(string key) => Bindings.Require<GameText>("bag" + key + "Label");
        internal GameText DetailElementName => Bindings.Require<GameText>("detailElementName");
        internal GameText DetailRoleName => Bindings.Require<GameText>("detailRoleName");
        internal Image DetailZodiac => Bindings.Require<Image>("detailZodiac");
        internal GameText DetailZodiacName => Bindings.Require<GameText>("detailZodiacName");
        internal Image DetailStar(int index) => Bindings.Require<Image>("detailStar" + index);
        internal GameText DetailStat(string key) => Bindings.Require<GameText>("detailStat_" + key);
        internal GameText DetailBonus(string key) => Bindings.Require<GameText>("detailBonus_" + key);
        internal Image DetailBonusArrow(string key) => Bindings.Require<Image>("detailBonusArrow_" + key);
        internal GameButton TabHeroes => Bindings.Require<GameButton>("tabHeroes");
        internal GameButton TabEquipment => Bindings.Require<GameButton>("tabEquipment");
        internal GameButton TabArtifacts => Bindings.Require<GameButton>("tabArtifacts");
        internal GameText TabHeroesLabel => Bindings.Require<GameText>("tabHeroesLabel");
        internal GameText TabEquipmentLabel => Bindings.Require<GameText>("tabEquipmentLabel");
        internal GameText TabArtifactsLabel => Bindings.Require<GameText>("tabArtifactsLabel");
        internal ScrollRect BagScroll => Bindings.Require<ScrollRect>("bagScroll");
        internal ScrollRect RosterScroll => Bindings.Require<ScrollRect>("rosterScroll");
        internal GameObject BagRow => Bindings.Require<GameObject>("bagRow");
        internal GameObject RosterRow => Bindings.Require<GameObject>("rosterRow");
        internal RectTransform RosterDetail => Bindings.Require<RectTransform>("rosterDetail");
        internal RectTransform RosterSidebar => Bindings.Require<RectTransform>("rosterSidebar");
        internal RectTransform RosterShading => Bindings.Require<RectTransform>("rosterShading");
        internal TMP_InputField Search => Bindings.Require<TMP_InputField>("search");
        internal GameText SearchHint => Bindings.Require<GameText>("searchHint");
        internal GameButton Expand => Bindings.Require<GameButton>("expand");
        internal GameText ExpandLabel => Bindings.Require<GameText>("expandLabel");
        internal GameText Status => Bindings.Require<GameText>("status");
        internal GameButton Retry => Bindings.Require<GameButton>("retry");
        internal GameText RetryLabel => Bindings.Require<GameText>("retryLabel");
        internal GameText DetailName => Bindings.Require<GameText>("detailName");
        internal GameText DetailLevel => Bindings.Require<GameText>("detailLevel");
        internal GameText DetailStars => Bindings.Require<GameText>("detailStars");
        internal Image DetailIllustration => Bindings.Require<Image>("detailIllustration");
        internal RawImage DetailPortrait => Bindings.Require<RawImage>("detailPortrait");
        internal GameObject BagFilter => Bindings.Require<GameObject>("bagFilter");
        internal BindingMap WornFilters => Bindings.Require<BindingMap>("wornFilters");
        internal GameButton WornSort => Bindings.Require<GameButton>("bagSort");
        internal Image WornSortAttack => Bindings.Require<Image>("bagSortAttack");
        internal static readonly string[] ClassNames = { "all", "warrior", "knight", "thief", "ranger", "mage", "soul_weaver" };
        internal GameButton ClassFilter(string key) => Bindings.Require<GameButton>("filter_" + key);
        internal Image ClassSelection(string key) => Bindings.Require<Image>("filterActive_" + key);
        internal Image TabSelection(string key) => Bindings.Require<Image>("tabActive_" + key);
        internal Image DetailElement => Bindings.Require<Image>("detailElement");
        internal Image DetailRole => Bindings.Require<Image>("detailRole");

        public override void Validate()
        {
            inventoryHeader = Bindings.Require<RectTransform>("inventoryHeader");
            var equipment = Bindings.Require<BindingMap>("gearBrowser");
            equipmentBounds = (RectTransform)equipment.transform;
            managementComposition = equipment.Require<RectTransform>("manageComposition");
            previousEquipmentSize = Vector2.zero;
            _ = RosterShading;
            rosterComposition = Bindings.Require<RectTransform>("rosterComposition");
            rosterHeader = Bindings.Require<RectTransform>("rosterHeaderComposition");
            _ = Bag; _ = Roster; _ = Back; _ = Title; _ = Capacity;
            _ = TabHeroes; _ = TabEquipment; _ = TabArtifacts; _ = TabHeroesLabel;
            _ = TabEquipmentLabel; _ = TabArtifactsLabel; _ = BagScroll; _ = RosterScroll;
            _ = BagRow; _ = RosterRow; _ = RosterDetail; _ = RosterSidebar;
            _ = Search; _ = SearchHint; _ = Expand; _ = ExpandLabel; _ = Status; _ = Retry; _ = RetryLabel;
            _ = DetailName; _ = DetailLevel; _ = DetailStars; _ = DetailIllustration; _ = DetailElement; _ = DetailRole;
            _ = DetailPortrait; _ = BagFilter;
            _ = RosterCapacity; _ = RosterExpandIcon; _ = RosterCollapseIcon; _ = RosterExpandedHint;
            _ = RosterCollapsedFooter; _ = RosterSortCaption; _ = EmptyEquipment; _ = EmptyArtifacts;
            _ = RosterFilterButton; _ = RosterSearchButton; RosterTools.Validate();
            _ = DetailElementName; _ = DetailRoleName; _ = DetailZodiac; _ = DetailZodiacName;
            foreach (string key in new[] { "attack", "defense", "health", "speed", "critChance", "critDamage", "effectiveness", "resistance" })
            {
                _ = DetailBonus(key);
                _ = DetailBonusArrow(key);
            }
            for (int index = 0; index < 6; ++index)
                _ = DetailStar(index);
            foreach (string name in ClassNames)
            {
                _ = ClassFilter(name);
                _ = ClassSelection(name);
            }
            _ = TabSelection("heroes"); _ = TabSelection("equipment"); _ = TabSelection("artifacts");
            Artifacts.Validate();
        }
    }
}
