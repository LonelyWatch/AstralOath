#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Core.Rendering;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace AstralOath.Tests
{
    // Reuses the already-realized four project renderer fixtures, not a new substitute shader.
    public sealed class SourceGlobalPlanePixelTests
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        [UnityTest]public IEnumerator Spine21OriginalDarkAndFixedBoundaries()=>Probe("spine21");
        [UnityTest]public IEnumerator Spine38OriginalDarkAndFixedBoundaries()=>Probe("spine38");
        [UnityTest]public IEnumerator BattleParticleOriginalDarkAndFixedBoundaries()=>Probe("battleParticle");
        [UnityTest]public IEnumerator LabParticleOriginalDarkAndFixedBoundaries()=>Probe("labParticle");
        static IEnumerator Probe(string kind)
        {
            Assert.That(SystemInfo.graphicsDeviceType,Is.Not.EqualTo(GraphicsDeviceType.Null));
            Assert.That(GraphicsSettings.currentRenderPipeline,Is.Not.Null);
            Assert.That(GraphicsSettings.currentRenderPipeline.GetType().Name,Does.Contain("UniversalRenderPipeline"));
            string output=Environment.GetEnvironmentVariable("ASTRAL_SOURCE_PLANE_PIXEL_DIR");
            Assert.That(!string.IsNullOrEmpty(output)&&Path.IsPathRooted(output),Is.True,"Set an absolute ignored unique pixel output root.");
            output=Path.Combine(output,kind);Assert.That(Directory.Exists(output),Is.False,"Never overwrite an earlier pixel probe.");Directory.CreateDirectory(output);
            var type=typeof(LayerQueueProbeTests).GetNestedType("Fixture",BindingFlags.NonPublic);
            Assert.That(type,Is.Not.Null);object fixture=Activator.CreateInstance(type,true);
            var domain=new SourceLayerOrder();var records=new JArray();var failures=new List<string>();
            var warnings=new List<string>();
            try
            {
                var body=(ISkeletonPlayer)Call(fixture,"Spine","2.1.25",Color.green,55,3000,0f);Set(fixture,"Body",body);
                var bodyRenderer=body.Root.GetComponent<MeshRenderer>();
                object[] before=((IEnumerable)Read(fixture,"owners")).Cast<object>().ToArray();
                var effects=(Renderer[])Call(fixture,"Effect",kind,3000,1f);
                object[] actualOwners=((IEnumerable)Read(fixture,"owners")).Cast<object>().Except(before).ToArray();
                Assert.That(actualOwners,Is.Not.Empty);
                foreach(var renderer in effects)renderer.sortingOrder=57;
                bool Owns(Material material)=>actualOwners.Any(owner=>owner is ISkeletonMaterialOwner skeleton?skeleton.OwnsMaterial(material):
                    owner.GetType().GetMethod("OwnsMaterial",Members)?.Invoke(owner,new object[]{material})is bool result&&result);
                Assert.That(effects.SelectMany(r=>r.sharedMaterials).All(Owns),Is.True,"Actual renderer owner must recognize every effect material.");
                var existing=Renderers(fixture);
                Call(fixture,"Cinematic",Color.black,91,3000,2f);
                var dark=Renderers(fixture).Except(existing).Single();
                var shield=(ISkeletonPlayer)Call(fixture,"Spine","2.1.25",Color.blue,105,3000,2f);
                var shieldRenderer=shield.Root.GetComponent<MeshRenderer>();shieldRenderer.forceRenderingOff=true;
                var adjacent=(ISkeletonPlayer)Call(fixture,"Spine","3.8.99",Color.blue,101,3000,2f);
                var adjacentRenderer=adjacent.Root.GetComponent<MeshRenderer>();adjacentRenderer.forceRenderingOff=true;
                existing=Renderers(fixture);Call(fixture,"Cinematic",Color.yellow,30000,3000,2f);
                var cutin=Renderers(fixture).Except(existing).Single();cutin.forceRenderingOff=true;
                SourceLayerAnchor? plane=new SourceLayerAnchor(dark.sortingLayerID,dark.sortingOrder,dark.sharedMaterial.renderQueue);
                var owner=domain.CreateOwner(new object(),()=>bodyRenderer,new SourceLayerAnchor(0,55,3000),message=>warnings.Add(message));
                var invocation=domain.Begin(owner,null,null);var node=domain.AddPrimitive(invocation,0,0,999);
                var leases=new List<IDisposable>();
                foreach(var renderer in effects)leases.Add(Register(domain,node,renderer,Owns,()=>plane));
                Call(fixture,"AssignLayers");yield return null;
                Capture("OriginalDarkEnabled",Color.red);
                shieldRenderer.forceRenderingOff=false;Capture("Shield105StillAhead",Color.blue);shieldRenderer.forceRenderingOff=true;
                adjacentRenderer.forceRenderingOff=false;Capture("AdjacentActor101StillAhead",Color.blue);adjacentRenderer.forceRenderingOff=true;
                cutin.forceRenderingOff=false;Capture("Cutin30000StillAhead",Color.yellow);cutin.forceRenderingOff=true;
                plane=null;dark.forceRenderingOff=true;domain.Refresh();Capture("EndedPlaneReturnsLegacy",Color.red);
                Assert.That(effects.All(r=>r.sortingOrder==57),Is.True);
                plane=new SourceLayerAnchor(dark.sortingLayerID,dark.sortingOrder,dark.sharedMaterial.renderQueue);dark.forceRenderingOff=false;
                var originalMaterials=effects.Select(renderer=>renderer.sharedMaterials).ToArray();
                foreach(var renderer in effects)renderer.sharedMaterials=bodyRenderer.sharedMaterials;
                domain.Refresh();
                Capture("OwnershipRejectionRestoresLegacy",Color.black);
                Assert.That(effects.All(r=>r.sortingOrder==57&&r.sharedMaterials.All(m=>m.renderQueue==3000)),Is.True,"Unsafe promotion must not retain order91 or altered private queues.");
                for(int i=0;i<effects.Length;i++)effects[i].sharedMaterials=originalMaterials[i];
                domain.Refresh();foreach(var lease in leases)lease.Dispose();
                Capture("LeaseReleaseRestoresLegacy",Color.black);
                Assert.That(effects.All(r=>r.sortingOrder==57&&r.sharedMaterials.All(m=>m.renderQueue==3000)),Is.True);
                File.WriteAllText(Path.Combine(output,"Receipt.json"),new JObject{["kind"]=kind,["realPipeline"]=GraphicsSettings.currentRenderPipeline.GetType().FullName,["warnings"]=new JArray(warnings),["records"]=records,["failures"]=new JArray(failures)}.ToString());
                Assert.That(failures,Is.Empty,"Real original-DARK plane/boundary pixels: "+string.Join("; ",failures));

                void Capture(string name,Color expected)
                {
                    string path=Path.Combine(output,name+".png");Color pixel=(Color)Call(fixture,"Capture",path);
                    bool matches=Mathf.Abs(pixel.r-expected.r)<.12f&&Mathf.Abs(pixel.g-expected.g)<.12f&&Mathf.Abs(pixel.b-expected.b)<.12f;
                    if(!matches)failures.Add(name+" actual="+pixel+" expected="+expected);
                    records.Add(new JObject{["name"]=name,["path"]=path,["pixel"]=new JArray(pixel.r,pixel.g,pixel.b,pixel.a),["expected"]=new JArray(expected.r,expected.g,expected.b,expected.a),
                        ["effectOrders"]=new JArray(effects.Select(r=>r.sortingOrder)),["effectQueues"]=new JArray(effects.SelectMany(r=>r.sharedMaterials).Select(m=>m.renderQueue)),
                        ["darkOrder"]=dark.sortingOrder,["darkQueue"]=dark.sharedMaterial.renderQueue});
                    Assert.That(bodyRenderer.sortingOrder==55&&bodyRenderer.sharedMaterials.All(m=>m.renderQueue==3000),Is.True);
                    Assert.That(dark.sortingOrder==91&&dark.sharedMaterial.renderQueue==3000,Is.True);
                    Assert.That(shieldRenderer.sortingOrder,Is.EqualTo(105));Assert.That(adjacentRenderer.sortingOrder,Is.EqualTo(101));Assert.That(cutin.sortingOrder,Is.EqualTo(30000));
                }
            }
            finally{domain.Dispose();((IDisposable)fixture).Dispose();}
        }
        static IDisposable Register(SourceLayerOrder domain,SourceLayerOrder.Node node,Renderer renderer,Func<Material,bool> owns,Func<SourceLayerAnchor?> plane)
        {
            var method=typeof(SourceLayerOrder).GetMethod("RegisterOwnedWithExternalPlane",BindingFlags.Public|BindingFlags.Instance);
            return method==null?domain.RegisterOwned(node,renderer,owns,SourceLayerBand.AtOwnerOffset(2)):
                (IDisposable)method.Invoke(domain,new object[]{node,renderer,owns,SourceLayerBand.AtOwnerOffset(2),plane});
        }
        static Renderer[] Renderers(object fixture)=>((GameObject)Read(fixture,"root")).GetComponentsInChildren<Renderer>(true);
        static object Call(object owner,string name,params object[] args)=>owner.GetType().GetMethod(name,Members).Invoke(owner,args);
        static object Read(object owner,string name)=>owner.GetType().GetField(name,Members).GetValue(owner);
        static void Set(object owner,string name,object value)=>owner.GetType().GetField(name,Members).SetValue(owner,value);
    }
}
#endif
