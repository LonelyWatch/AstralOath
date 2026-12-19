using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using AstralOath.Client.Common;
using AstralOath.Client.FoundationDemo;
using TMPro;
using UnityEditor;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string FeatureNoticePath=Common+"Prefab/FeatureNotice.prefab";
        public static void GenerateFeatureNotice()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            BuildFeatureNoticeAssets();
            AssetDatabase.SaveAssets();
        }

        private static void ApplyNoticeBackdrop(GameButton dismiss, UnityEngine.UI.Image dim)
        {
            var image=(UnityEngine.UI.Image)dismiss.targetGraphic;
            // Keep the texture's corner falloff without lifting the black parts of the page.
            dim.color = new Color32(114,114,114,255);
            image.color=new Color32(0,0,0,213);
            SourceOverlay.Apply(image);
        }

        public static void UpdateNoticeBackdrop()
        {
            var root=PrefabUtility.LoadPrefabContents(FeatureNoticePath);
            try
            {
                var map = root.GetComponent<BindingMap>();
                ApplyNoticeBackdrop(map.Require<GameButton>("dismiss"),map.Require<UnityEngine.UI.Image>("dim"));
                if(!PrefabUtility.SaveAsPrefabAsset(root,FeatureNoticePath))throw new System.IO.IOException(FeatureNoticePath);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }

        // Separate body inside the shared full-screen notice so ordinary messages
        // keep their own text layout, opacity and input behaviour.
        public static void InstallRankCap()
        {
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            var root=PrefabUtility.LoadPrefabContents(FeatureNoticePath);
            try
            {
                var map=root.GetComponent<BindingMap>();
                var obj=new SerializedObject(map);
                var entries=obj.FindProperty("entries");
                BindingMap existing=null;
                for(int i=0;i<entries.arraySize;i++)
                {
                    var row=entries.GetArrayElementAtIndex(i);
                    if(row.FindPropertyRelative("key").stringValue!="rankCap")continue;
                    existing=(BindingMap)row.FindPropertyRelative("component").objectReferenceValue;
                    break;
                }
                var cap=BuildRankCap((RectTransform)root.transform,existing);
                if(!existing)
                {
                    int next=entries.arraySize++;
                    var slot=entries.GetArrayElementAtIndex(next);
                    slot.FindPropertyRelative("key").stringValue="rankCap";
                    slot.FindPropertyRelative("component").objectReferenceValue=cap;
                    obj.ApplyModifiedPropertiesWithoutUndo();
                }
                map.Validate();
                if(!PrefabUtility.SaveAsPrefabAsset(root,FeatureNoticePath))throw new System.IO.IOException(FeatureNoticePath);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }

        private static BindingMap BuildRankCap(RectTransform root,BindingMap existing=null)
        {
            // 1280x720 recording at 10:05. Anchor the ornaments to the centre at all aspect ratios.
            var frame=existing?(RectTransform)existing.transform:Area(root,"Rank cap",0,0,1,0);
            frame.anchorMin=new Vector2(0,.5f);frame.anchorMax=new Vector2(1,.5f);
            frame.sizeDelta=new Vector2(0,366*HomeDesignScale);
            frame.anchoredPosition=new Vector2(0,15*HomeDesignScale);
            const string panels="Assets/Game/Modules/Summon/Res/Textures/Panels/";
            var panel=existing?frame.GetComponent<Image>():Paint(frame,Load<Sprite>(ResultBannerArt.SpritePath),Color.white,sliced:true);
            ResultBannerArt.Apply(panel);
            panel.color=new Color32(237,244,249,255);
            void Position(RectTransform rect,float x,float y,float width,float height)
            {
                rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                rect.sizeDelta=new Vector2(width,height)*HomeDesignScale;
                rect.anchoredPosition=new Vector2(x-640,y-183)*HomeDesignScale;
            }
            GameText Caption(string name,float x,float y,float w,float size,Color ink,TextAlignmentOptions align=TextAlignmentOptions.Center)
            {
                var text=existing?frame.Find(name).GetComponent<GameText>():Text(frame,name,null,size*HomeDesignScale,0,0,1,1,ink,align,true);
                text.color=ink;
                text.alignment=align;
                text.fontSize=size*HomeDesignScale;
                text.richText=false;
                Position(text.rectTransform,x,y,w,60);
                return text;
            }
            Image Ornament(string name,string path,float y,float width,float height,Color color,bool rule=false)
            {
                var rect=existing?(RectTransform)frame.Find(name):Area(frame,name,0,0,1,1);
                Position(rect,640,y,width,height);
                var image=existing?rect.GetComponent<Image>():Paint(rect,Load<Sprite>(path+".png"),color,sliced:rule);
                image.color=color;
                image.pixelsPerUnitMultiplier=1f/HomeDesignScale;
                return image;
            }
            var grey=new Color32(180,180,180,255);
            var subdued=new Color32(255,255,255,40);
            const string trim=Common+"Textures/FeatureNotice/";
            var title=Caption("Title",646,319,950,31,Color.white);
            title.fontStyle=FontStyles.Bold;
            Ornament("Upper",trim+"Bar23",278,640,12,new Color32(255,255,255,250),true);
            var copy=Caption("Description",646,241.5f,980,20,grey);
            var before=Caption("Previous",488,161,200,40,grey,TextAlignmentOptions.MidlineRight);
            var arrow=Ornament("Increase",panels+"CmIconEtcarrow2",160,12,19.2f,new Color32(255,120,0,255));
            var after=Caption("Current",792,161,200,40,Color.white,TextAlignmentOptions.MidlineLeft);
            var digits=Load<TMP_FontAsset>(Common+"Fonts/DinmedNumbers.asset");
            before.font=after.font=digits;
            before.fontSharedMaterial=after.fontSharedMaterial=digits.material;
            before.characterSpacing=after.characterSpacing=-1.7f;
            Ornament("Lower",trim+"Bar2",95,640,10,new Color32(255,255,255,220),true);
            var hint=Caption("Close",640,64,900,20,subdued);
            Ornament("Down",trim+"CmIconEtcarrow",33.5f,22.5f,15,new Color32(255,255,255,196));
            if(!existing)Bind(frame,("title",title),("copy",copy),("before",before),("after",after),("arrow",arrow),("close",hint));
            frame.gameObject.SetActive(false);
            return frame.GetComponent<BindingMap>();
        }

        private static void BuildFeatureNoticeAssets()
        {
            var root=Root("FeatureNotice");
            root.gameObject.AddComponent<CanvasGroup>();
            // Full-screen dismissal is intentional: the source says click to close,
            // unlike the two-second non-modal GameToast.
            // The darkened header reads 36/255 beneath this banner (09:35).
            // The dim texture on top already contributes part of that coverage.
            var dismiss=Button(Area(root,"Dismiss",0,0,1,1),null,Color.black);
            var dim=Paint(Area(root,"Source dim",0,0,1,1),
                Load<Sprite>(Common+"Textures/FeatureNotice/_dim.png"),Color.white,sliced:true);
            dim.pixelsPerUnitMultiplier=1f/HomeDesignScale;
            ApplyNoticeBackdrop(dismiss,dim);
            var frame=Area(root,"Source banner",0,0,1,0);
            frame.anchorMin=new Vector2(0,.5f);frame.anchorMax=new Vector2(1,.5f);
            // Runtime steady frame is390 native units high, after the CSB's380
            // initial size. Positions below are measured against61.5s at equal height.
            frame.sizeDelta=new Vector2(0,390*HomeDesignScale);frame.anchoredPosition=Vector2.zero;
            var surface=Paint(frame,Load<Sprite>(Common+"Textures/FeatureNotice/renew_popup_bg_2.png"),
                Color.white,sliced:true);surface.pixelsPerUnitMultiplier=1f/HomeDesignScale;
            GameText NoticeText(string name,float size,float height,float centerY,Color ink)
            {
                var text=Text(frame,name,null,size,.12f,0,.76f,0,ink,TextAlignmentOptions.Center,true);
                var rect=text.rectTransform;rect.anchorMin=new Vector2(.12f,.5f);rect.anchorMax=new Vector2(.88f,.5f);
                rect.pivot=Vector2.one*.5f;rect.sizeDelta=new Vector2(0,height);rect.anchoredPosition=new Vector2(0,centerY);
                return text;
            }
            var title=NoticeText("Title",50*.63f*HomeDesignScale,76,214.2f,Color.white);
            var message=NoticeText("Message",24*.82f*HomeDesignScale,136,0,new Color32(180,180,180,255));
            // The source closes over the blue gradient. Preserve its measured blue-grey
            // ink instead of the old opaque neutral136 grey (reference core150/162/180).
            var close=NoticeText("Click to close",24*.84f*HomeDesignScale,54,-178.5f,new Color32(150,162,180,255));
            title.richText=message.richText=close.richText=false;
            UnityEngine.UI.Image Rule(string name,string sprite,float width,float height,float centerY)
            {
                var rect=Area(frame,name,.5f,.5f,0,0);
                rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                rect.sizeDelta=new Vector2(width,height)*HomeDesignScale;rect.anchoredPosition=new Vector2(0,centerY);
                var rule=Paint(rect,Load<Sprite>(Common+"Textures/FeatureNotice/"+sprite+".png"),Color.white,sliced:true);
                rule.pixelsPerUnitMultiplier=1f/HomeDesignScale;return rule;
            }
            var upper=Rule("Source upper ornament","_bar_23",640,12,154.8f);
            var lower=Rule("Source lower ornament","_bar_2",637,10,-129.6f);
            var arrowRect=Area(frame,"Close arrow",.5f,.5f,0,0);
            arrowRect.anchorMin=arrowRect.anchorMax=arrowRect.pivot=Vector2.one*.5f;
            arrowRect.anchoredPosition=new Vector2(0,-225);
            arrowRect.sizeDelta=new Vector2(18,12)*1.25f*HomeDesignScale;
            var arrow=Paint(arrowRect,Load<Sprite>(Common+"Textures/FeatureNotice/cm_icon_etcarrow.png"),Color.white);
            Bind(root,("rankCap",BuildRankCap(root)),("dismiss",dismiss),("surface",surface),("dim",dim),("upperRule",upper),("lowerRule",lower),
                ("title",title),("message",message),("closeLabel",close),("arrow",arrow));
            BannerAnchorAuthor.ConfigureNotice(root.GetComponent<BindingMap>());
            Save(root.gameObject,FeatureNoticePath);
            UIViewRegistry.ValidatePrefab<FeatureNotice>(Load<GameObject>(FeatureNoticePath));
        }
    }
}
