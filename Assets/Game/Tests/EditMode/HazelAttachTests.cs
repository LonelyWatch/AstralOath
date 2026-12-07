using System;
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
using Object = UnityEngine.Object;

namespace AstralOath.Tests
{
    // Three unchanged original primitives isolate native CFX parent/child binding.
    // This is not a full-skill visual-acceptance fixture.
    public sealed class HazelAttachTests
    {
        const string Cfx = "effect/magicbook_fire_c_skill03_fighting.cfx";
        const string Parent = "magicbook_fire_c_fighting_one";
        const string Male = "magicbook_fire_c_male1";
        const string Female = "magicbook_fire_c_female";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject world;
        Camera camera;
        JObject manifest;
        Dictionary<string, JObject> byAddress;
        readonly List<Object> owned = new List<Object>();

        [SetUp] public void Setup()
        {
            manifest = JObject.Parse(File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json"));
            byAddress = manifest["entries"].OfType<JObject>().ToDictionary(r => (string)r["address"], StringComparer.Ordinal);
            world = new GameObject(NodeLabel.Format("Hazel attach native fixture"));
            world.SetActive(false);
            var cam = new GameObject(NodeLabel.Format("Attach fixture camera"));
            cam.transform.SetParent(world.transform, false);
            camera = cam.AddComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 5.4f;
            camera.aspect = 16f / 9f; camera.transform.position = Vector3.back * 10;
        }
        [TearDown] public void Cleanup()
        {
            if (world) Object.DestroyImmediate(world);
            foreach (var item in owned) if (item) Object.DestroyImmediate(item);
            owned.Clear();
        }

        JObject Entry(string source, string kind) => manifest["entries"].OfType<JObject>()
            .Single(r => (string)r["source"] == source && (string)r["type"] == kind);
        T Load<T>(string address) where T : Object
        {
            Assert.That(byAddress.TryGetValue(address, out var entry), Is.True, "Imported source address " + address);
            var result = AssetDatabase.LoadAssetAtPath<T>((string)entry["path"]);
            Assert.That(result, Is.Not.Null, "Actual imported asset " + entry["path"]);
            return result;
        }
        SkeletonPlayerSource Source(string name)
        {
            var entry = Entry("effect/" + name + ".scsp", "skeleton");
            var descriptor = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>((string)entry["path"]).text);
            var pages = descriptor["pages"].OfType<JObject>().ToDictionary(p => (string)p["name"], p => Load<Texture2D>((string)p["address"]));
            string atlas = (string)descriptor["atlasAddress"];
            return new SkeletonPlayerSource(Load<TextAsset>((string)descriptor["jsonAddress"]).text,
                string.IsNullOrEmpty(atlas) ? "" : Load<TextAsset>(atlas).text, pages, (bool)descriptor["premultipliedAlpha"], (float)descriptor["scale"]);
        }
        JObject Slice(bool delayed = false)
        {
            var source = JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>((string)Entry(Cfx, "effect")["path"]).text);
            Assert.That(source["primitive"], Has.Count.EqualTo(61));
            var result = new JObject { ["primitive"] = new JArray() };
            var parts = (JArray)result["primitive"];
            foreach (int i in delayed ? new[] { 0, 2 } : new[] { 0, 1, 3 }) parts.Add(source["primitive"][i].DeepClone());
            Assert.That((string)parts[0]["source"], Is.EqualTo(Parent));
            Assert.That((string)parts[1]["attach"], Is.EqualTo(Parent + "/one_1"));
            return result;
        }

