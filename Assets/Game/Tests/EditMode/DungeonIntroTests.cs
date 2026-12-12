using System.Linq;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonIntroTests
    {
        const string Root = "Assets/Game/Modules/BattleScene/";

        [Test]
        public void ExistingHudOwnsOriginalTwoLineTitleAndFourRealAutoPortraitControls()
        {
            var hud = Assets.LoadAssetAtPath<GameObject>(Root + "Res/Prefab/BattleHud.prefab");
            Assert.That(hud, Is.Not.Null);
            var child = hud.transform.Find(NodeLabel.Path("DungeonIntro"));
            Assert.That(child, Is.Not.Null, "The real HUD needs the source title and auto controls; an arrival-only window is not a substitute.");
            var map = hud.GetComponent<BindingMap>().Require<BindingMap>("dungeonIntro");
            Assert.That(map.transform, Is.SameAs(child));
            map.Validate();
            Assert.That(map.Require<CanvasGroup>("title").alpha, Is.Zero, "The runtime owner explicitly shows initial entry; PvP remains untouched.");
            var field = map.Require<GameText>("field");
            var stage = map.Require<GameText>("stage");
            var font = Assets.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            Assert.That(field.font, Is.SameAs(font));
            Assert.That(stage.font, Is.SameAs(font));
            Assert.That(field.fontSize, Is.EqualTo(75));
            Assert.That(stage.fontSize, Is.EqualTo(75));
            Assert.That(field.rectTransform.localScale.x, Is.EqualTo(.59f));
            Assert.That(stage.rectTransform.localScale.x, Is.EqualTo(.88f));
            Assert.That(field.rectTransform.anchoredPosition, Is.EqualTo(new Vector2(-7.5f, 136.5f)));
            Assert.That(stage.rectTransform.anchoredPosition, Is.EqualTo(new Vector2(-1.5f, 21)));
            var auto = map.Require<CanvasGroup>("auto");
            Assert.That(auto.alpha, Is.Zero);
            float[] positions = { -277, -199, -121, -42 };
            for (int i = 0; i < 4; i++)
            {
                var button = map.Require<GameButton>("autoButton" + i);
                var background = map.Require<Image>("autoState" + i);
                var face = map.Require<Image>("autoFace" + i);
                Assert.That(button.targetGraphic, Is.SameAs(background));
                Assert.That(button.transform.parent, Is.SameAs(auto.transform));
                Assert.That(((RectTransform)button.transform).anchoredPosition, Is.EqualTo(new Vector2(positions[i] * 1.5f, 85.5f)));
                Assert.That(face.sprite, Is.Null, "An actual roster portrait is supplied by the runtime owner, never a c1007 placeholder.");
                Assert.That(button.interactable, Is.False, "The runtime owner must bind real auto-skill state before enabling input.");
                Assert.That(Assets.GetAssetPath(background.sprite), Is.EqualTo(Root + "Res/Textures/Hud/General/GameHudSkillautoOn.png"));
            }
        }

        [Test]
        public void ActualWaveArtOwnsTheGlobalEncounterBannerAndItsCfxDependency()
        {
            var art = Assets.LoadAssetAtPath<DungeonWaveArt>(Root + "Configs/DungeonWaveArt.asset");
            Assert.That(art, Is.Not.Null);
            var field = typeof(DungeonWaveArt).GetField("entryEncounter");
            Assert.That(field, Is.Not.Null, "Per-unit encounter_01 cannot substitute for the original global BATTLE banner.");
            var banner = (BattleSkillPresentationAsset)field.GetValue(art);
            Assert.That(banner, Is.Not.Null);
            Assert.That(banner.source, Is.EqualTo("effect/uieff_encounter_banner.scsp"));
            Assert.That(banner.document && banner.atlas, Is.True);
            Assert.That(banner.pages.Length, Is.EqualTo(1));
            Assert.That(banner.pages.All(page => page), Is.True);
            Assert.That(banner.pageNames, Is.EqualTo(new[] { "uieff_encounter_banner.sct" }));
            Assert.That(JObject.Parse(banner.document.text)["animations"]["animation"], Is.Not.Null);
            var cfx = typeof(DungeonWaveArt).GetField("entryEncounterCfx");
            Assert.That(cfx, Is.Not.Null);
            Assert.That(cfx.GetValue(art) as TextAsset, Is.Not.Null);
            foreach (string key in new[] { "autoSkillOn", "autoSkillOff" })
            {
                var sprite = typeof(DungeonWaveArt).GetField(key);
                Assert.That(sprite, Is.Not.Null);
                Assert.That(sprite.GetValue(art) as Sprite, Is.Not.Null);
            }
        }
    }
}
