#if UNITY_EDITOR
using System.Linq;
using AstralOath.Client.CharacterPresentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class MonsterUiTests
    {
        const string Root="Assets/Game/Modules/CharacterPresentation/Res/Monsters/";
        const string Ui=Root+"Prepared/Ui/MonsterUiIndex.asset";

        [Test]
        public void EnemyPreviewHasNoSkeletonGraphOrAudioDependencies()
        {
            var index=AssetDatabase.LoadAssetAtPath<MonsterArtIndex>(Ui);
            Assert.That(index,Is.Not.Null,"Preparation needs a lightweight UI index, not the complete battle presentation graph.");
            Assert.That(index.banks,Is.Empty);Assert.That(index.graphs,Is.Empty);Assert.That(index.assets,Is.Empty);
            foreach(string path in AssetDatabase.GetDependencies(Ui,true))
            {
                Assert.That(AssetDatabase.LoadMainAssetAtPath(path),Is.Not.InstanceOf<CharacterSkeletonArt>(),path);
                Assert.That(path.EndsWith(".bytes")||path.EndsWith(".bank"),Is.False,path);
            }
        }

        [Test]
        public void UiMetadataMatchesTheOriginalAndKeepsBattleSourcesSeparate()
        {
            var source=AssetDatabase.LoadAssetAtPath<MonsterArtIndex>(Root+"Prepared/MonsterArtIndex.asset");
            var index=AssetDatabase.LoadAssetAtPath<MonsterArtIndex>(Ui);
            Assert.That(index,Is.Not.Null);
            Assert.That(index.texts,Is.SameAs(source.texts));
            Assert.That(index.entries.Select(e=>e.id),Is.EquivalentTo(source.entries.Select(e=>e.id)));
            foreach(var original in source.entries)
            {
                var entry=index.Find(original.id);
                Assert.That(entry,Is.Not.SameAs(original));Assert.That(entry.model,Is.Null);Assert.That(entry.portrait,Is.Null);
                Assert.That(original.model,Is.Not.Null,"The heavy battle resource must not be stripped to speed up a UI page.");
                Assert.That(entry.face,Is.SameAs(original.face));Assert.That(entry.nameKey,Is.EqualTo(original.nameKey));
                Assert.That(entry.role,Is.EqualTo(original.role));Assert.That(entry.zodiac,Is.EqualTo(original.zodiac));
                Assert.That(entry.skills.Select(s=>s.id),Is.EqualTo(original.skills.Select(s=>s.id)));
                Assert.That(entry.skills.Select(s=>s.descriptionKey),Is.EqualTo(original.skills.Select(s=>s.descriptionKey)));
                Assert.That(entry.skills.All(s=>!s.graph),Is.True);
            }
        }
    }
}
#endif
