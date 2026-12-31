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

        // version（int）是录像规则号，compatible（bool）为是否应保留原帧可读性，返回 void。
        [TestCase(36, true)]
        [TestCase(37, true)]
        [TestCase(35, false)]
        [TestCase(38, true)]
        [TestCase(39, true)]
        [TestCase(40, true)]
        [TestCase(41, true)]
        [TestCase(42, true)]
        [TestCase(43, true)]
        [TestCase(44, true)]
        [TestCase(45, true)]
        [TestCase(46, true)]
        [TestCase(47, false)]
        public void WorkspaceSupportsOnlyTheKnownCompatibleAttackTapes(int version, bool compatible)
        {
            var data = Sample();
            data.Detail["configuration"] = new JObject { ["catalog"] = new JObject() };
            data.Detail["record"]["rulesVersion"] = version;
            data.Detail["initial"]["rulesVersion"] = version;
            data.Detail["result"]["rulesVersion"] = version;
            data.Tape[0]["update"]["snapshot"]["rulesVersion"] = version;
            object ParseWorkspace() => Find("BattleReplayData").GetMethod("ParseWorkspace").Invoke(null,
                new object[] { data.Detail.ToString(), data.Tape.ToString() });
            if (compatible)
                Assert.That(ParseWorkspace(), Is.Not.Null);
            else
            {
                var error = Assert.Throws<TargetInvocationException>(() => ParseWorkspace());
                Assert.That(error.InnerException, Is.TypeOf<InvalidDataException>());
            }
        }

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

        [Test]
        public void ControlsCountAutomaticTurnsOnlyAndRestartAfterInteraction()
        {
            var data=Sample();
            foreach(int turn in new[]{2,2,3,4,5,6,7,8})
            {
                var frame=(JObject)data.Tape[0].DeepClone();
                frame["index"]=data.Tape.Count;
                frame["update"]["snapshot"]["turnNumber"]=turn;
                data.Tape.Add(frame);
            }
            data.Detail["result"]=data.Tape.Last["update"]["snapshot"].DeepClone();
            const BindingFlags members=BindingFlags.Instance|BindingFlags.NonPublic;
            var type=Find("ReplayBattleSession");
            using var session=(IDisposable)Activator.CreateInstance(type,members,null,new[]{Parse(data)},null);
            var visible=type.GetProperty("ControlsVisible",members);
            Assert.That(visible,Is.Not.Null);
            void Check(bool expected)=>Assert.That(visible.GetValue(session),Is.EqualTo(expected));
            void Advance()=>type.GetMethod("Tick",members).Invoke(session,new object[]{1d,true,true});
            void Tap()=>type.GetMethod("ToggleControls",members).Invoke(session,null);
            void Interact()=>type.GetMethod("TouchControls",members).Invoke(session,null);
            var clock=type.GetField("Clock",members).GetValue(session);
            Check(true);
            Advance();Advance();Advance();Check(true); // opening and two frames in turn 2
            Advance();Check(false);
            Tap();Check(true);Tap();Check(false);Tap();Check(true);
            Advance();Check(true);
            Interact();Advance();Check(true);
            type.GetMethod("Step",members).Invoke(session,new object[]{1,false});
            Advance();Check(true); // paused on turn 6
            clock.GetType().GetProperty("Paused").SetValue(clock,false);
            Advance();Check(true);
            Advance();Check(false);
            type.GetMethod("Fail",members).Invoke(session,null);
            Check(true);
        }

        [Test]
        public void InFlightStepAdvancesExactlyOneRecordedOperationAndHoldsThatSnapshot()
        {
            var data=Sample();
            for(int i=1;i<=4;i++)
            {
                var frame=(JObject)data.Tape[0].DeepClone();frame["index"]=i;
                frame["decisionMilliseconds"]=1000;frame["totalWaitMilliseconds"]=1000*i;
                frame["update"]["snapshot"]["turnNumber"]=i+1;data.Tape.Add(frame);
            }
            data.Detail["result"]=data.Tape[4]["update"]["snapshot"].DeepClone();
            const BindingFlags members=BindingFlags.Instance|BindingFlags.NonPublic;
            var type=Find("ReplayBattleSession");
            using var session=(IDisposable)Activator.CreateInstance(type,members,null,new[]{Parse(data)},null);
            var tick=type.GetMethod("Tick",members);var step=type.GetMethod("Step",members);
            tick.Invoke(session,new object[]{0d,true,true});
            tick.Invoke(session,new object[]{1d,true,true}); // Operation 1 is now being presented.
            var snapshot=(JObject)step.Invoke(session,new object[]{1,true});
            Assert.That(JToken.DeepEquals(snapshot,data.Tape[2]["update"]["snapshot"]),Is.True,
                "Next means the following saved operation, not finishing the current operation.");
            var clock=type.GetField("Clock",members).GetValue(session);
            Assert.That(clock.GetType().GetProperty("Paused").GetValue(clock),Is.True,
                "A single-step must hold the selected saved snapshot until explicit resume.");
            Assert.That(tick.Invoke(session,new object[]{999d,true,true}),Is.Null);
            var previous=(JObject)step.Invoke(session,new object[]{-1,false});
            Assert.That(JToken.DeepEquals(previous,data.Tape[1]["update"]["snapshot"]),Is.True);
            Assert.That((int)type.GetProperty("CurrentIndex",members).GetValue(session),Is.EqualTo(2));
        }

        [Test]
        public void StepRestoresRecordedSnapshotsDuringPausedAndUnfinishedPlayback()
        {
            var data=Sample();
            for (int i=1;i<=3;i++)
            {
                var frame=(JObject)data.Tape[0].DeepClone();
                frame["index"]=i;
                frame["decisionMilliseconds"]=4000;
                frame["totalWaitMilliseconds"]=4000*i;
                frame["update"]["snapshot"]["lastCommandSequence"]=i;
                frame["update"]["snapshot"]["turnNumber"]=i+1;
                data.Tape.Add(frame);
            }
            data.Detail["result"]=data.Tape[3]["update"]["snapshot"].DeepClone();
            const BindingFlags members=BindingFlags.Instance|BindingFlags.NonPublic;
            var type=Find("ReplayBattleSession");
            using var session=(IDisposable)Activator.CreateInstance(type,members,null,new[]{Parse(data)},null);
            var step=type.GetMethod("Step",members);
            Assert.That(step,Is.Not.Null,"The replay runtime needs a local step operation.");
            var tick=type.GetMethod("Tick",members);
            var clock=type.GetField("Clock",members).GetValue(session);
            var paused=clock.GetType().GetProperty("Paused");
            paused.SetValue(clock,true);
            JObject Seek(int direction,bool presenting)=>(JObject)step.Invoke(session,new object[]{direction,presenting});
            int Index()=>(int)type.GetProperty("CurrentIndex",members).GetValue(session);
            Assert.That(Seek(-1,false),Is.Null);
            Assert.That(JToken.DeepEquals(Seek(1,false),data.Tape[1]["update"]["snapshot"]),Is.True);
            Assert.That(Index(),Is.EqualTo(2));
            Assert.That(tick.Invoke(session,new object[]{999d,true,true}),Is.Null);
            Assert.That(JToken.DeepEquals(Seek(-1,false),data.Tape[0]["update"]["snapshot"]),Is.True);
            paused.SetValue(clock,false);
            Assert.That(tick.Invoke(session,new object[]{4d,true,true}),Is.Not.Null);
            Assert.That(JToken.DeepEquals(Seek(1,true),data.Tape[2]["update"]["snapshot"]),Is.True);
            Assert.That(Index(),Is.EqualTo(3),"In-flight next moves to the following recorded operation.");
            Assert.That(paused.GetValue(clock),Is.True);
            Assert.That(tick.Invoke(session,new object[]{999d,true,true}),Is.Null,"Single-step holds its chosen snapshot.");
            paused.SetValue(clock,false);
            Assert.That(tick.Invoke(session,new object[]{4d,true,true}),Is.Not.Null,"Explicit resume uses the next original decision delay.");
            Assert.That(Seek(1,false),Is.Null);
            Assert.That(JToken.DeepEquals(Seek(-1,false),data.Tape[2]["update"]["snapshot"]),Is.True);
        }
    }
}
