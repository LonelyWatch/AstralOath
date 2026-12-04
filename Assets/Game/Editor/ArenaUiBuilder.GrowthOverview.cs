using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        public static void GenerateRoundActions()
        {
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            BuildRoundActionButton();
            AssetDatabase.SaveAssets();
        }

        private static void BuildRoundActionButton()
        {
            const string inkPath = Common + "Materials/RoundCaption.mat";
            var ink = AssetDatabase.LoadAssetAtPath<Material>(inkPath);
            if (!ink)
            {
                ink = new Material(font.material) { name = "RoundCaption" };
                AssetDatabase.CreateAsset(ink, inkPath);
            }
            ink.CopyPropertiesFromMaterial(font.material);
            ink.EnableKeyword("OUTLINE_ON");
            // unit_detail.csb: four center_hero captions use RGB 26 with a 1px
            // outline and no shadow. Keep the message-box white outline separate.
            ink.SetColor("_OutlineColor", new Color32(26, 26, 26, 255));
            ink.SetFloat("_OutlineWidth", .18f);
            ink.SetFloat("_FaceDilate", 0);
            ink.DisableKeyword("UNDERLAY_ON");
            EditorUtility.SetDirty(ink);
            var root = Root("RoundActionButton");
            var button = Button(root, null, Color.white);
            var plate = (Image)button.targetGraphic;
            plate.preserveAspect = true;
            plate.type = Image.Type.Simple;
            var icon = Picture(root, "Action icon", null, .16f, .13f, .67f, .67f, true);
            var caption = Text(root, "Caption", null, 25, -.22f, .855f, 1.44f, .35f,
                Color.white, TextAlignmentOptions.Center);
            caption.fontSharedMaterial = ink;
            Bind(root, ("button", button), ("icon", icon), ("caption", caption));
            SkillAnchorAuthor.ConfigureRound(root.GetComponent<BindingMap>());
            UIViewRegistry.ValidatePrefab<RoundActionButton>(root.gameObject);
            Save(root.gameObject, Common + "Prefab/RoundActionButton.prefab");
        }

        private static GameButton PlaceRoundAction(RectTransform parent, float x, Sprite icon, string key)
        {
            var map = Prefab(parent, "RoundActionButton", x, .810f, .065f, .134f).GetComponent<BindingMap>();
            map.name = global::AstralOath.Client.Core.NodeLabel.Format("Open " + key);
            var button = map.Require<GameButton>("button");
            var plate = (Image)button.targetGraphic;
            plate.sprite = RosterArt("_btn_blue_r");
            var art = map.Require<Image>("icon");
            art.sprite = icon;
            art.enabled = icon;
            if (key == "imprint") Place(art.rectTransform, .215f, .225f, .56f, .49f);
            SkillAnchorAuthor.ConfigureButton(map,key=="imprint"?SkillButtonLayout.Style.Imprint:SkillButtonLayout.Style.Round);
            var caption = map.Require<GameText>("caption");
            caption.text = labels[GrowthText + key];
            foreach (var component in new UnityEngine.Object[] { plate, art, art.rectTransform, caption })
                PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            return button;
        }

        private static BindingMap BuildOverviewLevel(RectTransform parent)
        {
            var row = Area(parent,"Native hero level",.072f,.259f,.109f,.055f);
            Picture(row,"Level prefix",DraftSprite("TeamBadges/hero_lv"),0,0,.278f,1,true);
            var value=Text(row,"Level value",null,50,.263f,0,.9f,1,Color.white,TextAlignmentOptions.MidlineLeft);
            value.font=HeroLevelBitmapDigits();value.fontSharedMaterial=value.font.material;
            value.richText=true;value.characterSpacing=-2.08f;
            Bind(row,("value",value));
            return row.GetComponent<BindingMap>();
        }
    }
}
