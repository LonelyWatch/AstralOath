using System.Linq;
using System;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class BattleB09UiTests
    {
        [Test]
        public void PersistedStatusProfileContainsTheNativeWarGodIcon()
        {
            var profile = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/Game/Modules/BattleScene/Res/Configs/UnitPresentation.asset");
            Assert.That(profile, Is.Not.Null);
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleUnitPresentationProfile, AstralOath.Client.BattleScene", true);
            Assert.That(type.IsInstanceOfType(profile), Is.True);
            Assert.DoesNotThrow(() => type.GetMethod("ValidateStatusArt").Invoke(profile, null),
                "The persisted profile consumed by battle must include every displayed status.");
            var glyphs = (Sprite[])type.GetField("StatusGlyphs").GetValue(profile);
            Assert.That(glyphs.Count(sprite =>
                sprite && SourceAssetKey.Of(sprite) == "stic_wargod_aura"), Is.EqualTo(1),
                "The original status source must be referenced exactly once.");
        }
    }
}
