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
    public sealed class CfxLoopBoundaryTests
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static object Call(object owner,string name,params object[] args)=>owner.GetType().GetMethod(name,Members).Invoke(owner,args);
        static object Field(object owner,string name)=>owner.GetType().GetField(name,Members).GetValue(owner);
        [UnityTest] public IEnumerator NoFiniteParentProofKeepsLegacyFinitePlaybackAndReportsIt()=>Run("unbound");
        [UnityTest] public IEnumerator SameSourceInvocationsKeepSeparateParentDeadlines()=>Run("twoInvocations");
        [UnityTest] public IEnumerator EarlierParentDeadlineStillOverridesLongerOwnTtl()=>Run("earlierParent");
        IEnumerator Run(string scenario)
        {
            var fixture=new CfxTintContractTests();fixture.Setup();
            string root=Environment.GetEnvironmentVariable("ASTRAL_CFX_LOOP_DIR");
            if(string.IsNullOrEmpty(root))root=Path.GetFullPath(".artifacts/TestCaptures/CfxLoopBoundaryTests");
            foreach(bool lab in new[]{false,true})
            {
                string folder=Path.Combine(root,lab?"Lab":"Battle","Boundary_"+scenario);Directory.CreateDirectory(folder);
                fixture.GetType().GetField("output",Members).SetValue(fixture,folder);
                var original=(JObject)Call(fixture,"Original");var child=(JObject)original["primitive"][6].DeepClone();
                var document=(JObject)original.DeepClone();
                if(scenario=="unbound"){child.Remove("attach");document["primitive"]=new JArray(child);}
                else
                {
                    if(scenario=="earlierParent")child["lifeTime"]="3000";
                    document["primitive"]=new JArray(original["primitive"][0].DeepClone(),child);
                }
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
                var rows=new JArray();
                void Record(float at)=>rows.Add(new JObject{["at"]=at,["bodies"]=Bodies().Length,["pending"]=Count("pending"),["groups"]=Count("cfxLinks")});
                Call(h,"Start");
                if(scenario=="twoInvocations"){Call(h,"Tick",.35f);Call(h,"Start");Call(h,"Tick",.95f);Record(1.3f);Assert.That(Bodies(),Has.Length.EqualTo(2));}
                else{Call(h,"Tick",.95f);Record(.95f);Assert.That(Bodies(),Has.Length.EqualTo(1));}
                Call(h,"Capture",Bodies()[0],"ActuallyVisible");
                if(scenario=="unbound")
                {
                    Call(h,"Tick",1.05f);Record(2f);
                    var diagnostics=(string[])h.GetType().GetProperty("Diagnostics").GetValue(h);
                    File.WriteAllText(Path.Combine(folder,"Diagnostics.json"),new JArray(diagnostics).ToString());
                    File.WriteAllText(Path.Combine(folder,"Receipt.json"),rows.ToString());
                    Assert.That(Bodies(),Is.Empty,"A loop flag without verified ownership cannot acquire an unbounded lifetime.");
                    Assert.That(diagnostics.Any(d=>d.Contains("Unverified CFX loop lifetime")),Is.True,"Unsupported lifetime evidence must remain an explicit source diagnostic.");
                }
                else
                {
                    Call(h,"Tick",scenario=="twoInvocations"?1.25f:1.6f);Record(2.55f);
                    File.WriteAllText(Path.Combine(folder,"Receipt.json"),rows.ToString());
                    Assert.That(Bodies(),Has.Length.EqualTo(scenario=="twoInvocations"?1:0),"Parent deadline belongs to this CFX invocation and can retire children before their own longer TTL.");
                    Call(h,"Tick",.35f);Record(2.9f);Assert.That(Bodies(),Is.Empty);
                }
                File.WriteAllText(Path.Combine(folder,"Receipt.json"),rows.ToString());
                Call(h,"Tick",5f);Assert.That(Count("active"),Is.Zero);Assert.That(Count("pending"),Is.Zero);Assert.That(Count("cfxLinks"),Is.Zero);
                yield return null;
            }
        }
    }
}
#endif
