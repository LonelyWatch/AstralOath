#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using AstralOath.Client.Core.Rendering;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace AstralOath.Tests
{
    public sealed class SourceGlobalPlaneDomainTests
    {
        [Test] public void ChangedPlaneAndRejectedPeerCannotStrandAnotherOwnerAtNewBand()
        {
            using(var f=new Fixture())
            {
                bool fail=false;var plane=new SourceLayerAnchor(0,91,3000);
                var a=f.Add(()=>plane);var b=f.Add(()=>fail?throw new InvalidOperationException("Peer rejected"):plane);
                var before=new[]{a.sortingOrder,b.sortingOrder};
                plane=new SourceLayerAnchor(0,94,3100);fail=true;f.Domain.Refresh();
                Assert.That(before,Is.EqualTo(new[]{91,91}));
                Assert.That(new[]{a.sortingOrder,b.sortingOrder},Is.EqualTo(new[]{57,57}));
                Assert.That(new[]{a.sharedMaterial.renderQueue,b.sharedMaterial.renderQueue},Is.EqualTo(new[]{3000,3000}));f.AssertBodiesUnchanged();
            }
        }
        [Test] public void OrdinaryLocalEntryKeepsItsExistingProjectionDuringExternalFailure()
        {
            using(var f=new Fixture())
            {
                var local=f.Add();int order=local.sortingOrder,queue=local.sharedMaterial.renderQueue;
                bool fail=false;f.Add(()=>new SourceLayerAnchor(0,91,3000));
                f.Add(()=>fail?throw new InvalidOperationException("External rejected"):new SourceLayerAnchor(0,91,3000));
                fail=true;f.Domain.Refresh();
                Assert.That(order,Is.EqualTo(55));Assert.That(queue,Is.GreaterThan(3000));
                Assert.That(local.sortingOrder,Is.EqualTo(order));Assert.That(local.sharedMaterial.renderQueue,Is.EqualTo(queue));f.AssertBodiesUnchanged();
            }
        }
        [Test] public void RecoveredProvidersCanReprojectAfterAnAtomicRollback()
        {
            using(var f=new Fixture())
            {
                bool fail=false;var plane=new SourceLayerAnchor(0,91,3000);
                var a=f.Add(()=>plane);var b=f.Add(()=>fail?throw new InvalidOperationException("Temporary rejection"):plane);
                var before=new[]{a.sortingOrder,b.sortingOrder};fail=true;f.Domain.Refresh();
                var rejected=new[]{a.sortingOrder,b.sortingOrder};fail=false;plane=new SourceLayerAnchor(0,94,3100);f.Domain.Refresh();
                Assert.That(before,Is.EqualTo(new[]{91,91}));Assert.That(rejected,Is.EqualTo(new[]{57,57}));
                Assert.That(new[]{a.sortingOrder,b.sortingOrder},Is.EqualTo(new[]{94,94}));
                Assert.That(a.sharedMaterial.renderQueue,Is.GreaterThan(3100));Assert.That(b.sharedMaterial.renderQueue,Is.GreaterThan(3100));
                Assert.That(f.Diagnostics.Count,Is.EqualTo(1));f.AssertBodiesUnchanged();
            }
        }
        sealed class Fixture:IDisposable
        {
            internal readonly SourceLayerOrder Domain=new SourceLayerOrder();
            internal readonly List<string> Diagnostics=new List<string>();
            readonly GameObject root=new GameObject("Source plane safety controls");
            readonly List<Material> materials=new List<Material>();
            readonly List<Renderer> bodies=new List<Renderer>();
            Renderer Renderer(int order)
            {
                var gameObject=new GameObject("Owned renderer",typeof(MeshRenderer));gameObject.transform.SetParent(root.transform,false);
                var shader=Shader.Find("AstralOath/Skeleton");Assert.That(shader,Is.Not.Null);
                var material=new Material(shader){renderQueue=3000};materials.Add(material);
                var renderer=gameObject.GetComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.sortingOrder=order;return renderer;
            }
            internal Renderer Add(Func<SourceLayerAnchor?> plane=null)
            {
                var body=Renderer(55);bodies.Add(body);
                var owner=Domain.CreateOwner(new object(),()=>body,new SourceLayerAnchor(0,55,3000),message=>Diagnostics.Add(message));
                var invocation=Domain.Begin(owner,null,null);var node=Domain.AddPrimitive(invocation,0,0,plane==null?(float?)null:999);
                var effect=Renderer(57);var material=effect.sharedMaterial;
                var method=typeof(SourceLayerOrder).GetMethod("RegisterOwnedWithExternalPlane",BindingFlags.Instance|BindingFlags.Public);
                if(plane!=null&&method!=null)method.Invoke(Domain,new object[]{node,effect,new Func<Material,bool>(value=>ReferenceEquals(value,material)),SourceLayerBand.AtOwnerOffset(2),plane});
                else Domain.RegisterOwned(node,effect,value=>ReferenceEquals(value,material),SourceLayerBand.AtOwnerOffset(2));
                return effect;
            }
            internal void AssertBodiesUnchanged(){foreach(var body in bodies){Assert.That(body.sortingOrder,Is.EqualTo(55));Assert.That(body.sharedMaterial.renderQueue,Is.EqualTo(3000));}}
            public void Dispose(){Domain.Dispose();Object.DestroyImmediate(root);foreach(var material in materials)if(material)Object.DestroyImmediate(material);}
        }
    }
}
#endif
