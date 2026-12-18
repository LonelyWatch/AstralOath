using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.Home;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        internal static bool DungeonCheckRequested => !Application.isEditor && Debug.isDebugBuild &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "-astral-dungeon-check") >= 0;

        // No token, player ID or player name is written to the proof, log or preferences.
        [Preserve] private sealed class DungeonCheckInput
        {
            internal string Id, Name, Output;
        }
        private static DungeonCheckInput dungeonCheckInput;

        private static GameAccountSession ReadDungeonCheckAccount(Uri address)
        {
            if (!DungeonCheckRequested) return null;
            string secret = Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_QA_TOKEN");
            string id = Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_QA_PLAYER_ID");
            string name = Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_QA_PLAYER_NAME");
            string output = Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_CHECK_DIR");
            foreach (string key in new[] { "ASTRAL_DUNGEON_QA_TOKEN", "ASTRAL_DUNGEON_QA_PLAYER_ID",
                "ASTRAL_DUNGEON_QA_PLAYER_NAME", "ASTRAL_DUNGEON_CHECK_DIR" })
                Environment.SetEnvironmentVariable(key, null);
            if (dungeonCheckInput != null || address == null || !address.IsLoopback ||
                !Guid.TryParseExact(id, "N", out _) || string.IsNullOrEmpty(secret) ||
                name?.StartsWith("DungeonQA", StringComparison.Ordinal) != true)
            {
                Application.Quit(1);
                throw new InvalidOperationException("Dungeon check requires one isolated authenticated loopback QA session.");
            }
            dungeonCheckInput = new DungeonCheckInput { Id = id, Name = name, Output = output };
            return new GameAccountSession(secret, id, name, "c1001");
        }

        internal async void StartDungeonCheck(CancellationToken lifetimeToken)
        {
            if (!DungeonCheckRequested) return;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
            deadline.CancelAfter(TimeSpan.FromMinutes(12));
            var run = new DungeonCheckRun(this, deadline.Token);
            try
            {
                await run.Run();
                Debug.Log("ASTRAL_DUNGEON_CHECK_OK stage=gold_1 realReceipt=true leave=stages");
                Application.Quit(0);
            }
            catch (Exception error)
            {
                // HTTP exception text and exception stacks can contain request details. Record only the type and step.
                run.Failed(error);
                Debug.LogError("ASTRAL_DUNGEON_CHECK_FAIL step=" + run.Step + " type=" + error.GetType().Name);
                try { await run.Cleanup(); }
                finally { Application.Quit(1); }
            }
            finally
            {
                run.Dispose();
                dungeonCheckInput = null;
            }
        }

        // Development-only UI driver. All writes are the ordinary player Start / Auto / Leave actions.
        // It never installs a fake service, receipt, snapshot or transition clock.
        [Preserve] private sealed class DungeonCheckRun : IDisposable
        {
            readonly StartupNavigation app;
            readonly CancellationToken ct;
            readonly JObject proof = new JObject { ["status"] = "running", ["stage"] = "gold_1",
                ["runtime"] = "native-development-player", ["http"] = true,
                ["audioHumanListening"] = false, ["visualComparison"] = "pending-human-review",
                ["screens"] = new JArray(), ["observedStates"] = new JArray() };
            readonly Dictionary<string, string> screenshots = new Dictionary<string, string>(StringComparer.Ordinal);
            readonly HashSet<string> phases = new HashSet<string>(StringComparer.Ordinal);
            string output;
            int errorCount;
            bool stopped, disposed;
            Task observer;
            GameObject held;
            PointerEventData heldPointer;
            BattleHudPreview host;
            string battleId;
            double battlePressed;
            public string Step { get; private set; } = "Guard";

            internal DungeonCheckRun(StartupNavigation app, CancellationToken ct) { this.app = app; this.ct = ct; }

            internal async Task Run()
            {
                var input = dungeonCheckInput;
                if (input == null || !app.endpoint.IsLoopback || app.api.Player?.id != input.Id ||
                    app.api.Player.displayName != input.Name || input.Name?.StartsWith("DungeonQA", StringComparison.Ordinal) != true ||
                    string.IsNullOrEmpty(app.currentPresentation?.ArchiveId) ||
                    SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                    throw new InvalidOperationException("Isolated account, loopback service and real signed graphics content are required.");
                if (Screen.width != 2348 || Screen.height != 1320)
                    throw new InvalidOperationException("The full comparison viewport must be 2348 by 1320.");
                output = CaptureDirectory(input.Output);
                proof["archive"] = app.currentPresentation.ArchiveId;
                proof["appVersion"] = Application.version;
                proof["graphics"] = SystemInfo.graphicsDeviceType.ToString();
                proof["width"] = Screen.width; proof["height"] = Screen.height;
                proof["startedUtc"] = DateTime.UtcNow.ToString("O");
                Application.runInBackground = true;
                Application.logMessageReceived += ObserveLog;
                SaveProof();

                Step = "HomeReady";
                await app.VerifyCalendarsAsync(ct, calendar => Click(calendar.Require<GameButton>("confirm")));
                if (BattleOnlineLaunch.IsActive) throw new InvalidOperationException("QA must start without an active battle.");
                var before = await Bounded(app.ReadFeature<DungeonPageDto>("/api/dungeons", null, ct));
                var stage = before.stages.Single(row => row.id == "gold_1");
                if (!DungeonSelection.CanEnter(stage, before.rank) || before.energy < stage.energyCost)
                    throw new InvalidOperationException("Externally prepared QA account cannot enter the unchanged gold_1 stage.");
                var squads = await Bounded(app.ReadFeature<DungeonSquadsDto>("/api/dungeons/squads", null, ct));
                var squad = squads.squads.Single(row => row.number == squads.selectedSquad);
                if (squad.heroInstanceIds.Length != 4 || squad.heroInstanceIds.Any(string.IsNullOrEmpty) ||
                    squad.heroInstanceIds.Distinct(StringComparer.Ordinal).Count() != 4)
                    throw new InvalidOperationException("Externally prepare the actual selected four-person dungeon squad.");
                proof["stagePrice"] = stage.energyCost;

                Step = "Directory";
                await Bounded(app.ShowDungeons(ct), 60);
                var menu = await WaitMap("DungeonMenu");
                await Shot("Directory");
                var category = ChildMap(menu, "Category" + Array.IndexOf(DungeonSelection.Categories, "gold"));
                Step = "Stages";
                await Click(category.Require<GameButton>("button"));
                await Until(() => Visible(menu.Require<GameObject>("stagePanel")));
                await Shot("Stages");
                Step = "Ready";
                double readyStart = Time.realtimeSinceStartupAsDouble;
                await Click(ChildMap(menu, "Difficulty1").Require<GameButton>("button"));
                var ready = await WaitMap("DungeonReady", 60);
                proof["readyVisibleMs"] = (Time.realtimeSinceStartupAsDouble - readyStart) * 1000;
                var formation = ready.Require<BindingMap>("formation");
                await Until(() => Hit(formation.Require<GameButton>("confirm")), 60);
                // The common Arena presenter owns separate live rendering stages; their meshes are not children of this UI.
                await Until(() => Enumerable.Range(0, 4).All(i => formation.Require<RawImage>("allyModel" + i).texture &&
                    formation.Require<RawImage>("allyModel" + i).isActiveAndEnabled && !formation.Require<Image>("allyFace" + i).enabled), 60);
                proof["readyModelSurfaces"] = 4;
                proof["readyModelsMs"] = (Time.realtimeSinceStartupAsDouble - readyStart) * 1000;
                var cost = formation.Require<GameText>("flagCost");
                cost.ForceMeshUpdate();
                if (cost.isTextTruncated || cost.isTextOverflowing || cost.textInfo.lineCount != 1)
                    throw new InvalidOperationException("The stage energy price is clipped.");
                proof["readyEnergy"] = cost.text;
                await Shot("Ready");

                Step = "Roster";
                var toggle = ready.Require<GameButton>("rosterToggle");
                await Click(toggle);
                await Until(() => !Visible(ready.Require<GameObject>("infoPanel")));
                await Shot("Roster");
                Step = "CollapseRoster";
                await Click(toggle);
                await Until(() => Visible(ready.Require<GameObject>("infoPanel")));
                await Shot("RosterClosed");

                Step = "Formation";
                await Click(formation.Require<GameButton>("formationEffects"));
                await Until(() => Visible(ready.Require<GameObject>("effectRoot")));
                await Shot("Formation");
                await Click(ready.Require<BindingMap>("effectPanel").Require<GameButton>("close"));
                await Until(() => !ready.Require<GameObject>("effectRoot").activeInHierarchy);

                Step = "Enemy";
                var enemy = ready.GetComponentsInChildren<BindingMap>().FirstOrDefault(map => map.name.StartsWith("Enemy", StringComparison.Ordinal) && map.name != "EnemyTemplate");
                if (!enemy) throw new InvalidOperationException("The real ready page did not bind enemies.");
                await Click(enemy.Require<GameButton>("button"));
                var information = await WaitMap("HeroInformation");
                await Shot("Enemy");
                var inspection = information.transform.Find(NodeLabel.Path("Battle Inspection"));
                if (!inspection) throw new InvalidOperationException("Real enemy information did not create the shared inspection panel.");
                int skills = 0;
                for (int i = 0; i < 3; i++)
                {
                    var button = information.Require<GameButton>("skill" + i);
                    if (!button.gameObject.activeInHierarchy) continue;
                    Step = "Skill" + i;
                    await Hold(button.gameObject, () => Visible(inspection.gameObject), "Skill" + i);
                    await Until(() => !Visible(inspection.gameObject)); skills++;
                }
                if (skills == 0) throw new InvalidOperationException("Real enemy details contain no inspectable skill.");
                proof["enemySkillsHeld"] = skills;
                Step = "CloseEnemy";
                await Click(information.Require<GameButton>("close"));
                await Until(() => app.informationPanel?.IsOpen != true);
                Step = "ReadyHold";
                var readyReward = ready.GetComponentsInChildren<BindingMap>().FirstOrDefault(map => map.name.StartsWith("Reward", StringComparison.Ordinal) && map.name != "RewardTemplate");
                if (!readyReward) throw new InvalidOperationException("The real ready reward row is absent.");
                await HoldGold(readyReward);
                await Shot("ReadyHoldOff");

                Step = "Guide";
                await Click(ready.Require<GameButton>("bossGuide"));
                var guide = ready.Require<BindingMap>("bossPanel");
                await Until(() => Visible(guide.gameObject));
                await Shot("Guide");
                Step = "GuideHold";
                await HoldGold(ChildMap(guide, "GuideReward0"));
                await Shot("GuideHoldOff");
                Step = "CloseGuide";
                await Click(guide.Require<GameButton>("close"));
                await Until(() => !ready.Require<GameObject>("bossRoot").activeInHierarchy);

                Step = "Start";
                double battleStart = battlePressed = Time.realtimeSinceStartupAsDouble;
                proof["readyBeforeStartMs"] = (battleStart - readyStart) * 1000;
                observer = ObserveBattle();
                await Click(formation.Require<GameButton>("confirm"));
                await Until(() => host && host.SimulationSnapshot != null && !app.startingDungeon &&
                    Hit(HudMap(host).Require<GameButton>("auto")), 90);
                battleId = app.dungeonBattleId;
                if (string.IsNullOrEmpty(battleId) || host.SimulationSnapshot.BattleId != battleId ||
                    host.SimulationSnapshot.Units.Count(unit => unit.Slot.Side == AstralOath.Shared.Battle.BattleSide.Ally) != 4)
                    throw new InvalidOperationException("The scene did not accept the actual four-person invitation.");
                proof["battleId"] = battleId;
                proof["battleInteractiveMs"] = (Time.realtimeSinceStartupAsDouble - battleStart) * 1000;
                await Shot("WaveOne");
                Step = "Auto";
                // This is the existing auto button, not an injected AI/command loop.
                await Click(HudMap(host).Require<GameButton>("auto"));
                await Until(() => (bool)ReadField(ReadField(host, "simulation"), "autoBattle"));

                if (proof["buttonToDispatchMs"] == null || proof["buttonToRevealMs"] == null ||
                    (double)proof["buttonToDispatchMs"] > (double)proof["buttonToRevealMs"])
                    throw new InvalidOperationException("The start click must be dispatched before the battle is revealed.");

                Step = "Mvp";
                var reward = await WaitMap("DungeonReward", 480);
                await Until(() => Hit(reward.Require<GameButton>("details")) && reward.Require<RawImage>("mvpImage").texture, 60);
                if (app.dungeonFinal?.BattleId != battleId || app.dungeonFinal.Outcome != AstralOath.Shared.Battle.BattleOutcome.AllyVictory)
                    throw new InvalidOperationException("A real authoritative ally victory is required; defeat is not substituted.");
                if (app.dungeonResultTask != null) await Bounded(app.dungeonResultTask, 60);
                stopped = true; await observer;
                foreach (string state in new[] { "EntryIdle", "EntryRun", "Encounter", "WaveRun", "Warning", "Boss", "Clear" })
                    if (!phases.Contains(state))
                    {
                        proof["missingPhase"] = state;
                        throw new InvalidOperationException("A required actual presentation phase was not observed: " + state);
                    }
                var receipt = await Bounded(app.ReadFeature<DungeonReceipt>("/api/dungeons/battles/" + battleId + "/result", null, ct));
                if (!receipt.finished || receipt.abandoned || receipt.id != battleId || receipt.outcome != (int)app.dungeonFinal.Outcome)
                    throw new InvalidDataException("The real terminal receipt does not match the completed scene.");
                proof["receiptFinished"] = true; proof["receiptOutcome"] = receipt.outcome;
                proof["lastEventSequence"] = app.dungeonFinal.LastEventSequence;
                await Shot("Mvp");
                Step = "ResultHold";
                var resultItem = reward.GetComponentsInChildren<BindingMap>().FirstOrDefault(map => map.name.StartsWith("Reward", StringComparison.Ordinal) && map.name != "RewardTemplate");
                if (!resultItem) throw new InvalidOperationException("No actual awarded reward row was bound.");
                await HoldGold(resultItem);

                Step = "Statistics";
                await Click(reward.Require<GameButton>("details"));
                var stats = await WaitMap("BattleResult");
                await Until(() => Visible(stats.Require<GameObject>("statistics")));
                await Task.Delay(650, ct);
                string[] pages = { "StatsAll", "StatsAmounts", "StatsSupport" };
                for (int tab = 0; tab < pages.Length; tab++)
                {
                    Step = pages[tab];
                    await Click(stats.Require<GameButton>("tab" + tab));
                    for (int i = 0; i < pages.Length; i++)
                        if (stats.Require<GameObject>("selected" + i).activeInHierarchy != (i == tab))
                            throw new InvalidOperationException("Actual statistics tab selection did not change.");
                    await Shot(pages[tab]);
                }
                Step = "CloseStatistics";
                await Click(stats.Require<GameButton>("close"));
                await Until(() => !stats);
                await Shot("MvpReturn");

                Step = "Terminal";
                await Click(reward.Require<GameButton>("confirm"));
                bool rankEarly = app.earlyDungeonRankId == battleId;
                proof["rankBeforeClear"] = rankEarly;
                bool rankPending = !rankEarly && receipt.rankUp?.IsValid == true;
                if (rankPending)
                {
                    Step = "RankUp";
                    await Until(() => FindMap("RankUp"));
                    if (Hit(FindMap("RankUp").Require<GameButton>("continue")))
                    {
                        await AcknowledgeRank(receipt.rankUp);
                        rankPending = false;
                    }
                }
                Step = "Terminal";
                BindingMap terminal = null;
                await Until(() => (terminal = ActiveMaps().FirstOrDefault(map => map.name.Split('(')[0] == "Terminal")) &&
                    Hit(terminal.Require<GameButton>("leave")), 30);
                foreach (string key in new[] { "leave", "lobby", "repeat", "next" })
                {
                    var button = terminal.Require<GameButton>(key);
                    if (!button.gameObject.activeInHierarchy || string.IsNullOrWhiteSpace(terminal.Require<GameText>(key + "Label").text))
                        throw new InvalidOperationException("A real terminal action is absent.");
                }
                if (app.dungeonBattleId != battleId || !BattleOnlineLaunch.IsActive || Visible(reward.gameObject))
                    throw new InvalidOperationException("The actual terminal did not replace MVP over its completed battlefield.");
                await Shot("Terminal");
                Step = "LeaveStages";
                await Click(terminal.Require<GameButton>("leave"));
                menu = await WaitMap("DungeonMenu", 45);
                await Until(() => !BattleOnlineLaunch.IsActive && !SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath).isLoaded &&
                    app.dungeonBattleId == null && Visible(menu.Require<GameObject>("stagePanel")) &&
                    !Visible(menu.Require<GameObject>("categoryPanel")), 45);
                if (rankPending) await AcknowledgeRank(receipt.rankUp);
                if (rankEarly && receipt.rankUp.currentCap > receipt.rankUp.previousCap) await AcknowledgeCap();
                Step = "LeaveStages";
                await Until(() => Hit(ChildMap(menu, "Difficulty1").Require<GameButton>("button")));
                var selectedType = ChildMap(menu, "Type" + Array.IndexOf(DungeonSelection.Categories.SelectMany(DungeonSelection.Types).ToArray(), "gold"));
                if (!selectedType.Require<GameObject>("selected").activeSelf ||
                    !ChildMap(menu, "Difficulty1").Require<GameObject>("selected").activeSelf ||
                    FindMap("DungeonReady") || FindMap("DungeonReward") || FindMap("Terminal"))
                    throw new InvalidOperationException("Leave did not return directly to the same actual type and selected difficulty.");
                await Shot("LeaveStages");
                // Time the next ready screen separately, without starting or paying for another run.
                Step = "RepeatReady";
                double repeatStart = Time.realtimeSinceStartupAsDouble;
                await Click(ChildMap(menu, "Difficulty1").Require<GameButton>("button"));
                var again = await WaitMap("DungeonReady", 60);
                proof["repeatVisibleMs"] = (Time.realtimeSinceStartupAsDouble - repeatStart) * 1000;
                var repeatTeam = again.Require<BindingMap>("formation");
                await Until(() => Hit(repeatTeam.Require<GameButton>("confirm")) &&
                    Enumerable.Range(0, 4).All(i => repeatTeam.Require<RawImage>("allyModel" + i).texture &&
                    repeatTeam.Require<RawImage>("allyModel" + i).isActiveAndEnabled &&
                    !repeatTeam.Require<Image>("allyFace" + i).enabled), 60);
                proof["repeatModelsMs"] = (Time.realtimeSinceStartupAsDouble - repeatStart) * 1000;
                await Shot("RepeatReady");
                await Click(again.Require<GameButton>("back"));
                menu = await WaitMap("DungeonMenu", 45);
                await Until(() => !FindMap("DungeonReady") && Visible(menu.Require<GameObject>("stagePanel")) &&
                    !SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath).isLoaded && !BattleOnlineLaunch.IsActive, 60);
                await Shot("RepeatReturn");
                foreach (var pair in screenshots) await Until(() => ValidPng(pair.Value), 15);
                Check();
                proof["status"] = "passed"; proof["leaveTarget"] = "same-type-difficulty";
                proof["endedUtc"] = DateTime.UtcNow.ToString("O"); SaveProof();
            }

            async Task AcknowledgeRank(RankUpReceipt rank)
            {
                Step = "RankUp";
                var notice = await WaitMap("RankUp");
                await Until(() => Hit(notice.Require<GameButton>("continue")));
                await Shot("RankUp");
                await Click(notice.Require<GameButton>("continue"));
                await Until(() => !notice);
                if (rank.currentCap <= rank.previousCap) return;
                await AcknowledgeCap();
            }

            async Task AcknowledgeCap()
            {
                Step = "RankCap";
                var cap = await WaitMap("FeatureNotice");
                await Shot("RankCap");
                await Click(cap.Require<GameButton>("dismiss"));
                await Until(() => !cap);
            }

            async Task HoldGold(BindingMap row)
            {
                var bag = await Bounded(app.ReadFeature<HeroGrowthBagState>("/api/inventory/growth", null, ct));
                string expected = bag.gold.ToString("N0", CultureInfo.InvariantCulture);
                await Hold(row.Require<GameButton>("button").gameObject, () =>
                {
                    var tip = FindMap("ItemTooltip");
                    return tip && Visible(tip.Require<GameObject>("tooltipOwnedFrame")) &&
                        tip.Require<GameText>("tooltipOwned").text.Contains(expected);
                }, Step);
                await Until(() => !ItemTooltip());
            }

            async Task ObserveBattle()
            {
                double lastHit = -1, rankStarted = -1;
                while (!stopped)
                {
                    Check();
                    host = UnityEngine.Object.FindObjectsOfType<BattleHudPreview>().FirstOrDefault(item => item.gameObject.scene.path == BattleOnlineLaunch.ScenePath);
                    if (host && host.SimulationSnapshot != null)
                    {
                        object simulation = ReadField(host, "simulation");
                        object transition = ReadField(simulation, "waveTransition");
                        if (host.SimulationSnapshot.Outcome == AstralOath.Shared.Battle.BattleOutcome.AllyVictory && !phases.Contains("Clear"))
                        {
                            if (lastHit < 0) lastHit = Time.realtimeSinceStartupAsDouble;
                            double seconds = Time.realtimeSinceStartupAsDouble - lastHit;
                            if (seconds >= .05 && phases.Add("FinalHit")) QueueShot("FinalHit");
                            if (seconds >= 1.2 && phases.Add("DeathTail")) QueueShot("DeathTail");
                        }
                        if ((bool)ReadField(simulation,"rankVisible"))
                        {
                            if (phases.Contains("Clear")) throw new InvalidOperationException("Late dungeon rank notice.");
                            if (rankStarted < 0) rankStarted = Time.realtimeSinceStartupAsDouble;
                            if (Time.realtimeSinceStartupAsDouble-rankStarted >= .9 && phases.Add("RankBeforeClear"))
                            {
                                if (!FindMap("RankUp")) throw new InvalidOperationException("Missing early rank panel.");
                                QueueShot("RankUp");
                            }
                        }
                        if (transition != null && phases.Contains("Clear") && ReadField(transition,"completed") == null &&
                            phases.Add("Handoff")) QueueShot("Handoff");
                        if (transition != null && ReadField(transition, "completed") != null)
                        {
                            bool arrival = (bool)ReadField(transition, "arrival");
                            int phase = (int)ReadField(transition, "phase");
                            float elapsed = (float)ReadField(transition, "elapsed");
                            if (!arrival && phase == 0 && elapsed >= 2.65f && phases.Add("RunEnd")) QueueShot("RunEnd");
                            if (!arrival && phase == 3 && elapsed >= 2.0f && phases.Add("Crest")) QueueShot("Crest");
                            string state = arrival ? phase == 4 ? "EntryIdle" : phase == 5 ? "EntryRun" : phase == 6 ? "Encounter" : null :
                                phase == 0 ? "WaveRun" : phase == 1 ? "Warning" : phase == 2 ? "Boss" : phase == 3 ? "Clear" : null;
                            float trackTime = elapsed;
                            if (!arrival && (phase == 1 || phase == 2)) trackTime = ((ISkeletonPlayer)ReadField(transition, "boss")).Time;
                            float sampleAt = arrival ? phase == 4 ? .25f : phase == 5 ? .45f : .20f :
                                phase == 0 ? .45f : phase == 1 ? .95f : phase == 2 ? 1.9f : .25f;
                            // Samples observe the live source track; they never tick, pause or change its phase.
                            if (state != null && trackTime >= sampleAt && phases.Add(state))
                            {
                                var sample = new JObject { ["state"] = state, ["phase"] = phase,
                                    ["phaseSeconds"] = elapsed, ["trackSeconds"] = trackTime, ["arrival"] = arrival,
                                    ["wave"] = host.SimulationSnapshot.Wave?.Index ?? 1,
                                    ["eventSequence"] = host.SimulationSnapshot.LastEventSequence,
                                    ["realtimeSeconds"] = Time.realtimeSinceStartupAsDouble };
                                ((JArray)proof["observedStates"]).Add(sample); QueueShot(state);
                            }
                        }
                    }
                    await Task.Yield();
                }
            }

            async Task Hold(GameObject target, Func<bool> opened, string name)
            {
                if (!target.GetComponent<GameLongPress>()) throw new InvalidOperationException("The actual control has no common hold gesture.");
                await Until(() => TryPointer(target, out heldPointer));
                held = target;
                ExecuteEvents.Execute<IPointerDownHandler>(target, heldPointer, ExecuteEvents.pointerDownHandler);
                try
                {
                    await Until(opened, 20); await Shot(name);
                }
                finally { ReleaseHold(); }
            }

            async Task Click(GameButton button)
            {
                PointerEventData pointer = null;
                await Until(() => CanClick(button) && TryPointer(button.gameObject, out pointer));
                ExecuteEvents.Execute<IPointerDownHandler>(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                try { await Task.Delay(60, ct); }
                finally { if (button) ExecuteEvents.Execute<IPointerUpHandler>(button.gameObject, pointer, ExecuteEvents.pointerUpHandler); }
                Check();
                if (!CanClick(button) || !Visible(button.gameObject) || !PointerHit(button.gameObject, pointer))
                    throw new InvalidOperationException("The real control stopped receiving pointer input before its click.");
                if (Step == "Start")
                    proof["buttonToDispatchMs"] = (Time.realtimeSinceStartupAsDouble - battlePressed) * 1000;
                ExecuteEvents.Execute<IPointerClickHandler>(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            }

            async Task<BindingMap> WaitMap(string name, int seconds = 25)
            {
                BindingMap value = null; await Until(() => (value = FindMap(name)) && Visible(value.gameObject), seconds); return value;
            }
            async Task Until(Func<bool> condition, int seconds = 20)
            {
                double until = Time.realtimeSinceStartupAsDouble + seconds;
                while (true)
                {
                    Check();
                    if (observer?.IsFaulted == true) await observer;
                    if (condition()) return;
                    if (Time.realtimeSinceStartupAsDouble >= until) throw new TimeoutException("The bounded real UI state was not reached.");
                    await Task.Delay(25, ct);
                }
            }
            async Task Bounded(Task work, int seconds = 25)
            {
                using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct);
                bound.CancelAfter(TimeSpan.FromSeconds(seconds));
                var cancellation = Task.Delay(Timeout.Infinite, bound.Token);
                if (await Task.WhenAny(work, cancellation) != work)
                {
                    // Navigation owns the real operation; observe a late fault without re-entering its UI.
                    _ = work.ContinueWith(task => { var ignored = task.Exception; }, CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                    ct.ThrowIfCancellationRequested();
                    throw new TimeoutException("The bounded real operation did not complete.");
                }
                bound.Cancel(); await work; Check();
            }
            async Task<T> Bounded<T>(Task<T> work, int seconds = 25)
            {
                await Bounded((Task)work, seconds); return await work;
            }
            async Task Shot(string name)
            {
                await Task.Delay(160, ct); Check(); Canvas.ForceUpdateCanvases(); QueueShot(name);
                await Until(() => ValidPng(screenshots[name]), 15);
            }
            void QueueShot(string name)
            {
                Check();
                if (screenshots.ContainsKey(name)) throw new IOException("A capture name was reused.");
                string path = Path.Combine(output, name + ".png");
                if (File.Exists(path)) throw new IOException("A capture already exists.");
                screenshots.Add(name, path);
                ScreenCapture.CaptureScreenshot(path);
                ((JArray)proof["screens"]).Add(new JObject { ["file"] = name + ".png", ["step"] = Step,
                    ["frame"] = Time.frameCount, ["realtimeSeconds"] = Time.realtimeSinceStartupAsDouble });
            }
            static bool ValidPng(string path)
            {
                if (!File.Exists(path) || new FileInfo(path).Length < 1024) return false;
                try
                {
                    using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    var header = new byte[24]; if (stream.Read(header, 0, 24) != 24) return false;
                    int Number(int at) => header[at] << 24 | header[at + 1] << 16 | header[at + 2] << 8 | header[at + 3];
                    if (header[0] != 137 || header[1] != 80 || header[2] != 78 || header[3] != 71 || Number(16) != 2348 || Number(20) != 1320) return false;
                    stream.Seek(-12, SeekOrigin.End); var end = new byte[12]; if (stream.Read(end, 0, 12) != 12) return false;
                    return end[0] == 0 && end[1] == 0 && end[2] == 0 && end[3] == 0 && end[4] == 73 && end[5] == 69 && end[6] == 78 && end[7] == 68;
                }
                catch (IOException) { return false; }
            }
            static BindingMap[] ActiveMaps() => UnityEngine.Object.FindObjectsOfType<BindingMap>();
            static BindingMap FindMap(string name) => ActiveMaps().FirstOrDefault(map => map.name.Split('(')[0] == name && Visible(map.gameObject));
            static BindingMap ChildMap(BindingMap parent, string name) => parent.GetComponentsInChildren<BindingMap>().Single(map => map.name == name);
            static BindingMap HudMap(BattleHudPreview value) => (BindingMap)ReadField(value, "hud");
            static object ReadField(object value, string name)
            {
                if (value == null) return null;
                var field = value.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (field == null) throw new MissingFieldException("A required read-only native observation member is absent.");
                return field.GetValue(value);
            }
            static bool ItemTooltip() => ActiveMaps().Any(map => map.name.Split('(')[0] == "ItemTooltip" && Visible(map.gameObject));
            static bool Visible(GameObject value)
            {
                if (!value || !value.activeInHierarchy) return false;
                float alpha = 1;
                for (Transform node = value.transform; node; node = node.parent)
                {
                    var group = node.GetComponent<CanvasGroup>();
                    if (group) { alpha *= group.alpha; if (group.ignoreParentGroups) break; }
                }
                return alpha >= .98f;
            }
            static bool CanClick(GameButton button) => button && button.isActiveAndEnabled && button.IsInteractable();
            static bool Hit(GameButton button) => CanClick(button) && TryPointer(button.gameObject, out _);
            static bool PointerHit(GameObject target, PointerEventData pointer)
            {
                if (EventSystem.current == null) return false;
                var hits = new List<RaycastResult>();
                EventSystem.current.RaycastAll(pointer, hits);
                return hits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerDownHandler>(hits[0].gameObject) == target;
            }
            // A popup's full-screen dismiss button sits behind the panel. Only use
            // a visible point where the real event system would deliver the press.
            static readonly Vector2[] Samples = { new Vector2(.5f, .5f), new Vector2(.05f, .5f),
                new Vector2(.95f, .5f), new Vector2(.5f, .05f), new Vector2(.5f, .95f) };
            static bool TryPointer(GameObject target, out PointerEventData pointer)
            {
                pointer = null;
                if (!target || !Visible(target) || EventSystem.current == null) return false;
                Canvas.ForceUpdateCanvases();
                var rect = (RectTransform)target.transform; var canvas = target.GetComponentInParent<Canvas>();
                var root = canvas ? canvas.rootCanvas : null;
                var camera = root && root.renderMode != RenderMode.ScreenSpaceOverlay ? root.worldCamera : null;
                var candidate = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left,
                    pointerId = -1, pointerPress = target, pointerEnter = target, eligibleForClick = true };
                foreach (var sample in Samples)
                {
                    var point = Rect.NormalizedToPoint(rect.rect, sample);
                    candidate.position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(point));
                    if (!PointerHit(target, candidate)) continue;
                    pointer = candidate;
                    return true;
                }
                return false;
            }
            static string CaptureDirectory(string requested)
            {
                if (string.IsNullOrWhiteSpace(requested) || !Path.IsPathRooted(requested) || requested.Any(c => c > 127 || c < 32))
                    throw new InvalidOperationException("A fresh absolute ASCII D-drive output directory is required.");
                string path = Path.GetFullPath(requested);
                bool artifact = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains(".artifacts", StringComparer.OrdinalIgnoreCase);
                bool dataRoot = path.StartsWith("D:\\AstralOathData\\", StringComparison.OrdinalIgnoreCase);
                if (!string.Equals(Path.GetPathRoot(path), "D:\\", StringComparison.OrdinalIgnoreCase) || (!artifact && !dataRoot) || path.Length > 160 ||
                    Directory.Exists(path) || File.Exists(path) || path == Path.GetPathRoot(path))
                    throw new InvalidOperationException("The capture directory must be unique, short and on the D drive.");
                for (string part = Path.GetDirectoryName(path); !string.IsNullOrEmpty(part); part = Path.GetDirectoryName(part))
                    if (Directory.Exists(part) && (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidOperationException("Linked capture paths are not allowed.");
                Directory.CreateDirectory(path); return path;
            }
            void Check()
            {
                ct.ThrowIfCancellationRequested();
                if (errorCount != 0) throw new InvalidOperationException("A real runtime error occurred during the check.");
            }
            void ObserveLog(string condition, string stack, LogType type)
            {
                if (battlePressed > 0 && type == LogType.Log &&
                    condition.StartsWith("ASTRAL_DUNGEON_REVEAL ", StringComparison.Ordinal))
                    proof["buttonToRevealMs"] = (Time.realtimeSinceStartupAsDouble - battlePressed) * 1000;
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errorCount++;
            }
            void ReleaseHold()
            {
                var target = held; var pointer = heldPointer;
                held = null; heldPointer = null;
                if (target && pointer != null)
                    ExecuteEvents.Execute<IPointerUpHandler>(target, pointer, ExecuteEvents.pointerUpHandler);
            }
            void SaveProof() { if (output != null) File.WriteAllText(Path.Combine(output, "DungeonCheck.json"), proof.ToString()); }
            internal void Failed(Exception error)
            {
                stopped = true; ReleaseHold();
                proof["status"] = "failed"; proof["step"] = Step; proof["failureType"] = error.GetType().Name;
                proof["runtimeErrorCount"] = errorCount; proof["endedUtc"] = DateTime.UtcNow.ToString("O");
                try { SaveProof(); } catch (Exception) { }
            }
            internal async Task Cleanup()
            {
                stopped = true; ReleaseHold();
                if (observer != null) try { await observer; } catch (Exception) { }
                app.informationPanel?.Dispose();
                app.dungeonResultScope?.Dispose();
                // Application shutdown owns any accepted QA battle. Do not mutate its receipt to manufacture cleanup success.
                BattleOnlineLaunch.HideSceneForShutdown();
            }
            public void Dispose()
            {
                if (disposed) return; disposed = true; stopped = true; ReleaseHold();
                Application.logMessageReceived -= ObserveLog;
            }
        }
    }
}
