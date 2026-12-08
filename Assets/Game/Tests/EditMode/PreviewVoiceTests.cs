using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor.Tests
{
    public sealed class PreviewVoiceTests
    {
        [Test]
        public void RaviPreviewOwnsItsOriginalJapaneseAudioDependencies()
        {
            var definition = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/Game/Modules/Summon/Res/Presentation/RaviSkillLoop/RaviSkillPreview.asset");
            Assert.That(definition, Is.Not.Null);
            using var serialized = new SerializedObject(definition);
            var catalog = serialized.FindProperty("AudioCatalog");
            Assert.That(catalog, Is.Not.Null, "Ravi's preview currently has no original voice or SFX owner.");
            Assert.That(catalog.objectReferenceValue, Is.Not.Null);
            var banks = serialized.FindProperty("AudioBanks");
            Assert.That(banks, Is.Not.Null);
            Assert.That(banks.arraySize, Is.GreaterThan(0));
            for (int i = 0; i < banks.arraySize; i++)
                Assert.That(banks.GetArrayElementAtIndex(i).objectReferenceValue, Is.Not.Null);
        }
    }
}
