using Directory = global::AstralOath.Editor.NameDirs;
using File = global::AstralOath.Editor.NameFiles;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Mail;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        public const string SingleItemRewardPath="Assets/Game/Common/Res/Prefab/SingleItemReward.prefab";
        private const string SingleRewardRes="Assets/Game/Common/Res/SingleItemReward/";
        // 无参数，返回 void。生成通用单件奖励，图层从底板、边光、星点到物品格和文字，所有入口共用同一布局。
        public static void BuildSingleItemRewardAssets()
        {
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            var source=JObject.Parse(File.ReadAllText(SingleRewardRes+"source-particles.json"));
            var root=Root("SingleItemReward");root.anchorMin=root.anchorMax=new Vector2(.5f,1);root.pivot=Vector2.one*.5f;root.sizeDelta=new Vector2(1024,256);root.anchoredPosition=new Vector2(0,-164);
            root.gameObject.AddComponent<CanvasGroup>().blocksRaycasts=false;
            var effect=Picture(root,"Original64 frame blue base",Load<Sprite>(SingleRewardRes+"SingleRewardFrames.png"),0,0,1,1);effect.material=Load<Material>(Common+"Materials/UiTouchPulse.mat");effect.raycastTarget=false;
            effect.rectTransform.sizeDelta=new Vector2(-20,-5);
            effect.rectTransform.anchoredPosition=new Vector2(0,-7);
            var star=Load<Sprite>(SingleRewardRes+"ZodiacStar.png");
            // 该底板明度远高于普通领奖页，单独设置线性色彩空间下的增量，避免影响其他页面。
            const string path=SingleRewardRes+"RewardSpark.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material)
            {
                material=new Material(Load<Material>(Common+"Materials/SourceAdditive.mat"));
                AssetDatabase.CreateAsset(material,path);
            }
            material.SetFloat("_BackdropGamma",.35f);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            var edges=Area(root,"EdgeLights",0,0,1,1).gameObject.AddComponent<CanvasGroup>();
            edges.blocksRaycasts=false;
            foreach(int side in new[]{1,-1})
            {
                var line=Area((RectTransform)edges.transform,side>0?"TopRim":"BottomRim",.5f,.5f,0,0);
                line.anchoredPosition=new Vector2(0,8+side*82);
                for(int j=0;j<5;j++)
                {
                    var light=Picture(line,(side>0?"TopSpark":"BottomSpark")+j,star,.5f,.5f,0,0);
                    light.material=material;
                    light.raycastTarget=false;
                    light.color=j==0?new Color32(85,232,255,190):new Color32(248,255,255,216);
                    light.rectTransform.anchoredPosition=new Vector2(j<2?0:(j-3)*18,0);
                    light.rectTransform.sizeDelta=j==0?new Vector2(1060,44):j==1?new Vector2(850,8):
                        Vector2.one*(j==3?45:25);
                }
            }
            var particles=Area(root,"Original burst particles",0,0,0,0);particles.anchorMin=particles.anchorMax=particles.pivot=Vector2.one*.5f;
            particles.anchoredPosition=new Vector2(0,(float)source["sourceY"]*(float)source["sourceToDesignScale"]);
            int capacity=((JArray)source["emitters"]).Sum(e=>(int)e["maxParticles"]);
            for(int i=0;i<capacity;i++)
            {
                var rect=Area(particles,"Source star "+i,0,0,0,0);rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                var image=Paint(rect,star,Color.white);image.material=material;image.raycastTarget=false;image.enabled=false;
            }

            var item=NestRewardItem(root,true);
            var tile=(RectTransform)item.transform;
            tile.SetAsLastSibling();
            tile.anchoredPosition=new Vector2(-90,8);
            var icon=item.Require<Image>("icon");
            var quantity=item.Require<GameText>("quantity");
            quantity.richText=false;
            quantity.rectTransform.anchoredPosition=new Vector2(0,-53);
            foreach(var part in new Object[]{tile,quantity,quantity.rectTransform})
                PrefabUtility.RecordPrefabInstancePropertyModifications(part);

            var kind=Text(root,"Kind",null,28,.5f,.5f,0,0,Mist);
            var text=Text(root,"Text",null,35,.5f,.5f,0,0);
            var ink=Load<Material>(Common+"Materials/RewardCount.mat");
            foreach(var label in new[]{kind,text})
            {
                label.richText=false;
                label.fontSharedMaterial=ink;
                label.enableAutoSizing=true;
                label.fontSizeMin=20;
                label.fontSizeMax=label==kind?28:35;
                var rect=label.rectTransform;
                rect.pivot=new Vector2(0,.5f);
                rect.anchoredPosition=new Vector2(-7,label==kind?29:-10);
                rect.sizeDelta=new Vector2(387,label==kind?38:46);
            }
            Bind(root,("effect",effect),("edges",edges),("item",item),("icon",icon),("quantity",quantity),
                ("kind",kind),("text",text),("particles",particles));
            ConfigureItemFrames(root.GetComponent<BindingMap>());
            CommonMiniAuthor.ConfigureSingle(root.GetComponent<BindingMap>());
            Directory.CreateDirectory(Path.GetDirectoryName(SingleItemRewardPath));Save(root.gameObject,SingleItemRewardPath);
            UIViewRegistry.ValidatePrefab<SingleItemReward>(Load<GameObject>(SingleItemRewardPath));
            AssetDatabase.SaveAssets();
        }

        // 无参数，返回 void。单独更新顶部奖励时同步邮件预制中跨两层嵌套的绑定，保留邮件窗口的其他配置。
        [MenuItem("Tools/游戏主页/更新顶部单件奖励")]
        public static void RefreshSingleReward()
        {
            BuildSingleItemRewardAssets();
            var mail=PrefabUtility.LoadPrefabContents(MailWindowPath);
            try
            {
                var owner=mail.GetComponent<BindingMap>();
                var original=Load<GameObject>(SingleItemRewardPath).GetComponent<BindingMap>();
                var single=mail.GetComponentsInChildren<BindingMap>(true).Single(map=>
                    PrefabUtility.GetCorrespondingObjectFromOriginalSource(map)==original);
                var bindings=new SerializedObject(owner);
                var entries=bindings.FindProperty("entries");
                for(int index=0;index<entries.arraySize;index++)
                {
                    var entry=entries.GetArrayElementAtIndex(index);
                    var value=entry.FindPropertyRelative("component");
                    switch(entry.FindPropertyRelative("key").stringValue)
                    {
                        case "singleIcon":value.objectReferenceValue=single.Require<Image>("icon");break;
                        case "singleQuantity":value.objectReferenceValue=single.Require<GameText>("quantity");break;
                    }
                }
                bindings.ApplyModifiedPropertiesWithoutUndo();
                owner.Validate();
                if(!PrefabUtility.SaveAsPrefabAsset(mail,MailWindowPath))throw new IOException(MailWindowPath);
            }
            finally{PrefabUtility.UnloadPrefabContents(mail);}
        }
    }
}
