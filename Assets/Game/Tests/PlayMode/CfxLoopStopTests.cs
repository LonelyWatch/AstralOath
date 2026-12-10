#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
namespace AstralOath.Client.Tests
{
    // Derived explicit 10s TTL and no attachment isolates named STOP from parent/natural retirement.
    public sealed class CfxLoopStopTests
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static object Call(object owner,string name,params object[] args)=>owner.GetType().GetMethod(name,Members).Invoke(owner,args);
        static object Field(object owner,string name)=>owner.GetType().GetField(name,Members).GetValue(owner);
        [UnityTest] public IEnumerator BattleNamedLongFiniteLoopStopsImmediately()=>Run(false);
        [UnityTest] public IEnumerator LabNamedLongFiniteLoopStopsImmediately()=>Run(true);
        [UnityTest]
        public IEnumerator BoundSequenceStopPlaysItsEndWhileTheParentIsAlive() =>
            BoundStop(parentMilliseconds: 5000, speed: 1f, stopAt: 4f, expectedTail: .5f);

        [UnityTest]
        public IEnumerator BoundSequenceStopReleasesAtTheEarlierParentExpiry() =>
            BoundStop(parentMilliseconds: 2125, speed: 2f, stopAt: 2f, expectedTail: .125f);

        IEnumerator BoundStop(int parentMilliseconds, float speed, float stopAt, float expectedTail)
        {
            const string parentSource = "magicbook_fire_c_fighting_one";
            const string childSource = "aming_skill_02";
            var fixture = new CfxTintContractTests();
            fixture.Setup();
            var document = (JObject)Call(fixture, "Original");
            document["primitive"] = new JArray(
                new JObject { ["format"] = "spine", ["source"] = parentSource,
                    ["ani"] = "intro", ["lifeTime"] = parentMilliseconds },
                new JObject { ["format"] = "spine", ["source"] = childSource,
                    ["ani"] = "intro,loop,end", ["loop"] = 1, ["attach"] = parentSource + "/root",
                    ["timeScale"] = speed });
            var type = typeof(CfxTintContractTests).GetNestedType("Harness", BindingFlags.NonPublic);
            using var harness = (IDisposable)Activator.CreateInstance(type, Members, null,
                new object[] { fixture, false, document }, System.Globalization.CultureInfo.InvariantCulture);
            Call(harness, "Start");
            Call(harness, "Tick", stopAt);

            var stage = Field(harness, "stage");
            object invocation = Field(((IList)Field(stage, "cfxLinks"))[0], "Item2");
            Assert.That(((IList)Field(invocation, "links")).Count, Is.EqualTo(1), "Child must have bound to its parent.");
            var players = (IDictionary)Field(invocation, "players");
            var parent = (ISkeletonPlayer)players[parentSource];
            var child = (ISkeletonPlayer)players[childSource];
            float Clip(string name) => child.Animations.Single(clip => clip.Name == name).Duration;
            Assert.That((Clip("intro") + Clip("loop")) / speed, Is.LessThan(stopAt));
            Assert.That(Clip("end"), Is.EqualTo(.5f).Within(.001f));
            Assert.That(child.CurrentAnimation, Is.EqualTo("loop"));

            Call(harness, "Stop");
            Assert.That(child.CurrentAnimation, Is.EqualTo("end"));
            Call(harness, "Tick", expectedTail - .01f);
            Assert.That(parent.Root && parent.Root.activeInHierarchy, Is.True);
            Assert.That(child.Root && child.Root.activeInHierarchy, Is.True,
                "The original end clip must remain live until its own duration or the parent's deadline.");
            Assert.That(child.Time, Is.EqualTo((expectedTail - .01f) * speed).Within(.002f));
            Call(harness, "Tick", .02f);
            Assert.That(child.Root && child.Root.activeInHierarchy, Is.False);
            Assert.That(parent.Root && parent.Root.activeInHierarchy,
                Is.EqualTo(stopAt + expectedTail < parentMilliseconds / 1000f));
            yield return null;
        }

