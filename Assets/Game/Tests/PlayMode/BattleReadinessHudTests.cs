#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
#else
using File = global::System.IO.File;
#endif
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class BattleReadinessHudTests
    {
        private const string Module = "Assets/Game/Modules/BattleScene/";
        private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
        private GameObject root;
        private object turnHud;
        private Type hudType;
        private BattleSnapshot snapshot;
        private Transform portraits;
        private Transform details;

        [SetUp]
        public void SetUp()
        {
            root = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Module + "Res/Prefab/BattleHud.prefab"));
            var catalog = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Module + "Configs/battle-catalog.json"));
            snapshot = BattlePreviewFactory.Create("readiness-test", 271828UL, catalog).Snapshot;
            var sprites = AssetDatabase.FindAssets("t:Sprite", new[] { Module + "Res/Textures/Hud" })
                .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Sprite>)
                .Where(sprite => sprite).GroupBy(sprite => global::AstralOath.Client.Common.SourceAssetKey.Of(sprite)).ToDictionary(group => group.Key, group => group.First());
            // Hero skills now live alongside the model, outside the shared HUD texture directory.
            foreach (string hero in BattlePreviewFactory.DefaultHeroIds.Distinct())
            {
                string directory = "Assets/Game/Modules/CharacterPresentation/Res/Characters/" + hero.ToUpperInvariant() + "/Ui/Skills";
                foreach (var guid in AssetDatabase.FindAssets("t:Sprite", new[] { directory }))
                {
                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(guid));
                    if (sprite) sprites[SourceAssetKey.Of(sprite)] = sprite;
                }
            }
            hudType = typeof(BattleHud).Assembly.GetType("AstralOath.Client.BattleScene.BattleTurnHud", true);
            turnHud = Activator.CreateInstance(hudType, PrivateInstance, null,
                new object[] { root.GetComponent<BindingMap>(), (Func<BattleUnitSnapshot, string>)(unit => unit.NameKey), sprites, null }, null);
            Invoke("Refresh", snapshot);
            Invoke("Tick", 2f);
            portraits = root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Portraits"));
            details = root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details"));
        }

        [Test]
        public void RevivalRetainsTheLastPresentedPositionUntilAnExplicitPush()
        {
            string id = snapshot.Units.First(unit => unit.InstanceId != snapshot.CurrentActorId).InstanceId;
            Invoke("SetReadiness", id, 7300);
            Invoke("Tick", 2f);
            float before = Position(id);
            Invoke("RemoveUnit", id);
            Invoke("RestoreUnit", id);
            Invoke("Tick", 2f);
            Assert.That(Position(id), Is.EqualTo(before).Within(.01f));
            Assert.That(Invoke("ShowReadinessChange", id, 9300), Is.EqualTo(2000));
        }

        [Test]
        public void LegacyRevivalStillStartsAtZeroBeforeAnExplicitPush()
        {
            var catalog = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Module + "Configs/battle-catalog.json"));
            var legacy = BattlePreviewFactory.Create("readiness-legacy", 271828UL, catalog, null, null,
                rulesVersion: BattlePreviewFactory.ResetRevivalReadinessRulesVersion).Snapshot;
            Invoke("Refresh", legacy);
            string id = legacy.Units.First(unit => unit.InstanceId != legacy.CurrentActorId).InstanceId;
            Invoke("SetReadiness", id, 7300);
            Invoke("RemoveUnit", id);
            Invoke("RestoreUnit", id);
            Assert.That(Invoke("ShowReadinessChange", id, 2000), Is.EqualTo(2000));
        }

        [Test]
        public void CurrentActorIsAtTheBottomOfTheReadinessRail()
        {
            float actorY = Position(snapshot.CurrentActorId);
            foreach (var unit in snapshot.Units.Where(unit => unit.InstanceId != snapshot.CurrentActorId))
                Assert.That(actorY, Is.LessThanOrEqualTo(Position(unit.InstanceId)), "Readiness increases downwards toward the active portrait.");
        }

        [Test]
        public void SideRingRemainsVisibleDuringHitAndCurrentTurn()
        {
            var ally = snapshot.Units.First(unit => unit.Slot.Side == BattleSide.Ally);
            var enemy = snapshot.Units.First(unit => unit.Slot.Side == BattleSide.Enemy);
            var allyRing = portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(ally.InstanceId + "/Frame")).GetComponent<Image>();
            var enemyRing = portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(enemy.InstanceId + "/Frame")).GetComponent<Image>();
            var enemyFace = portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(enemy.InstanceId + "/Face")).GetComponent<Image>();
            var acting = portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(snapshot.CurrentActorId + "/Current Turn")).GetComponent<Image>();
            Assert.That(allyRing.color, Is.EqualTo(Color.white));
            Assert.That(enemyRing.color.r, Is.GreaterThan(enemyRing.color.g * 4f));
            Assert.That(enemyRing.sprite, Is.EqualTo(allyRing.sprite));
            Assert.That(acting.enabled, Is.True);
            var ringColor = enemyRing.color;

            Invoke("PlayReadinessHit", enemy.InstanceId);
            var hit = portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(enemy.InstanceId + "/Hit Flash"))?.GetComponent<Image>();
            Assert.That(hit, Is.Not.Null, "The native impact covers the face in a solid red disc.");
            Assert.That(hit.color, Is.EqualTo(Color.red));
            Assert.That(hit.enabled, Is.True);
            Assert.That(portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(ally.InstanceId + "/Hit Flash")).GetComponent<Image>().enabled, Is.False);
            Assert.That(enemyRing.color, Is.EqualTo(ringColor));
            var shaken = enemyRing.transform.parent.localPosition;
            Invoke("Tick", 0f);
            Assert.That(enemyRing.transform.parent.localPosition, Is.EqualTo(shaken));
            Invoke("Tick", .075f);
            Assert.That(hit.color, Is.EqualTo(Color.white));
            Invoke("Tick", .2f);
            Assert.That(hit.enabled, Is.False);
            Assert.That(enemyFace.color, Is.EqualTo(Color.white));
            Assert.That(enemyRing.enabled, Is.True);
        }

        [Test]
        public void ReadinessGainLiftsOnlyTheAffectedPortraitAndReturnsToItsTrack()
        {
            string id = snapshot.Units.First(unit => unit.InstanceId != snapshot.CurrentActorId).InstanceId;
            var portrait = (RectTransform)portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(id));
            Invoke("SetReadiness", id, 1000);
            Invoke("Tick", 2f);
            Assert.That(portrait.localScale, Is.EqualTo(Vector3.one));
            var origin = portrait.anchoredPosition;
            Invoke("ShowReadinessChange", id, 8000);
            Invoke("Tick", .12f);
            Assert.That(portrait.localScale.x, Is.GreaterThan(1.5f));
            Assert.That(portrait.anchoredPosition.x, Is.EqualTo(origin.x).Within(.01f));
            Assert.That(portrait.anchoredPosition.y, Is.LessThan(origin.y));
            var raised = portrait.anchoredPosition;
            Invoke("Tick", 0f);
            Assert.That(portrait.anchoredPosition, Is.EqualTo(raised));
            Invoke("Tick", 1f);
            Assert.That(portrait.localScale, Is.EqualTo(Vector3.one));
            Assert.That(portrait.anchoredPosition.x, Is.EqualTo(origin.x).Within(.01f));
            var destination = portrait.anchoredPosition;
            Invoke("SetReadiness", id, 1000);
            Invoke("Tick", 1f);
            Invoke("SetReadiness", id, 8000);
            Invoke("Tick", 1f);
            Assert.That(Vector2.Distance(portrait.anchoredPosition, destination), Is.LessThan(.1f));
        }

        [Test]
        public void OpeningReadinessDetailsMovesPortraitsBeforeFadingInTheLeftBackground()
        {
            var toggle = root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details Button")).GetComponent<GameButton>();
            toggle.onClick.Invoke();
            var background = details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Details Background")).GetComponent<Image>();
            var rows = details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Rows")).GetComponent<CanvasGroup>();
            Assert.That(rows, Is.Not.Null);
            Assert.That(rows.alpha, Is.Zero);
            Assert.That(background.color.a, Is.Zero);
            Assert.That(portraits.gameObject.activeInHierarchy, Is.True);
            Invoke("Tick", .65f);
            Assert.That(rows.alpha, Is.EqualTo(1));
            Assert.That(background.color.a, Is.GreaterThan(.95f));
            Assert.That(portraits.gameObject.activeInHierarchy, Is.False);
            Assert.That(details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Close Surface")).GetComponent<Image>().color.a, Is.Zero);
            toggle.onClick.Invoke();
            Assert.That(details.gameObject.activeSelf, Is.False);
            Assert.That(portraits.gameObject.activeInHierarchy, Is.True);
        }

        [Test]
        public void ReadinessPositionIsLinearAndIndependentOfSurvivorCount()
        {
            string id = snapshot.Units.First(unit => unit.InstanceId != snapshot.CurrentActorId).InstanceId;
            Invoke("SetReadiness", id, 0); Invoke("Tick", 2f); float zero = Position(id);
            Invoke("SetReadiness", id, 10000); Invoke("Tick", 2f); float full = Position(id);
            Invoke("SetReadiness", id, 5000); Invoke("Tick", 2f); float half = Position(id);
            Assert.That(full, Is.LessThan(zero));
            Assert.That(half, Is.EqualTo((zero + full) / 2f).Within(0.01f));
            foreach (var unit in snapshot.Units.Where(unit => unit.InstanceId != id)) Invoke("RemoveUnit", unit.InstanceId);
            Invoke("Tick", 2f);
            Assert.That(Position(id), Is.EqualTo(half).Within(0.01f), "Removing unrelated units must not falsify this unit's readiness.");
        }

        [Test]
        public void TargetRanksFollowReadinessWithinEachSide()
        {
            var actingSide = snapshot.GetUnit(snapshot.CurrentActorId).Slot.Side;
            var targets = snapshot.Units.Where(unit => unit.Slot.Side != actingSide)
                .OrderBy(unit => unit.Slot.Position).ToArray();
            Assert.That(targets.Length, Is.GreaterThanOrEqualTo(2));
            foreach (var target in targets) Invoke("SetReadiness", target.InstanceId, 2000 + target.Slot.Position * 1000);
            Assert.That(Invoke("GetTargetRank", targets[0].InstanceId), Is.EqualTo(targets.Length));
            Assert.That(Invoke("GetTargetRank", targets[targets.Length - 1].InstanceId), Is.EqualTo(1));
            Assert.That(Invoke("GetTargetRank", snapshot.CurrentActorId), Is.EqualTo(1));

            int initialRank = (int)Invoke("GetTargetRank", targets[0].InstanceId);
            var badgeArt = AssetDatabase.LoadAssetAtPath<Sprite>(Module + "Res/Textures/Hud/game_hud_target2.png");
            Invoke("ShowTargetNumber", targets[0].InstanceId, badgeArt, initialRank);
            var label = portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(targets[0].InstanceId + "/Target Number/Number")).GetComponent<GameText>();
            Assert.That(label.text, Is.EqualTo(initialRank.ToString()));
            Assert.That(portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(targets[1].InstanceId + "/Target Number")).gameObject.activeSelf, Is.False);

            Invoke("SetReadiness", targets[0].InstanceId, 9900);
            Assert.That(Invoke("GetTargetRank", targets[0].InstanceId), Is.EqualTo(1));
            Assert.That(Invoke("GetTargetRank", targets[targets.Length - 1].InstanceId), Is.EqualTo(2));
            Assert.That(Invoke("GetTargetRank", snapshot.CurrentActorId), Is.EqualTo(1));
        }

        [Test]
        public void QueuedEnemyPrimaryTakesTheActiveSlotBeforeAnotherSnapshotArrives()
        {
            var last = snapshot.CurrentActorId;
            var next = snapshot.Units.First(u => u.Slot.Side != snapshot.GetUnit(last).Slot.Side).InstanceId;
            float bottom = Position(last);
            Invoke("SetReadiness", next, 3000);
            Invoke("Tick", 1f);
            Invoke("BeginActor", last);
            Invoke("BeginActor", next);
            Invoke("Tick", .18f);
            Assert.That(Position(next), Is.EqualTo(bottom).Within(.01f));
            Assert.That(Position(last), Is.GreaterThan(Position(next)));
            Assert.That(portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(next + "/Current Turn"))
                .GetComponent<Image>().enabled, Is.True);
            Invoke("BeginActor", last);
            Invoke("Tick", .18f);
            Assert.That(Position(last), Is.EqualTo(bottom).Within(.01f));
            Assert.That(Position(next), Is.GreaterThan(Position(last)));
        }

        [Test]
        public void NextTurnWrapsTheOutgoingPortraitInsteadOfReversingThroughTheQueue()
        {
            string last = snapshot.CurrentActorId;
            string next = snapshot.Units.First(unit => unit.InstanceId != last).InstanceId;
            float bottom = Position(last);
            Invoke("SetReadiness", last, 0);
            Invoke("SetReadiness", next, 0);
            Invoke("Tick", 1f);
            float top = Position(next);
            Invoke("Refresh", BattlePresentationWire.Snapshot(snapshot.BattleId, snapshot.RulesVersion,
                1, 1, 2, next, BattleOutcome.InProgress, 0, 0, snapshot.Units.ToArray()));
            Invoke("Tick", .01f);
            Assert.That(Position(last), Is.GreaterThan(Mathf.Lerp(bottom, top, .95f)));
            var returning = portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(last)).GetComponent<CanvasGroup>();
            Assert.That(returning, Is.Not.Null);
            Assert.That(returning.alpha, Is.InRange(.01f, .9f));
            Invoke("Tick", .18f);
            Assert.That(returning.alpha, Is.EqualTo(1f));
            Assert.That(Position(next), Is.EqualTo(bottom).Within(.01f));
        }

        [Test]
        public void OrdinaryAdvanceFinishesTogetherAndDetailsStopAtFull()
        {
            string id=snapshot.Units.First(unit=>unit.InstanceId!=snapshot.CurrentActorId).InstanceId;
            Invoke("SetReadiness", id, 0); Invoke("Tick", 2f);
            float start=Position(id);
            Invoke("SetReadiness",id,10123); Invoke("Tick",.1f);
            float middle=Position(id);
            Invoke("Tick",.14f);
            float end=Position(id);
            Invoke("Tick",1f);
            Assert.That(end,Is.EqualTo(Position(id)).Within(.01f),"A normal step must settle before the next control handoff.");
            Assert.That(middle,Is.InRange(end+.01f,start-.01f));
            root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details Button"))
                .GetComponent<GameButton>().onClick.Invoke();
            var label=details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Rows/"+id+"/Readiness")).GetComponent<GameText>();
            Assert.That(label.text,Is.EqualTo("100%"));
            Assert.That(Invoke("SetReadiness",id,10223),Is.EqualTo(100),"Sorting and skill feedback retain the actual change.");
            string other=snapshot.Units.First(unit=>unit.InstanceId!=snapshot.CurrentActorId&&unit.InstanceId!=id).InstanceId;
            Invoke("SetReadiness",other,11720);
            var higher=details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Rows/"+other+"/Readiness")).GetComponent<GameText>();
            Assert.That(higher.text,Is.EqualTo("100%"));
            Assert.That(higher.transform.parent.GetComponent<RectTransform>().anchoredPosition.y,
                Is.LessThan(label.transform.parent.GetComponent<RectTransform>().anchoredPosition.y));
            Invoke("SetReadiness",id,11721);
            Assert.That(label.text,Is.EqualTo("100%"));
            Assert.That(label.transform.parent.GetComponent<RectTransform>().anchoredPosition.y,
                Is.LessThan(higher.transform.parent.GetComponent<RectTransform>().anchoredPosition.y));
        }

        [Test]
        public void HiddenDetailsWaitUntilOpenedBeforeRebuildingRows()
        {
            string id = snapshot.Units.First(unit => unit.InstanceId != snapshot.CurrentActorId).InstanceId;
            var toggle = root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details Button")).GetComponent<GameButton>();
            toggle.onClick.Invoke();
            var label = details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Rows/" + id + "/Readiness")).GetComponent<GameText>();
            string before = label.text;
            details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Close Surface")).GetComponent<GameButton>().onClick.Invoke();
            Invoke("SetReadiness", id, before.Contains("53") ? 6100 : 5300);
            Assert.That(label.text, Is.EqualTo(before), "Closed details should not rebuild text or icons during turn handoffs.");
            toggle.onClick.Invoke();
            Assert.That(label.text, Is.Not.EqualTo(before), "Opening details must immediately show the latest readiness.");
        }

        // 无参数，返回 void。展开行动顺序，逐行验证血量沿用常规字体和原字号，并共用轻投影而不改变相邻文字。
        [Test]
        public void ExpandedHealthUsesRegularTextWithSubtleShadow()
        {
            root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details Button"))
                .GetComponent<GameButton>().onClick.Invoke();
            Invoke("Tick", 2f);
            Material shadow = null;
            foreach (var unit in snapshot.Units)
            {
                var row = details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Rows/" + unit.InstanceId));
                var health = row.Find(global::AstralOath.Client.Core.NodeLabel.Path("Health")).GetComponent<GameText>();
                var readiness = row.Find(global::AstralOath.Client.Core.NodeLabel.Path("Readiness")).GetComponent<GameText>();
                Assert.That(health.text, Is.EqualTo(unit.CurrentHealth + "/" + unit.MaximumHealth));
                Assert.That(health.font, Is.SameAs(readiness.font), "行动顺序血量应使用常规字形，避免套用底部大号血量的粗数字。");
                Assert.That(health.fontStyle, Is.EqualTo(TMPro.FontStyles.Normal));
                Assert.That(health.fontSize, Is.EqualTo(24f));
                shadow ??= health.fontSharedMaterial;
                Assert.That(health.fontSharedMaterial, Is.SameAs(shadow));
                Assert.That(shadow, Is.Not.SameAs(readiness.fontSharedMaterial));
                Assert.That(shadow.IsKeywordEnabled("UNDERLAY_ON"), Is.True);
                Assert.That(shadow.GetFloat("_UnderlayOffsetY"), Is.LessThan(0f));
                Assert.That(shadow.GetColor("_UnderlayColor").a, Is.InRange(.1f, .65f));
            }
        }

        [Test]
        public void ExpandedBackdropUsesTheOriginalTranslucentGradientBand()
        {
            root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details Button"))
                .GetComponent<GameButton>().onClick.Invoke();
            Invoke("Tick", 2f);
            var image = details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Details Background")).GetComponent<Image>();
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(image.sprite), Is.EqualTo("_grow_s_white"));
            Assert.That(image.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(image.sprite.border, Is.EqualTo(new Vector4(6, 74, 6, 32)));
            Assert.That(image.rectTransform.localEulerAngles.z, Is.EqualTo(90f).Within(.01f));
            Assert.That(image.pixelsPerUnitMultiplier, Is.EqualTo(1f / 8.25f).Within(.0001f));
            Assert.That((Color32)image.color, Is.EqualTo(new Color32(23, 29, 35, 255)));
            Assert.That(image.raycastTarget, Is.False);
        }

        [Test]
        public void DetailsUsesOriginalRowStructureAndOutsideClickClosesIt()
        {
            var button = root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details Button")).GetComponent<GameButton>();
            button.onClick.Invoke();
            Assert.That(details.gameObject.activeSelf, Is.True);
            var row = details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Rows/" + snapshot.CurrentActorId));
            Assert.That(row, Is.Not.Null, "Original details expand the left portrait queue into rows.");
            Assert.That(row.Find(global::AstralOath.Client.Core.NodeLabel.Path("Readiness")).GetComponent<GameText>().text, Does.Contain("100"));
            Assert.That(row.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skill 1")).GetComponent<Image>().sprite, Is.Not.Null);
            Assert.That(row.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skill 2")).GetComponent<Image>().sprite, Is.Not.Null);
            Assert.That(row.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skill 3")).GetComponent<Image>().sprite, Is.Not.Null);
            details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Close Surface")).GetComponent<GameButton>().onClick.Invoke();
            Assert.That(details.gameObject.activeSelf, Is.False);
        }


        [Test]
        public void DetailStatusRowsHidePhantomTurnsAndRestoreOrdinaryBuffDigitsOnReuse()
        {
            (turnHud as IDisposable)?.Dispose();
            var sprites = AssetDatabase.FindAssets("t:Sprite", new[] { Module + "Res/Textures/Hud" })
                .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Sprite>)
                .Where(sprite => sprite).GroupBy(sprite => SourceAssetKey.Of(sprite))
                .ToDictionary(group => group.Key, group => group.First());
            var profile = AssetDatabase.LoadAssetAtPath<BattleUnitPresentationProfile>(Module + "Res/Configs/UnitPresentation.asset");
            Assert.That(profile, Is.Not.Null);
            object art = typeof(BattleUnitPresentationProfile).GetMethod("CreateStatusArt", PrivateInstance).Invoke(profile, null);
            turnHud = Activator.CreateInstance(hudType, PrivateInstance, null, new object[]
            {
                root.GetComponent<BindingMap>(), (Func<BattleUnitSnapshot, string>)(unit => unit.NameKey),
                sprites, null, null, null, null, art
            }, null);
            Invoke("Refresh", snapshot);
            details = root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details"));
            root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details Button"))
                .GetComponent<GameButton>().onClick.Invoke();
            Invoke("Tick", 2f);
            Assert.That(details.gameObject.activeSelf, Is.True);
            var current = snapshot.Units.First(unit => unit.Slot.Side == BattleSide.Ally);
            var row = details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Rows/" + current.InstanceId));
            Assert.That(row, Is.Not.Null);
            var portraitsById = (System.Collections.IDictionary)hudType.GetField("portraits", PrivateInstance).GetValue(turnHud);
            var portrait = portraitsById[current.InstanceId];
            object rowView = portrait.GetType().GetProperty("Detail", PrivateInstance).GetValue(portrait);
            var update = rowView.GetType().GetMethod("Update", PrivateInstance);
            var catalog = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(Module + "Configs/battle-catalog.json"));
            var hero = catalog.heroes.Single(entry => entry.id == current.DefinitionId);
            BattleUnitSnapshot WithStatus(BattleStatusKind kind, int turns) => BattlePresentationWire.Unit(
                current.InstanceId, hero, current.Level, current.Element, current.Slot, current.Form, current.Stats,
                current.CurrentHealth, current.ReadinessBp, current.Cooldowns.ToDictionary(pair => pair.Key, pair => pair.Value),
                new[] { BattlePresentationWire.Status(kind, turns, 0, "fixture", 1) }, current.Resource?.Amount ?? 0,
                current.InjuryAmount, current.OpeningAttackBonus, current.IsExtinct, current.LethalProtectionConsumed);
            var attack = WithStatus(BattleStatusKind.AttackUp, 2);
            update.Invoke(rowView, new object[] { attack, current.ReadinessBp, true });
            var icon = row.Find(global::AstralOath.Client.Core.NodeLabel.Path("States/Status 1")).GetComponent<Image>();
            var numeral = icon.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Turns")).GetComponent<GameText>();
            Assert.That(icon.isActiveAndEnabled, Is.True);
            Assert.That(SourceAssetKey.Of(icon.sprite), Is.EqualTo("stic_att_up"));
            Assert.That(numeral.text, Is.EqualTo("2"), "An ordinary timed status must retain its visible duration.");

            var phantom = WithStatus(BattleStatusKind.Phantom, 1);
            update.Invoke(rowView, new object[] { phantom, current.ReadinessBp, true });
            Assert.That(icon.isActiveAndEnabled, Is.True, "Phantom must remain inspectable and visible in the real detail row.");
            Assert.That(SourceAssetKey.Of(icon.sprite), Is.EqualTo("stic_illusion_aura"));
            Assert.That(numeral.text, Is.Empty, "The detail row must use the same no-turn-numeral presentation as the overhead icon.");
            Assert.That(phantom.GetStatus(BattleStatusKind.Phantom).RemainingTurns, Is.EqualTo(1));

            update.Invoke(rowView, new object[] { attack, current.ReadinessBp, true });
            Assert.That(SourceAssetKey.Of(icon.sprite), Is.EqualTo("stic_att_up"));
            Assert.That(numeral.text, Is.EqualTo("2"), "Reusing a Phantom slot for a timed status restores the correct numeral.");
            update.Invoke(rowView, new object[] { phantom, current.ReadinessBp, true });
            Assert.That(numeral.text, Is.Empty, "Reusing the same slot cannot leak an old duration onto Phantom.");
        }

        [Test]
        public void DetailRowsInspectCurrentSkillAndStatusAndDismissWhenClosed()
        {
            (turnHud as IDisposable)?.Dispose();
            var sprites = AssetDatabase.FindAssets("t:Sprite", new[] { Module + "Res/Textures/Hud" })
                .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Sprite>)
                .Where(sprite => sprite).GroupBy(sprite => global::AstralOath.Client.Common.SourceAssetKey.Of(sprite)).ToDictionary(group => group.Key, group => group.First());
            var profile = AssetDatabase.LoadAssetAtPath<BattleUnitPresentationProfile>(Module + "Res/Configs/UnitPresentation.asset");
            object art = typeof(BattleUnitPresentationProfile).GetMethod("CreateStatusArt", PrivateInstance).Invoke(profile, null);
            BattleUnitSnapshot inspectedUnit = null;
            Image inspectedIcon = null;
            int inspectedIndex = -1, closed = 0;
            BattleStatusSnapshot inspectedStatus = null;
            Action<BattleUnitSnapshot, int, Image> skill = (unit, index, icon) =>
            {
                inspectedUnit = unit;
                inspectedIndex = index;
                inspectedIcon = icon;
            };
            Action<BattleStatusSnapshot, Image> status = (snapshotStatus, icon) =>
            {
                inspectedStatus = snapshotStatus;
                inspectedIcon = icon;
            };
            turnHud = Activator.CreateInstance(hudType, PrivateInstance, null, new object[]
            {
                root.GetComponent<BindingMap>(), (Func<BattleUnitSnapshot, string>)(unit => unit.NameKey), sprites, null,
                skill, status, (Action)(() => closed++), art
            }, null);
            Invoke("Refresh", snapshot);

            var current = snapshot.GetUnit(snapshot.CurrentActorId);
            details = root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details"));
            root.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Combat Readiness/Live Readiness/Readiness Details Button")).GetComponent<GameButton>().onClick.Invoke();
            var row = details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Rows/" + current.InstanceId));
            var skillIcon = row.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skill 2")).GetComponent<Image>();
            Assert.That(skillIcon.raycastTarget, Is.True);
            skillIcon.GetComponent<GameLongPress>().Held.Invoke();
            Assert.That(inspectedUnit, Is.SameAs(current));
            Assert.That(inspectedIndex, Is.EqualTo(1));
            Assert.That(inspectedIcon, Is.SameAs(skillIcon));

            // Publish a new snapshot value through the detail row, as Refresh does on a new turn.
            var detail = turnHud.GetType().GetField("portraits", PrivateInstance).GetValue(turnHud) as System.Collections.IDictionary;
            var portrait = detail[current.InstanceId];
            var rowView = portrait.GetType().GetProperty("Detail", PrivateInstance).GetValue(portrait);
            BattleUnitSnapshot WithStatus(BattleStatusKind kind, int turns, int strength = 0) =>
                BattlePresentationWire.Monster(current.InstanceId,
                    new MonsterDefinition(current.DefinitionId, current.NameKey, current.Element, current.Form),
                    current.Level, MonsterRank.Normal, current.Slot, current.Stats, current.CurrentHealth,
                    current.ReadinessBp, current.Cooldowns.ToDictionary(pair => pair.Key, pair => pair.Value),
                    new[] { BattlePresentationWire.Status(kind, turns, strength, "fixture", 1) },
                    current.InjuryAmount, current.OpeningAttackBonus, current.IsExtinct, current.LethalProtectionConsumed);
            var updated = WithStatus(BattleStatusKind.DefenseDown, 2, 7000);
            var update = rowView.GetType().GetMethod("Update", PrivateInstance);
            update.Invoke(rowView, new object[] { updated, current.ReadinessBp, true });
            var statusIcon = row.Find(global::AstralOath.Client.Core.NodeLabel.Path("States/Status 1")).GetComponent<Image>();
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(statusIcon.sprite), Is.EqualTo("stic_def_dn"));
            statusIcon.GetComponent<GameLongPress>().Held.Invoke();
            Assert.That(inspectedStatus, Is.SameAs(updated.GetStatus(BattleStatusKind.DefenseDown)));
            Assert.That(inspectedStatus.Strength, Is.EqualTo(7000));
            Assert.That(inspectedIcon, Is.SameAs(statusIcon));

            var rebound = WithStatus(BattleStatusKind.Immunity, 1);
            update.Invoke(rowView, new object[] { rebound, current.ReadinessBp, true });
            statusIcon.GetComponent<GameLongPress>().Held.Invoke();
            Assert.That(inspectedStatus, Is.SameAs(rebound.GetStatus(BattleStatusKind.Immunity)));
            Assert.That(inspectedStatus.RemainingTurns, Is.EqualTo(1));
            skillIcon.GetComponent<GameLongPress>().Held.Invoke();
            Assert.That(inspectedUnit, Is.SameAs(rebound));

            details.Find(global::AstralOath.Client.Core.NodeLabel.Path("Close Surface")).GetComponent<GameButton>().onClick.Invoke();
            Assert.That(closed, Is.EqualTo(1));
        }

        [Test]
        public void PreviewSlimePortraitsMatchTheFourAuthoredModelSkins()
        {
            var names = new Dictionary<BattleElement, string>
            {
                { BattleElement.Fire, "m0001_s" }, { BattleElement.Ice, "m0002_s" },
                { BattleElement.Wind, "m0003_s" }, { BattleElement.Dark, "m0005_s" }
            };
            foreach (var unit in snapshot.Units.Where(unit => unit.DefinitionId == "preview.slime"))
            {
                var face = portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(unit.InstanceId + "/Face")).GetComponent<Image>();
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(face.sprite), Is.EqualTo(names[unit.Element]),
                    "The preview monster uses the original face matching its model skin, not a pet portrait.");
            }
        }

        private float Position(string id) => ((RectTransform)portraits.Find(global::AstralOath.Client.Core.NodeLabel.Path(id))).anchoredPosition.y;
        private object Invoke(string method, params object[] args) => hudType.GetMethod(method, PrivateInstance).Invoke(turnHud, args);

        [TearDown]
        public void TearDown()
        {
            (turnHud as IDisposable)?.Dispose();
            if (root) UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
#endif
