#if UNITY_EDITOR
using System;
using System.IO;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class DungeonPauseAuthor
    {
        public const string Path="Assets/Game/Modules/BattleScene/Res/Prefab/DungeonPause.prefab";
        const string Common="Assets/Game/Common/Res/";
        public static GameObject Generate()
        {
            T Load<T>(string path)where T:Object=>NameAssetDb.LoadAssetAtPath<T>(path)??throw new InvalidDataException("Missing dungeon pause source: "+path);
            var root=Rect(null,"DungeonPause",Vector2.zero,new Vector2(1920,1080));
            try
            {
                root.anchorMin=Vector2.zero;root.anchorMax=Vector2.one;root.offsetMin=root.offsetMax=Vector2.zero;
                var canvas=root.gameObject.AddComponent<Canvas>();canvas.overrideSorting=true;canvas.sortingOrder=31002;root.gameObject.AddComponent<GraphicRaycaster>();
                var blocker=root.gameObject.AddComponent<Image>();
                // The HUD disappears at 05:05.5. Fit the arch and wall before/after the cut.
                blocker.color=new Color32(23,23,23,175);
                SourceOverlay.Apply(blocker);
                var close=Rect(root,"Close",Vector2.zero,Vector2.zero);close.anchorMin=Vector2.zero;close.anchorMax=Vector2.one;close.offsetMin=close.offsetMax=Vector2.zero;
                var closeImage=close.gameObject.AddComponent<Image>();closeImage.color=Color.clear;
                var closeButton=close.gameObject.AddComponent<GameButton>();closeButton.targetGraphic=closeImage;
                var caption=Text(close,"Caption",new Vector2(0,-500),new Vector2(400,50),25);caption.color=new Color32(180,180,180,255);
                // The original border has transparent source padding; its outer card and
                // inner buttons therefore need separate measured rectangles.
                var card=Rect(root,"Panel",new Vector2(0,4),new Vector2(580,700));var background=card.gameObject.AddComponent<Image>();
                background.sprite=Load<Sprite>(Common+"Textures/Popup/BoxBlackWhite.png");background.type=Image.Type.Sliced;
                var title=Text(card,"Title",new Vector2(0,248),new Vector2(400,60),39);title.fontStyle=FontStyles.Bold;
                var divider=Rect(card,"Divider",new Vector2(0,207),new Vector2(420,10)).gameObject.AddComponent<Image>();
                divider.sprite=Load<Sprite>(Common+"Textures/FeatureNotice/Bar23.png");divider.raycastTarget=false;
                float ruleOpacity=127f/255;divider.color=new Color(1,1,1,QualitySettings.activeColorSpace==ColorSpace.Linear?Mathf.GammaToLinearSpace(ruleOpacity):ruleOpacity);
                GameButton Button(string name,float y,bool red=false)
                {
                    var buttonRoot=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(Common+"Prefab/Styles/Gold/CancelButton.prefab"),card);
                    buttonRoot.name=name;var map=buttonRoot.GetComponent<BindingMap>();var button=map.Require<GameButton>("button");CommonButtonAuthor.ExcludeDefault(button);
                    Place((RectTransform)buttonRoot.transform,new Vector2(0,y),new Vector2(414,101));
                    var text=map.Require<GameText>("label");Place(text.rectTransform,Vector2.zero,new Vector2(400,80));text.fontSize=31;text.fontStyle=FontStyles.Bold;
                    if(red)
                    {
                        var image=(Image)button.targetGraphic;var normal=Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Draft/General/BtnRed.png");
                        image.sprite=normal;var state=button.spriteState;state.pressedSprite=Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Draft/General/BtnRedP.png");
                        state.highlightedSprite=state.selectedSprite=normal;button.spriteState=state;
                    }
                    return button;
                }
                var abandon=Button("Abandon",119,true);var restart=Button("Restart",6);var settings=Button("Settings",-107);var resume=Button("Resume",-220);
                var confirmation=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(Common+"Prefab/SourceConfirmation.prefab"),root);
                confirmation.name="Confirmation";Place((RectTransform)confirmation.transform,Vector2.zero,new Vector2(1920,478));confirmation.SetActive(false);
                var mapRoot=root.gameObject.AddComponent<BindingMap>();var serialized=new SerializedObject(mapRoot);var rows=serialized.FindProperty("entries");
                (string Key,Object Value)[] entries={ ("title",title),("close",closeButton),("abandon",abandon),("restart",restart),("settings",settings),("resume",resume),("confirmation",confirmation.GetComponent<BindingMap>()) };
                rows.arraySize=entries.Length;for(int i=0;i<entries.Length;i++){var row=rows.GetArrayElementAtIndex(i);row.FindPropertyRelative("key").stringValue=entries[i].Key;row.FindPropertyRelative("component").objectReferenceValue=entries[i].Value;}
                serialized.ApplyModifiedPropertiesWithoutUndo();mapRoot.Validate();root.gameObject.SetActive(false);
                foreach(var component in root.GetComponentsInChildren<Component>(true))if(component&&PrefabUtility.IsPartOfPrefabInstance(component))PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                if(!PrefabUtility.SaveAsPrefabAsset(root.gameObject,Path))throw new IOException("Could not save dungeon pause prefab.");
                return Load<GameObject>(Path);
            }
            finally{Object.DestroyImmediate(root.gameObject);}
        }
        static RectTransform Rect(Transform parent,string name,Vector2 position,Vector2 size)
        {var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();rect.SetParent(parent,false);Place(rect,position,size);return rect;}
        static void Place(RectTransform rect,Vector2 position,Vector2 size)
        {rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;rect.anchoredPosition=position;rect.sizeDelta=size;rect.localScale=Vector3.one;}
        static GameText Text(Transform parent,string name,Vector2 position,Vector2 size,int fontSize)
        {var text=Rect(parent,name,position,size).gameObject.AddComponent<GameText>();text.font=NameAssetDb.LoadAssetAtPath<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");text.fontSize=fontSize;text.color=Color.white;text.alignment=TextAlignmentOptions.Center;text.raycastTarget=false;return text;}
    }
}
#endif
