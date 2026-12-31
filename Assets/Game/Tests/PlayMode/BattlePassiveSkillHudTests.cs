#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class BattlePassiveSkillHudTests
    {
        private Scene scene;

        [UnityTest]
        public IEnumerator TenSoulSkillHasOneCostMarkerOnItsOwnSlot() =>
            AssertSoulCost("c1001", 2, 1);

        [UnityTest]
        public IEnumerator TwentySoulSkillKeepsBothCostMarkersWhileBurnIsArmed() =>
            AssertSoulCost("c1004", 1, 2);

        // 无参数，返回 IEnumerator。模拟服务器返回的隐藏技能冷却快照。公开被动必须显示同一剩余时间，刷新至就绪后要清除遮罩。
        [UnityTest]
        public IEnumerator DesertCycleShowsStormCooldownOnThePublicPassive()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c2053");
            yield return null;
            yield return null;
            var host = Host();
            var actor = host.SimulationSnapshot.GetUnit(host.SimulationSnapshot.CurrentActorId);
            Assert.That(actor.DefinitionId, Is.EqualTo("c2053"));
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            var simulation = typeof(BattleHudPreview).GetField("simulation", fields).GetValue(host);
            var refresh = simulation.GetType().GetMethod("Refresh", fields);
            var state = actor.GetType().GetField("<Cooldowns>k__BackingField", fields);
            var cooldowns = new System.Collections.Generic.Dictionary<string, int>();
            state.SetValue(actor, cooldowns);
            var skill = Hud().Require<GameButton>("skill2");
            var shade = CooldownMask(skill);
            Assert.That(shade.gameObject.activeSelf, Is.False);
            for (int remaining = 2; remaining >= 0; remaining--)
            {
                cooldowns["c2053.s5"] = remaining;
                refresh.Invoke(simulation, null);
                Assert.That(actor.GetCooldown("c2053.s2"), Is.Zero, "公开技能不应被额外写入冷却。");
                Assert.That(shade.gameObject.activeSelf, Is.EqualTo(remaining > 0));
                Assert.That(skill.interactable, Is.False);
                if (remaining == 0) continue;
                Assert.That(shade.fillAmount, Is.EqualTo(remaining / 2f).Within(.001f));
                var number = shade.GetComponentInChildren<GameText>();
                Assert.That(number.text, Does.Contain(remaining.ToString()));
            }
        }

        private IEnumerator AssertSoulCost(string hero, int slot, int count)
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene(hero);
            yield return null;
            yield return null;
            var map = Hud();
            Assert.That(Host().SimulationSnapshot.GetUnit(Host().SimulationSnapshot.CurrentActorId).DefinitionId, Is.EqualTo(hero));
            for (int i = 1; i <= 3; i++)
                Assert.That(Markers(i).Length, Is.EqualTo(i == slot ? count : 0), "Burn cost on skill " + i);
            var markers = Markers(slot);
            foreach (var marker in markers)
            {
                Assert.That(marker.raycastTarget, Is.False, "Holding the badge must still inspect the underlying skill.");
                Assert.That(marker.material.GetFloat("_Desaturation"), Is.EqualTo(1f));
                Assert.That(marker.rectTransform.anchoredPosition.x, Is.Positive);
                Assert.That(marker.rectTransform.anchoredPosition.y, Is.Negative);
            }
            if (count == 2)
                Assert.That(markers[0].rectTransform.anchoredPosition.x,
                    Is.Not.EqualTo(markers[1].rectTransform.anchoredPosition.x), "The two soul flames cannot overlap completely.");
            yield return Capture("SoulCost" + count);
            var burn = map.Require<GameButton>("soulBurn");
            Assert.That(burn.IsInteractable(), Is.True);
            burn.onClick.Invoke();
            yield return null;
            Assert.That(Markers(slot), Is.EqualTo(markers));
            burn.onClick.Invoke();
            Assert.That(Markers(slot), Is.EqualTo(markers));
            if (count == 1)
            {
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                var simulation = typeof(BattleHudPreview).GetField("simulation", fields).GetValue(Host());
                var turnHud = simulation.GetType().GetField("turnHud", fields).GetValue(simulation);
                turnHud.GetType().GetMethod("SetCooldown", fields).Invoke(turnHud, new object[] { slot - 1, 2 });
                Assert.That(CooldownMask(map.Require<GameButton>("skill" + slot)).gameObject.activeSelf, Is.True);
                Assert.That(Markers(slot), Is.EqualTo(markers), "Cooling skills retain their soul cost.");
                yield return Capture("SoulCostCooling");
            }
            Host().enabled = false;
            Assert.That(Markers(slot), Is.Empty);

            Image[] Markers(int index) => map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path($"Skills/Skill {index} Frame"))
                .GetComponentsInChildren<Image>().Where(image => image.enabled && image.sprite &&
                    SourceAssetKey.Of(image.sprite) == "cm_icon_star_s").ToArray();
        }

        [UnityTest]
        public IEnumerator PassiveIconKeepsRenderedBrightnessWhenInputIsUnavailable()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1004");
            yield return null;
            yield return null;
            yield return new WaitForSecondsRealtime(.25f);
            var host = Host();
            var map = Hud();
            var button = map.Require<GameButton>("skill2");
            var icon = (Image)button.targetGraphic;
            var shade = CooldownMask(button);
            Assert.That(host.SimulationSnapshot.GetUnit(host.SimulationSnapshot.CurrentActorId).DefinitionId,
                Is.EqualTo("c1004"));
            Assert.That(SourceAssetKey.Of(icon.sprite), Is.EqualTo("pa_c1004_2"));
            Assert.That(shade.gameObject.activeSelf, Is.False);
            Assert.That(button.IsInteractable(), Is.False, "Silk's passive must remain unavailable as an action.");
            Canvas.ForceUpdateCanvases();
            yield return Capture("PassiveInitial");
            AssertRenderedWhite(icon, "A passive with no cooldown must retain the original icon brightness.");
        }

        [UnityTest]
        public IEnumerator PassiveIconRestoresRenderedBrightnessAfterCooldownAndInputGateChanges()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1004");
            yield return null;
            yield return null;
            var host = Host();
            var map = Hud();
            var button = map.Require<GameButton>("skill2");
            var active = map.Require<GameButton>("skill1");
            var icon = (Image)button.targetGraphic;
            var shade = CooldownMask(button);
            var simulation = typeof(BattleHudPreview).GetField("simulation", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(host);
            var turnHud = simulation.GetType().GetField("turnHud", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(simulation);
            var setCooldown = turnHud.GetType().GetMethod("SetCooldown", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(active.IsInteractable(), Is.True, "The initial current actor must be able to use its active skill.");
            setCooldown.Invoke(turnHud, new object[] { 1, 2 });
            Canvas.ForceUpdateCanvases();
            Assert.That(shade.gameObject.activeSelf, Is.True);
            Assert.That(SourceAssetKey.Of(shade.sprite), Is.EqualTo("cm_cool_skill_passive"));
            yield return Capture("PassiveCooling");
            setCooldown.Invoke(turnHud, new object[] { 1, 0 });
            host.PauseBattle();
            yield return null;
            Assert.That(host.IsPaused, Is.True);
            Assert.That(active.IsInteractable(), Is.False, "The real pause gate must change action availability.");
            host.ResumeBattle();
            yield return null;
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(host.IsPaused, Is.False);
            Assert.That(active.IsInteractable(), Is.True);
            Assert.That(button.IsInteractable(), Is.False, "Restoring active input must never make a passive castable.");
            Assert.That(shade.gameObject.activeSelf, Is.False, "Removing cooldown must remove its actual overlay.");
            Canvas.ForceUpdateCanvases();
            yield return Capture("PassiveRestored");
            AssertRenderedWhite(icon, "A removed cooldown and a real input-gate transition must not leave a passive dimmed.");
            foreach (string key in new[] { "skill1", "skill2", "skill3" })
                Assert.That(map.Require<GameButton>(key).KeepBrightnessWhenDisabled, Is.True);
            host.enabled = false;
            foreach (string key in new[] { "skill1", "skill2", "skill3" })
                Assert.That(map.Require<GameButton>(key).KeepBrightnessWhenDisabled, Is.False,
                    "Disposing the real simulation must restore the prefab's original brightness policy.");
        }

        private BattleHudPreview Host() => scene.GetRootGameObjects()
            .Select(root => root.GetComponent<BattleHudPreview>()).Single(component => component);

        private BindingMap Hud() => scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<BindingMap>())
            .Single(candidate => candidate.name == global::AstralOath.Client.Core.NodeLabel.Format("BattleHud"));

        private static Image CooldownMask(GameButton button) => button.transform
            .Find(global::AstralOath.Client.Core.NodeLabel.Path("Cooldown Overlay")).GetComponent<Image>();

        private static void AssertRenderedWhite(Image icon, string reason)
        {
            Assert.That(icon.color, Is.EqualTo(Color.white), "The source Graphic color alone does not prove rendered brightness.");
            Color rendered = icon.canvasRenderer.GetColor();
            string actual = reason + " Actual CanvasRenderer color: " + rendered;
            Assert.That(rendered.r, Is.EqualTo(1f).Within(.01f), actual);
            Assert.That(rendered.g, Is.EqualTo(1f).Within(.01f), actual);
            Assert.That(rendered.b, Is.EqualTo(1f).Within(.01f), actual);
            Assert.That(rendered.a, Is.EqualTo(1f).Within(.01f), actual);
        }

        private IEnumerator Capture(string name) => BattleActionFeedbackVisualTests.CaptureScene(scene, name,
            Environment.GetEnvironmentVariable("ASTRAL_PASSIVE_CAPTURE"), 2348, 1320);

        [UnityTest]
        public IEnumerator PassiveSkillsUseNativeFrameAndOnlyDarkenWhenCoolingDown()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1004");
            yield return null;
            yield return null;
            var roots = scene.GetRootGameObjects();
            var host = roots.Select(root => root.GetComponent<BattleHudPreview>()).Single(component => component);
            var map = roots.SelectMany(root => root.GetComponentsInChildren<BindingMap>()).Single(candidate => candidate.name == global::AstralOath.Client.Core.NodeLabel.Format("BattleHud"));
            var skill = map.Require<GameButton>("skill2");
            var activeFrame = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skills/Skill 1 Frame")).GetComponent<Image>();
            var frame = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skills/Skill 2 Frame")).GetComponent<Image>();
            var shade = skill.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Cooldown Overlay")).GetComponent<Image>();
            var icon = (Image)skill.targetGraphic;

            Assert.That(host.SimulationSnapshot.GetUnit(host.SimulationSnapshot.CurrentActorId).DefinitionId,
                Is.EqualTo("c1004"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(icon.sprite), Is.EqualTo("pa_c1004_2"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(frame.sprite), Is.EqualTo("_frame_passive"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(activeFrame.sprite), Is.EqualTo("_cm_skill_frm"));
            Assert.That(icon.color, Is.EqualTo(Color.white));
            Assert.That(shade.gameObject.activeSelf, Is.False);
            Assert.That(skill.interactable, Is.False);
            skill.onClick.Invoke();
            Assert.That(map.Require<Image>("skillSelected2").gameObject.activeSelf, Is.False);
            Assert.That(host.SimulationSnapshot.LastCommandSequence, Is.Zero);

            var simulation = typeof(BattleHudPreview).GetField("simulation",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(host);
            var turnHud = simulation.GetType().GetField("turnHud", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(simulation);
            var setCooldown = turnHud.GetType().GetMethod("SetCooldown", BindingFlags.Instance | BindingFlags.NonPublic);
            setCooldown.Invoke(turnHud, new object[] { 1, 2 });
            Assert.That(shade.gameObject.activeSelf, Is.True);
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(shade.sprite), Is.EqualTo("cm_cool_skill_passive"));
            setCooldown.Invoke(turnHud, new object[] { 1, 0 });
            Assert.That(shade.gameObject.activeSelf, Is.False);
            Assert.That(icon.color, Is.EqualTo(Color.white));

            // Silk's active S3 cools down for five turns. One elapsed turn uncovers a clockwise sector.
            var activeMask = map.Require<GameButton>("skill3").transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Cooldown Overlay")).GetComponent<Image>();
            setCooldown.Invoke(turnHud, new object[] { 2, 4 });
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(activeMask.sprite), Is.EqualTo("cm_cool_skill"));
            Assert.That(activeMask.type, Is.EqualTo(Image.Type.Filled));
            Assert.That(activeMask.fillMethod, Is.EqualTo(Image.FillMethod.Radial360));
            Assert.That(activeMask.fillOrigin, Is.EqualTo((int)Image.Origin360.Top));
            Assert.That(activeMask.fillClockwise, Is.False);
            Assert.That(activeMask.fillAmount, Is.EqualTo(4f / 5f).Within(.001f));
            var caption = activeMask.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Cooldown Number")).GetComponent<GameText>();
            Assert.That(caption.text, Is.EqualTo("4回合"));
            Assert.That(caption.font.name, Is.EqualTo("EpicSeven"));
            Assert.That(caption.fontSharedMaterial.GetFloat(TMPro.ShaderUtilities.ID_OutlineWidth), Is.Positive);
            Assert.That(caption.alignment, Is.EqualTo(TMPro.TextAlignmentOptions.MidlineGeoAligned));
            setCooldown.Invoke(turnHud, new object[] { 2, 0 });
            Assert.That(activeMask.gameObject.activeSelf, Is.False);

            map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details Button"))
                .GetComponent<GameButton>().onClick.Invoke();
            var row = map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details/Rows/" +
                host.SimulationSnapshot.CurrentActorId));
            var detail = row.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skill 2")).GetComponent<Image>();
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(detail.sprite), Is.EqualTo("pa_c1004_2"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(detail.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Passive Frame")).GetComponent<Image>().sprite),
                Is.EqualTo("_frame_passive"));
            Assert.That(detail.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Cooldown")).gameObject.activeSelf, Is.False);
        }

        [UnityTearDown]
        public IEnumerator Unload()
        {
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}
#endif
