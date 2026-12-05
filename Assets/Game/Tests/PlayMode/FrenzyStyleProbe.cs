#if UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class FrenzyStyleProbe
    {
        const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static object New() => Activator.CreateInstance(typeof(FrenzyCapture).GetNestedType("Fixture", BindingFlags.NonPublic), I, null, Array.Empty<object>(), CultureInfo.InvariantCulture);
        static object Call(object owner, string name, params object[] values) => owner.GetType().GetMethod(name, I).Invoke(owner, values);
        static BindingMap Map(object owner) => (BindingMap)owner.GetType().GetField("map", I).GetValue(owner);
        static BattleMatch Match()
        {
            var match = (BattleMatch)typeof(FrenzyCapture).GetMethod("Match", S).Invoke(null, null);
            typeof(FrenzyCapture).GetMethod("Advance", S).Invoke(null, new object[] { match, 1UL }); return match;
        }
        [UnityTest]
        public IEnumerator RealLocalizedHeaderGlyphsNeverOverlapAtTheOriginalAndNarrowRatios()
        {
            var fixture = New();
            try
            {
                var match = Match();
                foreach (var size in new[] { new Vector2(2464, 1200), new Vector2(1280, 1024) })
                {
                    Call(fixture, "Resize", (int)size.x, (int)size.y); Call(fixture, "Update", match.Snapshot); Call(fixture, "Open", true);
                    yield return new WaitForSecondsRealtime(.25f); Canvas.ForceUpdateCanvases();
                    var map = Map(fixture); var title = map.Require<GameText>("title"); var next = map.Require<GameText>("nextTitle");
                    title.ForceMeshUpdate(); next.ForceMeshUpdate(); var camera = (Camera)fixture.GetType().GetField("camera", I).GetValue(fixture);
                    Assert.That(GlyphBounds(next, camera).xMin - GlyphBounds(title, camera).xMax, Is.GreaterThan(12f), "Actual rendered title and next-stage glyphs collide at " + size);
                }
            }
            finally { ((IDisposable)fixture).Dispose(); }
        }
        [UnityTest, Timeout(120000)]
        public IEnumerator CaptureThreeExistingTextPresetsWithSharedGammaSourceLines()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_FRENZY_STYLE");
            Assert.That(Path.IsPathRooted(output), Is.True); Assert.That(!Directory.Exists(output) || !Directory.EnumerateFileSystemEntries(output).Any(), Is.True); Directory.CreateDirectory(output);
            var frames = new JArray();
            foreach (string preset in new[] { "Default", "SourceMessageButtonLabel", "RewardTitle" })
            {
                var fixture = New();
                try
                {
                    Call(fixture, "Resize", 2464, 1200); var match = Match(); Call(fixture, "Update", match.Snapshot); Call(fixture, "Open", true);
                    yield return new WaitForSecondsRealtime(.25f); var map = Map(fixture); var panel = map.Require<RectTransform>("panel");
                    // Measured V3 frame centers differ(-8,+18)px at the same1200 frame height.
                    // Probe only: product coordinates and font materials remain unchanged.
                    panel.anchoredPosition += new Vector2(-7.2f, -16.2f);
                    map.Require<GameText>("nextTitle").alignment = TextAlignmentOptions.MidlineRight;
                    foreach (var text in panel.GetComponentsInChildren<GameText>(true))
                    {
                        text.fontSize *= 29f / 30f;
                        if (preset != "Default") text.fontSharedMaterial = AstralOath.Editor.NameAssetDb.LoadAssetAtPath<Material>("Assets/Game/Common/Res/Materials/" + preset + ".mat");
                    }
                    var overlay = AstralOath.Editor.NameAssetDb.LoadAssetAtPath<Material>("Assets/Game/Common/Res/Materials/SourceOverlay.mat"); Assert.That(overlay, Is.Not.Null);
                    foreach (string role in new[] { "TitleRule", "FooterRule", "ArrowAttack", "ArrowEffectiveness", "ArrowHealth", "ArrowHealing", "ArrowBarrier" }) panel.Find(role).GetComponent<Image>().material = overlay;
                    Canvas.ForceUpdateCanvases(); yield return null;
                    var frame = (JObject)Call(fixture, "Save", output, preset, match.Snapshot); frame["fontScale"] = 29f / 30f;
                    frame["textPreset"] = preset; frame["panelDeltaDesign"] = new JArray(-7.2f, -16.2f); frame["sharedSourceOverlay"] = true; frames.Add(frame);
                }
                finally { ((IDisposable)fixture).Dispose(); }
            }
            File.WriteAllText(Path.Combine(output, "Styles.json"), new JObject { ["status"] = "ProbeOnlyNotProduct", ["notice"] = "Actual small UI fixture uses arenaBackdrop, no actors/network/audio. Existing shared materials only, none modified.", ["frames"] = frames }.ToString());
        }
        static Rect GlyphBounds(GameText text, Camera camera)
        {
            var points = text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(c => c.isVisible)
                .SelectMany(c => new[] { c.bottomLeft, c.topRight }).Select(p => camera.WorldToScreenPoint(text.rectTransform.TransformPoint(p))).ToArray();
            Assert.That(points, Is.Not.Empty); return Rect.MinMaxRect(points.Min(p => p.x), points.Min(p => p.y), points.Max(p => p.x), points.Max(p => p.y));
        }
    }
}
#endif
