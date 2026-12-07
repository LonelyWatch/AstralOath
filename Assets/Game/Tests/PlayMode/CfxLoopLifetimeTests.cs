#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.CharacterLab;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    // All unchanged61 original primitives and full real dependency closure.
    // Isolated lifecycle/visible-crowd regression, not original camera/layout acceptance.
    public sealed class CfxLoopLifetimeTests
    {
        const string Source = "effect/magicbook_fire_c_skill03_fighting.cfx";
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] CrowdSources = { "magicbook_fire_c_male1", "magicbook_fire_c_male2", "magicbook_fire_c_female" };
        [UnityTest] public IEnumerator BattleFullOriginalCrowdLoopsUntilItsFiniteParentExpires() => Run(false);
        [UnityTest] public IEnumerator LabFullOriginalCrowdLoopsUntilItsFiniteParentExpires() => Run(true);
        IEnumerator Run(bool lab)
        {
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null));
            var rows = JObject.Parse(File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json"))["entries"].OfType<JObject>().ToArray();
            JObject Entry(string source, string type) => rows.Single(r => (string)r["source"] == source && (string)r["type"] == type);
            T Load<T>(string address) where T : Object => AssetDatabase.LoadAssetAtPath<T>((string)rows.Single(r => (string)r["address"] == address)["path"]);
            JObject Read(JObject row) => JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>((string)row["path"]).text);
            var cfx = Read(Entry(Source, "effect")); Assert.That(cfx["primitive"], Has.Count.EqualTo(61));
            var crowd = cfx["primitive"].OfType<JObject>().Where(p => CrowdSources.Contains((string)p["source"]) && (string)p["ani"] == "fighting").ToArray();
            Assert.That(crowd, Has.Length.EqualTo(25)); Assert.That(crowd.All(p => (int)p["loop"] == 1 && p["lifeTime"] == null), Is.True);
            var actualDelays = crowd.Select(p => double.Parse((string)p["delay"], System.Globalization.CultureInfo.InvariantCulture) / 1000d).ToArray();
            Assert.That(actualDelays.All(delay => double.IsFinite(delay) && delay >= 0 && delay < .95), Is.True, "Choose the full-crowd baseline after every actual original child delay, without rewriting any source field.");
            var childTimings = new JArray(cfx["primitive"].OfType<JObject>().Select((part,index) => new {part,index}).Where(row => crowd.Contains(row.part)).Select(row => new JObject { ["index"] = row.index, ["source"] = row.part["source"], ["delayMs"] = row.part["delay"], ["attach"] = row.part["attach"] }));
            var parents = cfx["primitive"].OfType<JObject>().Where(p => new[] { "magicbook_fire_c_fighting_one", "magicbook_fire_c_fighting_two", "magicbook_fire_c_fighting_front" }.Contains((string)p["source"])).ToArray();
            Assert.That(parents, Has.Length.EqualTo(3));
            foreach (var parent in parents) Assert.That((string)parent["lifeTime"], Is.EqualTo("2498"));
            var docs = new Dictionary<string, TextAsset>(StringComparer.Ordinal);
            var skeletons = new Dictionary<string, SkeletonPlayerSource>(StringComparer.Ordinal);
            var textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
            var descriptors = new Dictionary<string, JObject>(StringComparer.Ordinal);
            void Add(JObject row)
            {
                string source = (string)row["source"], type = (string)row["type"];
                if (type == "texture") { textures[source] = AssetDatabase.LoadAssetAtPath<Texture2D>((string)row["path"]); return; }
                if (type == "skeleton")
                {
                    if (skeletons.ContainsKey(source)) return;
                    var d = Read(row); descriptors[source] = d; string atlas = (string)d["atlasAddress"];
                    skeletons[source] = new SkeletonPlayerSource(Load<TextAsset>((string)d["jsonAddress"]).text, string.IsNullOrEmpty(atlas) ? "" : Load<TextAsset>(atlas).text,
                        d["pages"].OfType<JObject>().ToDictionary(page => (string)page["name"], page => Load<Texture2D>((string)page["address"])), (bool)d["premultipliedAlpha"], (float)d["scale"]);
                    return;
                }
                if (docs.ContainsKey(source)) return;
                docs[source] = AssetDatabase.LoadAssetAtPath<TextAsset>((string)row["path"]);
                if (type == "particle") foreach (string address in row["dependencies"].Values<string>()) Add(rows.Single(r => (string)r["address"] == address));
            }
            Add(Entry(Source, "effect"));
            foreach (var p in cfx["primitive"].OfType<JObject>())
                Add(Entry("effect/" + p["source"] + ((string)p["format"] == "spine" ? ".scsp" : ".particle"), (string)p["format"] == "spine" ? "skeleton" : "particle"));
            string output = Environment.GetEnvironmentVariable("ASTRAL_CFX_LOOP_DIR");
            if (string.IsNullOrEmpty(output)) output = Path.GetFullPath(".artifacts/TestCaptures/CfxLoopLifetimeTests");
            Assert.That(Path.IsPathRooted(output), Is.True); output = Path.Combine(output, lab ? "Lab" : "Battle"); Directory.CreateDirectory(output);
            var world = new GameObject(NodeLabel.Format("Full original61 loop lifetime")); world.SetActive(false);
            var cam = new GameObject("LoopLifecycleCamera"); cam.transform.SetParent(world.transform, false); var camera = cam.AddComponent<Camera>();
            camera.enabled = false; camera.orthographic = true; camera.aspect = 16f / 9f; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black; camera.cullingMask = 1 << 30;
            var factory = new SkeletonPlayerFactory(); var recorder = new Recorder(factory);
            ISkeletonPlayer caster = null; BindingScope scope = null; ServiceRegistry services = null; IDisposable playback = null; object actor = null;
            var diagnostics = new List<string>(); Type runtime = null;
            try
            {
                if (lab)
                {
                    caster = factory.Create(skeletons["effect/magicbook_fire_c_male1.scsp"], world.transform); caster.Root.GetComponent<MeshRenderer>().forceRenderingOff = true;
                    scope = new BindingScope(default); services = new ServiceRegistry(default); services.AddBorrowed<IAssetService>(new NoAssets());
                    var context = new CharacterLabLaunchContext(services, scope, world.transform, world.transform, camera, recorder, new SilentAudio());
                    playback = new CharacterEffectStage(context, scope, caster, "hazel-original61-loop", true, diagnostics.Add, null); runtime = playback.GetType();
                    var liveSkeletons = (Dictionary<string, SkeletonPlayerSource>)runtime.GetField("skeletons", Members).GetValue(playback);
                    foreach (var pair in skeletons) liveSkeletons.Add(pair.Key, pair.Value);
                    var liveDocs = (Dictionary<string, JObject>)runtime.GetField("documents", Members).GetValue(playback); foreach (var pair in docs) liveDocs.Add(pair.Key, JObject.Parse(pair.Value.text));
                    var liveTextures = (Dictionary<string, Texture2D>)runtime.GetField("textures", Members).GetValue(playback); foreach (var pair in textures) liveTextures.Add(pair.Key, pair.Value);
                }
                else
                {
                    var actorType = Type.GetType("AstralOath.Client.BattleScene.BattlePreviewActor, AstralOath.Client.BattleScene", true); runtime = actorType.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentation", true);
                    var assetType = actorType.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentationAsset", true); var assets = new List<object>();
                    foreach (string source in skeletons.Keys.Concat(docs.Keys).Concat(textures.Keys))
                    {
                        var item = Activator.CreateInstance(assetType); void Set(string name, object value) => assetType.GetField(name).SetValue(item, value); Set("source", source);
                        if (skeletons.TryGetValue(source, out var s))
                        {
                            var d = descriptors[source]; Set("document", Load<TextAsset>((string)d["jsonAddress"])); string atlas = (string)d["atlasAddress"]; if (!string.IsNullOrEmpty(atlas)) Set("atlas", Load<TextAsset>(atlas));
                            Set("scale", s.Scale); Set("premultipliedAlpha", s.PremultipliedAlpha); Set("pageNames", s.Textures.Keys.ToArray()); Set("pages", s.Textures.Values.ToArray());
                        }
                        else if (docs.TryGetValue(source, out var doc)) Set("document", doc); else Set("texture", textures[source]); assets.Add(item);
                    }
                    var array = Array.CreateInstance(assetType, assets.Count); for (int i = 0; i < assets.Count; i++) array.SetValue(assets[i], i);
                    var anchor = new GameObject("OriginalCFXActor"); anchor.transform.SetParent(world.transform, false); actor = anchor.AddComponent(actorType);
                    playback = (IDisposable)Activator.CreateInstance(runtime, world.transform, Array.Empty<TextAsset>(), array, camera, null, null); runtime.GetField("caster", Members).SetValue(playback, actor);
                }
                world.SetActive(true);
                if (lab) ((CharacterEffectStage)playback).Effect(new JObject { ["source"] = Source, ["location"] = 11, ["scale"] = 1, ["id"] = "whole61" });
                else runtime.GetMethod("Cfx", Members).Invoke(playback, new object[] { Source, actor, Array.CreateInstance(actor.GetType(), 0), (int?)11, 1f, Vector2.zero, false, Vector2.zero, null, false, false, false, null, "whole61" });
                MeshRenderer[] Bodies()
                {
                    if (lab) return CrowdSources.SelectMany(name => recorder.Created.TryGetValue(skeletons["effect/" + name + ".scsp"], out var players) ? players : Enumerable.Empty<ISkeletonPlayer>())
                        .Where(player => player.Root && player.Root.activeInHierarchy).Select(player => player.Root.GetComponent<MeshRenderer>()).Where(renderer => renderer.enabled && !renderer.forceRenderingOff).ToArray();
                    return world.GetComponentsInChildren<MeshRenderer>(false).Where(renderer => CrowdSources.Any(name => renderer.name == NodeLabel.Format(name)) && renderer.enabled && !renderer.forceRenderingOff).ToArray();
                }
                var frames = new JArray(); float previous = 0;
                foreach (float at in new[] { .95f, 2f, 2.4f, 2.55f })
                {
                    runtime.GetMethod("Tick").Invoke(playback, new object[] { at - previous }); previous = at;
                    var bodies = Bodies();
                    if (at == .95f)
                    {
                        Assert.That(bodies.Length, Is.EqualTo(25), "The full unchanged61 fixture must actually produce all25 fighting bodies before the natural clip durations expire.");
                        var bounds = bodies[0].bounds; foreach (var renderer in bodies.Skip(1)) bounds.Encapsulate(renderer.bounds);
                        camera.transform.position = new Vector3(bounds.center.x, bounds.center.y, bounds.center.z - 10);
                        camera.orthographicSize = Mathf.Max(bounds.extents.y, bounds.extents.x / camera.aspect) * 1.08f;
                    }
                    foreach (var t in world.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 30;
                    var all = world.GetComponentsInChildren<MeshRenderer>(true); var flags = all.Select(renderer => renderer.forceRenderingOff).ToArray(); int pixels;
                    try { foreach (var renderer in all) renderer.forceRenderingOff = !bodies.Contains(renderer); pixels = Capture(camera, Path.Combine(output, "Crowd" + Mathf.RoundToInt(at * 1000).ToString("D4") + ".png")); }
                    finally { for (int i = 0; i < all.Length; i++) if (all[i]) all[i].forceRenderingOff = flags[i]; }
                    frames.Add(new JObject { ["sourceSeconds"] = at, ["liveCrowdBodies"] = bodies.Length, ["actualCrowdPixels"] = pixels });
                    if (at == .95f) Assert.That(pixels, Is.GreaterThan(1000), "Actual visible crowd pixels are required before checking their later lifetime; no particle/light mesh can satisfy this body-only pass.");
                    yield return null;
                }
                runtime.GetMethod("Tick").Invoke(playback, new object[] { 5f - previous });
                var groups = (ICollection)runtime.GetField("cfxLinks", Members).GetValue(playback);
                var diagnosticRows = lab ? diagnostics.ToArray() : ((IEnumerable)runtime.GetProperty("EditorDiagnostics", Members).GetValue(playback)).Cast<string>().ToArray();
                var receipt = new JObject { ["source"] = Source, ["originalPrimitiveCount"] = 61, ["authoredChildTimings"] = childTimings, ["untouchedSourceSha256"] = Entry(Source, "effect")["sourceSha256"], ["frames"] = frames,
                    ["groupsAfterFiveSeconds"] = groups.Count, ["diagnostics"] = new JArray(diagnosticRows), ["camera"] = "Fit only to the genuine full crowd at0.95s, then fixed. Functional lifecycle view, not original cinematic layout acceptance." };
                if (!lab) { float full = (float)runtime.GetProperty("FullDuration", Members).GetValue(playback); receipt["fullDuration"] = full; Assert.That(float.IsFinite(full) && full < 10, Is.True, "A bounded parent must not make the overall graph infinite."); }
                File.WriteAllText(Path.Combine(output, "Receipt.json"), receipt.ToString());
                foreach (float at in new[] { 2f, 2.4f })
                {
                    var frame = frames.OfType<JObject>().Single(row => (float)row["sourceSeconds"] == at);
                    Assert.That((int)frame["liveCrowdBodies"], Is.EqualTo(25), "Original loop1 crowd at" + at + "s must remain until its2498ms finite parent lifetime, not disappear after one0.8/1.0/1.2s child clip.");
                    Assert.That((int)frame["actualCrowdPixels"], Is.GreaterThan(1000));
                }
                Assert.That((int)frames.Last["liveCrowdBodies"], Is.Zero, "No crowd or looping child may outlive the original finite parent."); Assert.That((int)frames.Last["actualCrowdPixels"], Is.Zero);
                Assert.That(groups.Count, Is.Zero, "All finite original source visuals/tails and their ownership maps must retire naturally.");
            }
            finally { playback?.Dispose(); caster?.Dispose(); scope?.Dispose(); services?.Dispose(); world.SetActive(false); Object.Destroy(world); }
            yield return null;
        }
        static int Capture(Camera camera, string path)
        {
            var target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); var image = new Texture2D(1280, 720, TextureFormat.RGBA32, false); var old = RenderTexture.active;
            try { Assert.That(target.Create(), Is.True); camera.targetTexture = target; camera.Render(); RenderTexture.active = target; image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG()); var pixels = image.GetPixels32(); var bg = pixels[0]; return pixels.Count(pixel => Mathf.Abs(pixel.r - bg.r) > 3 || Mathf.Abs(pixel.g - bg.g) > 3 || Mathf.Abs(pixel.b - bg.b) > 3); }
            finally { camera.targetTexture = null; RenderTexture.active = old; target.Release(); Object.Destroy(target); Object.Destroy(image); }
        }
        sealed class Recorder : ISkeletonPlayerFactory
        {
            readonly ISkeletonPlayerFactory real; public readonly Dictionary<SkeletonPlayerSource, List<ISkeletonPlayer>> Created = new Dictionary<SkeletonPlayerSource, List<ISkeletonPlayer>>();
            public Recorder(ISkeletonPlayerFactory real) { this.real = real; }
            public ISkeletonPlayer Create(SkeletonPlayerSource source, Transform parent) { var result = real.Create(source, parent); if (!Created.TryGetValue(source, out var values)) Created.Add(source, values = new List<ISkeletonPlayer>()); values.Add(result); return result; }
        }
        sealed class NoAssets : IAssetService { public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object => Task.FromException<T>(new InvalidOperationException("Full exact61 sources already loaded from real manifest closure.")); }
        sealed class SilentAudio : ICharacterAudioService { public bool IsAvailable => false; public string Diagnostic => "Loop lifecycle only"; public ICharacterAudioPlayback PlayEvent(string path) => throw new NotSupportedException(); public ICharacterAudioPlayback PlayVoice(string key) => throw new NotSupportedException(); }
    }
}
#endif
