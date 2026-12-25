using System.Linq;
using AstralOath.Client.CharacterPresentation;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class MonsterAssetTests
    {
        // 无参数，返回 void。检查可战斗怪物与独立规则表逐项匹配，候选素材不得混进运行索引。
        [Test]
        public void OriginalMonsterIndexMatchesPlayableDefinitionsAndCompleteSourcePlaybackAssets()
        {
            var index=AssetDatabase.LoadAssetAtPath<MonsterArtIndex>("Assets/Game/Modules/CharacterPresentation/Res/Monsters/Prepared/MonsterArtIndex.asset");
            Assert.That(index,Is.Not.Null,"Imported raw JSON must be bound to the real monster presentation pipeline.");
            Assert.That(index.catalog,Is.Not.Null);
            var ids=JObject.Parse(System.IO.File.ReadAllText("Config/Monsters/Catalog.json"))["definitions"].Select(row=>(string)row["id"]).ToArray();
            Assert.That(ids,Is.Not.Empty);
            Assert.That(ids.Distinct().Count(),Is.EqualTo(ids.Length));
            Assert.That(index.entries.Select(a=>a.id),Is.EquivalentTo(ids));
            Assert.That(JObject.Parse(index.catalog.text)["definitions"].Select(row=>(string)row["id"]),Is.EquivalentTo(ids));
            foreach(var entry in index.entries)
            {
                Assert.That(entry.model,Is.Not.Null,entry.id);
                Assert.That(entry.model.CreateSource(),Is.Not.Null,entry.id);
                Assert.That(entry.face,Is.Not.Null,entry.id);
                Assert.That(entry.skills.Length,Is.GreaterThanOrEqualTo(2),entry.id);
                foreach(var skill in entry.skills)
                {
                    Assert.That(skill.icon,Is.Not.Null,skill.id);
                    if(!skill.passive)Assert.That(skill.graph,Is.Not.Null,skill.id);
                }
            }
            Assert.That(index.graphs.Length,Is.GreaterThanOrEqualTo(10));
            Assert.That(index.assets.Any(a=>a.source=="model/skeleton_ice.scsp"&&a.pages.Length==1),Is.True);
            Assert.That(index.Find("spirit_d_b_mon1").skills.Length,Is.EqualTo(3));
        }
    }
}
