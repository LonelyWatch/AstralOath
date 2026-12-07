using System;
using System.Linq;
using AstralOath.Client.ChannelChat;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase=AstralOath.Editor.NameAssetDb;
using PrefabUtility=AstralOath.Editor.NamePrefabs;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class ChatNoticeBuilder
    {
        public const string Path="Assets/Game/Modules/ChannelChat/Res/Prefab/ChatNotice.prefab";
        const string Art="Assets/Game/Modules/ChannelChat/Res/Stickers";
        [MenuItem("Tools/UI/生成聊天气泡")]
        public static void Generate()
        {
            var root=new GameObject("ChatNotice",typeof(RectTransform),typeof(CanvasGroup));
            try
            {
                var rect=(RectTransform)root.transform;rect.anchorMin=rect.anchorMax=new Vector2(.5f,0);rect.pivot=new Vector2(.5f,1);rect.sizeDelta=new Vector2(600,84);rect.anchoredPosition=new Vector2(0,-6);
                var group=root.GetComponent<CanvasGroup>();group.alpha=0;group.blocksRaycasts=group.interactable=false;
                var surface=QuantityUiBuilder.Box(rect,"Surface",new Vector2(120,-12),new Vector2(600,61.5f));surface.anchorMin=surface.anchorMax=new Vector2(.5f,1);surface.pivot=new Vector2(1,1);
                var bg=surface.gameObject.AddComponent<Image>();bg.sprite=QuantityUiBuilder.Load<Sprite>("Assets/Game/Modules/ChannelChat/Res/Textures/Messages/NoticeSurface.png");bg.type=Image.Type.Sliced;bg.pixelsPerUnitMultiplier=1/1.5f;bg.raycastTarget=false;
                var arrow=QuantityUiBuilder.Box(rect,"Arrow",new Vector2(-1.5f,-20),new Vector2(36,21));arrow.anchorMin=arrow.anchorMax=new Vector2(.5f,1);arrow.pivot=new Vector2(.5f,1);arrow.localScale=new Vector3(1,-1,1);
                var arrowImage=arrow.gameObject.AddComponent<Image>();arrowImage.sprite=QuantityUiBuilder.Load<Sprite>("Assets/Game/Modules/ChannelChat/Res/Textures/Messages/NoticeArrow.png");arrowImage.raycastTarget=false;
                var talk=QuantityUiBuilder.Box(surface,"Talk",new Vector2(10.5f,-27),new Vector2(31,31));talk.anchorMin=talk.anchorMax=new Vector2(0,1);talk.pivot=new Vector2(0,.5f);
                var icon=talk.gameObject.AddComponent<Image>();icon.sprite=QuantityUiBuilder.Load<Sprite>("Assets/Game/Modules/ChannelChat/Res/Textures/Messages/Talk.png");icon.color=new Color32(51,122,195,255);icon.raycastTarget=false;icon.preserveAspect=true;
                var font=QuantityUiBuilder.Load<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
                var sender=Label("Sender",new Color32(51,122,195,255));var body=Label("Body",new Color32(118,94,64,255));
                var stickerRect=QuantityUiBuilder.Box(surface,"Sticker",new Vector2(0,-42),new Vector2(188,165));
                stickerRect.anchorMin=stickerRect.anchorMax=stickerRect.pivot=new Vector2(.5f,1);
                var sticker=stickerRect.gameObject.AddComponent<Image>();sticker.preserveAspect=true;sticker.raycastTarget=false;sticker.gameObject.SetActive(false);
                var stickerArt=QuantityUiBuilder.Box(rect,"StickerArt",Vector2.zero,Vector2.one);
                stickerArt.gameObject.SetActive(false);
                foreach(string path in NameDirs.GetFiles(Art,"*.png").OrderBy(value=>value,StringComparer.Ordinal))
                {
                    var sprite=QuantityUiBuilder.Load<Sprite>(path.Replace('\\','/'));
                    var image=QuantityUiBuilder.Box(stickerArt,sprite.name,Vector2.zero,Vector2.one).gameObject.AddComponent<Image>();
                    image.sprite=sprite;image.raycastTarget=false;
                }
                QuantityUiBuilder.Bind(root,("group",group),("surface",surface),("arrow",arrow),("sender",sender),("body",body),("sticker",sticker),("stickerArt",stickerArt));
                PrefabUtility.SaveAsPrefabAsset(root,Path);UIViewRegistry.ValidatePrefab<ChatNotice>(QuantityUiBuilder.Load<GameObject>(Path));AssetDatabase.SaveAssets();
                GameText Label(string name,Color color)
                {
                    var text=QuantityUiBuilder.Text(surface,name,font,Vector2.zero,new Vector2(240,39),26.13f);text.rectTransform.anchorMin=text.rectTransform.anchorMax=new Vector2(0,1);text.rectTransform.pivot=new Vector2(0,.5f);text.alignment=TextAlignmentOptions.MidlineLeft;text.fontStyle=FontStyles.Bold;text.color=color;text.richText=false;return text;
                }
            }
            finally{Object.DestroyImmediate(root);}
        }
    }
}
