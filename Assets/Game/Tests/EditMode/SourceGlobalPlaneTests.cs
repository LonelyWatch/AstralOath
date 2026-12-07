#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Core.Rendering;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Tests
{
    // On the unchanged runtime, Register uses the actual existing four-argument production path.
    // After the optional API exists, the same fixtures invoke it. Missing API is never an assertion.
    public sealed class SourceGlobalPlaneTests
    {
        public static IDisposable Register(SourceLayerOrder domain,SourceLayerOrder.Node node,Renderer renderer,
            Func<Material,bool> owns,SourceLayerBand legacy,Func<SourceLayerAnchor?> plane)
        {
            var method=typeof(SourceLayerOrder).GetMethod("RegisterOwnedWithExternalPlane",BindingFlags.Public|BindingFlags.Instance);
            return method==null?domain.RegisterOwned(node,renderer,owns,legacy):
                (IDisposable)method.Invoke(domain,new object[]{node,renderer,owns,legacy,plane});
        }
        [Test]public void ActivePlaneProjectsOwnedTailAboveActualPlaneQueue()
        {using(var f=new Fixture()){f.Plane=new SourceLayerAnchor(0,91,3000);var r=f.Add();Assert.That(r.sortingOrder,Is.EqualTo(91));Assert.That(Q(r),Is.GreaterThan(3000));f.BodyUnchanged();}}
        [Test]public void LatePlaneAndItsRetirementReprojectWithoutBodyChange()
        {using(var f=new Fixture()){var r=f.Add();Assert.That(r.sortingOrder,Is.EqualTo(57));f.Plane=new SourceLayerAnchor(0,91,3000);f.Domain.Refresh();int promoted=r.sortingOrder;f.Plane=null;f.Domain.Refresh();Assert.That(r.sortingOrder,Is.EqualTo(57));Assert.That(Q(r),Is.GreaterThan(3000));Assert.That(promoted,Is.EqualTo(91));f.BodyUnchanged();}}
        [Test]public void PlaneOrderAndQueueChangesAreObservedWithoutBodyOrMaterialMutation()
        {using(var f=new Fixture()){f.Plane=new SourceLayerAnchor(0,91,3000);var r=f.Add();f.Plane=new SourceLayerAnchor(0,94,3100);f.Domain.Refresh();Assert.That(r.sortingOrder,Is.EqualTo(94));Assert.That(Q(r),Is.GreaterThan(3100));f.BodyUnchanged();}}
        [Test]public void ProviderFailureAfterPromotionRestoresTrueLegacyAndCapturedQueue()
        {using(var f=new Fixture()){f.Plane=new SourceLayerAnchor(0,91,3000);var r=f.Add();int promoted=r.sortingOrder;f.Throw=true;Assert.DoesNotThrow(()=>f.Domain.Refresh());Assert.That(r.sortingOrder,Is.EqualTo(57));Assert.That(Q(r),Is.EqualTo(3000));for(int i=0;i<4;i++)f.Domain.Refresh();Assert.That(f.Diagnostics.Count,Is.EqualTo(1));Assert.That(promoted,Is.EqualTo(91));f.BodyUnchanged();}}
        [Test]public void UnknownMaterialOwnershipRefusesExternalPromotion()
        {using(var f=new Fixture()){f.Plane=new SourceLayerAnchor(0,91,3000);f.Ownership=false;var r=f.Add();Assert.That(r.sortingOrder,Is.EqualTo(57));Assert.That(Q(r),Is.EqualTo(3000));f.BodyUnchanged();}}
        [Test]public void MaterialBecomingBorrowedAfterPromotionNeverLeavesRendererAtPlane()
        {using(var f=new Fixture()){f.Plane=new SourceLayerAnchor(0,91,3000);var r=f.Add();int promoted=r.sortingOrder;r.sharedMaterial=f.Body.sharedMaterial;f.Domain.Refresh();Assert.That(r.sortingOrder,Is.EqualTo(57));Assert.That(Q(r),Is.EqualTo(3000));Assert.That(promoted,Is.EqualTo(91));f.BodyUnchanged();}}
        [Test]public void CapacityFailureRestoresWholeExternalBandToTrueLegacy()
        {using(var f=new Fixture()){f.Plane=new SourceLayerAnchor(0,91,4999);var a=f.Add(998);var b=f.Add(999);Assert.That(new[]{a,b}.All(r=>r.sortingOrder==57&&Q(r)==3000),Is.True);Assert.That(f.Diagnostics.Any(d=>d.Contains("capacity")),Is.True);f.BodyUnchanged();}}
        [Test]public void DifferentSortingLayerIsRejectedBeforeExternalPromotion()
        {using(var f=new Fixture()){f.Plane=new SourceLayerAnchor(-123456,91,3000);var r=f.Add();Assert.That(r.sortingLayerID,Is.EqualTo(0));Assert.That(r.sortingOrder,Is.EqualTo(57));Assert.That(Q(r),Is.EqualTo(3000));Assert.That(f.Diagnostics,Is.Not.Empty);f.BodyUnchanged();}}
        [Test]public void QueueOutsideTransparentSafetyRangeCannotPromote()
        {using(var f=new Fixture()){f.Plane=new SourceLayerAnchor(0,91,2000);var r=f.Add();Assert.That(r.sortingOrder,Is.EqualTo(57));Assert.That(Q(r),Is.EqualTo(3000));Assert.That(f.Diagnostics,Is.Not.Empty);f.BodyUnchanged();}}
        [Test]public void EqualGlobalRetainsArrivalAcrossPlaneChanges()
        {using(var f=new Fixture()){f.Plane=new SourceLayerAnchor(0,91,3000);var first=f.Add(999);var second=f.Add(999);int originalFirst=Q(first),originalSecond=Q(second);f.Plane=new SourceLayerAnchor(0,92,3000);f.Domain.Refresh();Assert.That(first.sortingOrder,Is.EqualTo(92));Assert.That(Q(first),Is.LessThan(Q(second)));Assert.That(originalFirst,Is.LessThan(originalSecond));for(int i=0;i<3;i++)f.Domain.Refresh();Assert.That(Q(first),Is.EqualTo(originalFirst));Assert.That(Q(second),Is.EqualTo(originalSecond));}}
        [Test]public void NullPlanePreservesTheExistingLegacyAdapter()
        {using(var f=new Fixture()){var r=f.Add();Assert.That(r.sortingOrder,Is.EqualTo(57));Assert.That(Q(r),Is.GreaterThan(3000));Assert.That(f.Diagnostics,Is.Empty);f.BodyUnchanged();}}
        [Test]public void LeaseDisposeRestoresSourceRendererWithoutTouchingBodyOrPlane()
        {using(var f=new Fixture()){f.Plane=new SourceLayerAnchor(0,91,3000);var r=f.Add();int promoted=r.sortingOrder;f.Leases[0].Dispose();Assert.That(r.sortingOrder,Is.EqualTo(57));Assert.That(Q(r),Is.EqualTo(3000));Assert.That(promoted,Is.EqualTo(91));f.BodyUnchanged();}}

        static int Q(Renderer renderer)=>renderer.sharedMaterial.renderQueue;
        sealed class Fixture:IDisposable
        {
            internal readonly SourceLayerOrder Domain=new SourceLayerOrder();
            internal readonly List<IDisposable> Leases=new List<IDisposable>();
            internal readonly List<string> Diagnostics=new List<string>();
            internal readonly Renderer Body;
            internal SourceLayerAnchor? Plane;internal bool Throw,Ownership=true;
            readonly GameObject root=new GameObject("External plane controls");
            readonly List<Material> materials=new List<Material>();
            readonly SourceLayerOrder.Owner owner;
            internal Fixture(){Body=Renderer(55);owner=Domain.CreateOwner(new object(),()=>Body,new SourceLayerAnchor(0,55,3000),message=>Diagnostics.Add(message));}
            Renderer Renderer(int order)
            {
                var node=new GameObject("Owned fixture renderer",typeof(MeshRenderer));node.transform.SetParent(root.transform,false);
                var shader=Shader.Find("AstralOath/Skeleton");Assert.That(shader,Is.Not.Null,"Actual project shader is required.");
                var material=new Material(shader){renderQueue=3000};materials.Add(material);
                var renderer=node.GetComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.sortingOrder=order;return renderer;
            }
            internal Renderer Add(float global=999)
            {
                var renderer=Renderer(57);var material=renderer.sharedMaterial;
                var invocation=Domain.Begin(owner,null,null);var node=Domain.AddPrimitive(invocation,0,0,global);
                Leases.Add(Register(Domain,node,renderer,m=>Ownership&&ReferenceEquals(m,material),SourceLayerBand.AtOwnerOffset(2),()=>Throw?throw new InvalidOperationException("Controlled plane provider failure"):Plane));
                return renderer;
            }
            internal void BodyUnchanged(){Assert.That(Body.sortingOrder,Is.EqualTo(55));Assert.That(Body.sharedMaterial.renderQueue,Is.EqualTo(3000));Assert.That(Body.gameObject.activeSelf,Is.True);}
            public void Dispose(){Domain.Dispose();Object.DestroyImmediate(root);foreach(var material in materials)if(material)Object.DestroyImmediate(material);}
        }
    }
}
#endif
