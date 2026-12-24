#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Mail;
using AstralOath.Client.Shop;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    // Candidate only: no Unity execution has been performed for this handoff.
    // The real navigation method, registry, prefab, visual Binder and audio player
    // are exercised. The receipt is local display input; no HTTP or inventory write.
    public sealed class PurchaseAudioTests
    {
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => key;
        }

        internal sealed class LocalAssets : IAssetService
        {
            internal readonly AudioClip Cue = Assets.LoadAssetAtPath<AudioClip>(
                "Assets/Game/Modules/Mail/Res/Sounds/SingleReward.wav");
            internal int CueLoads, IconLoads, IconReleases;

            public Task<T> LoadAsync<T>(string address, BindingScope owner) where T : Object
            {
                owner.Token.ThrowIfCancellationRequested();
                if (address == SingleItemReward.Address)
                    return Task.FromResult(Assets.LoadAssetAtPath<T>("Assets/Game/Common/Res/Prefab/SingleItemReward.prefab"));
                if (address == WalletBuy.Address)
                {
                    IconLoads++; owner.Add(() => IconReleases++);
                    return Task.FromResult(Assets.LoadAssetAtPath<T>("Assets/Game/Modules/Shop/Res/Prefab/WalletBuy.prefab"));
                }
                Assert.That(address, Is.EqualTo(UiAudioPlayback.ClipAddress("SingleReward")),
                    "Reuse the source ui-gain_rare_0 clip, not an unrelated click or synthesized cue.");
                Assert.That(typeof(T), Is.EqualTo(typeof(AudioClip)));
                CueLoads++;
                return Task.FromResult(Cue as T);
            }
        }

        [UnityTest]
        public IEnumerator ConfirmedShopGrantStartsOneSourceCueAndReleasesItWithTheRewardOwner()
        {
            var navigationType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("AstralOath.Client.FoundationDemo.StartupNavigation"))
                .FirstOrDefault(type => type != null);
            Assert.That(navigationType, Is.Not.Null);
            var navigation = FormatterServices.GetUninitializedObject(navigationType);
            var canvas = new GameObject("PurchaseAudioFixture", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            var registry = new UIViewRegistry(); registry.Register<SingleItemReward>();
            var assets = new LocalAssets();
            Assert.That(assets.Cue, Is.Not.Null);
            Set("parent", canvas.transform); Set("views", registry); Set("assets", assets);

            using var owner = new BindingScope(CancellationToken.None);
            var icon = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * .5f, 100);
            var quote = new ShopOfferDto { id = "flags.friendship", material = "flags", quantity = 5,
                currency = "friendship", price = 100, payment = "exchange" };
            var receipt = new ShopReceiptDto { requestId = "LocalConfirmedReceipt", offerId = quote.id, quantity = 1 };
            var grant = (ShopGrant)Activator.CreateInstance(typeof(ShopGrant), Fields, null,
                new object[] { receipt, quote, icon, new Labels() }, null);
            quote.material = "changed-after-confirmation"; quote.id = "changed-after-confirmation";
            Assert.That(grant.Resource, Is.EqualTo("flags"));
            Assert.That(grant.OfferId, Is.EqualTo("flags.friendship"));
            var provider = typeof(UiAudioPlayback).GetProperty("AcquireClipLease", BindingFlags.Static | BindingFlags.Public);
            var previous = (Func<AudioClip, Action>)provider.GetValue(null);
            var initial = Object.FindObjectsOfType<UiAudioPlayback>().ToHashSet();
            int started = 0, released = 0;
            Task showing = null;
            UiAudioPlayback.AcquireClipLease = clip =>
            {
                var inherited = previous?.Invoke(clip);
                if (clip != assets.Cue) return inherited;
                started++;
                // Observe a real playback while keeping this automated fixture silent.
                foreach (var playback in Object.FindObjectsOfType<UiAudioPlayback>().Where(value => !initial.Contains(value)))
                {
                    var source = playback.GetComponent<AudioSource>();
                    if (source && source.clip == clip) source.mute = true;
                }
                return () => { inherited?.Invoke(); released++; };
            };
            try
            {
                showing = (Task)navigationType.GetMethod("ShowShopRewardAsync", Fields)
                    .Invoke(navigation, new object[] { grant, owner.Token });
                yield return null;
                var visuals = canvas.GetComponentsInChildren<BindingMap>(true)
                    .Where(IsReward).ToArray();
                Assert.That(visuals.Any(map => map.gameObject.activeInHierarchy), Is.True,
                    "The actual blue-bar visual must already be open; an asset-load or setup failure is not this audio RED.");
                var top = visuals.Single(map => map.gameObject.activeInHierarchy);
                var tile = top.Require<BindingMap>("item");
                Assert.That(tile.Require<Image>("frame").sprite, Is.SameAs(ItemFrames.Resolve(top, grant.Resource)));
                Assert.That(tile.Require<GameText>("quantity").text, Is.EqualTo("5"));
                Assert.That(started, Is.EqualTo(1),
                    "A confirmed purchase currently opens its original blue bar without starting the source gain cue.");
                Assert.That(assets.CueLoads, Is.EqualTo(1), "The reward scope owns the original audio load independently of the closed purchase.");
                Assert.That(assets.IconLoads, Is.EqualTo(1), "The closed popup's raw Sprite is replaced by an independent source lease.");
                Assert.That(assets.IconReleases, Is.Zero);
                Assert.That(released, Is.Zero);
                owner.Dispose();
                yield return new WaitForSecondsRealtime(UiAudioPlayback.FadeSeconds + .10f);
                yield return null;
                Assert.That(released, Is.EqualTo(1), "Cancellation must fade and release the reward's own cue exactly once.");
                Assert.That(assets.IconReleases, Is.EqualTo(1));
                Assert.That(Object.FindObjectsOfType<UiAudioPlayback>().Where(value => !initial.Contains(value)), Is.Empty);
                Assert.That(showing.IsCompleted, Is.True);
                showing.GetAwaiter().GetResult();
            }
            finally
            {
                owner.Dispose();
                UiAudioPlayback.AcquireClipLease = previous;
                foreach (var playback in Object.FindObjectsOfType<UiAudioPlayback>().Where(value => !initial.Contains(value)))
                    Object.DestroyImmediate(playback.gameObject);
                if (showing?.IsFaulted == true) _ = showing.Exception;
                Object.DestroyImmediate(icon);
                Object.DestroyImmediate(canvas);
            }

            void Set(string name, object value) => navigationType.GetField(name, Fields).SetValue(navigation, value);
        }

        static bool IsReward(BindingMap map)
        {
            try { return map.Require<Image>("effect") && map.Require<GameText>("kind") && map.Require<GameText>("text"); }
            catch (InvalidOperationException) { return false; }
        }
    }
}
#endif
