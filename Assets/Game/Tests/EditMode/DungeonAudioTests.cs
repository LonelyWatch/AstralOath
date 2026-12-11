#if UNITY_EDITOR
using System;
using System.Reflection;
using AstralOath.Shared.Battle;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Skeletons;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonAudioTests
    {
        [Test]
        public void WarningAndBossAreOneOriginalTimelineRatherThanTwoWarningSequences()
        {
            WithWaveTransition((transition,art,call,read)=>
            {
                call("Begin",new object[]{Array.Empty<BattlePreviewActor>(),true,new Action(()=>{})});
                call("Tick",new object[]{art.runSeconds+.01f});
                var player=(ISkeletonPlayer)read("boss");
                Assert.That(player.CurrentAnimation,Is.EqualTo(art.bossAnimation),
                    "The original animation already contains warning from 0 to 1.3333 seconds before BOSS; do not prepend another warning animation.");
            });
        }

        [Test]
        public void TheBossTransitionFinishesAfterOneCompleteOriginalEncounterTimeline()
        {
            WithWaveTransition((transition,art,call,read)=>
            {
                int completed=0;
                call("Begin",new object[]{Array.Empty<BattlePreviewActor>(),true,new Action(()=>completed++)});
                call("Tick",new object[]{art.runSeconds+.01f});
                var player=(ISkeletonPlayer)read("boss");player.Play(art.bossAnimation,false);float sourceDuration=player.Duration;
                // Only observe the original duration here; Begin must still own the actual selected track.
                player.Stop();
                call("Cancel",Array.Empty<object>());
                call("Begin",new object[]{Array.Empty<BattlePreviewActor>(),true,new Action(()=>completed++)});
                call("Tick",new object[]{art.runSeconds+.01f});
                call("Tick",new object[]{sourceDuration+.01f});
                Assert.That(completed,Is.EqualTo(1),"The warning section must not extend the original encounter by an extra full track.");
                Assert.That((bool)transition.GetType().GetProperty("IsRunning",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(transition),Is.False);
            });
        }

        static void WithWaveTransition(Action<object,DungeonWaveArt,Action<string,object[]>,Func<string,object>> inspect)
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var source=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<DungeonWaveArt>("Assets/Game/Modules/BattleScene/Configs/DungeonWaveArt.asset");
            Assert.That(source,Is.Not.Null,"Generate the real original wave art before testing its timeline.");
            var art=UnityEngine.Object.Instantiate(source);
            // This clock regression uses the actual source rigs, not an editor audio device.
            art.bossWarning=art.bossEncounter=art.stageClear=null;
            var root=new GameObject("WaveTimelineTest",typeof(RectTransform),typeof(Canvas));
            ((RectTransform)root.transform).sizeDelta=new Vector2(2348,1320);
            var type=typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonWaveTransition",true);
            var transition=(IDisposable)Activator.CreateInstance(type,flags,null,new object[]{(RectTransform)root.transform,art,null},null);
            try{inspect(transition,art,(name,args)=>type.GetMethod(name,flags).Invoke(transition,args),name=>type.GetField(name,flags).GetValue(transition));}
            finally
            {
                // The production owner is a Play scene. This Edit fixture explicitly releases
                // its real rigs/scope and then destroys the parent immediately.
                type.GetMethod("Cancel",flags).Invoke(transition,Array.Empty<object>());
                ((ISkeletonPlayer)type.GetField("boss",flags).GetValue(transition)).Dispose();
                ((ISkeletonPlayer)type.GetField("clear",flags).GetValue(transition)).Dispose();
                ((IDisposable)type.GetField("audioOwner",flags).GetValue(transition)).Dispose();
                UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(art);
            }
        }

        [Test]
        public void DungeonClearHasItsOwnSceneOwnedSourcePresentationBeforeTheMvpNotification()
        {
            var assembly=Assembly.Load("AstralOath.Client.BattleScene");
            var type=assembly.GetType("AstralOath.Client.BattleScene.DungeonWaveTransition",true);
            Assert.That(type.GetMethod("BeginClear",BindingFlags.Instance|BindingFlags.NonPublic),Is.Not.Null,
                "The PvE terminal presentation must expose its own original CLEAR phase rather than a PvP victory sound.");
            Assert.That(typeof(AstralOath.Client.BattleScene.DungeonWaveArt).GetField("clearIntro"),Is.Not.Null,
                "The dedicated source payload must be owned by the same scene dependency, not created from a result panel callback.");
        }

        [Test]
        public void MvpVoiceIsOwnedByTheFinishedSceneAndCannotRepeatWhenTheRewardIsReopened()
        {
            const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
            var type=Assembly.Load("AstralOath.Client.BattleScene").GetType("AstralOath.Client.BattleScene.BattleOnlineLaunch",true);
            var voice=type.GetMethod("PlayDungeonVictory",Flags);var own=type.GetMethod("BindDungeonVictory",Flags);
            Assert.That(voice,Is.Not.Null);Assert.That(own,Is.Not.Null);
            var root=new GameObject("DungeonAudioTest",typeof(RectTransform));int count=0;
            try
            {
                type.GetMethod("BindDungeon",Flags).Invoke(null,new object[]{"audio-test",(RectTransform)root.transform,new Action<bool>(_=>{})});
                own.Invoke(null,new object[]{"audio-test",new Action<string>(id=>{Assert.That(id,Is.EqualTo("c2007"));count++;})});
                voice.Invoke(null,new object[]{"c2007"});Assert.That(count,Is.Zero,"No victory voice before the terminal presentation.");
                var final=BattlePresentationWire.Snapshot("audio-test",BattlePreviewFactory.RulesVersion,2,4,2,null,BattleOutcome.AllyVictory,0,0,Array.Empty<BattleUnitSnapshot>(),mode:BattleMode.Pve);
                type.GetMethod("NotifyDungeonFinished",Flags).Invoke(null,new object[]{final,false});
                voice.Invoke(null,new object[]{"c2007"});voice.Invoke(null,new object[]{"c2007"});Assert.That(count,Is.EqualTo(1));
                type.GetMethod("ClearDungeon",Flags).Invoke(null,new object[]{"audio-test"});voice.Invoke(null,new object[]{"c2007"});Assert.That(count,Is.EqualTo(1));
            }
            finally{type.GetMethod("ClearDungeon",Flags).Invoke(null,new object[]{"audio-test"});UnityEngine.Object.DestroyImmediate(root);}
        }
    }
}
#endif
