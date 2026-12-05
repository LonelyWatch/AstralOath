#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class FrenzyUiProbe
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [UnityTest]
        public IEnumerator PanelEntersFromRightAndClosingCancelsThePresentation()
        {
            using var f = new Fixture(); f.Trace("Constructed"); f.Update(Match().Snapshot); f.Trace("FirstUpdate"); yield return null;
            var panel = f.Map.Require<RectTransform>("panel"); Vector2 resting = panel.anchoredPosition;
            Vector3 localRest = panel.localPosition, worldRest = panel.position;
            f.Trace("FirstFrameResting", resting);
            f.Click("toggle");
            f.Trace("Opened", resting);
            Assert.That(panel.anchoredPosition.x, Is.GreaterThan(resting.x + 100), "Original249.75..249.88 visibly slides in from the right.");
            Assert.That(panel.anchoredPosition.y, Is.EqualTo(resting.y));
            yield return new WaitForSecondsRealtime(.25f);
            f.Trace("CompletedBeforeExactAssertion", resting);
            Assert.That(PositionBits(panel.localPosition), Is.EqualTo(PositionBits(localRest)));
            Assert.That(PositionBits(panel.position), Is.EqualTo(PositionBits(worldRest)));
            f.ClickAt(new Vector2(2, 2)); yield return null;
            f.Trace("Closed", resting);
            f.Click("toggle");
            f.Update(Match(enabled: false).Snapshot);
            yield return new WaitForSecondsRealtime(.25f);
            f.Trace("HiddenBeforeExactAssertion", resting);
            Assert.That(f.Root.activeSelf, Is.False, "A late slide completion cannot reopen a hidden/closed battle UI.");
            f.Update(Match().Snapshot); yield return null; f.Click("toggle");
            yield return new WaitForSecondsRealtime(.25f);
            f.Trace("ReopenedBeforeExactAssertion", resting);
            Assert.That(PositionBits(panel.localPosition), Is.EqualTo(PositionBits(localRest)));
            Assert.That(PositionBits(panel.position), Is.EqualTo(PositionBits(worldRest)));
        }

        [UnityTest]
        public IEnumerator RealSnapshotRowsAndPanelHitsStayScopedAcrossReopening()
        {
            using var f = new Fixture();
            var match = Match(); f.Update(match.Snapshot); yield return null;
            Assert.That(f.Root.activeSelf, Is.True);
            Assert.That(f.Map.Require<GameText>("remaining").text, Is.EqualTo("9"));
            Assert.That(f.Map.Require<GameText>("stage").text, Is.EqualTo("0"));
            f.Click("toggle"); yield return new WaitForSecondsRealtime(.25f);
            Assert.That(f.Map.Require<GameObject>("tooltip").activeSelf, Is.True);
            f.Click("panelBlocker"); yield return null;
            Assert.That(f.Map.Require<GameObject>("tooltip").activeSelf, Is.True, "A panel click cannot fall through and close it.");
            f.ClickAt(new Vector2(2, 2)); yield return null;
            Assert.That(f.Map.Require<GameObject>("tooltip").activeSelf, Is.False);
            Assert.That(f.UnderlyingClicks, Is.Zero);
            f.Click("toggle"); yield return new WaitForSecondsRealtime(.25f);
            Assert.That(f.Map.Require<GameObject>("tooltip").activeSelf, Is.True, "Closing cannot leave unbound controls on reopening.");
            for (int turn = 1; turn <= 52; turn++)
            {
                Advance(match, (ulong)turn); f.Update(match.Snapshot);
                int stage = match.Snapshot.Frenzy.Stage.Stage;
                Assert.That(f.Map.Require<GameText>("stage").text, Is.EqualTo(stage.ToString(CultureInfo.InvariantCulture)));
                Assert.That(f.Map.Require<GameText>("remaining").text, Is.EqualTo(match.Snapshot.Frenzy.TurnsUntilNextStage?.ToString(CultureInfo.InvariantCulture) ?? "0"));
                var current = match.Snapshot.Frenzy.Stage; var next = match.Snapshot.Frenzy.NextStage ?? current;
                foreach (var row in new[] {
                    ("Attack", current.AttackBonusBp, next.AttackBonusBp),
                    ("Effectiveness", current.EffectivenessBonusBp, next.EffectivenessBonusBp),
                    ("Health", current.MaximumHealthReductionBp, next.MaximumHealthReductionBp),
                    ("Healing", current.HealingReductionBp, next.HealingReductionBp),
                    ("Barrier", current.BarrierReductionBp, next.BarrierReductionBp) })
                {
                    Assert.That(f.Map.Require<GameText>("current" + row.Item1).text, Is.EqualTo(Percent(row.Item2)));
                    Assert.That(f.Map.Require<GameText>("next" + row.Item1).text, Is.EqualTo(Percent(row.Item3)));
                }
                Assert.That(f.Map.Require<GameObject>("tooltip").activeSelf, Is.True, "An authoritative update must not close the information panel.");
            }
            Assert.That(f.Map.Require<Image>("flame").fillAmount, Is.EqualTo(1f));
            Assert.That(f.Map.Require<GameObject>("nextClock").activeSelf, Is.False);
            Assert.That(f.Map.Require<GameText>("nextTitle").text, Is.EqualTo(f.Label("battle.frenzy.maximum")));
            f.Update(Match(enabled: false).Snapshot); Assert.That(f.Root.activeSelf, Is.False);
            f.Update(match.Snapshot); yield return null; f.Click("toggle"); yield return new WaitForSecondsRealtime(.25f);
            Assert.That(f.Map.Require<GameObject>("tooltip").activeSelf, Is.True, "No-profile hide/show must rebind the toggle.");
            var terminal = Match(maxTurns: 1); Advance(terminal, 1); f.Update(terminal.Snapshot);
            Assert.That(f.Root.activeSelf, Is.False, "Terminal result removes both counter and modal hit surfaces.");
            Assert.That(f.Root.GetComponentsInChildren<AudioSource>(true), Is.Empty, "The fixture cannot emit audio or load battle actors.");
            var root = f.Root; f.Close(); yield return null; Assert.That(root == null, Is.True);
        }

        [UnityTest]
        public IEnumerator NativeCardAndCounterRemainUniformAtFourRatiosAndDuringResize()
        {
            using var f = new Fixture(); var match = Match(); f.Update(match.Snapshot); yield return null;
            var rows = new JArray();
            foreach (var size in new[] { new Vector2(1920, 1080), new Vector2(2464, 1200), new Vector2(3440, 1440), new Vector2(1280, 1024), new Vector2(1920, 1080) })
            {
                f.Host.anchorMin = f.Host.anchorMax = Vector2.one * .5f; f.Host.sizeDelta = size;
                f.Update(match.Snapshot); Canvas.ForceUpdateCanvases(); yield return null;
                float scale = Mathf.Min(size.x / 1920f, size.y / 1080f);
                var counter = LocalBox(f.Map.Require<RectTransform>("counter"), f.Host);
                var panel = LocalBox(f.Map.Require<RectTransform>("panel"), f.Host);
                Assert.That(Vector2.Distance(counter.size, new Vector2(109.5f, 148.5f) * scale), Is.LessThan(.003f));
                Assert.That(Vector2.Distance(panel.size, new Vector2(672, 867) * scale), Is.LessThan(.003f));
                Assert.That(Mathf.Abs(counter.xMax - (size.x / 2 - 13.5f * scale)), Is.LessThan(.003f));
                Assert.That(Mathf.Abs(counter.yMax - (size.y / 2 - 99f * scale)), Is.LessThan(.003f));
                rows.Add(new JObject { ["width"] = size.x, ["height"] = size.y, ["scale"] = scale,
                    ["counter"] = new JArray(counter.x, counter.y, counter.width, counter.height),
                    ["panel"] = new JArray(panel.x, panel.y, panel.width, panel.height),
                    ["counterFont"] = f.Map.Require<GameText>("remaining").fontSize,
                    ["noAudio"] = f.Root.GetComponentsInChildren<AudioSource>(true).Length == 0 });
            }
            string output = Environment.GetEnvironmentVariable("ASTRAL_FRENZY_UI_QA");
            if (!string.IsNullOrEmpty(output)) { Directory.CreateDirectory(output); File.WriteAllText(Path.Combine(output, "Geometry.json"), new JObject { ["method"] = "Actual small prefab + actual BattleMatch snapshots; no HTTP, models or sound.", ["rows"] = rows }.ToString()); }
        }

        sealed class Fixture : IDisposable
        {
            readonly BindingScope owner = new BindingScope(CancellationToken.None);
            readonly GameObject canvas; readonly GameObject eventRoot; readonly object binder;
            readonly GraphicRaycaster raycaster; readonly EventSystem events; readonly JObject copy;
            readonly JArray endTrace = new JArray();
            internal readonly RectTransform Host; internal readonly GameObject Root; internal readonly BindingMap Map;
            internal int UnderlyingClicks;
            internal Fixture()
            {
                canvas = new GameObject("FrenzyProbe", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.GetComponent<Canvas>().sortingOrder = 32000;
                raycaster = canvas.GetComponent<GraphicRaycaster>();
                events = EventSystem.current;
                if (!events) { eventRoot = new GameObject("FrenzyInput", typeof(EventSystem)); events = eventRoot.GetComponent<EventSystem>(); }
                var under = new GameObject("Underlying", typeof(RectTransform), typeof(Image), typeof(Button)); under.transform.SetParent(canvas.transform, false);
                Fill((RectTransform)under.transform); under.GetComponent<Button>().onClick.AddListener(() => UnderlyingClicks++);
                Host = (RectTransform)new GameObject("FrenzyHost", typeof(RectTransform)).transform; Host.SetParent(canvas.transform, false); Fill(Host);
                copy = JObject.Parse(File.ReadAllText("Config/BattleFrenzy/Copy.json"));
                var prefab = AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleFrenzy.prefab"); Assert.That(prefab, Is.Not.Null);
                Type type = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleFrenzyBinder", true);
                binder = Activator.CreateInstance(type, Flags, null, new object[] { Host, prefab, owner, (Func<string, string>)Label }, CultureInfo.InvariantCulture);
                Root = Host.GetChild(0).gameObject; Map = Root.GetComponent<BindingMap>();
            }
            internal string Label(string key) { string suffix = key.Substring("battle.frenzy.".Length); return (string)copy["frenzy" + char.ToUpperInvariant(suffix[0]) + suffix.Substring(1)]; }
            internal void Update(BattleSnapshot snapshot) => binder.GetType().GetMethod("Update", Flags).Invoke(binder, new object[] { snapshot });
            internal void Click(string key)
            {
                Canvas.ForceUpdateCanvases(); var rect = (RectTransform)Map.Require<GameButton>(key).transform;
                ClickAt(RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)), Map.Require<GameButton>(key).gameObject);
            }
            internal void ClickAt(Vector2 position, GameObject expected = null)
            {
                var pointer = new PointerEventData(events) { position = position, button = PointerEventData.InputButton.Left };
                var hits = new List<RaycastResult>(); raycaster.Raycast(pointer, hits);
                Assert.That(hits, Is.Not.Empty, "Actual GraphicRaycaster must resolve the live hit surface.");
                Assert.That(hits[0].gameObject, Is.SameAs(expected ? expected : Map.Require<GameButton>("dismiss").gameObject));
                ExecuteEvents.Execute(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
            }
            internal void Close() => owner.Dispose();
            internal void Trace(string phase, Vector2? expected = null)
            {
                var panel = Map.Require<RectTransform>("panel");
                var rest = (Vector2)binder.GetType().GetField("panelRest", Flags).GetValue(binder);
                var row = new JObject { ["phase"] = phase, ["frame"] = Time.frameCount,
                    ["realtime"] = Float(Time.realtimeSinceStartup), ["unscaledDelta"] = Float(Time.unscaledDeltaTime),
                    ["panelRest"] = Vector(rest), ["expected"] = expected.HasValue ? Vector(expected.Value) : JValue.CreateNull(),
                    ["actualMinusCachedRest"] = Vector(panel.anchoredPosition - rest),
                    ["exactlyEqualsCachedRest"] = panel.anchoredPosition.Equals(rest),
                    ["slidePresent"] = binder.GetType().GetField("slide", Flags).GetValue(binder) != null,
                    ["panel"] = RectState(panel), ["panelParent"] = RectState(panel.parent as RectTransform),
                    ["layout"] = RectState(Map.Require<RectTransform>("layout")),
                    ["root"] = RectState(Root.transform as RectTransform), ["host"] = RectState(Host) };
                endTrace.Add(row);
                TestContext.Progress.WriteLine("FrenzyEndTrace " + row.ToString(Newtonsoft.Json.Formatting.None));
                string output = Environment.GetEnvironmentVariable("ASTRAL_FRENZY_END_TRACE");
                if (!string.IsNullOrEmpty(output))
                {
                    Directory.CreateDirectory(output);
                    File.WriteAllText(Path.Combine(output, "EndTrace.json"), endTrace.ToString());
                }
            }
            static JObject Float(float value) => new JObject { ["r"] = value.ToString("R", CultureInfo.InvariantCulture),
                ["bits"] = BitConverter.ToUInt32(BitConverter.GetBytes(value), 0).ToString("X8", CultureInfo.InvariantCulture) };
            static JArray Vector(Vector2 value) => new JArray(Float(value.x), Float(value.y));
            static JArray Vector(Vector3 value) => new JArray(Float(value.x), Float(value.y), Float(value.z));
            static JToken RectState(RectTransform rect) => !rect ? JValue.CreateNull() : (JToken)new JObject {
                ["name"] = rect.name, ["instance"] = rect.GetInstanceID(), ["activeSelf"] = rect.gameObject.activeSelf,
                ["activeInHierarchy"] = rect.gameObject.activeInHierarchy, ["size"] = Vector(rect.rect.size),
                ["rectMin"] = Vector(rect.rect.min), ["rectMax"] = Vector(rect.rect.max),
                ["anchorMin"] = Vector(rect.anchorMin), ["anchorMax"] = Vector(rect.anchorMax),
                ["pivot"] = Vector(rect.pivot), ["ap"] = Vector(rect.anchoredPosition),
                ["sizeDelta"] = Vector(rect.sizeDelta), ["localPos"] = Vector(rect.localPosition),
                ["localScale"] = Vector(rect.localScale), ["worldPos"] = Vector(rect.position) };
            public void Dispose() { owner.Dispose(); if (canvas) Object.DestroyImmediate(canvas); if (eventRoot) Object.DestroyImmediate(eventRoot); }
        }

        static BattleMatch Match(bool enabled = true, int maxTurns = 200)
        {
            int[] thresholds = { 9, 18, 26, 34, 40, 46, 52 }, attack = { 0, 0, 1000, 3000, 5000, 7500, 10000 },
                hp = { 0, 0, 500, 1000, 1500, 2000, 3000 }, heal = { 0, 0, 1000, 2000, 3000, 5000, 7000 }, shield = { 0, 0, 1000, 2000, 4000, 6000, 9000 };
            var profile = enabled ? new BattleFrenzyRules("ui.fixture", thresholds.Select((n, i) => new BattleFrenzyStage(i + 1, n, attack[i], attack[i], hp[i], heal[i], shield[i]))) : null;
            BattleUnit Unit(string id, BattleSide side, int speed) => BattleUnit.CreateMonster(id,
                new MonsterDefinition("frenzy-ui", "frenzy.ui", BattleElement.Fire, new BattleUnitForm("base", "monster", new[] { "wait" })),
                new BattleSlot(side, 1), 1, MonsterRank.Normal, new BattleStats(20, 100, 10, speed));
            return new BattleMatch("frenzy.ui", 21, 42, new BattleFormation(new[] { Unit("a", BattleSide.Ally, 120), Unit("b", BattleSide.Enemy, 100) }), new Wait(), new BattleFlowRules(maxTurns: maxTurns, frenzy: profile));
        }
        static void Advance(BattleMatch match, ulong sequence)
        {
            var actor = match.Snapshot.GetUnit(match.Snapshot.CurrentActorId);
            string target = match.Snapshot.Units.First(u => u.Slot.Side != actor.Slot.Side).InstanceId;
            Assert.That(match.Submit(new BattleSkillCommand("frenzy.ui", 21, sequence, "ui-" + sequence, actor.InstanceId, "wait", target)).Status, Is.EqualTo(BattleCommandStatus.Accepted));
        }
        sealed class Wait : IBattleActionResolver
        {
            public bool TryResolve(BattleActionContext context, BattleSkillCommand command, BattleRandom random, out BattleActionResolution resolution)
            { resolution = new BattleActionResolution(Array.Empty<BattleChange>()); return true; }
        }
        static string Percent(int basisPoints) => (basisPoints / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%";
        static uint[] PositionBits(Vector3 p) => new[] { BitConverter.ToUInt32(BitConverter.GetBytes(p.x), 0),
            BitConverter.ToUInt32(BitConverter.GetBytes(p.y), 0), BitConverter.ToUInt32(BitConverter.GetBytes(p.z), 0) };
        static void Fill(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.sizeDelta = Vector2.zero; r.anchoredPosition = Vector2.zero; }
        static Rect LocalBox(RectTransform r, RectTransform relative) { var p = new Vector3[4]; r.GetWorldCorners(p); var a = relative.InverseTransformPoint(p[0]); var b = relative.InverseTransformPoint(p[2]); return Rect.MinMaxRect(a.x, a.y, b.x, b.y); }
    }
}
#endif
