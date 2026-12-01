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
            return go;
        }

        private static GameObject BuildHeroRosterCard()
        {
            var root = Root("HeroRosterCard");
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
            var state = Text(root, "Hero status", null, 24, 82f / 361, 20f / 112, 166f / 361, 36f / 112);
            state.fontStyle = FontStyles.Bold;
            var keys = new List<(string, Object)>
            {
                ("button", button), ("portrait", portrait), ("name", title), ("selection", selection),
                ("role", role), ("element", element), ("dim", shade), ("state", state),
                ("pickedIcon", picked), ("bannedIcon", banned)
            };
            var level=BitmapNumeralLabel(Text(root,"Level value",null,25.5f,
                20.85f/361,62.7f/112,50.15f/361,25.5f/112,Color.white,TextAlignmentOptions.MidlineRight),
                HeroLevelBitmapDigits(),(13.73f-16f*.85f)/(25.5f*.01f));
            var max=RosterPicture(root,"Max level",HeroBarArt("hero_lv_max"),20.85f,62.7f,51.85f,25.5f,true);
            level.enabled=max.enabled=false;
            keys.Add(("rosterLevel",level)); keys.Add(("rosterLevelMax",max));
            var library=Area(root,"Artwork references",0,0,0,0); library.gameObject.SetActive(false);
            keys.Add(("baseStar",RosterPicture(library,"Base star",HeroBarArt("cm_icon_star"),0,0,0,0)));
            keys.Add(("awakenedStar",RosterPicture(library,"Awakened star",HeroBarArt("cm_icon_star_j"),0,0,0,0)));
            // Source hero_lv sprites are 21x30. The previous 14x24 Image had
            // preserveAspect=true, so its painted quad was 14x20 with 2px top/bottom
            // padding, not a stretched 14x24. 20pt and characterSpacing=5/3 keep 11px pitch.
            var power=BitmapNumeralLabel(Text(root,"Combat power",null,20,
                32f/361,67f/112,91f/361,24f/112,Color.white),HeroLevelBitmapDigits(),5f/3f);
            var speed=BitmapNumeralLabel(Text(root,"Speed value",null,30f*18f/21f,
                22f/361,70f/112,50f/361,26f/112,Color.white),HeroLevelBitmapDigits(),80f/9f);
            power.enabled=speed.enabled=false;
            keys.Add(("power",power));
            keys.Add(("speed",speed));
            for (int star = 0; star < 6; star++)
                keys.Add(("star" + star, RosterPicture(root, "Awakened star " + star, HeroBarArt("cm_icon_star_j"),
                    103 + 10 * star, 69, 26.1f, 25.23f, true)));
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
            keys.Add(("stars", Text(root, "Unused grade caption", null, 1, 0, 0, 0, 0, Color.clear)));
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
            var label = Text(parent, "Hero name", null, 24f * .85f,
                78f / 361f, 22f / 112f, 218f / 361f, 30f / 112f);
            label.fontSharedMaterial = Resources.Load<Material>(global::AstralOath.Client.Common.SourceAssetKey.LabelFor("AstralOathPlayerNameShadow"));
            label.richText = false;
            return label;
        }

        private static Image RosterPicture(RectTransform parent, string name, Sprite sprite,
            float x, float y, float width, float height, bool preserveAspect = false) =>
            Picture(parent, name, sprite, x / 361, y / 112, width / 361, height / 112, preserveAspect);
    }
}
