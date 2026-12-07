#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Core.Rendering;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Tests
{
    // Adapter contracts. Source consumers and actual URP pixels are separate suites.
    public sealed class SourceLayerOrderTests
    {
        [Test] public void ExistingCfxWrapperRetainsItsFourteenParameterReflectionContract()
        {
            var type=Type.GetType("AstralOath.Client.BattleScene.BattleSkillPresentation, AstralOath.Client.BattleScene",true);
            Assert.That(type.GetMethod("Cfx",BindingFlags.Instance|BindingFlags.NonPublic).GetParameters().Length,Is.EqualTo(14));
        }
        [TestCase("2.1.25")][TestCase("3.8.99")]
        public void ActualSkeletonOwnerRecognizesOnlyItsRuntimeMaterials(string version)
        {
            var root=new GameObject("Real material ownership test");
            var texture=new Texture2D(16,16);var pages=new Dictionary<string,Texture2D>{{"page.png",texture}};
            const string atlas="page.png\nsize: 16,16\nformat: RGBA8888\nfilter: Linear,Linear\nrepeat: none\nquad\n  rotate: false\n  xy: 0, 0\n  size: 16, 16\n  orig: 16, 16\n  offset: 0, 0\n  index: -1\n";
            var attachment=new JObject{["body"]=new JObject{["quad"]=new JObject{["type"]="region",["width"]=2,["height"]=2}}};
            JToken skins=version.StartsWith("2.",StringComparison.Ordinal)?new JObject{["default"]=attachment}:
                new JArray(new JObject{["name"]="default",["attachments"]=attachment});
            var json=new JObject{["skeleton"]=new JObject{["hash"]="source-layer-material-ownership",["spine"]=version},["bones"]=new JArray(new JObject{["name"]="root"}),
                ["slots"]=new JArray(new JObject{["name"]="body",["bone"]="root",["attachment"]="quad"}),
                ["skins"]=skins,["animations"]=new JObject{["idle"]=new JObject{["bones"]=new JObject{["root"]=new JObject{["translate"]=new JArray(new JObject{["time"]=0},new JObject{["time"]=1})}}}}};
            ISkeletonPlayer first=null,second=null;
            try
            {
                var data=new SkeletonPlayerSource(json.ToString(),atlas,pages,true,1f);
                first=new SkeletonPlayerFactory().Create(data,root.transform);second=new SkeletonPlayerFactory().Create(data,root.transform);
                first.Play("idle",true);second.Play("idle",true);first.Tick(0);second.Tick(0);
                var own=(ISkeletonMaterialOwner)first;var ownMaterials=first.Root.GetComponent<Renderer>().sharedMaterials;
                var borrowed=second.Root.GetComponent<Renderer>().sharedMaterials;
                Assert.That(ownMaterials,Is.Not.Empty);Assert.That(borrowed,Is.Not.Empty);
                Assert.That(ownMaterials.All(own.OwnsMaterial),Is.True);Assert.That(borrowed.Any(own.OwnsMaterial),Is.False);
                first.Dispose();first=null;
                Assert.That(ownMaterials.Any(own.OwnsMaterial),Is.False);
                Assert.That(second.Root.activeSelf,Is.True,"Ownership query must not acquire or dispose the other player.");
            }
            finally{first?.Dispose();second?.Dispose();Object.DestroyImmediate(root);Object.DestroyImmediate(texture);}
        }
        [Test] public void MissingNodeContextLetsNegativePrimitivePrecedeBody()
        {
            using(var f=new Fixture())
            {
                var call=f.Call();var rear=f.Add(call,-30);var fore=f.Add(call,1);
                Assert.That(rear.sortingOrder,Is.EqualTo(100));Assert.That(Q(rear),Is.LessThan(3000));
                Assert.That(Q(fore),Is.GreaterThan(3000));f.BodyUnchanged();
            }
        }
        [Test] public void NegativeInvocationKeepsPositiveInternalChildBeforeBody()
        {
            using(var f=new Fixture())
            {
                var call=f.Call(-1);var rear=f.Add(call,-2);var front=f.Add(call,5);
                Assert.That(Q(rear),Is.LessThan(Q(front)));Assert.That(Q(front),Is.LessThan(3000));
            }
        }
        [Test] public void NestedAttachTraversesNegativeChildrenBeforeParentBeforePositiveChildren()
        {
            using(var f=new Fixture())
            {
                var call=f.Call(-1);var parent=f.Node(call,0);var behind=f.Node(call,-2);var front=f.Node(call,5);
                f.Domain.Attach(behind,parent);f.Domain.Attach(front,parent);
                var p=f.Register(parent);var b=f.Register(behind);var a=f.Register(front);
                Assert.That(Q(b),Is.LessThan(Q(p)));Assert.That(Q(p),Is.LessThan(Q(a)));Assert.That(Q(a),Is.LessThan(3000));
            }
        }
        [Test] public void ExplicitGlobalDoesNotAddInvocationLocalValues()
        {
            using(var f=new Fixture())
            {
                var first=f.Add(f.Call(500),-500,1);var second=f.Add(f.Call(-500),500,2);
                Assert.That(first.sortingOrder,Is.EqualTo(102));Assert.That(second.sortingOrder,Is.EqualTo(102));
                Assert.That(Q(first),Is.LessThan(Q(second)));
            }
        }
        [Test] public void EqualGlobalAndLocalUsesStableInvocationArrival()
        {
            using(var f=new Fixture())
            {
                var first=f.Add(f.Call(0),0,1);var second=f.Add(f.Call(0),0,1);
                int firstQueue=Q(first),secondQueue=Q(second);
                for(int i=0;i<4;i++)f.Domain.Refresh();
                Assert.That(firstQueue,Is.LessThan(secondQueue));Assert.That(Q(first),Is.EqualTo(firstQueue));Assert.That(Q(second),Is.EqualTo(secondQueue));
            }
        }
        [Test] public void OwnerRefreshFollowsExternalOrderAndQueueWithoutWritingBody()
        {
            using(var f=new Fixture())
            {
                var rear=f.Add(f.Call(),-1);var global=f.Add(f.Call(),0,1);
                f.Body.sortingOrder=400;f.Body.sharedMaterial.renderQueue=3100;f.Domain.Refresh();
                Assert.That(rear.sortingOrder,Is.EqualTo(400));Assert.That(Q(rear),Is.LessThan(3100));
                Assert.That(global.sortingOrder,Is.EqualTo(402));Assert.That(Q(global),Is.GreaterThan(3100));
                Assert.That(f.Body.sortingOrder,Is.EqualTo(400));Assert.That(Q(f.Body),Is.EqualTo(3100));
            }
        }
        [Test] public void OwnerRefreshDetectsReplacementBodyRenderer()
        {
            using(var f=new Fixture())
            {
                var rear=f.Add(f.Call(),-1);var previous=f.Body;
                f.Body=f.Renderer(700);f.Body.sharedMaterial.renderQueue=3200;f.Domain.Refresh();
                Assert.That(rear.sortingOrder,Is.EqualTo(700));Assert.That(Q(rear),Is.EqualTo(3199));
                Assert.That(previous.sortingOrder,Is.EqualTo(100));Assert.That(Q(previous),Is.EqualTo(3000));
            }
        }
        [Test] public void RetiringBodyKeepsItsLastCapturedBandForSurvivingTail()
        {
            using(var f=new Fixture())
            {
                var r=f.Add(f.Call(),-1);f.Body.sortingOrder=450;f.Body.sharedMaterial.renderQueue=3100;f.Domain.Refresh();
                f.Body=null;f.Domain.Refresh();
                Assert.That(r.sortingOrder,Is.EqualTo(450));Assert.That(Q(r),Is.EqualTo(3099));
            }
        }
        [Test] public void BorrowedMaterialRejectsAndRollsBackWholeLocalBand()
        {
            using(var f=new Fixture())
            {
                var call=f.Call();var owned=f.Add(call,-1);var borrowed=f.Renderer(102);
                f.Domain.RegisterOwned(f.Node(call,1),borrowed,m=>false,SourceLayerBand.AtOwnerOffset(2));
                Assert.That(Q(owned),Is.EqualTo(3000));Assert.That(owned.sortingOrder,Is.EqualTo(102));
                Assert.That(Q(borrowed),Is.EqualTo(3000));Assert.That(f.Diagnostics,Is.Not.Empty);f.BodyUnchanged();
            }
        }
        [Test] public void BodyRendererIsRejectedEvenWhenPredicateClaimsOwnership()
        {
            using(var f=new Fixture())
            {
                f.Domain.RegisterOwned(f.Node(f.Call(),-1),f.Body,m=>true,SourceLayerBand.AtOwnerOffset(0));
                f.Domain.Refresh();f.BodyUnchanged();Assert.That(f.Diagnostics.Any(x=>x.Contains("Borrowed body")),Is.True);
            }
        }
        [Test] public void MaterialAliasedToBodyIsRejectedEvenOnAnotherRenderer()
        {
            using(var f=new Fixture())
            {
                var other=f.Renderer(102);other.sharedMaterial=f.Body.sharedMaterial;
                f.Domain.RegisterOwned(f.Node(f.Call(),-1),other,m=>true,SourceLayerBand.AtOwnerOffset(2));
                f.Domain.Refresh();f.BodyUnchanged();Assert.That(other.sortingOrder,Is.EqualTo(102));Assert.That(f.Diagnostics,Is.Not.Empty);
            }
        }
        [Test] public void SharedOwnedMaterialConflictRollsBackBothEntries()
        {
            using(var f=new Fixture())
            {
                var call=f.Call();var a=f.Renderer(102);var b=f.Renderer(102);b.sharedMaterial=a.sharedMaterial;
                f.Domain.RegisterOwned(f.Node(call,-1),a,m=>ReferenceEquals(m,a.sharedMaterial),SourceLayerBand.AtOwnerOffset(2));
                f.Domain.RegisterOwned(f.Node(call,1),b,m=>ReferenceEquals(m,b.sharedMaterial),SourceLayerBand.AtOwnerOffset(2));
                Assert.That(Q(a),Is.EqualTo(3000));Assert.That(Q(b),Is.EqualTo(3000));
                Assert.That(a.sortingOrder,Is.EqualTo(102));Assert.That(b.sortingOrder,Is.EqualTo(102));
            }
        }
        [Test] public void LateMaterialPageIsOwnedAndRestoredWhenRendererReplacesIt()
        {
            using(var f=new Fixture())
            {
                var call=f.Call();var node=f.Node(call,-1);var r=f.Renderer(102);var old=r.sharedMaterial;
                var known=new HashSet<Material>{old};var lease=f.Domain.RegisterOwned(node,r,known.Contains,SourceLayerBand.AtOwnerOffset(2));
                var replacement=f.Material();known.Add(replacement);r.sharedMaterial=replacement;f.Domain.Refresh();
                Assert.That(old.renderQueue,Is.EqualTo(3000));Assert.That(replacement.renderQueue,Is.EqualTo(2999));
                lease.Dispose();Assert.That(replacement.renderQueue,Is.EqualTo(3000));Assert.That(r.sortingOrder,Is.EqualTo(102));
            }
        }
        [Test] public void EmptyLogicalRigPreservesItsSubtreeAndJoinsWhenRealMaterialArrives()
        {
            using(var f=new Fixture())
            {
                var mesh=new Mesh();
                try
                {
                    var call=f.Call();var rig=f.Renderer(102);var material=rig.sharedMaterial;
                    rig.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;rig.sharedMaterials=Array.Empty<Material>();
                    f.Domain.RegisterOwned(f.Node(call,-2),rig,m=>ReferenceEquals(m,material),SourceLayerBand.AtOwnerOffset(2));
                    var visible=f.Add(call,-1);
                    Assert.That(rig.sortingOrder,Is.EqualTo(102),"Do not write a verified empty source rig's renderer.");
                    Assert.That(visible.sortingOrder,Is.EqualTo(100));Assert.That(Q(visible),Is.EqualTo(2999));
                    mesh.vertices=new[]{Vector3.zero,Vector3.right,Vector3.up};mesh.triangles=new[]{0,1,2};
                    rig.sharedMaterial=material;f.Domain.Refresh();
                    Assert.That(rig.sortingOrder,Is.EqualTo(100));Assert.That(Q(rig),Is.EqualTo(2998));
                    Assert.That(Q(visible),Is.EqualTo(2999));Assert.That(f.Diagnostics,Is.Empty);f.BodyUnchanged();
                }
                finally{Object.DestroyImmediate(mesh);}
            }
        }
        [Test] public void NonemptyMeshWithNoMaterialRemainsUnsafeAndRollsBackWholeBand()
        {
            using(var f=new Fixture())
            {
                var mesh=new Mesh();
                try
                {
                    var call=f.Call();var visible=f.Add(call,-1);var unsafeRenderer=f.Renderer(102);
                    mesh.vertices=new[]{Vector3.zero,Vector3.right,Vector3.up};mesh.triangles=new[]{0,1,2};
                    unsafeRenderer.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;unsafeRenderer.sharedMaterials=Array.Empty<Material>();
                    f.Domain.RegisterOwned(f.Node(call,1),unsafeRenderer,m=>false,SourceLayerBand.AtOwnerOffset(2));
                    Assert.That(visible.sortingOrder,Is.EqualTo(102));Assert.That(Q(visible),Is.EqualTo(3000));
                    Assert.That(unsafeRenderer.sortingOrder,Is.EqualTo(102));Assert.That(f.Diagnostics,Is.Not.Empty);f.BodyUnchanged();
                }
                finally{Object.DestroyImmediate(mesh);}
            }
        }
        [Test] public void QueueCapacityFailureRestoresEntireBandInsteadOfPartialOrdering()
        {
            using(var f=new Fixture())
            {
                f.Body.sharedMaterial.renderQueue=2502;
                var call=f.Call();var first=f.Add(call,-2);var second=f.Add(call,-1);var last=f.Add(call,1);
                Assert.That(new[]{first,second,last}.All(r=>r.sortingOrder==102&&Q(r)==3000),Is.True);
                Assert.That(f.Diagnostics.Any(x=>x.Contains("capacity")),Is.True);
            }
        }
        [Test] public void InvocationRetirementRestoresMaterialsAndNeverDisposesBorrowedBody()
        {
            using(var f=new Fixture())
            {
                var call=f.Call();var r=f.Add(call,-1);call.Dispose();call.Dispose();f.Domain.Refresh();
                Assert.That(Q(r),Is.EqualTo(3000));Assert.That(r.sortingOrder,Is.EqualTo(102));
                Assert.That(f.Body.gameObject.activeSelf,Is.True);f.BodyUnchanged();
            }
        }
        [Test] public void UnverifiedInvocationGlobalRetainsLegacyAndDiagnoses()
        {
            using(var f=new Fixture())
            {
                var r=f.Add(f.Call(0,2),-30);
                Assert.That(r.sortingOrder,Is.EqualTo(102));Assert.That(Q(r),Is.EqualTo(3000));
                Assert.That(f.Diagnostics.Any(x=>x.Contains("Invocation globalZ")),Is.True);
            }
        }
        [Test] public void PersistentMaterialIsNeverMutated()
        {
            string path=AssetDatabase.GenerateUniqueAssetPath("Assets/SourceLayerOrderPersistentTest.mat");
            try
            {
                using(var f=new Fixture())
                {
                    var material=f.Material();AssetDatabase.CreateAsset(material,path);
                    var r=f.Renderer(102);r.sharedMaterial=material;
                    f.Domain.RegisterOwned(f.Node(f.Call(),-1),r,m=>true,SourceLayerBand.AtOwnerOffset(2));
                    Assert.That(material.renderQueue,Is.EqualTo(3000));Assert.That(r.sortingOrder,Is.EqualTo(102));
                    Assert.That(f.Diagnostics,Is.Not.Empty);
                }
            }
            finally{AssetDatabase.DeleteAsset(path);}
        }
        static int Q(Renderer renderer)=>renderer.sharedMaterial.renderQueue;
        sealed class Fixture:IDisposable
        {
            internal readonly SourceLayerOrder Domain=new SourceLayerOrder();
            internal readonly List<string> Diagnostics=new List<string>();
            internal Renderer Body;
            readonly object key=new object();readonly GameObject root=new GameObject("Source layer lease test");
            readonly List<Material> materials=new List<Material>();int index;
            internal Fixture(){Body=Renderer(100);}
            internal Material Material()
            {
                var shader=Resources.Load<Shader>("CharacterLabUnlit");Assert.That(shader,Is.Not.Null);
                var value=new Material(shader){renderQueue=3000};materials.Add(value);return value;
            }
            internal Renderer Renderer(int order)
            {
                var child=new GameObject("Owned renderer");child.transform.SetParent(root.transform,false);
                var value=child.AddComponent<MeshRenderer>();value.sortingOrder=order;value.sharedMaterial=Material();return value;
            }
            internal SourceLayerOrder.Invocation Call(float? z=null,float? global=null)=>Domain.Begin(Domain.CreateOwner(key,()=>Body,new SourceLayerAnchor(0,100,3000),Diagnostics.Add),z,global);
            internal SourceLayerOrder.Node Node(SourceLayerOrder.Invocation call,float z,float? global=null)=>Domain.AddPrimitive(call,index++,z,global);
            internal Renderer Register(SourceLayerOrder.Node node)
            {
                var value=Renderer(102);var owned=value.sharedMaterial;
                Domain.RegisterOwned(node,value,m=>ReferenceEquals(m,owned),SourceLayerBand.AtOwnerOffset(2));return value;
            }
            internal Renderer Add(SourceLayerOrder.Invocation call,float z,float? global=null)=>Register(Node(call,z,global));
            internal void BodyUnchanged(){Assert.That(Body.sortingOrder,Is.EqualTo(100));Assert.That(Q(Body),Is.EqualTo(3000));}
            public void Dispose()
            {
                Domain.Dispose();Object.DestroyImmediate(root);
                foreach(var m in materials)if(m&&!EditorUtility.IsPersistent(m))Object.DestroyImmediate(m);
            }
        }
    }
}
#endif
