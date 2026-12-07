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
    public sealed class SourceGlobalPlaneSafetyTests
    {
        [Test] public void FailingProviderRollsBackAllOwnersSharingTheExternalPhysicalBand()
        {
            using(var f=new Fixture())
            {
                bool fail=false;
                var a=f.Add(()=>new SourceLayerAnchor(0,91,3000));
                var b=f.Add(()=>fail?throw new InvalidOperationException("Provider B rejected"):new SourceLayerAnchor(0,91,3000));
                int[] promoted={a.sortingOrder,b.sortingOrder};
                fail=true;f.Domain.Refresh();
                Assert.That(promoted,Is.EqualTo(new[]{91,91}),"Prerequisite: both real owners had joined the same plane band.");
                Assert.That(new[]{a.sortingOrder,b.sortingOrder},Is.EqualTo(new[]{57,57}),"A shared external band must not remain half promoted after one provider rejects it.");
                Assert.That(new[]{a.sharedMaterial.renderQueue,b.sharedMaterial.renderQueue},Is.EqualTo(new[]{3000,3000}));
                f.AssertBodiesUnchanged();
            }
        }
        [Test] public void ChangingProviderMessagesStillProduceOnlyOneBoundedRejectionDiagnostic()
        {
            using(var f=new Fixture())
            {
                bool fail=false;int sequence=0;
                var renderer=f.Add(()=>fail?throw new InvalidOperationException("Transient detail "+(++sequence)):new SourceLayerAnchor(0,91,3000));
                int promoted=renderer.sortingOrder;fail=true;
                for(int index=0;index<101;index++)f.Domain.Refresh();
                Assert.That(promoted,Is.EqualTo(91));Assert.That(sequence,Is.EqualTo(101));
                Assert.That(f.Diagnostics.Count,Is.EqualTo(1),"The rejection category is bounded even if the provider returns a new exception message each frame.");
                Assert.That(renderer.sortingOrder,Is.EqualTo(57));Assert.That(renderer.sharedMaterial.renderQueue,Is.EqualTo(3000));
                f.AssertBodiesUnchanged();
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
            internal Renderer Add(Func<SourceLayerAnchor?> plane)
            {
                var body=Renderer(55);bodies.Add(body);
                var owner=Domain.CreateOwner(new object(),()=>body,new SourceLayerAnchor(0,55,3000),message=>Diagnostics.Add(message));
                var invocation=Domain.Begin(owner,null,null);var node=Domain.AddPrimitive(invocation,0,0,999);
                var effect=Renderer(57);var material=effect.sharedMaterial;
                var method=typeof(SourceLayerOrder).GetMethod("RegisterOwnedWithExternalPlane",BindingFlags.Instance|BindingFlags.Public);
                if(method!=null)method.Invoke(Domain,new object[]{node,effect,new Func<Material,bool>(value=>ReferenceEquals(value,material)),SourceLayerBand.AtOwnerOffset(2),plane});
                else Domain.RegisterOwned(node,effect,value=>ReferenceEquals(value,material),SourceLayerBand.AtOwnerOffset(2));
                return effect;
            }
            internal void AssertBodiesUnchanged(){foreach(var body in bodies){Assert.That(body.sortingOrder,Is.EqualTo(55));Assert.That(body.sharedMaterial.renderQueue,Is.EqualTo(3000));}}
            public void Dispose(){Domain.Dispose();Object.DestroyImmediate(root);foreach(var material in materials)if(material)Object.DestroyImmediate(material);}
        }
    }
}
#endif
