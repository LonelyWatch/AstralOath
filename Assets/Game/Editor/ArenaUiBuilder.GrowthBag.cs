using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private static void BuildGrowthBag(RectTransform root,RectTransform bag,List<(string Key,Object Target)> values)
        {
            var body=Area(bag,"Growth inventory",0,0,1,1);
            var keys=new List<(string,Object)>();
            var subtitle = new[]{"all","growth","enhance","craft","currency"};
            DrawBagToolbarLine(body,444);
            for(int i=0;i<subtitle.Length;i++)
            {
                string key=subtitle[i];
                var tab=PlaceBagFilterTab(body,"Material category "+key,i,BagArt("cm_icon_all"));
                var node=(RectTransform)tab.transform;
                // inventory_renewal gives the All tile the same 130-unit pitch as the four material tabs.
                float left=142+130*i;
                node.offsetMin=new Vector2(left,-145)*BagDesignScale;
                node.offsetMax=new Vector2(left+130,-87)*BagDesignScale;
                PrefabUtility.RecordPrefabInstancePropertyModifications(node);
                if(i>0)
                {
                    foreach(string g in new[]{"icon","selectedIcon"})
                    {
                        var img=tab.Require<Image>(g);img.enabled=false;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(img);
                    }
                    Text(node,"Caption","bag.growth."+key,27,0,0,1,1,Mist,TextAlignmentOptions.Center);
                }
                keys.Add(("tab."+key,tab.Require<GameButton>("button")));keys.Add(("lit."+key,tab.Require<Image>("selected")));
            }
            var items=InventoryScroll(body,"Materials and supplies",.1022f,.2075f,.537f,.7925f);
            var itemGrid=GrowthGrid(items,8,new Vector2(142,177),new Vector2(16,22));
            var template=Prefab(body,"EquipmentItemCard",0,0,.08f,.16f);
            template.gameObject.SetActive(false);
            keys.Add(("grid",itemGrid));keys.Add(("item",template.GetComponent<BindingMap>()));
            var sharedItem=template.GetComponent<BindingMap>();
            var highlight=sharedItem.Require<Image>("highlight");
            var cardLayout=sharedItem.GetComponent<EquipmentCardLayout>();
            cardLayout.SetStackOutline(true);
            highlight.pixelsPerUnitMultiplier=1f;
            PrefabUtility.RecordPrefabInstancePropertyModifications(highlight);
            PrefabUtility.RecordPrefabInstancePropertyModifications(cardLayout);
            var count=sharedItem.Require<GameText>("stat");
            count.font=font;count.fontSharedMaterial=font.material;count.fontStyle=FontStyles.Normal;count.fontSize=27;
            count.enableWordWrapping=false;count.enableAutoSizing=true;count.fontSizeMax=27;count.fontSizeMin=8;
            PrefabUtility.RecordPrefabInstancePropertyModifications(count);
            var itemArt=sharedItem.Require<RectTransform>("art");
            var roundIcon=Prefab(itemArt,"PlayerAvatar",.009f,.009f,.982f,.982f).GetComponent<BindingMap>();
            var faceArt=roundIcon.Require<Image>("portrait").rectTransform;
            var faceLayout=roundIcon.GetComponent<PlayerAvatarLayout>();
            faceLayout.SetPortraitInset(.048f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(faceLayout);
            PrefabUtility.RecordPrefabInstancePropertyModifications(faceArt);
            roundIcon.name=global::AstralOath.Client.Core.NodeLabel.Format("Penguin face");
            roundIcon.gameObject.SetActive(false);
            cardLayout.SetPenguin((RectTransform)roundIcon.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(cardLayout);
            PrefabUtility.RecordPrefabInstancePropertyModifications(roundIcon.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(roundIcon.gameObject);
            var info=Area(body,"Item information",.707f,.183f,.278f,.82f);
            BagImage(Area(info,"Inset detail frame",-.050f,-.040f,1.10f,1.070f),
                InventoryArt("Equipment/_box_equip_0b"),Color.white,true);
            var icon=TowerPoint(info,"Detail icon",.189f,.132f,130,130);
            keys.Add(("quality",Paint(icon,null,Color.white)));
            keys.Add(("icon",Picture(icon,"Item",null,.055f,.055f,.89f,.89f,true)));
            var detailFace=Prefab(icon,"PlayerAvatar",.00f,.00f,1f,1f).GetComponent<BindingMap>();
            detailFace.name=global::AstralOath.Client.Core.NodeLabel.Format("Penguin face");detailFace.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(detailFace.gameObject);
            keys.Add(("penguin",detailFace));
            keys.Add(("category",Text(info,"Category",null,26.5f,.327f,.059f,.64f,.052f,Mist)));
            keys.Add(("name",Text(info,"Item name",null,28.5f,.327f,.101f,.65f,.058f)));
            keys.Add(("owned",Text(info,"Owned",null,27,.06f,.276f,.840f,.050f,new Color32(119,177,63,255),TextAlignmentOptions.MidlineRight)));
            NativeRule(info,"Description divider",.075f,.326f,.845f,.010f,new Color32(178,180,170,132),"_bar_1");
            var description=Text(info,"Description",null,27.2f,.090f,.346f,.818f,.49f,new Color32(185,191,193,255),TextAlignmentOptions.TopLeft);
            description.enableWordWrapping=true;
            description.lineSpacing=10f;
            keys.Add(("description",description));
            keys.Add(("detail",info.gameObject));
            keys.Add(("use",CommonButton(info,"Styles/Blue/ConfirmButton","bag.growth.use",.566f,.879f,.35f,.096f)));
            keys.Add(("sell",CommonButton(info,"Styles/Blue/ConfirmButton","home.artifacts.sell",.566f,.879f,.35f,.096f)));
            keys.Add(("organize",Action(body,"Organize materials",InventoryPrefix+"organize",27,.900f,.123f,.085f,.050f,out _,CommonArt("_btn_small_black"),Color.white)));
            var tip=NestItemTooltip(body);
            var passThrough=tip.gameObject.AddComponent<CanvasGroup>();
            passThrough.interactable=passThrough.blocksRaycasts=false;tip.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(tip.gameObject);
            keys.Add(("itemTooltip",tip));
            keys.Add(("status",Text(body,"Status",null,28,.14f,.44f,.52f,.075f,Mist,TextAlignmentOptions.Center)));
            keys.Add(("retry",CommonButton(body,"Styles/Blue/ConfirmButton",InventoryPrefix+"retry",.27f,.51f,.18f,.07f)));
            var art=Area(body,"Growth bag art",0,0,0,0);
            foreach(string stem in new[]{"icon_ma_m8011","icon_ma_m8021","icon_ma_m8031","ma_elemental_1","ma_elemental_3","icon_ma_gradejump_1","icon_ma_awakenjump_1","ma_que006"})
                Picture(art,stem,InventoryArt("Growth/"+stem),0,0,1,1);
            foreach(var iconAsset in Load<AstralOath.Client.Home.MerurinAttendanceArt>(AttendanceArtPath).icons??System.Array.Empty<Sprite>())
                if(iconAsset && !art.Find(global::AstralOath.Client.Core.NodeLabel.Path(SourceAssetKey.Of(iconAsset)))) Picture(art,SourceAssetKey.Of(iconAsset),iconAsset,0,0,1,1);
            // These wallet IDs are supported by the actual growth-bag contract;
            // their art must not depend on the optional attendance SO being populated.
            foreach(string source in new[]{"token_gold","token_crystal","token_ticket_rare","token_ticket_special","token_ticket_moon"})
            {
                if(art.Find(global::AstralOath.Client.Core.NodeLabel.Path(source)))continue;
                var sprite=FindRewardIcon(source);
                if(!sprite)throw new System.InvalidOperationException("Missing supported inventory source art: "+source);
                Picture(art,source,sprite,0,0,1,1);
            }
            for(int i=1;i<=5;i++) keys.Add(("quality"+i,Picture(art,"Grade"+i, InventoryArt("EquipmentEnhancement/_itembg_stuff_"+i),0,0,1,1)));
            foreach(string element in new[]{"fire","ice","wind","dark","light"})
                keys.Add(("element."+element,Picture(art,element,TowerArt("game_hud_bar_"+element),0,0,1,1)));
            art.gameObject.SetActive(false);
            keys.Add(("icons",art));
            // The picker sits outside the active bag tab so it covers the header and category rail.
            Bind(body,keys.ToArray());values.Add(("bagGrowth",body.GetComponent<BindingMap>()));values.Add(("bagPotionPicker",BuildPotionPicker(root)));
            body.gameObject.SetActive(false);
        }

        private static GridLayoutGroup GrowthGrid(ScrollRect scroll,int columns,Vector2 cell,Vector2 gap)
        {
            var content=scroll.content;
            var layout=content.gameObject.AddComponent<GridLayoutGroup>();
            layout.constraint=GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount=columns;layout.cellSize=cell;layout.spacing=gap;
            layout.padding=new RectOffset(8,8,8,8);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            return layout;
        }

        private static BindingMap BuildPotionPicker(RectTransform root)
        {
            var overlay=Area(root,"Potion hero selection",0,0,1,1);
            var keys=new List<(string,Object)>();
            var shade=Button(overlay,null,Black(.78f));shade.KeepBrightnessOnPress=true;
            keys.Add(("dismiss",shade));
            var page=Area(overlay,"Panel",.132f,.036f,.737f,.902f);
            // Consume blank-panel clicks independently of the outer dismissal surface.
            var blocker=Button(page,InventoryArt("EquipmentEnhancement/renew_popup_bg"),Color.white);blocker.transition=Selectable.Transition.None;
            ((Image)blocker.targetGraphic).pixelsPerUnitMultiplier=2f;
            blocker.KeepBrightnessOnPress=true;
            keys.Add(("title",Text(page,"Potion",null,39,.0397f,.0395f,.35f,.060f)));
            keys.Add(("hint",Text(page,"Effect",null,24,.48f,.034f,.48f,.055f,Mist,TextAlignmentOptions.MidlineRight)));
            NativeRule(page,"Title rule",.03f,.111f,.935f,.017f,new Color32(166,178,186,77),"_bar_1");
            var hero=Area(page,"Hero",.006f,.121f,.623f,.721f);
            var feather=PotionPortraitMaterial();
            // unit_max_level_upgrad authors both sky layers from the lower-left of a 680 × 470 clip.
            var sky=Area(hero,"Sky viewport",0,0,1,1);
            sky.gameObject.AddComponent<RectMask2D>();
            var backdrop=Picture(sky,"Hero backdrop",InventoryArt("Growth/base_mystic"),0,-8f/470f,681f/680f,478f/470f);
            backdrop.material=feather;
            var vignette=Picture(sky,"Hero backdrop vignette",Art("vignetting"),0,-2f/470f,1f,472f/470f);
            vignette.type=Image.Type.Sliced;
            vignette.pixelsPerUnitMultiplier=1f/1.5f;
            vignette.material=feather;
            vignette.color=Color.black;
            var sideRamp=InventoryArt("Growth/_grow_s_white_ccw");
            var verticalRamp=InventoryArt("Growth/_grow_s_white");
            var smallGlow=InventoryArt("Equipment/Management/_grow_small");
            var wideGlow=SummonArt("_grow_white");
            // Layout coordinates are the transformed source rectangles, measured from the lower left.
            void Shade(RectTransform layer,string name,Sprite art,float x,float y,float width,float height,
                Color32 tint,bool flipX=false,bool flipY=false)
            {
                var image=Picture(layer,name,art,x/680f,1f-(y+height)/470f,width/680f,height/470f);
                image.color=tint;
                image.rectTransform.localScale=new Vector3(flipX?-1:1,flipY?-1:1,1);
            }
            Shade(sky,"Backdrop right",sideRamp,407,0,282.5f,471.4f,new Color32(8,15,21,255),flipX:true);
            Shade(sky,"Backdrop lower left",smallGlow,-196,-145,392,300,new Color32(18,47,84,101));
            Shade(sky,"Backdrop left",sideRamp,0,0,282.5f,471.4f,new Color32(9,19,26,255));
            var still=Area(hero,"Illustration viewport",0,0,1,1);
            still.gameObject.AddComponent<RectMask2D>();
            var illustration=Picture(still,"Illustration",null,.292f,.018f,.70f,.977f,true);
            keys.Add(("illustration",illustration));
            var mask=Area(hero,"Portrait viewport",.239f,0,.761f,1);
            mask.gameObject.AddComponent<RectMask2D>();
            var live=Area(mask,"Live portrait",0,0,1f,1f).gameObject.AddComponent<RawImage>();
            live.raycastTarget=false;live.enabled=false;
            keys.Add(("live",live));
            var foreground=Area(hero,"Portrait shading",0,0,1,1);
            foreground.gameObject.AddComponent<RectMask2D>();
            Shade(foreground,"Outer right",sideRamp,599.6f,-1.4f,90.4f,471.4f,new Color32(11,22,35,245),flipX:true);
            const float lowerY=-156f, bottomY=-77f, rampHeight=282.5f;
            var lowerInk=new Color32(17,46,81,178);
            var bottomInk=new Color32(20,53,94,127);
            Shade(foreground,"Lower blue",verticalRamp,0,lowerY,680.6f,rampHeight,lowerInk,flipY:true);
            Shade(foreground,"Right centre",wideGlow,637,-23,226,596,new Color32(13,26,43,155));
            Shade(foreground,"Lower right",smallGlow,517,-277,392,600,new Color32(20,45,75,229));
            Shade(foreground,"Bottom blue",verticalRamp,0,bottomY,760,rampHeight,bottomInk,flipY:true);
            Shade(foreground,"Top right",wideGlow,514.25f,304,313.5f,298,new Color32(8,15,21,229));
            Shade(foreground,"Behind hero name",Art("_grow"),-52.32f,216.4f,452.64f,267.2f,new Color32(255,255,255,102));
            var ramps=new Vector4(lowerY/470f,bottomY/470f,rampHeight/470f,0);
            illustration.material=TintedPotionPortrait(true,feather,verticalRamp,ramps,lowerInk,bottomInk);
            live.material=TintedPotionPortrait(false,feather,verticalRamp,ramps,lowerInk,bottomInk);
            var traits=Area(hero,"Traits",.054f,.055f,.87f,.068f);
            var layout=traits.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment=TextAnchor.MiddleLeft;layout.childControlWidth=true;layout.childForceExpandWidth=false;
            layout.childControlHeight=true;layout.childForceExpandHeight=false;layout.spacing=3;
            foreach(string trait in new[]{"element","role","zodiac"})
            {
                var glyph=Picture(traits,trait,null,0,0,1,1,true);
                var sizing=glyph.gameObject.AddComponent<LayoutElement>();sizing.preferredWidth=sizing.preferredHeight=36;
                keys.Add((trait+"Icon",glyph));
                var caption=Text(traits,trait+" label",null,31,0,0,1,1,Mist);
                caption.enableWordWrapping=false;keys.Add((trait+"Text",caption));
            }
            var name=Text(hero,"Name",null,52,.054f,.122f,.92f,.102f);name.fontStyle=FontStyles.Bold;
            keys.Add(("name",name));
            var stars=Area(name.rectTransform,"Rarity",0,0,.30f,1);
            stars.anchorMin=stars.anchorMax=new Vector2(0,.5f);stars.sizeDelta=new Vector2(186,50);
            stars.pivot=new Vector2(0,.5f);keys.Add(("stars",stars));
            for(int n=0;n<6;n++)Picture(stars,"Star "+n,null,n*.142f,0,.203f,1,true);
            NativeRule(hero,"Detail line",.05f,.239f,.37f,.012f,new Color32(193,192,189,97),"_bar_1");
            keys.Add(("intro",Text(hero,"Introduction",null,30,.054f,.278f,.40f,.18f,Mist,TextAlignmentOptions.TopLeft)));
            BuildHeroSkillButton();
            // unit_max_level_upgrad: n_skillline's three attachment points are 77 source units apart.
            for(int n=0;n<3;n++)
            {
                var slot=Prefab(hero,"HeroSkillButton",0,0,0,0);
                slot.name=global::AstralOath.Client.Core.NodeLabel.Format("Skill "+n);
                slot.anchorMin=slot.anchorMax=new Vector2(.1088f+n*.1135f,1f-.631f);
                slot.pivot=new Vector2(.5f,.5f);
                slot.sizeDelta=new Vector2(112,112);
                slot.anchoredPosition=Vector2.zero;
                PrefabUtility.RecordPrefabInstancePropertyModifications(slot);
                var skill=slot.GetComponent<BindingMap>();
                keys.Add(("skillButton"+n,skill));
                var soul=skill.Require<Image>("soul");
                Place(soul.rectTransform,.785f,.685f,.228f,.35f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(soul.rectTransform);
                keys.Add(("skill"+n,skill.Require<GameButton>("button").targetGraphic));
                keys.Add(("skillIcon"+n,skill.Require<Image>("icon")));
                keys.Add(("skillSoul"+n,soul));
                keys.Add(("skillAnchor"+n,Area(hero,"Skill tooltip anchor "+n,.05f+n*.115f,.962f,.105f,.029f)));
            }
            NativeRule(hero,"Power divider",.043f,.872f,.35f,.011f,new Color32(193,192,189,100),"_bar_1");
            var powerRow=Area(hero,"Combat power",.04f,.9035f,.344f,.083f);
            var powerLayout=powerRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            powerLayout.childAlignment=TextAnchor.MiddleRight;
            powerLayout.childControlWidth=powerLayout.childControlHeight=true;
            powerLayout.childForceExpandWidth=powerLayout.childForceExpandHeight=false;
            powerLayout.spacing=12f;
            var powerIcon=Picture(powerRow,"Combat power icon",RosterArt("cm_icon_etcbp"),0,0,1,1,true);
            var iconSize=powerIcon.gameObject.AddComponent<LayoutElement>();
            iconSize.preferredWidth=36;iconSize.preferredHeight=35;
            // txt_stat uses Dinmed Regular 50 at .56 scale, with a grey outline.
            var power=Text(powerRow,"Value",null,50f*.56f*BagDesignScale,0,0,1,1,Color.white,TextAlignmentOptions.MidlineRight);
            power.font=FormationPowerFont();
            power.fontSharedMaterial=CombatPowerInk(power.font);
            power.overflowMode=TextOverflowModes.Overflow;
            keys.Add(("power",power));
            var sort=Action(page,"Sort","bag.growth.sortStars",25,.834f,.13f,.13f,.059f,out var sortText,CommonArt("_btn_small_black"),Color.white);
            var sortRow=(RectTransform)sort.transform;
            PressSmallBlack(sort);
            keys.Add(("filterGlyph",Picture(sortRow,"Filter icon",BagArt("_sorting2"),.063f,.18f,.20f,.64f,true)));
            Place(sortText.rectTransform,.285f,.035f,.67f,.93f);
            keys.Add(("sort",sort));keys.Add(("order",sortText));
            var rows=InventoryScroll(page,"Owned heroes",.644f,.198f,.339f,.644f);
            keys.Add(("grid",GrowthGrid(rows,3,new Vector2(145,145),new Vector2(15,19))));
            var tile=Area(overlay,"Hero choice template",0,0,.12f,.2f);
            var hit=Button(tile,null,Color.clear);
            var head=Prefab(tile,"HeroAvatar",.065f,.06f,.87f,.87f).GetComponent<BindingMap>();
            SetTowerBadgeFrame(head.Require<BindingMap>("level"));
            var focus=Picture(tile,"Selected",CommonArt("_select"),0,0,1,1);focus.type=Image.Type.Sliced;
            Bind(tile,("choose",hit),("avatar",head),("highlight",focus));
            tile.gameObject.SetActive(false);keys.Add(("tile",tile.GetComponent<BindingMap>()));
            keys.Add(("message",Text(page,"Feedback",null,25,.275f,.78f,.48f,.056f,Mist,TextAlignmentOptions.Center)));
            keys.Add(("cancel",CommonButton(page,"Styles/Gold/CancelButton","arena.cancel",.266f,.875f,.205f,.099f)));
            keys.Add(("confirm",CommonButton(page,"Styles/Green/ConfirmButton","arena.confirm",.48f,.875f,.25f,.099f)));
            Text(overlay,"Outside close hint","home.growth.close",24,.408f,.947f,.19f,.045f,Mist,TextAlignmentOptions.Center);
            keys.Add(("filter",PotionFilter(overlay,false)));
            keys.Add(("awakeningFilter",PotionFilter(overlay,true)));
            Bind(overlay,keys.ToArray());PotionRectAuthor.ConfigureNew(overlay.GetComponent<BindingMap>());FixedButtonAuthor.ConfigurePotion(overlay.GetComponent<BindingMap>());overlay.gameObject.SetActive(false);return overlay.GetComponent<BindingMap>();
        }

        private static Material PotionPortraitMaterial()
        {
            const string path="Assets/Game/Modules/Home/Res/Materials/PotionPortraitFade.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material)
            {
                var shader=Load<Shader>("Assets/Game/Modules/Arena/Resources/AstralOathArenaDraftPortrait.shader");
                material=new Material(shader);
                AssetDatabase.CreateAsset(material,path);
            }
            material.SetVector("_RightFade",new Vector4(.76f,.995f,0,0));
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static Material TintedPotionPortrait(bool straightAlpha,Material feather,Sprite ramp,
            Vector4 geometry,Color firstInk,Color secondInk)
        {
            string name=straightAlpha ? "PotionIllustrationShade" : "PotionPortraitShade";
            string path="Assets/Game/Modules/Home/Res/Materials/"+name+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material)
            {
                material=new Material(feather);
                AssetDatabase.CreateAsset(material,path);
            }
            material.EnableKeyword("SOURCE_GAMMA_RAMPS");
            material.SetVector("_RightFade",feather.GetVector("_RightFade"));
            material.SetFloat("_StraightInput",straightAlpha ? 1f : 0f);
            material.SetTexture("_ShadeRamp",ramp.texture);
            material.SetVector("_RampGeometry",geometry);
            material.SetVector("_FirstRampInk",firstInk);
            material.SetVector("_SecondRampInk",secondInk);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static BindingMap PotionFilter(RectTransform overlay, bool awakening)
        {
            var filter=NestedRosterFilter(overlay,true,inlineAbility:true);
            var filterPanel=filter.Require<RectTransform>("panel");
            foreach(var label in filterPanel.GetComponentsInChildren<GameText>(true))
            {
                switch(AstralOath.Client.Core.NodeLabel.Original(label.name))
                {
                    case "Filter group heading": label.fontSize=24; break;
                    case "Filter option": label.fontSize=26; break;
                    case "Sort name": label.fontSize=28; break;
                    default: continue;
                }
                PrefabUtility.RecordPrefabInstancePropertyModifications(label);
            }
            foreach(var decoration in filterPanel.GetComponentsInChildren<Image>(true))
                if(decoration.name==global::AstralOath.Client.Core.NodeLabel.Format("Heading shade"))
                {
                    var tint=decoration.color;tint.a*=.38f;decoration.color=tint;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(decoration);
                }
            if(awakening) Place(filterPanel,.303f,.224f,.539f,.342f);
            else Place(filterPanel,.073f,.224f,.769f,.50f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(filterPanel);
            foreach(var key in new[]{"chooseSet","resetSet","compact","hideMax","sameGroup"})
            {
                var unused=filter.Require<GameButton>(key).gameObject;
                unused.SetActive(false);PrefabUtility.RecordPrefabInstancePropertyModifications(unused);
            }
            var headings=filterPanel.Cast<RectTransform>().Where(t=>t.name==global::AstralOath.Client.Core.NodeLabel.Format("Filter group heading")).ToArray();
            var shades=filterPanel.Cast<RectTransform>().Where(t=>t.name==global::AstralOath.Client.Core.NodeLabel.Format("Heading shade")).ToArray();
            void Visible(Transform target,bool active)
            {
                target.gameObject.SetActive(active);
                PrefabUtility.RecordPrefabInstancePropertyModifications(target.gameObject);
            }
            void Fit(Transform target,float x,float y,float width,float height)
            {
                var rect=(RectTransform)target;
                Place(rect,x,y,width,height);
                PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
            }
            Visible(headings[0],false);Visible(shades[0],false);
            Fit(headings[1],.025f,.054f,.265f,.114f);
            Fit(shades[1],.025f,.086f,.215f,.038f);
            Fit(filter.Require<GameButton>("resetEffects").transform,.258f,.061f,.045f,.093f);
            int groupIndex=0;
            foreach(string key in new[]{"enhance","weaken","general"})
                Fit(filter.Require<GameButton>("show_"+key).transform,.020f,.166f+groupIndex++*.145f,.28f,.119f);
            Fit(filterPanel.Find(global::AstralOath.Client.Core.NodeLabel.Path("Lock filter unavailable")),.027f,.867f,.249f,.079f);
            Visible(filterPanel.Find(global::AstralOath.Client.Core.NodeLabel.Path("Friendship filter unavailable")),false);
            Visible(filterPanel.Find(global::AstralOath.Client.Core.NodeLabel.Path("Unavailable account filters")),false);
            var categories=new[]{"element","class","rarity"};
            for(int i=0;i<categories.Length;i++)
                Fit(filter.Require<BindingMap>(categories[i]).transform,.324f,.035f+i*.265f,.421f,.235f);
            var sortKeys=new[]{"stars","level","name","acquired","power"};
            var sortRows=new[]{0,1,2,5,6};
            for(int i=0;i<sortKeys.Length;i++)
                Fit(filter.Require<GameButton>("sort_"+sortKeys[i]).transform,.760f,.031f+sortRows[i]*.126f,.234f,.118f);
            Fit(filterPanel.Find(global::AstralOath.Client.Core.NodeLabel.Path("Sort choices/Unavailable sort bond")),.766f,.413f,.216f,.113f);
            Fit(filterPanel.Find(global::AstralOath.Client.Core.NodeLabel.Path("Sort choices/Unavailable sort imprint")),.766f,.539f,.216f,.113f);
            Fit(filterPanel.Find(global::AstralOath.Client.Core.NodeLabel.Path("Options divider")),.018f,.83f,.72f,.014f);
            var rarity=filter.Require<BindingMap>("rarity");
            var heading=rarity.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Filter group heading")).GetComponent<GameText>();
            heading.text=labels["home.hero_inventory.bag_grade"];
            PrefabUtility.RecordPrefabInstancePropertyModifications(heading);
            if(!awakening)
            {
                var options=rarity.Require<RectTransform>("options");
                Visible(options.Find(global::AstralOath.Client.Core.NodeLabel.Path("6")),false);
                for(int i=0;i<4;i++) Fit(options.Find(global::AstralOath.Client.Core.NodeLabel.Path((5-i).ToString())),(i+1)*.144f,0,.135f,1);
                PlacePotionSortInteriors(filter,false);
                ConfigureRosterPanel(filter,RosterPanelLayout.PanelProfile.Promotion);
                return filter;
            }

            // All eligible awakening targets are six-star. The recording uses the compact
            // attribute and class selector and orders these heroes by affinity by default.
            Visible(rarity.transform,false);
            Visible(headings[1],false);Visible(shades[1],false);
            foreach(string key in new[]{"resetEffects","show_enhance","show_weaken","show_general"})
                Visible(filter.Require<GameButton>(key).transform,false);
            foreach(string node in new[]{"Lock filter unavailable","Sort choices/Unavailable sort bond","Sort choices/Unavailable sort imprint","Options divider"})
                Visible(filterPanel.Find(global::AstralOath.Client.Core.NodeLabel.Path(node)),false);
            Fit(filter.Require<BindingMap>("element").transform,.029f,.046f,.612f,.337f);
            Fit(filter.Require<BindingMap>("class").transform,.029f,.434f,.612f,.337f);
            Fit(filterPanel.Find(global::AstralOath.Client.Core.NodeLabel.Path("Sort column divider")),.648f,.05f,.001f,.90f);
            string[] slots={"stars","acquired","level","name","power"};
            for(int i=0;i<slots.Length;i++)
                Fit(filter.Require<GameButton>("sort_"+slots[i]).transform,.654f,.044f+i*.184f,.332f,.173f);

            var serialized=new SerializedObject(filter);
            var entries=serialized.FindProperty("entries");
            void RenameSort(string oldKey,string newKey)
            {
                var label=filter.Require<GameText>("sort_"+oldKey+"_label");
                label.text=labels[FilterLabelPrefix+newKey];
                PrefabUtility.RecordPrefabInstancePropertyModifications(label);
                string prefix="sort_"+oldKey;
                for(int i=0;i<entries.arraySize;i++)
                {
                    var key=entries.GetArrayElementAtIndex(i).FindPropertyRelative("key");
                    if(key.stringValue==prefix || key.stringValue.StartsWith(prefix+"_",System.StringComparison.Ordinal))
                        key.stringValue="sort_"+newKey+key.stringValue.Substring(prefix.Length);
                }
            }
            RenameSort("stars","element");RenameSort("level","class");
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
            PlacePotionSortInteriors(filter,true);
            ConfigureRosterPanel(filter,RosterPanelLayout.PanelProfile.Awakening);
            return filter;
        }
    }
}
