using System;
using System.Reflection;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor.Tests
{
    public sealed class MailAtlasTests
    {
        [Test]
        public void MailAuthorKeepsCurrencyAndRewardsBindingsAcrossPhysicalFolders()
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var field = typeof(ArenaUiBuilder).GetField("font", flags);
            var previous = field.GetValue(null);
            RectTransform root = null;
            try
            {
                field.SetValue(null, NameAssetDb.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset"));
                var build = typeof(ArenaUiBuilder).GetMethod("BuildMailWindow", flags);
                root = (RectTransform)build.Invoke(null, null);
                var map = root.GetComponent<BindingMap>();
                foreach (string id in new[] { "to_crystal", "to_covenant", "to_epic", "to_galaxy", "to_goldtransmit", "to_mystic", "to_gold", "bottle", "charm_artifact_1" })
                {
                    var actual = map.Require<Image>("art_" + id).sprite;
                    var expected = NameAssetDb.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Mail/Res/Textures/" + id + ".png");
                    Assert.That(expected, Is.Not.Null, id + " source import must exist before authoring.");
                    Assert.That(actual, Is.SameAs(expected), id + " must retain its exact source identity in the real authored Mail view.");
                }
            }
            finally { if (root) UnityEngine.Object.DestroyImmediate(root.gameObject); field.SetValue(null, previous); }
        }
    }
}
