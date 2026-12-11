using System.Linq;
using AstralOath.Client.CharacterPresentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class MonsterAssetTests
    {
        [Test]
        public void OriginalMonsterIndexHasTwelveDistinctDefinitionsAndCompleteSourcePlaybackAssets()
        {
            var index=AssetDatabase.LoadAssetAtPath<MonsterArtIndex>("Assets/Game/Modules/CharacterPresentation/Res/Monsters/Prepared/MonsterArtIndex.asset");
            Assert.That(index,Is.Not.Null,"Imported raw JSON must be bound to the real monster presentation pipeline.");
            Assert.That(index.catalog,Is.Not.Null);
            Assert.That(index.entries.Length,Is.EqualTo(12));
            Assert.That(index.entries.Select(a=>a.id).Distinct().Count(),Is.EqualTo(12));
            foreach(var entry in index.entries)
            {
                Assert.That(entry.model,Is.Not.Null,entry.id);
                Assert.That(entry.model.CreateSource(),Is.Not.Null,entry.id);
                Assert.That(entry.face,Is.Not.Null,entry.id);
                Assert.That(entry.skills.Length,Is.GreaterThanOrEqualTo(2),entry.id);
                foreach(var skill in entry.skills)
                {
                    Assert.That(skill.icon,Is.Not.Null,skill.id);
                    if(skill.id!="sk_m9055_3")Assert.That(skill.graph,Is.Not.Null,skill.id);
                }
            }
            Assert.That(index.graphs.Length,Is.GreaterThanOrEqualTo(10));
            Assert.That(index.assets.Any(a=>a.source=="model/skeleton_ice.scsp"&&a.pages.Length==1),Is.True);
            Assert.That(index.Find("spirit_d_b_mon1").skills.Length,Is.EqualTo(3));
            Assert.That(index.entries.Any(a=>a.id=="spirit_l_b_fri1"),Is.False,"Unimplemented candidate kits must not become playable.");
        }
    }
}
