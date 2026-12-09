#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class FrenzyCapture
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [UnityTest, Timeout(120000)]
        public IEnumerator CaptureActualFrenzyPrefabAgainstTheArenaBackdrop()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_FRENZY_CAPTURE");
            Assert.That(Path.IsPathRooted(output), Is.True, "Use a new D-drive artifact folder.");
            Assert.That(!Directory.Exists(output) || !Directory.EnumerateFileSystemEntries(output).Any(), Is.True);
            Directory.CreateDirectory(output);
            // Freeze actual executing-root inputs before any Binder/prefab is instantiated.
            var inputs = CaptureInputs();
            string inputPath = Path.Combine(output, "Inputs.json");
            File.WriteAllText(inputPath, inputs.ToString());
            var records = new JArray();
            using (var scene = new Fixture())
            {
                var match = Match(); int completed = 0;
                foreach (var frame in new[] {
                    ("Stage0Open", 2464, 1200, 1, true), ("Stage0Closed", 2464, 1200, 1, false),
                    ("Stage1Open", 2464, 1200, 9, true), ("Stage3Open", 2464, 1200, 26, true),
                    ("Stage7Open", 2464, 1200, 52, true), ("WideOpen", 3440, 1440, 52, true),
                    ("NarrowOpen", 1280, 1024, 52, true), ("ReturnOpen", 2464, 1200, 52, true) })
                {
                    while (completed < frame.Item4) Advance(match, (ulong)++completed);
                    scene.Resize(frame.Item2, frame.Item3); scene.Update(match.Snapshot);
                    scene.Open(frame.Item5); yield return new WaitForSecondsRealtime(.25f);
                    records.Add(scene.Save(output, frame.Item1, match.Snapshot));
                }
                Assert.That(scene.AudioSources, Is.Zero);
                File.WriteAllText(Path.Combine(output, "Receipt.json"), new JObject {
                    ["inputManifest"] = "Inputs.json", ["inputManifestSha256"] = FileHash(inputPath),
                    ["sourceRoot"] = inputs["sourceRoot"], ["comparisonRoot"] = inputs["comparisonRoot"],
                    ["fixture"] = "Actual BattleFrenzy Binder + selected TransitionAssets backdrop reference; no actors, HTTP, skill effects, rewards or sound.",
                    ["backgroundAsset"] = scene.BackdropPath, ["backgroundGuid"] = scene.BackdropGuid,
                    ["backgroundField"] = scene.BackdropField,
                    ["backgroundSelection"] = "mockBackdrop when populated; otherwise existing arenaBackdrop. Static sprite fixture, not native scene layering or camera equivalence.",
                    ["actors"] = 0, ["networkRequests"] = 0, ["audioSources"] = 0,
                    ["notAcceptance"] = "This is a small UI visual fixture, not full in-scene gameplay or source video animation timing acceptance.",
                    ["frames"] = records }.ToString());
            }
        }

        static JObject CaptureInputs()
        {
            string sourceRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string comparisonRoot = Environment.GetEnvironmentVariable("ASTRAL_FRENZY_MAIN_ROOT");
            if (!string.IsNullOrEmpty(comparisonRoot)) comparisonRoot = Path.GetFullPath(comparisonRoot);
            var files = new JArray(); var differences = new JArray();
            foreach (string path in new[] {
                "Assets/Game/Modules/BattleScene/Res/Prefab/BattleFrenzy.prefab",
                "Config/BattleFrenzy/Copy.json", "Config/BattleFrenzy/Art.json",
                "Assets/Game/Modules/BattleScene/Scripts/BattleFrenzy.cs",
                "Assets/Game/Modules/BattleScene/Scripts/BattleFrenzyBinder.cs",
                "Assets/Game/Editor/BattleFrenzyGen.cs",
                "Assets/Game/Tests/PlayMode/FrenzyCapture.cs" })
                files.Add(Pin(path));
            var art = JObject.Parse(File.ReadAllText(Path.Combine(sourceRoot, "Config/BattleFrenzy/Art.json")));
            string originals = Environment.GetEnvironmentVariable("ASTRAL_FRENZY_ART_SOURCE");
            if (string.IsNullOrWhiteSpace(originals)) originals = global::AstralOath.Editor.SourceOrigins.Resolve((string)art["sourceDirectory"]);
            var sprites = new JArray();
            foreach (JObject row in art["rows"])
            {
                string path = "Assets/Game/Modules/BattleScene/Res/Textures/Frenzy/" + (string)row["name"] + ".png";
                string original = Path.Combine(originals, (string)row["source"]);
                sprites.Add(new JObject {
                    ["name"] = row["name"], ["asset"] = Pin(path),
                    ["originalPath"] = original, ["originalExists"] = File.Exists(original),
                    ["originalSha256"] = File.Exists(original) ? FileHash(original) : null,
                    ["manifestOriginalSha256"] = row["sha256"] });
            }
            return new JObject {
                ["sourceRoot"] = sourceRoot, ["comparisonRoot"] = comparisonRoot,
                ["differentRoot"] = !string.IsNullOrEmpty(comparisonRoot) &&
                    !string.Equals(sourceRoot, comparisonRoot, StringComparison.OrdinalIgnoreCase),
                ["files"] = files, ["spriteSources"] = sprites, ["sourceRootDifferences"] = differences,
                ["limits"] = "Read-only provenance before rendering; optional Main comparison is not UI input or proof of commit/package." };
            JObject Pin(string relative)
            {
                string path = Path.Combine(sourceRoot, relative), meta = path + ".meta";
                string sha = File.Exists(path) ? FileHash(path) : null;
                string main = string.IsNullOrEmpty(comparisonRoot) ? null : Path.Combine(comparisonRoot, relative);
                string mainSha = main != null && File.Exists(main) ? FileHash(main) : null;
                string metaSha = File.Exists(meta) ? FileHash(meta) : null;
                string mainMetaSha = main != null && File.Exists(main + ".meta") ? FileHash(main + ".meta") : null;
                if ((sha != null && mainSha != null && sha != mainSha) ||
                    (metaSha != null && mainMetaSha != null && metaSha != mainMetaSha)) differences.Add(new JObject {
                    ["path"] = relative, ["executingSha256"] = sha, ["comparisonSha256"] = mainSha,
                    ["executingMetaSha256"] = metaSha, ["comparisonMetaSha256"] = mainMetaSha });
                var guid = File.Exists(meta) ? Regex.Match(File.ReadAllText(meta), @"(?m)^guid:\s*(\S+)") : null;
                return new JObject {
                    ["path"] = relative, ["exists"] = File.Exists(path), ["sha256"] = sha,
                    ["metaSha256"] = metaSha, ["comparisonMetaSha256"] = mainMetaSha,
                    ["guid"] = guid != null && guid.Success ? guid.Groups[1].Value : null,
                    ["comparisonExists"] = main != null && File.Exists(main), ["comparisonSha256"] = mainSha };
            }
        }
        static string FileHash(string path)
        {
            using var file = File.OpenRead(path); using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
        }

        sealed class Fixture : IDisposable
        {
            readonly GameObject canvas, cameraRoot; readonly Camera camera; readonly BindingScope owner = new BindingScope(CancellationToken.None);
            readonly object binder; readonly BindingMap map; readonly JObject copy;
            RenderTexture target;
            internal readonly string BackdropPath, BackdropGuid, BackdropField;
            internal int AudioSources => canvas.GetComponentsInChildren<AudioSource>(true).Length;
            internal Fixture()
            {
                cameraRoot = new GameObject("FrenzyCaptureCamera", typeof(Camera)); camera = cameraRoot.GetComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10); camera.orthographic = true; camera.orthographicSize = 5;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black; camera.cullingMask = 1 << 31;
                camera.nearClipPlane = .1f; camera.farClipPlane = 100; camera.allowHDR = false; camera.allowMSAA = false;
                canvas = new GameObject("FrenzyCaptureCanvas", typeof(RectTransform), typeof(Canvas));
                var surface = canvas.GetComponent<Canvas>(); surface.renderMode = RenderMode.ScreenSpaceCamera;
                surface.worldCamera = camera; surface.planeDistance = 10; surface.scaleFactor = 1;
                var assets = AstralOath.Editor.NameAssetDb.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstrOaOnlTransit4EDB.asset");
                Assert.That(assets, Is.Not.Null);
                var fields = new SerializedObject(assets);
                var background = fields.FindProperty("mockBackdrop")?.objectReferenceValue as Sprite;
                BackdropField = background ? "mockBackdrop" : "arenaBackdrop";
                if (!background) background = fields.FindProperty("arenaBackdrop").objectReferenceValue as Sprite;
                Assert.That(background, Is.Not.Null, "Only the actual selected TransitionAssets backdrop reference is allowed.");
                BackdropPath = AssetDatabase.GetAssetPath(background); BackdropGuid = AssetDatabase.AssetPathToGUID(BackdropPath);
                var back = new GameObject("ArenaBackdrop", typeof(RectTransform), typeof(Image), typeof(AspectRatioFitter));
                back.transform.SetParent(canvas.transform, false); back.GetComponent<Image>().sprite = background; back.GetComponent<Image>().raycastTarget = false;
                var fit = back.GetComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = background.rect.width / background.rect.height;
                copy = JObject.Parse(File.ReadAllText("Config/BattleFrenzy/Copy.json"));
                var prefab = AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleFrenzy.prefab"); Assert.That(prefab, Is.Not.Null);
                var type = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleFrenzyBinder", true);
                binder = Activator.CreateInstance(type, Flags, null, new object[] { canvas.transform, prefab, owner, (Func<string, string>)Label }, CultureInfo.InvariantCulture);
                map = canvas.transform.GetChild(1).GetComponent<BindingMap>(); Assert.That(map, Is.Not.Null);
                var mark = new GameObject("FixtureWatermark", typeof(RectTransform), typeof(GameText)); mark.transform.SetParent(canvas.transform, false);
                var rect = (RectTransform)mark.transform; rect.anchorMin = rect.anchorMax = new Vector2(0, 0); rect.pivot = new Vector2(0, 0);
                rect.anchoredPosition = new Vector2(12, 10); rect.sizeDelta = new Vector2(1600, 36);
                var text = mark.GetComponent<GameText>(); text.font = AstralOath.Editor.NameAssetDb.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
                text.fontSize = 20; text.text = "FRENZY UI FIXTURE / REAL BATTLE BACKDROP / NO ACTORS, NETWORK OR AUDIO";
                text.color = Color.white; text.raycastTarget = false; text.enableWordWrapping = false; text.alignment = TextAlignmentOptions.MidlineLeft;
                foreach (Transform node in canvas.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 31;
            }
            string Label(string key) { string suffix = key.Substring("battle.frenzy.".Length); return (string)copy["frenzy" + char.ToUpperInvariant(suffix[0]) + suffix.Substring(1)]; }
            internal void Resize(int width, int height)
            {
                camera.targetTexture = null; if (target) { target.Release(); Object.DestroyImmediate(target); }
                target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32); target.Create(); camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();
            }
            internal void Update(BattleSnapshot snapshot) => binder.GetType().GetMethod("Update", Flags).Invoke(binder, new object[] { snapshot });
            internal void Open(bool value) { if (map.Require<GameObject>("tooltip").activeSelf != value) map.Require<GameButton>("toggle").onClick.Invoke(); }
            internal JObject Save(string output, string name, BattleSnapshot snapshot)
            {
                Canvas.ForceUpdateCanvases(); foreach (var text in canvas.GetComponentsInChildren<GameText>()) text.ForceMeshUpdate();
                camera.Render(); var prior = RenderTexture.active; RenderTexture.active = target;
                var texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
                try { texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); texture.Apply(); File.WriteAllBytes(Path.Combine(output, name + ".png"), texture.EncodeToPNG()); }
                finally { RenderTexture.active = prior; Object.DestroyImmediate(texture); }
                var texts = new JArray(canvas.GetComponentsInChildren<GameText>().Select(text => new JObject {
                    ["name"] = text.name, ["text"] = text.text, ["font"] = text.font.name,
                    ["fontSize"] = text.fontSize, ["glyphCount"] = text.textInfo.characterCount,
                    ["fallbackFonts"] = new JArray(text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(c => c.isVisible).Select(c => c.fontAsset.name).Distinct()) }));
                Assert.That(texts.Count, Is.GreaterThanOrEqualTo(3), "Closed state retains the counter's two numbers and fixture watermark.");
                foreach (JObject text in texts) Assert.That((int)text["glyphCount"], Is.GreaterThan(0), (string)text["name"]);
                return new JObject { ["file"] = name + ".png", ["width"] = target.width, ["height"] = target.height,
                    ["stage"] = snapshot.Frenzy.Stage.Stage, ["completedTurns"] = snapshot.Frenzy.CompletedTurns,
                    ["open"] = map.Require<GameObject>("tooltip").activeSelf, ["texts"] = texts };
            }
            public void Dispose()
            {
                owner.Dispose(); camera.targetTexture = null;
                if (target) { target.Release(); Object.DestroyImmediate(target); }
                Object.DestroyImmediate(canvas); Object.DestroyImmediate(cameraRoot);
            }
        }
        static BattleMatch Match()
        {
            int[] threshold = { 9, 18, 26, 34, 40, 46, 52 }, attack = { 0, 0, 1000, 3000, 5000, 7500, 10000 },
                hp = { 0, 0, 500, 1000, 1500, 2000, 3000 }, heal = { 0, 0, 1000, 2000, 3000, 5000, 7000 }, shield = { 0, 0, 1000, 2000, 4000, 6000, 9000 };
            var profile = new BattleFrenzyRules("ui.capture", threshold.Select((n, i) => new BattleFrenzyStage(i + 1, n, attack[i], attack[i], hp[i], heal[i], shield[i])));
            BattleUnit Unit(string id, BattleSide side, int speed) => BattleUnit.CreateMonster(id, new MonsterDefinition("capture", "capture", BattleElement.Fire,
                new BattleUnitForm("base", "monster", new[] { "wait" })), new BattleSlot(side, 1), 1, MonsterRank.Normal, new BattleStats(20, 100, 10, speed));
            return new BattleMatch("frenzy.capture", 21, 42, new BattleFormation(new[] { Unit("a", BattleSide.Ally, 120), Unit("b", BattleSide.Enemy, 100) }), new Wait(), new BattleFlowRules(frenzy: profile));
        }
        static void Advance(BattleMatch match, ulong sequence)
        {
            var actor = match.Snapshot.GetUnit(match.Snapshot.CurrentActorId); string target = match.Snapshot.Units.First(u => u.Slot.Side != actor.Slot.Side).InstanceId;
            Assert.That(match.Submit(new BattleSkillCommand("frenzy.capture", 21, sequence, "capture-" + sequence, actor.InstanceId, "wait", target)).Status, Is.EqualTo(BattleCommandStatus.Accepted));
        }
        sealed class Wait : IBattleActionResolver
        {
            public bool TryResolve(BattleActionContext context, BattleSkillCommand command, BattleRandom random, out BattleActionResolution resolution)
            { resolution = new BattleActionResolution(Array.Empty<BattleChange>()); return true; }
        }
    }
}
#endif
