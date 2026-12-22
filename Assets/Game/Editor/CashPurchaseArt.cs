using System;
using System.Linq;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Q = AstralOath.Editor.QuantityUiBuilder;

namespace AstralOath.Editor
{
    // Authored cash-only roles from shop_popup_purchase4; no payment or runtime component.
    public static class CashPurchaseArt
    {
        const string Common = "Assets/Game/Common/Res/";
        const string Art = "Assets/Game/Modules/Shop/Res/Textures/Commerce/";

        [MenuItem("Tools/商店/补齐现金详情原版内件")]
        public static void Generate()
        {
            var root = NamePrefabs.LoadPrefabContents(CommerceUiBuilder.PurchasePath);
            try
            {
                ConfigureNew(root.GetComponent<BindingMap>());
                NamePrefabs.SaveAsPrefabAsset(root, CommerceUiBuilder.PurchasePath);
            }
            finally { NamePrefabs.UnloadPrefabContents(root); }
        }

        public static void ConfigureNew(BindingMap map)
        {
            var cash = map.Require<GameObject>("cash");
            var content = cash.transform.Find("CashContent") as RectTransform;
            if (!content) throw new InvalidOperationException("The existing cash native owner is missing.");
            // cm_box is anchored at original(640,90), height596. Existing AP(0,28) is correct.
            // Its original PNG center alpha is230: keep that layer/material, never invent an opaque fill.
            var counterFrame = Picture(content, "CashCounterFrame", Common + "Textures/Buttons/BtnSmallWhite.png",
                new Vector2(-136, 229), new Vector2(63, 34), Color.white);
            counterFrame.type = Image.Type.Sliced;
            var counter = Text(content, "CashCounter", new Vector2(-138, 231), new Vector2(37 * .74f, 24 * .74f),
                24 * .74f, new Color32(14, 27, 44, 255));
            var remaining = Text(content, "CashRemaining", new Vector2(0, -148), new Vector2(287 * .83f, 24 * .83f),
                24 * .83f, new Color32(166, 204, 210, 255));
            // Runtime Frame20/30 extends beyond the static CSB bar: keep the outer box unchanged.
            var divider = Picture(content, "CashDivider", Art + "CashDivider.png", new Vector2(-97, 64),
                new Vector2(360, 4), new Color32(255, 255, 255, 127));
            divider.rectTransform.localEulerAngles = new Vector3(0, 0, 90);
            divider.type = Image.Type.Sliced;
            // Two mirrored source _bar_1 halves form the ornament below the left product.
            var left = Picture(content, "CashInfoLeft", Common + "Textures/Popup/Bar1.png", new Vector2(-333, 12),
                new Vector2(150, 14), new Color32(166, 204, 210, 76));
            var right = Picture(content, "CashInfoRight", Common + "Textures/Popup/Bar1.png", new Vector2(-183, 13),
                new Vector2(150, 14), new Color32(166, 204, 210, 76));
            right.rectTransform.localScale = new Vector3(-1, -1, 1);
            var bottom = Picture(content, "CashBottomRule", Art + "CashLine.png", new Vector2(0, -124), new Vector2(828, 1), new Color32(255, 255, 255, 51));
            var description = map.Require<GameText>("cashDescription");
            Rect(description.rectTransform, new Vector2(-258, -31.35f), new Vector2(402 * .7f, 101 * .7f));
            description.alignment = TextAlignmentOptions.TopLeft;
            description.enableWordWrapping = false; // Actual20/30 has this description on a single line.
            description.overflowMode = TextOverflowModes.Overflow;

            for (int i = 0; i < 2; i++)
            {
                var row = content.Find("Reward" + i);
                if (!row) throw new InvalidOperationException("The existing cash reward row changed.");
                var layout = row.GetComponentsInChildren<EquipmentCardLayout>(true).Single();
                var card = layout.GetComponent<BindingMap>();
                if (map.Require<GameText>("cashCount" + i) != card.Require<GameText>("stat"))
                    throw new InvalidOperationException("Cash quantity must alias the shared card footer.");
                ConfigureRewardCard(card);
            }
            Add(map, "cashCounterFrame", counterFrame); Add(map, "cashCounter", counter); Add(map, "cashRemaining", remaining);
            Add(map, "cashDivider", divider); Add(map, "cashInfoLeft", left); Add(map, "cashInfoRight", right); Add(map, "cashBottomRule", bottom);
            map.Validate();
        }

        public static BindingMap CreateRewardCard(RectTransform row)
        {
            var root = (GameObject)NamePrefabs.InstantiatePrefab(Q.Load<GameObject>(Common + "Prefab/EquipmentItemCard.prefab"), row);
            root.name = "ItemFrame";
            // purchase4_item: bg center(255,52), n_card(13,2), inventory shell center(57,71.5),scale.71.
            Rect((RectTransform)root.transform, new Vector2(13 + 57 * .71f - 255, 2 + 71.5f * .71f - 52), new Vector2(100,129) * .71f);
            root.transform.localScale = Vector3.one;
            var card = root.GetComponent<BindingMap>();
            ConfigureRewardCard(card);
            return card;
        }

