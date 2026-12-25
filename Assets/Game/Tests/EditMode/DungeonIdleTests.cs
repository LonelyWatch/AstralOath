using System;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonIdleTests
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static object Field(object target,string name)=>target.GetType().GetField(name,Members).GetValue(target);
        static object Call(object target,string name,params object[] args)=>target.GetType().GetMethod(name,Members).Invoke(target,args);

        [Test]
        public void EachPlayableMonsterHasTheMatchingStaticTurnPortrait()
        {
            var asset=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<BattleMonsterAssets>(
                "Assets/Game/Modules/BattleScene/Configs/BattleMonsterAssets.asset");
            var field=typeof(BattleMonsterArt).GetField("turnPortrait");
            Assert.That(field,Is.Not.Null,"An idle skeleton is not a HUD portrait.");
            var ids=Newtonsoft.Json.Linq.JObject.Parse(asset.catalog.text)["definitions"].Select(row=>(string)row["id"]);
            Assert.That(asset.entries.Select(row=>row.id),Is.EquivalentTo(ids));
            foreach(var row in asset.entries)
            {
                var sprite=(Sprite)field.GetValue(row);
                Assert.That(sprite,Is.Not.Null,row.id);
                Assert.That(sprite,Is.Not.SameAs(row.face),row.id);
                Assert.That(sprite.name,Is.EqualTo(row.face.name+"u"),row.id);
                Assert.That(sprite.rect.width,Is.GreaterThan(sprite.rect.height),row.id);
            }
        }

        [Test]
        public void OriginalBossUsesTheIdleClipThatActuallyContainsItsSourceEnvironment()
        {
            WithBoss((actor,stage,world)=>
            {
                var body=(ISkeletonPlayer)Field(actor,"player");
                Assert.That(body.CurrentAnimation,Is.EqualTo("idle"),
                    "The source b_idle_ready has zero duration and b_idle has no timeline frames; its declared idle owns four original effects.");
                Assert.That(Fires(world),Has.Length.EqualTo(2),"Both original si1/si2 soul flames must have actual native mesh geometry.");
            });
        }

        [Test]
        public void LeavingTheDeclaredIdleStopsItsEffectsAndReenteringKeepsOneEnvironment()
        {
            WithBoss((actor,stage,world)=>
            {
                // Exercise the actual existing source transition even on the old client,
                // whose default clip selection is the separate regression above.
                Call(actor,"PlaySourceClip","idle",true,0f,false);
                Assert.That(Fires(world),Has.Length.EqualTo(2));
                Call(actor,"PlaySourceClip","attacked",false,0f,false);
                Assert.That(Fires(world),Is.Empty,"An owned idle environment may not remain alive through a non-idle action.");
                Call(actor,"PlaySourceClip","idle",true,0f,false);
                for(int i=0;i<10;i++)Call(stage,"Prepare",actor,"fixture.no_graph");
                Assert.That(Fires(world),Has.Length.EqualTo(2),"Repeated preparation must not stack the same source environment.");
                Call(actor,"DisableEditorPreview");Assert.That(Fires(world),Is.Empty);
            });
        }

        [Test]
        public void AnActorKeepsTheBorrowedMaterialTemplateInItsLiveSourceIdentity()
        {
            WithBoss((actor,stage,world)=>
            {
                var asset=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<BattleMonsterAssets>("Assets/Game/Modules/BattleScene/Configs/BattleMonsterAssets.asset");
                var original=asset.entries.Single(row=>row.id=="spirit_d_b_mon1").model;
                var template=new Material(((ISkeletonPlayer)Field(actor,"player")).Root.GetComponent<MeshRenderer>().sharedMaterial);
                var keeperRoot=new GameObject("TemplateKeeper");keeperRoot.transform.SetParent(world.transform,false);
                var keeper=keeperRoot.AddComponent<BattlePreviewActor>();
                try
                {
                    Call(keeper,"ConfigureOffscreenPreview",original,"default","TemplateKeeper","fixture.keeper",null);
                    Call(keeper,"EnableEditorPreview");
                    var model=new BattleSkillPresentationAsset{source=original.source,document=original.document,atlas=original.atlas,
                        pageNames=original.pageNames,pages=original.pages,premultipliedAlpha=original.premultipliedAlpha,scale=original.scale};
                    typeof(BattleSkillPresentationAsset).GetField("materialTemplate").SetValue(model,template);
                    // Explicit edit activation uses the same release/acquire boundary as a live model swap;
                    // the keeper keeps the old source cached while the first actor changes only template.
                    Call(actor,"DisableEditorPreview");
                    Call(actor,"UseBattleModel",model,"default","BossTemplate","fixture.template",null);
                    Call(actor,"EnableEditorPreview");
                    var source=(SkeletonPlayerSource)Field(Field(actor,"sourceLease"),"Source");
                    Assert.That(source.TemplateMaterial,Is.SameAs(template),"A template change with the same body textures must create the correct distinct source.");
                    Call(actor,"DisableEditorPreview");Assert.That((bool)template,Is.True,"The actor borrows its template and must not dispose the authored asset.");
                }
                finally{Call(keeper,"DisableEditorPreview");Object.DestroyImmediate(template);}
            });
        }

        static MeshFilter[] Fires(GameObject world)=>world.GetComponentsInChildren<MeshFilter>(true)
            .Where(filter=>filter.name==NodeLabel.Format("spirit_dark_eff_idle") && filter.sharedMesh && filter.sharedMesh.vertexCount>0).ToArray();

        // id（string）为首领定义编号。返回 void，实际准备原生骨骼、待机与两个主动技能的播放依赖。
        [TestCase("spirit_f_b_tue1")]
        [TestCase("spirit_i_b_web1")]
        [TestCase("spirit_w_b_thu1")]
        [TestCase("spirit_l_b_fri1")]
        [TestCase("spirit_d_b_mon1")]
        public void BossModelAndSkillsCanPrepare(string id)
        {
            WithBoss((actor,stage,world) =>
            {
                var body = (ISkeletonPlayer)Field(actor, "player");
                Assert.That(body.CurrentAnimation, Is.EqualTo("idle"), id);
            }, id, true);
        }

        // inspect（Action<BattlePreviewActor, object, GameObject>）接收角色、演出器和场景，id（string）为怪物编号，prepareSkills（bool）决定是否预热主动技。返回 void，结束释放场景资源。
        static void WithBoss(Action<BattlePreviewActor,object,GameObject> inspect, string id="spirit_d_b_mon1", bool prepareSkills=false)
        {
            var art=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<BattleMonsterAssets>("Assets/Game/Modules/BattleScene/Configs/BattleMonsterAssets.asset");
            Assert.That(art,Is.Not.Null,"Generate the original monster source payload first.");
            var boss=art.entries.Single(row=>row.id==id);
            var world=new GameObject("DungeonIdleTest");world.SetActive(false);IDisposable stage=null;BattlePreviewActor actor=null;
            try
            {
                var actorRoot=new GameObject("OriginalBoss");actorRoot.transform.SetParent(world.transform,false);
                actor=actorRoot.AddComponent<BattlePreviewActor>();
                Call(actor,"ConfigureIdleAnimations",(object)boss.idleAnimations);
                Call(actor,"ConfigureOffscreenPreview",boss.model,boss.skin,boss.id,boss.id,null);
                Call(actor,"EnableEditorPreview");
                var type=typeof(BattlePreviewActor).Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentation",true);
                var graphs = prepareSkills ? boss.skills.Where(s=>!s.passive).Select(s=>s.graph).ToArray() : Array.Empty<TextAsset>();
                stage=(IDisposable)Activator.CreateInstance(type,world.transform,graphs,art.assets,null,null,null);
                if (prepareSkills) Assert.That(graphs.Length, Is.EqualTo(2), id);
                foreach (var graph in graphs)
                {
                    var key = (string)Newtonsoft.Json.Linq.JObject.Parse(graph.text)["id"];
                    Assert.That(key, Is.Not.Null.And.Not.Empty, id);
                    Call(stage, "Prepare", actor, key);
                }
                Call(stage,"Prepare",actor,"fixture.no_graph");inspect(actor,stage,world);
            }
            finally{if(actor)Call(actor,"DisableEditorPreview");stage?.Dispose();Object.DestroyImmediate(world);}
        }
    }
}
