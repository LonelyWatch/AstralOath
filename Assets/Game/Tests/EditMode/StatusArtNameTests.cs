using System;
using System.Linq;
using System.Reflection;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class StatusArtNameTests
    {
        [TestCase(BattleStatusKind.Indomitable, "stic_indomitable")]
        [TestCase(BattleStatusKind.WeaknessExploit, "stic_att_inc")]
        [TestCase(BattleStatusKind.Phantom, "stic_illusion_aura")]
        [TestCase(BattleStatusKind.Escort, "stic_guard")]
        [TestCase(BattleStatusKind.ReviveBuff, "stic_bless")]
        public void OriginalBatchTwoIconsLoadThroughTheRealManifestAndSourceKeys(BattleStatusKind kind, string source)
        {
            const string folder = "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses";
            var manifest = AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "/Source.json");
            Assert.That(manifest, Is.Not.Null);
            var profile = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/Game/Modules/BattleScene/Res/Configs/UnitPresentation.asset");
            var glyphs = (Sprite[])profile.GetType().GetField("StatusGlyphs").GetValue(profile);
            Assert.That(glyphs, Is.Not.Empty);
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleStatusArt, AstralOath.Client.BattleScene", true);
            object art = Activator.CreateInstance(type, manifest, glyphs, null);
            object[] arguments = { kind, null };
            Assert.That(type.GetMethod("TryGet").Invoke(art, arguments), Is.True);
            var icon = (Sprite)arguments[1].GetType().GetField("Icon", BindingFlags.Instance | BindingFlags.Public).GetValue(arguments[1]);
            Assert.That(SourceAssetKey.Of(icon), Is.EqualTo(source));
        }

        [TestCase("Curse", "stic_curse2", false)]
        [TestCase("EffectResistanceUp", "stic_res_inc", true)]
        [TestCase("Laceration", "stic_laceration", false)]
        [TestCase("MindsEye", "stic_wildeye", true)]
        [TestCase("Lifesteal", "stic_suck", true)]
        [TestCase("BloodAura", "stic_bloodaura_keep", true)]
        [TestCase("HitChanceUp", "stic_increase_hit", true)]
        [TestCase("Torrent", "stic_torrent_keep", true)]
        [TestCase("Fear", "stic_fear", false)]
        [TestCase("RedirectedProvoke", "stic_provoke_hp", false)]
        [TestCase("Seal", "stic_dizzy", false)]
        public void PersistedStatusGlyphsResolveTimedEffects(string name, string source, bool isBuff)
        {
            Assert.That(Enum.TryParse<BattleStatusKind>(name, out var kind), Is.True, name);
            var profile = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/Game/Modules/BattleScene/Res/Configs/UnitPresentation.asset");
            Assert.That(profile, Is.Not.Null);
            var type = profile.GetType();
            var glyphs = (Sprite[])type.GetField("StatusGlyphs").GetValue(profile);
            Assert.That(glyphs.Count(sprite => sprite && SourceAssetKey.Of(sprite) == source), Is.EqualTo(1), name);
            object art = type.GetMethod("CreateStatusArt", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(profile, null);
            object[] arguments = { kind, null };
            Assert.That(art.GetType().GetMethod("TryGet").Invoke(art, arguments), Is.True, name);
            object entry = arguments[1];
            var icon = (Sprite)entry.GetType().GetField("Icon").GetValue(entry);
            Assert.That(SourceAssetKey.Of(icon), Is.EqualTo(source), name);
            Assert.That(entry.GetType().GetField("IsBuff").GetValue(entry), Is.EqualTo(isBuff), name);
            Assert.That(entry.GetType().GetField("HideTurns").GetValue(entry), Is.EqualTo(name == "Torrent"), name);
        }

        [TestCase(BattleStatusKind.CriticalCharge)]
        [TestCase(BattleStatusKind.DeathGrowth)]
        [TestCase(BattleStatusKind.DefenseGrowth)]
        [TestCase(BattleStatusKind.GuardHitCount)]
        [TestCase(BattleStatusKind.AttackMomentum)]
        [TestCase(BattleStatusKind.SpeedMomentum)]
        [TestCase(BattleStatusKind.KirisFocus)]
        [TestCase(BattleStatusKind.SkillDamageMomentum)]
        public void InternalPassiveCountersDoNotCreateOverheadBuffSlots(BattleStatusKind kind)
        {
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleStatusArt, AstralOath.Client.BattleScene", true);
            var display = type.GetMethod("IsDisplayed", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(display.Invoke(null, new object[] { kind }), Is.False);
        }


        [Test]
        public void PhantomHidesTurnNumeralsInRealUiWhileOrdinaryBuffKeepsItsNativeDigit()
        {
            const string folder = "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses";
            var manifest = AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "/Source.json");
            Assert.That(manifest, Is.Not.Null);
            var profile = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/Game/Modules/BattleScene/Res/Configs/UnitPresentation.asset");
            var glyphs = (Sprite[])profile.GetType().GetField("StatusGlyphs").GetValue(profile);
            var font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/Game/Modules/BattleScene/Res/Fonts/BattleStatusDigits.asset");
            var phantomIcon = glyphs.Single(sprite => SourceAssetKey.Of(sprite) == "stic_illusion_aura");
            var attackIcon = glyphs.Single(sprite => SourceAssetKey.Of(sprite) == "stic_att_up");
            var artType = Type.GetType("AstralOath.Client.BattleScene.BattleStatusArt, AstralOath.Client.BattleScene", true);
            var iconsType = Type.GetType("AstralOath.Client.BattleScene.BattleStatusIcons, AstralOath.Client.BattleScene", true);
            object art = Activator.CreateInstance(artType, manifest, glyphs, font);
            artType.GetMethod("Validate").Invoke(art, null);
            var frame = (RectTransform)new GameObject("Status HUD integration fixture", typeof(RectTransform)).transform;
            frame.sizeDelta = new Vector2(86f, 20f);
            IDisposable icons = null;
            try
            {
                icons = (IDisposable)Activator.CreateInstance(iconsType, frame, art, 3, null);
                var apply = iconsType.GetMethod("Apply");
                var remove = iconsType.GetMethod("Remove");
                // Fill both glyph slots, then reuse their label for the permanent visible icon.
                apply.Invoke(icons, new object[] { BattlePresentationWire.Status(BattleStatusKind.AttackUp, 12, 5000, "fixture", 1) });
                var attack = frame.GetComponentsInChildren<Image>(true).Single(image => image.sprite == attackIcon);
                Assert.That(VisibleStatusDigits(attack).Single().text, Is.EqualTo("12"));
                remove.Invoke(icons, new object[] { BattleStatusKind.AttackUp, 1UL });

                // Shared uses a synthetic one-turn marker for its permanent Phantom lifetime.
                // The manifest and UI must hide that marker without changing the snapshot.
                var phantom = BattlePresentationWire.Status(BattleStatusKind.Phantom, 1, 0, "fixture", 2);
                apply.Invoke(icons, new object[] { phantom });
                var phantomImage = frame.GetComponentsInChildren<Image>(true).Single(image => image.sprite == phantomIcon);
                Assert.That(phantomImage.isActiveAndEnabled, Is.True, "The original Phantom icon itself must remain visible.");
                Assert.That(VisibleStatusDigits(phantomImage), Is.Empty, "Phantom has no turn numeral in the original video.");
                Assert.That(phantom.RemainingTurns, Is.EqualTo(1), "Rendering cannot rewrite authoritative lifetime.");

                // Ordinary timed buffs still display their native source digit after sorting/reusing slots.
                apply.Invoke(icons, new object[] { BattlePresentationWire.Status(BattleStatusKind.AttackUp, 2, 5000, "fixture", 3) });
                attack = frame.GetComponentsInChildren<Image>(true).Single(image => image.sprite == attackIcon);
                Assert.That(VisibleStatusDigits(attack).Single().text, Is.EqualTo("2"));
                phantomImage = frame.GetComponentsInChildren<Image>(true).Single(image => image.sprite == phantomIcon);
                Assert.That(VisibleStatusDigits(phantomImage), Is.Empty, "Sorting cannot restore the hidden permanent-status numeral.");
            }
            finally
            {
                icons?.Dispose();
                UnityEngine.Object.DestroyImmediate(frame.gameObject);
            }
        }

        private static GameText[] VisibleStatusDigits(Image icon) => icon.GetComponentsInChildren<GameText>(true)
            .Where(text => text.isActiveAndEnabled).ToArray();

        [TestCase("SticAttUp.png")]
        [TestCase("stic_att_up.png")]
        public void StatusManifestResolvesPhysicalAndOriginalAssetNames(string asset)
        {
            var icon = AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses/stic_att_up.png");
            Assert.That(icon, Is.Not.Null);
            Assert.That(SourceAssetKey.Of(icon), Is.EqualTo("stic_att_up"));
            var manifest = new TextAsset("{\"statuses\":[{\"kind\":\"AttackUp\",\"group\":\"Buff\",\"asset\":\"" + asset + "\"}]}");
            try
            {
                var type = Type.GetType("AstralOath.Client.BattleScene.BattleStatusArt, AstralOath.Client.BattleScene", true);
                object art = Activator.CreateInstance(type, manifest, new[] { icon }, null);
                object[] arguments = { BattleStatusKind.AttackUp, null };
                Assert.That(type.GetMethod("TryGet").Invoke(art, arguments), Is.True);
                var actual = arguments[1].GetType().GetField("Icon", BindingFlags.Instance | BindingFlags.Public).GetValue(arguments[1]);
                Assert.That(actual, Is.SameAs(icon));
            }
            finally { UnityEngine.Object.DestroyImmediate(manifest); }
        }
    }
}
