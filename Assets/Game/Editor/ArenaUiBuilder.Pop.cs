using PrefabUtility=global::AstralOath.Editor.NamePrefabs;
using System.Collections.Generic;
using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        public const string RewardNoticePath=Common+"Prefab/RewardNotice.prefab";
        public static void GenerateRewardNotice()
        {
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            SourceTextVariants();
            var titleInk=FontOutlinePreset(Common+"Materials/RewardTitle.mat",font,Color.white,.18f);
            var bodyInk=Load<Material>(Common+"Materials/RoundCaption.mat");
            var countInk=RewardTextInk("RewardCount");
            var closeInk=RewardTextInk("MailClose");
            var root=Root("RewardNotice");
            var keys=new List<(string Key,Object Target)>();
            var audio=root.gameObject.AddComponent<AudioSource>();audio.playOnAwake=false;audio.spatialBlend=0;
            var dismiss=Button(Area(root,"Dismiss",0,0,1,1),null,new Color32(0,0,0,127));
            dismiss.transition=Selectable.Transition.None;
            SourceOverlay.Apply((Image)dismiss.targetGraphic);
            var banner=Area(root,"Banner",0,.5f,1,0);
            banner.anchorMin=new Vector2(0,.5f);banner.anchorMax=new Vector2(1,.5f);banner.pivot=Vector2.one*.5f;
            banner.sizeDelta=new Vector2(0,580*HomeDesignScale);banner.anchoredPosition=new Vector2(0,-HomeDesignScale);
            var plate=Paint(banner,Load<Sprite>(Common+"RewardNotice/RewardBanner.png"),Color.white,sliced:true);
            ResultBannerArt.Apply(plate);
            keys.Add(("audio",audio));keys.Add(("dismiss",dismiss));keys.Add(("banner",plate));
            Label("title",31,533,74,Color.white);
            Label("message",19.92f,453,83,new Color32(180,180,180,255));
            RuleAt("UpperRule","_bar_23",492,640,12,127);
            RuleAt("LowerRule","_bar_2",96,640,10,51);
            Label("closeLabel",20.16f,66,30,new Color32(255,255,255,102));
            var arrow=Paint(Box(banner,"CloseArrow",640,32,22.5f,15),
                Load<Sprite>(Common+"Textures/FeatureNotice/cm_icon_etcarrow.png"),new Color32(255,255,255,102));
            var avatarGroup=Area(banner,"AvatarGroup",0,0,1,1);keys.Add(("avatarGroup",avatarGroup.gameObject));
            var avatar=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(Common+"Prefab/HeroAvatar.prefab"),avatarGroup);
            var avatarRect=(RectTransform)avatar.transform;avatarRect.anchorMin=avatarRect.anchorMax=Vector2.one*.5f;
            avatarRect.sizeDelta=new Vector2(84,84)*HomeDesignScale;avatarRect.anchoredPosition=new Vector2(0,(330-290)*HomeDesignScale);
            keys.Add(("avatar",avatar.GetComponent<BindingMap>()));
            Label("avatarTop",17.28f,398,28,new Color32(166,204,210,255),avatarGroup);
            var tag=Paint(Box(avatarGroup,"AvatarTag",640,274,86.4f,30.6f),CommonArt("_btn_small_white"),Color.white,sliced:true);
            keys.Add(("avatarTag",tag.gameObject));
            tag.pixelsPerUnitMultiplier=1/HomeDesignScale;
            var tagLabel=Text(tag.rectTransform,"Caption",null,18*HomeDesignScale,0,0,1,1,Color.black,TextAlignmentOptions.Center);
            keys.Add(("avatarCaption",tagLabel));
            Label("usage",18.24f,249,28,Color.white,avatarGroup);
            var single=Area(banner,"SingleItem",0,0,1,1);keys.Add(("singleItem",single.gameObject));
            var item=Paint(Box(single,"ItemBackground",582,174,72,72),Load<Sprite>(SingleRewardRes+"ItemSlot.png"),Color.white);
            var icon=Paint(Area(item.rectTransform,"ItemIcon",0,0,1,1),null,Color.white);icon.preserveAspect=true;
            keys.Add(("itemBackground",item));keys.Add(("itemIcon",icon));
            var quantity=Text(Box(single,"Quantity",582,134.79f,110,30),"Text",null,20.64f*HomeDesignScale,0,0,1,1,Color.white,TextAlignmentOptions.Center);
            quantity.fontSharedMaterial=countInk;
            keys.Add(("quantity",quantity));
            var caption=Text(Box(single,"ItemCaption",485,177,130,70),"Text",null,19.92f*HomeDesignScale,0,0,1,1,
                new Color32(166,204,210,255),TextAlignmentOptions.MidlineRight,true);keys.Add(("itemCaption",caption));
            caption.fontSharedMaterial=bodyInk;
            var progressCaption=Text(Box(single,"ProgressCaption",740,187,180,65),"Text",null,19.92f*HomeDesignScale,0,0,1,1,
                new Color32(180,180,180,255),TextAlignmentOptions.MidlineLeft,true);keys.Add(("progressCaption",progressCaption));
            progressCaption.fontSharedMaterial=bodyInk;
            var progress=Text(Box(single,"Progress",740,134.79f,180,30),"Text",null,20.64f*HomeDesignScale,0,0,1,1,
                new Color32(136,200,0,255),TextAlignmentOptions.MidlineLeft);keys.Add(("progress",progress));
            progress.fontSharedMaterial=bodyInk;
            var gridRoot=Box(banner,"ItemsViewport",640,290,520,280);keys.Add(("gridRoot",gridRoot.gameObject));
            var scroll=gridRoot.gameObject.AddComponent<ScrollRect>();scroll.horizontal=false;scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=45*HomeDesignScale;
            gridRoot.gameObject.AddComponent<RectMask2D>();
            Paint(gridRoot,null,Color.clear,true).canvasRenderer.cullTransparentMesh=false;
            var gridDismiss=gridRoot.gameObject.AddComponent<GameButton>();
            gridDismiss.targetGraphic=gridRoot.GetComponent<Image>();gridDismiss.transition=Selectable.Transition.None;
            keys.Add(("gridDismiss",gridDismiss));
            var grid=Area(gridRoot,"ItemGrid",0,0,1,0);grid.pivot=new Vector2(.5f,1);keys.Add(("grid",grid));
            scroll.viewport=gridRoot;scroll.content=grid;
            var layout=grid.gameObject.AddComponent<GridLayoutGroup>();layout.cellSize=new Vector2(112,112)*HomeDesignScale;
            layout.spacing=new Vector2(18,24)*HomeDesignScale;layout.constraint=GridLayoutGroup.Constraint.FixedColumnCount;layout.constraintCount=3;
            layout.childAlignment=TextAnchor.MiddleCenter;
            grid.gameObject.AddComponent<LayoutElement>().minHeight=280*HomeDesignScale;
            grid.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            var templates=Area(root,"Templates",0,0,0,0);
            var template=Box(templates,"ItemTemplate",0,0,112,112);
            var tile=Paint(Area(template,"Frame",.12f,0,.76f,.76f),Load<Sprite>(SingleRewardRes+"ItemSlot.png"),Color.white);
            var tileIcon=Paint(Area(tile.rectTransform,"Icon",0,0,1,1),null,Color.white);tileIcon.preserveAspect=true;
            var count=Text(template,"Quantity",null,24*HomeDesignScale,0,.6f,1,.22f,Color.white,TextAlignmentOptions.Center);
            var name=Text(template,"Caption",null,16*HomeDesignScale,0,.81f,1,.19f,new Color32(166,204,210,255),TextAlignmentOptions.Center);
            count.fontSharedMaterial=countInk;name.fontSharedMaterial=bodyInk;
            Bind(template,("frame",tile),("icon",tileIcon),("quantity",count),("caption",name));
            keys.Add(("itemTemplate",template.GetComponent<BindingMap>()));templates.gameObject.SetActive(false);
            Bind(root,keys.ToArray());
            var panel = root.GetComponent<BindingMap>();
            ConfigureItemFrames(panel);
            CommonMiniAuthor.ConfigureReward(panel);
            Save(root.gameObject,RewardNoticePath);

            void Label(string key,float size,float centerY,float height,Color color,RectTransform parent=null)
            {
                var text=Text(Box(parent?parent:banner,key,640,centerY,1000,height),"Text",null,size*HomeDesignScale,
                    0,0,1,1,color,TextAlignmentOptions.Center,true);text.richText=false;keys.Add((key,text));
                text.fontSharedMaterial=key=="title"?titleInk:key=="closeLabel"?closeInk:bodyInk;
            }
            void RuleAt(string name,string sprite,float y,float width,float height,byte opacity)
            {
                var image=Paint(Box(banner,name,640,y,width,height),Load<Sprite>(Common+"Textures/FeatureNotice/"+sprite+".png"),
                    new Color32(255,255,255,opacity),sliced:true);image.pixelsPerUnitMultiplier=1/HomeDesignScale;
                ResultBannerArt.Rule(image,opacity);
            }
        }

        private static Material RewardTextInk(string name)
        {
            // msgbox_rewards.csb: regular white daum.ttf, RGB26 external 1px
            // outline, no shadow. TMP's centered outline otherwise consumes
            // the white face. Equal dilation preserves its original threshold;
            // keep the existing material-space width separate from source px.
            const float width=.18f;
            var ink=FontOutlinePreset(Common+"Materials/"+name+".mat",font,
                new Color32(26,26,26,255),width,width);
            ink.SetColor(ShaderUtilities.ID_FaceColor,Color.white);
            ink.DisableKeyword("UNDERLAY_ON");
            ink.DisableKeyword("UNDERLAY_INNER");
            UnityEditor.EditorUtility.SetDirty(ink);
            return ink;
        }

        static RectTransform Box(RectTransform parent,string name,float x,float y,float width,float height)
        {
            var rect=Area(parent,name,0,0,0,0);rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
            rect.sizeDelta=new Vector2(width,height)*HomeDesignScale;
            rect.anchoredPosition=new Vector2(x-640,y-290)*HomeDesignScale;return rect;
        }
    }
}