        void WithLab(bool delayed, Action<CharacterEffectStage, Recorder, Dictionary<string, SkeletonPlayerSource>> run)
        {
            var sources = new Dictionary<string, SkeletonPlayerSource>(StringComparer.Ordinal) {
                [Parent] = Source(Parent), [Male] = Source(Male), [Female] = Source(Female)
            };
            var real = new SkeletonPlayerFactory();
            var recorder = new Recorder(real);
            using var caster = real.Create(sources[Male], world.transform);
            using var scope = new BindingScope(default);
            using var services = new ServiceRegistry(default);
            services.AddBorrowed<IAssetService>(new NoAssets());
            var context = new CharacterLabLaunchContext(services, scope, world.transform, world.transform, camera, recorder, new SilentAudio());
            using var stage = new CharacterEffectStage(context, scope, caster, "hazel-attach-fixture", true, _ => { }, null);
            var injected = (Dictionary<string, SkeletonPlayerSource>)typeof(CharacterEffectStage).GetField("skeletons", Private).GetValue(stage);
            foreach (var pair in sources) injected.Add("effect/" + pair.Key + ".scsp", pair.Value);
            var docs = (Dictionary<string, JObject>)typeof(CharacterEffectStage).GetField("documents", Private).GetValue(stage);
            docs.Add(Cfx, Slice(delayed));
            run(stage, recorder, sources);
        }
        static JObject Cue(string id) => new JObject { ["source"] = Cfx, ["location"] = 1, ["id"] = id };
        static Vector3 Bone(ISkeletonPlayer parent, string name)
        {
            Assert.That(parent.TryGetBoneSkeletonPosition(name, out var point), Is.True);
            return parent.Root.transform.TransformPoint(point);
        }
        static void Close(Vector3 actual, Vector3 expected, string message) =>
            Assert.That(Vector2.Distance(actual, expected), Is.LessThan(.0005f), message);

        [Test] public void LabTwoOriginalChildrenOccupyTheirDistinctParentBones()
        {
            WithLab(false, (stage, players, sources) => {
                stage.Effect(Cue("a")); stage.Tick(0);
                var parent = players.Created[sources[Parent]].Single();
                var male = players.Created[sources[Male]].Single();
                var female = players.Created[sources[Female]].Single();
                Assert.That(Vector2.Distance(Bone(parent, "one_1"), Bone(parent, "one_2")), Is.GreaterThan(1f));
                Close(male.Root.transform.position, Bone(parent, "one_1"), "Native male must be at authored one_1, not actor origin.");
                Close(female.Root.transform.position, Bone(parent, "one_2"), "Native female must use a different authored bone.");
            });
        }
        [Test] public void LabChildrenFollowTheParentAnimationInTheSameTick()
        {
            WithLab(false, (stage, players, sources) => {
                stage.Effect(Cue("a")); stage.Tick(0);
                var parent = players.Created[sources[Parent]].Single(); var child = players.Created[sources[Male]].Single();
                Vector3 before = child.Root.transform.position, boneBefore = Bone(parent, "one_1");
                stage.Tick(.2f);
                var delta = Bone(parent, "one_1") - boneBefore;
                Assert.That(delta.magnitude, Is.GreaterThan(.1f), "Real intro must actually move the parent.");
                Close(child.Root.transform.position - before, delta, "Child must consume the current parent pose, not a frame-old sample.");
            });
        }
        [Test] public void LabStopCancelsAnOriginalDelayedChild()
        {
            WithLab(true, (stage, players, sources) => {
                stage.Effect(Cue("a")); stage.Tick(.1f);
                typeof(CharacterEffectStage).GetMethod("Remove", Private).Invoke(stage, new object[] { "a" });
                stage.Tick(.7f);
                var active = (Dictionary<ISkeletonPlayer, float>)typeof(CharacterEffectStage).GetField("active", Private).GetValue(stage);
                Assert.That(active, Is.Empty, "The source's 665ms child must not resurrect after STOP at100ms.");
            });
        }

