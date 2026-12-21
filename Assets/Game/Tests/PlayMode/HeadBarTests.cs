#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class HeadBarTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Scene scene;

        [Test]
        public void ActualDungeonFormationOverridesTheSingleHealthTrackWithoutChangingSharedDefaults()
        {
            var page = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab");
            Assert.That(page, Is.Not.Null);
            var formation = page.GetComponent<BindingMap>().Require<BindingMap>("formation");
            for (int i = 0; i < 4; i++)
            {
                var health = formation.Require<GameObject>("health" + i);
                var background = health.GetComponent<Image>();
                Assert.That(SourceAssetKey.Of(background.sprite), Is.EqualTo("game_hud_bar_norm_n"),
                    "Preparation must use the original single-slot frame, not the double-slot resource backing.");
                Assert.That(((RectTransform)health.transform).sizeDelta.x, Is.EqualTo(62f * 1.44f).Within(.001f));
                Assert.That(((RectTransform)health.transform).sizeDelta.y, Is.EqualTo(16f * .9f).Within(.001f));
            }
        }

        [UnityTest]
        public IEnumerator RealBattleViewsShowHeadResourcesOnlyForHeroesThatHaveThem()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1009");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            Assert.That(host.SimulationSnapshot.Units.Any(unit => unit.Resource != null), Is.True,
                "This must exercise a real fighting-spirit hero, not a no-resource fixture.");
            var hud = host.GetComponentInChildren<BindingMap>();
            var markers = hud.transform.Find(NodeLabel.Path("Unit Status"));
            Assert.That(markers, Is.Not.Null);
            Assert.That(host.SimulationSnapshot.Units.Any(unit=>unit.Resource==null),Is.True);
            foreach (var unit in host.SimulationSnapshot.Units)
            {
                string side=unit.Slot.Side==BattleSide.Ally?"Allies":"Enemies";
                var marker=markers.Find(NodeLabel.Path(side)).GetChild(unit.Slot.Position-1);
                var resource=marker.Find(NodeLabel.Path("HP/Personal Resource"))?.GetComponent<Image>();
                bool hasResource=unit.Resource!=null&&unit.Resource.Maximum>0;
                Assert.That(resource!=null, Is.EqualTo(hasResource),
                    "In battle, only real resource owners have an additional head track; preparation never does.");
                if(hasResource)
                {
                    Assert.That(SourceAssetKey.Of(resource.sprite),Is.EqualTo(unit.Resource.Kind==BattleResourceKind.Focus?"game_hud_bar_cp":"game_hud_bar_bp"));
                    Assert.That(resource.fillAmount,Is.EqualTo(unit.Resource.Amount/(float)unit.Resource.Maximum).Within(.0001f));
                }
                var frame = marker.Find(NodeLabel.Path("Frame")).GetComponent<Image>();
                Assert.That(SourceAssetKey.Of(frame.sprite), Is.EqualTo(hasResource?"game_hud_bar_bg":"game_hud_bar_bg_n"));
            }
        }

        [UnityTest]
        public IEnumerator FightingSpiritPresentationAdvancesOnlyWhenItsFeedbackIsDue() => ResourceState("c1009");

        [UnityTest]
        public IEnumerator FocusPresentationAdvancesOnlyWhenItsFeedbackIsDue() => ResourceState("c1004");

        [UnityTest]
        public IEnumerator QueuedOpponentOwnsTheRailDuringTheSkillBeforeTheNextSnapshot()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var hud = Field(simulation, "turnHud");
            var rail = host.GetComponentInChildren<BindingMap>().transform.Find(
                NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Portraits"));
            var last = host.SimulationSnapshot.CurrentActorId;
            const string next = "enemy-1";
            RectTransform Portrait(string id) => (RectTransform)rail.Find(NodeLabel.Path(id));
            bool Active(string id) => rail.Find(NodeLabel.Path(id + "/Current Turn")).GetComponent<Image>().enabled;
            var output = System.Environment.GetEnvironmentVariable("ASTRAL_PASSIVE_CAPTURE");
            Call(hud, "SetReadiness", last, 0);
            Call(hud, "SetReadiness", next, 3000);
            Call(hud, "Tick", 1f);
            float bottom = Portrait(last).anchoredPosition.y;
            Assert.That(Active(last), Is.True);
            yield return BattleActionFeedbackVisualTests.CaptureScene(scene, "RailAlly", output);
            var queue = (System.Collections.Generic.Queue<BattleFlowEvent>)Field(simulation, "playback");
            queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.Damage,
                next, "c1008.s1", null, BattleActionOrigin.Primary, target: last));
            Call(simulation, "Present", BattleDualAttackTimingTests.Event(BattleFlowEventKind.Action,
                next, "c1008.s1", "c_aming_skill_01", BattleActionOrigin.Primary, target: last));
            Call(hud, "Tick", .09f);
            yield return BattleActionFeedbackVisualTests.CaptureScene(scene, "RailMoving", output);
            Call(hud, "Tick", .09f);
            yield return BattleActionFeedbackVisualTests.CaptureScene(scene, "RailEnemy", output);
            Assert.That(Active(next), Is.True);
            Assert.That(Active(last), Is.False);
            Assert.That(Portrait(next).anchoredPosition.y, Is.EqualTo(bottom).Within(.01f));
            Assert.That(Portrait(last).anchoredPosition.y, Is.GreaterThan(bottom));
        }

        [UnityTest]
        public IEnumerator SeasidePaysFocusBeforeHerExtraAttackStarts()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c5071");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var view = ((IDictionary)Field(simulation, "views"))["ally-1"];
            Call(view, "SetResource", 5);
            var queue = (System.Collections.Generic.Queue<BattleFlowEvent>)Field(simulation, "playback");
            queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.ResourceChanged,
                "ally-1", null, null, BattleActionOrigin.ExtraAttack, amount:0, target:"ally-1",
                remainingHealth:null, hitKind:BattleHitKind.None));
            queue.Enqueue(BattleDualAttackTimingTests.Event(BattleFlowEventKind.Damage,
                "ally-1", "c5071.s6", null, BattleActionOrigin.ExtraAttack));
            Call(simulation, "Present", BattleDualAttackTimingTests.Event(BattleFlowEventKind.Action,
                "ally-1", "c5071.s6", "c_bellona_a01_skill_02", BattleActionOrigin.ExtraAttack));
            Assert.That(view.GetType().GetProperty("PresentedResource", Instance).GetValue(view), Is.EqualTo(0));
            Assert.That(host.GetComponentsInChildren<GameText>(true).Any(t => t.gameObject.activeInHierarchy &&
                t.text == "额外攻击"), Is.False);
        }

        [UnityTest]
        public IEnumerator SeasideBellonaGainsFocusAtTheStartOfHerThirdSkill()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c5071");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var hud = host.GetComponentInChildren<BindingMap>();
            var unit = host.SimulationSnapshot.GetUnit(host.SimulationSnapshot.CurrentActorId);
            Assert.That(unit.DefinitionId, Is.EqualTo("c5071"));
            int expected = Mathf.Min(unit.Resource.Amount + 3, unit.Resource.Maximum);
            Assert.That(expected, Is.GreaterThan(unit.Resource.Amount));
            hud.Require<GameButton>("skill3").onClick.Invoke();
            Assert.That(host.TrySelectBattleTarget("enemy-1"), Is.True);
            var simulation = Field(host, "simulation");
            for (int frame = 0; frame < 120 && Field(simulation, "presentedSkillId") == null; frame++)
                yield return null;
            Assert.That(Field(simulation, "presentedSkillId"), Is.EqualTo("c5071.s3"));
            Assert.That(hud.Require<GameText>("activeResourceCount").text, Is.EqualTo(expected + "/" + unit.Resource.Maximum));
            Assert.That(hud.Require<Image>("activeResourceFill").fillAmount,
                Is.EqualTo(expected / (float)unit.Resource.Maximum).Within(.0001f));
        }

        [UnityTest]
        public IEnumerator ActiveFightingSpiritHudFollowsTheDisplayedActorsPresentedResource() => ActiveResource("c1009", "game_hud_bar_bp");

        [UnityTest]
        public IEnumerator ActiveFocusHudFollowsTheDisplayedActorsPresentedResource() => ActiveResource("c1004", "game_hud_bar_cp");

        IEnumerator ActiveResource(string hero, string sourceFill)
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene(hero);
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var hud = host.GetComponentInChildren<BindingMap>();
            GameObject region = null;
            Image fill = null;
            GameText number = null;
            Assert.DoesNotThrow(() => region = hud.Require<GameObject>("activeResource"),
                "The real active-unit HUD needs its authored personal-resource region.");
            Assert.DoesNotThrow(() => fill = hud.Require<Image>("activeResourceFill"));
            Assert.DoesNotThrow(() => number = hud.Require<GameText>("activeResourceCount"));
            Assert.That(fill.transform.IsChildOf(region.transform), Is.True);
            Assert.That(number.transform.IsChildOf(region.transform), Is.True);
            var health = hud.Require<Image>("activeHpFill");
            Assert.That(hud.transform.InverseTransformPoint(fill.transform.position).y,
                Is.LessThan(hud.transform.InverseTransformPoint(health.transform.position).y),
                "Both official references put the personal-resource row below active HP; no unproven absolute coordinate is required.");
            var healthNumber = hud.Require<GameText>("activeHp");
            Assert.That(number.font, Is.SameAs(healthNumber.font));
            Assert.That(number.fontSharedMaterial, Is.SameAs(healthNumber.fontSharedMaterial));
            var marks = hud.Require<BattleActiveResBar>("activeResourceMarks");

            var simulation = Field(host, "simulation");
            var unit = host.SimulationSnapshot.GetUnit(host.SimulationSnapshot.CurrentActorId);
            Assert.That(unit.Slot.Side, Is.EqualTo(BattleSide.Ally));
            Assert.That(unit.DefinitionId, Is.EqualTo(hero));
            var other = host.SimulationSnapshot.Units.First(candidate => candidate.Slot.Side == BattleSide.Ally && candidate.InstanceId != unit.InstanceId);
            var noResource = host.SimulationSnapshot.GetUnit("enemy-1");
            Assert.That(unit.Resource, Is.Not.Null);
            Assert.That(other.Resource, Is.Not.Null);
            Assert.That(noResource.Resource, Is.Null);
            int initial = unit.Resource.Amount;
            int maximum = unit.Resource.Maximum;
            int target = Mathf.Clamp(maximum * 3 / 5, 1, maximum);
            Assert.That(target, Is.Not.EqualTo(initial));
            Call(simulation, "ShowActorPortrait", unit, true);
            Assert.That(region.activeSelf, Is.True);
            Assert.That(SourceAssetKey.Of(fill.sprite), Is.EqualTo(sourceFill), "Use the original CP/BP painted pixels.");
            Assert.That(marks.gameObject.activeSelf, Is.EqualTo(unit.Resource.Kind == BattleResourceKind.Focus));
            Assert.That(marks.DividerCount, Is.EqualTo(unit.Resource.Kind == BattleResourceKind.Focus ? maximum - 1 : 0));
            AssertAmount(initial, maximum);
            if (sourceFill == "game_hud_bar_cp")
            {
                Assert.That(number.color.r, Is.GreaterThan(number.color.b));
                Assert.That(number.color.g, Is.GreaterThan(number.color.b), "The original Focus number is yellow.");
            }
            else
            {
                Assert.That(number.color.r, Is.GreaterThan(number.color.g));
                Assert.That(number.color.r, Is.GreaterThan(number.color.b), "The original fighting-spirit number is red.");
            }

            SetField(simulation, "presentingNextTurn", false);
            SetField(simulation, "lastDamageImpact", .25f);
            SetField(simulation, "actionElapsed", 0f);
            Change(unit.InstanceId, target);
            AssertAmount(initial, maximum);
            SetField(simulation, "actionElapsed", .25f);
            Call(simulation, "ShowDueFeedback");
            AssertAmount(target, maximum);
            Assert.That(host.SimulationSnapshot.GetUnit(unit.InstanceId).Resource.Amount, Is.EqualTo(initial));

            Change(other.InstanceId, other.Resource.Maximum);
            AssertAmount(target, maximum); // A different unit must not repaint the currently displayed bar.
            Call(simulation, "ShowActorPortrait", other, true);
            AssertAmount(other.Resource.Maximum, other.Resource.Maximum);
            Call(simulation, "ShowActorPortrait", noResource, true);
            Assert.That(region.activeSelf, Is.False);
            Assert.That(number.text, Is.Empty);
            Change(noResource.InstanceId, 100);
            Assert.That(region.activeSelf, Is.False, "An unrelated resource event must never reveal a no-resource actor's strip.");
            Call(simulation, "ShowActorPortrait", unit, true);
            Assert.That(region.activeSelf, Is.True);
            AssertAmount(target, maximum);
            string capture = System.Environment.GetEnvironmentVariable("ASTRAL_ACTIVE_RES_CAPTURE");
            if (!string.IsNullOrEmpty(capture))
            {
                yield return BattleActionFeedbackVisualTests.CaptureScene(scene, hero + "Resource", capture, 2348, 1320);
                Call(simulation, "ShowActorPortrait", noResource, true);
                yield return BattleActionFeedbackVisualTests.CaptureScene(scene, hero + "NoResource", capture, 2348, 1320);
            }

            // Exercise the real owner lifecycle, not a direct call to a proposed helper's private API.
            host.enabled = false;
            Assert.That(region.activeSelf, Is.False);
            Assert.That(fill.fillAmount, Is.Zero);
            Assert.That(number.text, Is.Empty);

            void AssertAmount(int amount, int cap)
            {
                Assert.That(fill.fillAmount, Is.EqualTo(amount / (float)cap).Within(.0001f));
                Assert.That(number.text, Is.EqualTo(amount + "/" + cap));
            }
            void Change(string actorId, int amount)
            {
                Call(simulation, "Present", BattleDualAttackTimingTests.Event(BattleFlowEventKind.ResourceChanged,
                    actorId, hero + ".s1", null, BattleActionOrigin.Primary,
                    amount: amount, target: actorId, remainingHealth: null, hitKind: BattleHitKind.None));
                Call(simulation, "ShowDueFeedback");
            }
        }

        IEnumerator ResourceState(string hero)
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene(hero);
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = Field(host, "simulation");
            var unit = host.SimulationSnapshot.GetUnit("ally-1");
            Assert.That(unit.Resource, Is.Not.Null, "Use the real hero's authoritative resource contract.");
            var view = ((IDictionary)Field(simulation, "views"))[unit.InstanceId];
            var hud = host.GetComponentInChildren<BindingMap>();
            var head = hud.transform.Find(NodeLabel.Path("Unit Status/Allies")).GetChild(unit.Slot.Position - 1)
                .Find(NodeLabel.Path("HP/Personal Resource")).GetComponent<Image>();
            var amount = view.GetType().GetProperty("PresentedResource", Instance);
            Assert.That(amount, Is.Not.Null,
                "The head track and active-unit HUD must consume the same presented resource state.");
            int initial = unit.Resource.Amount;
            int target = Mathf.Clamp(unit.Resource.Maximum * 3 / 5, 1, unit.Resource.Maximum);
            Assert.That(target, Is.Not.EqualTo(initial), "The fixture must exercise an actual resource change.");
            Assert.That((int)amount.GetValue(view), Is.EqualTo(initial));
            Assert.That(head.fillAmount, Is.EqualTo(initial / (float)unit.Resource.Maximum).Within(.0001f));

            SetField(simulation, "presentingNextTurn", false);
            SetField(simulation, "lastDamageImpact", .25f);
            SetField(simulation, "actionElapsed", 0f);
            Call(simulation, "Present", BattleDualAttackTimingTests.Event(BattleFlowEventKind.ResourceChanged,
                unit.InstanceId, hero + ".s1", null, BattleActionOrigin.Primary,
                amount: target, target: unit.InstanceId, remainingHealth: null, hitKind: BattleHitKind.None));
            Call(simulation, "ShowDueFeedback");
            Assert.That((int)amount.GetValue(view), Is.EqualTo(initial),
                "The final resource value must not precede its scheduled presentation event.");
            Assert.That(head.fillAmount, Is.EqualTo(initial / (float)unit.Resource.Maximum).Within(.0001f));

            SetField(simulation, "actionElapsed", .25f);
            Call(simulation, "ShowDueFeedback");
            Assert.That((int)amount.GetValue(view), Is.EqualTo(target));
            Assert.That(head.fillAmount, Is.EqualTo(target / (float)unit.Resource.Maximum).Within(.0001f));
            Assert.That(host.SimulationSnapshot.GetUnit(unit.InstanceId).Resource.Amount, Is.EqualTo(initial),
                "A presentation event must not mutate authoritative resource state.");

            Call(simulation, "ShowActorPortrait", host.SimulationSnapshot.GetUnit("enemy-1"), true);
            Call(simulation, "ShowActorPortrait", unit, true);
            Assert.That((int)amount.GetValue(view), Is.EqualTo(target),
                "Changing the displayed actor must retain the already presented amount instead of rereading an older snapshot.");
        }

        static object Field(object owner, string name) => owner.GetType().GetField(name, Instance).GetValue(owner);
        static void SetField(object owner, string name, object value) => owner.GetType().GetField(name, Instance).SetValue(owner, value);
        static object Call(object owner, string name, params object[] values) => owner.GetType().GetMethod(name, Instance).Invoke(owner, values);

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}
#endif
