using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Shop
{
    public sealed class ShopPurchase : UIBaseView
    {
        bool cachedSkins;
        Sprite regularCancel, regularConfirm;
        SpriteState regularCancelStates, regularConfirmStates;
        float regularCancelPixels, regularConfirmPixels, regularPlatePixels;
        Material regularTitle, regularPlate;
        Color regularPlateColor;
        float regularPriceSize;
        Vector4 regularCancelMargin;
        Image productShade;
        Vector2 productOrigin, kindOrigin, nameOrigin, remainingOrigin;
        public const string Address = "shop/purchase";
        public override string PrefabPath => Address;
        public ShopPurchase() { }
        public ShopPurchase(BindingMap map) => BindTo(map.gameObject);
        internal T Get<T>(string key) where T : Object => Bindings.Require<T>(key);
        public override void Validate()
        {
            Get<GameButton>("cancel"); Get<GameButton>("confirm");
            Get<BindingMap>("quantity");
            Get<GameObject>("regular"); Get<GameObject>("cash");
            foreach (string key in new[] { "cashCancelSkin", "cashCancelPressed", "cashConfirmSkin", "cashConfirmPressed" }) Get<Image>(key);
            foreach (string key in new[] { "title", "instruction", "name", "kind", "remaining", "description", "price", "cancelLabel", "confirmLabel", "status" }) Get<GameText>(key);
        }

        internal RectTransform ShowDirectoryCard(BindingScope scope, BindingMap row)
        {
            // Reuse the selected row's artwork, authored offsets, and text materials.
            // The directory stays hidden and retains its own scroll mask and hit area.
            var product = Get<Image>("icon");
            var tile = (RectTransform)row.transform.Find("Tile");
            bool enabled = product.enabled;
            product.enabled = false;
            scope.Add(() => { if (product) product.enabled = enabled; });
            Copy(tile);
            Copy(row.Require<Image>("icon").rectTransform);
            Copy(row.Require<Image>("set").rectTransform);
            Copy(row.Require<GameText>("level").rectTransform);
            return product.rectTransform;

            void Copy(RectTransform source)
            {
                var part = Object.Instantiate(source, product.transform, false);
                part.name = source.name;
                part.anchoredPosition = source.anchoredPosition - tile.anchoredPosition;
                part.GetComponent<Graphic>().raycastTarget = part.GetComponent<Image>() != null;
                scope.Add(() =>
                {
                    if (!part) return;
                    part.gameObject.SetActive(false);
                    Object.Destroy(part.gameObject);
                });
            }
        }

        // 配置购买确认面板。布尔参数 cash 表示现金页，quantity 显示数量栏，voucher 使用代金券，
        // free 为免费商品，artifact 为单件神器。返回 void，同步重设按钮与价格区。
        public void SetPresentation(bool cash, bool quantity, bool voucher = false, bool free = false, bool artifact = false)
        {
            // This view is reused for both sheets. The inset cash dialog lifts
            // black slightly while the full-width quantity selector keeps it black.
            Root.GetComponent<Image>().color = cash
                ? new Color32(13, 13, 13, 242)
                : new Color32(0, 0, 0, 226);
            SetButtonSkins(cash);
            bool singleArtifact = artifact && !cash && !quantity;
            var iconRect = Get<Image>("icon").rectTransform;
            if (!productShade)
            {
                productShade = iconRect.parent.Find("ProductShade").GetComponent<Image>();
                productOrigin = iconRect.anchoredPosition;
                kindOrigin = Get<GameText>("kind").rectTransform.anchoredPosition;
                nameOrigin = Get<GameText>("name").rectTransform.anchoredPosition;
                remainingOrigin = Get<GameText>("remaining").rectTransform.anchoredPosition;
            }
            iconRect.anchoredPosition = singleArtifact ? productOrigin + new Vector2(-2.5f, 0) : productOrigin;
            Get<GameText>("kind").rectTransform.anchoredPosition = singleArtifact ? kindOrigin + new Vector2(1, 5) : kindOrigin;
            Get<GameText>("name").rectTransform.anchoredPosition = singleArtifact ? nameOrigin + new Vector2(1, 5.5f) : nameOrigin;
            Get<GameText>("remaining").rectTransform.anchoredPosition = singleArtifact ? remainingOrigin + new Vector2(1, -1) : remainingOrigin;
            Get<GameObject>("regular").SetActive(!cash);
            Get<GameObject>("cash").SetActive(cash);
            SetRect(Get<GameText>("title").rectTransform, new Vector2(0, cash ? 281 : 205), new Vector2(720, 48));
            var title = Get<GameText>("title");
            title.fontSharedMaterial = cash || singleArtifact ? Get<GameText>("chanceTitle").fontSharedMaterial : regularTitle;
            title.fontSize = cash ? 26.5f : 32;
            Get<BindingMap>("quantity").gameObject.SetActive(!cash && quantity);
            Get<LayoutElement>("regularTop").flexibleHeight = quantity ? 74.5f : 109;
            Get<LayoutElement>("regularFrame").flexibleHeight = quantity ? 571 : 460;
            Get<LayoutElement>("regularBottom").flexibleHeight = quantity ? 74.5f : 151;
            SetRect((RectTransform)Get<GameButton>("cancel").transform,
                cash ? new Vector2(-169.5f, -211) : new Vector2(-159.18f, quantity ? -230 : -152.08f),
                cash ? new Vector2(195, 74) : new Vector2(205.64f, 67.84f));
            var confirm = (RectTransform)Get<GameButton>("confirm").transform;
            SetRect(confirm, cash ? new Vector2(99, -211) : new Vector2(109.025f, quantity ? -230 : -152.08f),
                cash ? new Vector2(340, 74) : new Vector2(310.05f, 67.84f));
            // This new composite button explicitly owns its caption/price columns in both modes.
            float h = confirm.rect.height;
            var plate = Get<Image>("costPlate");
            var icon = Get<Image>("currencyIcon");
            bool showIcon = !free && (!cash || voucher);
            icon.gameObject.SetActive(showIcon);
            plate.material = cash ? Root.GetComponent<Image>().material : regularPlate;
            plate.color = cash ? new Color32(255, 255, 255, 161) : regularPlateColor;
            plate.pixelsPerUnitMultiplier = cash ? 1.32f : regularPlatePixels;
            var price = Get<GameText>("price");
            price.fontSize = cash ? regularPriceSize * .94f : regularPriceSize;
            ButtonDefaultLayout.FitAmount(price, price.fontSize);
            // The shared gold button centres the label rect again during layout.
            float lift = cash ? 1.8f : singleArtifact ? 3f : 0f;
            Get<GameText>("cancelLabel").margin = regularCancelMargin + new Vector4(0, -lift, 0, lift);
            if (cash)
            {
                SetRect(plate.rectTransform, new Vector2(-74, 1), new Vector2(149, 42));
                SetRect(icon.rectTransform, new Vector2(-124, 1), new Vector2(40, 37));
                SetRect(price.rectTransform, new Vector2(showIcon ? -54 : -74, 1), new Vector2(showIcon ? 94 : 134, 36));
                SetRect(Get<GameText>("confirmLabel").rectTransform, new Vector2(75, 2), new Vector2(141, h));
                return;
            }
            // Regular footer at 720 design height, from the 09:02 and 08:35 shop frames.
            SetRect(plate.rectTransform, new Vector2(-70, 2), new Vector2(138, 36));
            SetRect(icon.rectTransform, new Vector2(-119, 3), new Vector2(37, 39));
            SetRect(price.rectTransform, new Vector2(free ? -70 : -58, 2), new Vector2(free ? 120 : 82, 32));
            SetRect(Get<GameText>("confirmLabel").rectTransform, new Vector2(68, 3), new Vector2(136, h));
        }

        void SetButtonSkins(bool cash)
        {
            var cancel = Get<GameButton>("cancel");
            var confirm = Get<GameButton>("confirm");
            var cancelImage = (Image)cancel.targetGraphic;
            var confirmImage = (Image)confirm.targetGraphic;
            if (!cachedSkins)
            {
                regularCancel = cancelImage.sprite; regularConfirm = confirmImage.sprite;
                regularCancelStates = cancel.spriteState; regularConfirmStates = confirm.spriteState;
                regularCancelPixels = cancelImage.pixelsPerUnitMultiplier; regularConfirmPixels = confirmImage.pixelsPerUnitMultiplier;
                var plate = Get<Image>("costPlate");
                regularPlatePixels = plate.pixelsPerUnitMultiplier;
                regularPlate = plate.material;
                regularPlateColor = plate.color;
                regularTitle = Get<GameText>("title").fontSharedMaterial;
                regularPriceSize = Get<GameText>("price").fontSize;
                regularCancelMargin = Get<GameText>("cancelLabel").margin;
                cachedSkins = true;
            }
            Apply(cancel, cancelImage, regularCancel, regularCancelStates, regularCancelPixels, "cashCancelSkin", "cashCancelPressed");
            Apply(confirm, confirmImage, regularConfirm, regularConfirmStates, regularConfirmPixels, "cashConfirmSkin", "cashConfirmPressed");

            void Apply(GameButton button, Image image, Sprite normal, SpriteState states, float pixels, string skin, string pressed)
            {
                if (cash)
                {
                    var source = Get<Image>(skin);
                    normal = source.sprite; pixels = source.pixelsPerUnitMultiplier;
                    states.pressedSprite = Get<Image>(pressed).sprite;
                }
                image.overrideSprite = null;
                image.sprite = normal; image.pixelsPerUnitMultiplier = pixels;
                button.spriteState = states;
            }
        }

        internal static void SetRewardFrame(BindingMap row, Sprite grade, bool portrait)
        {
            var frame = row.Require<Image>("grade");
            frame.sprite = grade;
            frame.enabled = !portrait;
            row.Require<Image>("portrait").gameObject.SetActive(portrait);
            row.Require<Image>("portraitBase").gameObject.SetActive(portrait);
            if (!portrait) return;
            // The round portrait supplies the top of this card. Keep the lower quantity tray.
            var tile = row.Require<Image>("tile");
            tile.type = Image.Type.Filled;
            tile.fillMethod = Image.FillMethod.Vertical;
            tile.fillOrigin = (int)Image.OriginVertical.Bottom;
            tile.fillAmount = .63f;
        }

        public void SetCashMetadata(string counter, string remaining, bool hasBonus)
        {
            Get<Image>("cashCounterFrame").gameObject.SetActive(hasBonus);
            var count = Get<GameText>("cashCounter");
            count.text = counter; count.gameObject.SetActive(hasBonus);
            var rest = Get<GameText>("cashRemaining");
            rest.text = remaining; rest.gameObject.SetActive(!string.IsNullOrEmpty(remaining));
        }

        static void SetRect(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