        static void ConfigureRewardCard(BindingMap card)
        {
            string source = NamePrefabs.GetPrefabAssetPathOfNearestInstanceRoot(card.gameObject);
            if (AssetDatabase.AssetPathToGUID(source) != "75cf87a677ef6274ab9860c81ea0645a")
                throw new InvalidOperationException("Cash reward must retain the original Common card identity.");
            // Frame20/30 footer registration uses a cash-only7.5screen-px downward adjustment at1200high.
            // This is observed alignment, not a decoded CSB offset; native720 scales1.5*1200/1080.
            var rect = (RectTransform)card.transform;
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, 2 + 71.5f * .71f - 52 - 4.5f);
            var button = card.Require<GameButton>("select");
            button.enabled = false; button.interactable = false;
            var shell = button.targetGraphic as Image;
            if (!shell || shell.sprite != Q.Load<Sprite>(Common + "Textures/ItemCard/CmItemSlot.png"))
                throw new InvalidOperationException("The shared card dark shell changed.");
            shell.raycastTarget = false;
            var grade = card.Require<Image>("gradeFrame");
            grade.sprite = Q.Load<Sprite>(Art + "ItemBlue.png"); grade.preserveAspect = true; grade.enabled = true;
            grade.raycastTarget = false;
            var icon = card.Require<Image>("icon");
            icon.sprite = Q.Load<Sprite>(Common + "Textures/ItemIcon/Skystones.png"); icon.preserveAspect = true; icon.enabled = true; icon.raycastTarget = false;
            foreach (string key in new[] { "setIcon", "statIcon", "selectedPlate", "highlight" })
                card.Require<Image>(key).gameObject.SetActive(false);
            card.Require<GameText>("level").gameObject.SetActive(false);
            card.Require<BindingMap>("wearer").gameObject.SetActive(false);
            card.Require<BindingMap>("badge").gameObject.SetActive(false);
            var count = card.Require<GameText>("stat");
            var footer = (RectTransform)count.transform.parent;
            footer.GetComponent<HorizontalLayoutGroup>().enabled = false;
            footer.gameObject.SetActive(true);
            count.gameObject.SetActive(true);
            count.font = Q.Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            count.fontSharedMaterial = Q.Load<Material>(Common + "Materials/RoundCaption.mat");
            // Source50px TextBMFont*.6*.71 is not SDF ink height: Frame20/30 has20px ink, SDF21 has26px.
            // The cash-only16 profile renders20px; keep the shared equipment default/font/material intact.
            count.fontSize = 16; count.fontStyle = FontStyles.Normal; count.color = Color.white;
            count.alignment = TextAlignmentOptions.Center; count.enableWordWrapping = false;
            count.overflowMode = TextOverflowModes.Overflow; count.raycastTarget = false;
            count.rectTransform.anchorMin = Vector2.zero; count.rectTransform.anchorMax = Vector2.one;
            count.rectTransform.pivot = Vector2.one * .5f; count.rectTransform.offsetMin = count.rectTransform.offsetMax = Vector2.zero;
            card.GetComponent<EquipmentCardLayout>().SetItemProfile(true);
            foreach (var component in card.GetComponentsInChildren<Component>(true))
                if (component && NamePrefabs.IsPartOfPrefabInstance(component))
                    NamePrefabs.RecordPrefabInstancePropertyModifications(component);
        }

        static Image Picture(RectTransform parent, string name, string path, Vector2 position, Vector2 size, Color color)
        {
            var rect = Node(parent, name, position, size);
            var image = rect.GetComponent<Image>() ?? rect.gameObject.AddComponent<Image>();
            image.sprite = path == null ? null : Q.Load<Sprite>(path);
            image.color = color; image.raycastTarget = false; image.preserveAspect = false;
            image.material = Q.Load<Material>(SourceOverlay.MaterialPath);
            return image;
        }
        static GameText Text(RectTransform parent, string name, Vector2 position, Vector2 size, float fontSize, Color color)
        {
            var rect = Node(parent, name, position, size);
            var text = rect.GetComponent<GameText>() ?? rect.gameObject.AddComponent<GameText>();
            text.font = Q.Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            text.fontSharedMaterial = text.font.material;
            text.fontSize = fontSize; text.color = color; text.alignment = TextAlignmentOptions.Center;
            text.enableWordWrapping = false; text.raycastTarget = false;
            text.overflowMode = TextOverflowModes.Overflow; // The source text box does not clip its count/remaining glyphs.
            return text;
        }
        static RectTransform Node(RectTransform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = parent.Find(name) as RectTransform;
            if (!rect) rect = Q.Box(parent, name, position, size);
            Rect(rect, position, size);
            return rect;
        }
        static void Rect(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = position; rect.sizeDelta = size;
        }
        static void Add(BindingMap map, string key, Object component)
        {
            var data = new SerializedObject(map); var entries = data.FindProperty("entries");
            for (int i = 0; i < entries.arraySize; i++)
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == key)
                {
                    if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("component").objectReferenceValue != component)
                        throw new InvalidOperationException("Cash role binding changed: " + key);
                    return;
                }
            int index = entries.arraySize++;
            entries.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue = key;
            entries.GetArrayElementAtIndex(index).FindPropertyRelative("component").objectReferenceValue = component;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
