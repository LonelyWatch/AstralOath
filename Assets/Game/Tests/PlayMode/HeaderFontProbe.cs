#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class HeaderFontProbe
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [UnityTest]
        public IEnumerator ActualOnlineNamesTurnAndArrivalUseDaumGlyphsAndAtlas()
        {
            var expected = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            Assert.That(expected, Is.Not.Null);
            Type type = typeof(BattleHudAnchorProbe).GetNestedType("Fixture", BindingFlags.NonPublic);
            Assert.That(type, Is.Not.Null, "Reuse the existing actual OnlineHud/Session/BeginOnlineArrival fixture, not a stand-in renderer.");
            var fixture = Activator.CreateInstance(type, Flags, null, new object[] { "MockArena" }, null);
            try
            {
                object online = Get(fixture, "Online");
                var surface = (RectTransform)Get(fixture, "Surface");
                var root = (RectTransform)Get(online, "root");
                var preview = Get(fixture, "preview");
                var texts = new[] {
                    root.GetComponentsInChildren<GameText>(true).Single(t => t.name == NodeLabel.Format("Local Player Name")),
                    root.GetComponentsInChildren<GameText>(true).Single(t => t.name == NodeLabel.Format("Opponent Player Name")),
                    (GameText)Get(online, "turn"), (GameText)Get(preview, "stageTitle") };
                var rows = new JArray();
                foreach (var text in texts)
                {
                    Assert.That(text.font, Is.SameAs(expected), text.name + ": actual runtime template must use the daum source, not Noto Thin.");
                    Assert.That(text.fontSharedMaterial, Is.Not.Null, text.name);
                    Assert.That(text.fontSharedMaterial.mainTexture, Is.SameAs(expected.material.mainTexture), text.name + ": preserve the correct glyph atlas when reusing shadow style.");
                }
                online.GetType().GetMethod("ShowTurn", Flags).Invoke(online, new object[] { BattleSide.Ally, true, null, 0d });
                // Activate only this small disabled-preview fixture to initialize TMP lifecycle.
                // No session Fetch/Tick, battle model, audio playback, network or reward path is invoked.
                surface.gameObject.SetActive(true);
                foreach (var text in texts) text.gameObject.SetActive(true);
                yield return null;
                Canvas.ForceUpdateCanvases();
                foreach (var text in texts)
                {
                    text.ForceMeshUpdate(true, true);
                    Assert.That(text.textInfo, Is.Not.Null, text.name);
                    Assert.That(text.textInfo.characterCount, Is.GreaterThan(0), text.name + ": real visible text must produce characters.");
                    var visible = text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(c => c.isVisible).ToArray();
                    Assert.That(visible, Is.Not.Empty, text.name);
                    foreach (var glyph in visible)
                        Assert.That(glyph.fontAsset, Is.SameAs(expected), text.name + ": visible character cannot silently fall back to another typeface: " + glyph.character);
                    rows.Add(new JObject { ["role"] = text.name, ["text"] = text.text,
                        ["font"] = AssetDatabase.GetAssetPath(text.font), ["source"] = AssetDatabase.GetAssetPath(text.font.sourceFontFile),
                        ["glyphs"] = new JArray(visible.Select(c => new JObject { ["character"] = c.character.ToString(),
                            ["unicode"] = (int)c.character, ["font"] = AssetDatabase.GetAssetPath(c.fontAsset),
                            ["glyphIndex"] = c.textElement.glyph.index })) });
                }
                surface.gameObject.SetActive(false);
                type.GetMethod("AssertReadOnly", Flags).Invoke(fixture, null);
                string output = Environment.GetEnvironmentVariable("ASTRAL_HEADER_FONT_QA");
                if (!string.IsNullOrEmpty(output))
                {
                    Directory.CreateDirectory(output);
                    File.WriteAllText(Path.Combine(output, "Glyphs.json"), new JObject { ["method"] = "Actual OnlineHud and BeginOnlineArrival small fixture; no models, network, rewards or audio.",
                        ["roles"] = rows, ["notAcceptance"] = "Typeface/atlas/glyph provenance only; original video pixel/style fidelity still requires visual comparison." }.ToString());
                }
            }
            finally { (fixture as IDisposable)?.Dispose(); }
        }

        static object Get(object value, string name) => value.GetType().GetField(name, Flags).GetValue(value);
    }
}
#endif
