#if UNITY_EDITOR
using System;
using System.IO;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class OpacityTests
    {
        // Sample the actual prefab dismiss surface, independent of actors, fonts and animation.
        // The same element is the click target, so a second graphic cannot satisfy the test.
        [TestCase("HeroInformation", "close", true)]
        [TestCase("ArtifactInformation", "close", false)]
        [TestCase("HeroInventory", "outside", true)]
        [TestCase("SingleSlotEquipment", "dismiss", true)]
        public void DetailBackdropMatchesWhiteAcrossTheViewport(string prefab, string key, bool gradient)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a render device.");
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/" + prefab + ".prefab").GetComponent<BindingMap>();
            if (key == "outside") source = source.Require<BindingMap>("artifactHeroEquipment");
            var button = source.Require<GameButton>(key);
            foreach (var size in new[] { new Vector2Int(2348,1320), new Vector2Int(2464,1200), new Vector2Int(1536,1152) })
            {
                using var render = new AnchorRenderScope(size);
                var control = Object.Instantiate(button, render.Root.transform, false);
                control.gameObject.SetActive(true);
                Assert.That(control.targetGraphic.raycastTarget, Is.True);
                render.Camera.backgroundColor = Color.white;
                render.Layer();
                Canvas.ForceUpdateCanvases();
                var previous = RenderTexture.active;
                var sample = new Texture2D(1,1,TextureFormat.RGB24,false);
                try
                {
                    render.Camera.Render();
                    RenderTexture.active = render.Target;
                    int Red(float x, float y)
                    {
                        sample.ReadPixels(new Rect((int)(size.x*x),(int)(size.y*y),1,1),0,0);
                        sample.Apply();
                        return ((Color32)sample.GetPixel(0,0)).r;
                    }
                    int corner = Red(.05f,.955f), side = Red(.05f,.5f), middle = Red(.5f,.5f);
                    Debug.Log($"Detail surface {prefab} {size} corner={corner} side={side} middle={middle}");
                    if (size.x == 2348) CaptureOverReference(render, prefab);
                    Assert.That(corner, Is.EqualTo(gradient ? 61 : 127).Within(5), prefab + " corner");
                    Assert.That(side, Is.EqualTo(gradient ? 79 : 127).Within(5), prefab + " side");
                    Assert.That(middle, Is.EqualTo(128).Within(5), prefab + " centre");
                }
                finally
                {
                    RenderTexture.active = previous;
                    Object.DestroyImmediate(sample);
                }
            }
        }

        [TestCase("MailWindow", 60)]
        [TestCase("ShopRegular", 29)]
        [TestCase("ShopCash", 25)]
        public void OpenAndReuseOverlaysRetainTheirOwnBackdrop(string state, int expectedWhite)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a render device.");
            using var render = new AnchorRenderScope(new Vector2Int(2348,1320));
            render.Camera.backgroundColor = Color.white;
            bool mail = state == "MailWindow";
            string path = mail ? "Mail/Res/Prefab/MailWindow" : "Shop/Res/Prefab/ShopPurchase";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/" + path + ".prefab");
            Image shade;
            if (mail)
            {
                var detail = prefab.GetComponent<BindingMap>().Require<GameObject>("detail");
                shade = Object.Instantiate(detail,render.Root.transform,false).GetComponent<Image>();
            }
            else
            {
                var root = Object.Instantiate(prefab,render.Root.transform,false);
                var purchase = new AstralOath.Client.Shop.ShopPurchase(root.GetComponent<BindingMap>());
                bool cash = state == "ShopCash";
                purchase.SetPresentation(!cash, cash);
                purchase.SetPresentation(cash, !cash);
                shade = purchase.Root.GetComponent<Image>();
            }
            shade.gameObject.SetActive(true);
            render.Layer();
            Canvas.ForceUpdateCanvases();
            var previous = RenderTexture.active;
            var pixel = new Texture2D(1,1,TextureFormat.RGB24,false);
            try
            {
                render.Camera.Render();
                RenderTexture.active = render.Target;
                pixel.ReadPixels(new Rect(117,1260,1,1),0,0);
                pixel.Apply();
                int actual = ((Color32)pixel.GetPixel(0,0)).r;
                Debug.Log($"Opened {state} corner={actual}");
                CaptureOverReference(render, state);
                Assert.That(actual, Is.EqualTo(expectedWhite).Within(5), state);
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(pixel);
            }
        }

        static void CaptureOverReference(AnchorRenderScope render, string prefab)
        {
            var input = Environment.GetEnvironmentVariable("ASTRAL_OPACITY_SOURCE");
            var output = Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
            if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(output)) return;
            var file = Path.Combine(input, prefab + ".png");
            if (!File.Exists(file)) return;
            var texture = new Texture2D(2,2,TextureFormat.RGB24,false);
            try
            {
                Assert.That(texture.LoadImage(File.ReadAllBytes(file)), Is.True);
                var background = new GameObject("Sample", typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
                var rect = background.rectTransform;
                rect.SetParent(render.Root.transform,false);
                rect.SetAsFirstSibling();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                background.texture = texture;
                background.raycastTarget = false;
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame { state = prefab + "Shade",
                    crop = new Rect(0,0,render.Resolution.x,render.Resolution.y) },output,null);
            }
            finally { Object.DestroyImmediate(texture); }
        }
    }
}
#endif
