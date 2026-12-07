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
    public sealed class CfxTintContractTests
    {
        const string Source = "effect/magicbook_fire_c_skill03_fighting.cfx";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        JObject[] rows;
        string output;
        [SetUp] public void Setup()
        {
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null));
            rows = JObject.Parse(File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json"))["entries"].OfType<JObject>().ToArray();
            output = Environment.GetEnvironmentVariable("ASTRAL_CFX_TINT_CONTRACT_DIR");
            if (string.IsNullOrEmpty(output)) output = Path.GetFullPath(".artifacts/TestCaptures/CfxTintContractTests");
            Assert.That(Path.IsPathRooted(output), Is.True); Directory.CreateDirectory(output);
        }
        JObject Original() => JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>((string)Entry(Source, "effect")["path"]).text);
        JObject Entry(string source, string type) => rows.Single(r => (string)r["source"] == source && (string)r["type"] == type);
        T Load<T>(string address) where T : Object => AssetDatabase.LoadAssetAtPath<T>((string)rows.Single(r => (string)r["address"] == address)["path"]);
        JObject Part(int index) => (JObject)Original()["primitive"][index].DeepClone();
        JObject Document(params JObject[] children)
        {
            var original = Original(); var result = (JObject)original.DeepClone(); var parts = new JArray();
            foreach (var parentName in children.Select(p => ((string)p["attach"]).Split('/')[0]).Distinct())
                parts.Add(original["primitive"].OfType<JObject>().Single(p => (string)p["source"] == parentName).DeepClone());
            foreach (var child in children) parts.Add(child.DeepClone()); result["primitive"] = parts; return result;
        }
        [UnityTest] public IEnumerator LabConsumesOriginalStaticAndInstantColorAtAuthoredTime()
        {
            var colored = Part(2); var plain = (JObject)colored.DeepClone(); plain.Remove("color");
            Assert.That(Difference(Render(true, Document(plain), .715f, "LabStaticPlain"), Render(true, Document(colored), .715f, "LabStaticColor")), Is.GreaterThan(250));
            var action = Part(45); var control = (JObject)action.DeepClone(); control.Remove("actions");
            Assert.That(Difference(Render(true, Document(control), .64f, "LabActionPlainBefore"), Render(true, Document(action), .64f, "LabActionBefore")), Is.LessThanOrEqualTo(4));
            Assert.That(Difference(Render(true, Document(control), .68f, "LabActionPlainAfter"), Render(true, Document(action), .68f, "LabActionAfter")), Is.GreaterThan(250));
            yield return null;
        }
        [UnityTest] public IEnumerator ExplicitWhiteIsPixelIdenticalToTheOriginalMissingColor()
        {
            foreach (bool lab in new[] { false, true })
            {
                var plain = Part(2); plain.Remove("color"); var white = (JObject)plain.DeepClone(); white["color"] = "255,255,255";
                Assert.That(Difference(Render(lab, Document(plain), .715f, Name(lab, "DefaultWhite")), Render(lab, Document(white), .715f, Name(lab, "ExplicitWhite"))), Is.LessThanOrEqualTo(4), Name(lab, "Default white must preserve original pixels"));
            }
            yield return null;
        }
        [UnityTest] public IEnumerator ExistingOpacityAndSourceRgbBothAffectTheSameLiveRenderer()
        {
            var colored = Part(2); var faded = (JObject)colored.DeepClone();
            faded["actions"] = new JArray(new JObject { ["action"] = "Opacity", ["delay"] = "0", ["interval"] = "0", ["from"] = "0.35", ["to"] = "0.35" });
            var plainFaded = (JObject)faded.DeepClone(); plainFaded.Remove("color");
            var opaque = Render(false, Document(colored), .715f, "TintOpaque");
            var dim = Render(false, Document(faded), .715f, "TintAndOpacity");
            var white = Render(false, Document(plainFaded), .715f, "WhiteAndOpacity");
            Assert.That(Difference(opaque, dim), Is.GreaterThan(250), "Tint updater cannot overwrite the opacity block.");
            Assert.That(Sum(dim), Is.LessThan(Sum(opaque) * .8), "Authored opacity must reduce actual premultiplied output.");
            Assert.That(Difference(dim, white), Is.GreaterThan(250), "Opacity updater cannot erase RGB tint.");
            yield return null;
        }
        [UnityTest] public IEnumerator TwoSameSourceInstancesSharingAMaterialKeepTheirOwnColors()
        {
            foreach (bool lab in new[] { false, true })
            {
                var gold = Part(2); var red = (JObject)gold.DeepClone(); red["attach"] = "magicbook_fire_c_fighting_one/one_2"; red["color"] = "255,0,0";
                using var h = new Harness(this, lab, Document(gold, red)); h.Start(); h.Tick(.715f);
                var renderers = h.FxBodies(); Assert.That(renderers, Has.Length.EqualTo(2));
                // Native SkeletonMesh owns separate materials; deliberately share this same-source material only in the fixture.
                renderers[1].sharedMaterials = renderers[0].sharedMaterials;
                Assert.That(renderers[0].sharedMaterial, Is.SameAs(renderers[1].sharedMaterial), "This must exercise shared material, not two independently cloned materials.");
                var first = h.Capture(renderers[0], Name(lab, "SharedGold")); var second = h.Capture(renderers[1], Name(lab, "SharedRed"));
                Assert.That(Difference(first, second), Is.GreaterThan(250), "A material-level tint or reused instance block must not make both identical.");
            }
            yield return null;
        }
        [UnityTest] public IEnumerator UnsupportedColorDataIsDiagnosedWithoutRemovingOriginalVisibleSpine()
        {
            foreach (bool lab in new[] { false, true })
            {
                foreach (string invalid in new[] { "rgb", "interval", "easing", "fromTo" })
                {
                    var part = Part(invalid == "rgb" ? 2 : 45); var control = (JObject)part.DeepClone();
                    if (invalid == "rgb") { part["color"] = "NaN,102,0"; control.Remove("color"); }
                    else
                    {
                        control.Remove("actions"); var action = (JObject)part["actions"][0];
                        if (invalid == "interval") action["interval"] = "100";
                        if (invalid == "easing") action["easing"] = "guessed";
                        if (invalid == "fromTo") action["to"] = "255,255,255";
                    }
                    float at = invalid == "rgb" ? .715f : .68f;
                    var plain = Render(lab, Document(control), at, Name(lab, "UnsupportedPlain" + invalid));
                    using var h = new Harness(this, lab, Document(part)); h.Start(); h.Tick(at);
                    var pixels = h.Capture(h.FxBodies().Single(), Name(lab, "Unsupported" + invalid));
                    Assert.That(Difference(plain, pixels), Is.LessThanOrEqualTo(4), "An unsupported color instruction must retain the original visible body and current supported tint.");
                    Assert.That(h.Diagnostics.Any(d => d.Contains("Unsupported CFX color") || d.Contains("Unsupported CFX Color action")), Is.True, "Unsupported source color must be an explicit source diagnostic.");
                }
            }
            yield return null;
        }
        [UnityTest] public IEnumerator NamedStopRetiresColorTracksAndNeverRunsAnExpiredAction()
        {
            foreach (bool lab in new[] { false, true })
            {
                using var h = new Harness(this, lab, Document(Part(45)));
                int scopeBefore = h.ScopeCount;
                for (int i = 0; i < 20; i++)
                {
                    h.Start(); h.Tick(.2f);
                    if (i == 0) h.Capture(h.FxBodies().Single(), Name(lab, "BeforeEarlyStop"));
                    h.Stop(); Assert.That(h.TintCount, Is.Zero, "STOP must immediately retire per-player color metadata.");
                    h.Tick(1f); Assert.That(h.FxBodies(), Is.Empty, "666ms color must not revive a stopped primitive.");
                    Assert.That(h.TintCount, Is.Zero);
                    if (lab) Assert.That(h.ScopeCount, Is.EqualTo(scopeBefore), "Tint must not add a retained scope lease each repeat.");
                }
                Assert.That(h.CaptureBackground(Name(lab, "AfterTwentyStops")), Is.Zero);
            }
            yield return null;
        }
        Color32[] Render(bool lab, JObject document, float seconds, string name)
        { using var h = new Harness(this, lab, document); h.Start(); h.Tick(seconds); return h.Capture(h.FxBodies().Single(), name); }
        static string Name(bool lab, string suffix) => (lab ? "Lab" : "Battle") + suffix;
        static int Difference(Color32[] a, Color32[] b)
        { Assert.That(a.Length, Is.EqualTo(b.Length)); int count = 0; for (int i = 0; i < a.Length; i++) if (Mathf.Abs(a[i].r - b[i].r) > 3 || Mathf.Abs(a[i].g - b[i].g) > 3 || Mathf.Abs(a[i].b - b[i].b) > 3) count++; return count; }
        static long Sum(Color32[] pixels) => pixels.Sum(p => (long)p.r + p.g + p.b);
        sealed class Harness : IDisposable
        {
            readonly CfxTintContractTests test;
            readonly bool lab;
            readonly JObject document;
            readonly GameObject world;
            readonly Camera camera;
            readonly object stage;
            readonly Type runtime, actorType, assetType;
            readonly List<Object> owned = new List<Object>();
            readonly List<string> diagnostics = new List<string>();
            readonly ISkeletonPlayerFactory factory;
            readonly ISkeletonPlayer caster;
            readonly BindingScope scope;
            readonly ServiceRegistry services;
            readonly object actor;
            public Harness(CfxTintContractTests test, bool lab, JObject document)
            {
                this.test = test; this.lab = lab; this.document = document;
                world = new GameObject(NodeLabel.Format("CFX color compatibility")); world.SetActive(false);
                var cam = new GameObject("TintCamera"); cam.transform.SetParent(world.transform, false); camera = cam.AddComponent<Camera>();
                camera.enabled = false; camera.orthographic = true; camera.aspect = 1; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black; camera.cullingMask = 1 << 30;
                if (lab)
                {
                    factory = new SkeletonPlayerFactory(); caster = factory.Create(Skeleton((string)document["primitive"].Last["source"]), world.transform);
                    caster.Root.name = NodeLabel.Format("Borrowed tint fixture caster"); caster.Root.GetComponent<MeshRenderer>().forceRenderingOff = true;
                    scope = new BindingScope(default); services = new ServiceRegistry(default); services.AddBorrowed<IAssetService>(new NoAssets());
                    var context = new CharacterLabLaunchContext(services, scope, world.transform, world.transform, camera, factory, new SilentAudio());
                    stage = new CharacterEffectStage(context, scope, caster, "tint-fixture", true, diagnostics.Add, null); runtime = stage.GetType();
                    var skeletons = (Dictionary<string, SkeletonPlayerSource>)runtime.GetField("skeletons", Private).GetValue(stage);
                    foreach (string source in document["primitive"].Select(p => (string)p["source"]).Distinct()) skeletons.Add("effect/" + source + ".scsp", Skeleton(source));
                    ((Dictionary<string, JObject>)runtime.GetField("documents", Private).GetValue(stage)).Add(Source, document);
                }
                else
                {
                    actorType = Type.GetType("AstralOath.Client.BattleScene.BattlePreviewActor, AstralOath.Client.BattleScene", true); runtime = actorType.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentation", true); assetType = actorType.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentationAsset", true);
                    var anchor = new GameObject("TintActor"); anchor.transform.SetParent(world.transform, false); actor = anchor.AddComponent(actorType);
                    var values = new List<object>();
                    foreach (string source in document["primitive"].Select(p => (string)p["source"]).Distinct())
                    {
                        var s = Skeleton(source); var value = Activator.CreateInstance(assetType); void Set(string key, object v) => assetType.GetField(key).SetValue(value, v);
                        var json = new TextAsset(s.Json); var atlas = new TextAsset(s.Atlas); owned.Add(json); owned.Add(atlas);
                        Set("source", "effect/" + source + ".scsp"); Set("document", json); Set("atlas", atlas); Set("scale", s.Scale); Set("premultipliedAlpha", s.PremultipliedAlpha); Set("pageNames", s.Textures.Keys.ToArray()); Set("pages", s.Textures.Values.ToArray()); values.Add(value);
                    }
                    var text = new TextAsset(document.ToString()); owned.Add(text); var cfx = Activator.CreateInstance(assetType); assetType.GetField("source").SetValue(cfx, Source); assetType.GetField("document").SetValue(cfx, text); values.Add(cfx);
                    var array = Array.CreateInstance(assetType, values.Count); for (int i = 0; i < values.Count; i++) array.SetValue(values[i], i);
                    stage = Activator.CreateInstance(runtime, world.transform, Array.Empty<TextAsset>(), array, camera, null, null); runtime.GetField("caster", Private).SetValue(stage, actor);
                }
                world.SetActive(true);
            }
            SkeletonPlayerSource Skeleton(string name)
            {
                var d = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>((string)test.Entry("effect/" + name + ".scsp", "skeleton")["path"]).text);
                string atlas = (string)d["atlasAddress"];
                return new SkeletonPlayerSource(test.Load<TextAsset>((string)d["jsonAddress"]).text, string.IsNullOrEmpty(atlas) ? "" : test.Load<TextAsset>(atlas).text,
                    d["pages"].OfType<JObject>().ToDictionary(p => (string)p["name"], p => test.Load<Texture2D>((string)p["address"])), (bool)d["premultipliedAlpha"], (float)d["scale"]);
            }
            public void Start()
            {
                if (lab) ((CharacterEffectStage)stage).Effect(new JObject { ["source"] = Source, ["location"] = 1, ["id"] = "tint" });
                else runtime.GetMethod("Cfx", Private).Invoke(stage, new object[] { Source, actor, Array.CreateInstance(actorType, 0), (int?)1, 1f, Vector2.zero, false, Vector2.zero, null, false, false, false, null, "tint" });
            }
            public void Tick(float value) => runtime.GetMethod("Tick").Invoke(stage, new object[] { value });
            public void Stop()
            { if (lab) runtime.GetMethod("Remove", Private).Invoke(stage, new object[] { "tint" }); else runtime.GetMethod("StopEffects", Private).Invoke(stage, new object[] { new JObject { ["targetId"] = "tint" } }); }
            public int TintCount => (runtime.GetField("primitiveTints", Private)?.GetValue(stage) as ICollection)?.Count ?? 0;
            public int ScopeCount
            { get { if (!lab) return 0; var c = typeof(BindingScope).GetField("cleanup", Private).GetValue(scope); return (int)c.GetType().GetProperty("Count").GetValue(c); } }
            public string[] Diagnostics => lab ? diagnostics.ToArray() : ((IEnumerable)runtime.GetProperty("EditorDiagnostics", Private).GetValue(stage)).Cast<string>().ToArray();
            public MeshRenderer[] FxBodies()
            {
                if (lab)
                    return ((Dictionary<ISkeletonPlayer, float>)runtime.GetField("active", Private).GetValue(stage)).Keys
                        .Where(p => p != caster && p.Root && p.Root.activeInHierarchy)
                        .Select(p => p.Root.GetComponent<MeshRenderer>()).Where(r => r.enabled && !r.forceRenderingOff && r.GetComponent<MeshFilter>().sharedMesh.vertexCount > 0).ToArray();
                return world.GetComponentsInChildren<MeshRenderer>(false).Where(r => document["primitive"].Any(p => p["attach"] != null && r.name == NodeLabel.Format((string)p["source"])) && r.enabled && !r.forceRenderingOff).ToArray();
            }
            public Color32[] Capture(MeshRenderer renderer, string name)
            {
                Assert.That(renderer.enabled && renderer.gameObject.activeInHierarchy, Is.True); Assert.That(renderer.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
                var all = world.GetComponentsInChildren<MeshRenderer>(true); var flags = all.Select(r => r.forceRenderingOff).ToArray();
                try
                {
                    foreach (var r in all) r.forceRenderingOff = r != renderer;
                    var bounds = renderer.bounds; camera.transform.position = new Vector3(bounds.center.x, bounds.center.y, bounds.center.z - 10); camera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y) * 1.2f;
                    var pixels = RawCapture(name); Assert.That(Visible(pixels), Is.GreaterThan(250), "Actual visible pixels are a precondition, not mesh-count evidence.");
                    File.WriteAllLines(Path.Combine(test.output, name + ".diagnostics.txt"), Diagnostics); return pixels;
                }
                finally { for (int i = 0; i < all.Length; i++) if (all[i]) all[i].forceRenderingOff = flags[i]; }
            }
            public int CaptureBackground(string name) => Visible(RawCapture(name));
            static int Visible(Color32[] pixels) { var bg = pixels[0]; return pixels.Count(p => Mathf.Abs(p.r - bg.r) > 3 || Mathf.Abs(p.g - bg.g) > 3 || Mathf.Abs(p.b - bg.b) > 3); }
            Color32[] RawCapture(string name)
            {
                foreach (var t in world.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 30;
                var target = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32); var image = new Texture2D(512, 512, TextureFormat.RGBA32, false); var before = RenderTexture.active;
                try { Assert.That(target.Create(), Is.True); camera.targetTexture = target; camera.Render(); RenderTexture.active = target; image.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); image.Apply(); File.WriteAllBytes(Path.Combine(test.output, name + ".png"), image.EncodeToPNG()); return image.GetPixels32(); }
                finally { camera.targetTexture = null; RenderTexture.active = before; target.Release(); Object.Destroy(target); Object.Destroy(image); }
            }
            public void Dispose()
            { (stage as IDisposable)?.Dispose(); caster?.Dispose(); (factory as IDisposable)?.Dispose(); scope?.Dispose(); services?.Dispose(); world.SetActive(false); Object.Destroy(world); foreach (var o in owned) Object.Destroy(o); }
        }
        sealed class NoAssets : IAssetService
        { public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object => Task.FromException<T>(new InvalidOperationException("Exact original imports only.")); }
        sealed class SilentAudio : ICharacterAudioService
        { public bool IsAvailable => false; public string Diagnostic => "Color only"; public ICharacterAudioPlayback PlayEvent(string path) => throw new NotSupportedException(); public ICharacterAudioPlayback PlayVoice(string key) => throw new NotSupportedException(); }
    }
}
#endif
