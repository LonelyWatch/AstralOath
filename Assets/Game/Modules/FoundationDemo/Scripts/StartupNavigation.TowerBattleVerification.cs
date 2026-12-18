using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.Mail;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        internal static bool TowerBattleVerificationRequested => !Application.isEditor && Debug.isDebugBuild &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "-astral-tower-battle-check") >= 0;

        private static GameAccountSession ReadTowerVerificationAccount()
        {
            string secret=Environment.GetEnvironmentVariable("ASTRAL_TOWER_QA_TOKEN");
            Environment.SetEnvironmentVariable("ASTRAL_TOWER_QA_TOKEN",null);
            if (string.IsNullOrEmpty(secret)) return null;
            string id=Environment.GetEnvironmentVariable("ASTRAL_TOWER_QA_PLAYER_ID");
            string name=Environment.GetEnvironmentVariable("ASTRAL_ARENA_PLAYER_NAME");
            if (string.IsNullOrEmpty(id) || name?.StartsWith("TowerQA",StringComparison.Ordinal)!=true)
                throw new InvalidOperationException("Expected the ID and name of an isolated tower verification account.");
            return new GameAccountSession(secret,id,name,"c1001");
        }

        internal async void StartTowerBattleVerification(CancellationToken lifetimeToken)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
            deadline.CancelAfter(TimeSpan.FromMinutes(4));
            var ct = deadline.Token;
            try
            {
                string player = Environment.GetEnvironmentVariable("ASTRAL_ARENA_PLAYER_NAME");
                if (!endpoint.IsLoopback || Array.IndexOf(new[] {7853,7855,7866,7867,7868}, endpoint.Port) < 0
                    || string.IsNullOrEmpty(player) || !player.StartsWith("TowerQA", StringComparison.Ordinal)
                    || api.Player?.displayName != player)
                    throw new InvalidOperationException("Use an isolated TowerQA guest on a loopback test server.");
                string output = Environment.GetEnvironmentVariable("ASTRAL_TOWER_BATTLE_CHECK_DIR");
                if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output))
                    throw new InvalidOperationException("An absolute capture directory is required.");
                Directory.CreateDirectory(output);
                string expected = Environment.GetEnvironmentVariable("ASTRAL_TOWER_BATTLE_OUTCOME") ?? "win";
                bool openingLoss = expected == "opening-loss";
                if (!openingLoss && expected != "win" && expected != "loss") throw new ArgumentException("Expected win, loss or opening-loss.");
                var outcome = expected == "win" ? BattleOutcome.AllyVictory : BattleOutcome.EnemyVictory;
                Application.runInBackground = true;

                // StartupNavigation has already completed its normal home entry and started the daily attendance check.
                const string calendarPath = "/api/attendance/merurin";
                bool revisited = false;
                await VerifyCalendarsAsync(ct, calendar => CheckCalendar(calendar, "00-login-attendance"));
                var firstCalendar = await ReadFeature<AttendanceCalendar>(calendarPath, null, ct);
                if (firstCalendar.canClaim || firstCalendar.claimedDays < 1)
                    throw new InvalidOperationException("Home did not finish today's attendance claim.");
                Debug.Log("ASTRAL_TOWER_ATTENDANCE_LOGIN_OK days=" + firstCalendar.claimedDays);
                var lobby=parent.GetComponentsInChildren<BindingMap>().Single(map=>map.name.Split('(')[0]=="HomeWindow");
                lobby.Require<GameButton>("feature.events").onClick.Invoke();
                await Until(() => openingAttendance || attendancePanel?.IsOpen == true);
                await VerifyCalendarsAsync(ct, calendar => CheckCalendar(calendar, "00-events-attendance"));
                if (!revisited) throw new InvalidOperationException("Missing courier calendar on revisit.");
                var secondCalendar = await ReadFeature<AttendanceCalendar>(calendarPath, null, ct);
                if (secondCalendar.serviceDay != firstCalendar.serviceDay || secondCalendar.canClaim ||
                    secondCalendar.claimedDays != firstCalendar.claimedDays || secondCalendar.consecutiveDays != firstCalendar.consecutiveDays)
                    throw new InvalidOperationException("Reopening Events changed today's attendance.");
                Debug.Log("ASTRAL_TOWER_ATTENDANCE_REVISIT_OK days=" + secondCalendar.claimedDays);

                var roster = await ReadTowerRoster(ct);
                if (roster.Length < 3) throw new InvalidOperationException("The sparse-formation case requires three owned heroes.");
                var squad = new TowerSquadDto { number = 1, name = "TowerQA",
                    heroInstanceIds = new[] {roster[0].instanceId, "", roster[1].instanceId, roster[2].instanceId} };
                await ReadFeature<SquadNumber>("/api/arena/tower/squads/1", JsonUtility.ToJson(squad), ct, HttpMethod.Put);
                await ReadFeature<SquadNumber>("/api/arena/tower/squads/selected/1", null, ct, HttpMethod.Put);
                await OpenTower(ct);
                var tower = (await towerView.Get()).Root.GetComponent<BindingMap>();
                var before = await ReadFeature<TowerPageDto>("/api/arena/tower", null, ct);
                Debug.Log("ASTRAL_TOWER_CASE stage=" + before.currentStage + " expected=" + expected);
                await CheckWallet(AccountHeaderPage.Tower, before);
                await Capture("00a-opponents");
                var currentRow=tower.Require<ScrollRect>("list").content.Cast<Transform>()
                    .Select(row=>row.GetComponent<BindingMap>()).Single(row=>row.Require<GameObject>("selected").activeSelf);
                currentRow.Require<GameButton>("defender0").onClick.Invoke();
                BindingMap catalog=null;
                await Until(()=>informationPanel?.IsOpen==true && (catalog=informationPanel.Parent
                    .GetComponentsInChildren<BindingMap>().FirstOrDefault(map=>map.name.StartsWith("HeroInformation",StringComparison.Ordinal))));
                await Capture("00b-defender");
                catalog.Require<GameButton>("close").onClick.Invoke();
                if(!currentRow.Require<GameObject>("selected").activeSelf)throw new InvalidOperationException("Inspecting a defender changed the selected stage.");
                tower.Require<GameButton>("challenge").onClick.Invoke();
                var formation = tower.Require<GameObject>("overlay").GetComponent<BindingMap>();
                var launch = formation.Require<GameButton>("confirm");
                await Until(() => launch.isActiveAndEnabled && launch.interactable);
                await CheckWallet(AccountHeaderPage.TowerFormation, before);
                formation.Require<GameButton>("sort").onClick.Invoke();
                var filters=formation.Require<BindingMap>("filters");
                await Until(()=>filters.gameObject.activeInHierarchy);
                await Capture("01a-filters");
                filters.Require<GameButton>("close").onClick.Invoke();
                formation.Require<GameButton>("search").onClick.Invoke();
                var search=formation.Require<BindingMap>("searchPanel");
                await Until(()=>search.gameObject.activeInHierarchy);
                await Capture("01b-search");
                search.Require<GameButton>("dismiss").onClick.Invoke();
                await Capture("01-formation");
                launch.onClick.Invoke();
                await Until(() => returnToTower && SceneManager.GetActiveScene().path == BattleOnlineLaunch.ScenePath);
                var scene = SceneManager.GetActiveScene();
                var roots = scene.GetRootGameObjects();
                var hud = roots.SelectMany(root => root.GetComponentsInChildren<BattleHudPreview>()).Single();
                var allies = roots.Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Allies"));
                var battleAllies = hud.SimulationSnapshot.Units.Where(u => u.Slot.Side == BattleSide.Ally)
                    .OrderBy(u => u.Slot.Position).ToArray();
                var positions = battleAllies.Select(u => u.Slot.Position).ToArray();
                var living = battleAllies.Where(u => u.IsAlive).Select(u => u.Slot.Position).ToArray();
                var active = Enumerable.Range(1, allies.childCount).Where(pos => allies.GetChild(pos - 1).gameObject.activeInHierarchy).ToArray();
                if (!positions.SequenceEqual(new[] {1,3,4}) || active.Except(positions).Any() || living.Except(active).Any())
                    throw new InvalidOperationException($"Tower slots configured=[{string.Join(",",positions)}], alive=[{string.Join(",",living)}], visible=[{string.Join(",",active)}].");
                // The opening NPC turns may defeat a hero before the scene finishes loading.
                // Its frozen roster slot remains valid while its actor fades away.
                await Until(() => living.All(pos => allies.GetChild(pos - 1).GetComponentsInChildren<MeshFilter>()
                    .Any(mesh => mesh.sharedMesh && mesh.sharedMesh.vertexCount > 0)));
                await Capture("02-battle", openingLoss ? 0 : 400);
                Debug.Log("ASTRAL_TOWER_BATTLE_ENTRY_OK slots=1,3,4 alive=" + string.Join(",",living));

                BindingMap ResultPanel() => roots.SelectMany(root => root.GetComponentsInChildren<BindingMap>())
                    .FirstOrDefault(map => map.gameObject.name == global::AstralOath.Client.Core.NodeLabel.Format("BattleResult"));
                if (openingLoss)
                {
                    await Until(() => hud.IsPlayingSkill || ResultPanel());
                    if (!hud.IsPlayingSkill || ResultPanel()) throw new InvalidOperationException("Defeat appeared before the NPC opening skill played.");
                    await Capture("02a-opening-action", 0);
                    await Until(() => hud.IsPlayingAllyDeath || ResultPanel());
                    if (!hud.IsPlayingAllyDeath || ResultPanel()) throw new InvalidOperationException("Defeat appeared before an ally's death animation played.");
                    await Capture("02b-opening-death", 0);
                    await Until(() => hud.SimulationSnapshot.Outcome != BattleOutcome.InProgress);
                    // The shared simulation sequence includes the NPC's automatic commands.
                    if (hud.SimulationSnapshot.LastCommandSequence == 0 || hud.SimulationSnapshot.Units.Any(u => u.Slot.Side == BattleSide.Ally && u.IsAlive))
                        throw new InvalidOperationException("The NPC opening did not defeat the configured ally roster.");
                    Debug.Log($"ASTRAL_TOWER_OPENING_PRESENTED skill=true death=true playerCommands=0 automaticCommands={hud.SimulationSnapshot.LastCommandSequence}");
                }

                // Use the HUD's normal world-target selection, which runs local input checks and sends a real command.
                int playerCommands = 0;
                while (!openingLoss && hud.SimulationSnapshot.Outcome == BattleOutcome.InProgress)
                {
                    foreach (var unit in hud.SimulationSnapshot.Units.Where(u => u.Slot.Side == BattleSide.Enemy && u.IsAlive))
                        if (hud.TrySelectBattleTarget(unit.InstanceId)) { playerCommands++; break; }
                    await Task.Delay(80, ct);
                }
                if (!openingLoss && playerCommands == 0) throw new InvalidOperationException("The manual battle finished without accepting target input.");
                if (hud.SimulationSnapshot.Outcome != outcome) throw new InvalidOperationException("Unexpected battle outcome.");
                BindingMap result = null;
                await Until(() => result = ResultPanel());
                await Capture("03-" + expected);
                result.Require<GameButton>("details").onClick.Invoke();
                await Until(() => result.Require<GameObject>("statistics").activeInHierarchy);
                // Wait for the result frame and the staggered hero columns to finish entering.
                await Task.Delay(850, ct);
                var pages = new[] { "04-statistics", "04a-statistics-amounts", "04b-statistics-support" };
                var firstColumn = result.Require<BindingMap>("unit0");
                Sprite previousMetric = null;
                for (int tab = 0; tab < pages.Length; tab++)
                {
                    var button = result.Require<GameButton>("tab" + tab);
                    if (!button.IsActive() || !button.IsInteractable()) throw new InvalidOperationException("Statistics tab is unavailable: " + tab);
                    button.onClick.Invoke();
                    for (int i = 0; i < pages.Length; i++)
                    {
                        if (result.Require<GameObject>("selected" + i).activeInHierarchy != (i == tab))
                            throw new InvalidOperationException("Unexpected selected statistics tab: " + tab);
                    }
                    var metric = firstColumn.Require<Image>("icon0").sprite;
                    if (!metric || metric == previousMetric || firstColumn.Require<RectTransform>("track2").gameObject.activeSelf != (tab != 0))
                        throw new InvalidOperationException("Statistics columns did not change to page " + tab);
                    previousMetric = metric;
                    await Capture(pages[tab]);
                }
                result.Require<GameButton>("close").onClick.Invoke();
                await Until(() => !result.Require<GameObject>("statistics").activeInHierarchy);
                result.Require<GameButton>("confirm").onClick.Invoke();
                await Until(() => !BattleOnlineLaunch.IsActive && tower.gameObject.activeInHierarchy &&
                    tower.Require<ScrollRect>("list").content.childCount > 0);
                var after = await ReadFeature<TowerPageDto>("/api/arena/tower", null, ct);
                int cleared = expected == "win" ? Math.Max(before.highestCleared, before.currentStage) : before.highestCleared;
                if (after.highestCleared != cleared || after.flags != before.flags - 1)
                    throw new InvalidOperationException("The stage progress or ticket balance did not match the outcome.");
                await CheckWallet(AccountHeaderPage.Tower, after);
                await Capture("05-return");
                tower.Require<GameButton>("shop").onClick.Invoke();
                var shop = (await shopView.Get()).Root.GetComponent<BindingMap>();
                await Until(() => shop.gameObject.activeInHierarchy && shop.Require<ScrollRect>("list").content.childCount > 0 &&
                    shop.Require<GameText>("balance").text == after.conquestPoints.ToString("N0") &&
                    shop.Require<GameText>("gold").text == after.gold.ToString("N0") &&
                    shop.Require<GameText>("crystals").text == after.crystals.ToString("N0"));
                await Capture("06-shop-wallet");
                Debug.Log("ASTRAL_TOWER_WALLET_OK page=Shop conquest=" + after.conquestPoints + " gold=" + after.gold + " crystals=" + after.crystals);
                Debug.Log("ASTRAL_TOWER_BATTLE_OK " + expected + " cleared=" + after.highestCleared + " manualInputs=" + playerCommands);
                Application.Quit(0);

                async Task CheckCalendar(BindingMap calendar, string label)
                {
                    if (calendar.name.Split('(')[0] == "MerurinAttendance")
                    {
                        var status = await ReadFeature<AttendanceCalendar>(calendarPath, null, ct);
                        if (label == "00-events-attendance") revisited = true;
                        await Capture(label, 600);
                        CheckStamps(calendar, status.claimedDays);
                    }
                    else await Capture(label + "-rookie", 600);
                    calendar.Require<GameButton>("confirm").onClick.Invoke();
                }

                async Task CheckWallet(AccountHeaderPage page, TowerPageDto towerData)
                {
                    var summary = await ReadFeature<MailSummary>("/api/mail/summary", null, ct);
                    var wallet = summary.balances;
                    if (wallet == null || wallet.flags != towerData.flags || wallet.conquestPoints != towerData.conquestPoints ||
                        wallet.gold != towerData.gold || wallet.crystals != towerData.crystals)
                        throw new InvalidOperationException("Tower and account wallet disagreed on " + page);
                    var header = tower.GetComponentsInChildren<BindingMap>().Single(map => AccountHeader.TryGetPage(map, out var active) && active == page);
                    string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
                    bool VisibleValue(string key, string expectedValue)
                    {
                        var label = header.Require<GameText>(key + "Value");
                        if (!label.isActiveAndEnabled) return false;
                        label.ForceMeshUpdate();
                        return label.GetParsedText() == expectedValue;
                    }
                    await Until(() => VisibleValue("flags", Number(wallet.flags) + "/" + Number(wallet.flagCap)) &&
                        VisibleValue("conquest", Number(wallet.conquestPoints)) && VisibleValue("gold", Number(wallet.gold)) &&
                        VisibleValue("crystals", Number(wallet.crystals)));
                    Debug.Log($"ASTRAL_TOWER_WALLET_OK page={page} flags={wallet.flags}/{wallet.flagCap} conquest={wallet.conquestPoints} gold={wallet.gold} crystals={wallet.crystals}");
                }

                static void CheckStamps(BindingMap calendar, int claimedDays)
                {
                    for (int day = 1; day <= 28; day++)
                    {
                        var cell = calendar.Require<BindingMap>("day" + day);
                        if (cell.Require<GameObject>("stamp").activeSelf != (day <= claimedDays))
                            throw new InvalidOperationException("Unexpected attendance stamp at day " + day);
                    }
                }
                async Task Until(Func<bool> ready)
                {
                    while (!ready()) await Task.Delay(60, ct);
                }
                async Task Capture(string label, int settleMilliseconds = 400)
                {
                    string path = Path.Combine(output, label + ".png");
                    if (File.Exists(path)) throw new IOException("Capture already exists: " + label);
                    if (settleMilliseconds > 0) await Task.Delay(settleMilliseconds, ct);
                    Canvas.ForceUpdateCanvases();
                    ScreenCapture.CaptureScreenshot(path);
                    await Until(() => File.Exists(path) && new FileInfo(path).Length > 1024);
                }
            }
            catch (OperationCanceledException) when (lifetimeToken.IsCancellationRequested) { }
            catch (Exception error)
            {
                Debug.LogException(error);
                Application.Quit(1);
            }
        }
    }
}
