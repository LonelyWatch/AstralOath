#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using TestArt = global::AstralOath.Editor.TestCharacterArt;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ArenaTowerPageTests
    {
        [Serializable] private sealed class TowerCatalog { public CatalogStage[] stages; public TowerRankDto[] ranks; }
        [Serializable] private sealed class CatalogStage { public int stage,level,reward; public Defender[] defenders; }
        [Serializable] private sealed class Defender { public int slot,stars,awakenings; public string heroId; }
        [TestCase(1, "1")]
        [TestCase(10, "10")]
        [TestCase(60, "60")]
        public void SharedHeroLevelUsesOneBitmapTextWithSourceSpacing(int level, string digits)
        {
            const string root = "Assets/Game/Common/Res/";
            var original = AssetDatabase.LoadAssetAtPath<GameObject>(root + "Prefab/HeroLevelBadge.prefab");
            Assert.That(original, Is.Not.Null);
            var instance = Object.Instantiate(original);
            try
            {
                var map = instance.GetComponent<BindingMap>();
                HeroLevelBadgeBinder.Show(map, level);
                var value=map.Require<GameText>("value");
                Assert.That(value.enabled,Is.True);
                Assert.That(value.text,Is.EqualTo(digits));
                Assert.That(value.font.material.shader.name,Is.EqualTo("AstralOath/UI/SourceBitmapNumber"));
                var metrics=value.font.characterLookupTable['0'].glyph.metrics;
                float scale=value.fontSize/value.font.faceInfo.pointSize;
                Assert.That(metrics.width*scale,Is.EqualTo(26f*.55f).Within(.01f));
                Assert.That(metrics.horizontalAdvance*scale+value.characterSpacing*value.fontSize*.01f,Is.EqualTo(7.7f).Within(.01f));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void InterruptedChallengesKeepTheirIdAcrossReopenUntilResolved()
        {
            var server = new Uri("http://tower-fixture.invalid");
            string player = Guid.NewGuid().ToString("N");
            var team = new[] { "hero-a", "hero-b" };
            var first = TowerChallengeRequest.Resume(server, player, 1, team);
            var retry = TowerChallengeRequest.Resume(server, player, 1, team);
            var otherTeam = TowerChallengeRequest.Resume(server, player, 1, team.Reverse().ToArray());
            var otherStage = TowerChallengeRequest.Resume(server, player, 2, team);
            var otherPlayer = TowerChallengeRequest.Resume(server, player + "-second", 1, team);
            try
            {
                Assert.That(retry.Id, Is.EqualTo(first.Id));
                Assert.That(new[]{first.Id,otherTeam.Id,otherStage.Id,otherPlayer.Id}.Distinct().Count(),Is.EqualTo(4));
                retry.Complete();
                var fresh = TowerChallengeRequest.Resume(server, player, 1, team);
                try
                {
                    Assert.That(fresh.Id, Is.Not.EqualTo(first.Id));
                    first.Complete();
                    Assert.That(TowerChallengeRequest.Resume(server, player, 1, team).Id, Is.EqualTo(fresh.Id));
                }
                finally { fresh.Complete(); }
                Assert.That(TowerChallengeRequest.IsRejected("tower_stage_locked"), Is.True);
                Assert.That(TowerChallengeRequest.IsRejected("battle_presentation_changed"), Is.True);
                Assert.That(TowerChallengeRequest.IsRejected("request_timeout"), Is.False);
                Assert.That(TowerChallengeRequest.IsRejected("database_unavailable"), Is.False);
            }
            finally
            {
                first.Complete();
                otherTeam.Complete();
                otherStage.Complete();
                otherPlayer.Complete();
            }
        }

        private sealed class Assets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                string file = address == ArenaTower.Address ? "Res/Prefab/ArenaTower.prefab" : "Configs/arena-zh-hans.json";
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Arena/" + file));
            }
        }

        [UnityTest]
        public IEnumerator ScrollsToCurrentStageAndRoutesClearTeamAndOwnedFormationIndependently() => Exercise("c1062");

        [UnityTest]
        public IEnumerator TieriaShowsAnAnimatedModelAfterTakingAnOwnedSeat() => Exercise("c3021");

        // 读取与服务端共用的正式关卡表，按阵位生成对手。无参数，返回尚未注入玩家进度的竞技场页面数据。
        private static TowerPageDto ReadPage()
        {
            var catalog=JsonUtility.FromJson<TowerCatalog>(File.ReadAllText(FindTowerTable()));
            return new TowerPageDto { ranks=catalog.ranks, stages=catalog.stages.Select(stage=>
            {
                var team=stage.defenders.OrderBy(hero=>hero.slot).ToArray();
                return new TowerStageDto { stage=stage.stage,level=stage.level,reward=stage.reward,
                    heroIds=team.Select(hero=>hero.heroId).ToArray(), heroStars=team.Select(hero=>hero.stars).ToArray(),
                    heroAwakenings=team.Select(hero=>hero.awakenings).ToArray() };
            }).ToArray() };
        }

        // 验证原末关前后与新末关前后四种服务端快照。无参数，返回等待页面打开与领奖的测试协程。
        [UnityTest]
        public IEnumerator ExpansionUsesTheServerRangeAndUnlocksGoldFive()
        {
            var table = ReadPage();
            CollectionAssert.AreEqual(Enumerable.Range(1, 200), table.stages.Select(stage => stage.stage));
            var art = AssetDatabase.LoadAssetAtPath<ArenaDraftArt>("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset");
            var registry = new UIViewRegistry();
            registry.Register<ArenaTower>();
            var assets = new Assets();
            using var lifetime = new BindingScope(default);
            var characters = TestArt.Open(lifetime);
            var labels = ArenaLabels.LoadAsync(assets, lifetime, "zh-Hans", "ja");
            while (!labels.IsCompleted) yield return null;
            var locale = labels.GetAwaiter().GetResult();
            var size = ArenaReferenceCapture.Size(1920, 900);
            var output = Environment.GetEnvironmentVariable("ASTRAL_TOWER_CAPTURE_DIR");

            foreach (int cleared in new[] { 129, 130, 199, 200 })
            {
                table.highestCleared = cleared;
                table.currentStage = Math.Min(cleared + 1, table.stages.Length);
                table.playerRank = table.opponentRank = 70;
                table.flags = 5;
                table.playerName = "试炼者";
                table.scorePerClear = 10;
                table.score = cleared * table.scorePerClear;
                var tier = table.ranks.Last(rank => rank.requiredScore <= table.score);
                table.rankId = tier.rankId;
                table.division = tier.division;
                foreach (var stage in table.stages)
                {
                    stage.cleared = stage.stage <= cleared;
                    stage.unlocked = stage.stage <= table.currentStage;
                }
                // 模拟已领取银牌及以下的历史奖励，以便单独检查金牌首达红点。
                foreach (var rank in table.ranks)
                    rank.claimed = rank.skystones > 0 && rank.requiredScore <= Math.Min(table.score, 1800);

                using var render = new AnchorRenderScope(size);
                using var life = new BindingScope(lifetime.Token);
                using var windows = new WindowCoordinator(life.Token);
                var opening = registry.CreateAsync<ArenaTower>(assets, render.Root.transform, life);
                while (!opening.IsCompleted) yield return null;
                var view = opening.GetAwaiter().GetResult();
                var binder = new ArenaTowerBinder(view, locale, windows, _ => Task.FromResult(table),
                    null, null, null, characters, () => Task.CompletedTask, () => Task.CompletedTask,
                    () => Task.CompletedTask, _ => { }, draftArt: art);
                int requests = 0, walletUpdates = 0;
                binder.ClaimRank = (id, division, _) =>
                {
                    requests++;
                    var copy = JsonUtility.FromJson<TowerPageDto>(JsonUtility.ToJson(table));
                    var prize = copy.ranks.Single(rank => rank.rankId == id && rank.division == division);
                    prize.claimed = true;
                    copy.crystals += prize.skystones;
                    return Task.FromResult(copy);
                };
                binder.RefreshAccountWallet = _ => walletUpdates++;
                var show = windows.ShowPageAsync(binder.OpenAsync);
                while (!show.IsCompleted) yield return null;
                show.GetAwaiter().GetResult();
                yield return null;
                Canvas.ForceUpdateCanvases();
                var page = view.Root.GetComponent<BindingMap>();
                var list = page.Require<ScrollRect>("list");

                // 参数 stage 为关卡号，返回当前可见列表池中对应的绑定行。
                BindingMap Row(int stage) => list.content.Cast<Transform>().Where(node => node.gameObject.activeSelf)
                    .Select(node => node.GetComponent<BindingMap>())
                    .Single(row => row.Require<GameText>("label").text == string.Format(locale.Resolve("tower.stage"), stage));

                // 参数 name 为截图状态名，无返回值。常规测试未配置输出目录时不写图片。
                void Capture(string name)
                {
                    if (string.IsNullOrWhiteSpace(output) || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
                    render.Layer();
                    Canvas.ForceUpdateCanvases();
                    render.Capture(new AnchorRenderScope.Frame { state = name, crop = new Rect(0, 0, size.x, size.y) }, output, null);
                }

                bool finished = cleared == 200;
                var current = Row(table.currentStage);
                var rowRect = (RectTransform)current.transform;
                Assert.That(list.viewport.rect.Contains(list.viewport.InverseTransformPoint(rowRect.TransformPoint(rowRect.rect.center))), Is.True);
                Assert.That(current.Require<GameObject>("selected").activeSelf, Is.True);
                Assert.That(current.Require<GameButton>("choose").interactable, Is.True);
                Assert.That(current.Require<GameButton>("inspect").interactable, Is.EqualTo(finished));
                Assert.That(page.Require<GameButton>("challenge").interactable, Is.True);
                Assert.That(page.Require<GameText>("currentStage").text, Is.EqualTo(string.Format(locale.Resolve("tower.target"), table.currentStage)));
                Assert.That(page.Require<GameText>("stageReward").text.Contains("首通积分 +10"), Is.EqualTo(!finished));
                Capture(finished ? "Tower200Cleared" : "Tower" + table.currentStage);
                if (cleared < 199)
                {
                    Assert.That(Row(130).Require<GameButton>("inspect").interactable, Is.EqualTo(cleared == 130));
                    Assert.That(Row(131).Require<GameButton>("choose").interactable, Is.EqualTo(cleared == 130));
                    Assert.That(Row(table.currentStage + 1).Require<GameButton>("choose").interactable, Is.False);
                    continue;
                }

                Assert.That(page.Require<GameText>("rank").text, Is.EqualTo(finished ? "金牌V" : "银牌I"));
                Assert.That(page.Require<GameText>("progress").text, Is.EqualTo(finished ? "2,000 / 2,200" : "1,990 / 2,000"));
                Assert.That(page.Require<Image>("rankProgress").fillAmount, Is.EqualTo(finished ? 0f : .95f).Within(.001f));
                var dot = page.Require<BindingMap>("rankDot").gameObject;
                Assert.That(dot.activeSelf, Is.EqualTo(finished));
                page.Require<GameButton>("rankOpen").onClick.Invoke();
                yield return null;
                var panel = page.Require<BindingMap>("rankPanel");
                var gold = panel.Require<ScrollRect>("scroll").content.Cast<Transform>()
                    .Where(node => node.gameObject.activeSelf && node.name.StartsWith("DivisionRow", StringComparison.Ordinal))
                    .Select(node => node.GetComponent<BindingMap>()).Single(row => row.Require<GameText>("name").text == "金牌V");
                Assert.That(gold.Require<GameText>("threshold").text, Is.EqualTo("积分2000"));
                Assert.That(gold.Require<GameText>("value").text, Is.EqualTo("180"));
                Assert.That(gold.Require<GameText>("weeklySkystones").text, Is.EqualTo("300"));
                Assert.That(gold.Require<GameText>("weeklyMedals").text, Is.EqualTo("55"));
                var claim = gold.Require<GameButton>("claim");
                Assert.That(claim.interactable, Is.EqualTo(finished));
                if (!finished) continue;
                Capture("GoldVReward");
                claim.onClick.Invoke();
                yield return null;
                Assert.That(requests, Is.EqualTo(1));
                Assert.That(walletUpdates, Is.EqualTo(1));
                Assert.That(table.crystals, Is.EqualTo(180));
                Assert.That(gold.Require<Image>("tick").gameObject.activeSelf, Is.True);
                Assert.That(claim.interactable, Is.False);
                Assert.That(dot.activeSelf, Is.False);
                Capture("GoldVClaimed");
            }
        }

        private static IEnumerator Exercise(string secondHeroId)
        {
            var run = ExerciseAsync(secondHeroId);
            while (!run.IsCompleted) yield return null;
            run.GetAwaiter().GetResult();
        }

        // 演练段位、顶部奖励与编队交互。参数 secondHeroId（string）为测试英雄编号。返回 Task，完成时所有界面断言已执行。
        private static async Task ExerciseAsync(string secondHeroId)
        {
            bool checkTieria = secondHeroId == "c3021";
            const string module = "Assets/Game/Modules/Arena/";
            var art = AssetDatabase.LoadAssetAtPath<ArenaDraftArt>(module + "Configs/ArenaDraftArt.asset");
            Assert.That(art, Is.Not.Null);
            var table = ReadPage();
            table.highestCleared = 54; table.currentStage = 55; table.rankId = "bronze";
            table.score = 540; table.scorePerClear = 10; table.division = 3;
            JsonUtility.FromJsonOverwrite("{\"winStreak\":2,\"nextWinBonus\":2}", table);
            table.playerRank=7;table.opponentRank=70;table.flags=5; table.playerName="test";
            foreach (var stage in table.stages) { stage.cleared = stage.stage < 55; stage.unlocked = stage.stage <= 55; }
            var heroes = new[] { "c1001", "c1005", secondHeroId }.Select((id, i) => new TowerHeroDto {
                instanceId = "owned-" + i, heroId = id, level = 1, combatPower=1500+i*120,
                stars = i == 0 ? 3 : 4, slot = i + 1 }).ToArray();
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Arena tower fixture"), typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var cameraObject = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Arena tower capture camera"), typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            heroes[0].lockBadge = AssetDatabase.LoadAssetAtPath<global::AstralOath.Client.Home.HomeHeroArt>(
                "Assets/Game/Modules/Home/Configs/HomeHeroArt.asset").rosterLock;
            var size = ArenaReferenceCapture.Size(1920, 900);
            var target = RenderTexture.GetTemporary(size.x, size.y, 24);
            camera.targetTexture = target;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = ~(1 << 30);
            var layer = canvas.GetComponent<Canvas>();
            layer.renderMode = RenderMode.ScreenSpaceCamera;
            layer.worldCamera = camera; layer.planeDistance = 1;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920,1080); scaler.matchWidthOrHeight=1;
            int queried = 0, launched = 0, rooms = 0, shops = 0;
            var enteringBattle = new TaskCompletionSource<bool>();
            bool rejectFirstEntry = true;
            string notice = null;
            string[] formation = null;
            var saved=new TowerSquadsDto {selectedSquad=1,squads=Enumerable.Range(1,10)
                .Select(n=>new TowerSquadDto {number=n,name="",heroInstanceIds=new[]{"","","",""}}).ToArray()};
            int savedRows=0;
            TaskCompletionSource<TowerSquadsDto> delayedSelection=null;
            try
            {
                using var life = new BindingScope(default);
                using var windows = new WindowCoordinator(life.Token);
                var registry = new UIViewRegistry(); registry.Register<ArenaTower>();
                var assets = new Assets();
                var view = await registry.CreateAsync<ArenaTower>(assets, canvas.transform, life);
                var locale = await ArenaLabels.LoadAsync(assets, life, "zh-Hans", "ja");
                var binder = new ArenaTowerBinder(view,locale,windows,
                    _ => Task.FromResult(table),
                    (stage, _) => { queried=stage; return Task.FromResult(new TowerTeamDto {
                        stage=stage, heroes=heroes, defenderHeroIds=new[] {"c1001","c1005","c1062","c1002"} }); },
                    _ => Task.FromResult(heroes),
                    (stage, ids, _) => {
                        launched=stage.stage;
                        formation=ids;
                        if (!rejectFirstEntry) return enteringBattle.Task;
                        rejectFirstEntry=false;
                        return Task.FromException(new IOException("Test challenge unavailable."));
                    },
                    TestArt.Open(life),
                    () => Task.CompletedTask,
                    () => {rooms++; return Task.CompletedTask;},
                    () => {shops++; return Task.CompletedTask;}, s => notice=s, draftArt:art,
                    loadSquads:_=>delayedSelection?.Task??Task.FromResult(saved),
                    saveSquad:(s,_)=>{saved.squads[s.number-1]=s;savedRows++;return Task.CompletedTask;},
                    selectSquad:(n,_)=>{saved.selectedSquad=n;return Task.CompletedTask;},
                    addSquad:_=>{var n=saved.squads.Length+1;saved.squads=saved.squads.Concat(new[]{new TowerSquadDto {
                        number=n,name="",heroInstanceIds=new[]{"","","",""}}}).ToArray();saved.selectedSquad=n;return Task.FromResult(saved);});
                var prepare = typeof(ArenaTowerBinder).GetProperty("PrepareBattle");
                Assert.That(prepare, Is.Not.Null, "The editable formation must begin preparing the battle before confirm.");
                BindingScope preparationOwner = null;
                string[] prepared = null;
                int preparations = 0;
                prepare.SetValue(binder, (Action<BindingScope,string[]>)((owner, roster) =>
                {
                    preparationOwner = owner;
                    prepared = roster;
                    preparations++;
                }));
                TowerPageDto receipt = null;
                int posted = 0, walletUpdates = 0;
                var pending = new TaskCompletionSource<TowerPageDto>();
                binder.ClaimRank = (id,division,ct) =>
                {
                    posted++;
                    if (posted == 1) return Task.FromException<TowerPageDto>(new IOException("request_timeout"));
                    var copy = JsonUtility.FromJson<TowerPageDto>(JsonUtility.ToJson(table));
                    var prize = copy.ranks.Single(r => r.rankId == id && r.division == division);
                    prize.claimed = true;
                    copy.crystals += prize.skystones;
                    if (posted != 2) return Task.FromResult(copy);
                    receipt = copy;
                    return pending.Task;
                };
                binder.RefreshAccountWallet = _ => walletUpdates++;
                var rewardAssets = new PurchaseAudioTests.LocalAssets();
                registry.Register<AstralOath.Client.Mail.SingleItemReward>();
                var navigationType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("AstralOath.Client.FoundationDemo.StartupNavigation")).First(t => t != null);
                var navigation = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(navigationType);
                const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                navigationType.GetField("parent", fields).SetValue(navigation, canvas.transform);
                navigationType.GetField("views", fields).SetValue(navigation, registry);
                navigationType.GetField("assets", fields).SetValue(navigation, rewardAssets);
                navigationType.GetField("locale", fields).SetValue(navigation, locale);
                var grant = typeof(ArenaTowerBinder).GetProperty("RankGranted");
                grant?.SetValue(binder, Delegate.CreateDelegate(typeof(Action<Sprite, int, System.Threading.CancellationToken>),
                    navigation, navigationType.GetMethod("ShowRankReward", fields)));
                binder.LastBattleReward = JsonUtility.FromJson<TowerRewardDto>(
                    "{\"stage\":54,\"basePoints\":20,\"streakBonus\":1,\"creditedPoints\":21,\"winStreak\":2,\"scoreGain\":10}");
                await windows.ShowPageAsync(binder.OpenAsync);
                string previewed = null;
                var preview = new TaskCompletionSource<bool>();
                binder.ShowHero = (id, level, stars, awakenings, token) => { previewed = id; return preview.Task; };
                var page=view.Root.GetComponent<BindingMap>();
                var openRanks = page.Require<GameButton>("rankOpen");
                Assert.That(page.Require<GameText>("rank").text, Is.EqualTo("铜牌III"));
                Assert.That(page.Require<GameText>("progress").text, Is.EqualTo("540 / 600"));
                var dialog = page.Require<BindingMap>("rankPanel");
                Assert.That(dialog.Require<GameObject>("row").GetComponent<BindingMap>().Require<GameText>("weeklyMedals"), Is.Not.Null);
                var list=page.Require<ScrollRect>("list");
                var rows=list.content.Cast<Transform>().Where(t=>t.gameObject.activeSelf).Select(t=>t.GetComponent<BindingMap>()).ToArray();
                CollectionAssert.AreEqual(Enumerable.Range(1,200), table.stages.Select(entry => entry.stage));
                Assert.That(rows.Length,Is.InRange(5,7),"Reuse the same small set of populated opponent plates.");
                BindingMap StageRow(int stage) => rows.Single(r => r.Require<GameText>("label").text == string.Format(locale.Resolve("tower.stage"),stage));
                var season = page.transform.Find(NodeLabel.Path("Season profile/Season")).GetComponent<GameText>();
                season.ForceMeshUpdate();
                Assert.That(season.GetParsedText(), Is.EqualTo("逐风赛季\n第1期"));
                Assert.That(season.textInfo.lineCount, Is.EqualTo(2));
                Assert.That(season.isTextTruncated, Is.False);
                Assert.That(page.Require<GameText>("status").text, Is.EqualTo("第 54 关胜利　征服点 +21（基础 20，连胜 +1）　首通积分 +10"));
                var selectedReward = page.Require<GameText>("stageReward");
                Assert.That(selectedReward.text, Is.EqualTo("征服点 +20　连胜 +2\n首通积分 +10"));
                Assert.That(locale.Resolve("tower.formation_help"), Does.Not.Contain("首次获胜"));
                Assert.That(StageRow(55).Require<GameObject>("selected").activeSelf,Is.True);
                var fill = page.Require<Image>("rankProgress");
                Assert.That(fill.fillAmount, Is.EqualTo(.7f).Within(.001f), "铜牌 III 按 400 至 600 的区间填充");
                await Capture("00-tower-return");
                var summary = typeof(ArenaTowerBinder).GetMethod("RenderRankSummary",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                Assert.That(summary, Is.Not.Null);
                foreach (var (score, fraction, sample) in new[]
                    { (1800, 0f, "RankThreshold"), (100, .5f, "RankHalf"), (table.ranks.Last().requiredScore, 1f, null), (540, .7f, null) })
                {
                    var tier = table.ranks.Last(r => r.requiredScore <= score);
                    table.score = score; table.rankId = tier.rankId; table.division = tier.division;
                    summary.Invoke(binder, new object[] { table });
                    Assert.That(fill.fillAmount, Is.EqualTo(fraction).Within(.001f), $"段位进度 {score}");
                    if (sample != null) await Capture(sample);
                }
                Assert.That(page.Require<BindingMap>("rankDot").gameObject.activeSelf, Is.True);
                openRanks.onClick.Invoke();
                await AdvanceFrames(2);
                var rankScroll = dialog.Require<ScrollRect>("scroll");
                BindingMap Division(string name) => rankScroll.content.Cast<Transform>()
                    .Where(node => node.gameObject.activeSelf && node.name.StartsWith("DivisionRow",StringComparison.Ordinal))
                    .Select(node => node.GetComponent<BindingMap>()).Single(bind => bind.Require<GameText>("name").text == name);
                Assert.That(dialog.gameObject.activeInHierarchy, Is.True);
                Assert.That(Division("铜牌V").Require<GameButton>("claim").gameObject.activeSelf, Is.False);
                Assert.That(Division("铜牌II").Require<GameButton>("claim").interactable, Is.False);
                Assert.That(Division("铜牌III").Require<GameText>("threshold").text, Is.EqualTo("积分400"));
                Assert.That(Division("铜牌III").Require<GameText>("weeklySkystones").text, Is.EqualTo("180"));
                Assert.That(Division("铜牌III").Require<GameText>("weeklyMedals").text, Is.EqualTo("31"));
                Assert.That(Division("传说VI").Require<GameText>("value").text, Is.EqualTo("900"));
                Assert.That(Division("银牌V").Require<GameText>("weeklySkystones").text, Is.EqualTo("225"));
                Assert.That(Division("银牌V").Require<GameText>("weeklyMedals").text, Is.EqualTo("40"));
                await Capture("RanksAvailable");
                var bronze = Division("铜牌IV");
                foreach (var key in new[]{"weeklySkystones","weeklyMedals","value"})
                {
                    var amount=bronze.Require<GameText>(key);
                    Assert.That(amount.fontSharedMaterial.IsKeywordEnabled("UNDERLAY_ON"), Is.True, key);
                    Assert.That(amount.fontSize, Is.LessThanOrEqualTo(22), key);
                }
                var gift = bronze.Require<GameButton>("claim");
                Assert.That(bronze.GetComponentsInChildren<GameButton>(true),Is.EqualTo(new[] {gift}));
                Assert.That(gift.image.sprite.name,Is.EqualTo("ItembgStuff3"));
                Image WeeklyFrame(string key) => bronze.Require<GameText>(key).transform.parent.parent.GetComponent<Image>();
                Assert.That(WeeklyFrame("weeklySkystones").sprite.name,Is.EqualTo("ItembgStuff3"));
                Assert.That(WeeklyFrame("weeklyMedals").sprite.name,Is.EqualTo("ItembgStuff4"));
                var halo = bronze.Require<Image>("halo");
                Assert.That(halo.gameObject.activeInHierarchy && !halo.raycastTarget,Is.True);
                Assert.That(Division("铜牌II").Require<Image>("halo").gameObject.activeInHierarchy,Is.False);
                Assert.That(Division("铜牌V").Require<Image>("halo").gameObject.activeSelf,Is.False);
                await AdvanceFrames(12);
                await Capture("RanksGlow");
                if (!checkTieria && Environment.GetEnvironmentVariable("ASTRAL_RANK_MOTION") == "1")
                {
                    float start = Time.realtimeSinceStartup;
                    for (int sample = 0; sample < 52; sample++)
                    {
                        await Capture("Glow" + sample.ToString("D2"));
                        while (Time.realtimeSinceStartup < start + (sample+1) / 12f) await AdvanceFrames(1);
                    }
                }
                var caster = canvas.GetComponent<GraphicRaycaster>();
                var weeklyPress = MailPresentationTests.Press(caster, WeeklyFrame("weeklySkystones").rectTransform);
                MailPresentationTests.Release(caster,weeklyPress);
                Assert.That(posted, Is.Zero);
                Assert.That(dialog.gameObject.activeInHierarchy,Is.True);
                void TapStone()
                {
                    var tap = MailPresentationTests.Press(caster,bronze.Require<Image>("crystal").rectTransform);
                    Assert.That(tap.pointerClick,Is.SameAs(gift.gameObject));
                    MailPresentationTests.Release(caster,tap);
                }
                TapStone();
                Assert.That(gift.interactable && halo.gameObject.activeInHierarchy, Is.True);
                Assert.That(dialog.Require<GameText>("score").text, Is.EqualTo(locale.Resolve("tower.claim_error")));
                TapStone();
                Division("铜牌IV").Require<GameButton>("claim").onClick.Invoke();
                Assert.That(posted,Is.EqualTo(2));
                Assert.That(table.crystals,Is.Zero);
                Assert.That(rewardAssets.CueLoads, Is.Zero);
                var offset = rankScroll.content.anchoredPosition;
                pending.SetResult(receipt);
                await AdvanceFrames(2);
                Assert.That(table.crystals,Is.EqualTo(60));
                Assert.That(walletUpdates,Is.EqualTo(1));
                if (!checkTieria && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASTRAL_TOWER_CAPTURE_DIR")))
                {
                    float revealAt = Time.realtimeSinceStartup + .45f;
                    while (Time.realtimeSinceStartup < revealAt) await AdvanceFrames(1);
                }
                await Capture("RanksPartial");
                Assert.That(rewardAssets.CueLoads, Is.EqualTo(1));
                var topReward = canvas.GetComponentsInChildren<BindingMap>().Single(b => b.GetComponent<CanvasGroup>()
                    && b.GetComponentsInChildren<GameText>().Any(t => t.text == "天空石")
                    && b.GetComponentsInChildren<GameText>().Any(t => t.text == "60"));
                Assert.That(topReward.Require<GameText>("quantity").text, Is.EqualTo("60"));
                Assert.That(topReward.Require<Image>("icon").sprite, Is.SameAs(bronze.Require<Image>("crystal").sprite));
                var claimedTick = bronze.Require<Image>("tick");
                Assert.That(claimedTick.preserveAspect && claimedTick.GetComponent<UnityEngine.UI.Outline>() && !claimedTick.raycastTarget, Is.True);
                // CmCheckicon2 的可见像素为 x=6..31、y=4..21（从左上计），相对于 34×35 画布中心偏右上。
                var inkCenter = claimedTick.rectTransform.anchoredPosition +
                    Vector2.Scale(claimedTick.rectTransform.rect.size, new Vector2(2f / 34, 4.5f / 35));
                Assert.That(inkCenter.magnitude, Is.LessThan(1f));
                var amountTint = bronze.Require<GameText>("value").color;
                Assert.That(amountTint.r * amountTint.a, Is.InRange(.5f, .7f));
                Assert.That(rankScroll.content.anchoredPosition.y,Is.EqualTo(offset.y).Within(1));
                Assert.That(Division("铜牌IV").Require<Image>("tick").gameObject.activeInHierarchy, Is.True);
                Assert.That(halo.gameObject.activeSelf || gift.interactable,Is.False);
                Assert.That(Division("铜牌III").Require<Image>("halo").gameObject.activeInHierarchy,Is.True);
                dialog.Require<GameButton>("dismiss").onClick.Invoke();
                Assert.That(dialog.gameObject.activeSelf,Is.False);
                page.Require<GameButton>("rankInspect").onClick.Invoke();
                await AdvanceFrames(1);
                Division("铜牌IV").Require<GameButton>("claim").onClick.Invoke();
                Assert.That(posted,Is.EqualTo(2));
                Division("铜牌III").Require<GameButton>("claim").onClick.Invoke();
                Assert.That(walletUpdates,Is.EqualTo(2));
                Assert.That(rewardAssets.CueLoads, Is.EqualTo(2));
                Assert.That(table.crystals,Is.EqualTo(120));
                Assert.That(page.Require<BindingMap>("rankDot").gameObject.activeSelf, Is.False);
                Assert.That(Division("铜牌III").Require<Image>("halo").gameObject.activeSelf,Is.False);
                await Capture("RanksCollected");
                rankScroll.verticalNormalizedPosition = 1;
                await Capture("RanksTop");
                var legend = Division("传说I");
                foreach (var (key, expected) in new[] { ("value", "1,500"), ("weeklySkystones", "1,800") })
                {
                    var quantity = legend.Require<GameText>(key);
                    quantity.ForceMeshUpdate();
                    Assert.That(quantity.text, Is.EqualTo(expected), key);
                    Assert.That(quantity.font.name, Is.EqualTo("DinmedNumbers"), key);
                    Assert.That(quantity.fontSharedMaterial.mainTexture, Is.SameAs(quantity.font.atlasTexture), key);
                    var comma = quantity.textInfo.characterInfo[1];
                    Assert.That(comma.character, Is.EqualTo(','), key);
                    Assert.That(comma.fontAsset, Is.SameAs(quantity.font), key);
                    Assert.That(comma.isVisible, Is.True, key);
                    Assert.That(quantity.isTextTruncated, Is.False, key);
                }
                dialog.Require<GameButton>("dismiss").onClick.Invoke();
                Assert.That(StageRow(55).Require<GameObject>("selected").activeSelf,Is.True);
                StageRow(54).Require<GameButton>("defender0").onClick.Invoke();
                Assert.That(page.Require<GameText>("status").text, Is.EqualTo(string.Format(locale.Resolve("tower.stage_selected"), 54)));
                Assert.That(previewed, Is.Null, "The first press selects another available stage.");
                Assert.That(StageRow(54).Require<GameObject>("selected").activeSelf, Is.True);
                var defender=StageRow(54).Require<GameButton>("defender0");
                var face=StageRow(54).Require<Image>("portrait0");
                var tint=face.canvasRenderer.GetColor();
                var buttonTint=defender.targetGraphic.canvasRenderer.GetColor();
                defender.onClick.Invoke();
                Assert.That(previewed, Is.EqualTo(table.stages[53].heroIds[0]));
                for(int frame=0;frame<3;frame++)
                {
                    await AdvanceFrames(1);
                    Assert.That(face.canvasRenderer.GetColor(), Is.EqualTo(tint));
                    Assert.That(defender.targetGraphic.canvasRenderer.GetColor(), Is.EqualTo(buttonTint));
                }
                preview.SetResult(true);
                await AdvanceFrames(1);
                StageRow(55).Require<GameButton>("choose").onClick.Invoke();
                Canvas.ForceUpdateCanvases();
                var rt=(RectTransform)StageRow(55).transform;
                var center=list.viewport.InverseTransformPoint(rt.TransformPoint(rt.rect.center));
                Assert.That(list.viewport.rect.Contains(center), Is.True, "Current stage must be in the viewport.");
                Assert.That(Mathf.Abs(list.viewport.rect.center.y-center.y), Is.LessThan(2));
                var visible = rows.Where(row => {
                    var box = (RectTransform)row.transform;
                    var point = list.viewport.InverseTransformPoint(box.TransformPoint(box.rect.center));
                    return list.viewport.rect.Contains(point);
                }).ToArray();
                Assert.That(visible.Length,Is.EqualTo(3), "The source shows three complete opponent plates.");
                Assert.That(visible,Does.Contain(StageRow(55)));
                Assert.That(rt.rect.height,Is.EqualTo(162).Within(1));
                var badge=StageRow(55).Require<Image>("portrait0").GetComponentInParent<BindingMap>(true);
                Assert.That(badge, Is.Not.Null);
                var numbers=badge.Require<BindingMap>("level");
                Assert.That(badge.name,Is.EqualTo(global::AstralOath.Client.Core.NodeLabel.Format("HeroAvatar")));
                Assert.That(numbers.name,Is.EqualTo(global::AstralOath.Client.Core.NodeLabel.Format("HeroLevelBadge")));
                var stageLevel = numbers.Require<GameText>("value");
                Assert.That(stageLevel.isActiveAndEnabled, Is.True);
                Assert.That(stageLevel.text, Is.EqualTo(table.stages.Single(stage => stage.stage == 55).level.ToString("D2")));
                Assert.That(numbers.GetComponentsInChildren<GameText>(true).Length, Is.EqualTo(1));
                Assert.That(badge.Require<Image>("role").enabled,Is.True);
                Assert.That(StageRow(56).Require<GameButton>("choose").interactable, Is.False);
                Assert.That(StageRow(55).Require<GameButton>("inspect").interactable, Is.False);
                var entryOffset=list.verticalNormalizedPosition;
                list.verticalNormalizedPosition=0;
                list.onValueChanged.Invoke(list.normalizedPosition);
                var lastRow = StageRow(table.stages.Last().stage);
                var lastRect = (RectTransform)lastRow.transform;
                Assert.That(list.viewport.rect.Contains(list.viewport.InverseTransformPoint(lastRect.TransformPoint(lastRect.rect.center))), Is.True);
                Assert.That(lastRow.Require<GameButton>("choose").interactable, Is.False);
                Assert.That(lastRow.Require<GameButton>("inspect").interactable, Is.False);
                Assert.That(lastRow.Require<GameText>("state").text,
                    Is.EqualTo(string.Format(locale.Resolve("tower.row"), table.stages.Last().level, locale.Resolve("tower.locked"))));
                list.verticalNormalizedPosition=1;
                list.onValueChanged.Invoke(list.normalizedPosition);
                Assert.That(StageRow(1).Require<GameButton>("inspect").interactable,Is.True);
                StageRow(1).Require<GameButton>("choose").onClick.Invoke();
                Assert.That(page.Require<GameText>("currentStage").text, Is.EqualTo(string.Format(locale.Resolve("tower.target"), 1)));
                Assert.That(selectedReward.text, Is.EqualTo("征服点 +20　连胜 +2"));
                list.verticalNormalizedPosition=entryOffset;
                list.onValueChanged.Invoke(list.normalizedPosition);
                StageRow(55).Require<GameButton>("choose").onClick.Invoke();
                Assert.That(selectedReward.text, Is.EqualTo("征服点 +20　连胜 +2\n首通积分 +10"));
                selectedReward.ForceMeshUpdate();
                Assert.That(selectedReward.isTextTruncated, Is.False);
                Assert.That(StageRow(55).Require<GameObject>("selected").activeSelf,Is.True);
                await Capture("01-tower-stage-55");

                StageRow(54).Require<GameButton>("inspect").onClick.Invoke();
                var overlay=page.Require<GameObject>("overlay").GetComponent<BindingMap>();
                Assert.That(queried,Is.EqualTo(54));
                Assert.That(overlay.Require<GameObject>("history").activeInHierarchy,Is.True);
                Assert.That(overlay.Require<Image>("historyAlly0").enabled,Is.True);
                Assert.That(overlay.Require<Image>("historyAlly3").enabled,Is.False);
                Assert.That(overlay.Require<Image>("historyEnemy3").enabled,Is.True);
                Assert.That(overlay.Require<Image>("historyEnemy0").sprite,Is.SameAs(TestArt.Thumb("c1001")));
                await Capture("02-tower-clear-team");
                Assert.That(preparations, Is.Zero, "History and the opponent list never stage a battle.");
                overlay.Require<GameButton>("historyBack").onClick.Invoke();
                page.Require<GameButton>("challenge").onClick.Invoke();
                var gate=overlay.GetComponent<CanvasGroup>();
                Assert.That(gate&&gate.blocksRaycasts,Is.True);
                double opened=Time.realtimeSinceStartupAsDouble;
                bool moving=false;
                while(!gate.interactable && Time.realtimeSinceStartupAsDouble-opened<4)
                {
                    await Task.Yield();
                    moving|=gate.alpha>0&&gate.alpha<1;
                }
                Assert.That(moving,Is.True,"队伍应整体滑入");
                Assert.That(gate.interactable&&gate.alpha==1f,Is.True);
                Debug.Log($"ASTRAL_TOWER_FORMATION enterMs={(Time.realtimeSinceStartupAsDouble-opened)*1000:F1}");
                Canvas.ForceUpdateCanvases();
                var sharedMap=overlay.Require<BindingMap>("formation");
                var rail=(RectTransform)sharedMap.Require<ScrollRect>("squads").transform.parent;
                var shade=rail.Find(NodeLabel.Format("Squad list backdrop")).GetComponent<Image>();
                Assert.That(shade.material.IsKeywordEnabled("REFERENCE_PANEL"),Is.True,"半透明队伍栏应在混合后校正显示深度");
                Assert.That(sharedMap.Require<ScrollRect>("squads").viewport.rect.width,Is.EqualTo(rail.rect.width).Within(.1f));
                foreach(var keys in new[]{new[]{"playerRank","playerName","playerTier"},new[]{"opponentRank","title","enemyInfo"}})
                {
                    var infoRows=keys.Select(key=>overlay.Require<GameText>(key)).ToArray();
                    Assert.That(infoRows[2].fontSize,Is.EqualTo(30).Within(.1f));
                    for(int line=1;line<3;line++)
                        Assert.That(infoRows[line-1].rectTransform.localPosition.y-infoRows[line].rectTransform.localPosition.y,Is.EqualTo(40).Within(1));
                }
                var defenders = table.stages[54].heroIds;
                Assert.That(prepared, Is.EquivalentTo(defenders.Distinct()), "An empty formation may still prepare the known defenders.");
                Assert.That(overlay.Require<GameObject>("scene").activeInHierarchy,Is.True);
                Assert.That(overlay.Require<GameText>("streak").text, Is.EqualTo("连胜2次"));
                var bonusLabel = overlay.Require<GameText>("reward");
                Assert.That(bonusLabel.text, Is.EqualTo("积分+10"));
                Assert.That(overlay.Require<GameText>("playerTier").text, Is.EqualTo("积分540"));
                var payout = overlay.Require<GameText>("rewardTotal");
                Assert.That(payout.text, Is.EqualTo("+22"), "The conquest badge shows the whole next win, including the bonus once.");
                var gold = bonusLabel.transform.Find("Conquest").GetComponent<Image>();
                Assert.That(gold.sprite.name, Is.EqualTo("TokenPvpgold"));
                Assert.That(gold.raycastTarget, Is.False);
                var streakIcons = bonusLabel.transform.parent.Find("WinStreakPlus");
                var doublePlus = streakIcons.Find("Boost").GetComponent<Image>();
                Assert.That(doublePlus.sprite.name, Is.EqualTo("BoosterIcon"));
                var arrow = streakIcons.Find("Arrow").GetComponent<Image>();
                Assert.That(arrow.sprite.name, Is.EqualTo("CmIconEtcarrow2"));
                Assert.That(arrow.transform.right.y, Is.LessThan(-.99f), "The orange chevron points down.");
                Assert.That(arrow.color.r, Is.GreaterThan(arrow.color.g));
                Canvas.ForceUpdateCanvases();
                bonusLabel.ForceMeshUpdate();
                var boostLeft = doublePlus.rectTransform.TransformPoint(doublePlus.rectTransform.rect.xMin,0,0);
                var squadPanel = (RectTransform)overlay.Require<BindingMap>("formation").Require<ScrollRect>("squads").transform.parent;
                Assert.That(squadPanel.InverseTransformPoint(boostLeft).x, Is.GreaterThan(squadPanel.rect.xMax),
                    "The streak should stay clear of the squad sidebar, even on a 4:3 canvas.");
                Assert.That(bonusLabel.isTextTruncated || payout.isTextTruncated, Is.False);
                Assert.That(bonusLabel.textBounds.max.x, Is.LessThan(gold.rectTransform.localPosition.x - gold.rectTransform.rect.width / 2f));
                Assert.That(gold.rectTransform.localPosition.x + gold.rectTransform.rect.width / 2f, Is.LessThanOrEqualTo(payout.rectTransform.localPosition.x));
                foreach (var side in new[] {"ally","enemy"})
                {
                    for (int seat = 0; seat < 4; seat++)
                    {
                        var number=overlay.Require<BindingMap>(side+"Level"+seat);
                        Assert.That(number.name,Is.EqualTo(global::AstralOath.Client.Core.NodeLabel.Format("HeroLevelBadge")));
                        var actor=(RectTransform)overlay.Require<RawImage>(side+"Model"+seat).transform.parent;
                        var pad=(RectTransform)actor.parent;
                        var tile=(RectTransform)pad.Find(NodeLabel.Format("Floor"));
                        Assert.That(tile.rect.width,Is.EqualTo(seat==0?325.5f:270.9f).Within(.2f));
                        Assert.That(tile.rect.height,Is.EqualTo(128.1f).Within(.2f));
                        if(size.x==2464 && size.y==1200)
                        {
                            int n=seat+(side=="enemy"?4:0);
                            var xy=RectTransformUtility.WorldToScreenPoint(camera,tile.TransformPoint(tile.rect.center));
                            Assert.That(xy.x,Is.EqualTo(new[]{801,632,602,434,1458,1627,1657,1825}[n]).Within(1.2f));
                            Assert.That(size.y-xy.y,Is.EqualTo(new[]{617,729,519,633,634,746,536,649}[n]).Within(1.2f));
                        }
                        var floor=actor.TransformPoint(actor.rect.center.x,actor.rect.yMin+actor.rect.height*50f/240f,0);
                        Assert.That(Vector2.Distance(pad.InverseTransformPoint(floor),pad.rect.center),Is.LessThan(.1f));
                    }
                }
                var choices=overlay.Require<ScrollRect>("list").content.Cast<Transform>().Where(t=>t.gameObject.activeSelf).ToArray();
                Assert.That(choices.Length, Is.EqualTo(3));
                Assert.That(overlay.Require<GameButton>("confirm").interactable,Is.False,"New squads must remain empty.");
                Assert.That(overlay.Require<ScrollRect>("squads").content.childCount,Is.EqualTo(10));
                var query=overlay.Require<TMP_InputField>("query");
                var order=overlay.Require<GameText>("order");
                order.ForceMeshUpdate();
                Assert.That(order.isTextTruncated,Is.False);
                Assert.That(order.text, Is.EqualTo(locale.Resolve("arena.draft.filter.ability") + ":"));
                Assert.That(overlay.Require<Image>("orderPowerIcon").isActiveAndEnabled,Is.True);
                overlay.Require<GameButton>("sort").onClick.Invoke();
                var filters=overlay.Require<BindingMap>("filters");
                Assert.That(filters.gameObject.activeInHierarchy,Is.True);
                filters.Require<GameButton>("sort_level").onClick.Invoke();
                Assert.That(overlay.Require<Image>("orderPowerIcon").enabled,Is.False);
                filters.Require<GameButton>("sort_power").onClick.Invoke();
                Assert.That(overlay.Require<Image>("orderPowerIcon").isActiveAndEnabled,Is.True);
                filters.Require<GameButton>("close").onClick.Invoke();
                Assert.That(order.color.maxColorComponent,Is.InRange(.69f,.80f),"切换排序后仍保留名册的灰色文字");
                Assert.That(overlay.Require<Image>("orderPowerIcon").color,Is.EqualTo(order.color));
                overlay.Require<GameButton>("search").onClick.Invoke();
                Assert.That(query.isActiveAndEnabled,Is.True);
                query.text="unavailable hero id";
                Assert.That(choices.Count(t=>t.gameObject.activeSelf),Is.Zero);
                var search=overlay.Require<BindingMap>("searchPanel");
                search.Require<GameButton>("clear").onClick.Invoke();
                search.Require<GameButton>("submit").onClick.Invoke();
                double searchCloseDeadline = Time.realtimeSinceStartupAsDouble + 1;
                while (search.gameObject.activeSelf && Time.realtimeSinceStartupAsDouble < searchCloseDeadline)
                    await Task.Yield();
                Assert.That(search.gameObject.activeSelf,Is.False);
                Assert.That(choices.Count(t=>t.gameObject.activeSelf),Is.EqualTo(3));
                var roster=overlay.Require<ScrollRect>("list").GetComponent<FocusedRosterScroll>();
                roster.Focus(1);
                overlay.Require<ScrollRect>("list").onValueChanged.Invoke(Vector2.zero);
                Assert.That(savedRows,Is.Zero,"Scrolling must never change a squad.");
                void Focus(string name)
                {
                    choices.Single(t=>t.GetComponent<BindingMap>().Require<GameText>("name").text==name)
                        .GetComponent<GameButton>().onClick.Invoke();
                }
                var lockedName=art.Heroes.Single(h=>h.Id=="c1001").Name;
                Focus(lockedName);
                var lockedRow=choices.Single(t=>t.GetComponent<BindingMap>().Require<GameText>("name").text==lockedName);
                var padlock=lockedRow.Find("RosterLock")?.GetComponent<Image>();
                Assert.That(padlock && padlock.isActiveAndEnabled && padlock.sprite==heroes[0].lockBadge,Is.True);
                await Capture("ArenaRoster");
                overlay.Require<GameButton>("rosterAction").onClick.Invoke();
                await Capture("AddHero");
                overlay.Require<GameButton>("change0").onClick.Invoke();
                if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASTRAL_TOWER_CAPTURE_DIR")) &&
                    SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var firstPlacement=overlay.Require<RawImage>("positionFront0");
                    float deadline=Time.realtimeSinceStartup+5f;
                    while(firstPlacement.enabled && Time.realtimeSinceStartup<deadline)await Task.Yield();
                    Assert.That(firstPlacement.enabled,Is.False,"The initial placement must finish before capturing the next hero.");
                }
                Focus(art.Heroes.Single(h=>h.Id==secondHeroId).Name);
                overlay.Require<GameButton>("rosterAction").onClick.Invoke();
                overlay.Require<GameButton>("change1").onClick.Invoke();
                Assert.That(saved.squads[0].heroInstanceIds,Is.EqualTo(new[]{"owned-0","owned-2","",""}));
                var lineup = defenders.Concat(new[]{"c1001", secondHeroId}).Distinct().ToArray();
                Assert.That(prepared, Is.EquivalentTo(lineup), "Prepare templates of occupied slots, never account instance IDs.");
                Assert.That(launched, Is.Zero, "Preparing models must not submit a challenge.");
                if (checkTieria)
                {
                    var image = overlay.Require<RawImage>("allyModel1");
                    double modelDeadline=Time.realtimeSinceStartupAsDouble+5d;
                    while(!image.isActiveAndEnabled && Time.realtimeSinceStartupAsDouble<modelDeadline)
                        await AdvanceFrames(1);
                    await Capture("TieriaFormation");
                    Assert.That(image.isActiveAndEnabled, Is.True);
                    Assert.That(image.texture, Is.InstanceOf<RenderTexture>());
                    var modelCamera = Resources.FindObjectsOfTypeAll<Camera>().Single(c => c.targetTexture == image.texture);
                    var body = modelCamera.transform.parent.GetComponentInChildren<MeshFilter>();
                    Assert.That(body.sharedMesh.vertexCount, Is.GreaterThan(4), "Tieria's body must render with the floor shadow.");
                    var firstPose = body.sharedMesh.vertices;
                    // Prepared actors advance on willRenderCanvases, once per rendered frame.
                    double poseDeadline=Time.realtimeSinceStartupAsDouble+2d;
                    do
                    {
                        await AdvanceFrames(1);
                        Canvas.ForceUpdateCanvases();
                    } while (Time.realtimeSinceStartupAsDouble<poseDeadline && body.sharedMesh.vertices.SequenceEqual(firstPose));
                    Assert.That(body.sharedMesh.vertexCount, Is.GreaterThan(4));
                    Assert.That(body.sharedMesh.vertices.SequenceEqual(firstPose), Is.False, "Tieria must move while standing in formation.");
                    return;
                }
                var footer=overlay.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Challenge formation/Formation information"));
                var effects = overlay.Require<BindingMap>("formation").Require<GameButton>("formationEffects");
                Assert.That(effects.interactable, Is.False, "The shared formation has no effect action in Arena.");
                var plus = footer.Find(global::AstralOath.Client.Core.NodeLabel.Path("Win streak plus"));
                Assert.That(plus,Is.Not.Null);
                Assert.That(plus.GetComponent<Button>(),Is.Null);
                Assert.That(plus.GetComponentsInChildren<Graphic>().All(g=>!g.raycastTarget),Is.True);
                Assert.That(overlay.Require<RawImage>("positionFront1").enabled,Is.True);
                Assert.That(overlay.Require<RawImage>("positionBack1").enabled,Is.True);
                await AdvanceFrames(3);
                await Capture("06a-position-set");
                CheckGroundLight(overlay.Require<RawImage>("positionBack1"),"The slot must emit light during placement.");
                overlay.Require<GameButton>("position1").onClick.Invoke();
                await AdvanceFrames(6);
                await Capture("06-position-swap");
                float rimSettledAt=Time.realtimeSinceStartup+.65f;
                await AdvanceFrames(10);
                while(Time.realtimeSinceStartup<rimSettledAt)await Task.Yield();
                await Capture("06b-position-selected-loop");
                CheckGroundLight(overlay.Require<RawImage>("positionBack1"),"The selected slot must retain its animated rim.");
                int beforeSwap = preparations;
                overlay.Require<GameButton>("position2").onClick.Invoke();
                Assert.That(preparations, Is.EqualTo(beforeSwap), "Moving the same heroes must not restart parsing.");
                Assert.That(saved.squads[0].heroInstanceIds,Is.EqualTo(new[]{"owned-0","","owned-2",""}));
                var tablist=overlay.Require<ScrollRect>("squads").content;
                tablist.GetChild(1).GetComponent<BindingMap>().Require<GameButton>("choose").onClick.Invoke();
                Assert.That(saved.selectedSquad,Is.EqualTo(2));
                Assert.That(prepared, Is.EquivalentTo(defenders.Distinct()));
                Assert.That(overlay.Require<GameButton>("confirm").interactable,Is.False);
                overlay.Require<GameButton>("rename").onClick.Invoke();
                var rename=overlay.Require<TMP_InputField>("renameInput");
                Assert.That(overlay.Require<GameObject>("renameDialog").activeSelf,Is.True);
                await Capture("07-rename-dialog");
                rename.SetTextWithoutNotify("取消更改");
                overlay.Require<GameButton>("renameCancel").onClick.Invoke();
                Assert.That(saved.squads[1].name,Is.Not.EqualTo("取消更改"));
                overlay.Require<GameButton>("rename").onClick.Invoke();
                rename.SetTextWithoutNotify("备用队");
                rename.onEndEdit.Invoke("备用队");
                Assert.That(saved.squads[1].name,Is.Not.EqualTo("备用队"));
                overlay.Require<GameButton>("renameConfirm").onClick.Invoke();
                Assert.That(saved.squads[1].name,Is.EqualTo("备用队"));
                await Capture("04-squad-renamed");
                overlay.Require<GameButton>("addSquad").onClick.Invoke();
                Assert.That(saved.selectedSquad,Is.EqualTo(11));
                Assert.That(tablist.childCount,Is.EqualTo(11));
                await Capture("05-squad-added");
                await Task.Delay(230);
                var oldPower=overlay.Require<GameText>("teamSize").text;
                Assert.That(oldPower,Is.EqualTo("0"),"空队战斗力滚动结束后应显示零");
                tablist.GetChild(0).GetComponent<BindingMap>().Require<GameButton>("choose").onClick.Invoke();
                Assert.That(overlay.Require<GameText>("teamSize").text,Is.EqualTo(oldPower),"切换队伍首帧不应跳变");
                await Task.Delay(230);
                Assert.That(overlay.Require<GameText>("teamSize").text,Is.Not.EqualTo(oldPower),"过渡结束应显示新战斗力");
                await Capture("03-tower-formation");
                Assert.That(prepared, Is.EquivalentTo(lineup));
                var power=overlay.Require<GameText>("teamSize");
                power.ForceMeshUpdate();
                Assert.That(power.textInfo.characterInfo.Take(power.textInfo.characterCount).Count(c=>c.isVisible),
                    Is.EqualTo(power.text.Length),"Render every digit and the thousands separator.");
                overlay.Require<GameButton>("confirm").onClick.Invoke();
                await Task.Yield();
                Assert.That(overlay.gameObject.activeInHierarchy,Is.True);
                Assert.That(overlay.Require<GameText>("feedback").text,Is.EqualTo(locale.Resolve("arena.error.request_failed")));
                Assert.That(preparationOwner.Token.IsCancellationRequested, Is.False, "A rejected challenge leaves formation open.");
                Assert.That(overlay.Require<GameButton>("confirm").IsInteractable(),Is.True);
                overlay.Require<GameButton>("confirm").onClick.Invoke();
                Assert.That(launched, Is.EqualTo(55));
                Assert.That(formation,Is.EqualTo(new[]{"owned-0","","owned-2",""}));
                await Task.Yield();
                Assert.That(overlay.gameObject.activeInHierarchy,Is.True,"Keep the formation on screen while the battle scene loads.");
                Assert.That(overlay.GetComponent<CanvasGroup>().interactable,Is.False);
                await Capture("08-formation-waiting-for-battle");
                enteringBattle.SetResult(true);
                await Task.Yield();
                Assert.That(overlay.gameObject.activeSelf,Is.False);
                Assert.That(preparationOwner.Token.IsCancellationRequested, Is.True, "The overlay must end its own lease on close.");
                StageRow(54).Require<GameButton>("choose").onClick.Invoke();
                delayedSelection=new TaskCompletionSource<TowerSquadsDto>();
                page.Require<GameButton>("challenge").onClick.Invoke();
                await Task.Delay(DelayedLoadingHint.DelayMilliseconds+150);
                Assert.That(gate.alpha==1 && gate.interactable,Is.True,"慢网应能随时返回");
                Assert.That(overlay.Require<GameText>("title").text,Is.Empty);
                Assert.That(overlay.Require<BindingMap>("formation").gameObject.activeSelf,Is.False);
                overlay.Require<GameButton>("back").onClick.Invoke();
                delayedSelection.SetResult(saved);
                await Task.Yield();
                Assert.That(overlay.gameObject.activeSelf,Is.False,"迟到的响应不应重新打开配队页");
                delayedSelection=null;
                page.Require<GameButton>("challenge").onClick.Invoke();
                double reopened=Time.realtimeSinceStartupAsDouble;
                while(!gate.interactable && Time.realtimeSinceStartupAsDouble-reopened<4)await Task.Yield();
                Assert.That(gate.interactable&&gate.alpha==1,Is.True);
                Assert.That(bonusLabel.text, Is.EqualTo("加成+2"));
                Assert.That(payout.text, Is.EqualTo("+22"), "Repeated wins retain the advertised bonus.");
                Assert.That(prepared, Is.EquivalentTo(table.stages[53].heroIds.Concat(new[]{"c1001",secondHeroId}).Distinct()));
                Assert.That(preparationOwner.Token.IsCancellationRequested, Is.False);
                Assert.That(overlay.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Challenge formation/Quick battle mode")),Is.Null);
                overlay.Require<GameButton>("confirm").onClick.Invoke();
                Assert.That(launched,Is.EqualTo(54));
                Assert.That(formation,Is.EqualTo(saved.squads[0].heroInstanceIds));
                var simulation = page.Require<GameButton>("simulation");
                string previousStatus = page.Require<GameText>("status").text;
                table.playerRank = 39;
                table.simulationHeroCount = 10;
                simulation.onClick.Invoke();
                Assert.That(rooms, Is.Zero);
                Assert.That(notice, Is.EqualTo(locale.Resolve("arena.error.simulation_locked")));
                Assert.That(page.Require<GameText>("status").text, Is.EqualTo(previousStatus), "解锁说明应进入通用底部提示，不能占用关卡状态。");
                notice = null;
                table.playerRank = 40;
                table.simulationHeroCount = 9;
                simulation.onClick.Invoke();
                Assert.That(rooms, Is.Zero);
                Assert.That(notice, Is.EqualTo(locale.Resolve("arena.error.simulation_locked")));
                table.simulationHeroCount = 10;
                simulation.onClick.Invoke();
                page.Require<GameButton>("shop").onClick.Invoke();
                page.Require<GameButton>("record").onClick.Invoke();
                Assert.That((rooms,shops,notice), Is.EqualTo((1,1,locale.Resolve("tower.record"))));
                var recordEntry=typeof(ArenaTowerBinder).GetProperty("OpenRecords");
                Assert.That(recordEntry,Is.Not.Null,"The ordinary arena entry must open the same records page as simulation.");
                int recordOpens=0;
                recordEntry.SetValue(binder,(Func<System.Threading.CancellationToken,Task>)(_=>{recordOpens++;return Task.CompletedTask;}));
                page.Require<GameButton>("record").onClick.Invoke();
                Assert.That(recordOpens,Is.EqualTo(1));
            }
            finally
            {
                camera.targetTexture = null;
                Object.DestroyImmediate(canvas); Object.DestroyImmediate(cameraObject);
                RenderTexture.ReleaseTemporary(target);
            }

            async Task AdvanceFrames(int count)
            {
                int end=Time.frameCount+count;
                while(Time.frameCount<end)await Task.Yield();
            }

            void CheckGroundLight(RawImage image,string message)
            {
                if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
                var surface=image.texture as RenderTexture;
                Assert.That(surface,Is.Not.Null,message);
                var effectCamera=Resources.FindObjectsOfTypeAll<Camera>().Single(c=>c.targetTexture==surface);
                effectCamera.Render();
                var original=RenderTexture.active;
                var sample=RenderTexture.GetTemporary(128,128,0,RenderTextureFormat.ARGB32);
                var pixels=new Texture2D(128,128,TextureFormat.RGB24,false);
                try
                {
                    Graphics.Blit(surface,sample);
                    RenderTexture.active=sample;
                    pixels.ReadPixels(new Rect(0,0,128,128),0,0);
                    Assert.That(pixels.GetPixels32().Count(c=>c.r>32 && c.g>20),Is.GreaterThan(8),message);
                }
                finally
                {
                    RenderTexture.active=original;
                    RenderTexture.ReleaseTemporary(sample);
                    Object.DestroyImmediate(pixels);
                }
            }

            async Task Capture(string name)
            {
                if (checkTieria && name != "TieriaFormation") return;
                string folder=Environment.GetEnvironmentVariable("ASTRAL_TOWER_CAPTURE_DIR");
                if (string.IsNullOrEmpty(folder) || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
                Directory.CreateDirectory(folder);
                await Task.Yield();
                Canvas.ForceUpdateCanvases();
                foreach (var model in Resources.FindObjectsOfTypeAll<Camera>().Where(c=>c!=camera && c.targetTexture)) model.Render();
                camera.Render();
                ArenaReferenceCapture.Measure(folder, name, canvas.transform, camera, target);
                var original=RenderTexture.active;
                var frame=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active=target;
                    frame.ReadPixels(new Rect(0,0,target.width,target.height),0,0); frame.Apply();
                    File.WriteAllBytes(Path.Combine(folder,name+".png"),frame.EncodeToPNG());
                }
                finally {RenderTexture.active=original;Object.DestroyImmediate(frame);}
            }
        }

        private static string FindTowerTable()
        {
            for (var dir = Directory.GetParent(Application.dataPath); dir != null; dir = dir.Parent)
            {
                var file = Path.Combine(dir.FullName, "Config", "ArenaTower", "catalog.json");
                if (File.Exists(file)) return file;
            }
            throw new FileNotFoundException("The controlled tower page test requires Config/ArenaTower/catalog.json.");
        }
    }
}
#endif
