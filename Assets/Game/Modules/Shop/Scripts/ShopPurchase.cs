using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Shop
{
    public sealed class ShopPurchase : UIBaseView
    {
        bool cachedSkins;
        Sprite regularCancel, regularConfirm;
        SpriteState regularCancelStates, regularConfirmStates;
        float regularCancelPixels, regularConfirmPixels;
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

        public void SetPresentation(bool cash, bool quantity,bool voucher=false,bool free=false)
        {
            // This view is reused for both sheets. The inset cash dialog lifts
            // black slightly while the full-width quantity selector keeps it black.
            Root.GetComponent<Image>().color = cash
                ? new Color32(13, 13, 13, 242)
                : new Color32(0, 0, 0, 226);
            SetButtonSkins(cash);
            Get<GameObject>("regular").SetActive(!cash);
            Get<GameObject>("cash").SetActive(cash);
            SetRect(Get<GameText>("title").rectTransform, new Vector2(0, cash ? 281 : 205), new Vector2(720, 48));
            Get<GameText>("title").fontSize = cash ? 28 : 32;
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
            float w = confirm.rect.width, h = confirm.rect.height;
            SetRect(Get<Image>("costPlate").rectTransform, new Vector2(-.23f * w, 0), new Vector2(.48f * w, .64f * h));
            var icon = Get<Image>("currencyIcon");
            icon.gameObject.SetActive(!free&&(!cash||voucher));
            SetRect(icon.rectTransform, new Vector2(-.39f * w, 0), new Vector2(.18f * w, .76f * h));
            bool noCurrency=free||(cash&&!voucher);
            SetRect(Get<GameText>("price").rectTransform, new Vector2((noCurrency ? -.23f : -.15f) * w, 0), new Vector2((noCurrency ? .48f : .34f) * w, .76f * h));
            SetRect(Get<GameText>("confirmLabel").rectTransform, new Vector2(.31f * w, 0), new Vector2(.34f * w, h));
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
