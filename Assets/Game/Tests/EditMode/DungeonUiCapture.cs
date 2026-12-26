using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Arena;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Home;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Deterministic display fixture: actual shared prefab/binder/native renderer, synthetic HTTP data only.
    public static class DungeonUiCapture
    {
        static GameObject canvasRoot, page;
        static Camera camera;
        static RenderTexture target;
        static BindingScope scope;
        static string output;
        static DungeonUiArt art;
        static DungeonHeroDto[] heroes;
        static DungeonPageDto catalog;
        static DungeonSquadsDto squads;
        public static void Run() => EditorApplication.delayCall += Capture;
        // 无参，返回 void。按批处理参数驱动真实预制的交互流程，输出画面和控件坐标后退出编辑器。
        static async void Capture()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-dungeon-capture-root");
                bool readyOnly = args.Contains("-dungeon-ready-only");
                bool menuOnly = args.Contains("-dungeon-menu-only");
                bool rewardOnly = args.Contains("-dungeon-reward-only");
                bool originalOnly = args.Contains("-dungeon-original-only");
                bool sweepOnly = args.Contains("-dungeon-sweep-only");
                bool headsOnly = args.Contains("-dungeon-heads-only");
                string destination = sweepOnly ? Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR") :
                    index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
                if (string.IsNullOrWhiteSpace(destination)) throw new ArgumentException("An explicit capture root is required.");
                output = Path.GetFullPath(destination); Directory.CreateDirectory(output);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                canvasRoot = new GameObject("DungeonCapture", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                new GameObject("CaptureEvents", typeof(EventSystem));
                var canvas = canvasRoot.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera;
                camera = new GameObject("CaptureCamera", typeof(Camera)).GetComponent<Camera>(); camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.015f, .025f, .05f); camera.orthographic = true; camera.nearClipPlane = .1f; camera.farClipPlane = 100;
                canvas.worldCamera = camera; canvas.planeDistance = 1;
                var scaler = canvasRoot.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
                art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
                heroes = new[] { Hero("c1001", "图验英雄1", 1), Hero("c1005", "图验英雄2", 2), Hero("c1007", "图验英雄3", 3), Hero("c1010", "图验英雄4", 4) };
                catalog = new DungeonPageDto { revision = 1, rank = 20, energy = 96, naturalEnergyCap = 120,
                    stages = DungeonSelection.Categories.SelectMany(DungeonSelection.Types).SelectMany(type => Enumerable.Range(1, 7)
                    .Select(n => new DungeonStageDto { id = type + "_" + n, typeId = type, difficulty = n,
                        displayName = "难度 " + n, unlockRank = n * 5, unlocked = n <= 4, battleAvailable = true, equipmentAvailable = true,
                        energyCost = n + 3, accountExperience = 40, fixedRewards = new[] { new DungeonItemDto { id = "gold", quantity = 1500 }, new DungeonItemDto { id = "ma_est2e", quantity = 1 } } })).ToArray() };
                squads = new DungeonSquadsDto { selectedSquad = 1, squads = Enumerable.Range(1, 5).Select(n => new DungeonSquadDto
                    { number = n, name = "副本队伍 " + n, heroInstanceIds = n == 1 ? heroes.Select(h => h.instanceId).ToArray() : new string[4] }).ToArray() };
                if (headsOnly)
                {
                    int[] levels = {27, 18, 7, 7};
                    for (int i = 0; i < heroes.Length; i++) heroes[i].level = levels[i];
                }
                var sizes = headsOnly ? new[] { new Vector2Int(1803, 1011), new Vector2Int(2348, 1320), new Vector2Int(1280, 960), new Vector2Int(2560, 1080) } :
                    originalOnly ? new[] { new Vector2Int(2348, 1320) } : new[] { new Vector2Int(1920, 1080), new Vector2Int(2560, 1080), new Vector2Int(1280, 960), new Vector2Int(2348, 1320) };
                foreach (var size in sizes)
                {
                    squads.selectedSquad = 1; squads.squads[0].heroInstanceIds=heroes.Select(h=>h.instanceId).ToArray();
                    SetTarget(size.x, size.y);
                    if (headsOnly)
                    {
                        Task<bool> firstFrame = null;
                        var ready = Page("DungeonReady");
                        var readyServices = Services(task => firstFrame = task);
                        await new DungeonReadyBinder(new DungeonReady(ready), new Locale(), readyServices, () => Task.CompletedTask).OpenAsync(scope, catalog.stages[0]);
                        await WaitForFormation(firstFrame);
                        await Save("Heads" + size.x);
                        continue;
                    }
                    if (sweepOnly) { await CaptureSweep(size.x); continue; }
                    Task<bool> readyFrame = null;
                    var services = Services(task => readyFrame = task);
                    if (!readyOnly && !rewardOnly)
                    {
                    var menu = Page("DungeonMenu"); await new DungeonMenuBinder(new DungeonMenu(menu), new Locale(), services, (_, __) => Task.CompletedTask, () => Task.CompletedTask).OpenAsync(scope);
                    await Save("Menu" + size.x);
                    if (!originalOnly)
                    {
                    var choice = Named("Category0").Require<GameButton>("button");
                    choice.OnPointerDown(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                    await Save("MenuPressed" + size.x);
                    choice.OnPointerUp(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                    if (!menuOnly) { Named("Category0").Require<GameButton>("button").onClick.Invoke(); await Save("Stages" + size.x); }
                    }
                    }
                    if (!menuOnly)
                    {
                    if (!rewardOnly)
                    {
                    var ready = Page("DungeonReady"); await new DungeonReadyBinder(new DungeonReady(ready), new Locale(), services, () => Task.CompletedTask).OpenAsync(scope, catalog.stages[0]);
                    await WaitForFormation(readyFrame);
                    await Save("Ready" + size.x);
                    if (!originalOnly)
                    {
                    var common=ready.Require<BindingMap>("formation");
                    common.Require<GameButton>("position0").onClick.Invoke(); await Save("ReadySelected"+size.x);
                    common.Require<GameButton>("change3").onClick.Invoke(); await Save("ReadySwapping"+size.x);
                    await Task.Delay(400);await Save("ReadySwapped"+size.x);
                    // 点成员时名册已打开。先收起再用管理队伍入口打开，等交叉淡入结束再记录。
                    ready.Require<GameButton>("dismissRoster").onClick.Invoke();await Task.Delay(200);
                    ready.Require<GameButton>("rosterToggle").onClick.Invoke();await Task.Delay(200);await Save("Roster"+size.x);
                    common.Require<ScrollRect>("list").GetComponent<FocusedRosterScroll>().Focus(3); await Save("RosterScrolled"+size.x);
                    GameToast.ForInstance(ready.Require<GameObject>("teamNotice")).Sound.enabled=false;
                    common.Require<GameButton>("rosterAction").onClick.Invoke();await Task.Delay(300);await Save("RosterAssigned"+size.x);
                    common.Require<GameButton>("position0").onClick.Invoke();
                    common.Require<GameButton>("remove0").onClick.Invoke();await Save("RosterRemoved"+size.x);
                    common.Require<ScrollRect>("list").content.Cast<Transform>().Where(t=>t.gameObject.activeInHierarchy)
                        .Select(t=>t.GetComponent<BindingMap>()).Single(card=>!card.Require<Image>("pickedIcon").gameObject.activeSelf)
                        .Require<GameButton>("button").onClick.Invoke();
                    common.Require<GameButton>("rosterAction").onClick.Invoke();
                    common.Require<GameButton>("change0").onClick.Invoke();await Save("RosterAdded"+size.x);
                    common.Require<GameButton>("search").onClick.Invoke();await Task.Delay(250);await Save("RosterSearch"+size.x);
                    common.Require<BindingMap>("searchPanel").Require<GameButton>("dismiss").onClick.Invoke();await Task.Delay(250);
                    common.Require<GameButton>("sort").onClick.Invoke();await Task.Delay(250);await Save("RosterFilter"+size.x);
                    common.Require<BindingMap>("filters").Require<GameButton>("compact").onClick.Invoke();await Save("RosterCompactFilter"+size.x);
                    common.Require<BindingMap>("filters").Require<GameButton>("close").onClick.Invoke();await Task.Delay(250);await Save("RosterCompact"+size.x);
                    common.Require<ScrollRect>("squads").content.GetChild(1).GetComponent<BindingMap>().Require<GameButton>("choose").onClick.Invoke();
                    ready.Require<GameButton>("rosterToggle").onClick.Invoke(); await Save("ReadyEmpty"+size.x);
                    }
                    }
                    if (!readyOnly)
                    {
                    var reward = Page("DungeonReward");
                    await new DungeonRewardBinder(new DungeonReward(reward), new Locale(), services, () => Task.CompletedTask).OpenAsync(scope,
                        new DungeonRewardDto { battleId = "DisplayFixture", outcome = "ally_win", rank = 20, accountExperience = 40, mvp = heroes[0],
                            heroes = heroes.Select(h => new DungeonRewardHero { hero = h }).ToArray(), items = catalog.stages[0].fixedRewards });
                    await Save("Reward" + size.x);
                    if (!originalOnly && !rewardOnly)
                    {
                    var terminal = reward.Require<BindingMap>("terminal");
                    foreach (var key in new[] { "leave", "repeat", "next" }) terminal.Require<GameText>(key + "Label").text = new Locale().Resolve("dungeon." + key);
                    terminal.Require<GameText>("repeatCost").text = "4"; terminal.Require<GameText>("nextCost").text = "5";
                    reward.Require<RectTransform>("layout").gameObject.SetActive(false); terminal.gameObject.SetActive(true);
                    await Save("Terminal" + size.x);
                    }
                    }
                    }
                }
                File.WriteAllText(Path.Combine(output, headsOnly ? "HeadsFixture.json" : sweepOnly ? "SweepFixture.json" : originalOnly ? "OriginalFixture.json" : readyOnly ? "ReadyFixture.json" : menuOnly ? "MenuFixture.json" : rewardOnly ? "RewardFixture.json" : "Fixture.json"), "{\"fixture\":\"synthetic server values; actual TeamFormation prefab, binder and Arena native renderer\",\"sharedFormation\":\"Assets/Game/Common/Res/Prefab/TeamFormation.prefab\",\"liveSpine\":true,\"httpServer\":false,\"audio\":\"not tested\"}\n");
                Cleanup(); EditorApplication.Exit(0);
            }
            catch (Exception error) { Debug.LogException(error); Cleanup(); EditorApplication.Exit(1); }
        }

        // firstFrame（Task<bool>）由编队渲染器提供并负责超时。返回 Task，在编辑模式推进帧直到模型就绪，失败时停止截图。
        static async Task WaitForFormation(Task<bool> firstFrame)
        {
            int before = Time.frameCount;
            while (firstFrame != null && !firstFrame.IsCompleted)
            {
                EditorApplication.QueuePlayerLoopUpdate();
                await Task.Delay(16, scope.Token);
            }
            if (firstFrame == null || !await firstFrame)
                throw new InvalidOperationException($"Missing rendered dungeon team ({before} to {Time.frameCount}).");
        }

        // 拍摄本关首次通关前后的扫荡入口及结算。width（int）为画面像素宽，返回 Task 表示截图完成。
        static async Task CaptureSweep(int width)
        {
            Task<bool> firstFrame = null;
            var services = Services(task => firstFrame = task);
            var stage = catalog.stages[0];
            catalog.energy = 96;
            catalog.rank = stage.unlockRank;
            catalog.sweepRequiredWins = 1;
            catalog.sweepLimit = 100;
            stage.cleared = stage.sweepUnlocked = false;
            stage.sweepStreak = 0;
            foreach (var candidate in catalog.stages) candidate.unlocked = candidate.unlockRank <= catalog.rank;
            var menu = Page("DungeonMenu");
            var copy = new Locale();
            var directory = new DungeonMenuBinder(new DungeonMenu(menu), copy, services, (_, __) => Task.CompletedTask, () => Task.CompletedTask);
            await directory.OpenAsync(scope);
            await Save("SweepMenu" + width);
            menu = Page("DungeonMenu");
            await new DungeonMenuBinder(new DungeonMenu(menu), copy, services, (_, __) => Task.CompletedTask, () => Task.CompletedTask)
                .OpenAsync(scope, stage);
            await Save("SweepLocks" + width);
            var ready = Page("DungeonReady");
            Task notice = null;
            services.Sweep = (selected, request, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                if (selected.id != stage.id || request.count != 5 || request.revision != catalog.revision)
                    throw new InvalidOperationException("The real quantity slider did not submit the expected request.");
                AccountHeader.Amount(ready.Require<BindingMap>("header"), "gold", 57500);
                return Task.FromResult(new DungeonSweepResult
                {
                    energy = 76, rank = catalog.rank, naturalEnergyCap = 120,
                    ShowRewards = owner => notice = CaptureSweepReceipt(copy, owner)
                });
            };
            await new DungeonReadyBinder(new DungeonReady(ready), copy, services, () => Task.CompletedTask).OpenAsync(scope, stage);
            await WaitForFormation(firstFrame);
            await Save("SweepDim" + width);
            var panel = ready.Require<BindingMap>("sweepPanel");
            ready.Require<GameButton>("sweep").onClick.Invoke();
            await Save("SweepLocked" + width);
            // This edit-mode camera cannot own persistent audio sources.
            panel.Require<GameButton>("cancel").FeedbackSound = GameUiFeedback.Sound.Silent;
            panel.Require<GameButton>("confirm").FeedbackSound = GameUiFeedback.Sound.Silent;
            stage.cleared = stage.sweepUnlocked = true;
            stage.sweepStreak = catalog.sweepRequiredWins;
            panel.Require<GameButton>("cancel").onClick.Invoke();
            await Save("SweepEntry" + width);
            ready.Require<GameButton>("rosterToggle").onClick.Invoke();
            await Save("SweepRoster" + width);
            ready.Require<GameButton>("rosterToggle").onClick.Invoke();
            ready.Require<GameButton>("sweep").onClick.Invoke();
            panel.Require<BindingMap>("quantity").Require<Slider>("slider").value = 5;
            await Save("SweepPicker" + width);
            int before = canvasRoot.transform.childCount;
            panel.Require<GameButton>("confirm").onClick.Invoke();
            if (notice == null) throw new InvalidOperationException("The sweep confirmation did not request rewards.");
            await Task.Delay(350);
            if (notice.IsCompleted) await notice;
            if (canvasRoot.transform.childCount != before + 1) throw new InvalidOperationException("Expected one live reward panel.");
            var portal = canvasRoot.transform.GetChild(before).gameObject;
            try { await Save("SweepRewards" + width); }
            finally
            {
                // PlayMode destroys the portal on the next frame. This editor-only scene has no player loop.
                Object.DestroyImmediate(portal);
                scope.Dispose();
                try { await notice; } catch (OperationCanceledException) when (scope.Token.IsCancellationRequested) { }
            }
        }

        // Run the actual navigation presenter, with only HTTP and the asset transport replaced.
        static Task CaptureSweepReceipt(ILocaleService copy, BindingScope owner)
        {
            var type = System.Reflection.Assembly.Load("AstralOath.Client.FoundationDemo")
                .GetType("AstralOath.Client.FoundationDemo.StartupNavigation", true);
            var host = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var views = new UIViewRegistry();
            views.Register<RewardNotice>();
            type.GetField("views", flags).SetValue(host, views);
            type.GetField("assets", flags).SetValue(host, new NoticeAssets());
            type.GetField("parent", flags).SetValue(host, canvasRoot.transform);
            const string receipt = @"{""count"":5,""energyCost"":20,""accountExperience"":200,
                ""rewards"":{""materials"":[{""id"":""gold"",""quantity"":7500},{""id"":""ma_est2e"",""quantity"":5}],""equipment"":[]}}";
            var data = JsonUtility.FromJson(receipt, type.GetNestedType("SweepReceipt", System.Reflection.BindingFlags.NonPublic));
            return (Task)type.GetMethod("ShowSweepReceipt", flags).Invoke(host, new object[]{owner, data, art, copy});
        }

        sealed class NoticeAssets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope owner) where T : Object
            {
                owner.Token.ThrowIfCancellationRequested();
                if (address == AstralOath.Client.Mail.MailWindow.Address)
                    return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab"));
                if (address != RewardNotice.Address) throw new InvalidDataException(address);
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Common/Res/Prefab/RewardNotice.prefab"));
            }
        }

        // Action<Task<bool>> firstFrame 接收模型首帧是否就绪的异步结果。返回 DungeonUiServices，提供本地截图用账号、敌人和渲染接口。
        static DungeonUiServices Services(Action<Task<bool>> firstFrame = null)
        {
            CharacterUiArt characters=null;
            var effects=AssetDatabase.LoadAssetAtPath<ArenaDraftArt>("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset");
            return new DungeonUiServices
            {
                Art=art,ReadPage=_=>Task.FromResult(catalog),ReadHeroes=_=>Task.FromResult(heroes),ReadSquads=_=>Task.FromResult(squads),
                SelectSquad=(n,_)=>{squads.selectedSquad=n;return Task.FromResult(squads);},
                SaveSquad=(row,_)=>{var saved=squads.squads.First(item=>item.number==row.number);saved.name=row.name;saved.heroInstanceIds=row.heroInstanceIds;return Task.FromResult(squads);},
                AddSquad=_=>{int number=squads.squads.Length+1;squads.squads=squads.squads.Concat(new[]{new DungeonSquadDto{number=number,name="副本队伍"+number,heroInstanceIds=new string[4]}}).ToArray();squads.selectedSquad=number;return Task.FromResult(squads);},
                Start=(_,__,___)=>Task.CompletedTask,
                InspectHero=(_,__)=>Task.CompletedTask,
                ReadEnemies=(_,__)=>Task.FromResult(CaptureEnemies()),
                // 真实入口已绑定物品长按，静态截图也保持可交互状态，避免整格进入禁用灰态。
                RewardIcon=art.Material,RewardFrame=art.FrameForItem,InspectItem=(_,__,___)=>Task.CompletedTask,
                CreateFormationRendering=(map,owned,owner)=>
                {
                    characters=global::AstralOath.Editor.TestCharacterArt.Open(owner);
                    return Task.FromResult(FormationPresenter.BindModels(map,characters,effects,owner,owned,firstFrame));
                },
                BindFormationFilter=(map,windows,owner,changed)=>FormationPresenter.BindFilter(map,effects,new Locale(),windows,owner,changed),
                BindFormationPortrait=(hero,image,owner)=>FormationPresenter.BindPortrait(hero,image,characters,owner),
                ShowMvp=(hero,image,owner)=>DisplaySkeleton(hero,image,owner,true),
                ShowEnergy=(header,amount,cap)=>AccountHeader.Amount(header,"energy",amount,cap),
                BindHeader=(header,_)=>
                {
                    AccountHeader.ShowPage(header,AccountHeaderPage.Hero,actionsAvailable:page.name.StartsWith("DungeonReady",StringComparison.Ordinal));
                    var help=(RectTransform)header.Require<GameButton>("help").transform;
                    help.anchoredPosition=new Vector2(page.name.StartsWith("DungeonReady",StringComparison.Ordinal)?378f:296f,help.anchoredPosition.y);
                    AccountHeader.Amount(header,"energy",96,120);AccountHeader.Amount(header,"gold",50000);AccountHeader.Amount(header,"crystals",1000);
                }
            };
        }
        static Task DisplaySkeleton(DungeonHeroDto hero, RawImage image, BindingScope owner, bool portrait)
        {
            owner.Token.ThrowIfCancellationRequested();
            var player = new HeroRosterPortrait(image, 512, true, 45000,
                1.08f, 0, matchSurfaceAspect: true);
            if (!player.ShowSource(AstralOath.Editor.TestCharacterArt.Source(hero.templateId,
                CharacterSkeletonUse.Portrait))) throw new InvalidOperationException("Actual fixture skeleton could not be shown.");
            Canvas.willRenderCanvases += player.Tick;
            owner.Add(() => { Canvas.willRenderCanvases -= player.Tick; player.Dispose(); });
            return Task.CompletedTask;
        }
        [Serializable] sealed class MonsterTextPage{public MonsterTextRow[] messages;}
        [Serializable] sealed class MonsterTextRow{public string key,zhCn;}
        static DungeonEnemyDto[] CaptureEnemies()
        {
            var index=AssetDatabase.LoadAssetAtPath<MonsterArtIndex>("Assets/Game/Modules/CharacterPresentation/Res/Monsters/Prepared/MonsterArtIndex.asset");
            if(!index)throw new InvalidOperationException("Generate the actual original monster index before capture.");
            var copy=JsonUtility.FromJson<MonsterTextPage>(index.texts.text).messages.ToDictionary(x=>x.key,x=>x.zhCn);
            return new[]{"spirit_d_b_mon1","skeleton_d_n_mon1","undeadcd_d_n_mon1"}.Select(id=>
            {
                var source=index.Find(id);return new DungeonEnemyDto{id=id,presentationId=source.id,name=copy[source.nameKey],level=10,
                    element="Dark",rank=id=="spirit_d_b_mon1"?"Boss":"Normal",isBoss=id=="spirit_d_b_mon1",face=source.face,
                    skillIds=source.skills.OrderBy(x=>x.slot).Select(x=>x.id).ToArray()};
            }).ToArray();
        }

        static DungeonHeroDto Hero(string id, string name, int n)
        {
            string root = "Assets/Game/Modules/CharacterPresentation/Res/Characters/" + id.ToUpperInvariant() + "/Ui/";
            var source = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset").heroes.Single(hero => hero.id == id);
            return new DungeonHeroDto { instanceId = "hero" + n, templateId = id, name = source.name, elementId = source.elementId,
                role = source.role, element = source.element, level = 40 + n, maxLevel=50,stars = 5, awakenings = 3,
                classId=source.heroClass,filterEffects=source.filterEffects,
                combatPower = 15000 + n * 1000, face = AssetDatabase.LoadAssetAtPath<Sprite>(root + "List/" + id.ToUpperInvariant() + "S.png"),
                card = AssetDatabase.LoadAssetAtPath<Sprite>(root + "Card/" + id.ToUpperInvariant() + "L.png") };
        }
        static BindingMap Page(string name)
        {
            scope?.Dispose(); if (page) Object.DestroyImmediate(page);
            scope = new BindingScope(CancellationToken.None);
            page = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/" + name + ".prefab"), canvasRoot.transform, false);
            return page.GetComponent<BindingMap>();
        }
        static BindingMap Named(string name) => page.GetComponentsInChildren<BindingMap>(true).Single(m => m.name == name);
        static void SetTarget(int width, int height)
        {
            if (target) { camera.targetTexture = null; target.Release(); Object.DestroyImmediate(target); }
            target = new RenderTexture(width, height, 24); camera.targetTexture = target;
            canvasRoot.GetComponent<CanvasScaler>().SendMessage("Update", SendMessageOptions.DontRequireReceiver);
            Canvas.ForceUpdateCanvases();
        }
        static async Task Save(string name)
        {
            await Task.Delay(70);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)canvasRoot.transform);
            Canvas.ForceUpdateCanvases(); Canvas.ForceUpdateCanvases(); camera.Render();
            foreach (var native in Resources.FindObjectsOfTypeAll<Camera>())
                if (native != camera && native.targetTexture && native.gameObject.scene == canvasRoot.scene) native.Render();
            camera.Render();
            var prior = RenderTexture.active; RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try { image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply(); File.WriteAllBytes(Path.Combine(output, name + ".png"), image.EncodeToPNG()); }
            finally { Object.DestroyImmediate(image); RenderTexture.active = prior; }
            var rectangles = new List<RectRow>();
            foreach(var rect in page.GetComponentsInChildren<RectTransform>(true))
            {
                var corners = new Vector3[4]; rect.GetWorldCorners(corners);
                var points=corners.Select(point=>RectTransformUtility.WorldToScreenPoint(camera,point)).ToArray();
                float left=points.Min(point=>point.x),right=points.Max(point=>point.x),bottom=points.Min(point=>point.y),top=points.Max(point=>point.y);
                var path=new List<string>();for(Transform item=rect;item&&item!=page.transform;item=item.parent)path.Insert(0,item.name);
                var graphic=rect.GetComponent<Graphic>();float alpha=graphic?graphic.color.a:1;
                foreach(var group in rect.GetComponentsInParent<CanvasGroup>(true))alpha*=group.alpha;
                rectangles.Add(new RectRow { key=string.Join("/",path),active=rect.gameObject.activeInHierarchy,alpha=alpha,
                    x=left,y=target.height-top,width=right-left,height=top-bottom });
            }
            File.WriteAllText(Path.Combine(output, name + ".json"), JsonUtility.ToJson(new Layout { width = target.width, height = target.height, rows = rectangles.ToArray() }, true));
        }
        static void Cleanup()
        {
            scope?.Dispose(); scope = null;
            if (page) Object.DestroyImmediate(page); if (canvasRoot) Object.DestroyImmediate(canvasRoot);
            if (camera) Object.DestroyImmediate(camera.gameObject); if (target) { target.Release(); Object.DestroyImmediate(target); }
        }
        [Serializable] sealed class Texts { public Row[] rows; }
        [Serializable] sealed class Layout { public int width, height; public RectRow[] rows; }
        [Serializable] sealed class RectRow { public string key;public bool active;public float alpha,x,y,width,height; }
        [Serializable] sealed class Row { public string key, text; }
        sealed class Locale : ILocaleService
        {
            readonly Dictionary<string,string> rows=new Dictionary<string,string>(StringComparer.Ordinal);
            public Locale()
            {
                foreach(string path in new[]{"Assets/Game/Modules/Arena/Configs/ArenaZhHans.json","Assets/Game/Modules/Dungeons/Configs/Labels.json"})
                    foreach(var row in JsonUtility.FromJson<Texts>(File.ReadAllText(path)).rows)rows[row.key]=row.text;
            }
            public string TextLocale => "zh-CN"; public string VoiceLocale => "ja-JP";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => rows.TryGetValue(key, out var text) ? text : key;
        }
    }
}
