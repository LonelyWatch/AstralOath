#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class GoldLineProbe
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        object fixture;

        [UnityTest]
        public IEnumerator FrozenWinnerEmblemIsolationCapturesThreeExactTimeFrames()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_GOLD_LINE_QA");
            Assert.That(string.IsNullOrEmpty(output), Is.False, "Actual diagnostic frames require a fresh explicit output directory.");
            Assert.That(Path.IsPathRooted(output), Is.True);
            Assert.That(!Directory.Exists(output) || !Directory.EnumerateFileSystemEntries(output).Any(), Is.True);
            Directory.CreateDirectory(output);
            Assert.That(BattleOnlineLaunch.IsActive, Is.False);
            fixture = Activator.CreateInstance(Find("MockHudTests"));
            Call(fixture, "IsolateSoundAndScene");
            var text = Assets.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(text.text);
            var match = BattlePreviewFactory.Create("22222222222222222222222222222222", 7723, catalog,
                new[] { "c1001", "c1002", "c1008", "c1005" }, new[] { "c1003", "c1004", "c1062", "c1007" }, duel: true);
            var update = new JObject { ["contentHash"] = "fixture-content", ["catalogHash"] = Hash(text.text),
                ["snapshot"] = JObject.FromObject(match.Snapshot, JsonSerializer.Create(new JsonSerializerSettings { ContractResolver = new CamelCasePropertyNamesContractResolver() })),
                ["events"] = new JArray(), ["snapshotReset"] = true, ["clock"] = new JObject {
                    ["protocolVersion"] = 1, ["commandSequence"] = match.Snapshot.LastCommandSequence,
                    ["eventSequence"] = match.Snapshot.LastEventSequence, ["actorId"] = match.Snapshot.CurrentActorId,
                    ["serverNowUnixMilliseconds"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ["decisionSeconds"] = 15, ["deadlineUnixMilliseconds"] = null } };
            var online = Call(fixture, "NewSession", text, catalog, update);
            var assets = Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            BattleHudPreview host = null;
            yield return (IEnumerator)Call(fixture, "Open", online, assets, catalog, (Action<BattleHudPreview>)(value => host = value));
            var terminal = (JObject)update["snapshot"].DeepClone();
            terminal["outcome"] = (int)BattleOutcome.AllyVictory; terminal["currentActorId"] = "";
            online.GetType().GetProperty("Snapshot", Instance).SetValue(online, Call(online, "ReadSnapshot", terminal));
            yield return Until(() => Field(Field(host, "simulation"), "mockResultPanel") != null);
            var binder = Field(Field(host, "simulation"), "mockResultPanel");
            var player = (ISkeletonPlayer)Field(binder, "emblem");
            Assert.That(player, Is.Not.Null);
            yield return Until(() => player.CurrentAnimation == "victory_loop");
            bool oldPaused = player.IsPaused, oldActive = player.Root.activeSelf;
            float frozenTime = player.Time;
            Assert.That(oldActive, Is.True);
            var observations = new JArray();
            player.Pause(true);
            try
            {
                foreach (var phase in new[] { "EmblemOn", "EmblemOff", "EmblemRestored" })
                {
                    player.Root.SetActive(phase != "EmblemOff");
                    yield return (IEnumerator)Find("BattleActionFeedbackVisualTests").GetMethod("CaptureScene", Static)
                        .Invoke(null, new object[] { host.gameObject.scene, phase, output, 2464, 1200 });
                    observations.Add(new JObject { ["phase"] = phase, ["animation"] = player.CurrentAnimation,
                        ["time"] = player.Time, ["timeBits"] = Bits(player.Time), ["paused"] = player.IsPaused,
                        ["rootActive"] = player.Root.activeSelf, ["rootLocalPosition"] = player.Root.transform.localPosition.ToString("R"),
                        ["rootWorldPosition"] = player.Root.transform.position.ToString("R"),
                        ["path"] = phase + ".png", ["sha256"] = FileHash(Path.Combine(output, phase + ".png")) });
                }
                var report = new JObject { ["fixture"] = "Existing green MockHudTests real8actor terminal seam; actual winner player is paused, only emblem.Root active toggled.",
                    ["limits"] = "Diagnostic source isolation only. Does not remove lines, move logo, prove visual match, simulate settlement or accept audio.",
                    ["frozenTimeBits"] = Bits(frozenTime), ["observations"] = observations,
                    ["lineBands"] = Compare(output), ["logoPosition"] = new JObject {
                        ["sourceUserApproxTop"] = 50, ["sourceUserHeight"] = 805,
                        ["sourceApproxTopAt1200"] = 50d * 1200 / 805,
                        ["currentObservation"] = "Previous actual candidate tip is clipped at top0; true uncut tip is unknown. No fixed60/75px shift is implemented." } };
                File.WriteAllText(Path.Combine(output, "Isolation.json"), report.ToString());
                foreach (JObject observation in observations)
                {
                    Assert.That((int)observation["timeBits"], Is.EqualTo(Bits(frozenTime)), "All three captures must keep the exact same native animation time.");
                    Assert.That((string)observation["animation"], Is.EqualTo("victory_loop"));
                    Assert.That((bool)observation["paused"], Is.True);
                }
                Assert.That((bool)observations[0]["rootActive"], Is.True);
                Assert.That((bool)observations[1]["rootActive"], Is.False);
                Assert.That((bool)observations[2]["rootActive"], Is.True);
                if (Environment.GetEnvironmentVariable("ASTRAL_GOLD_LINE_LOOP") == "1")
                    yield return CaptureLoop(host.gameObject.scene, player, output);
                if (Environment.GetEnvironmentVariable("ASTRAL_GOLD_LINE_SLOT") == "1")
                    yield return CaptureSlot(host.gameObject.scene, player, output);
            }
            finally
            {
                if (player.Root)
                {
                    if (Environment.GetEnvironmentVariable("ASTRAL_GOLD_LINE_LOOP") == "1" ||
                        Environment.GetEnvironmentVariable("ASTRAL_GOLD_LINE_SLOT") == "1") player.Seek(frozenTime);
                    player.Root.SetActive(oldActive); player.Pause(oldPaused);
                }
            }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (fixture != null) yield return (IEnumerator)Call(fixture, "Cleanup");
            fixture = null;
        }
        static IEnumerator CaptureLoop(Scene scene, ISkeletonPlayer player, string output)
        {
            float duration = player.Duration;
            Assert.That(duration, Is.GreaterThan(0));
            var phases = new[] { 0f, .05f, .1f, .25f, .5f, 1f, 2f, 4f, 8f, 12f, 14.95f, duration }
                .Where(time => time <= duration).Distinct().OrderBy(time => time).ToArray();
            var frames = new JArray(); float previous = 0;
            player.Seek(0); player.Root.SetActive(true);
            for (int index = 0; index < phases.Length; index++)
            {
                float requested = phases[index], delta = requested - previous;
                // Advance the actual native player continuously. Only the first pose is sought;
                // freezing during render avoids wall-clock drift between the recorded phases.
                player.Pause(false); player.Tick(delta); player.Pause(true);
                float beforeCapture = player.Time;
                string name = "Loop" + index.ToString("D3");
                yield return (IEnumerator)Find("BattleActionFeedbackVisualTests").GetMethod("CaptureScene", Static)
                    .Invoke(null, new object[] { scene, name, output, 2464, 1200 });
                frames.Add(new JObject { ["index"] = index, ["requestedCumulativeSeconds"] = requested,
                    ["nativeTime"] = player.Time, ["nativeTimeBits"] = Bits(player.Time), ["paused"] = player.IsPaused,
                    ["animation"] = player.CurrentAnimation, ["path"] = name + ".png", ["sha256"] = FileHash(Path.Combine(output, name + ".png")) });
                File.WriteAllText(Path.Combine(output, "Loop.json"), new JObject {
                    ["status"] = index == phases.Length - 1 ? "CapturedFullNativeCycle" : "CaptureInProgress",
                    ["duration"] = duration, ["method"] = "Seek0 once then actual continuous Tick deltas; Pause(true) only for each image; same root/source; no product changes.",
                    ["meaning"] = "Source playback diagnostic, not victory placement/alpha acceptance or a real server battle.", ["frames"] = frames }.ToString());
                Assert.That(Bits(player.Time), Is.EqualTo(Bits(beforeCapture)), "Native time must remain frozen throughout the image capture.");
                Assert.That(player.CurrentAnimation, Is.EqualTo("victory_loop"));
                previous = requested;
            }
            Assert.That(previous, Is.EqualTo(duration), "The diagnostic must include a complete native loop.");
        }
        static IEnumerator CaptureSlot(Scene scene, ISkeletonPlayer player, string output)
        {
            player.Seek(0); player.Pause(true); player.Root.SetActive(true);
            var runtime = Field(player, "runtime");
            var skeleton = Field(runtime, "skeleton");
            var slot = Call(skeleton, "FindSlot", "victory4_1");
            Assert.That(slot, Is.Not.Null, "Source-world bounds select this exact native slot; no name-based deletion.");
            var attachmentProperty = slot.GetType().GetProperty("Attachment", Instance);
            var alphaProperty = slot.GetType().GetProperty("A", Instance);
            var attachment = attachmentProperty.GetValue(slot);
            Assert.That(attachment, Is.Not.Null);
            Assert.That(Member(attachment, "Name"), Is.EqualTo("victory4_11"));
            float alpha = (float)alphaProperty.GetValue(slot), time = player.Time;
            var frames = new JArray();
            var source = DescribeSlot(player, slot, attachment);
            try
            {
                foreach (string phase in new[] { "SlotBase", "SlotAlphaZero", "SlotDetached", "SlotRestored" })
                {
                    attachmentProperty.SetValue(slot, phase == "SlotDetached" ? null : attachment);
                    alphaProperty.SetValue(slot, phase == "SlotAlphaZero" ? 0f : alpha);
                    Call(player, "Redraw"); // Actual native Draw/Commit; no animation advance or source mutation.
                    yield return (IEnumerator)Find("BattleActionFeedbackVisualTests").GetMethod("CaptureScene", Static)
                        .Invoke(null, new object[] { scene, phase, output, 2464, 1200 });
                    frames.Add(new JObject { ["phase"] = phase, ["timeBits"] = Bits(player.Time),
                        ["slotAlpha"] = (float)alphaProperty.GetValue(slot), ["attachmentPresent"] = attachmentProperty.GetValue(slot) != null,
                        ["path"] = phase + ".png", ["sha256"] = FileHash(Path.Combine(output, phase + ".png")) });
                    File.WriteAllText(Path.Combine(output, "Slot.json"), new JObject { ["status"] = phase == "SlotRestored" ? "CapturedNativeSlotIsolation" : "CaptureInProgress",
                        ["sourceSlot"] = source, ["frames"] = frames,
                        ["limits"] = "Temporary actual slot alpha/attachment pointer isolation only; restored finally. Source data, product, shader, other slots, root and layout unchanged." }.ToString());
                    Assert.That(Bits(player.Time), Is.EqualTo(Bits(time)));
                }
            }
            finally
            {
                attachmentProperty.SetValue(slot, attachment); alphaProperty.SetValue(slot, alpha); Call(player, "Redraw");
            }
        }
        static JObject DescribeSlot(ISkeletonPlayer player, object slot, object attachment)
        {
            var bone = Member(slot, "Bone");
            var vertices = new float[8];
            var worldMethod = attachment.GetType().GetMethods(Instance).Single(method => method.Name == "ComputeWorldVertices" &&
                method.GetParameters().Length == 4 && method.GetParameters()[0].ParameterType.IsInstanceOfType(bone));
            worldMethod.Invoke(attachment, new object[] { bone, vertices, 0, 2 });
            var region = Member(attachment, "RendererObject");
            var atlas = new JObject();
            foreach (string name in new[] { "name", "x", "y", "width", "height", "originalWidth", "originalHeight", "offsetX", "offsetY", "degrees", "u", "v", "u2", "v2" })
                atlas[name] = JToken.FromObject(Member(region, name));
            var page = Member(region, "page"); var texture = (Texture2D)Member(page, "rendererObject");
            return new JObject { ["slot"] = Member(Member(slot, "Data"), "Name").ToString(),
                ["attachment"] = Member(attachment, "Name").ToString(), ["attachmentType"] = attachment.GetType().FullName,
                ["blendMode"] = Member(Member(slot, "Data"), "BlendMode").ToString(), ["alpha"] = (float)Member(slot, "A"),
                ["nativeWorldVertices"] = new JArray(vertices), ["uvs"] = JArray.FromObject(Member(attachment, "UVs")), ["atlasRegion"] = atlas,
                ["texture"] = UnityEditor.AssetDatabase.GetAssetPath(texture), ["textureSize"] = new JArray(texture.width, texture.height),
                ["textureWrap"] = texture.wrapMode.ToString(), ["textureFilter"] = texture.filterMode.ToString(),
                ["shaders"] = new JArray(player.Root.GetComponentsInChildren<MeshRenderer>().SelectMany(renderer => renderer.sharedMaterials).Select(material => material.shader.name).Distinct()),
                ["rootLocalToWorld"] = player.Root.transform.localToWorldMatrix.ToString("R") };
        }
        static object Member(object target, string name)
        {
            var property = target.GetType().GetProperty(name, Instance);
            return property != null ? property.GetValue(target) : target.GetType().GetField(name, Instance).GetValue(target);
        }
        static JArray Compare(string output)
        {
            var images = new List<Texture2D>();
            try
            {
                foreach (string phase in new[] { "EmblemOn", "EmblemOff", "EmblemRestored" })
                {
                    var image = new Texture2D(2, 2, TextureFormat.RGBA32, false); images.Add(image);
                    Assert.That(ImageConversion.LoadImage(image, File.ReadAllBytes(Path.Combine(output, phase + ".png"))), Is.True);
                    Assert.That(image.width, Is.EqualTo(2464)); Assert.That(image.height, Is.EqualTo(1200));
                }
                var pixels = images.Select(image => image.GetPixels32()).ToArray();
                var bands = new JArray();
                foreach (var band in new[] { (First: 185, Last: 215), (First: 400, Last: 430) })
                {
                    var rows = new JArray();
                    for (int y = band.First; y <= band.Last; y++)
                    {
                        var count = new int[3]; long onOffDifference = 0, onRestoredDifference = 0;
                        foreach (var span in new[] { (First: 64, Last: 600), (First: 1800, Last: 2400) })
                            for (int x = span.First; x < span.Last; x++)
                            {
                                int index = (1199 - y) * 2464 + x;
                                for (int i = 0; i < 3; i++)
                                {
                                    var c = pixels[i][index];
                                    if (c.r >= 60 && c.r >= c.g * 1.1f && c.g >= c.b * 1.4f) count[i]++;
                                }
                                var a = pixels[0][index]; var b = pixels[1][index]; var c2 = pixels[2][index];
                                onOffDifference += Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
                                onRestoredDifference += Math.Abs(a.r - c2.r) + Math.Abs(a.g - c2.g) + Math.Abs(a.b - c2.b);
                            }
                        rows.Add(new JObject { ["topDownY"] = y, ["goldOn"] = count[0], ["goldOff"] = count[1], ["goldRestored"] = count[2],
                            ["onOffRgbL1"] = onOffDifference, ["onRestoredRgbL1"] = onRestoredDifference });
                    }
                    bands.Add(new JObject { ["yFirst"] = band.First, ["yLast"] = band.Last,
                        ["mask"] = "diagnostic only: r>=60,r>=1.1g,g>=1.4b; left64..599/right1800..2399; no acceptance threshold",
                        ["rows"] = rows });
                }
                return bands;
            }
            finally { foreach (var image in images) UnityEngine.Object.DestroyImmediate(image); }
        }
        static Type Find(string shortName) => AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("AstralOath.Client.Tests." + shortName)).Single(type => type != null);
        static object Field(object target, string name) => target.GetType().GetField(name, Instance).GetValue(target);
        static object Call(object target, string name, params object[] args)
        { try { return target.GetType().GetMethod(name, Instance).Invoke(target, args); } catch (TargetInvocationException error) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; } }
        static IEnumerator Until(Func<bool> ready)
        { float end = Time.realtimeSinceStartup + 30; while (!ready()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), "The actual winner lifecycle did not settle."); yield return null; } }
        static int Bits(float value) => BitConverter.ToInt32(BitConverter.GetBytes(value), 0);
        static string Hash(string value)
        { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value.TrimStart('\ufeff').Replace("\r\n", "\n")))).Replace("-", "").ToLowerInvariant(); }
        static string FileHash(string path)
        { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
    }
}
#endif
