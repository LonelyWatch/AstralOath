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

        // string skill 为源技能，int guid 为遮幕编号，float z 为源全局层，string color 为原始颜色。返回 void，验证仅已核对的同层关系保留原层。
        [TestCase("c_tywin_m_skill_03",28,1f,"255,255,255,255")]
        [TestCase("c_roenna_skill_03",18,1f,"255,255,255,255")]
        [TestCase("c_violetto_m_skill_03",24,1f,"0,0,0,255")]
        [TestCase("c_violetto_m_skill_03",38,1f,"255,255,255,255")]
        [TestCase("c_celine_skill_03",29,1f,"255,255,255,255")]
        [TestCase("c_politis_skill_03",12,1f,"255,255,255,255")]
        [TestCase("c_celine_skill_02",32,1f,"255,255,255,255")]
        [TestCase("c_bellona_a01_skill_03",29,999f,"0,0,0,255")]
        public void KnownClosingCutOnlyCoversItsOwnEqualDepth(string skill,int guid,float z,string color)
        {
            using var f = new Fixture();
            var expected = f.Dark(z,guid,color);
            Assert.That(f.Resolve(z,skill:skill),Is.Null);
            Assert.Throws<InvalidOperationException>(()=>f.Resolve(z,skill:"unknown"));
            Assert.That(f.Resolve(z+1,skill:skill).HasValue,Is.True);
            f.Dark(z,guid+100,color);
            Assert.Throws<InvalidOperationException>(()=>f.Resolve(z,skill:skill));
            expected.gameObject.SetActive(false);
            Assert.Throws<InvalidOperationException>(()=>f.Resolve(z,skill:skill));
        }

        // float z 为全局层，int local 为局部层，string color 为幕色。返回 void，验证编号相同但源语义变化时仍触发诊断。
        [TestCase(1f,0,"255,255,255,255")]
        [TestCase(1f,-1,"0,0,0,255")]
        [TestCase(2f,-1,"255,255,255,255")]
        public void ChangedTywinCutCannotBorrowTheKnownMapping(float z,int local,string color)
        {
            using var f = new Fixture();
            f.Dark(z,28,color,local);
            Assert.Throws<InvalidOperationException>(()=>f.Resolve(z,skill:"c_tywin_m_skill_03"));
        }

        // 无参数，返回 void。检查苏琳的双层转场只接受原粒子深度，黑幕退场后恢复红幕上方的有序投影。
        [Test]
        public void SurinFinalKeepsItsBandOnlyInsideTheKnownCurtainPair()
        {
            const string skill = "c_surin_m_skill_03";
            using var f = new Fixture();
            var black = f.Dark(999,27);
            f.Dark(800,47,"209,56,0,255");
            Assert.That(f.Resolve(900,skill:skill),Is.Null);
            Assert.Throws<InvalidOperationException>(()=>f.Resolve(901,skill:skill));
            Assert.Throws<InvalidOperationException>(()=>f.Resolve(900,skill:"unknown"));
            var extra = f.Dark(850,60);
            Assert.Throws<InvalidOperationException>(()=>f.Resolve(900,skill:skill));
            extra.gameObject.SetActive(false);
            black.gameObject.SetActive(false);
            Assert.That(f.Resolve(900,skill:skill).HasValue,Is.True);
        }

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
            // float sourceGlobal、int guid、string color、int local 为遮幕全局层、源编号、颜色和局部层。返回 Renderer，对应舞台创建的独立遮幕。
            internal Renderer Dark(float sourceGlobal,int guid=0,string color="0,0,0,255",int local=-1)
            {
                // Exercise the real stage layer factory/owned material. No test-authored plane renderer.
                var layer=typeof(BattleCinematicStage).GetMethod("AddLayer",Private).Invoke(stage,new object[]{"Policy DARK",91,"CharacterLabUnlit",null});
                layer.GetType().GetField("Node").SetValue(layer,new JObject{{"etty","DARK"},{"guid",guid},{"globalZ",sourceGlobal},{"localZ",local},{"color",color}});
                var gameObject=(GameObject)layer.GetType().GetField("Root").GetValue(layer);
                return gameObject.GetComponent<MeshRenderer>();
            }
            // float global 为特效源层，bool owns 为材质所有权，string skill 为可选技能名。返回 SourceLayerAnchor?，空值表示保留原层。
            internal SourceLayerAnchor? Resolve(float global,bool owns=true,string skill=null)
            {
                var method=typeof(BattleCinematicStage).GetMethod(skill==null?"ResolveSourceGlobalPlane":"ResolveEffectPlane",Private);
                Func<Material,bool> owner=material=>owns&&ReferenceEquals(material,Effect.sharedMaterial);
                try{return (SourceLayerAnchor?)method.Invoke(stage,skill==null?new object[]{global,Effect,owner}:new object[]{global,Effect,owner,skill});}
                catch(TargetInvocationException error)when(error.InnerException!=null){throw error.InnerException;}
            }
            internal void End(){Running(false);stage.Reset();}
            public void Dispose(){End();Object.DestroyImmediate(root);foreach(var material in ownMaterials)if(material)Object.DestroyImmediate(material);}
        }
    }
}
#endif
