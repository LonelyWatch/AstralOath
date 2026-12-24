using System.IO;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;
using PrefabUtility=global::AstralOath.Editor.NamePrefabs;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string RewardItemPath=Common+"Prefab/RewardItem.prefab";

        // 向领奖或邮件容器嵌入同一物品格。参数 parent 是格子容器，mail 表示是否采用邮件行排版。
        // 返回 BindingMap，调用方据此保留原有点击、长按与内容绑定。
        private static BindingMap NestRewardItem(RectTransform parent,bool mail)
        {
            if(!AssetDatabase.LoadAssetAtPath<GameObject>(RewardItemPath))
            {
                var root=Root("RewardItem");
                root.anchorMin=root.anchorMax=Vector2.one*.5f;
                root.sizeDelta=Vector2.one*168;
                var frame=Paint(Box(root,"Frame",640,303.44f,85.12f,85.12f),Load<Sprite>(SingleRewardRes+"ItemSlot.png"),Color.white);
                frame.preserveAspect=true;
                var icon=Paint(Area(frame.rectTransform,"Icon",0,0,1,1),null,Color.white);
                icon.preserveAspect=true;
                var quantity=Text(root,"Quantity",null,36,0,.6f,1,.22f,Color.white,TextAlignmentOptions.Center);
                quantity.fontSharedMaterial=Load<Material>(Common+"Materials/RewardCount.mat");
                quantity.rectTransform.anchorMin=quantity.rectTransform.anchorMax=Vector2.one*.5f;
                quantity.rectTransform.sizeDelta=new Vector2(168,36.96f);
                quantity.rectTransform.anchoredPosition=new Vector2(0,-35.28f);
                var caption=Text(root,"Caption",null,24,0,.81f,1,.19f,new Color32(166,204,210,255),TextAlignmentOptions.Center);
                caption.fontSharedMaterial=Load<Material>(Common+"Materials/RoundCaption.mat");
                caption.rectTransform.anchorMin=caption.rectTransform.anchorMax=Vector2.one*.5f;
                caption.rectTransform.sizeDelta=new Vector2(168,31.92f);
                caption.rectTransform.anchoredPosition=new Vector2(0,-68.04f);
                Bind(root,("frame",frame),("icon",icon),("quantity",quantity),("caption",caption));
                Save(root.gameObject,RewardItemPath);
            }
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(RewardItemPath),parent);
            var map=instance.GetComponent<BindingMap>();
            if(!mail)return map;
            var tile=(RectTransform)instance.transform;
            tile.SetAsFirstSibling();
            tile.anchoredPosition=new Vector2(0,-2);
            var background=map.Require<Image>("frame").rectTransform;
            background.sizeDelta=Vector2.one*144;
            background.anchoredPosition=Vector2.zero;
            var image=map.Require<Image>("icon").rectTransform;
            image.sizeDelta=Vector2.one*-18;
            var count=map.Require<GameText>("quantity");
            count.rectTransform.anchoredPosition=new Vector2(0,-56);
            count.rectTransform.sizeDelta=new Vector2(141,43);
            count.enableWordWrapping=false;
            count.enableAutoSizing=true;
            count.fontSizeMin=14;
            count.fontSizeMax=36;
            var label=map.Require<GameText>("caption").gameObject;
            label.SetActive(false);
            foreach(var part in new Object[]{tile,background,image,count,count.rectTransform,label})
                PrefabUtility.RecordPrefabInstancePropertyModifications(part);
            return map;
        }

        // 只更新奖励格及关联材质，保留邮件和领奖窗口中独立校准过的节点。无参数，返回 void，保存失败时抛出异常。
        [MenuItem("Tools/游戏主页/更新邮件与领奖物品格")]
        public static void RefreshMailRewardItems()
        {
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            var ink=Load<Material>(Common+"Materials/RewardCount.mat");
            ink.SetFloat("_FaceDilate",ink.GetFloat("_OutlineWidth")+.045f);
            EditorUtility.SetDirty(ink);
            AssetDatabase.SaveAssetIfDirty(ink);
            SetAttendanceItemStyle(Load<Material>(AttendanceFolder+"MerurinClaimLight.mat"));
            foreach(var path in new[]{RewardNoticePath,MailWindowPath})
            {
                var root=PrefabUtility.LoadPrefabContents(path);
                try
                {
                    bool mail=path==MailWindowPath;
                    var owner=root.GetComponent<BindingMap>();
                    if(mail)owner=owner.Require<GameObject>("row").GetComponent<BindingMap>();
                    var old=mail?owner.Require<Image>("icon").transform:owner.Require<BindingMap>("itemTemplate").transform;
                    var existing=old.GetComponentInParent<BindingMap>(true);
                    if(existing&&PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(existing.gameObject)==RewardItemPath)continue;
                    var parent=(RectTransform)old.parent;
                    var previousCount=mail?owner.Require<GameText>("quantity"):null;
                    var item=NestRewardItem(parent,mail);
                    var bindings=new SerializedObject(owner);
                    var entries=bindings.FindProperty("entries");
                    for(int index=0;index<entries.arraySize;index++)
                    {
                        var entry=entries.GetArrayElementAtIndex(index);
                        var value=entry.FindPropertyRelative("component");
                        switch(entry.FindPropertyRelative("key").stringValue)
                        {
                            case "itemTemplate" when !mail:value.objectReferenceValue=item;break;
                            case "icon" when mail:value.objectReferenceValue=item.Require<Image>("icon");break;
                            case "quantity" when mail:value.objectReferenceValue=item.Require<GameText>("quantity");break;
                        }
                    }
                    if(mail)
                    {
                        int next=entries.arraySize;
                        entries.arraySize=next+1;
                        var entry=entries.GetArrayElementAtIndex(next);
                        entry.FindPropertyRelative("key").stringValue="rewardItem";
                        entry.FindPropertyRelative("component").objectReferenceValue=item;
                    }
                    bindings.ApplyModifiedPropertiesWithoutUndo();
                    Object.DestroyImmediate(old.gameObject);
                    if(mail)
                    {
                        Object.DestroyImmediate(previousCount.gameObject);
                        Object.DestroyImmediate(parent.GetComponent<Image>());
                    }
                    owner.Validate();
                    if(!PrefabUtility.SaveAsPrefabAsset(root,path))throw new IOException(path);
                }
                finally{PrefabUtility.UnloadPrefabContents(root);}
            }
        }
    }
}
