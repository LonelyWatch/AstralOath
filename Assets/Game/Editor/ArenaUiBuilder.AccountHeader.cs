using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string AccountHeaderPrefab = Home + "Res/Prefab/AccountHeader.prefab";

        private static GameText AccountPageTitle(RectTransform parent,string node,string key=null)
        {
            var label=Text(parent,node,key,37f,0,0,0,0);
            var rect=label.rectTransform;
            rect.anchorMin=rect.anchorMax=Vector2.up;
            rect.pivot=new Vector2(0,.5f);
            rect.anchoredPosition=new Vector2(68f,-33.1f)*HomeDesignScale;
            rect.sizeDelta=new Vector2(336,64)*HomeDesignScale;
            // Keep the left edge fixed. At 1200 px high the five-character world arena title spans 199 px.
            rect.localScale=new Vector3(.952f,1f,1f);
            label.fontStyle=TMPro.FontStyles.Bold;
            label.characterSpacing=-2f;
            return label;
        }

        private static Material ProfileNameMaterial()
        {
            const string path=Home+"Res/Materials/ProfileNameOutline.mat";
            var preset=AssetDatabase.LoadAssetAtPath<Material>(path);
            var material=preset?preset:new Material(font.material){name="ProfileNameOutline"};
            material.EnableKeyword("OUTLINE_ON");
            Color outline = new Color32(26,26,26,255);
            material.SetColor(TMPro.ShaderUtilities.ID_OutlineColor,outline.linear);
            material.SetFloat(TMPro.ShaderUtilities.ID_OutlineWidth,.35f);
            material.SetFloat(TMPro.ShaderUtilities.ID_FaceDilate,.49f);
            if(preset)EditorUtility.SetDirty(material);
            else AssetDatabase.CreateAsset(material,path);
            return material;
        }

        private static void BuildAccountHeader()
        {
            var root = Root("AccountHeader");
            var entries = new List<(string, Object)>();
            var (more, bag, bell) = BuildNativeTopBarIcons(root);
            entries.Add(("more", more));
            entries.Add(("bag", bag));
            entries.Add(("notifications", bell));
            var helpRect = HomeRightRect(root,"Help",0,33,60,60,new Vector2(.5f,.5f));
            helpRect.anchorMin=helpRect.anchorMax=Vector2.up;
            var help = Button(helpRect, Art("cm_hud_top_btn_help"), Color.white);
            ((Image)help.targetGraphic).preserveAspect = true;
            entries.Add(("help",help));
            foreach (var pair in new[] { ("more","More"), ("bag","Bag"), ("notifications","Notifications"), ("mail","Mail"), ("chat","Chat") })
                entries.Add((pair.Item1 + "Group", root.Find(global::AstralOath.Client.Core.NodeLabel.Path(pair.Item2)).gameObject.AddComponent<CanvasGroup>()));
            var row = HomeRightRect(root,"Wallet",-328,33,0,52,new Vector2(1,.5f));
            var layout=row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment=TextAnchor.MiddleRight;
            layout.childControlWidth=layout.childControlHeight=true;
            layout.childForceExpandWidth=layout.childForceExpandHeight=false;
            layout.spacing=4f*HomeDesignScale;
            row.gameObject.AddComponent<ContentSizeFitter>().horizontalFit=ContentSizeFitter.FitMode.PreferredSize;
            var icons = new[] { TowerArt("token_pvpkey"), ShopArt("token_pvpgold"),
                Load<Sprite>("Assets/Game/Modules/Mail/Res/Textures/powder.png"), Load<Sprite>(Common+"Textures/ItemIcon/MaMoragora1.png"),
                Load<Sprite>("Assets/Game/Modules/Mail/Res/Textures/to_stamina.png"), InventoryButtonArt("token_gold"),SummonArt("token_crystal") };
            for(int i=0;i<AccountHeader.WalletKeys.Length;i++)
            {
                string key=AccountHeader.WalletKeys[i];
                var token=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(HeaderTokenPrefab),row);
                token.name=global::AstralOath.Client.Core.NodeLabel.Format(key);
                var map=token.GetComponent<BindingMap>();
                map.Require<Image>("icon").sprite=icons[i];
                map.Require<GameObject>("plus").SetActive(key=="gold"||key=="energy"||key=="crystals"||key=="flags");
                var value=map.Require<GameText>("value");
                value.text="—";
                value.fontSize=30f;
                value.margin=new Vector4(0,6.5f,0,0);
                entries.Add((key+"Token",token));
                entries.Add((key+"Value",map.Require<GameText>("value")));
                RecordInventoryButton(token);
            }
            Bind(root,entries.ToArray());
            Save(root.gameObject,AccountHeaderPrefab);
        }

        private static BindingMap PlaceAccountHeader(RectTransform parent, AccountHeaderPage page)
        {
            if(!LoadAccountHeader()) BuildAccountHeader();
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(LoadAccountHeader(),parent);
            instance.name=global::AstralOath.Client.Core.NodeLabel.Format(AccountHeader.InstancePrefix+page);
            Place((RectTransform)instance.transform,0,0,1,1);
            var map=instance.GetComponent<BindingMap>();
            AccountHeader.ShowPage(map,page);
            var help=map.Require<GameButton>("help");
            PrefabUtility.RecordPrefabInstancePropertyModifications(help.gameObject);
            PrefabUtility.RecordPrefabInstancePropertyModifications(help.transform);
            foreach(var key in AccountHeader.WalletKeys) PrefabUtility.RecordPrefabInstancePropertyModifications(map.Require<GameObject>(key+"Token"));
            foreach(var key in AccountHeader.ActionKeys) PrefabUtility.RecordPrefabInstancePropertyModifications(map.Require<CanvasGroup>(key+"Group"));
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
            return map;
        }

        private static GameObject LoadAccountHeader() => AssetDatabase.LoadAssetAtPath<GameObject>(AccountHeaderPrefab);

        public static void GenerateGrowthEntryPages()
        {
            font=Load<TMPro.TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            labels=JsonUtility.FromJson<LabelFile>(global::AstralOath.Editor.NameFiles.ReadAllText(Assets[4].Path)).rows
                .ToDictionary(row=>row.key,row=>row.text);
            BuildAccountHeader();
            Save(BuildHome(),Assets[0].Path);
            Save(BuildDirectory(),Assets[1].Path);
            Save(BuildArenaTower(),ArenaTowerPath);
            Save(BuildHeroInventory(),HeroInventoryPrefabPath);
            BuildHomeHeroArt();
            AssetDatabase.SaveAssets();
        }
    }
}
