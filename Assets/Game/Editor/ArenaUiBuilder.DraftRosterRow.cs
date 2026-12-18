using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        private const string HeroRosterCardPath=Common+"Prefab/HeroRosterCard.prefab";
        private static Sprite HeroBarArt(string id)=>CommonArt("HeroRoster/"+id);

        [MenuItem("Tools/游戏主页/生成公共英雄名册卡")]
        public static void GenerateHeroRosterCard()
        {
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            Save(BuildHeroRosterCard(),HeroRosterCardPath);
        }

        [MenuItem("Tools/游戏主页/生成公共英雄卡与竞技场编队")]
        public static void GenerateSquadRosters()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            font=Load<TMP_FontAsset>(Common+"Fonts/EpicSeven.asset");
            labels=JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows.ToDictionary(row=>row.key,row=>row.text);
            BuildDraftArt();
            Save(BuildHeroRosterCard(),HeroRosterCardPath);
            Save(BuildDraft(),DraftPrefabPath);
            Save(BuildHeroInventory(),HeroInventoryPrefabPath);
            Save(BuildArenaTower(),ArenaTowerPath);
            AssetDatabase.SaveAssets();
        }

        private static GameObject NestedHeroRosterCard(RectTransform parent)
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(HeroRosterCardPath);
            if(!source)
            {
                Save(BuildHeroRosterCard(),HeroRosterCardPath);
                source=Load<GameObject>(HeroRosterCardPath);
            }
            var go=(GameObject)PrefabUtility.InstantiatePrefab(source,parent);
            go.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go);
            ControlRootAuthor.ConfigureTemplate(parent,(RectTransform)go.transform);
            return go;
        }

        private static GameObject BuildHeroRosterCard()
        {
            var root = Root("HeroRosterCard");
            root.anchorMin=root.anchorMax=root.pivot=Vector2.one*.5f;
            root.sizeDelta=FocusedRosterScroll.CardSize;
            var button = Button(root, null, Color.clear);
            button.BlockedFeedback = true;
            var plate = RosterPicture(root, "Normal plate", HeroBarArt("hero_bg_normal"), 0, 0, 361, 112);
            AddRosterPlateShadow(plate);
            var selection = RosterPicture(root, "Selected plate", HeroBarArt("hero_bg_selected"), 0, 0, 361, 112);
            selection.enabled = false;
            button.targetGraphic = plate;
            var colors = button.colors;
            colors.disabledColor = Color.white;
            button.colors = colors;

            // unit_bar.csb lays the portrait on the right edge of the slanted 361 x 112 card.
            // The image's left edge moves with the source width, and the imported face stays 89 px tall.
            var crop = RosterPicture(root, "Native hero clip", HeroBarArt("hero_bg_mask"), 0, 0, 361, 112);
            crop.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var portrait = RosterPicture(crop.rectTransform, "Hero", null, 125, 10, 222, 89, true);
            var role = RosterPicture(root, "Class", null, 42, 23, 32, 32, true);
            var title = RosterName(root);
            var element = RosterPicture(root, "Element", null, 70, 67, 34, 34, true);
            var shade = RosterPicture(root, "State shade", HeroBarArt("hero_bg_normal"), 0, 0, 361, 112);
            var picked = RosterPicture(root, "Picked icon", HeroBarArt("cm_icon_check_b"), 45, 24, 30, 22, true);
            picked.color = new Color32(140, 205, 94, 255);
            var banned = RosterPicture(root, "Prebanned icon", HeroBarArt("cm_icon_st_banned"), 41, 20, 35, 30, true);
            var state = RosterText(root, "Hero status", 24, 82, 20, 166, 36);
            state.fontStyle = FontStyles.Bold;
            var keys = new List<(string, Object)>
            {
                ("button", button), ("portrait", portrait), ("name", title), ("selection", selection),
                ("role", role), ("element", element), ("dim", shade), ("state", state),
                ("pickedIcon", picked), ("bannedIcon", banned)
            };
            var level=BitmapNumeralLabel(RosterText(root,"Level value",25.5f,
                20.85f,62.7f,50.15f,25.5f,TextAlignmentOptions.MidlineRight),
                HeroLevelBitmapDigits(),(13.73f-16f*.85f)/(25.5f*.01f));
            level.enabled=false;
            keys.Add(("rosterLevel",level));
            var library=Area(root,"Artwork references",0,0,0,0); library.gameObject.SetActive(false);
            keys.Add(("baseStar",Picture(library,"Base star",HeroBarArt("cm_icon_star"),0,0,0,0)));
            keys.Add(("awakenedStar",Picture(library,"Awakened star",HeroBarArt("cm_icon_star_j"),0,0,0,0)));
            // Source hero_lv sprites are 21x30. The previous 14x24 Image had
            // preserveAspect=true, so its painted quad was 14x20 with 2px top/bottom
            // padding, not a stretched 14x24. 20pt and characterSpacing=5/3 keep 11px pitch.
            var power=BitmapNumeralLabel(RosterText(root,"Combat power",20,
                32,67,91,24),HeroLevelBitmapDigits(),5f/3f);
            var speed=BitmapNumeralLabel(RosterText(root,"Speed value",30f*18f/21f,
                22,70,50,26),HeroLevelBitmapDigits(),80f/9f);
            power.enabled=speed.enabled=false;
            keys.Add(("power",power));
            keys.Add(("speed",speed));
            for (int star = 0; star < 6; star++)
                keys.Add(("star" + star, RosterPicture(root, "Awakened star " + star, HeroBarArt("cm_icon_star_j"),
                    103 + 10 * star, 69, 26.1f, 25.23f, true)));
            AddRosterMarks(root,keys);
            // These labels and markers are normally hidden. State graphics render over the profile.
            shade.transform.SetAsLastSibling();
            picked.transform.SetAsLastSibling();
            banned.transform.SetAsLastSibling();
            state.transform.SetAsLastSibling();
            foreach (var node in new Component[] { shade, picked, banned, state }) node.gameObject.SetActive(false);
            // Choice also backs circular preban and formation cards, which use these optional layers.
            keys.Add(("filled", RosterPicture(root, "Unused filled plate", null, 0, 0, 0, 0)));
            keys.Add(("guard", RosterPicture(root, "Unused guard", null, 0, 0, 0, 0)));
            keys.Add(("mark", RosterPicture(root, "Unused banned stamp", null, 0, 0, 0, 0)));
            var unusedStars=RosterText(root,"Unused grade caption",1,0,0,0,0);
            unusedStars.color=Color.clear;
            keys.Add(("stars", unusedStars));
            var focusShade = RosterPicture(root, "Scroll depth", HeroBarArt("hero_bg_mask"), 0, 0, 361, 112);
            focusShade.color = Color.black;
            focusShade.enabled = false;
            focusShade.raycastTarget = false;
            keys.Add(("focusShade", focusShade));
            Bind(root, keys.ToArray());
            return root.gameObject;
        }

        private static void AddRosterPlateShadow(Graphic plate)
        {
            var shadow = plate.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, .40f);
            shadow.effectDistance = new Vector2(0f, -5f);
        }

        private static GameText RosterName(RectTransform parent)
        {
            // unit_bar.csb places its regular 24 pt name at 0.85 scale, centred at (78, 37).
            var label = RosterText(parent, "Hero name", 24f * .85f,78,22,218,30);
            label.fontSharedMaterial = Resources.Load<Material>(global::AstralOath.Client.Common.SourceAssetKey.LabelFor("AstralOathPlayerNameShadow"));
            label.richText = false;
            return label;
        }

        internal static void AddRosterMarks(RectTransform root,List<(string Key,Object Target)> keys)
        {
            var bonus=Prefab(root,"NotificationBadge",0,0,0,0);
            RosterBounds(bonus,158,71,37,25);
            bonus.gameObject.SetActive(false);
            keys.Add(("skillPlus",bonus.GetComponent<BindingMap>()));
            var halo=RosterPicture(root,"Favorite backing",CommonArt("_hero_s_bg_ally"),12,27,21,21,true);
            var favorite=RosterPicture(root,"Favorite",HeroBarArt("cm_icon_star"),16,31,13,13,true);
            var captain=RosterPicture(root,"Representative",CommonArt("cm_icon_etcleader"),284,24,26,26,true);
            SetRosterMarkInk(halo,captain);
            halo.enabled=favorite.enabled=captain.enabled=false;
            keys.Add(("favoritePlate",halo));
            keys.Add(("favorite",favorite));
            keys.Add(("representative",captain));
        }

        private static void SetRosterMarkInk(Image halo, Image captain)
        {
            // Keep the existing antialiased disc. Its sampled centre is (42,70,131);
            // compensate for that blue base before blending the warm favourite mark.
            const string path=Common+"Materials/FavoriteTint.mat";
            var tint=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!tint)
            {
                tint=new Material(Load<Material>(SourceOverlay.MaterialPath)) { name="FavoriteTint" };
                AssetDatabase.CreateAsset(tint,path);
            }
            tint.SetFloat("_UseOriginalTint",1f);
            tint.SetVector("_OriginalTint",new Vector4(2f,1.04f,.402f,1));
            EditorUtility.SetDirty(tint);
            halo.color=new Color32(255,255,255,228);
            halo.material=tint;
            var outline=captain.GetComponent<Outline>() ?? captain.gameObject.AddComponent<Outline>();
            outline.effectColor=new Color32(9,9,15,230);
            outline.effectDistance=new Vector2(1.15f,-1.15f);
            outline.useGraphicAlpha=true;
        }

        public static void InstallRosterMarkInk()
        {
            void Update(string path)
            {
                var root=PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var map=root.GetComponent<BindingMap>();
                    if(path!=HeroRosterCardPath)map=map.Require<GameObject>("row").GetComponent<BindingMap>();
                    SetRosterMarkInk(map.Require<Image>("favoritePlate"),map.Require<Image>("representative"));
                    if(!PrefabUtility.SaveAsPrefabAsset(root,path))throw new IOException(path);
                }
                finally{PrefabUtility.UnloadPrefabContents(root);}
            }
            Update(HeroRosterCardPath);
            Update(Common+"Prefab/TeamFormation.prefab");
        }

        private static Image RosterPicture(RectTransform parent, string name, Sprite sprite,
            float x, float y, float width, float height, bool preserveAspect = false)
        {
            // Plate, clip and shade intentionally fill the one fixed 361x112 design slot.
            if(x==0&&y==0&&width==361&&height==112)
                return Picture(parent,name,sprite,0,0,1,1,preserveAspect);
            var image=Picture(parent,name,sprite,0,0,0,0,preserveAspect);
            RosterBounds(image.rectTransform,x,y,width,height);
            return image;
        }

        private static GameText RosterText(RectTransform parent,string name,float size,
            float x,float y,float width,float height,TextAlignmentOptions alignment=TextAlignmentOptions.MidlineLeft)
        {
            var label=Text(parent,name,null,size,0,0,0,0,Color.white,alignment);
            RosterBounds(label.rectTransform,x,y,width,height);
            return label;
        }

        private static void RosterBounds(RectTransform rect,float x,float y,float width,float height)
        {
            rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
            rect.sizeDelta=new Vector2(width,height);
            rect.anchoredPosition=new Vector2(x+width*.5f-180.5f,56-y-height*.5f);
        }
    }
}
