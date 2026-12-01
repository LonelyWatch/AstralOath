using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Linq;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class HeroNumericTextPrefabTests
    {
        private const string Common = "Assets/Game/Common/Res/Prefab/";
        private const string Home = "Assets/Game/Modules/Home/Res/Prefab/";

        [Test]
        public void SharedHeroLevelBadgeUsesOneWhiteBitmapTextInsteadOfDigitImages()
        {
            var map = Load(Common + "HeroLevelBadge.prefab");
            BitmapText(map, "value", 34);
            NoBindings(map, "^(tens|ones)$");
            Assert.That(map.GetComponentsInChildren<Image>(true).Length, Is.EqualTo(2),
                "Only the frame and element images belong to the shared level badge.");
        }

        [Test]
        public void WideHeroCardUsesOneOrangeBitmapTextForEachLevelPowerAndSpeedValue()
        {
            var map = Load(Common + "HeroRosterCard.prefab");
            foreach (string key in new[] { "rosterLevel", "power", "speed" }) BitmapText(map, key, 30);
            Assert.That(map.Require<Image>("rosterLevelMax"), Is.Not.Null,
                "The original MAX artwork is a static icon, separate from the number text.");
            NoBindings(map, "^(rosterLevel(First|Second|Digit[0-9]+)|power[0-9]+|speed[0-9]+)$");
            NoImageNames(map, "^(Level (units|tens)|Digit [0-9]+|Combat power digit [0-9]+|Speed digit [0-9]+)$");
        }

        [Test]
        public void BagHeroRowUsesOneOrangeBitmapLevelTextWithoutADigitImageLibrary()
        {
            var page = Load(Home + "HeroInventory.prefab");
            var row = page.Require<GameObject>("bagRow").GetComponent<BindingMap>();
            BitmapText(row, "bagLevel", 30);
            Assert.That(row.Require<Image>("bagLevelMax"), Is.Not.Null);
            NoBindings(row, "^bagLevel(First|Second|Digit[0-9]+)$");
            NoImageNames(row, "^(First level digit|Second level digit|Level sprite [0-9]+)$");
        }

        [Test]
        public void HomeProfileRankUsesItsExistingTextWithTheOrangeBitmapFont()
        {
            var map = Load(Home + "HomeWindow.prefab");
            BitmapText(map, "profileRank", 30);
            NoBindings(map, "^profileRank(Slot|Digit)[0-9]+$");
            NoImageNames(map, "^(Rank digit [0-9]+|Digit [0-9]+)$");
            Assert.That(map.GetComponentsInChildren<Transform>(true).Any(node => node.name == global::AstralOath.Client.Core.NodeLabel.Format("Rank numeral sources")),
                Is.False, "The removed numeric image library must not remain hidden in the prefab.");
        }

        [Test]
        public void AllNativeDraftSlotsUseOneOrangeLevelTextInsideTheExistingVisibilityRoot()
        {
            var page = Load("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab");
            foreach (string side in new[] { "blue", "red" })
                for (int index = 0; index < 5; index++)
                {
                    var slot = page.Require<BindingMap>(side + index);
                    var text = BitmapText(slot, "levelValue", 30);
                    var root = slot.Require<GameObject>("levelRoot");
                    Assert.That(text.transform.IsChildOf(root.transform), Is.True);
                    Assert.That(root.GetComponent<CanvasGroup>(), Is.Not.Null);
                    NoBindings(slot, "^level(Tens|Units)$");
                    NoImageNames(slot, "^Level (tens|units)$");
                }
        }

        [Test]
        public void NotificationEnhancementBadgeUsesOnlyItsWholeStringBitmapLabel()
        {
            var map = Load(Common + "NotificationBadge.prefab");
            BitmapText(map, "label", 34);
            NoBindings(map, "^number$");
            Assert.That(map.GetComponentsInChildren<BitmapNumber>(true), Is.Empty);
            NoImageNames(map, "^(Prefix|Digit template)$");
        }

        [Test]
        public void ChatUnreadBadgeDoesNotCarryTheRetiredEnhancementDigitImages()
        {
            var entry = Load("Assets/Game/Modules/ChannelChat/Res/Prefab/ChatEntry.prefab");
            var badge = entry.Require<BindingMap>("unreadBadge");
            Assert.That(badge.Require<GameText>("label").font.name,Is.EqualTo("MailCountDigits"),
                "Unread counts keep their existing count font; only the retired digit component is removed.");
            NoBindings(badge, "^number$");
            Assert.That(badge.GetComponentsInChildren<BitmapNumber>(true), Is.Empty);
            NoImageNames(badge, "^(Prefix|Digit template)$");
        }

        [Test]
        public void HeroOverviewLevelUsesOneCurrentAndCapBitmapString()
        {
            var page = Load(Home + "HeroInventory.prefab");
            var level = page.Require<BindingMap>("overviewLevel");
            var value = BitmapText(level, "value", 30, true);
            Assert.That(value.font.characterLookupTable.ContainsKey('/'), Is.True);
            NoBindings(level, "^(glyph[0-9]+|art[0-9]+|slash)$");
            NoImageNames(level, "^(Level digit [0-9]+|Digit [0-9]+|Slash)$");
            Assert.That(level.GetComponentsInChildren<Image>(true).Length, Is.EqualTo(1),
                "Only the static Lv. prefix remains an image; current/cap is one text.");
        }

        [TestCase("HeroInformation.prefab")]
        [TestCase("ArtifactInformation.prefab")]
        public void CatalogInformationLevelUsesOneCurrentAndCapBitmapString(string filename)
        {
            var map = Load(Home + filename);
            var value = BitmapText(map, "currentLevel", 30, true);
            Assert.That(value.font.characterLookupTable.ContainsKey('/'), Is.True);
            NoBindings(map, "^(current(First|Second)|digit[0-9]+|limit[0-9]+|cap)$");
            NoImageNames(map, "^(Current level|Second level digit|Level separator|Skill level limit|Level units|Native grade [0-9]+|Digit [0-9]+)$");
        }

        private static BindingMap Load(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            var map = prefab.GetComponent<BindingMap>();
            Assert.That(map, Is.Not.Null, path);
            map.Validate();
            return map;
        }

        private static GameText BitmapText(BindingMap map, string key, float pointSize, bool styled=false)
        {
            var label = map.Require<GameText>(key);
            Assert.That(label.font, Is.Not.Null, key);
            Assert.That(label.font.atlasPopulationMode, Is.EqualTo(AtlasPopulationMode.Static), key);
            Assert.That(label.font.material.shader.name, Is.EqualTo("AstralOath/UI/SourceBitmapNumber"), key);
            Assert.That(label.font.faceInfo.pointSize, Is.EqualTo(pointSize), key);
            Assert.That(label.fontSharedMaterial, Is.SameAs(label.font.material), key);
            Assert.That(label.enableAutoSizing, Is.False, key);
            Assert.That(label.richText, Is.EqualTo(styled), key);
            Assert.That(label.GetComponentsInChildren<Image>(true), Is.Empty,
                "The displayed number must be a single text, not images attached below a label.");
            foreach (char digit in "0123456789")
                Assert.That(label.font.characterLookupTable.ContainsKey(digit), Is.True, key + ":" + digit);
            return label;
        }

        private static void NoBindings(BindingMap map, string pattern)
        {
            var entries = new SerializedObject(map).FindProperty("entries");
            for (int index = 0; index < entries.arraySize; index++)
            {
                string key = entries.GetArrayElementAtIndex(index).FindPropertyRelative("key").stringValue;
                Assert.That(Regex.IsMatch(key, pattern), Is.False, "Remove legacy numeric-image binding: " + key);
            }
        }

        [Test]
        public void LegacyImageScanStillRejectsACanonicalHiddenDigit()
        {
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("NumericGuardFixture"), typeof(RectTransform), typeof(BindingMap));
            try
            {
                var digit = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Digit 1"), typeof(RectTransform), typeof(Image));
                digit.transform.SetParent(root.transform, false);
                digit.SetActive(false);
                Assert.Throws<AssertionException>(() => NoImageNames(root.GetComponent<BindingMap>(), "^Digit [0-9]+$"),
                    "Canonical labels must not conceal a retired hidden numeral Image from this negative contract.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void NoImageNames(BindingMap map, string pattern)
        {
            // These private patterns contain literal ASCII label words and
            // numeric groups. Keep both their old labels and Pascal labels
            // under test, including newly introduced labels absent from the
            // authored reverse table.
            string canonicalPattern = Regex.Replace(pattern, "[A-Za-z]+", match =>
                char.ToUpperInvariant(match.Value[0]) + match.Value.Substring(1)).Replace(" ", "");
            foreach (var image in map.GetComponentsInChildren<Image>(true))
                Assert.That(Regex.IsMatch(image.name, pattern) || Regex.IsMatch(image.name, canonicalPattern) ||
                    Regex.IsMatch(global::AstralOath.Client.Core.NodeLabel.Original(image.name), pattern), Is.False,
                    "Remove hidden numeric-image node: " + image.name);
        }
    }
}
