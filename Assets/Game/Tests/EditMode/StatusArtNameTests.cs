using System;
using System.Reflection;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class StatusArtNameTests
    {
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
