#if UNITY_EDITOR
using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class ShopLoadHintTests
    {
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => key == "commerce.owned" ? "持有{0}" : key;
        }

        sealed class Surface : IDisposable
        {
            internal readonly GameObject Root;
            internal readonly BindingMap Map;
            internal readonly TaskCompletionSource<ShopPageDto> Pending = new TaskCompletionSource<ShopPageDto>();
            internal readonly BindingScope First = new BindingScope(CancellationToken.None);
            internal readonly BindingScope Second = new BindingScope(CancellationToken.None);
            internal readonly WalletBuyBinder Binder;
            internal int Reads;
            internal Task Opening;
            internal Surface()
            {
                Root = UnityEngine.Object.Instantiate(AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/WalletBuy.prefab"));
                Map = Root.GetComponent<BindingMap>();
                foreach (var button in Root.GetComponentsInChildren<GameButton>(true)) button.FeedbackSound = GameUiFeedback.Sound.Silent;
                Binder = new WalletBuyBinder(new WalletBuy(Map), new Labels(), new ShopIntents(),
                    (_, __) => ++Reads == 1 ? Pending.Task : Task.FromResult(Page()),
                    (_, __) => throw new InvalidOperationException("A loading test must not submit a purchase."));
            }
            internal Task Open(BindingScope owner) => Binder.OpenAsync(owner, "flags", () => Task.CompletedTask);
            internal GameToast Toast => GameToast.ForInstance(Map.Require<GameObject>("messageChrome"));
            internal string Status => Toast.Root.activeInHierarchy ? Toast.Message.text : "";
            public void Dispose()
            {
                First.Dispose(); Second.Dispose(); Pending.TrySetResult(Page());
                if (Opening != null) _ = Opening.ContinueWith(task => { _ = task.Exception; }, TaskScheduler.Default);
                UnityEngine.Object.DestroyImmediate(Root);
            }
        }

        [UnityTest]
        // 检查慢网期间互斥且不弹提示，无参数，返回 IEnumerator 等待账户读请求结束。
        public IEnumerator WalletReadLocksImmediatelyAndStaysQuiet()
        {
            using var surface = new Surface();
            surface.Opening = surface.Open(surface.First);
            Assert.That(surface.Reads, Is.EqualTo(1));
            Assert.That(surface.Map.Require<GameButton>("confirm").interactable, Is.False);
            yield return new WaitForSecondsRealtime(.10f);
            Assert.That(surface.Status, Is.Empty, "A pending read must not flash its loading hint before the shared delay.");
            yield return new WaitForSecondsRealtime(DelayedLoadingHint.DelayMilliseconds / 1000f + .08f);
            Assert.That(surface.Status, Is.Empty, "等待不占用错误和到账提示通道。");
            Assert.That(surface.Map.Require<GameText>("status").text,Is.Empty);
            surface.Pending.SetResult(Page());
            yield return Finished(surface.Opening); surface.Opening.GetAwaiter().GetResult();
            Assert.That(surface.Status, Is.Empty, "Completing the read owns the terminal status immediately.");
            Assert.That(surface.Map.Require<GameButton>("confirm").interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator WalletReadFailureUsesTheBottomToastAndHidesOnClose()
        {
            using var surface=new Surface();
            surface.Opening=surface.Open(surface.First);
            surface.Pending.SetException(new System.IO.IOException());
            yield return Finished(surface.Opening);
            surface.Opening.GetAwaiter().GetResult();
            Assert.That(surface.Status,Is.EqualTo("shop.network"));
            Assert.That(surface.Map.Require<GameText>("status").text,Is.Empty);
            Assert.That(surface.Toast.Root.transform.GetSiblingIndex(),Is.EqualTo(surface.Root.transform.childCount-1));
            surface.First.Dispose();
            Assert.That(surface.Toast.Root.activeSelf,Is.False);
        }

        [UnityTest]
        public IEnumerator ClosedWalletCannotPublishAnOldHintIntoTheNewOpening()
        {
            using var surface = new Surface();
            surface.Opening = surface.Open(surface.First);
            yield return null;
            surface.First.Dispose();
            var next = surface.Open(surface.Second);
            yield return Finished(next); next.GetAwaiter().GetResult();
            Assert.That(surface.Status, Is.Empty);
            yield return new WaitForSecondsRealtime(DelayedLoadingHint.DelayMilliseconds / 1000f + .08f);
            Assert.That(surface.Status, Is.Empty, "The canceled opening's timer must never replace the new terminal state.");
            surface.Pending.SetResult(Page());
            yield return Finished(surface.Opening);
            Assert.That(surface.Opening.IsCanceled, Is.True);
            Assert.That(surface.Status, Is.Empty);
        }

        static ShopPageDto Page() => new ShopPageDto { revision = "fixture", offers = new[]
        {
            new ShopOfferDto { id = "flags.friendship", name = "flags", material = "flags", payment = "exchange", currency = "friendship", price = 1, quantity = 5, maxQuantity = 1, period = "none" },
            new ShopOfferDto { id = "flags.skystones", name = "flags", material = "flags", payment = "exchange", currency = "skystones", price = 1, quantity = 5, maxQuantity = 1, period = "none" }
        }, currencies = new[] { new ShopCurrencyDto { id = "friendship", balance = 20 }, new ShopCurrencyDto { id = "skystones", balance = 20 } } };

        static IEnumerator Finished(Task task)
        {
            float end = Time.realtimeSinceStartup + 5;
            while (!task.IsCompleted) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end)); yield return null; }
        }
    }
}
#endif
