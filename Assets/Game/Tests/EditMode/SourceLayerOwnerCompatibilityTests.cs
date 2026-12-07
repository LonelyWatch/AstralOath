#if UNITY_EDITOR
using System;
using AstralOath.Client.Core.Rendering;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace AstralOath.Tests
{
    public sealed class SourceLayerOwnerCompatibilityTests
    {
        [Test] public void MissingBodyDoesNotConvertAnIncompatibleAnchorIntoVerifiedLocalOrdering()
        {
            var root=new GameObject("Source layer missing incompatible body test");
            var shader=Resources.Load<Shader>("CharacterLabUnlit");Assert.That(shader,Is.Not.Null);
            var first=new Material(shader){renderQueue=3000};var second=new Material(shader){renderQueue=3100};
            var effectMaterial=new Material(shader){renderQueue=3000};
            var originalBody=new GameObject("Incompatible borrowed body").AddComponent<MeshRenderer>();originalBody.transform.SetParent(root.transform,false);
            var effect=new GameObject("Owned surviving effect").AddComponent<MeshRenderer>();effect.transform.SetParent(root.transform,false);
            originalBody.sharedMaterials=new[]{first,second};originalBody.sortingOrder=100;
            effect.sharedMaterial=effectMaterial;effect.sortingOrder=102;
            Renderer providerBody=originalBody;var domain=new SourceLayerOrder();
            try
            {
                var owner=domain.CreateOwner(originalBody,()=>providerBody,new SourceLayerAnchor(0,100,3000),message=>{});
                var call=domain.Begin(owner,null,null);var node=domain.AddPrimitive(call,0,-1,null);
                domain.RegisterOwned(node,effect,material=>ReferenceEquals(material,effectMaterial),SourceLayerBand.AtOwnerOffset(2));
                Assert.That(effect.sortingOrder,Is.EqualTo(102),"Fixture must first retain the legacy order because its body has incompatible queues.");
                Assert.That(effectMaterial.renderQueue,Is.EqualTo(3000));
                providerBody=null;
                domain.Refresh();
                Assert.That(effect.sortingOrder,Is.EqualTo(102),"A missing body supplies no new evidence that its previously incompatible anchor became valid.");
                Assert.That(effectMaterial.renderQueue,Is.EqualTo(3000),"Surviving tail must keep its legacy queue until a new compatible body is actually observed.");
                Assert.That(first.renderQueue,Is.EqualTo(3000));Assert.That(second.renderQueue,Is.EqualTo(3100));
            }
            finally
            {
                domain.Dispose();Object.DestroyImmediate(root);Object.DestroyImmediate(first);Object.DestroyImmediate(second);Object.DestroyImmediate(effectMaterial);
            }
        }
    }
}
#endif
