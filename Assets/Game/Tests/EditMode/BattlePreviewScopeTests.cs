using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class BattlePreviewScopeTests
    {
        const string PreviewType = "AstralOath.Client.BattleScene.Editor.SkillTimelinePreviewSession, AstralOath.Client.BattleScene.Editor";
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const string BattleCatalog = "Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json";
        const string LabCatalog = "Assets/Game/Modules/CharacterLab/Configs/Catalog.json";
        IDisposable session;

        [TearDown]
        public void ReleasePreview()
        {
            session?.Dispose();
            session = null;
        }

        [UnityTest]
        public IEnumerator ValidateConfiguredSlots()
        {
            string scopePath = Environment.GetEnvironmentVariable("ASTRAL_PREVIEW_SCOPE");
            if (string.IsNullOrEmpty(scopePath)) Assert.Ignore("Set ASTRAL_PREVIEW_SCOPE for a scoped graphics run.");
            string output = Environment.GetEnvironmentVariable("ASTRAL_PREVIEW_OUTPUT");
            Assert.That(!string.IsNullOrWhiteSpace(output) && Path.IsPathRooted(output), Is.True);
            output = Path.GetFullPath(output);
            Assert.That(Path.GetPathRoot(output), Is.EqualTo(@"D:\").IgnoreCase);
            Assert.That(output.Replace('\\', '/').StartsWith(Application.dataPath.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase), Is.False);
            Assert.That(Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any(), Is.False,
                "Use a fresh evidence folder.");
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null));
            Directory.CreateDirectory(output);
            var scope = JObject.Parse(File.ReadAllText(scopePath));
            var catalog = JObject.Parse(File.ReadAllText(BattleCatalog));
            var skills = catalog["skills"].ToDictionary(s => (string)s["id"], StringComparer.Ordinal);
            var lab = JObject.Parse(File.ReadAllText(LabCatalog))["characters"].ToDictionary(h => (string)h["id"], StringComparer.Ordinal);
            var rows = (JArray)scope["slots"];
            Assert.That(rows.Count, Is.GreaterThan(0));
            Assert.That(rows.Select(r => (string)r["skillId"]).Distinct().Count(), Is.EqualTo(rows.Count));
            var receipts = new JArray();
            var failed = new List<string>();
            foreach (var row in rows)
            {
                string id = (string)row["skillId"];
                CheckCancellation(output);
                var skill = skills[id];
                string hero = (string)skill["heroId"];
                var graphs = lab[hero]["skills"].ToDictionary(g => (string)g["id"], StringComparer.Ordinal);
                string target = (string)skill["target"];
                bool passive = target == "passive";
                bool hidden = (bool?)skill["hidden"] ?? false;
                Assert.That(hidden, Is.EqualTo((bool?)row["hidden"] ?? false), id);
                Assert.That(passive, Is.EqualTo((bool)row["passive"]), id);
                var receipt = new JObject { ["skillId"] = id, ["hidden"] = hidden, ["passive"] = passive, ["auditioned"] = false };
                if (passive)
                {
                    Assert.That(row["variant"], Is.Null, id);
                    var expected = row["inspectionGraphs"].Values<string>().ToArray();
                    if (hidden)
                    {
                        string graphId = (string)skill["presentationId"];
                        Assert.That(graphId, Is.EqualTo((string)row["graphId"]), id);
                        if (!string.IsNullOrEmpty(graphId)) Assert.That(expected, Does.Contain(graphId), id);
                        receipt["graphId"] = graphId;
                    }
                    else
                    {
                        string graphId = (string)skill["presentationId"];
                        var primary = lab[hero]["publicPrimaryGraphs"][(string)skill["slot"]];
                        if (string.IsNullOrEmpty(graphId)) Assert.That(primary, Is.Null, id);
                        else
                        {
                            Assert.That((string)primary, Is.EqualTo(graphId), id);
                            Assert.That(expected, Does.Contain(graphId), id);
                        }
                    }
                    foreach (string graph in expected)
                        Assert.That((string)graphs[graph]["graphAddress"], Is.Not.Null.And.Not.Empty, id);
                    receipt["inspectionGraphs"] = JArray.FromObject(expected);
                }
                else
                {
                    string primary = (string)skill["presentationId"];
                    if (!hidden)
                        Assert.That(primary, Is.EqualTo((string)lab[hero]["publicPrimaryGraphs"][(string)skill["slot"]]), id);
                    string graphId = primary;
                    string variant = (string)row["variant"];
                    if (variant != null)
                    {
                        Assert.That(hidden, Is.False, id);
                        if (variant == "alternate" || variant == "burn")
                            graphId = (string)skill[variant + "PresentationId"];
                        else
                        {
                            // A conditional slot borrows the animation, never the target or the combat rule.
                            var effect = catalog["effects"].Single(e => (string)e["skillId"] == id &&
                                (string)e["operation"] == "presentation_from_slot" && (string)e["condition"] == variant);
                            int slot = (int)effect["value"];
                            var source = skills.Values.Single(s => (string)s["heroId"] == hero &&
                                (int)s["slot"] == slot && !((bool?)s["hidden"] ?? false));
                            graphId = (string)source["presentationId"];
                            Assert.That(graphId, Is.EqualTo((string)lab[hero]["publicPrimaryGraphs"][slot.ToString()]), id);
                        }
                        Assert.That(graphId, Is.Not.Null.And.Not.Empty.And.Not.EqualTo(primary), id);
                        if (variant == "burn")
                        {
                            Assert.That((int)skill["soulBurnCost"], Is.GreaterThan(0), id);
                            if ((string)skill["soulBurnKind"] == "all_enemies") target = "all_enemies";
                        }
                        Assert.That(target, Is.EqualTo((string)row["target"]), id);
                        receipt["variant"] = variant;
                    }
                    Assert.That(graphId, Is.EqualTo((string)row["graphId"]), id);
                    receipt["target"] = target;
                    var graph = graphs[graphId];
                    Assert.That((string)graph["graphAddress"], Is.Not.Null.And.Not.Empty, id);
                    var playback = InspectPlayback(hero, graphId, graph, target, output, receipt, row["samples"]);
                    try
                    {
                        while (true)
                        {
                            bool next;
                            try { next = playback.MoveNext(); }
                            catch (OperationCanceledException) { throw; }
                            catch (Exception ex)
                            {
                                receipt["error"] = ex.GetBaseException().ToString();
                                failed.Add(id + ": " + ex.GetBaseException().Message);
                                break;
                            }
                            if (!next) break;
                            yield return playback.Current;
                        }
                    }
                    finally { (playback as IDisposable)?.Dispose(); }
                }
                receipts.Add(receipt);
                File.WriteAllText(Path.Combine(output, "Results.json"), receipts.ToString(Formatting.Indented));
            }
            Assert.That(failed, Is.Empty, string.Join("\n", failed));
        }

        IEnumerator InspectPlayback(string hero, string graphId, JToken graph, string target, string output, JObject receipt, JToken requestedSamples)
        {
            Type type = Type.GetType(PreviewType, true);
            session = (IDisposable)Activator.CreateInstance(type, nonPublic: true);
            object Call(string name, params object[] args) => type.GetMethod(name, Instance).Invoke(session, args);
            T Get<T>(string name) => (T)type.GetProperty(name, Instance).GetValue(session);
            try
            {
                bool allies = target == "one_ally" || target == "one_other_ally" || target == "one_ally_including_dead" || target == "all_allies";
                var timer = Stopwatch.StartNew();
                Call("LoadScenario", hero, graphId, null, "preview.slime", false,
                    target == "all_enemies" || target == "all_allies", allies, target == "self", target == "two_enemies");
                float duration = Get<float>("Duration");
                Assert.That(duration, Is.InRange(.001f, 90f), graphId);
                float[] samples = SampleTimes(requestedSamples, duration);
                var scene = (Scene)type.GetField("scene", Instance).GetValue(session);
                var texture = Get<RenderTexture>("Texture");
                Assert.That(scene.IsValid() && texture && texture.IsCreated(), Is.True, graphId);
                Assert.That((bool)Call("StartAudio"), Is.True, graphId);
                var voice = type.GetField("voice", Instance).GetValue(session);
                var service = voice.GetType().GetField("service", Instance).GetValue(voice);
                var core = (FMOD.System)service.GetType().GetField("core", Instance).GetValue(service);
                Assert.That(core.getOutput(out var backend), Is.EqualTo(FMOD.RESULT.OK));
                receipt["outputBackend"] = backend.ToString();
                receipt["pcmCaptured"] = false;
                if (core.getDriver(out var driver) == FMOD.RESULT.OK &&
                    core.getDriverInfo(driver, out string device, 256, out _, out int rate, out _, out _) == FMOD.RESULT.OK)
                {
                    receipt["outputDevice"] = device;
                    receipt["outputRateHz"] = rate;
                }
                receipt["duration"] = duration;
                receipt["graphId"] = graphId;
                var frames = new JArray();
                string frameFolder = Path.Combine(output, (string)receipt["skillId"]);
                Directory.CreateDirectory(frameFolder);
                var clock = Stopwatch.StartNew();
                foreach (float sample in samples)
                {
                    while (clock.Elapsed.TotalSeconds < sample)
                    {
                        CheckCancellation(output);
                        Assert.That(timer.Elapsed.TotalSeconds, Is.LessThan(120), graphId);
                        Call("Seek", Mathf.Min(sample, (float)clock.Elapsed.TotalSeconds));
                        yield return null;
                    }
                    Call("Seek", sample);
                    Call("Render");
                    frames.Add(Frame(texture, sample, Path.Combine(frameFolder, "Frame" + frames.Count + ".png")));
                }
                Assert.That(frames.Any(frame => !(bool)frame["uniform"]), Is.True, graphId);
                Assert.That(frames.Select(f => (string)f["sha256"]).Distinct().Count(), Is.GreaterThan(1), graphId);
                receipt["frames"] = frames;
                int Count(string name) => (int)voice.GetType().GetProperty(name, Instance).GetValue(voice);
                receipt["effectStarts"] = Count("StartedEffectCount");
                receipt["voiceStarts"] = Count("StartedVoiceCount");
                if (!string.IsNullOrEmpty((string)graph["eventPath"])) Assert.That(Count("StartedEffectCount"), Is.GreaterThan(0), graphId);
                if (!string.IsNullOrEmpty((string)graph["voiceEventPath"])) Assert.That(Count("StartedVoiceCount"), Is.GreaterThan(0), graphId);
                Call("StopAudio");
                Call("Seek", 0f);
                Assert.That(Get<float>("Time"), Is.Zero, graphId);
                ReleasePreview();
                Assert.That(scene.IsValid() && scene.isLoaded, Is.False, graphId);
                Assert.That(texture == null, Is.True, graphId);
                receipt["released"] = true;
            }
            finally { ReleasePreview(); }
        }

        static float[] SampleTimes(JToken requested, float duration)
        {
            if (requested == null) return new[] { 0f, duration * .33f, duration * .67f, duration };
            Assert.That(requested, Is.TypeOf<JArray>(), "samples must be a numeric array in seconds.");
            var values = (JArray)requested;
            Assert.That(values.Count, Is.InRange(2, 32));
            var result = new float[values.Count];
            for (int i = 0; i < values.Count; i++)
            {
                var value = values[i];
                Assert.That(value.Type == JTokenType.Float || value.Type == JTokenType.Integer, Is.True,
                    "Each sample must be a JSON number.");
                double seconds = (double)value;
                bool last = i == values.Count - 1;
                Assert.That(double.IsFinite(seconds) && seconds >= 0d &&
                    seconds <= (double)duration + (last ? .001d : 0d), Is.True,
                    "Sample outside the actual preview duration: " + seconds);
                result[i] = (float)Math.Min(seconds, duration);
                if (i > 0) Assert.That(result[i], Is.GreaterThan(result[i - 1]),
                    "Sample times must strictly increase on the preview clock.");
            }
            return result;
        }

        static JObject Frame(RenderTexture source, float sample, string capturePath)
        {
            var old = RenderTexture.active;
            var copy = new Texture2D(source.width, source.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = source;
                copy.ReadPixels(new Rect(0, 0, copy.width, copy.height), 0, 0);
                copy.Apply();
                using var sha = SHA256.Create();
                byte[] pixels = copy.GetRawTextureData();
                bool different = false;
                for (int i = 3; i < pixels.Length && !different; i += 3)
                    different = pixels[i] != pixels[0] || pixels[i + 1] != pixels[1] || pixels[i + 2] != pixels[2];
                File.WriteAllBytes(capturePath, copy.EncodeToPNG());
                return new JObject { ["file"] = Path.GetFileName(capturePath), ["seconds"] = sample, ["uniform"] = !different, ["width"] = copy.width, ["height"] = copy.height,
                    ["sha256"] = BitConverter.ToString(sha.ComputeHash(pixels)).Replace("-", "").ToLowerInvariant() };
            }
            finally { RenderTexture.active = old; Object.DestroyImmediate(copy); }
        }

        static void CheckCancellation(string output)
        {
            if (File.Exists(Path.Combine(output, "Cancel"))) throw new OperationCanceledException("Preview scope cancelled.");
        }
    }
}
