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
        public IEnumerator PassiveSkillsUseNativeFrameAndOnlyDarkenWhenCoolingDown()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1004");
            yield return null;
            yield return null;
            var roots = scene.GetRootGameObjects();
            var host = roots.Select(root => root.GetComponent<BattleHudPreview>()).Single(component => component);
            var map = roots.SelectMany(root => root.GetComponentsInChildren<BindingMap>()).Single();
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
