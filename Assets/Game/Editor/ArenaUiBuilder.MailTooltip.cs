using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System.Collections.Generic;
using AstralOath.Client.Common;
using TMPro;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string ItemTooltipPrefabPath = Common + "Prefab/ItemTooltip.prefab";

        private static BindingMap NestItemTooltip(RectTransform parent)
        {
            if (!File.Exists(ItemTooltipPrefabPath))
            {
                var root = Root("ItemTooltip");
                Bind(root, BuildMailTooltip(root));
                ConfigureItemFrames(root.GetComponent<BindingMap>());
                ConfigureRecovery(root.GetComponent<BindingMap>());
                Save(root.gameObject, ItemTooltipPrefabPath);
            }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(ItemTooltipPrefabPath),parent);
            Place((RectTransform)instance.transform,0,0,1,1);
            return instance.GetComponent<BindingMap>();
        }

        // 无参数。给已有通用物品弹板补上恢复行，不重建弹板或改动现有节点引用。
        public static void RefreshTooltipClock()
        {
            var root = PrefabUtility.LoadPrefabContents(ItemTooltipPrefabPath);
            try
            {
                ConfigureRecovery(root.GetComponent<BindingMap>());
                if (!PrefabUtility.SaveAsPrefabAsset(root, ItemTooltipPrefabPath))
                    throw new InvalidDataException(ItemTooltipPrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        // map 为通用弹板绑定表。复用持有量样式及项目已有秒表，默认隐藏，按需显示。
        private static void ConfigureRecovery(BindingMap map)
        {
            var owned = (RectTransform)map.Require<GameObject>("tooltipOwnedFrame").transform;
            var current = owned.Find("Recovery") as RectTransform;
            var group = current ? current : Area(owned, "Recovery", 0, 0, 1, 1);
            group.anchorMin = group.anchorMax = Vector2.one * .5f;
            group.anchoredPosition = new Vector2(0, -45);
            group.sizeDelta = new Vector2(426, 40);
            var clock = current ? map.Require<Image>("recoveryClock") : Picture(group, "Clock",
                Load<Sprite>(Common + "Textures/Hud/CmIconEtctimeB.png"), 0, 0, 1, 1, true);
            clock.rectTransform.anchorMin = clock.rectTransform.anchorMax = Vector2.one * .5f;
            clock.rectTransform.anchoredPosition = Vector2.zero;
            clock.rectTransform.sizeDelta = new Vector2(32, 37);
            clock.raycastTarget = false;
            var time = current ? map.Require<GameText>("recoveryText") :
                Object.Instantiate(map.Require<GameText>("tooltipOwned"), group, false);
            time.name = "Countdown";
            time.rectTransform.anchorMin = Vector2.zero;
            time.rectTransform.anchorMax = Vector2.one;
            time.rectTransform.offsetMin = new Vector2(40, 0);
            time.rectTransform.offsetMax = Vector2.zero;
            time.raycastTarget = false;
            clock.color = time.color;
            group.gameObject.SetActive(false);
            AddRoomBinding(map, "recoveryText", time);
            AddRoomBinding(map, "recoveryClock", clock);
            map.Validate();
        }

        // Source: item_tooltip_simple.csb/Layer/frame and the 11/22 mail recording, 25/96/99s.
        // Coordinates are fixed Canvas units (original 720-design units x 1.5), not viewport fractions.
        private static (string Key, Object Target)[] BuildMailTooltip(RectTransform parent)
        {
            var refs = new List<(string Key, Object Target)>();
            var dim = parent.GetComponent<Image>();
            if (dim) { dim.color = Color.clear; dim.raycastTarget = false; }
            refs.Add(("tooltipClose", Button(Area(parent, "Dismiss description", 0, 0, 1, 1), null, Color.clear)));

            var card = Area(parent, "Attachment description", 0, 0, 0, 0);
            card.anchorMin = card.anchorMax = Vector2.one * .5f;
            card.pivot = Vector2.one;
            card.anchoredPosition = Vector2.zero;
            card.sizeDelta = new Vector2(480, 375);
            refs.Add(("tooltipPanel", card));
            // The source includes its soft shadow and a 31-35px inset before the visible frame.
            // Keep that padding outside the authored content bounds, otherwise the icon sits over the rim.
            var frameBounds=Area(card,"Original frame and shadow",0,0,1,1);
            frameBounds.offsetMin=new Vector2(-46.5f,-54);
            frameBounds.offsetMax=new Vector2(52.5f,46.5f);
            var frame = Paint(frameBounds, Load<Sprite>(Common + "Textures/Popup/MailItemTooltipFrame.png"), Color.white, true, true);
            frame.pixelsPerUnitMultiplier = 1f / 1.5f;

            var item = Fixed("Item", 27, 27, 126, 126);
            var itemBackground = Paint(item, Load<Sprite>(Common + "Textures/ItemCard/ItembgStuff1.png"), Color.white);
            refs.Add(("tooltipItemBackground", itemBackground));
            var icon = Picture(item, "Icon", Load<Sprite>(Common + "Textures/ItemIcon/ToStamina.png"), 0, 0, 1, 1, true);
            refs.Add(("tooltipIcon", icon));
            Caption("tooltipKind", 174, 29, 276, 35, 27, Mist);
            Caption("tooltipName", 174, 65, 276, 85, 30, Color.white);
            var body = Caption("tooltipBody", 27, 166, 426, 104, 26, new Color32(150, 165, 184, 255));
            body.overflowMode = TextOverflowModes.Truncate;

            var owned = Fixed("Owned amount", 27, 282, 426, 61);
            refs.Add(("tooltipOwnedFrame", owned.gameObject));
            var rule = Picture(owned, "Original divider", Load<Sprite>(Common + "Textures/Popup/TooltipDivider.png"), 0, 0, 1, .10f);
            rule.type = Image.Type.Sliced;
            rule.pixelsPerUnitMultiplier = 1f / 1.5f;
            rule.color = new Color(1, 1, 1, .20f);
            var amount = Text(owned, "Owned", null, 27, 0, .25f, 1, .65f,
                new Color32(119, 203, 0, 255), TextAlignmentOptions.Center);
            amount.richText = false;
            refs.Add(("tooltipOwned", amount));
            TooltipPlaceAuthor.ConfigureNew(card, amount.rectTransform, rule.rectTransform);
            owned.gameObject.SetActive(false);
            return refs.ToArray();

            RectTransform Fixed(string name, float x, float y, float width, float height)
            {
                var rect = Area(card, name, 0, 0, 0, 0);
                rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
                rect.pivot = new Vector2(0, 1);
                rect.anchoredPosition = new Vector2(x, -y);
                rect.sizeDelta = new Vector2(width, height);
                return rect;
            }
            GameText Caption(string key, float x, float y, float width, float height, float size, Color color)
            {
                var rect = Fixed(key, x, y, width, height);
                var label = Text(rect, "Text", null, size, 0, 0, 1, 1, color, TextAlignmentOptions.TopLeft, true);
                label.richText = false;
                label.fontStyle = FontStyles.Normal;
                refs.Add((key, label));
                return label;
            }
        }
    }
}
