using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System.Collections.Generic;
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
        const string TransferKey = "home.heroAction.";

        public static void PrepareTransferArt()
        {
            foreach (var name in new[]{"IconMenuFavorite2","TokenHero1"})
            {
                var path = InventoryTextures + "Growth/" + name + ".png";
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
        }

        // active（Image）为已上锁标记。返回 void，使用成套的实心锁，并在白底的上下留出与收藏星相当的间隙。
        static void SetHeroLockMark(Image active)
        {
            active.sprite = BagArt("cm_icon_etclocked");
            active.rectTransform.localScale = new Vector3(.8f, .8f, 1f);
        }

        // overview（RectTransform）为英雄概览，outer（List<(string Key,Object Target)>）接收控件，i（int）依次为代表、收藏和锁定，
        // art（Sprite）是未选中图。返回 void，选中图与共用白底分层，闭锁使用与开锁配套的留白图。
        static void BuildHeroMark(RectTransform overview, List<(string Key,Object Target)> outer, int i, Sprite art)
        {
            var root = Area(overview,"HeroAction"+i,.075f+i*.057f,.908f,.039f,.065f);
            var button = Button(root,null,Color.clear);
            var back = Paint(Area(root,"Active",.075f,.12f,.85f,.76f),CommonArt("_btn_small_white"),Color.white,sliced:true);
            var glyph = Picture(root,"Symbol",art,.20f,.17f,.60f,.66f,true);
            var active = Picture(root,"ActiveSymbol",i==1?GrowthArt("IconMenuFavorite2"):art,
                .20f,.17f,.60f,.66f,true);
            if(i==2) SetHeroLockMark(active);
            active.color = Color.black;
            active.enabled = back.enabled = false;
            outer.Add(("heroMark"+i,button)); outer.Add(("heroIcon"+i,glyph));
            outer.Add(("heroOn"+i,active)); outer.Add(("heroPlate"+i,back));
        }

        // December 19 recording at 99, 103 and 107 seconds. The occupied cards reuse the
        // same portrait mask and width as the roster. The empty plate remains underneath.
        static void BuildTransferPage(RectTransform stage,List<(string Key,Object Target)> outer)
        {
            var page = Area(stage,"TransferPage",0,0,1,1);
            var keys = new List<(string Key,Object Target)>();
            var ink = new Color32(146,146,146,255);
            TransferListShade(page);
            Picture(page,"Footer",Art("_grow_s"),-.05f,.737f,1.1f,.32f).rectTransform.localScale=new Vector3(1,-1,1);
            StyleTransferTitle(Text(page,"Heading",TransferKey+"title",48,.060f,.122f,.36f,.109f,Color.white,TextAlignmentOptions.MidlineLeft,true));
            Text(page,"Explanation",TransferKey+"desc",25,.326f,.125f,.385f,.109f,ink,TextAlignmentOptions.MidlineRight,true);
            Paint(Area(page,"Rule",.056f,.249f,.659f,.014f),Art("_bar_23"),new Color32(181,145,89,255),sliced:true);
            var empty = Load<Sprite>(Arena+"Res/Textures/Draft/General/HeroBgSlot.png");
            for (int i=0;i<12;i++)
            {
                var slot = Area(page,"Slot"+i,.058f+i%3*.219f,.294f+i/3*.126f,.217f,.112f);
                Picture(slot,"Empty",empty,0,0,1,1);
                keys.Add(("slot"+i,slot));
            }
            Text(page,"ResourceHeading",TransferKey+"preview",28,.058f,.812f,.23f,.049f,new Color32(192,158,109,255));
            for (int i=0;i<5;i++)
            {
                var slot = Area(page,"Reward"+i,0,0,1,1);
                keys.Add(("frame"+i,Paint(slot,null,Color.white)));
                keys.Add(("icon"+i,Picture(slot,"Icon",null,0,0,1,1,true)));
                keys.Add(("count"+i,Text(slot,"Quantity",null,26,0,0,1,1,Color.white,TextAlignmentOptions.Center)));
            }
            var options = Button(Area(page,"Options",0,0,1,1),CommonArt("_btn_small_white"),Color.white);
            Picture((RectTransform)options.transform,"Gear",Load<Sprite>(Arena+"Res/Textures/LobbyControls/IconQuickSetting.png"),
                0,0,1,1,true).color=Color.black;
            PlaceTransferOptions((RectTransform)options.transform);
            keys.Add(("options",options));
            keys.Add(("auto",InventoryAction(page,"Auto",TransferKey+"auto",31,.383f,.866f,.156f,.098f,out _,"Gold")));
            keys.Add(("submit",InventoryAction(page,"Send",InventoryPrefix+"roster_transfer",31,.538f,.866f,.176f,.098f,out _,"Green")));
            AlignTransferCaptions(page);
            var filter = Area(page,"Filter",.326f,.616f,.265f,.235f);
            Paint(filter,null,Color.clear,true);
            Text(filter,"Title",TransferKey+"auto",23,.080f,.064f,.67f,.196f,ink);
            for(int i=0;i<3;++i)
            {
                var option=Action(filter,"Stars"+i,null,28,.075f+i*.201f,.30f,.184f,.268f,out var label,CommonArt("_btn_small_black"),Color.white);
                keys.Add(("stars"+i,option));keys.Add(("grade"+i,label));
            }
            keys.Add(("optionOff",Picture(filter,"Black",CommonArt("_btn_small_black"),0,0,0,0)));
            keys.Add(("optionOn",Picture(filter,"White",CommonArt("_btn_small_white"),0,0,0,0)));
            Paint(Area(filter,"Line",.061f,.619f,.88f,.05f),Art("_bar_23"),Color.white,sliced:true);
            var exclude=Button(Area(filter,"Exclude",.082f,.702f,.85f,.212f),null,Color.clear);
            Picture((RectTransform)exclude.transform,"Checkbox",CommonArt("cm_checkbg"),0,.12f,.096f,.76f,true);
            keys.Add(("check",Picture((RectTransform)exclude.transform,"Mark",CommonArt("cm_checkicon2"),0,.12f,.096f,.76f,true)));
            Text((RectTransform)exclude.transform,"Caption",TransferKey+"exclude",23,.13f,0,.86f,1,ink);
            keys.Add(("exclude",exclude)); keys.Add(("filter",filter.gameObject));
            TransferFilterStyle(filter);
            filter.gameObject.SetActive(false);
            Bind(page,keys.ToArray());
            var transfer=page.GetComponent<BindingMap>();
            PlaceTransferRewards(transfer);
            outer.Add(("transfer",transfer));
            page.gameObject.SetActive(false);
        }

        static void PlaceTransferRewards(BindingMap transfer)
        {
            // At 01:41 the item fills the 63-unit face. The outer 6 px on each
            // side of the 96 px ItembgStuff texture are reserved for shadow.
            const float inset=6f/96f, face=1f-2f*inset;
            for(int i=0;i<5;i++)
            {
                var frame=transfer.Require<Image>("frame"+i);
                frame.preserveAspect=true;
                Place(frame.rectTransform,(69f+69f*i)/1280f,620f/720f,72f/1280f,72f/720f);
                Place(transfer.Require<Image>("icon"+i).rectTransform,inset,inset,face,face);
                Place(transfer.Require<GameText>("count"+i).rectTransform,-5f/72f,52f/72f,82f/72f,23f/72f);
            }
        }

        static void StyleTransferTitle(GameText heading)
        {
            heading.fontSize=48f;
            heading.fontStyle=FontStyles.Bold;
        }

        // The usual list vignette belongs to SelectedHeroDetail. That section is
        // hidden on transfer. Tint its white alpha ramp for the candidate list here.
        static void TransferListShade(RectTransform page)
        {
            var layer=page.Find("CandidateShade");
            var shade=layer ? layer.GetComponent<Image>() :
                Picture(page,"CandidateShade",null,0,0,1,1);
            shade.sprite=SummonArt("_grow_white");
            shade.enabled=true;
            Place(shade.rectTransform,.702f,-.093f,.56f,1.20f);
            shade.transform.SetAsFirstSibling();
            shade.color=new Color32(8,14,23,168);
            SourceOverlay.Apply(shade);
        }

        // At 01:41 the cog occupies 73 px of the 117 px visible white button.
        // IconQuickSetting already includes a transparent gutter on every side.
        static void PlaceTransferOptions(RectTransform options)
        {
            Place(options,.3235f,.8635f,.053f,.094f);
            Place((RectTransform)options.Find("Gear"),.025f,.025f,.95f,.95f);
        }

        static void TransferFilterStyle(RectTransform filter)
        {
            // Keep the 34/37/31 px shadow margins of the existing filter art
            // outside the clickable area, just like PaintFilterPanel.
            var hit=filter.GetComponent<Image>();
            hit.sprite=null;
            hit.color=Color.clear;
            hit.type=Image.Type.Simple;
            hit.canvasRenderer.cullTransparentMesh=false;
            var layer=filter.Find("FilterGradient");
            var gradient=layer ? layer.GetComponent<Image>() :
                Paint(Area(filter,"FilterGradient",0,0,1,1),FilterSprite("filter_main_bg"),Color.white,sliced:true);
            gradient.transform.SetAsFirstSibling();
            gradient.rectTransform.offsetMin=new Vector2(-34,-37)*HomeDesignScale;
            gradient.rectTransform.offsetMax=new Vector2(34,31)*HomeDesignScale;
            gradient.pixelsPerUnitMultiplier=1f/HomeDesignScale;
            SourceOverlay.Apply(gradient);
            var title=filter.Find("Title").GetComponent<GameText>();
            title.fontSize=24f;
            Place(title.rectTransform,.086f,.063f,.67f,.196f);
            for(int i=0;i<3;i++)
            {
                var option=(RectTransform)filter.Find("Stars"+i);
                Place(option,.070f+i*.198f,.285f,.198f,.297f);
                var grade=option.GetComponentInChildren<GameText>(true);
                grade.fontSize=30f;
                grade.fontStyle=FontStyles.Bold;
            }
            var line=filter.Find("Line").GetComponent<Image>();
            Place(line.rectTransform,.067f,.632f,.866f,.042f);
            line.sprite=CommonArt("_bar_2");
            var exclude=filter.Find("Exclude");
            var box=exclude.Find("Checkbox").GetComponent<Image>();
            box.sprite=FilterSprite("easy_setting_checkbg");
            Place(box.rectTransform,.002f,.08f,.103f,.84f);
            Place((RectTransform)exclude.Find("Mark"),.002f,.08f,.103f,.84f);
            var caption=exclude.Find("Caption").GetComponent<GameText>();
            caption.fontSize=25f;
            Place(caption.rectTransform,.114f,0,.88f,1);
            caption.rectTransform.anchoredPosition+=Vector2.up*.2f;
            line.color=new Color(1,1,1,.5f);
            SourceOverlay.Apply(line);
        }

        static void AlignTransferCaptions(RectTransform page)
        {
            void Align(string name,float lift)
            {
                var label=page.Find(name).GetComponent<BindingMap>().Require<GameText>("label");
                LiftCaption(label,lift);
                PrefabUtility.RecordPrefabInstancePropertyModifications(label);
            }
            Align("Auto",1.5f);
            Align("Send",2.5f);
        }

        public static void InstallTransferShade()
        {
            var root=PrefabUtility.LoadPrefabContents(HeroInventoryPrefabPath);
            try
            {
                var map=root.GetComponent<BindingMap>();
                var modal=map.Require<GameObject>("transferPrompt");
                ConfigureTransferShade(modal.GetComponent<Image>());
                var transfer=map.Require<BindingMap>("transfer");
                var page=(RectTransform)transfer.transform;
                PlaceTransferRewards(transfer);
                TransferListShade(page);
                PlaceTransferOptions((RectTransform)transfer.Require<GameButton>("options").transform);
                TransferFilterStyle((RectTransform)transfer.Require<GameObject>("filter").transform);
                StyleTransferTitle(page.Find("Heading").GetComponent<GameText>());
                page.Find("Explanation").GetComponent<GameText>().color=new Color32(146,146,146,255);
                void FitButton(string name,float x,float width)
                {
                    var rect=(RectTransform)page.Find(name);
                    Place(rect,x,.866f,width,.098f);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
                }
                FitButton("Auto",.383f,.156f);
                FitButton("Send",.538f,.176f);
                AlignTransferCaptions(page);
                var question=(RectTransform)map.Require<BindingMap>("transferQuestion").transform;
                Place(question,0,.275f,1,.45f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(question);
                if(!PrefabUtility.SaveAsPrefabAsset(root,HeroInventoryPrefabPath))throw new System.IO.IOException(HeroInventoryPrefabPath);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }

        static void ConfigureTransferShade(Image shade)
        {
            // The Dec 19 recording at 105s leaves the white back arrow at RGB 36.
            // Author display coverage once. SourceOverlay handles the active color space.
            shade.color=new Color32(0,0,0,219);
            SourceOverlay.Apply(shade);
        }

        static void BuildTransferPrompt(RectTransform root,List<(string Key,Object Target)> outer)
        {
            var modal = Area(root,"TransferPrompt",0,0,1,1);
            ConfigureTransferShade(Paint(modal,null,Color.black,true));
            var prompt = SourceConfirmation(modal,"Question",0,.275f,1,.45f);
            outer.Add(("transferPrompt",modal.gameObject));
            outer.Add(("transferQuestion",prompt));
            modal.gameObject.SetActive(false);
            var toast=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(ToastPath),root);
            toast.SetActive(false);
            Place((RectTransform)toast.transform,0,0,1,1);
            PrefabUtility.RecordPrefabInstancePropertyModifications(toast);
            PrefabUtility.RecordPrefabInstancePropertyModifications(toast.transform);
            outer.Add(("heroToast",toast));
        }
    }
}
