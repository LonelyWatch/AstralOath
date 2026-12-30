using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class BattleBatch06StatusDisplayTests
    {
        private const string Folder = "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses";
        private static readonly BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static BattleStatusKind Kind(string value) => (BattleStatusKind)Enum.Parse(typeof(BattleStatusKind), value);
        private static Type ArtType => Type.GetType("AstralOath.Client.BattleScene.BattleStatusArt, AstralOath.Client.BattleScene", true);

        private static (object Art, Sprite[] Glyphs, TMP_FontAsset Font) RealArt()
        {
            var manifest = AssetDatabase.LoadAssetAtPath<TextAsset>(Folder + "/Source.json");
            Assert.That(manifest, Is.Not.Null);
            // 部分状态图也由配队界面使用，资源归属已移至 Common。按战斗实际引用的清单验证全部图标。
            var profile = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/Game/Modules/BattleScene/Res/Configs/UnitPresentation.asset");
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile.GetType().GetField("StatusManifest").GetValue(profile), Is.SameAs(manifest));
            var glyphs = (Sprite[])profile.GetType().GetField("StatusGlyphs").GetValue(profile);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Modules/BattleScene/Res/Fonts/BattleStatusDigits.asset");
            object art = Activator.CreateInstance(ArtType, manifest, glyphs, font);
            ArtType.GetMethod("Validate").Invoke(art, null);
            return (art, glyphs, font);
        }

        [Test]
        public void FocusCannotExposeRawEnglishNameDescriptionOrAuxiliaryCard()
        {
            var catalog = JsonUtility.FromJson<BattleCatalogData>(@"{
                ""skills"":[{""id"":""batch06-fixture""}],
                ""enhancements"":[],
                ""messages"":[
                  {""key"":""battle.status.kirisfocus.name"",""zhCn"":""RAW_ENGLISH_NAME_MUST_NOT_ESCAPE""},
                  {""key"":""battle.status.kirisfocus.description"",""zhCn"":""RAW_ENGLISH_DETAIL_MUST_NOT_ESCAPE""},
                  {""key"":""battle.status.revivebuff.name"",""zhCn"":""苏醒""},
                  {""key"":""battle.status.revivebuff.description"",""zhCn"":""死亡时，以30%的生命值复活。""}],
                ""effects"":[
                  {""skillId"":""batch06-fixture"",""order"":1,""operation"":""apply_status"",""status"":""KirisFocus""},
                  {""skillId"":""batch06-fixture"",""order"":2,""operation"":""apply_status"",""status"":""ReviveBuff""}]}");
            var contentType = Type.GetType("AstralOath.Client.BattleScene.BattleInspectionContent, AstralOath.Client.BattleScene", true);
            var content = Activator.CreateInstance(contentType, catalog);
            string Read(string name, BattleStatusKind kind) => (string)contentType
                .GetMethod(name, Members).Invoke(content, new object[] { kind });
            var focus = Kind("KirisFocus");
            Assert.That(Read("StatusName", focus), Is.Empty);
            Assert.That(Read("StatusDescription", focus), Is.Empty);
            var cards = ((IEnumerable<(string Title, string Description, BattleStatusKind? Status)>)contentType
                .GetMethod("SkillAuxiliaryEffects", Members).Invoke(content, new object[] { catalog.skills.Single() })).ToArray();
            Assert.That(cards.Length, Is.EqualTo(1));
            Assert.That(cards[0].Status, Is.EqualTo(Kind("ReviveBuff")));
            Assert.That(cards[0].Title, Is.EqualTo("苏醒"));
            Assert.That(cards[0].Description, Is.EqualTo("死亡时，以30%的生命值复活。"));
        }

        [Test]
        public void RealReviveGlyphIsNativeBlessBuffAndAllEnumsValidate()
        {
            var fixture = RealArt();
            var isDisplayed = ArtType.GetMethod("IsDisplayed", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(isDisplayed.Invoke(null, new object[] { Kind("KirisFocus") }), Is.False);
            Assert.That(isDisplayed.Invoke(null, new object[] { Kind("ReviveBuff") }), Is.True);
            object[] args = { Kind("ReviveBuff"), null };
            Assert.That(ArtType.GetMethod("TryGet").Invoke(fixture.Art, args), Is.True);
            var entry = args[1];
            var icon = (Sprite)entry.GetType().GetField("Icon").GetValue(entry);
            Assert.That(SourceAssetKey.Of(icon), Is.EqualTo("stic_bless"));
            Assert.That(entry.GetType().GetField("IsBuff").GetValue(entry), Is.True);
            Assert.That(entry.GetType().GetField("HideTurns").GetValue(entry), Is.False);
            object[] focus = { Kind("KirisFocus"), null };
            Assert.That(ArtType.GetMethod("TryGet").Invoke(fixture.Art, focus), Is.False);
        }

        [Test]
        public void HiddenFocusHasNoSlotAndReviveKeepsTwoTurnsWithoutChangingStrength()
        {
            var fixture = RealArt();
            var iconsType = Type.GetType("AstralOath.Client.BattleScene.BattleStatusIcons, AstralOath.Client.BattleScene", true);
            var frame = (RectTransform)new GameObject("Batch06 status fixture", typeof(RectTransform)).transform;
            frame.sizeDelta = new Vector2(86f, 20f);
            IDisposable icons = null;
            try
            {
                icons = (IDisposable)Activator.CreateInstance(iconsType, frame, fixture.Art, 3, null);
                var apply = iconsType.GetMethod("Apply");
                var focus = BattlePresentationWire.Status(Kind("KirisFocus"), 1, 0, "fixture", 9001);
                apply.Invoke(icons, new object[] { focus });
                Assert.That(frame.GetComponentsInChildren<Image>(true).Where(i => i.isActiveAndEnabled), Is.Empty);
                var revive = BattlePresentationWire.Status(Kind("ReviveBuff"), 2, 3000, "fixture", 9002);
                apply.Invoke(icons, new object[] { revive });
                var native = fixture.Glyphs.Single(s => SourceAssetKey.Of(s) == "stic_bless");
                var icon = frame.GetComponentsInChildren<Image>(true).Single(i => i.sprite == native);
                Assert.That(icon.isActiveAndEnabled, Is.True);
                var digits = icon.GetComponentsInChildren<GameText>(true).Single(text => text.isActiveAndEnabled);
                Assert.That(digits.text, Is.EqualTo("2"));
                Assert.That(digits.font, Is.SameAs(fixture.Font));
                Assert.That(revive.RemainingTurns, Is.EqualTo(2));
                Assert.That(revive.Strength, Is.EqualTo(3000));
                Assert.That(focus.RemainingTurns, Is.EqualTo(1));
            }
            finally
            {
                icons?.Dispose();
                UnityEngine.Object.DestroyImmediate(frame.gameObject);
            }
        }
    }
}

