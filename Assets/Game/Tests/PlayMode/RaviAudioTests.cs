#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Bootstrap;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class RaviAudioTests
    {
        [Test]
        public void IndependentPreviewSeedsAreNonZeroAndDoNotConsumeUnityRandom()
        {
            var before = UnityEngine.Random.state;
            var create = typeof(BattleSkillPreviewSession).GetMethod("CreateAudioSeed", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(create, Is.Not.Null);
            var seeds = new uint[32];
            System.Threading.Tasks.Parallel.For(0, seeds.Length, index => seeds[index] = (uint)create.Invoke(null, null));
            Assert.That(seeds, Has.All.Not.Zero);
            Assert.That(UnityEngine.Random.state, Is.EqualTo(before));
        }

        [UnityTest]
        public IEnumerator PreviewSeedSelectsCompleteTakesWithoutChangingDefaultBattleSelection()
        {
            var definition = AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(
                "Assets/Game/Modules/Summon/Res/Presentation/RaviSkillLoop/RaviSkillPreview.asset");
            var voiceType = typeof(BattleSkillPreviewSession).Assembly.GetType("AstralOath.Client.BattleScene.BattleVoice", true);
            foreach (uint seed in new uint[] { 0, 0, 1, 5 })
            {
                var arguments = new object[] { definition.AudioCatalog, definition.AudioBanks, null,
                    new[] { definition.HeroId }, false, true };
                var constructor = voiceType.GetConstructors().Single();
                if (constructor.GetParameters().Length == 7) arguments = arguments.Concat(new object[] { seed }).ToArray();
                using var voice = (IDisposable)constructor.Invoke(arguments);
                var service = (FmodCharacterAudioService)voiceType.GetField("service", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(voice);
                Assert.That(service, Is.Not.Null);
                var core = (FMOD.System)typeof(FmodCharacterAudioService).GetField("core", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(service);
                Assert.That(core.setOutput(FMOD.OUTPUTTYPE.NOSOUND), Is.EqualTo(FMOD.RESULT.OK));
                voiceType.GetMethod("Play").Invoke(voice, new object[] { definition.GraphId });
                voiceType.GetMethod("SetPaused").Invoke(voice, new object[] { true });
                voiceType.GetMethod("SetPaused").Invoke(voice, new object[] { false });
                double deadline = Time.realtimeSinceStartupAsDouble + 10;
                while (service.DiagnosticSoundKeys.Count() < 2 && Time.realtimeSinceStartupAsDouble < deadline)
                { service.Tick(); yield return null; }
                var expected = seed == 1 ? new[] { "voc_c1019_sk3_2_1", "voc_c1019_sk3_2_2" } :
                    new[] { "voc_c1019_sk3_1_1", "voc_c1019_sk3_1_2" };
                Assert.That(service.DiagnosticSoundKeys.OrderBy(key => key), Is.EqualTo(expected), "Original source take for seed " + seed);
                Assert.That((int)voiceType.GetProperty("StartedVoiceCount").GetValue(voice), Is.EqualTo(1), "Pause/resume must not select again.");
            }
        }

        [UnityTest]
        public IEnumerator SummonPreviewStartsOriginalSfxAndJapaneseVoiceAndReleasesTheOwner() => CheckPreview(false);

        [UnityTest]
        public IEnumerator StagedPreviewWaitsForOriginalSfxAndJapaneseVoiceAndReleasesTheOwner() => CheckPreview(true);

        private static IEnumerator CheckPreview(bool staged)
        {
            var definition = AssetDatabase.LoadAssetAtPath<BattleSkillPreviewDefinition>(
                "Assets/Game/Modules/Summon/Res/Presentation/RaviSkillLoop/RaviSkillPreview.asset");
            Assert.That(definition.AudioCatalog, Is.Not.Null);
            Assert.That(definition.AudioCatalog.text, Does.Contain("event:/voc/skill/c_ravi_skill_03"));
            Assert.That(definition.AudioBanks.Length, Is.LessThan(10), "One banner must not load all heroes' Japanese banks.");
            var output = new GameObject("RaviAudioSurface", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            output.rectTransform.sizeDelta = new Vector2(640, 360);
            BattleSkillPreviewSession session = null;
            FmodCharacterAudioService service = null;
            using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try
            {
                if (staged)
                {
                    var audio = definition.PrepareAudioAsync(new[] { definition.HeroId }, lifetime.Token);
                    session = definition.BeginBanner(output, false, audio, lifetime.Token);
                    while (!session.PrepareNextFrame())
                    {
                        lifetime.Token.ThrowIfCancellationRequested();
                        yield return null;
                    }
                    using var transferred = audio.GetAwaiter().GetResult();
                }
                else session = definition.Create(output, captureAudioDiagnostics: true);
                var voice = typeof(BattleSkillPreviewSession).GetField("voice", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(session);
                Assert.That(voice, Is.Not.Null);
                var voiceType = voice.GetType();
                Assert.That((bool)voiceType.GetProperty("IsAvailable").GetValue(voice), Is.True);
                service = (FmodCharacterAudioService)voiceType.GetField("service", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(voice);
                if (staged)
                {
                    Assert.That((int)voiceType.GetProperty("StartedVoiceCount").GetValue(voice), Is.Zero);
                    Assert.That((int)voiceType.GetProperty("StartedEffectCount").GetValue(voice), Is.Zero);
                    service.CapturePerformanceDiagnostics = true;
                    session.Step(.02f);
                }
                Assert.That((int)voiceType.GetProperty("StartedEffectCount").GetValue(voice), Is.EqualTo(1));
                Assert.That((int)voiceType.GetProperty("StartedVoiceCount").GetValue(voice), Is.EqualTo(1));
                var core = (FMOD.System)typeof(FmodCharacterAudioService).GetField("core", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(service);
                var settings = new FMOD.ADVANCEDSETTINGS();
                Assert.That(core.getAdvancedSettings(ref settings), Is.EqualTo(FMOD.RESULT.OK));
                Assert.That(settings.randomSeed, Is.Not.Zero, "Independent preview owners must opt into randomized native selection.");
                double deadline = Time.realtimeSinceStartupAsDouble + 8;
                while (service.ProgrammerCreateSoundCount == 0 && Time.realtimeSinceStartupAsDouble < deadline)
                { session.Step(.02f); yield return null; }
                Assert.That(service.ProgrammerCreateSoundCount, Is.GreaterThan(0), "The real Japanese programmer sound must resolve.");
                Assert.That(string.Join(",", service.DiagnosticSoundKeys), Does.Contain("voc_c1019_sk3_"));
                TestContext.WriteLine("Resolved original Japanese audio table keys: " + string.Join(",", service.DiagnosticSoundKeys));
                session.SetPaused(true);
                session.SetPaused(false);
                Assert.That((int)voiceType.GetProperty("StartedVoiceCount").GetValue(voice), Is.EqualTo(1), "Resume must not start a second voice.");
                session.Dispose(); session = null;
                Assert.That(service.DiagnosticActivePlaybackCount, Is.Zero);
                Assert.That(service.IsAvailable, Is.False);
                TestContext.WriteLine("Original c_ravi_skill_03 SFX + Japanese FMOD voice resolved; paused/resumed once; all owned playback released. Not a human listening test.");
            }
            finally { lifetime.Cancel(); session?.Dispose(); UnityEngine.Object.Destroy(output.gameObject); }
        }
    }
}
#endif
