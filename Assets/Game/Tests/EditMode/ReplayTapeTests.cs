using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class ReplayTapeTests
    {
        private static readonly string Archive=new string('a',32),Hash=new string('b',64);
        private static Type Find(string name)=>AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("AstralOath.Client.BattleScene."+name)).FirstOrDefault(t=>t!=null)
            ??throw new InvalidOperationException("Missing replay runtime "+name);
        private static (JObject Detail,JArray Tape) Sample()
        {
            var state=new JObject{["battleId"]="test",["rulesVersion"]=23,["lastEventSequence"]=0,["turnNumber"]=1,["units"]=new JArray()};
            return(new JObject{["record"]=new JObject{["mode"]="tower",["number"]="00000001",["contentHash"]=Hash,["rulesVersion"]=23,["replayVersion"]=1,["replayAvailable"]=true},
                ["presentation"]=new JObject{["archiveId"]=Archive,["catalogHash"]=Hash},["initial"]=state.DeepClone(),["result"]=state.DeepClone()},
                new JArray(new JObject{["index"]=0,["decisionMilliseconds"]=0,["totalWaitMilliseconds"]=0,["update"]=new JObject{["contentHash"]=Hash,["snapshotReset"]=false,["snapshot"]=state,["events"]=new JArray()}}));
        }
        private static object Parse((JObject Detail,JArray Tape) data)=>Find("BattleReplayData").GetMethod("Parse").Invoke(null,new object[]{data.Detail.ToString(),data.Tape.ToString(),Archive});

        [Test]
        public void StoredRulesVersionIsAcceptedWithoutSimulatingCurrentRules()=>Assert.That(Parse(Sample()),Is.Not.Null);

        [TestCase("archive")][TestCase("hash")][TestCase("rules")][TestCase("initialRules")][TestCase("catalog")][TestCase("gap")][TestCase("final")]
        public void MissingOrMismatchedEvidenceFailsClosed(string kind)
        {
            var data=Sample();
            switch(kind)
            {
                case "archive":data.Detail["presentation"]["archiveId"]="";break;
                case "hash":data.Tape[0]["update"]["contentHash"]=new string('f',64);break;
                case "rules":data.Tape[0]["update"]["snapshot"]["rulesVersion"]=24;data.Detail["result"]["rulesVersion"]=24;break;
                case "initialRules":data.Detail["initial"]["rulesVersion"]=24;break;
                case "catalog":data.Detail["presentation"]["catalogHash"]="";break;
                case "gap":((JArray)data.Tape[0]["update"]["events"]).Add(new JObject{["sequence"]=2});break;
                case "final":data.Detail["result"]["turnNumber"]=9;break;
            }
            var error=Assert.Throws<TargetInvocationException>(()=>Parse(data));Assert.That(error.InnerException,Is.TypeOf<InvalidDataException>());
        }

        [Test]
        public void PausingAndUnfinishedPresentationPreserveDecisionDelay()
        {
            var type=Find("ReplayClock");using var clock=(IDisposable)Activator.CreateInstance(type);
            type.GetMethod("Start").Invoke(clock,new object[]{1500L});
            Assert.That(type.GetMethod("Tick").Invoke(clock,new object[]{10d,false}),Is.False);
            type.GetProperty("Paused").SetValue(clock,true);
            Assert.That(type.GetMethod("Tick").Invoke(clock,new object[]{10d,true}),Is.False);
            Assert.That(type.GetProperty("RemainingSeconds").GetValue(clock),Is.EqualTo(1.5d));
            type.GetProperty("Paused").SetValue(clock,false);
            Assert.That(type.GetMethod("Tick").Invoke(clock,new object[]{1d,true}),Is.False);
            Assert.That(type.GetMethod("Tick").Invoke(clock,new object[]{.5d,true}),Is.True);
        }

        [Test]
        public void FastWaitingIsExplicitAndDisposedClockCannotAdvance()
        {
            var type=Find("ReplayClock");var clock=(IDisposable)Activator.CreateInstance(type);
            type.GetMethod("Start").Invoke(clock,new object[]{4000L});type.GetProperty("Speed").SetValue(clock,4d);
            Assert.That(type.GetMethod("Tick").Invoke(clock,new object[]{1d,true}),Is.True);
            clock.Dispose();Assert.That(type.GetMethod("Tick").Invoke(clock,new object[]{99d,true}),Is.False);
        }
    }
}
