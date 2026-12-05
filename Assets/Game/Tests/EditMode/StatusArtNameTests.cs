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
        [TestCase(BattleStatusKind.WeaknessExploit, "stic_att_inc")]
        [TestCase(BattleStatusKind.Phantom, "stic_illusion_aura")]
        [TestCase(BattleStatusKind.Escort, "stic_guard")]
        [TestCase(BattleStatusKind.ReviveBuff, "stic_bless")]
        public void OriginalBatchTwoIconsLoadThroughTheRealManifestAndSourceKeys(BattleStatusKind kind, string source)
        {
            const string folder = "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses";
            var manifest = AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "/Source.json");
            Assert.That(manifest, Is.Not.Null);
            var glyphs = AssetDatabase.FindAssets("t:Sprite", new[] { folder })
                .Select(guid => AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(guid))).ToArray();
            Assert.That(glyphs, Is.Not.Empty);
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleStatusArt, AstralOath.Client.BattleScene", true);
            object art = Activator.CreateInstance(type, manifest, glyphs, Array.Empty<Sprite>());
            object[] arguments = { kind, null };
            Assert.That(type.GetMethod("TryGet").Invoke(art, arguments), Is.True);
            var icon = (Sprite)arguments[1].GetType().GetField("Icon", BindingFlags.Instance | BindingFlags.Public).GetValue(arguments[1]);
            Assert.That(SourceAssetKey.Of(icon), Is.EqualTo(source));
        }

        [TestCase(BattleStatusKind.CriticalCharge)]
        [TestCase(BattleStatusKind.DeathGrowth)]
        [TestCase(BattleStatusKind.DefenseGrowth)]
        [TestCase(BattleStatusKind.GuardHitCount)]
        [TestCase(BattleStatusKind.AttackMomentum)]
        [TestCase(BattleStatusKind.SpeedMomentum)]
        [TestCase(BattleStatusKind.KirisFocus)]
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
            var glyphs = AssetDatabase.FindAssets("t:Sprite", new[] { folder })
                .Select(guid => AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(guid))).ToArray();
            var digits = Enumerable.Range(0, 10)
                .Select(n => glyphs.Single(sprite => SourceAssetKey.Of(sprite) == "itxt_num" + n)).ToArray();
            var phantomIcon = glyphs.Single(sprite => SourceAssetKey.Of(sprite) == "stic_illusion_aura");
            var attackIcon = glyphs.Single(sprite => SourceAssetKey.Of(sprite) == "stic_att_up");
            var artType = Type.GetType("AstralOath.Client.BattleScene.BattleStatusArt, AstralOath.Client.BattleScene", true);
            var iconsType = Type.GetType("AstralOath.Client.BattleScene.BattleStatusIcons, AstralOath.Client.BattleScene", true);
            object art = Activator.CreateInstance(artType, manifest, glyphs, digits);
            artType.GetMethod("Validate").Invoke(art, null);
            var frame = (RectTransform)new GameObject("Status HUD integration fixture", typeof(RectTransform)).transform;
            frame.sizeDelta = new Vector2(86f, 20f);
            IDisposable icons = null;
            try
            {
                icons = (IDisposable)Activator.CreateInstance(iconsType, frame, art, 3, null);
                var apply = iconsType.GetMethod("Apply");
                var remove = iconsType.GetMethod("Remove");
                // Fill both real digit Images, then reuse their Slot for the permanent visible icon.
                apply.Invoke(icons, new object[] { BattlePresentationWire.Status(BattleStatusKind.AttackUp, 12, 5000, "fixture", 1) });
                var attack = frame.GetComponentsInChildren<Image>(true).Single(image => image.sprite == attackIcon);
                Assert.That(VisibleStatusDigits(attack).Select(image => image.sprite), Is.EquivalentTo(new[] { digits[1], digits[2] }));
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
                Assert.That(VisibleStatusDigits(attack).Select(image => image.sprite), Is.EqualTo(new[] { digits[2] }));
                phantomImage = frame.GetComponentsInChildren<Image>(true).Single(image => image.sprite == phantomIcon);
                Assert.That(VisibleStatusDigits(phantomImage), Is.Empty, "Sorting cannot restore the hidden permanent-status numeral.");
            }
            finally
            {
                icons?.Dispose();
                UnityEngine.Object.DestroyImmediate(frame.gameObject);
            }
        }

        private static Image[] VisibleStatusDigits(Image icon) => icon.GetComponentsInChildren<Image>(true)
            .Where(image => image != icon && image.isActiveAndEnabled).ToArray();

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
                object art = Activator.CreateInstance(type, manifest, new[] { icon }, Array.Empty<Sprite>());
                object[] arguments = { BattleStatusKind.AttackUp, null };
                Assert.That(type.GetMethod("TryGet").Invoke(art, arguments), Is.True);
                var actual = arguments[1].GetType().GetField("Icon", BindingFlags.Instance | BindingFlags.Public).GetValue(arguments[1]);
                Assert.That(actual, Is.SameAs(icon));
            }
            finally { UnityEngine.Object.DestroyImmediate(manifest); }
        }
    }
}
