using System;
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
                if (!endpoint.IsLoopback || string.IsNullOrEmpty(player) || !player.StartsWith("TowerQA", StringComparison.Ordinal)
                    || api.Player?.displayName != player)
                    throw new InvalidOperationException("Use an isolated TowerQA guest on a loopback test server.");
                string output = Environment.GetEnvironmentVariable("ASTRAL_TOWER_BATTLE_CHECK_DIR");
                if (string.IsNullOrEmpty(output) || !Path.IsPathRooted(output))
                    throw new InvalidOperationException("An absolute capture directory is required.");
                Directory.CreateDirectory(output);
                string expected = Environment.GetEnvironmentVariable("ASTRAL_TOWER_BATTLE_OUTCOME") ?? "win";
                if (expected != "win" && expected != "loss") throw new ArgumentException("Expected win or loss.");
                var outcome = expected == "win" ? BattleOutcome.AllyVictory : BattleOutcome.EnemyVictory;
                Application.runInBackground = true;

                // StartupNavigation has already completed its normal home entry and started the daily attendance check.
                await Until(() => !openingAttendance);
                const string calendarPath = "/api/attendance/merurin";
                var firstCalendar = await ReadFeature<AttendanceCalendar>(calendarPath, null, ct);
                if (firstCalendar.canClaim || firstCalendar.claimedDays < 1)
                    throw new InvalidOperationException("Home did not finish today's attendance claim.");
                if (attendancePanel?.IsOpen == true)
                {
                    var firstPanel = AttendanceMap();
                    CheckStamps(firstPanel, firstCalendar.claimedDays);
                    await Capture("00-login-attendance");
                    firstPanel.Require<GameButton>("confirm").onClick.Invoke();
                    await Until(() => attendancePanel?.IsOpen != true);
                    Debug.Log("ASTRAL_TOWER_ATTENDANCE_LOGIN_OK days=" + firstCalendar.claimedDays);
                }
                var lobby=parent.GetComponentsInChildren<BindingMap>().Single(map=>map.name.Split('(')[0]=="HomeWindow");
                lobby.Require<GameButton>("feature.events").onClick.Invoke();
                await Until(() => !openingAttendance && attendancePanel?.IsOpen == true);
                var revisit = AttendanceMap();
                CheckStamps(revisit, firstCalendar.claimedDays);
                await Capture("00-events-attendance");
                revisit.Require<GameButton>("confirm").onClick.Invoke();
                await Until(() => attendancePanel?.IsOpen != true);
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
                var allies = roots.Single(root => root.name == "Units").transform.Find("Allies");
                var active = Enumerable.Range(0, allies.childCount).Where(i => allies.GetChild(i).gameObject.activeInHierarchy)
                    .Select(i => i + 1).ToArray();
                var positions = hud.SimulationSnapshot.Units.Where(u => u.Slot.Side == BattleSide.Ally)
                    .Select(u => u.Slot.Position).OrderBy(i => i).ToArray();
                if (!active.SequenceEqual(new[] {1,3,4}) || !positions.SequenceEqual(active))
                    throw new InvalidOperationException("The displayed formation differs from slots 1,3,4.");
                await Until(() => allies.GetComponentsInChildren<BattlePreviewActor>().All(actor =>
                    actor.GetComponentsInChildren<MeshFilter>().Any(mesh => mesh.sharedMesh && mesh.sharedMesh.vertexCount > 0)));
                await Capture("02-battle");
                Debug.Log("ASTRAL_TOWER_BATTLE_ENTRY_OK slots=1,3,4");

                // Use the HUD's normal world-target selection, which runs local input checks and sends a real command.
                while (hud.SimulationSnapshot.Outcome == BattleOutcome.InProgress)
                {
                    foreach (var unit in hud.SimulationSnapshot.Units.Where(u => u.Slot.Side == BattleSide.Enemy && u.IsAlive))
                        if (hud.TrySelectBattleTarget(unit.InstanceId)) break;
                    await Task.Delay(80, ct);
                }
                if (hud.SimulationSnapshot.Outcome != outcome) throw new InvalidOperationException("Unexpected battle outcome.");
                BindingMap result = null;
                await Until(() => result = roots.SelectMany(root => root.GetComponentsInChildren<BindingMap>())
                    .FirstOrDefault(map => map.gameObject.name == "BattleResult"));
                await Capture("03-" + expected);
                result.Require<GameButton>("details").onClick.Invoke();
                await Until(() => result.Require<GameObject>("statistics").activeInHierarchy);
                await Capture("04-statistics");
                result.Require<GameButton>("close").onClick.Invoke();
                result.Require<GameButton>("confirm").onClick.Invoke();
                await Until(() => !BattleOnlineLaunch.IsActive && tower.gameObject.activeInHierarchy &&
                    tower.Require<ScrollRect>("list").content.childCount > 0);
                var after = await ReadFeature<TowerPageDto>("/api/arena/tower", null, ct);
                int cleared = expected == "win" ? Math.Max(before.highestCleared, before.currentStage) : before.highestCleared;
                if (after.highestCleared != cleared || after.flags != before.flags - 1)
                    throw new InvalidOperationException("The stage progress or ticket balance did not match the outcome.");
                await Capture("05-return");
                Debug.Log("ASTRAL_TOWER_BATTLE_OK " + expected + " cleared=" + after.highestCleared);
                Application.Quit(0);

                BindingMap AttendanceMap() => attendancePanel.Parent.GetComponentsInChildren<BindingMap>()
                    .Single(map => map.name.Split('(')[0] == "MerurinAttendance");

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
                async Task Capture(string label)
                {
                    string path = Path.Combine(output, label + ".png");
                    if (File.Exists(path)) throw new IOException("Capture already exists: " + label);
                    await Task.Delay(400, ct);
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
