using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private static void BuildRoundActionButton()
        {
            var root = Root("RoundActionButton");
            var button = Button(root, null, Color.white);
            var plate = (Image)button.targetGraphic;
            plate.preserveAspect = true;
            plate.type = Image.Type.Simple;
            var icon = Picture(root, "Action icon", null, .16f, .13f, .67f, .67f, true);
            var caption = Text(root, "Caption", null, 25, -.22f, .855f, 1.44f, .35f,
                Color.white, TextAlignmentOptions.Center);
            caption.fontSharedMaterial = Load<Material>(Common + "Materials/SourceMessageButtonLabel.mat");
            Bind(root, ("button", button), ("icon", icon), ("caption", caption));
            UIViewRegistry.ValidatePrefab<RoundActionButton>(root.gameObject);
            Save(root.gameObject, Common + "Prefab/RoundActionButton.prefab");
        }

        private static GameButton PlaceRoundAction(RectTransform parent, float x, Sprite icon, string key)
        {
            var map = Prefab(parent, "RoundActionButton", x, .810f, .065f, .134f).GetComponent<BindingMap>();
            map.name = "Open " + key;
            var button = map.Require<GameButton>("button");
            var plate = (Image)button.targetGraphic;
            plate.sprite = RosterArt("_btn_blue_r");
            var art = map.Require<Image>("icon");
            art.sprite = icon;
            art.enabled = icon;
            if (key == "imprint") Place(art.rectTransform, .215f, .225f, .56f, .49f);
            var caption = map.Require<GameText>("caption");
            caption.text = labels[GrowthText + key];
            foreach (var component in new UnityEngine.Object[] { plate, art, art.rectTransform, caption })
                PrefabUtility.RecordPrefabInstancePropertyModifications(component);
            return button;
        }

        private static BindingMap BuildOverviewLevel(RectTransform parent)
        {
            var row = Area(parent,"Native level digits",.072f,.259f,.109f,.055f);
            var refs = new System.Collections.Generic.List<(string Key,UnityEngine.Object Target)>();
            Picture(row,"Level prefix",DraftSprite("TeamBadges/hero_lv"),0,0,.278f,1,true);
            var library = Area(row,"Digit artwork",0,0,0,0);
            library.gameObject.SetActive(false);
            for(int i=0;i<10;i++) refs.Add(("art"+i,Picture(library,"Digit "+i,DraftSprite("TeamBadges/hero_lv_"+i),0,0,0,0)));
            for(int i=0;i<5;i++)
            {
                var img=Picture(row,"Level digit "+i,null,0,0,.145f,1,true);
                refs.Add(("glyph"+i,img));
            }
            refs.Add(("slash",Picture(library,"Slash",InventoryArt("Catalog/hero_lv_s"),0,0,0,0)));
            Bind(row,refs.ToArray());
            return row.GetComponent<BindingMap>();
        }
    }
}
