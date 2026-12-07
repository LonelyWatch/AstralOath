#if UNITY_INCLUDE_TESTS
using System;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core.Rendering;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SourceGlobalPlaneMixedStageTests
    {
        [TestCase(-1f)]
        [TestCase(0f)]
        public void BackgroundDarkDoesNotInvalidateIndependentPositiveGlobalPlane(float backgroundGlobal)
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var root=new GameObject("Mixed source DARK controls");
            var camera=root.AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.orthographicSize=5;
            var stage=new BattleCinematicStage(camera,null,null);
            Material material=null;
            try
            {
                typeof(BattleCinematicStage).GetField("running",flags).SetValue(stage,true);
                var add=typeof(BattleCinematicStage).GetMethod("AddLayer",flags);
                foreach(float global in new[]{backgroundGlobal,900f})
                {
                    var layer=add.Invoke(stage,new object[]{"Mixed source DARK",global>0f?91:-20,"CharacterLabUnlit",null});
                    layer.GetType().GetField("Node").SetValue(layer,new JObject{{"etty","DARK"},{"globalZ",global},{"color","0,0,0,255"}});
                }
                var node=new GameObject("Owned tail",typeof(MeshRenderer));node.transform.SetParent(root.transform,false);
                var shader=Shader.Find("AstralOath/Skeleton");Assert.That(shader,Is.Not.Null);
                material=new Material(shader){renderQueue=3000};var effect=node.GetComponent<MeshRenderer>();effect.sharedMaterial=material;effect.sortingOrder=57;
                var resolve=typeof(BattleCinematicStage).GetMethod("ResolveSourceGlobalPlane",flags);
                SourceLayerAnchor? anchor=null;
                if(resolve!=null)
                {
                    try{anchor=(SourceLayerAnchor?)resolve.Invoke(stage,new object[]{999f,effect,new Func<Material,bool>(value=>ReferenceEquals(value,material))});}
                    catch(TargetInvocationException error)when(error.InnerException!=null){throw error.InnerException;}
                }
                Assert.That(anchor.HasValue,Is.True,"A behind-body DARK must not invalidate the separate positive-global DARK bridge.");
                Assert.That(anchor.Value.Order,Is.EqualTo(91));Assert.That(anchor.Value.Queue,Is.EqualTo(3000));
            }
            finally
            {
                typeof(BattleCinematicStage).GetField("running",flags).SetValue(stage,false);stage.Dispose();
                Object.DestroyImmediate(root);if(material)Object.DestroyImmediate(material);
            }
        }
    }
}
#endif