        IEnumerator Run(bool lab)
        {
            var fixture=new CfxTintContractTests();fixture.Setup();
            string root=Environment.GetEnvironmentVariable("ASTRAL_CFX_LOOP_DIR");
            if(string.IsNullOrEmpty(root))root=Path.GetFullPath(".artifacts/TestCaptures/CfxLoopStopTests");
            string folder=Path.Combine(root,lab?"Lab":"Battle","NamedLongLoopStop");Directory.CreateDirectory(folder);
            fixture.GetType().GetField("output",Members).SetValue(fixture,folder);
            var original=(JObject)Call(fixture,"Original");var child=(JObject)original["primitive"][6].DeepClone();
            child["lifeTime"]="10000";child["delay"]="0";child.Remove("attach");
            child["actions"]=new JArray(new JObject{["action"]="Color",["delay"]="1200",["interval"]="0",["from"]="128,83,0",["to"]="128,83,0"});
            var document=(JObject)original.DeepClone();document["primitive"]=new JArray(child);
            var type=typeof(CfxTintContractTests).GetNestedType("Harness",BindingFlags.NonPublic);
            using var h=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{fixture,lab,document},System.Globalization.CultureInfo.InvariantCulture);
            object stage=Field(h,"stage");
            MeshRenderer[] Bodies()
            {
                if(lab)
                {
                    var borrowed=(ISkeletonPlayer)Field(h,"caster");
                    return ((Dictionary<ISkeletonPlayer,float>)Field(stage,"active")).Keys.Where(p=>p!=borrowed&&p.Root&&p.Root.activeInHierarchy)
                        .Select(p=>p.Root.GetComponent<MeshRenderer>()).Where(r=>r.enabled&&!r.forceRenderingOff&&r.GetComponent<MeshFilter>().sharedMesh.vertexCount>0).ToArray();
                }
                return ((GameObject)Field(h,"world")).GetComponentsInChildren<MeshRenderer>(false).Where(r=>r.name==NodeLabel.Format("magicbook_fire_c_male2")&&r.enabled&&!r.forceRenderingOff).ToArray();
            }
            int Count(string field)=>((ICollection)Field(stage,field)).Count;
            int scopeBefore=(int)h.GetType().GetProperty("ScopeCount").GetValue(h);
            var rows=new JArray();
            for(int i=0;i<20;i++)
            {
                Call(h,"Start");Call(h,"Tick",.2f);Assert.That(Bodies(),Has.Length.EqualTo(1));
                if(i==0)Call(h,"Capture",Bodies()[0],"ActuallyVisibleBeforeStop");
                Call(h,"Stop");
                var row=new JObject{["repeat"]=i,["rawDerivedPrimitive"]=i==0?child.DeepClone():JValue.CreateNull(),["afterSameFrameStopActualBodyCount"]=Bodies().Length,["afterSameFrameStopActiveCount"]=Count("active")};
                rows.Add(row);File.WriteAllText(Path.Combine(folder,"Receipt.json"),rows.ToString());
                Assert.That((int)row["afterSameFrameStopActualBodyCount"],Is.Zero,"STOP must dispose this named long finite loop in the same frame; no parent or natural10s timeout may mask it.");
                Assert.That((int)row["afterSameFrameStopActiveCount"],Is.Zero);
                Call(h,"Tick",1.5f);
                Assert.That(Bodies(),Is.Empty,"The canceled1200ms Color cue cannot revive stopped visuals.");
                Assert.That(Count("active"),Is.Zero);Assert.That(Count("pending"),Is.Zero);Assert.That(Count("cfxLinks"),Is.Zero);
                if(lab)Assert.That((int)h.GetType().GetProperty("ScopeCount").GetValue(h),Is.EqualTo(scopeBefore));
            }
            yield return null;
        }
    }
}
#endif
