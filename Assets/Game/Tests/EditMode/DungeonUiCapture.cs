using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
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
    // Deterministic display fixture, not a reward writer or a substitute for the live model adapter.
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
        static async void Capture()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-dungeon-capture-root");
                bool readyOnly = args.Contains("-dungeon-ready-only");
                bool menuOnly = args.Contains("-dungeon-menu-only");
                bool rewardOnly = args.Contains("-dungeon-reward-only");
                bool originalOnly = args.Contains("-dungeon-original-only");
                if (index < 0 || index + 1 >= args.Length) throw new ArgumentException("An explicit capture root is required.");
                output = Path.GetFullPath(args[index + 1]); Directory.CreateDirectory(output);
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
                var sizes = originalOnly ? new[] { new Vector2Int(2348, 1320) } : rewardOnly ? new[] { new Vector2Int(1920, 1080), new Vector2Int(2560, 1080), new Vector2Int(1280, 960), new Vector2Int(2348, 1320) } : new[] { new Vector2Int(1920, 1080), new Vector2Int(2560, 1080), new Vector2Int(1280, 960) };
                foreach (var size in sizes)
                {
                    squads.selectedSquad = 1;
                    SetTarget(size.x, size.y); var services = Services();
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
                    await Save("Ready" + size.x);
                    if (!originalOnly)
                    {
                    ready.Require<GameButton>("rosterToggle").onClick.Invoke(); await Save("Roster" + size.x);
                    ready.Require<ScrollRect>("rosterScroll").GetComponent<FocusedRosterScroll>().Focus(3); await Save("RosterScrolled" + size.x);
                    Named("Squad2").Require<GameButton>("button").onClick.Invoke();
                    ready.Require<GameButton>("rosterToggle").onClick.Invoke(); await Save("ReadyEmpty" + size.x);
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
                File.WriteAllText(Path.Combine(output, originalOnly ? "OriginalFixture.json" : readyOnly ? "ReadyFixture.json" : menuOnly ? "MenuFixture.json" : rewardOnly ? "RewardFixture.json" : "Fixture.json"), "{\"fixture\":\"synthetic server values, actual model skeletons/portrait\",\"liveSpine\":true,\"httpServer\":false,\"audio\":\"not tested\"}\n");
                Cleanup(); EditorApplication.Exit(0);
            }
            catch (Exception error) { Debug.LogException(error); Cleanup(); EditorApplication.Exit(1); }
        }
        static DungeonUiServices Services() => new DungeonUiServices
        {
            Art = art, ReadPage = _ => Task.FromResult(catalog), ReadHeroes = _ => Task.FromResult(heroes), ReadSquads = _ => Task.FromResult(squads),
            SelectSquad = (n, _) => { squads.selectedSquad = n; return Task.FromResult(squads); },
            SaveSquad = (n, ids, _) => { squads.squads.First(s => s.number == n).heroInstanceIds = ids; return Task.FromResult(squads); },
            Start = (_, __, ___) => Task.CompletedTask,
            ReadEnemies = (_, __) => Task.FromResult(new[] { new DungeonEnemyDto { id = "preview.slime", name = "史莱姆", level = 10, element = "Fire", face = art.MonsterFace("Fire") } }),
            RewardIcon = art.Material, RewardFrame = art.FrameForItem,
            ShowModel = (hero, image, owner) => DisplaySkeleton(hero, image, owner, false),
            ShowMvp = (hero, image, owner) => DisplaySkeleton(hero, image, owner, true),
            BindHeader = (header, _) =>
            {
                AccountHeader.ShowPage(header, AccountHeaderPage.Hero);
                AccountHeader.Amount(header, "energy", 96, 120); AccountHeader.Amount(header, "gold", 50000); AccountHeader.Amount(header, "crystals", 1000);
            }
        };
        static Task DisplaySkeleton(DungeonHeroDto hero, RawImage image, BindingScope owner, bool portrait)
        {
            owner.Token.ThrowIfCancellationRequested();
            var player = new HeroRosterPortrait(image, 512, true, portrait ? 45000 : 60000 + Array.IndexOf(heroes, hero) * 2000,
                1.08f, 0, matchSurfaceAspect: true);
            if (!player.ShowSource(AstralOath.Editor.TestCharacterArt.Source(hero.templateId,
                portrait ? CharacterSkeletonUse.Portrait : CharacterSkeletonUse.Model))) throw new InvalidOperationException("Actual fixture skeleton could not be shown.");
            Canvas.willRenderCanvases += player.Tick;
            owner.Add(() => { Canvas.willRenderCanvases -= player.Tick; player.Dispose(); });
            return Task.CompletedTask;
        }
        static DungeonHeroDto Hero(string id, string name, int n)
        {
            string root = "Assets/Game/Modules/CharacterPresentation/Res/Characters/" + id.ToUpperInvariant() + "/Ui/";
            var source = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset").heroes.Single(hero => hero.id == id);
            return new DungeonHeroDto { instanceId = "hero" + n, templateId = id, name = source.name, elementId = source.elementId,
                role = source.role, element = source.element, level = 40 + n, stars = 5, awakenings = 3,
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
            var serialized = new SerializedObject(page.GetComponent<BindingMap>()); var entries = serialized.FindProperty("entries");
            var rectangles = new List<RectRow>();
            for (int i = 0; i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i); var value = entry.FindPropertyRelative("component").objectReferenceValue;
                var rect = value is GameObject go ? go.transform as RectTransform : (value as Component)?.transform as RectTransform;
                if (!rect) continue;
                var corners = new Vector3[4]; rect.GetWorldCorners(corners);
                Vector2 lower = RectTransformUtility.WorldToScreenPoint(camera, corners[0]), upper = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
                rectangles.Add(new RectRow { key = entry.FindPropertyRelative("key").stringValue, x = lower.x, y = lower.y, width = upper.x - lower.x, height = upper.y - lower.y });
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
        [Serializable] sealed class RectRow { public string key; public float x, y, width, height; }
        [Serializable] sealed class Row { public string key, text; }
        sealed class Locale : ILocaleService
        {
            readonly Dictionary<string, string> rows = JsonUtility.FromJson<Texts>(File.ReadAllText("Assets/Game/Modules/Dungeons/Configs/Labels.json")).rows.ToDictionary(row => row.key, row => row.text);
            public string TextLocale => "zh-CN"; public string VoiceLocale => "ja-JP";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => rows.TryGetValue(key, out var text) ? text : key;
        }
    }
}
