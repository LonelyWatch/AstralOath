#if UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core.Rendering;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Resolver policy controls. The separate full-scene tail test supplies visual evidence.
    public sealed class SourceGlobalPlaneStageTests
    {
        [Test] public void InactiveStageDoesNotPublishAPlane()
        { using(var f=new Fixture()){f.Dark(900);f.Running(false);Assert.That(f.Resolve(999),Is.Null);} }
        [Test] public void StageWithoutDarkHasNoExternalPlane()
        { using(var f=new Fixture())Assert.That(f.Resolve(999),Is.Null); }
        [Test] public void SingleOwnedDarkPublishesItsActualAnchor()
        { using(var f=new Fixture()){var dark=f.Dark(900);dark.sortingOrder=93;dark.sharedMaterial.renderQueue=3100;var p=f.Resolve(999);Assert.That(p.HasValue,Is.True);Assert.That(p.Value.Order,Is.EqualTo(93));Assert.That(p.Value.Queue,Is.EqualTo(3100));} }
        [Test] public void LowerPrimitiveKeepsLegacyWithoutPromotion()
        { using(var f=new Fixture()){f.Dark(900);Assert.That(f.Resolve(899),Is.Null);} }
        [Test] public void EqualSourceGlobalIsRejected()
        { using(var f=new Fixture()){f.Dark(900);Assert.Throws<InvalidOperationException>(()=>f.Resolve(900));} }
        [Test] public void BetweenTwoPlanesIsNotGuessed()
        { using(var f=new Fixture()){f.Dark(900);f.Dark(1000);Assert.Throws<InvalidOperationException>(()=>f.Resolve(999));} }
        [Test] public void TwoPlanesWithSamePhysicalAnchorRemainCompatible()
        { using(var f=new Fixture()){f.Dark(800);f.Dark(900);Assert.That(f.Resolve(999).HasValue,Is.True);} }
        [Test] public void TwoDifferentPhysicalAnchorsAreRejected()
        { using(var f=new Fixture()){f.Dark(800);f.Dark(900).sortingOrder=92;Assert.Throws<InvalidOperationException>(()=>f.Resolve(999));} }
        [Test] public void BorrowedEffectMaterialIsRejected()
        { using(var f=new Fixture()){f.Dark(900);Assert.Throws<InvalidOperationException>(()=>f.Resolve(999,false));} }
        [Test] public void BorrowedPlaneMaterialIsRejected()
        { using(var f=new Fixture()){f.Dark(900).sharedMaterial=f.Effect.sharedMaterial;Assert.Throws<InvalidOperationException>(()=>f.Resolve(999));} }
        [Test] public void UnsupportedPlaneShaderIsRejected()
        { using(var f=new Fixture()){f.Dark(900).sharedMaterial.shader=Shader.Find("AstralOath/Skeleton");Assert.Throws<InvalidOperationException>(()=>f.Resolve(999));} }
        [Test] public void PlaneQueueOutsideTransparentRangeIsRejected()
        { using(var f=new Fixture()){f.Dark(900).sharedMaterial.renderQueue=2000;Assert.Throws<InvalidOperationException>(()=>f.Resolve(999));} }
        [Test] public void EndedStageRetiresTheActualOwnedPlane()
        { using(var f=new Fixture()){f.Dark(900);bool active=f.Resolve(999).HasValue;f.End();Assert.That(f.Resolve(999),Is.Null);Assert.That(active,Is.True);} }
        [Test] public void InactivePlaneIsNotPublished()
        { using(var f=new Fixture()){f.Dark(900).gameObject.SetActive(false);Assert.That(f.Resolve(999),Is.Null);} }

        sealed class Fixture:IDisposable
        {
            const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
            readonly GameObject root=new GameObject("Source plane policy controls");
            readonly BattleCinematicStage stage;
            readonly List<Material> ownMaterials=new List<Material>();
            internal readonly Renderer Effect;
            internal Fixture()
            {
                var camera=root.AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.orthographicSize=5;
                stage=new BattleCinematicStage(camera,null,null);Running(true);
                var effect=new GameObject("Owned source-global effect",typeof(MeshRenderer));effect.transform.SetParent(root.transform,false);
                var shader=Shader.Find("AstralOath/Skeleton");Assert.That(shader,Is.Not.Null);
                var material=new Material(shader){renderQueue=3000};ownMaterials.Add(material);
                Effect=effect.GetComponent<MeshRenderer>();Effect.sharedMaterial=material;Effect.sortingOrder=57;
            }
            internal void Running(bool value)=>typeof(BattleCinematicStage).GetField("running",Private).SetValue(stage,value);
            internal Renderer Dark(float sourceGlobal)
            {
                // Exercise the real stage layer factory/owned material. No test-authored plane renderer.
                var layer=typeof(BattleCinematicStage).GetMethod("AddLayer",Private).Invoke(stage,new object[]{"Policy DARK",91,"CharacterLabUnlit",null});
                layer.GetType().GetField("Node").SetValue(layer,new JObject{{"etty","DARK"},{"globalZ",sourceGlobal},{"color","0,0,0,255"}});
                var gameObject=(GameObject)layer.GetType().GetField("Root").GetValue(layer);
                return gameObject.GetComponent<MeshRenderer>();
            }
            internal SourceLayerAnchor? Resolve(float global,bool owns=true)
            {
                var method=typeof(BattleCinematicStage).GetMethod("ResolveSourceGlobalPlane",Private);
                // Old production exposes no external plane: null is its real unbridged behavior.
                if(method==null)return null;
                try{return (SourceLayerAnchor?)method.Invoke(stage,new object[]{global,Effect,new Func<Material,bool>(material=>owns&&ReferenceEquals(material,Effect.sharedMaterial))});}
                catch(TargetInvocationException error)when(error.InnerException!=null){throw error.InnerException;}
            }
            internal void End(){Running(false);stage.Reset();}
            public void Dispose(){End();Object.DestroyImmediate(root);foreach(var material in ownMaterials)if(material)Object.DestroyImmediate(material);}
        }
    }
}
#endif
