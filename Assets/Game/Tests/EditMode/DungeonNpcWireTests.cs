#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonNpcWireTests
    {
        const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        [TestCase("Dark")][TestCase("Light")]
        public void RegisteredNpcUsesItsOwnDefinitionWithoutBeingInsertedInTheHeroTable(string element)
        { Check(element,null); }
        [TestCase("form")][TestCase("skill")]
        public void RegisteredNpcCannotReplaceItsAuthoredFormOrSkills(string change)
        { Check("Dark",change); }

        static void Check(string element,string change)
        {
            var fixtureType=typeof(DungeonOnlineTests).GetNestedType("Fixture",BindingFlags.NonPublic);
            using var fixture=(IDisposable)Activator.CreateInstance(fixtureType,true);
            using var session=(IDisposable)fixtureType.GetMethod("Session",Flags).Invoke(fixture,null);
            var payload=(JObject)fixtureType.GetMethod("Payload",Flags).Invoke(fixture,null);
            var bind=session.GetType().GetMethod("BindMonsters",Flags);
            Assert.That(bind,Is.Not.Null,"Monster data must be selected before decoding its snapshots.");
            var source=new TextAsset(JsonConvert.SerializeObject(new BattleMonsterCatalog.Data
            {
                schemaVersion=1,
                definitions=new[]{new BattleMonsterCatalog.DefinitionRow{id="fixture.npc",nameKey="monster.fixture.name",formId="source-body",presentationId="source-npc",element=element,skillIds=new[]{"fixture.npc.s1"}}},
                skills=new[]{new BattleCatalogData.SkillRow{id="fixture.npc.s1",heroId="fixture.npc",slot=1,target="one_enemy",attackRateBp=10000,powerBp=10000}},
                effects=new[]{new BattleCatalogData.EffectRow{skillId="fixture.npc.s1",order=1,phase="impact",operation="damage",recipient="targets",status="none",chanceBp=10000}},
                summons=Array.Empty<BattleMonsterCatalog.SummonRow>()
            }));
            try
            {
                bind.Invoke(session,new object[]{source});
                var unit=((JArray)payload["snapshot"]["units"]).OfType<JObject>().First(u=>(int)u["slot"]["side"]==1);
                unit["definitionId"]="fixture.npc";unit["nameKey"]="monster.fixture.name";unit["element"]=element;
                unit["form"]=new JObject{["id"]="source-body",["presentationId"]="source-npc",["skillIds"]=new JArray("fixture.npc.s1")};
                unit["cooldowns"]=new JObject();
                if(change=="form")unit["form"]["id"]="forged";
                if(change=="skill")unit["form"]["skillIds"]=new JArray("c1001.s1");
                if(change!=null)
                {
                    var error=Assert.Throws<TargetInvocationException>(()=>fixtureType.GetMethod("Open",Flags).Invoke(fixture,new object[]{session,payload}));
                    Assert.That(error.GetBaseException(),Is.TypeOf<System.IO.InvalidDataException>());return;
                }
                fixtureType.GetMethod("Open",Flags).Invoke(fixture,new object[]{session,payload});
                var snapshot=(BattleSnapshot)session.GetType().GetProperty("Snapshot",Flags).GetValue(session);
                var actual=snapshot.Units.Single(u=>u.InstanceId==(string)unit["instanceId"]);
                Assert.That(actual.Resource,Is.Null);Assert.That(actual.DefinitionId,Is.EqualTo("fixture.npc"));
                Assert.That(actual.Element.ToString(),Is.EqualTo(element));Assert.That(actual.Form.SkillIds,Is.EqualTo(new[]{"fixture.npc.s1"}));
            }
            finally{UnityEngine.Object.DestroyImmediate(source);}
        }
    }
}
#endif
