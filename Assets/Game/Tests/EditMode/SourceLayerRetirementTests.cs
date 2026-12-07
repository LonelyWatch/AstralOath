#if UNITY_EDITOR
using System;
using AstralOath.Client.Core.Rendering;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace AstralOath.Tests
{
    public sealed class SourceLayerRetirementTests
    {
        [Test] public void ImmediateRetirementRechecksMaterialNewlyBorrowedByBody()
        {
            var root=new GameObject("Source layer retirement owner refresh");
            var shader=Resources.Load<Shader>("CharacterLabUnlit");Assert.That(shader,Is.Not.Null);
            var bodyMaterial=new Material(shader){renderQueue=3000};
            var effectMaterial=new Material(shader){renderQueue=3000};
            var body=new GameObject("Borrowed body").AddComponent<MeshRenderer>();body.transform.SetParent(root.transform,false);
            var effect=new GameObject("Owned effect").AddComponent<MeshRenderer>();effect.transform.SetParent(root.transform,false);
            body.sharedMaterial=bodyMaterial;body.sortingOrder=100;effect.sharedMaterial=effectMaterial;effect.sortingOrder=102;
            var domain=new SourceLayerOrder();
            try
            {
                var owner=domain.CreateOwner(body,()=>body,new SourceLayerAnchor(0,100,3000),message=>{});
                var call=domain.Begin(owner,null,null);var node=domain.AddPrimitive(call,0,-1,null);
                var lease=domain.RegisterOwned(node,effect,material=>ReferenceEquals(material,effectMaterial),SourceLayerBand.AtOwnerOffset(2));
                Assert.That(effectMaterial.renderQueue,Is.EqualTo(2999),"Fixture must actually apply a layer before its ownership transition.");
                // No Refresh occurs between the external owner change and release.
                // This deliberately tests immediate cleanup rather than normal frame refresh.
                body.sharedMaterial=effectMaterial;
                int borrowedQueue=body.sharedMaterial.renderQueue;
                lease.Dispose();
                Assert.That(body.sharedMaterial.renderQueue,Is.EqualTo(borrowedQueue),"Retirement must recheck the borrowed body before restoring a formerly owned material.");
                Assert.That(body.sortingOrder,Is.EqualTo(100));
            }
            finally
            {
                domain.Dispose();Object.DestroyImmediate(root);Object.DestroyImmediate(bodyMaterial);Object.DestroyImmediate(effectMaterial);
            }
        }
    }
}
#endif
