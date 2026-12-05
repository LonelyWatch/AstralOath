#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class FrenzyTitleTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        [UnityTest, Timeout(30000)]
        public IEnumerator PopupTitlesKeepCompleteGlyphsWithoutIntersectingAtFourRatios()
        {
            // Reuse the existing real Binder/camera fixture; no new presentation or direct text assignment.
            var fixtureType = typeof(FrenzyCapture).GetNestedType("Fixture", BindingFlags.NonPublic);
            Assert.That(fixtureType, Is.Not.Null);
            using var fixture = (IDisposable)Activator.CreateInstance(fixtureType, true);
            var map = (BindingMap)fixtureType.GetField("map", Instance).GetValue(fixture);
            var camera = (Camera)fixtureType.GetField("camera", Instance).GetValue(fixture);
            var match = (BattleMatch)typeof(FrenzyCapture).GetMethod("Match", Static).Invoke(null, null);
            var copy = JObject.Parse(File.ReadAllText("Config/BattleFrenzy/Copy.json"));
            var observations = new JArray(); int completed = 0;
            string output = Environment.GetEnvironmentVariable("ASTRAL_FRENZY_TITLE_QA");
            if (!string.IsNullOrEmpty(output))
            {
                output = Path.GetFullPath(output);
                Assert.That(output.StartsWith("D:\\", StringComparison.OrdinalIgnoreCase), Is.True);
                Assert.That(!Directory.Exists(output) || !Directory.EnumerateFileSystemEntries(output).Any(), Is.True,
                    "Keep previous Before/failed After evidence; select a fresh directory.");
                Directory.CreateDirectory(output);
            }
            try
            {
                // Stage0, the observed Stage3 regression, and the final-stage shorter caption.
                foreach (int turn in new[] { 1, 26, 52 })
                {
                    while (completed < turn)
                        typeof(FrenzyCapture).GetMethod("Advance", Static).Invoke(null, new object[] { match, (ulong)++completed });
                    foreach (var viewport in new[] { new Vector2Int(2464,1200), new Vector2Int(1920,1080),
                        new Vector2Int(3440,1440), new Vector2Int(1280,1024) })
                    {
                        fixtureType.GetMethod("Resize", Instance).Invoke(fixture, new object[] { viewport.x, viewport.y });
                        fixtureType.GetMethod("Update", Instance).Invoke(fixture, new object[] { match.Snapshot });
                        fixtureType.GetMethod("Open", Instance).Invoke(fixture, new object[] { true });
                        yield return new WaitForSecondsRealtime(.2f); // Actual .15s entry completes; no alpha/position forcing.
                        Canvas.ForceUpdateCanvases(); camera.Render();
                        var panel = map.Require<RectTransform>("panel");
                        Assert.That(panel.rect.width, Is.GreaterThan(0));
                        Assert.That(map.Require<GameObject>("tooltip").activeInHierarchy, Is.True);
                        var title = map.Require<GameText>("title"); var next = map.Require<GameText>("nextTitle");
                        title.ForceMeshUpdate(); next.ForceMeshUpdate();
                        string expectedTitle = string.Format(CultureInfo.InvariantCulture, (string)copy["frenzyStage"], match.Snapshot.Frenzy.Stage.Stage);
                        string expectedNext = match.Snapshot.Frenzy.NextStage == null ? (string)copy["frenzyMaximum"] :
                            string.Format(CultureInfo.InvariantCulture, (string)copy["frenzyNext"], match.Snapshot.Frenzy.NextStage.Stage);
                        Rect titleInk = GlyphBounds(title, panel), nextInk = GlyphBounds(next, panel);
                        observations.Add(new JObject {
                            ["width"] = viewport.x, ["height"] = viewport.y, ["stage"] = match.Snapshot.Frenzy.Stage.Stage,
                            ["title"] = Text(title, expectedTitle), ["next"] = Text(next, expectedNext),
                            ["titleGlyphBounds"] = Box(titleInk), ["nextGlyphBounds"] = Box(nextInk),
                            ["gapInPanelUnits"] = nextInk.xMin - titleInk.xMax,
                            ["verticalIntersection"] = Math.Min(titleInk.yMax,nextInk.yMax)-Math.Max(titleInk.yMin,nextInk.yMin),
                            ["panel"] = Box(panel.rect) });
                        if (!string.IsNullOrEmpty(output) && viewport.x == 2464 && turn == 26)
                            fixtureType.GetMethod("Save", Instance).Invoke(fixture, new object[] { output, "Stage3Actual", match.Snapshot });
                    }
                }
            }
            finally
            {
                if (!string.IsNullOrEmpty(output)) File.WriteAllText(Path.Combine(output, "Titles.json"), new JObject {
                    ["fixture"] = "Existing FrenzyCapture real BattleFrenzy Binder/camera; actual authoritative Match; no network, actors or sound",
                    ["reference"] = "Original249.9-second popup + inbattle_frenzy_tooltip.csb n_title/t_battle_frenzy and n_turn/t_turn",
                    ["measure"] = "Actual visible TMP glyph vertices transformed into the actual panel; no source-anchor inference",
                    ["observations"] = observations }.ToString());
            }
            Assert.That(observations.Count, Is.EqualTo(12));
            // Unity2022's bundled NUnit does not expose Assert.Multiple.
            // Keep every assertion and report all failures after recording the full12 observations.
            var failures = new List<string>();
            foreach (JObject row in observations)
            {
                string context = row["width"] + "x" + row["height"] + "/stage" + row["stage"];
                foreach (string key in new[] { "title", "next" })
                {
                    var text = (JObject)row[key];
                    Check(() => Assert.That((string)text["text"], Is.EqualTo((string)text["expected"]), context + "/" + key));
                    Check(() => Assert.That((string)text["renderedCharacters"], Is.EqualTo((string)text["expected"]), context + "/complete " + key));
                    Check(() => Assert.That((bool)text["truncated"], Is.False, context + "/" + key));
                    Check(() => Assert.That((int)text["lineCount"], Is.EqualTo(1), context + "/native single-row " + key));
                    Check(() => Assert.That((int)text["visibleGlyphs"], Is.EqualTo(((string)text["expected"]).Count(c => !char.IsWhiteSpace(c))), context + "/visible " + key));
                }
                Check(() => Assert.That((float)row["gapInPanelUnits"], Is.GreaterThanOrEqualTo(0), context + "/actual glyphs must not intersect"));
                Check(() => Assert.That((float)row["verticalIntersection"], Is.GreaterThan(0), context + "/both titles retain the native same row"));
                var panel = (JArray)row["panel"];
                foreach (string key in new[] { "titleGlyphBounds", "nextGlyphBounds" })
                {
                    var box = (JArray)row[key];
                    Check(() => Assert.That((float)box[0], Is.GreaterThanOrEqualTo((float)panel[0]), context + "/left " + key));
                    Check(() => Assert.That((float)box[0]+(float)box[2], Is.LessThanOrEqualTo((float)panel[0]+(float)panel[2]), context + "/right " + key));
                }
            }
            if (failures.Count != 0) Assert.Fail(string.Join("\n",failures));
            void Check(Action assertion)
            {
                try { assertion(); }
                catch (AssertionException error) { failures.Add(error.Message); }
            }
        }

        static JObject Text(GameText text,string expected) => new JObject {
            ["text"] = text.text, ["expected"] = expected,
            ["renderedCharacters"] = new string(text.textInfo.characterInfo.Take(text.textInfo.characterCount).Select(c => c.character).ToArray()),
            ["truncated"] = text.isTextTruncated, ["lineCount"] = text.textInfo.lineCount,
            ["visibleGlyphs"] = text.textInfo.characterInfo.Take(text.textInfo.characterCount).Count(c => c.isVisible),
            ["fontSize"] = text.fontSize, ["font"] = text.font.name, ["rect"] = Box(text.rectTransform.rect),
            ["preferredWidth"] = text.preferredWidth,
            ["actualGlyphFonts"] = new JArray(text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(c => c.isVisible).Select(c => c.fontAsset.name).Distinct()) };

        static JArray Box(Rect r) => new JArray(r.x,r.y,r.width,r.height);
        static Rect GlyphBounds(GameText text,RectTransform panel)
        {
            Vector2 min = new Vector2(float.PositiveInfinity,float.PositiveInfinity), max = new Vector2(float.NegativeInfinity,float.NegativeInfinity);
            foreach (var glyph in text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(c => c.isVisible))
                foreach (var local in new[] { glyph.bottomLeft,glyph.topLeft,glyph.topRight,glyph.bottomRight })
                {
                    Vector2 point = panel.InverseTransformPoint(text.rectTransform.TransformPoint(local));
                    min=Vector2.Min(min,point);max=Vector2.Max(max,point);
                }
            Assert.That(float.IsInfinity(min.x), Is.False, "The natural open caption must have a real glyph mesh.");
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }
    }
}
#endif
