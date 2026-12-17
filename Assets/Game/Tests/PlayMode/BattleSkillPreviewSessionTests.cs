#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class BattleSkillPreviewSessionTests
    {
        private const string AssetPath = "Assets/Game/Modules/Summon/Res/Presentation/IseriaSkillLoop/BattleSkillPreviewDefinition.asset";

        private sealed class Packs : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                var id = address.Substring("battle/roster/".Length);
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(
                    "Assets/Game/Modules/BattleScene/Res/Roster/" + char.ToUpperInvariant(id[0]) + id.Substring(1) + ".asset"));
            }
        }

        private static BattleRosterAssets Roster(BindingScope scope, string hero)
        {
            var roster = new BattleRosterAssets(new Packs(), AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/BattleScene/Configs/BattleRoster.json"), scope);
            roster.SelectAsync(new[] { hero }, scope.Token).GetAwaiter().GetResult();
            return roster;
        }

        [TestCase("c1043", "s1")]
        [TestCase("c1089", "s4")]
        public void LastPreviewStepReleasesTheChoreography(string hero, string slot)
        {
            using var scope = new BindingScope(CancellationToken.None);
            var stage = AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(BattleSkillPreviewDefinition.StagePath);
            var cast = stage.ForSkill(Roster(scope, hero), hero, hero + "." + slot, "arena");
            cast.AudioCatalog = null;
            var output = new GameObject(NodeLabel.Format("Skill end"), typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            output.rectTransform.sizeDelta = new Vector2(640, 360);
            try
            {
                using var session = cast.Create(output);
                session.Step(session.Duration);
                Assert.That(session.IsComplete, Is.True);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var playback = session.GetType().GetField("playback", flags).GetValue(session);
                Assert.That(playback.GetType().GetField("choreographyEnd", flags).GetValue(playback), Is.Null);
            }
            finally { Object.DestroyImmediate(output.gameObject); Object.DestroyImmediate(cast); }
        }

        [TestCase("c1024", "s2", "one_other_ally")]
        [TestCase("c1079", "s2", "self")]
        [TestCase("c1005", "s1", "two_enemies")]
        public void PreviewUsesTheCatalogRecipientAndOnlyEnemiesReact(string hero, string slot, string kind)
        {
            using var scope = new BindingScope(CancellationToken.None);
            var stage = AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(BattleSkillPreviewDefinition.StagePath);
            var cast = stage.ForSkill(Roster(scope, hero), hero, hero + "." + slot, "arena");
            cast.AudioCatalog = null;
            var output = new GameObject(NodeLabel.Format("Summon skill surface"), typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            output.rectTransform.sizeDelta = new Vector2(640, 360);
            try
            {
                using var session = cast.Create(output);
                object Field(object owner, string name) => owner.GetType().GetField(name,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(owner);
                var playback = Field(session, "playback");
                var targets = (Transform[])Field(Field(playback, "cinematic"), "targets");
                var caster = (BattlePreviewActor)Field(session, "caster");
                var actors = caster.transform.root.GetComponentsInChildren<BattlePreviewActor>(true);
                var enemy = actors.Where(a => a.transform.parent.parent.name == NodeLabel.Format("Enemies")).ToArray();
                Assert.That(enemy.Length, Is.EqualTo(kind == "two_enemies" ? 2 : 1));
                Assert.That(enemy[0].transform.parent.localPosition.x, Is.EqualTo(2.805f).Within(.001f));
                if (kind == "two_enemies") Assert.That(targets.Select(a => a.GetInstanceID()),
                    Is.EqualTo(enemy.Select(a => a.transform.GetInstanceID())));
                else if (kind == "self") Assert.That(targets.Single(), Is.SameAs(caster.transform));
                else
                {
                    var ally = targets.Single();
                    Assert.That(ally.parent.parent, Is.SameAs(caster.transform.parent.parent));
                    Assert.That(ally.parent, Is.Not.SameAs(caster.transform.parent));
                    Assert.That(ally.name, Is.EqualTo(NodeLabel.Format("Slime")));
                }
                var camera = (Camera)Field(session, "camera");
                foreach (var actor in actors)
                {
                    var point = camera.WorldToViewportPoint(actor.transform.position);
                    Assert.That(point.x, Is.InRange(.05f, .95f));
                    Assert.That(point.y, Is.InRange(.05f, .95f));
                }
                while ((int)Field(session, "nextHit") == 0 && !session.IsComplete) session.Step(.05f);
                Assert.That((int)Field(session, "nextHit"), Is.Positive);
                foreach (var actor in actors.Where(a => a != caster))
                    Assert.That((bool)Field(actor, "playingBattleAnimation"), Is.EqualTo(kind == "two_enemies"),
                        "Only recipients of an attack should flinch at the impact cue.");
            }
            finally { Object.DestroyImmediate(output.gameObject); Object.DestroyImmediate(cast); }
        }

        [TestCase("arena")]
        [TestCase("garden")]
        [TestCase("forest")]
        public void MissingConfiguredBackdropIsRejectedBeforePlayback(string scene)
        {
            using var scope = new BindingScope(CancellationToken.None);
            var stage = Object.Instantiate(AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(BattleSkillPreviewDefinition.StagePath));
            var roster = Roster(scope, "c1024");
            BattleSkillPreviewDefinition cast = null;
            try
            {
                if (scene == "arena") stage.Arena = null;
                if (scene == "garden") stage.Garden = null;
                if (scene == "forest") stage.Background = null;
                var error = Assert.Throws<System.IO.InvalidDataException>(() =>
                    cast = stage.ForSkill(roster, "c1024", "c1024.s2", scene));
                StringAssert.Contains(scene, error.Message);
            }
            finally { if (cast) Object.DestroyImmediate(cast); Object.DestroyImmediate(stage); }
        }

        [Test]
        public void IseriaSwordFlashesAcrossScreenAndHitsTheVisibleTarget()
        {
            var definition = AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(AssetPath);
            var output = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Iseria impact"), typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            output.rectTransform.sizeDelta = new Vector2(640, 360);
            var copy = new Texture2D(640, 360, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                using var preview = definition.Create(output);
                Color32[] At(float seconds)
                {
                    preview.Step(seconds - preview.Elapsed);
                    RenderTexture.active = (RenderTexture)output.texture;
                    copy.ReadPixels(new Rect(0, 0, 640, 360), 0, 0);
                    return copy.GetPixels32();
                }
                var gate = At(69f / 24f / 1.2f);
                foreach (int y in new[] { 60, 300 })
                {
                    var row = gate.Skip(y * 640 + 160).Take(320);
                    Assert.That(row.Average(pixel => (pixel.r + pixel.g + pixel.b) / 3f),
                        Is.GreaterThan(180f), "The sword gate must illuminate both halves of the viewport.");
                }

                // The R24 comparison measured the slime's pink cheek in this region
                // immediately before impact. The framebuffer has its origin at lower left.
                // The R24 source samples include one 1.67 s portrait at its own rate.
                const float cut = 1.67f;
                var waiting = At((5.625f - cut) / 1.2f + cut);
                var cheek = (from y in Enumerable.Range(360 - 322, 43)
                             from x in Enumerable.Range(300, 40)
                             let pixel = waiting[y * 640 + x]
                             where pixel.b > 100 && pixel.r > Mathf.Max(124f, pixel.b * .78f) && pixel.g < pixel.r * .76f
                             select new Vector2Int(x, y)).ToArray();
                Assert.That(cheek.Length, Is.GreaterThan(12), "The target should be visible below the blade.");
                var hit = At((6.4366f - cut) / 1.2f + cut);
                Assert.That(cheek.Count(point =>
                {
                    var pixel = hit[point.y * 640 + point.x];
                    return pixel.r > 210 && pixel.g > 210 && pixel.b > 210;
                }), Is.GreaterThan(cheek.Length / 2), "The impact should cover the target.");
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(copy);
                Object.DestroyImmediate(output.gameObject);
            }
        }

        [Test]
        public void FeaturedIseriaRendersOneSlimeCutinAndRestoresOutputAcrossInterruptedSessions()
        {
            var definition = AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(AssetPath);
            Assert.That(definition, Is.Not.Null, AssetPath);
            var output = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Summon skill surface"), typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            output.rectTransform.sizeDelta = new Vector2(960, 540);
            var original = Texture2D.grayTexture;
            output.texture = original;
            BattleSkillPreviewSession session = null;
            try
            {
                for (int run = 0; run < 2; ++run)
                {
                    session = definition.Create(output);
                    var target = output.texture as RenderTexture;
                    Assert.That(target && target.IsCreated(), Is.True);
                    var camera = Resources.FindObjectsOfTypeAll<Camera>().Single(c => c.targetTexture == target);
                    var actors = camera.transform.root.GetComponentsInChildren<BattlePreviewActor>();
                    Assert.That(actors.Length, Is.EqualTo(2));
                    Assert.That(actors.Any(actor => actor.name.Contains("Slime")), Is.True);
                    Assert.That(camera.transform.root.GetComponentsInChildren<AudioSource>(), Is.Empty);
                    Assert.That(camera.transform.root.GetComponentsInChildren<AudioListener>(), Is.Empty);
                    Assert.That(session.Duration, Is.InRange(8f, 15f));
                    TestContext.WriteLine($"Source {definition.GraphId}, duration with cut-in {session.Duration:F3}s.");
                    var initial = Sample(target);
                    Assert.That(initial.Distinct().Count(), Is.GreaterThan(12), "Forest and characters must already be rendered.");
                    if (run == 1)
                    {
                        output.rectTransform.sizeDelta = new Vector2(1920, 1080);
                        session.Step(.03f);
                        var resized = (RenderTexture)output.texture;
                        Assert.That(resized.width, Is.EqualTo(1920));
                        Assert.That(resized.height, Is.EqualTo(1080));
                        Assert.That(target.IsCreated(), Is.False);
                        target = resized;
                        session.Step(2.35f);
                        Assert.That(Sample(target), Is.Not.EqualTo(initial), "The cinematic must replace the initial battlefield.");
                        session.Step(session.Duration - session.Elapsed);
                        Assert.That(session.IsComplete, Is.True);
                        Assert.That(session.Elapsed, Is.EqualTo(session.Duration).Within(.001f));
                        var slime = actors.Single(actor => actor.name.Contains("Slime")).GetComponentInChildren<MeshFilter>().sharedMesh;
                        var settled = slime.vertices;
                        session.Step(.35f);
                        Assert.That(slime.vertices, Is.Not.EqualTo(settled), "The slime must keep idling under the returning poster.");
                        Assert.That(session.Elapsed, Is.EqualTo(session.Duration).Within(.001f));
                    }
                    else session.Step(.15f);
                    session.Dispose();
                    session = null;
                    Assert.That(output.texture, Is.SameAs(original));
                    Assert.That(target.IsCreated(), Is.False);
                    Assert.That(camera && camera.enabled, Is.False);
                }
            }
            finally { session?.Dispose(); Object.DestroyImmediate(output.gameObject); }
        }

        [Test]
        public void SimultaneousPreviewClocksAndSurfacesStayIndependent()
        {
            var definition = AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(AssetPath);
            RawImage Surface()
            {
                var image = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Independent summon"), typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                image.rectTransform.sizeDelta = new Vector2(640, 360);
                return image;
            }
            var first = Surface();
            var second = Surface();
            try
            {
                using var a = definition.Create(first);
                using var b = definition.Create(second);
                var initial = Sample((RenderTexture)second.texture);
                a.Step(2.4f);
                Assert.That(b.Elapsed, Is.Zero);
                Assert.That(second.texture, Is.Not.SameAs(first.texture));
                Assert.That(Sample((RenderTexture)second.texture), Is.EqualTo(initial));
                a.Dispose();
                b.Step(2.4f);
                Assert.That(Sample((RenderTexture)second.texture), Is.Not.EqualTo(initial));
            }
            finally
            {
                Object.DestroyImmediate(first.gameObject);
                Object.DestroyImmediate(second.gameObject);
            }
        }

        private static Color32[] Sample(RenderTexture input)
        {
            var small = RenderTexture.GetTemporary(32, 18, 0);
            var previous = RenderTexture.active;
            var sample = new Texture2D(32, 18, TextureFormat.RGB24, false);
            try
            {
                Graphics.Blit(input, small);
                RenderTexture.active = small;
                sample.ReadPixels(new Rect(0, 0, 32, 18), 0, 0);
                return sample.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(small);
                Object.DestroyImmediate(sample);
            }
        }
    }
}
#endif
