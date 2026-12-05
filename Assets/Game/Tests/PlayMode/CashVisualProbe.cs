#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    // Actual ShopPurchase/Binder and small authored UI only. No Shop scene, HTTP, payment, reward or audio.
    public sealed class CashVisualProbe
    {
        sealed class Labels : ILocaleService
        {
            readonly Dictionary<string, string> rows = JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"]
                .ToDictionary(r => (string)r["key"], r => (string)r["text"]);
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => rows.TryGetValue(key, out var text) ? text : key;
        }

        [UnityTest]
        public IEnumerator ActualCashBinderKeepsBonusMetadataSeparateFromPurchaseLimits()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_CASH_VISUAL_QA");
            Assert.That(output, Is.Not.Null.And.Not.Empty, "Use a fresh explicit .artifacts directory.");
            Assert.That(Path.IsPathRooted(output), Is.True); Directory.CreateDirectory(output);
            var snapshots = new JArray(); var glyphChecks = new JArray(); int submits = 0;
            var host = new GameObject("CashVisualHost", typeof(RectTransform), typeof(Canvas));
            host.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            host.GetComponent<Canvas>().enabled = false; // Node/style diagnostic, not a rendered screenshot.
            var root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab"), host.transform);
            root.SetActive(false); var map = root.GetComponent<BindingMap>();
            var labels = new Labels();
            try
            {
                foreach (var size in new[] { new Vector2(1920,1080), new Vector2(2464,1200), new Vector2(3440,1440), new Vector2(1280,1024) })
                {
                    ((RectTransform)host.transform).sizeDelta = size;
                    foreach (string state in new[] { "FirstBonusUnlimited", "NoBonusUnlimited", "AuthoritativeLimited" })
                    {
                        using var scope = new BindingScope(default);
                        var offer = new ShopOfferDto { id="CashVisual", payment="cash", material="skystones", name="CashFixture", currency="CNY",
                            quantity=30, bonusQuantity=state=="NoBonusUnlimited"?0:30, displayPrice="6", limit=state=="AuthoritativeLimited"?3:0,
                            remaining=state=="AuthoritativeLimited"?2:0, maxQuantity=0 };
                        var binder = new ShopPurchaseBinder(new ShopPurchase(map), labels, new ShopIntents(), (_, __) =>
                        { submits++; throw new InvalidOperationException("Cash visual fixture cannot submit."); });
                        binder.Open(scope, new ShopPageDto { revision="CashVisual", offers=new[]{offer} }, offer,
                            Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Shop/Res/Textures/Commerce/SkySmall.png"), null,
                            () => Task.CompletedTask, _ => Task.CompletedTask, null);
                        Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
                        var frame = root.GetComponentsInChildren<Image>(true).Single(i => i.name=="CashFrame");
                        snapshots.Add(new JObject { ["viewport"] = size.ToString("R"), ["state"] = state, ["frameShader"] = frame.material.shader.name,
                            ["frameColor"] = frame.color.ToString("R"), ["groups"] = new JArray(frame.GetComponentsInParent<CanvasGroup>(true).Select(g => g.alpha)),
                            ["frameRect"] = frame.rectTransform.rect.ToString("R"), ["cashActive"] = map.Require<GameObject>("cash").activeInHierarchy,
                            ["regularActive"] = map.Require<GameObject>("regular").activeInHierarchy,
                            ["legacyRemainingActive"] = map.Require<GameText>("remaining").gameObject.activeInHierarchy });
                        File.WriteAllText(Path.Combine(output,"Diagnostics.json"), snapshots.ToString());
                        var cash = map.Require<GameObject>("cash");
                        var remaining = cash.GetComponentsInChildren<GameText>(true).SingleOrDefault(t => t.name=="CashRemaining");
                        var counter = cash.GetComponentsInChildren<GameText>(true).SingleOrDefault(t => t.name=="CashCounter");
                        Assert.That(remaining, Is.Not.Null, "Actual cash mode hides the Regular remaining. It needs its own source runtime remaining role.");
                        Assert.That(counter, Is.Not.Null, "Original source counter/first-bonus1/1 is missing.");
                        Assert.That(map.Require<GameText>("cashRemaining"), Is.SameAs(remaining));
                        Assert.That(map.Require<GameText>("cashCounter"), Is.SameAs(counter));
                        if (state=="NoBonusUnlimited")
                        {
                            Assert.That(string.IsNullOrEmpty(remaining.text) || !remaining.gameObject.activeInHierarchy, Is.True);
                            Assert.That(counter.gameObject.activeInHierarchy, Is.False);
                        }
                        else
                        {
                            Assert.That(remaining.gameObject.activeInHierarchy, Is.True);
                            Assert.That(remaining.text, Is.EqualTo(string.Format(labels.Resolve("commerce.remaining"), state=="AuthoritativeLimited"?2:1)));
                            Assert.That(counter.text, Is.EqualTo(string.Format(labels.Resolve("commerce.cash.bonusCounter"),1,1)));
                            Assert.That(counter.gameObject.activeInHierarchy, Is.True);
                        }
                        var counterEvidence = state == "NoBonusUnlimited" ? null : InspectGlyphs(counter, "counter", state, size, output, glyphChecks);
                        var description = map.Require<GameText>("cashDescription");
                        var descriptionEvidence = InspectGlyphs(description, "description", state, size, output, glyphChecks);
                        if (counterEvidence != null) AssertVisible(counter, "counter", counterEvidence);
                        AssertVisible(description, "description", descriptionEvidence);
                        map.Require<GameButton>("confirm").onClick.Invoke(); yield return null;
                        Assert.That(map.Require<GameText>("status").text, Is.EqualTo(labels.Resolve("commerce.cash.unavailable")));
                        Assert.That(offer.limit, Is.EqualTo(state=="AuthoritativeLimited"?3:0));
                        Assert.That(submits, Is.Zero);
                    }
                }
                Assert.That(snapshots.Count, Is.EqualTo(12));
                Assert.That(root.GetComponentsInChildren<AudioSource>(true).Any(s => s.isPlaying), Is.False);
            }
            finally { Object.DestroyImmediate(host); }
        }

        static JObject InspectGlyphs(GameText text, string role, string state, Vector2 viewport, string output, JArray checks)
        {
            text.ForceMeshUpdate(true, true);
            Assert.That(text.textInfo, Is.Not.Null, role + " must have actual TMP geometry.");
            var glyphs = text.textInfo.characterInfo.Take(text.textInfo.characterCount).Select(c => new JObject {
                ["character"] = c.character.ToString(), ["visible"] = c.isVisible, ["font"] = UnityEditor.AssetDatabase.GetAssetPath(c.fontAsset) }).ToArray();
            var record = new JObject { ["role"] = role, ["state"] = state, ["viewport"] = viewport.ToString("R"), ["text"] = text.text,
                ["truncated"] = text.isTextTruncated, ["overflow"] = text.overflowMode.ToString(), ["fontSize"] = text.fontSize,
                ["rect"] = text.rectTransform.rect.ToString("R"), ["glyphs"] = new JArray(glyphs) };
            checks.Add(record);
            File.WriteAllText(Path.Combine(output, "GlyphChecks.json"), checks.ToString());
            return record;
        }

        static void AssertVisible(GameText text, string role, JObject record)
        {
            var glyphs = (JArray)record["glyphs"];
            Assert.That(text.isTextTruncated, Is.False, role + ": actual source text must not become an ellipsis in the real cash Binder.");
            Assert.That(string.Concat(glyphs.Select(g => (string)g["character"])), Is.EqualTo(text.text), role + " must retain all real text glyphs.");
            Assert.That(glyphs.Count(g => (bool)g["visible"]), Is.EqualTo(text.text.Count(c => !char.IsWhiteSpace(c))), role + " cannot lose its visible characters.");
            if (role == "counter") Assert.That(glyphs.Count, Is.EqualTo(3), "First-bonus1/1 requires three visible glyphs.");
        }
    }
}
#endif
