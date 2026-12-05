using System;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Q = AstralOath.Editor.QuantityUiBuilder;

namespace AstralOath.Editor
{
    // shop_popup_buy.csb presentation only. Cash, wallet currency art and economic contracts are separate.
    public static class RegularPurchaseArt
    {
        const string Common = "Assets/Game/Common/Res/";
        const string Shop = "Assets/Game/Modules/Shop/Res/Textures/";

        public static void ConfigureNew(BindingMap map)
        {
            var regular = map.Require<GameObject>("regular");
            var content = regular.transform.Find("RegularContent") as RectTransform;
            if (!content) throw new InvalidOperationException("The existing regular purchase owner changed.");
            var icon = map.Require<Image>("icon");
            // Source n_contentsY90, icon(545.003,278.001), source rectangle167x158*.9.
            Rect(icon.rectTransform, new Vector2(545.003f - 640, 278.001f - 270), new Vector2(167,158) * .9f);
            icon.preserveAspect = true;
            icon.sprite = Q.Load<Sprite>(Shop + "Arena/ShopProductStaminaB.png");
            var material = Q.Load<Material>(Common + "Materials/PopupCount.mat");
            Text("instruction", new Color32(180,180,180,255), .83f);
            Text("kind", new Color32(166,204,210,255), .74f);
            Text("name", Color.white, .83f);
            Text("remaining", new Color32(180,180,180,255), .74f);

            var found = content.Find("ItemDivider");
            var divider = found ? (RectTransform)found : Q.Box(content,"ItemDivider",Vector2.zero,new Vector2(98,4));
            // Source(623,278),anchor(.5,1),clockwise90deg. Native origin is(640,270).
            // Retaining that pivot gives the visible center(-19,8), not a guessed cash-mode coordinate.
            divider.anchorMin = divider.anchorMax = Vector2.one * .5f;
            divider.pivot = new Vector2(.5f,1);
            divider.anchoredPosition = new Vector2(623 - 640,278 - 270);
            divider.sizeDelta = new Vector2(98,4);
            divider.localEulerAngles = new Vector3(0,0,-90);
            var image = divider.GetComponent<Image>() ?? divider.gameObject.AddComponent<Image>();
            image.sprite = Q.Load<Sprite>(Shop + "Commerce/CashDivider.png");
            image.type = Image.Type.Sliced;
            image.color = new Color(1,1,1,102 / 255f);
            image.material = Q.Load<Material>(SourceOverlay.MaterialPath);
            image.raycastTarget = false;

            void Text(string key, Color color, float scale)
            {
                var label = map.Require<GameText>(key);
                // Actual Regular probe: all29 visible glyphs use EpicSeven; source24*scale, no font replacement.
                // Root selected this existing local preset after viewing Current/Face.09 on the same instances.
                label.color = color; label.fontSize = 24 * scale; label.fontSharedMaterial = material;
            }
        }

        public static Image NormalEnergy(BindingMap map, Image currency)
            => EnergyProduct(map, currency, "normal.energy");

        public static Image EnergyProduct(BindingMap map, Image currency, string offerId)
        {
            if (offerId != "normal.energy" && offerId != "energy.leaf" && offerId != "energy.skystones")
                throw new ArgumentOutOfRangeException(nameof(offerId));
            var product = map.Require<Image>("art.energy");
            if (!currency || currency.sprite != Q.Load<Sprite>(Shop + "Commerce/Energy.png") ||
                product.sprite != Q.Load<Sprite>(Shop + "Arena/ShopProductStaminaB.png"))
                throw new InvalidOperationException("Energy products must preserve the distinct original product and currency sprites.");
            // Only these three product aliases may migrate from the previous shared currency Image.
            // Currency/token/Tooltip aliases and the Wallet's separate tile map retain their small art.
            var data = new SerializedObject(map); var entries = data.FindProperty("entries");
            for (int index = 0; index < entries.arraySize; index++)
            {
                var entry = entries.GetArrayElementAtIndex(index);
                if (entry.FindPropertyRelative("key").stringValue != "art." + offerId) continue;
                var reference = entry.FindPropertyRelative("component");
                if (reference.objectReferenceValue != currency && reference.objectReferenceValue != product)
                    throw new InvalidOperationException("Energy product binding changed outside its explicit currency-to-product migration: " + offerId);
                if (reference.objectReferenceValue == currency)
                {
                    reference.objectReferenceValue = product;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                break;
            }
            return product;
        }

        static void Rect(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = position; rect.sizeDelta = size;
        }
    }
}
