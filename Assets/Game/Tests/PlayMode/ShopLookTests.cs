#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    // Frame80 is2608x1200 with144px recording gutter: actual viewport2464x1200.
    // These are real prefab/Binder node/skin contracts, not a new rendered visual-pass claim.
    public sealed class ShopLookTests
    {
        const string Shop = "Assets/Game/Modules/Shop/Res/Prefab/";
        const string Common = "Assets/Game/Common/Res/";

        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => key;
        }

        sealed class Source : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                Assert.That(address, Is.EqualTo(ShopWindow.Address));
                return Task.FromResult(Assets.LoadAssetAtPath<T>(Shop + "ShopWindow.prefab"));
            }
        }

        sealed class Fixture : IDisposable
        {
            readonly GameObject canvas;
            readonly BindingScope lifetime = new BindingScope(default);
            internal readonly WindowCoordinator Windows;
            internal readonly ShopWindowBinder Binder;
            internal readonly BindingMap Map;
            internal readonly RectTransform Root;
            internal Fixture()
            {
                // Explicit design rectangle, independent of the Editor GameView resolution.
                // The actual runtime ShopLayout and native grid still own all child rectangles.
                canvas = new GameObject("ShopLookCanvas", typeof(RectTransform), typeof(Canvas));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(2217.6f, 1080);
                Windows = new WindowCoordinator(lifetime.Token);
                var registry = new UIViewRegistry(); registry.Register<ShopWindow>();
                var creating = registry.CreateAsync<ShopWindow>(new Source(), canvas.transform, lifetime);
                Assert.That(creating.IsCompleted, Is.True, "Local asset lookup must complete synchronously.");
                var view = creating.GetAwaiter().GetResult();
                Map = view.Root.GetComponent<BindingMap>(); Root = (RectTransform)view.Root.transform;
                foreach (var button in Map.GetComponentsInChildren<GameButton>(true)) button.FeedbackSound = GameUiFeedback.Sound.Silent;
                Binder = new ShopWindowBinder(view, new Labels(), Windows, new ShopExchangeRequests(),
                    _ => throw new InvalidOperationException("Legacy catalog is outside this local presentation contract."),
                    (_, __, ___) => throw new InvalidOperationException("No purchase is allowed."), () => Task.CompletedTask);
                Binder.Navigate = (_, __) => Task.CompletedTask;
                Binder.ConfigureCommerce(new ShopIntents(), (category, _) => Task.FromResult(Quote(category)),
                    (_, __) => throw new InvalidOperationException("No economic write is allowed."), "normal");
            }
            internal Task Open() => Windows.ShowPageAsync(Binder.OpenAsync);
            internal IEnumerator Category(string category)
            {
                yield return Wait(Binder.ChangeCategoryAsync(category, lifetime.Token));
                yield return Settle(Root);
            }
            public void Dispose()
            {
                Windows.Dispose(); lifetime.Dispose(); Object.DestroyImmediate(canvas);
            }
        }

        static ShopPageDto Quote(string category)
        {
            bool cash = category == "skystones";
            return new ShopPageDto { revision = "LocalShopLook", category = category, balance = 100,
                offers = new[] { new ShopOfferDto { id = cash ? "skystones.30" : "normal.energy", name = "LocalProduct",
                    material = cash ? "skystones" : "energy", quantity = cash ? 30 : 40, bonusQuantity = cash ? 30 : 0,
                    price = cash ? 600 : 100, displayPrice = "6", currency = cash ? "CNY" : "friendship",
                    period = "none", payment = cash ? "cash" : "exchange", maxQuantity = cash ? 0 : 1 } },
                currencies = new[] { new ShopCurrencyDto { id = "friendship", balance = 500 },
                    new ShopCurrencyDto { id = "leaf", balance = 88 }, new ShopCurrencyDto { id = "skystones", balance = 100 },
                    new ShopCurrencyDto { id = "gold", balance = 100000 }, new ShopCurrencyDto { id = "energy", balance = 150, naturalCap = 150 } } };
        }

        [UnityTest]
        public IEnumerator SidebarStartsAtLevelPacksAndKeepsReferenceOrderAcrossCategories()
        {
            using var fixture = new Fixture(); yield return Wait(fixture.Open()); yield return Settle(fixture.Root);
            foreach (string category in new[] { "normal", "skystones", "arena", "packs", "normal" })
            {
                yield return fixture.Category(category);
                var featured = new[] { fixture.Map.Require<GameButton>("featured1"), fixture.Map.Require<GameButton>("featured2") };
                Assert.That(featured.Any(button => button.gameObject.activeInHierarchy), Is.False);
                var rows = new[] { fixture.Map.Require<GameButton>("packages").transform, fixture.Map.Require<GameButton>("charge").transform,
                    fixture.Map.Require<GameButton>("store").transform, fixture.Map.Require<GameButton>("exchange").transform,
                    fixture.Map.Require<GameButton>("skin").transform, fixture.Map.Require<GameButton>("events").transform };
                for (int i = 1; i < rows.Length; i++)
                    Assert.That(Pixels(fixture.Root, (RectTransform)rows[i]).center.y,
                        Is.GreaterThan(Pixels(fixture.Root, (RectTransform)rows[i - 1]).center.y + 70), "Original sidebar order must remain distinct.");
                Assert.That(Pixels(fixture.Root, (RectTransform)fixture.Map.Require<GameButton>("store").transform).center.y,
                    Is.EqualTo(504).Within(4), "Do not leave a gap where the featured row was removed.");
            }
        }

        [UnityTest]
        public IEnumerator FourStoreTabsAndLevelPacksRequestSeparateCatalogs()
        {
            using var fixture = new Fixture();
            string requested = null;
            fixture.Binder.ConfigureCommerce(new ShopIntents(), (category, _) =>
            {
                requested = category;
                return Task.FromResult(Quote(category));
            }, (_, __) => throw new InvalidOperationException(), "normal");
            yield return Wait(fixture.Open());
            var pointer = new PointerEventData(null) { button = PointerEventData.InputButton.Left };
            foreach (var pair in new[] { ("catalogTab1","sky"), ("catalogTab2","transmit"), ("catalogTab3","powder"),
                ("catalogTab0","normal"), ("packages","packs"), ("store","normal"), ("exchange","arena") })
            {
                var button=fixture.Map.Require<GameButton>(pair.Item1);
                Assert.That(button.isActiveAndEnabled,Is.True,pair.Item1);
                button.OnPointerClick(pointer);
                yield return Settle(fixture.Root);
                Assert.That(requested,Is.EqualTo(pair.Item2));
                int tabs = Enumerable.Range(0,6).Count(i=>fixture.Map.Require<GameButton>("catalogTab"+i).gameObject.activeInHierarchy);
                Assert.That(tabs,Is.EqualTo(requested=="arena"?0:requested=="packs"?1:4));
            }
        }

        [UnityTest]
        public IEnumerator VoucherOrdersUseAuthoritativeGrantsAndOnlyTheFirstOrderShowsBonus()
        {
            using var fixture=new Fixture();
            int orders=0;
            ShopGrant grant=null;
            ShopPageDto Catalog()
            {
                var page=Quote("skystones");
                var offer=page.offers[0];
                offer.id="skystones.60";
                offer.currency="voucher";offer.payment="exchange";
                offer.price=6;offer.quantity=60;offer.bonusQuantity=orders==0?60:0;
                offer.maxQuantity=orders<2?1:0;
                page.currencies=new[]{new ShopCurrencyDto{id="voucher",balance=12-6*orders,revision=orders}};
                return page;
            }
            fixture.Binder.PurchaseReceived=g=>{grant=g;return Task.CompletedTask;};
            fixture.Binder.ConfigureCommerce(new ShopIntents(),(_,__)=>Task.FromResult(Catalog()),(command,_)=>
            {
                orders++;
                return Task.FromResult(new ShopReceiptDto{
                    requestId=command.requestId,offerId=command.offerId,quantity=command.quantity,page=Catalog(),
                    rewards=new[]{new ShopRewardDto{id="skystones",quantity=orders==1?120:60}}
                });
            },"skystones");
            yield return Wait(fixture.Open());yield return Settle(fixture.Root);
            var purchase=fixture.Map.Require<BindingMap>("purchase");
            float firstTop=float.NaN;
            for(int i=0;i<3;i++)
            {
                var row=fixture.Map.Require<ScrollRect>("list").content.Cast<Transform>()
                    .Single(t=>t.gameObject.activeSelf).GetComponent<BindingMap>();
                Assert.That(row.Require<GameObject>("cashBonus").activeSelf,Is.EqualTo(i==0));
                var top=Pixels(fixture.Root,row.Require<Image>("productFrame").rectTransform).yMin;
                if(i==0)firstTop=top;
                else Assert.That(top,Is.EqualTo(firstTop).Within(1),"Removing the last bonus ribbon must not move the paid cards.");
                row.Require<GameButton>("action").onClick.Invoke();
                yield return Settle(fixture.Root);
                Assert.That(purchase.Require<Image>("currencyIcon").sprite,Is.SameAs(fixture.Map.Require<Image>("art.voucher").sprite));
                Assert.That(purchase.Require<GameText>("price").text,Is.EqualTo("6"));
                Assert.That(purchase.Require<GameObject>("bonusRow").activeSelf,Is.EqualTo(i==0));
                var confirm=purchase.Require<GameButton>("confirm");
                Assert.That(confirm.interactable,Is.EqualTo(i<2));
                if(i<2)
                {
                    confirm.onClick.Invoke();yield return Settle(fixture.Root);
                    Assert.That(grant.Quantity,Is.EqualTo(i==0?120:60));
                    Assert.That(orders,Is.EqualTo(i+1));
                }
            }
        }

        [UnityTest]
        public IEnumerator SidebarPressKeepsItsArtAndChangesSelectionOnlyOnClick()
        {
            using var fixture = new Fixture(); yield return Wait(fixture.Open()); yield return Settle(fixture.Root);
            var pointer = new PointerEventData(null) { button = PointerEventData.InputButton.Left };
            AssertSelectedWeight("normal");
            var arenaTitle = fixture.Map.Require<GameText>("railTitle.arena");
            arenaTitle.fontStyle |= FontStyles.Italic;
            foreach (var rail in new[] { ("arena", "exchange"), ("skystones", "charge"), ("normal", "store") })
            {
                var selected = fixture.Map.Require<GameObject>("selectedRail." + rail.Item1);
                var selection = selected.GetComponent<Image>();
                var title = fixture.Map.Require<GameText>("railTitle." + rail.Item1);
                var icon = fixture.Map.Require<Image>("railIcon." + rail.Item1);
                var button = fixture.Map.Require<GameButton>(rail.Item2);
                Exercise(false);
                button.OnPointerClick(pointer);
                yield return WaitUntilSelected();
                AssertSelectedWeight(rail.Item1);
                Assert.That(arenaTitle.fontStyle & FontStyles.Italic, Is.EqualTo(FontStyles.Italic));
                Exercise(true);

                void Exercise(bool wasSelected)
                {
                    Assert.That(selected.activeInHierarchy, Is.EqualTo(wasSelected));
                    Canvas.ForceUpdateCanvases();
                    var titleColor = title.canvasRenderer.GetColor();
                    var iconColor = icon.canvasRenderer.GetColor();
                    var selectionColor = selection.canvasRenderer.GetColor();
                    button.OnPointerEnter(pointer);
                    button.OnPointerDown(pointer);
                    Assert.That(title.canvasRenderer.GetColor(), Is.EqualTo(titleColor));
                    Assert.That(icon.canvasRenderer.GetColor(), Is.EqualTo(iconColor));
                    if (wasSelected) Assert.That(selection.canvasRenderer.GetColor(), Is.EqualTo(selectionColor));
                    Assert.That(selected.activeInHierarchy, Is.EqualTo(wasSelected));
                    button.OnPointerUp(pointer);
                    button.OnPointerExit(pointer);
                    Assert.That(selected.activeInHierarchy, Is.EqualTo(wasSelected));
                }

                IEnumerator WaitUntilSelected()
                {
                    float limit = Time.realtimeSinceStartup + 2f;
                    while (!selected.activeInHierarchy && Time.realtimeSinceStartup < limit) yield return null;
                    Assert.That(selected.activeInHierarchy, Is.True);
                    Assert.That(title.color, Is.EqualTo(Color.white));
                    Assert.That(icon.color, Is.EqualTo(Color.white));
                }
            }
            Assert.That(fixture.Map.Require<GameButton>("refresh").KeepBrightnessOnPress, Is.False);

            void AssertSelectedWeight(string expected)
            {
                foreach (string category in new[] { "arena", "normal", "skystones" })
                {
                    var label = fixture.Map.Require<GameText>("railTitle." + category);
                    Assert.That(label.fontStyle & FontStyles.Bold,
                        Is.EqualTo(category == expected ? FontStyles.Bold : FontStyles.Normal), category);
                }
            }
        }

        [UnityTest]
        public IEnumerator NormalFooterReusesTheOriginalInfoSpriteAfterCashRoundTrip()
        {
            using var fixture = new Fixture(); yield return Wait(fixture.Open()); yield return Settle(fixture.Root);
            var original = fixture.Map.Require<GameObject>("seasonNote").GetComponentsInChildren<Image>(true).Single(image => image.sprite);
            foreach (string category in new[] { "normal", "skystones", "normal" })
            {
                yield return fixture.Category(category);
                var note = fixture.Map.Require<GameObject>("inspectionNote");
                Assert.That(note.activeInHierarchy, Is.EqualTo(category == "normal"));
                if (category != "normal") continue;
                var icons = fixture.Map.GetComponentsInChildren<Image>(true)
                    .Where(image => image.gameObject.activeInHierarchy && image.enabled && image.sprite == original.sprite).ToArray();
                Assert.That(icons.Length, Is.EqualTo(1), "Frame80 long-press note includes the existing circular i source sprite.");
                Assert.That(icons[0].raycastTarget, Is.False);
                var rect = Pixels(fixture.Root, icons[0].rectTransform);
                Assert.That(rect.width, Is.InRange(29, 46)); Assert.That(rect.center.y, Is.InRange(1115, 1155));
            }
        }

        [UnityTest]
        public IEnumerator NormalCardsUseTheirOwnReferenceInsetWithoutMovingCashCards()
        {
            using var fixture = new Fixture(); yield return Wait(fixture.Open()); yield return Settle(fixture.Root);
            float cashLeft = float.NaN;
            foreach (string category in new[] { "skystones", "normal", "skystones", "normal" })
            {
                yield return fixture.Category(category);
                var content = fixture.Map.Require<ScrollRect>("list").content;
                var card = content.Cast<Transform>().Where(node => node.gameObject.activeSelf)
                    .Select(node => node.GetComponent<BindingMap>()).Single(map => map);
                float left = Pixels(fixture.Root, (RectTransform)card.transform).xMin;
                if (category == "skystones")
                {
                    // The source frame has a transparent outside feather: the current
                    // visible515px edge corresponds to this511px native cell origin.
                    Assert.That(left, Is.EqualTo(511).Within(1), "Keep the existing cash origin instead of globally shifting the shared list.");
                    if (!float.IsNaN(cashLeft)) Assert.That(left, Is.EqualTo(cashLeft).Within(.003f));
                    cashLeft = left;
                }
                else Assert.That(left - cashLeft, Is.EqualTo(52).Within(3),
                    "Frame80 normal visible edge is about566px, cash515px. Compare native cells with the same source feather rather than mistaking the sprite rectangle for visible ink.");
            }
        }

        [Test]
        public void WalletFooterReusesTheOriginalStoreScalesSprite()
        {
            var wallet = Assets.LoadAssetAtPath<GameObject>(Shop + "WalletBuy.prefab");
            var shop = Assets.LoadAssetAtPath<GameObject>(Shop + "ShopWindow.prefab");
            var source = shop.GetComponent<BindingMap>().Require<Image>("railIcon.normal").sprite;
            Assert.That(source, Is.Not.Null);
            var footer = wallet.GetComponent<BindingMap>().Require<GameText>("footer");
            var images = wallet.GetComponentsInChildren<Image>(true).Where(image => image.sprite == source
                && image.transform.IsChildOf(footer.transform.parent) && image.gameObject.activeSelf).ToArray();
            Assert.That(images.Length, Is.EqualTo(1), "Frame2/4/10 have a gold scales icon before the yellow same-product sentence.");
            Assert.That(images[0].raycastTarget, Is.False);
            Assert.That(images[0].color.r, Is.GreaterThan(images[0].color.b));
        }

        [Test]
        public void RegularPurchaseReusesRoundNormalAndPressedSkinsAfterCashMode()
        {
            var root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(Shop + "ShopPurchase.prefab"));
            try
            {
                var map = root.GetComponent<BindingMap>(); var view = new ShopPurchase(map);
                var confirm = map.Require<GameButton>("confirm"); var cancel = map.Require<GameButton>("cancel");
                foreach (bool quantity in new[] { false, true })
                {
                    view.SetPresentation(true, false); view.SetPresentation(false, quantity);
                    Skin(confirm, Common + "Textures/Popup/GreenRound.png", Common + "Textures/Popup/GreenRoundP.png");
                    var original = Assets.LoadAssetAtPath<GameObject>(Common + "Prefab/Styles/PopupGold/CancelButton.prefab")
                        .GetComponent<BindingMap>().Require<GameButton>("button");
                    Assert.That(((Image)cancel.targetGraphic).sprite, Is.SameAs(((Image)original.targetGraphic).sprite));
                    Assert.That(cancel.spriteState.pressedSprite, Is.SameAs(original.spriteState.pressedSprite));
                    Assert.That(map.Require<GameButton>("confirm"), Is.SameAs(confirm));
                    Assert.That(map.Require<GameButton>("cancel"), Is.SameAs(cancel));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void CashPurchaseUsesOriginalSmallCornerGoldAndGreenSkins()
        {
            var root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(Shop + "ShopPurchase.prefab"));
            try
            {
                var map = root.GetComponent<BindingMap>(); var view = new ShopPurchase(map);
                var cancel = map.Require<GameButton>("cancel"); var confirm = map.Require<GameButton>("confirm");
                view.SetPresentation(true, false);
                foreach (var pair in new[] { (Button: cancel, Path: "Gold/CancelButton.prefab"), (Button: confirm, Path: "GreenCost/ConfirmButton.prefab") })
                {
                    var source = Assets.LoadAssetAtPath<GameObject>(Common + "Prefab/Styles/" + pair.Path)
                        .GetComponent<BindingMap>().Require<GameButton>("button");
                    Assert.That(((Image)pair.Button.targetGraphic).sprite, Is.SameAs(((Image)source.targetGraphic).sprite), "Frame20/30 cash mode uses the existing source small-corner skin: " + pair.Path);
                    Assert.That(pair.Button.spriteState.pressedSprite, Is.SameAs(source.spriteState.pressedSprite));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void Skin(GameButton button, string normal, string pressed)
        {
            Assert.That(((Image)button.targetGraphic).sprite, Is.SameAs(Assets.LoadAssetAtPath<Sprite>(normal)), "Frame82 regular purchase has the source GreenR2 round silhouette.");
            Assert.That(button.spriteState.pressedSprite, Is.SameAs(Assets.LoadAssetAtPath<Sprite>(pressed)));
        }
        static Rect Pixels(RectTransform root, RectTransform rect)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            var points = corners.Select(root.InverseTransformPoint).ToArray(); float scale = 1200 / root.rect.height;
            return Rect.MinMaxRect((points.Min(p => p.x) - root.rect.xMin) * scale,
                (root.rect.yMax - points.Max(p => p.y)) * scale, (points.Max(p => p.x) - root.rect.xMin) * scale,
                (root.rect.yMax - points.Min(p => p.y)) * scale);
        }
        static IEnumerator Settle(RectTransform root)
        {
            Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate(root);
            yield return null; Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate(root);
            yield return null; Canvas.ForceUpdateCanvases();
        }
        static IEnumerator Wait(Task task)
        {
            float deadline = Time.realtimeSinceStartup + 5;
            while (!task.IsCompleted) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline)); yield return null; }
            task.GetAwaiter().GetResult();
        }
    }
}
#endif