        [Test] public void BattleTwoOriginalChildrenUseDistinctParentBones()
        {
            WithBattle((runtime, playback, parent, male, female, reference) => {
                Tick(runtime, playback, 0);
                var a = Find(Parent); var b = Find(Male); var c = Find(Female);
                reference.Play("intro", false);
                Assert.That(reference.TryGetBoneSkeletonPosition("one_1", out var one), Is.True);
                Assert.That(reference.TryGetBoneSkeletonPosition("one_2", out var two), Is.True);
                Close(b.position, a.TransformPoint(one), "Battle child one_1 must bind the actual parent instance.");
                Close(c.position, a.TransformPoint(two), "Battle child one_2 must not collapse onto the actor origin.");
            });
        }
        [Test] public void BattleChildrenFollowTheParentWithoutAFrameDelay()
        {
            WithBattle((runtime, playback, parent, male, female, reference) => {
                Tick(runtime, playback, 0); var body = Find(Male); var parentBody = Find(Parent);
                reference.Play("intro", false); reference.TryGetBoneSkeletonPosition("one_1", out var one);
                Vector3 before = body.position, boneBefore = parentBody.TransformPoint(one);
                Tick(runtime, playback, .2f); reference.Tick(.2f); reference.TryGetBoneSkeletonPosition("one_1", out one);
                var delta = parentBody.TransformPoint(one) - boneBefore;
                Assert.That(delta.magnitude, Is.GreaterThan(.1f));
                Close(body.position - before, delta, "Battle must advance the parent before applying child binding.");
            });
        }
        Transform Find(string name) => world.GetComponentsInChildren<Transform>(true)
            .Single(t => t.name == NodeLabel.Format(name) && t.GetComponent<MeshRenderer>());
        static void Tick(Type runtime, object playback, float delta) => runtime.GetMethod("Tick").Invoke(playback, new object[] { delta });
        void WithBattle(Action<Type, object, SkeletonPlayerSource, SkeletonPlayerSource, SkeletonPlayerSource, ISkeletonPlayer> run)
        {
            var actorType = Type.GetType("AstralOath.Client.BattleScene.BattlePreviewActor, AstralOath.Client.BattleScene", true);
            var runtime = actorType.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentation", true);
            var assetType = actorType.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentationAsset", true);
            var actorRoot = new GameObject(NodeLabel.Format("CFX actor anchor")); actorRoot.transform.SetParent(world.transform, false);
            var actor = actorRoot.AddComponent(actorType);
            var sources = new[] { Source(Parent), Source(Male), Source(Female) };
            var sourceNames = new[] { Parent, Male, Female };
            var values = new List<object>();
            for (int index = 0; index < sources.Length; index++)
            {
                var s = sources[index]; var asset = Activator.CreateInstance(assetType);
                void Set(string key, object value) => assetType.GetField(key).SetValue(asset, value);
                var json = new TextAsset(s.Json); var atlas = new TextAsset(s.Atlas); owned.Add(json); owned.Add(atlas);
                Set("source", "effect/" + sourceNames[index] + ".scsp"); Set("document", json); Set("atlas", atlas);
                Set("scale", s.Scale); Set("premultipliedAlpha", s.PremultipliedAlpha);
                Set("pageNames", s.Textures.Keys.ToArray()); Set("pages", s.Textures.Values.ToArray()); values.Add(asset);
            }
            var cfxAsset = Activator.CreateInstance(assetType); var cfx = new TextAsset(Slice().ToString()); owned.Add(cfx);
            assetType.GetField("source").SetValue(cfxAsset, Cfx); assetType.GetField("document").SetValue(cfxAsset, cfx); values.Add(cfxAsset);
            var array = Array.CreateInstance(assetType, values.Count); for (int i = 0; i < values.Count; i++) array.SetValue(values[i], i);
            using var playback = (IDisposable)Activator.CreateInstance(runtime, world.transform, Array.Empty<TextAsset>(), array, camera, null, null);
            runtime.GetField("caster", Private).SetValue(playback, actor);
            runtime.GetMethod("Cfx", Private).Invoke(playback, new object[] {
                Cfx, actor, Array.CreateInstance(actorType, 0), null, 1f, Vector2.zero, false,
                Vector2.zero, null, false, false, false, null, "fixture"
            });
            var referenceRoot = new GameObject(NodeLabel.Format("Independent parent sampler")); owned.Add(referenceRoot);
            using var reference = new SkeletonPlayerFactory().Create(sources[0], referenceRoot.transform);
            run(runtime, playback, sources[0], sources[1], sources[2], reference);
        }
        sealed class Recorder : ISkeletonPlayerFactory
        {
            readonly ISkeletonPlayerFactory actual;
            public readonly Dictionary<SkeletonPlayerSource, List<ISkeletonPlayer>> Created = new Dictionary<SkeletonPlayerSource, List<ISkeletonPlayer>>();
            public Recorder(ISkeletonPlayerFactory actual) { this.actual = actual; }
            public ISkeletonPlayer Create(SkeletonPlayerSource source, Transform parent)
            {
                var result = actual.Create(source, parent);
                if (!Created.TryGetValue(source, out var values)) Created.Add(source, values = new List<ISkeletonPlayer>());
                values.Add(result); return result;
            }
        }
        sealed class NoAssets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object => Task.FromException<T>(new InvalidOperationException("Only exact injected original sources are used."));
        }
        sealed class SilentAudio : ICharacterAudioService
        {
            public bool IsAvailable => false; public string Diagnostic => "CFX-only fixture";
            public ICharacterAudioPlayback PlayEvent(string path) => throw new NotSupportedException();
            public ICharacterAudioPlayback PlayVoice(string key) => throw new NotSupportedException();
        }
    }
}
