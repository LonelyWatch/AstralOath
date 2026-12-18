using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    public static class InfoModalAuthor
    {
        public const string Path="Assets/Game/Common/Res/Prefab/InfoModal.prefab";
        const string Common="Assets/Game/Common/Res/";
        public static BindingMap Nest(RectTransform parent,string name,Vector2 size)
        {
            Ensure();var root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Path),parent);root.name=name;
            var rect=(RectTransform)root.transform;Fill(rect);var map=root.GetComponent<BindingMap>();
            map.Require<RectTransform>("panel").sizeDelta=size;root.SetActive(false);return map;
        }
        static void ApplyBackdrop(Image image)
        {
            // Boss guide, 14:16.6. Keep the panel opaque and shade only the scene.
            image.color=new Color32(23,23,23,200);
            SourceOverlay.Apply(image);
        }

        public static void UpdateBackdrop()
        {
            var root=PrefabUtility.LoadPrefabContents(Path);
            try
            {
                ApplyBackdrop(root.GetComponent<Image>());
                if(!PrefabUtility.SaveAsPrefabAsset(root,Path))throw new System.IO.IOException(Path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }

        static void Ensure()
        {
            if(AssetDatabase.LoadAssetAtPath<GameObject>(Path))return;
            var root=new GameObject("InfoModal",typeof(RectTransform));Fill((RectTransform)root.transform);
            try
            {
                var dim=root.AddComponent<Image>();ApplyBackdrop(dim);var close=root.AddComponent<GameButton>();close.targetGraphic=dim;close.transition=Selectable.Transition.None;
                var panel=Box((RectTransform)root.transform,"Panel",Vector2.zero,new Vector2(1200,900));
                var bg=panel.gameObject.AddComponent<Image>();bg.sprite=Load<Sprite>("Textures/Formation/Controls/RenewPopupBgAlpha.png");bg.type=Image.Type.Sliced;bg.pixelsPerUnitMultiplier=1f/1.5f;bg.raycastTarget=true;
                var title=Text(panel,"Title",new Vector2(0,-60),new Vector2(-100,65),40);title.rectTransform.anchorMin=title.rectTransform.anchorMax=new Vector2(.5f,1);title.rectTransform.sizeDelta=new Vector2(1000,65);
                var line=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>("Prefab/PopupRule.prefab"),panel);line.name="TitleRule";var rule=(RectTransform)line.transform;rule.anchorMin=new Vector2(0,1);rule.anchorMax=new Vector2(1,1);rule.anchoredPosition=new Vector2(0,-105);rule.sizeDelta=new Vector2(-90,12);
                var content=Box(panel,"Content",Vector2.zero,Vector2.zero);Fill(content);content.offsetMin=new Vector2(45,50);content.offsetMax=new Vector2(-45,-130);
                var hint=Text((RectTransform)root.transform,"CloseHint",new Vector2(0,25),new Vector2(700,48),28);hint.rectTransform.anchorMin=hint.rectTransform.anchorMax=new Vector2(.5f,0);
                Bind(root,("close",close),("panel",panel),("content",content),("title",title),("closeHint",hint));
                PrefabUtility.SaveAsPrefabAsset(root,Path);
            }
            finally{Object.DestroyImmediate(root);}
        }
        static T Load<T>(string suffix)where T:Object=>AssetDatabase.LoadAssetAtPath<T>(Common+suffix)??throw new InvalidOperationException("Missing common modal asset "+suffix);
        static RectTransform Box(RectTransform p,string n,Vector2 at,Vector2 size){var r=(RectTransform)new GameObject(n,typeof(RectTransform)).transform;r.SetParent(p,false);r.anchorMin=r.anchorMax=r.pivot=Vector2.one*.5f;r.anchoredPosition=at;r.sizeDelta=size;return r;}
        static GameText Text(RectTransform p,string n,Vector2 at,Vector2 size,int fs){var t=Box(p,n,at,size).gameObject.AddComponent<GameText>();t.font=Load<TMP_FontAsset>("Fonts/EpicSeven.asset");t.fontSize=fs;t.color=Color.white;t.alignment=TextAlignmentOptions.Center;t.raycastTarget=false;return t;}
        static void Fill(RectTransform r){r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;}
        static void Bind(GameObject go,params(string Key,Object Value)[] list){var map=go.AddComponent<BindingMap>();var so=new SerializedObject(map);var a=so.FindProperty("entries");a.arraySize=list.Length;for(int i=0;i<list.Length;i++){a.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue=list[i].Key;a.GetArrayElementAtIndex(i).FindPropertyRelative("component").objectReferenceValue=list[i].Value;}so.ApplyModifiedPropertiesWithoutUndo();}
    }
}
