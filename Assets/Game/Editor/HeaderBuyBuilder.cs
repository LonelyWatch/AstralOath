using System;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using PrefabUtility=AstralOath.Editor.NamePrefabs;

namespace AstralOath.Editor
{
    public static class HeaderBuyBuilder
    {
        const string Path="Assets/Game/Common/Res/Prefab/TopBarToken.prefab";
        public static void Upgrade()
        {
            var root=PrefabUtility.LoadPrefabContents(Path);
            try{Configure(root);PrefabUtility.SaveAsPrefabAsset(root,Path);}
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }
        public static void Configure(GameObject root)
        {
            var image=root.GetComponent<Image>()??root.AddComponent<Image>();image.color=Color.clear;image.raycastTarget=true;image.canvasRenderer.cullTransparentMesh=false;
            var button=root.GetComponent<GameButton>()??root.AddComponent<GameButton>();button.targetGraphic=image;button.transition=Selectable.Transition.None;button.KeepBrightnessOnPress=true;
            var map=root.GetComponent<BindingMap>();var data=new SerializedObject(map);var entries=data.FindProperty("entries");
            int index=-1;for(int i=0;i<entries.arraySize;i++)if(entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue=="button"){index=i;break;}
            if(index<0){index=entries.arraySize;entries.arraySize++;}
            var entry=entries.GetArrayElementAtIndex(index);entry.FindPropertyRelative("key").stringValue="button";entry.FindPropertyRelative("component").objectReferenceValue=button;data.ApplyModifiedPropertiesWithoutUndo();map.Validate();
        }
    }
}
