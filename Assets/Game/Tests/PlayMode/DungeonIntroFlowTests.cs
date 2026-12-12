#if UNITY_EDITOR
using System;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.BattleScene;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEngine;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonIntroFlowTests
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;

        [Test]
        public void DisablingAHeroAutomaticSkillsSelectsItsRealFirstSkillWithoutChangingAuthority()
        {
            var source=Assets.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json");
            var catalog=JsonUtility.FromJson<BattleCatalogData>(source.text);
            var snapshot=BattlePreviewFactory.CreateOwned("auto-toggle",73,catalog,new[]{new BattleOwnedHero("c1001",60,6,6)}).Snapshot;
            var actor=snapshot.GetUnit(snapshot.CurrentActorId);Assert.That(actor.Slot.Side,Is.EqualTo(BattleSide.Ally));
            var ai=new BattleAiPolicy(catalog);var normal=ai.ChooseAction(snapshot);
            Assert.That(normal.SkillId,Is.Not.EqualTo(actor.Form.SkillIds[0]),"The fixture must actually distinguish enabled higher skills from S1.");
            var type=typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonAutoSkills",true);
            var choose=type.GetMethod("Choose",BindingFlags.Static|BindingFlags.NonPublic);
            string before=Newtonsoft.Json.JsonConvert.SerializeObject(snapshot);
            var disabled=(BattleAiChoice)choose.Invoke(null,new object[]{ai,snapshot,new HashSet<string>{actor.InstanceId}});
            Assert.That(disabled.SkillId,Is.EqualTo(actor.Form.SkillIds[0]));
            Assert.That(disabled.TargetId,Is.EqualTo(ai.ChooseTarget(snapshot,actor.Form.SkillIds[0]).TargetId));
            var enabled=(BattleAiChoice)choose.Invoke(null,new object[]{ai,snapshot,new HashSet<string>()});
            Assert.That(enabled.SkillId,Is.EqualTo(normal.SkillId));
            Assert.That(Newtonsoft.Json.JsonConvert.SerializeObject(snapshot),Is.EqualTo(before));
        }

        [Test]
        public void ArrivalKeepsCombatCoveredUntilTheOriginalEnemyEncounterBannerFinishes()
        {
            var art=Assets.LoadAssetAtPath<DungeonWaveArt>("Assets/Game/Modules/BattleScene/Configs/DungeonWaveArt.asset");
            Assert.That(art,Is.Not.Null);
            var canvas=new GameObject("IntroFlowFixture",typeof(RectTransform),typeof(Canvas));
            var type=typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonWaveTransition",true);
            var transition=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{(RectTransform)canvas.transform,art,null,null},null);
            try
            {
                int completed=0;
                type.GetMethod("BeginArrival",Members).Invoke(transition,new object[]{Array.Empty<BattlePreviewActor>(),(Action)(()=>completed++)});
                type.GetMethod("Tick",Members).Invoke(transition,new object[]{2.51f});
                Assert.That(completed,Is.Zero,"Finishing a run must not reveal enemies and release input before the original BATTLE encounter track.");
                Assert.That((bool)type.GetProperty("IsRunning",Members).GetValue(transition),Is.True);
                var banner=canvas.transform.Find("DungeonEncounter");
                Assert.That(banner,Is.Not.Null,"The transition uses the imported global encounter skeleton, not the per-unit warning mark.");
                Assert.That(banner.gameObject.activeSelf,Is.True);
                Assert.That((int)type.GetProperty("EncounterAudioCues",Members).GetValue(transition),Is.EqualTo(1),"The original encounter event has one playback request, even when a tick crosses phase boundaries.");
                type.GetMethod("Tick",Members).Invoke(transition,new object[]{1.2f});
                Assert.That(completed,Is.EqualTo(1));
                Assert.That((bool)type.GetProperty("IsRunning",Members).GetValue(transition),Is.False);
                Assert.That((int)type.GetProperty("EncounterAudioCues",Members).GetValue(transition),Is.EqualTo(1));
            }
            finally{transition.Dispose();UnityEngine.Object.DestroyImmediate(canvas);}
        }
    }
}
#endif
