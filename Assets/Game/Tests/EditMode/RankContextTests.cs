using System;
using System.IO;
using System.Reflection;
using AstralOath.Client.FoundationDemo;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    [Explicit("Requires the actual read-only demo01 Rank1To2 database export, not a generated or authenticated Native fixture.")]
    public sealed class RankContextTests
    {
        static string Source=>Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/RankFix/LiveContext"));
        static MethodInfo Reader()
        {
            var type=typeof(FoundationEntry).Assembly.GetType("AstralOath.Client.FoundationDemo.RankContextProbe");
            Assert.That(type,Is.Not.Null,"The original Rank2 battle must be validated separately from cloud record44.");
            var method=type.GetMethod("Read43",BindingFlags.NonPublic|BindingFlags.Static);
            Assert.That(method,Is.Not.Null);return method;
        }

        [Test]
        public void ActualRankTwoReceiptAndOriginalSkillTapeParseTogether()
        {
            var input=(JObject)Reader().Invoke(null,new object[]{Source});
            Assert.That((string)input["source"],Is.EqualTo("ActualReadOnlyDatabaseProjection"));
            Assert.That((int)input["provenance"]["recordId"],Is.EqualTo(43));
            Assert.That((int)input["provenance"]["rankReceipt"]["previousRank"],Is.EqualTo(1));
            Assert.That((int)input["provenance"]["rankReceipt"]["currentRank"],Is.EqualTo(2));
            Assert.That((int)input["provenance"]["rankReceipt"]["energyCredit"],Is.EqualTo(75));
            var detail=(JObject)input["detail"];var steps=(JArray)input["steps"];
            var replayType=Assembly.Load("AstralOath.Client.BattleScene").GetType("AstralOath.Client.BattleScene.BattleReplayData",true);
            var replay=replayType.GetMethod("Parse",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)
                .Invoke(null,new object[]{detail.ToString(),steps.ToString(),(string)detail["presentation"]["archiveId"]});
            Assert.That((int)replayType.GetProperty("Count").GetValue(replay),Is.EqualTo(2));
            Assert.That((string)steps[1]["update"]["events"][0]["presentationId"],Is.EqualTo("c_wilderd_m_skill_02"));
            Assert.That(JToken.DeepEquals(steps[0]["update"]["snapshot"],detail["initial"]),Is.True);
            Assert.That(JToken.DeepEquals(steps[1]["update"]["snapshot"],detail["result"]),Is.True);
        }

        [Test]
        public void EditedDetailCannotChangeTheFrozenOriginalBattle()=>Edited("Detail43.json",file=>File.AppendAllText(file," "));

        [Test]
        public void EditedTapeCannotReplaceTheOriginalWilderdGraph()=>Edited("Tape43.json",file=>
        {
            var tape=JObject.Parse(File.ReadAllText(file));
            tape["steps"][1]["update"]["events"][0]["presentationId"]="c_wilderd_m_skill_03";
            File.WriteAllText(file,tape.ToString());
        });

        [Test]
        public void EditedProvenanceCannotClaimRecordFortyFourWasRankTwo()=>Edited("Provenance43.json",file=>
        {
            var row=JObject.Parse(File.ReadAllText(file));row["recordId"]=44;
            File.WriteAllText(file,row.ToString());
        });

        static void Edited(string name,Action<string> edit)
        {
            var reader=Reader();
            string folder=Path.GetFullPath(Path.Combine(Source,"../Read43Guards",Guid.NewGuid().ToString("N")));
            try
            {
                Directory.CreateDirectory(folder);
                foreach(string file in new[]{"Detail43.json","Tape43.json","Provenance43.json"})File.Copy(Path.Combine(Source,file),Path.Combine(folder,file));
                edit(Path.Combine(folder,name));
                var error=Assert.Throws<TargetInvocationException>(()=>reader.Invoke(null,new object[]{folder}));
                Assert.That(error.InnerException,Is.TypeOf<InvalidDataException>());
            }
            finally{if(Directory.Exists(folder))Directory.Delete(folder,true);}
        }
    }
}
