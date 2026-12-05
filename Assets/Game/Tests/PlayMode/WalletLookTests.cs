#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class WalletLookTests
    {
        sealed class Labels : ILocaleService
        {
            readonly JObject source = JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"));
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => (string)source["rows"].First(row => (string)row["key"] == key)["text"];
        }

        sealed class Surface : IDisposable
        {
            readonly GameObject canvas, cameraObject;
            internal readonly Camera Camera;
            internal readonly RenderTexture Target;
            internal readonly BindingMap Map;
            internal readonly string Folder;
            BindingScope scope;

            internal Surface()
            {
                Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null));
                string output = Environment.GetEnvironmentVariable("ASTRAL_WALLET_LOOK");
                Assert.That(output, Is.Not.Null.And.Not.Empty);
                Assert.That(Path.GetFullPath(output).StartsWith("D:", StringComparison.OrdinalIgnoreCase), Is.True);
                Folder = Path.Combine(output, "Wallet" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(Folder);
                canvas = new GameObject("WalletLookCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceCamera; canvas.GetComponent<Canvas>().planeDistance = 1;
                var scaler = canvas.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1;
                cameraObject = new GameObject("WalletLookCamera", typeof(Camera)); Camera = cameraObject.GetComponent<Camera>();
                Camera.enabled = false; Camera.clearFlags = CameraClearFlags.SolidColor; Camera.backgroundColor = Color.black; Camera.cullingMask = 1 << 30;
                Target = RenderTexture.GetTemporary(2464, 1200, 24); Camera.targetTexture = Target; canvas.GetComponent<Canvas>().worldCamera = Camera;
                var source = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/WalletBuy.prefab");
                Assert.That(source, Is.Not.Null);
                Map = Object.Instantiate(source, canvas.transform, false).GetComponent<BindingMap>();
                foreach (var button in Map.GetComponentsInChildren<GameButton>(true)) button.FeedbackSound = GameUiFeedback.Sound.Silent;
                Layer(canvas.transform);
            }

            internal Task Open(string resource)
            {
                scope?.Dispose(); scope = new BindingScope(default);
                var offers = JsonConvert.DeserializeObject<ShopOfferDto[]>(File.ReadAllText("Config/Shop/Wallet.json"));
                foreach (var offer in offers) offer.maxQuantity = 88;
                var quote = new ShopPageDto { revision = "LocalWalletLook", offers = offers, currencies = new[] {
                    new ShopCurrencyDto { id = "friendship", balance = 150948 }, new ShopCurrencyDto { id = "skystones", balance = 9458 },
                    new ShopCurrencyDto { id = "leaf", balance = 88 } } };
                return new WalletBuyBinder(new WalletBuy(Map), new Labels(), new ShopIntents(), (_, __) => Task.FromResult(quote),
                    (_, __) => throw new InvalidOperationException("The visual fixture must not dispatch a purchase."))
                    .OpenAsync(scope, resource, () => Task.CompletedTask);
            }

            internal void Crop(string name, Rect topLeft)
            {
                var previous = RenderTexture.active;
                var image = new Texture2D((int)topLeft.width, (int)topLeft.height, TextureFormat.RGB24, false);
                try
                {
                    RenderTexture.active = Target; image.ReadPixels(new Rect(topLeft.x, Target.height - topLeft.yMax, topLeft.width, topLeft.height), 0, 0); image.Apply();
                    var data = image.GetPixels32(); Assert.That(data.Count(pixel => pixel.r > 100 || pixel.g > 100 || pixel.b > 100), Is.GreaterThan(100), "Invalid black render.");
                    File.WriteAllBytes(Path.Combine(Folder, name + ".png"), image.EncodeToPNG());
                }
                finally { RenderTexture.active = previous; Object.DestroyImmediate(image); }
            }
            public void Dispose()
            {
                scope?.Dispose(); Camera.targetTexture = null; RenderTexture.ReleaseTemporary(Target);
                Object.DestroyImmediate(canvas); Object.DestroyImmediate(cameraObject);
            }
            static void Layer(Transform node) { node.gameObject.layer = 30; foreach (Transform child in node) Layer(child); }
        }

        [UnityTest]
        public IEnumerator WalletTilesKeepTheActualSourceSizeAndCurrencyGrade()
        {
            using var surface = new Surface(); var rows = new JArray(); var colors = new JArray();
            foreach (string resource in new[] { "flags", "energy" })
            {
                yield return Wait(surface.Open(resource)); yield return Render(surface);
                string[] currencies = resource == "flags" ? new[] { "friendship", "skystones" } : new[] { "leaf", "skystones" };
                for (int choice = 0; choice < 2; choice++)
                {
                    foreach (string kind in new[] { "cost", "grant" })
                    {
                        string currency = kind == "cost" ? currencies[choice] : resource;
                        var icon = surface.Map.Require<Image>(kind + "Icon" + choice);
                        var frame = icon.transform.parent.GetComponent<Image>(); Assert.That(frame, Is.Not.Null);
                        var size = Size(frame.rectTransform, surface.Camera); var iconSize = Size(icon.rectTransform, surface.Camera);
                        var expected = Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Shop/Res/Textures/Commerce/" + (currency == "skystones" || currency == "leaf" ? "ItemBlue" : "ItemBase") + ".png");
                        var count = surface.Map.Require<GameText>(kind + choice);
                        rows.Add(new JObject { ["resource"] = resource, ["choice"] = choice, ["role"] = kind, ["currency"] = currency,
                            ["frame"] = Assets.GetAssetPath(frame.sprite), ["actualFrameSha"] = Hash(frame.sprite), ["expectedFrameSha"] = Hash(expected),
                            ["frameSize"] = new JArray(size.x, size.y), ["iconSize"] = new JArray(iconSize.x, iconSize.y),
                            ["countBelongsToFrame"] = count.transform.parent == frame.transform,
                            ["countAnchorMin"] = new JArray(count.rectTransform.anchorMin.x, count.rectTransform.anchorMin.y),
                            ["countAnchorMax"] = new JArray(count.rectTransform.anchorMax.x, count.rectTransform.anchorMax.y),
                            ["countPosition"] = new JArray(count.rectTransform.anchoredPosition.x, count.rectTransform.anchoredPosition.y),
                            ["countMaterial"] = Assets.GetAssetPath(count.fontSharedMaterial),
                            ["countFace"] = count.fontSharedMaterial.GetFloat(ShaderUtilities.ID_FaceDilate) });
                    }
                    var color = (Color32)surface.Map.Require<GameText>("owned" + choice).color;
                    colors.Add(new JObject { ["role"] = "Owned", ["rgb"] = new JArray(color.r, color.g, color.b) });
                }
                var instruction = surface.Map.Require<GameText>("instruction"); var ink = (Color32)instruction.color;
                colors.Add(new JObject { ["role"] = "Instruction", ["rgb"] = new JArray(ink.r, ink.g, ink.b),
                    ["outline"] = instruction.fontSharedMaterial.GetFloat(ShaderUtilities.ID_OutlineWidth) });
                surface.Crop(resource == "flags" ? "FlagsTilesBefore" : "EnergyTilesBefore", new Rect(780, 500, 920, 250));
            }
            File.WriteAllText(Path.Combine(surface.Folder, "Tiles.json"), new JObject { ["fixture"] = true,
                ["source"] = "pvp_config_buy.csb original96x96 frame/84x84 thumb; runtime original Frame4 blue crystal frame. item_token.db grade crystal/leaf3, friendship/flags/energy1. Original ownedRGB107/193/27; instructionRGB180/nooutline.",
                ["tiles"] = rows, ["colors"] = colors }.ToString());
            var failures = new List<string>();
            foreach (JObject row in rows)
            {
                string role = row["resource"] + "/" + row["choice"] + "/" + row["role"];
                if (row["frameSize"].Values<float>().Any(value => Math.Abs(value - 160) > .01f)) failures.Add(role + " source frame must render160x160: " + row["frameSize"]);
                if (row["iconSize"].Values<float>().Any(value => Math.Abs(value - 140) > .01f)) failures.Add(role + " source icon must render140x140: " + row["iconSize"]);
                if ((string)row["actualFrameSha"] != (string)row["expectedFrameSha"]) failures.Add(role + " visible token grade frame differs from its original source.");
                if (!(bool)row["countBelongsToFrame"] || !row["countAnchorMin"].Values<float>().SequenceEqual(new[] { .5f, 0 }) || !row["countAnchorMax"].Values<float>().SequenceEqual(new[] { .5f, 0 }) || !row["countPosition"].Values<float>().SequenceEqual(new[] { -1f, 6 })) failures.Add(role + " quantity must keep the original47/6 point at the lower edge of its own96px frame.");
                if ((string)row["countMaterial"] != "Assets/Game/Common/Res/Materials/PopupCount.mat" || Math.Abs((float)row["countFace"] - .09f) > .000001f) failures.Add(role + " must use the chosen local .09 profile, leaving global RoundCaption unchanged.");
            }
            foreach (JObject row in colors)
            {
                if (!row["rgb"].Values<int>().SequenceEqual((string)row["role"] == "Owned" ? new[] { 107, 193, 27 } : new[] { 180, 180, 180 })) failures.Add(row["role"] + " original RGB differs: " + row["rgb"]);
                if ((string)row["role"] == "Instruction" && (float)row["outline"] != 0) failures.Add("Original instruction has no outline.");
            }
            Assert.That(failures, Is.Empty, "All eight real tile records and source color roles were saved before this source contract check.\n" + string.Join("\n", failures));
        }

        [UnityTest]
        public IEnumerator WalletBodyFace09And10StayPrivateAndKeepTheRealGlyphOwner()
        {
            using var surface = new Surface(); yield return Wait(surface.Open("flags")); yield return Render(surface);
            var labels = new[] { surface.Map.Require<GameText>("cost0"), surface.Map.Require<GameText>("grant0"), surface.Map.Require<GameText>("owned0") };
            var originals = labels.Select(label => label.fontSharedMaterial).ToArray(); var rects = labels.Select(label => label.rectTransform.rect).ToArray();
            var colors = labels.Select(label => label.color).ToArray(); var sizes = labels.Select(label => label.fontSize).ToArray();
            var clones = originals.Select(material => new Material(material)).ToArray(); var samples = new JArray();
            try
            {
                for (int mode = 0; mode < 3; mode++)
                {
                    float face = mode == 0 ? originals[0].GetFloat(ShaderUtilities.ID_FaceDilate) : mode == 1 ? .09f : .10f;
                    for (int index = 0; index < labels.Length; index++)
                    {
                        clones[index].SetFloat(ShaderUtilities.ID_FaceDilate, face);
                        labels[index].fontSharedMaterial = mode == 0 ? originals[index] : clones[index];
                        labels[index].ForceMeshUpdate(true, true);
                    }
                    yield return Render(surface); string name = mode == 0 ? "Current" : mode == 1 ? "Face09" : "Face10";
                    surface.Crop(name, new Rect(800, 625, 440, 130));
                    foreach (var label in labels)
                        samples.Add(new JObject { ["mode"] = name, ["role"] = label.name, ["fontSize"] = label.fontSize,
                            ["face"] = face, ["outline"] = label.fontSharedMaterial.GetFloat(ShaderUtilities.ID_OutlineWidth),
                            ["glyphs"] = new JArray(label.textInfo.characterInfo.Take(label.textInfo.characterCount).Where(glyph => glyph.isVisible).Select(glyph => new JObject {
                                ["code"] = (int)glyph.character, ["font"] = Assets.GetAssetPath(glyph.fontAsset),
                                ["guid"] = UnityEditor.AssetDatabase.AssetPathToGUID(Assets.GetAssetPath(glyph.fontAsset)) })) });
                    for (int index = 0; index < labels.Length; index++)
                    {
                        Assert.That(labels[index].rectTransform.rect, Is.EqualTo(rects[index]));
                        Assert.That(labels[index].color, Is.EqualTo(colors[index])); Assert.That(labels[index].fontSize, Is.EqualTo(sizes[index]));
                    }
                }
                File.WriteAllText(Path.Combine(surface.Folder, "Body.json"), new JObject { ["fixture"] = true, ["productChanged"] = false,
                    ["scope"] = "Current/.09/.10 private clones; identical actual wallet quote/font/size/color/rect. Observation only, no visual approval asserted.", ["samples"] = samples }.ToString());
            }
            finally { for (int index = 0; index < labels.Length; index++) { labels[index].fontSharedMaterial = originals[index]; Object.DestroyImmediate(clones[index]); } }
        }

        static IEnumerator Render(Surface surface) { Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases(); surface.Camera.Render(); }
        static IEnumerator Wait(Task task)
        {
            float deadline = Time.realtimeSinceStartup + 5;
            while (!task.IsCompleted) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline)); yield return null; }
            task.GetAwaiter().GetResult();
        }
        static Vector2 Size(RectTransform rect, Camera camera)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            var screen = corners.Select(point => RectTransformUtility.WorldToScreenPoint(camera, point)).ToArray();
            return new Vector2(screen.Max(point => point.x) - screen.Min(point => point.x), screen.Max(point => point.y) - screen.Min(point => point.y));
        }
        static string Hash(Sprite sprite)
        {
            Assert.That(sprite, Is.Not.Null);
            using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(Assets.GetAssetPath(sprite)))).Replace("-", "").ToLowerInvariant();
        }
    }
}
#endif
