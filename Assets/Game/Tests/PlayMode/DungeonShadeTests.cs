#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonShadeTests
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly int Brightness=Shader.PropertyToID("_PresentationBrightness");
        static readonly int OtherField=Shader.PropertyToID("_DungeonShadeProbe");

        [UnityTest]
        public IEnumerator CombatPhaseDimsEveryOwnedStageRendererAndRestoresTravelWithoutTouchingActors()
        {
            var catalog=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<DungeonStageCatalog>(
                "Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/DamedStageArt.asset");
            Assert.That(catalog,Is.Not.Null,"Generate the real layered Damed stage before this lifecycle regression.");
            var art=catalog.stages.Single(value=>value.id=="damed");
            var config=typeof(DungeonStageArt).GetField("combatBrightness",Members);
            Assert.That(config,Is.Not.Null,"Combat brightness is explicit project calibration, not a permanently dark original texture.");
            float previous=(float)config.GetValue(art);config.SetValue(art,.5f);
            var cameraRoot=new GameObject("DungeonShadeCamera",typeof(Camera));
            cameraRoot.GetComponent<Camera>().orthographic=true;cameraRoot.GetComponent<Camera>().orthographicSize=3.6f;
            cameraRoot.AddComponent<BattlePreviewViewport>();
            var prior=new GameObject("PriorStage");
            var actor=new GameObject("ActorShadeProbe",typeof(MeshRenderer));
            var actorRenderer=actor.GetComponent<MeshRenderer>();var actorBlock=new MaterialPropertyBlock();
            actorBlock.SetFloat(Brightness,.73f);actorRenderer.SetPropertyBlock(actorBlock);
            var type=typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonStage",true);
            IDisposable stage=null;
            try
            {
                stage=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{art,cameraRoot.GetComponent<Camera>(),prior},null);
                var root=(GameObject)type.GetProperty("Background",Members).GetValue(stage);
                var renderers=root.GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers.OfType<SpriteRenderer>().Any(),Is.True);
                Assert.That(renderers.OfType<MeshRenderer>().Any(),Is.True,"The brightness scope must also include original native Spine and CFX geometry.");
                var preserved=new MaterialPropertyBlock();renderers[0].GetPropertyBlock(preserved);
                preserved.SetFloat(OtherField,17f);renderers[0].SetPropertyBlock(preserved);
                var phase=type.GetMethod("SetCombatPhase",Members);
                Assert.That(phase,Is.Not.Null,"Target selection only dims actors; the layered stage needs its own battle-phase scope.");
                void Tick()=>type.GetMethod("Tick",Members).Invoke(stage,new object[]{.01f});
                void AssertAll(float expected)
                {
                    foreach(var renderer in renderers)
                    {
                        var block=new MaterialPropertyBlock();renderer.GetPropertyBlock(block);
                        Assert.That(block.GetFloat(Brightness),Is.EqualTo(expected).Within(.0001f),renderer.name);
                    }
                    var unchanged=new MaterialPropertyBlock();actorRenderer.GetPropertyBlock(unchanged);
                    Assert.That(unchanged.GetFloat(Brightness),Is.EqualTo(.73f).Within(.0001f),"Actor target shading has separate ownership.");
                }
                phase.Invoke(stage,new object[]{false});Tick();AssertAll(1f);
                phase.Invoke(stage,new object[]{true});Tick();
                float dim=QualitySettings.activeColorSpace==ColorSpace.Linear?Mathf.GammaToLinearSpace(.5f):.5f;
                AssertAll(dim);
                type.GetMethod("SetPaused",Members).Invoke(stage,new object[]{true});AssertAll(dim);
                type.GetMethod("SetPaused",Members).Invoke(stage,new object[]{false});AssertAll(dim);
                phase.Invoke(stage,new object[]{false});Tick();AssertAll(1f);
                var after=new MaterialPropertyBlock();renderers[0].GetPropertyBlock(after);
                Assert.That(after.GetFloat(OtherField),Is.EqualTo(17f),"Keep unrelated renderer properties when writing the stage brightness field.");
                phase.Invoke(stage,new object[]{true});Tick();stage.Dispose();stage=null;
                Assert.That(prior.activeSelf,Is.True);
                Assert.That(root.activeSelf,Is.False);
                foreach(var renderer in renderers)
                {
                    var block=new MaterialPropertyBlock();renderer.GetPropertyBlock(block);
                    Assert.That(block.GetFloat(Brightness),Is.EqualTo(1f).Within(.0001f),"Dispose restores the owned presentation field before deferred scene destruction.");
                }
            }
            finally
            {
                stage?.Dispose();config.SetValue(art,previous);
                Object.Destroy(cameraRoot);Object.Destroy(prior);Object.Destroy(actor);
            }
            yield return null;
        }
    }
}
#endif
