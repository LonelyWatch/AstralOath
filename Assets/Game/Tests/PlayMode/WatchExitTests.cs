#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class WatchExitTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string Room = "11111111111111111111111111111111", Draft = "22222222222222222222222222222222";
        object fixture;
        readonly List<IDisposable> owners = new List<IDisposable>();

        [SetUp]
        public void UseExistingSoundIsolatedSceneFixture()
        {
            fixture = Activator.CreateInstance(FindTest("MockHudTests"));
            Call(fixture, "IsolateSoundAndScene");
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator ActualObserverUsesNativeDoorAndRestoresPauseArtwork()
        {
            var text = Assets.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(text.text);
            var match = BattlePreviewFactory.Create(Draft, 7723, catalog,
                new[] { "c1001", "c1002", "c1008", "c1005" }, new[] { "c1003", "c1004", "c1062", "c1007" }, duel: true);
            var mapTest = FindTest("BattleMapTests");
            var state = JObject.FromObject(match.Snapshot, JsonSerializer.Create(new JsonSerializerSettings {
                ContractResolver = new CamelCasePropertyNamesContractResolver() }));
            var publicDto = (JObject)mapTest.GetMethod("Public", Static).Invoke(null, new object[] { state });
            var feed = Activator.CreateInstance(mapTest.GetNestedType("PublicFeed", BindingFlags.NonPublic), true);
            feed.GetType().GetField("Value", Instance).SetValue(feed, publicDto);
            var watched = new SpectatorSession(new SpectatorApi(new Uri("http://127.0.0.1:1"), "fixture",
                (string)mapTest.GetField("Archive", Static).GetRawConstantValue(), (HttpMessageHandler)feed), Room, default);
            owners.Add(watched);
            yield return Done(watched.ReadAsync(0, default));
            var type = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession", true);
            var online = type.GetMethod("ForSpectator", Static).Invoke(null, new object[] { watched });
            owners.Add((IDisposable)online);
            Set(online, "Snapshot", match.Snapshot);
            Set(online, "nextPoll", float.MaxValue);
            Set(online, "Players", new BattleOnlinePlayers("观战图标夹具", "客席夹具", "c1001", "c1003", Face("C1001S"), Face("C1003S")));
            Assert.That(Property(online, "IsSpectator"), Is.EqualTo(true));
            Assert.That(Property(online, "CanSubmit"), Is.EqualTo(false));
            BattleHudPreview host = null;
            var assets = Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            yield return (IEnumerator)Call(fixture, "Open", online, assets, catalog, (Action<BattleHudPreview>)(value => host = value));
            var map = (BindingMap)Field(host, "hud");
            var button = map.Require<GameButton>("pause");
            var image = (Image)button.targetGraphic;
            var prefab = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleHud.prefab");
            var original = prefab.GetComponent<BindingMap>().Require<GameButton>("pause");
            var oldImage = (Image)original.targetGraphic;
            Assert.That(FileHash(UnityEditor.AssetDatabase.GetAssetPath(prefab)),
                Is.EqualTo("b8f26311de4acd810dfa6a23a0a66a3d1eb62760f06693ab3f7627f38cf112fb"));
            Assert.That(button.gameObject.activeInHierarchy && button.interactable, Is.True);
            var normal = image.sprite;
            var mode = button.transition;
            var spriteState = button.spriteState;
            var rect = RectJson(image.rectTransform);
            yield return Capture(host, "ObserverExit");
            button.FeedbackSound = GameUiFeedback.Sound.Silent;
            button.OnPointerDown(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
            var pressed = image.overrideSprite;
            yield return Capture(host, "ObserverExitPressed");
            button.OnPointerUp(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
            Call(host, "ClearBinding");
            var report = new JObject { ["observer"] = true, ["requests"] = (int)Field(feed, "Requests"),
                ["posts"] = (int)Field(feed, "Posts"), ["normalGuid"] = Guid(normal), ["pressedGuid"] = Guid(pressed),
                ["pressedStateGuid"] = Guid(spriteState.pressedSprite), ["transition"] = mode.ToString(),
                ["restoredGuid"] = Guid(image.sprite), ["originalGuid"] = Guid(oldImage.sprite),
                ["rectBefore"] = rect, ["rectAfter"] = RectJson(image.rectTransform),
                ["limits"] = "Real8actor scene/Open/readonlyGETowner; no commands, network socket, result or rewards. Existing SpectatorFlowTests retain real exit/unload coverage." };
            Save("Observer", report);
            Assert.That((int)Field(feed, "Posts"), Is.Zero);
            Assert.That(image.sprite, Is.SameAs(oldImage.sprite), "Disposing the watch owner must restore the existing pause art.");
            Assert.That(image.overrideSprite, Is.SameAs(oldImage.overrideSprite), "A pressed/selected exit override must not leak after disposal.");
            Assert.That(button.transition, Is.EqualTo(original.transition));
            Assert.That(button.spriteState, Is.EqualTo(original.spriteState));
            Assert.That(JToken.DeepEquals(rect, RectJson(image.rectTransform)), Is.True, "Artwork swap must not move the existing button.");
            Assert.That(Guid(normal), Is.EqualTo("e261ac9a82525e444981fbcf22fe8d97"), "Observer shows the source DoorExit, not participant Pause.");
            Assert.That(Guid(pressed), Is.EqualTo("0fd343ec70bac5e4180bad14b991b18f"), "Real pointer-down must display source pressed DoorExit.");
            Assert.That(Guid(spriteState.pressedSprite), Is.EqualTo("0fd343ec70bac5e4180bad14b991b18f"));
            Assert.That(mode, Is.EqualTo(Selectable.Transition.SpriteSwap));
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator ExistingArtifactReturnKeepsItsOriginalPauseStyle()
        {
            var text = Assets.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(text.text);
            var match = BattlePreviewFactory.Create(Draft, 7723, catalog,
                new[] { "c1001", "c1002", "c1008", "c1005" }, new[] { "c1003", "c1004", "c1062", "c1007" }, duel: true);
            var type = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession", true);
            var mode = type.Assembly.GetType("AstralOath.Client.BattleScene.OnlineBattleMode", true);
            var online = Activator.CreateInstance(type, Instance, null, new object[] { new Uri("http://127.0.0.1:1"), Room, Draft,
                "fixture-content", "fixture", true, Enum.Parse(mode, "ArtifactTrial"), "fixture-content" }, null);
            owners.Add((IDisposable)online); Set(online, "Snapshot", match.Snapshot); Set(online, "nextPoll", float.MaxValue);
            Set(online, "Players", new BattleOnlinePlayers("试战夹具", "客席夹具", "c1001", "c1003", Face("C1001S"), Face("C1003S")));
            BattleHudPreview host = null;
            var assets = Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            yield return (IEnumerator)Call(fixture, "Open", online, assets, catalog, (Action<BattleHudPreview>)(value => host = value));
            var button = ((BindingMap)Field(host, "hud")).Require<GameButton>("pause");
            var original = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleHud.prefab").GetComponent<BindingMap>().Require<GameButton>("pause");
            Assert.That(Property(online, "IsSpectator"), Is.EqualTo(false));
            Assert.That(button.gameObject.activeInHierarchy && button.interactable, Is.True);
            Assert.That(((Image)button.targetGraphic).sprite, Is.SameAs(((Image)original.targetGraphic).sprite));
            Assert.That(button.transition, Is.EqualTo(original.transition));
            Assert.That(button.spriteState, Is.EqualTo(original.spriteState));
        }

        [UnityTearDown]
        public IEnumerator ReleaseOnlyOwnedSceneAndSessions()
        {
            if (fixture != null) yield return (IEnumerator)Call(fixture, "Cleanup");
            fixture = null; foreach (var owner in owners) owner.Dispose(); owners.Clear();
        }
        static Type FindTest(string name) => AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("AstralOath.Client.Tests." + name, false)).Single(t => t != null);
        static object Property(object target, string name) => target.GetType().GetProperty(name, Instance).GetValue(target);
        static object Field(object target, string name) => target.GetType().GetField(name, Instance).GetValue(target);
        static void Set(object target, string name, object value) { var f = target.GetType().GetField(name, Instance); if (f != null) f.SetValue(target, value); else target.GetType().GetProperty(name, Instance).SetValue(target, value); }
        static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Instance).Invoke(target, args);
        static IEnumerator Capture(BattleHudPreview host, string name)
        {
            string folder = Environment.GetEnvironmentVariable("ASTRAL_WATCH_EXIT_QA");
            if (Environment.GetEnvironmentVariable("ASTRAL_WATCH_EXIT_CAPTURE") != "1" || string.IsNullOrWhiteSpace(folder)) yield break;
            yield return (IEnumerator)FindTest("BattleActionFeedbackVisualTests").GetMethod("CaptureScene", Static)
                .Invoke(null, new object[] { host.gameObject.scene, name, Path.Combine(folder, "Frames"), 2464, 1200 });
        }
        static Sprite Face(string name) => Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Hud/Faces/" + name + ".png");
        static string Guid(Sprite sprite) => sprite ? UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(sprite)) : "";
        static JObject RectJson(RectTransform r) => new JObject { ["min"] = r.anchorMin.ToString("R"), ["max"] = r.anchorMax.ToString("R"),
            ["pivot"] = r.pivot.ToString("R"), ["position"] = r.anchoredPosition.ToString("R"), ["size"] = r.sizeDelta.ToString("R") };
        static IEnumerator Done(Task task) { float end = Time.realtimeSinceStartup + 90; while (!task.IsCompleted) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end)); yield return null; } task.GetAwaiter().GetResult(); }
        static string FileHash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
        static void Save(string name, JObject data) { string folder = Environment.GetEnvironmentVariable("ASTRAL_WATCH_EXIT_QA"); if (string.IsNullOrEmpty(folder)) return; Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, name + ".json"), data.ToString()); }
    }
}
#endif
