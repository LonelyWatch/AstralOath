#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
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
        [UnityTest]
        public IEnumerator SummonPreviewStartsOriginalSfxAndJapaneseVoiceAndReleasesTheOwner()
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
            try
            {
                session = definition.Create(output, captureAudioDiagnostics: true);
                var voice = typeof(BattleSkillPreviewSession).GetField("voice", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(session);
                Assert.That(voice, Is.Not.Null);
                var voiceType = voice.GetType();
                Assert.That((bool)voiceType.GetProperty("IsAvailable").GetValue(voice), Is.True);
                Assert.That((int)voiceType.GetProperty("StartedEffectCount").GetValue(voice), Is.EqualTo(1));
                Assert.That((int)voiceType.GetProperty("StartedVoiceCount").GetValue(voice), Is.EqualTo(1));
                service = (FmodCharacterAudioService)voiceType.GetField("service", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(voice);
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
            finally { session?.Dispose(); UnityEngine.Object.Destroy(output.gameObject); }
        }
    }
}
#endif
