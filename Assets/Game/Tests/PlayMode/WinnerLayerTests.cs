#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class WinnerLayerTests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        SpectatorFlowTests flow;

        [UnityTest, Timeout(180000)]
        public IEnumerator RealWinnerGradientCoversNativeDiamondAndConfirmRemainsHittable()
        {
            flow = new SpectatorFlowTests();
            var work = new Stack<IEnumerator>();
            work.Push(flow.RealEightActorObserverVictoryConfirmsAndReleasesItsScene());
            bool inspected = false;
            try
            {
                while (work.Count != 0)
                {
                    var top = work.Peek();
                    if (!top.MoveNext()) { (work.Pop() as IDisposable)?.Dispose(); continue; }
                    var result = Object.FindObjectsOfType<BindingMap>(true)
                        .Where(map => map.name == NodeLabel.Format("MockResult") && map.gameObject.activeInHierarchy).ToArray();
                    if (!inspected && result.Length == 1)
                    {
                        var host = result[0].GetComponentInParent<BattleHudPreview>();
                        Assert.That(host, Is.Not.Null, "Use the actual terminal battle scene, not a backdrop-only Binder fixture.");
                        var simulation = Field(host, "simulation");
                        var binder = Field(simulation, "mockResultPanel");
                        var emblem = binder == null ? null : Field(binder, "emblem") as ISkeletonPlayer;
                        if (emblem?.CurrentAnimation == "victory_loop")
                        {
                            yield return Inspect(result[0], emblem, host);
                            inspected = true;
                        }
                    }
                    if (top.Current is IEnumerator nested) work.Push(nested);
                    else yield return top.Current;
                }
                Assert.That(inspected, Is.True, "The real scene must reach the native settled victory owner.");
            }
            finally { while (work.Count != 0) (work.Pop() as IDisposable)?.Dispose(); }
        }

        [UnityTearDown]
        public IEnumerator ReleaseActualSceneAfterAnyAssertion()
        {
            if (flow != null) yield return flow.ReleaseScenesEvenAfterAnAssertion();
            flow = null;
        }

        static IEnumerator Inspect(BindingMap map, ISkeletonPlayer emblem, BattleHudPreview host)
        {
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null));
            var root = map.GetComponent<Canvas>();
            var backdrop = map.Require<Image>("winnerBackdrop");
            Assert.That(backdrop.enabled && backdrop.gameObject.activeInHierarchy, Is.True);
            Assert.That((Color32)backdrop.color, Is.EqualTo(new Color32(255, 255, 255, 178)), "Retain the original source opacity; do not hide the mask.");
            Assert.That(backdrop.sprite, Is.SameAs(Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Arena/Res/Textures/_grow.png")));
            Assert.That(backdrop.material, Is.SameAs(Assets.LoadAssetAtPath<Material>("Assets/Game/Common/Res/Materials/SourceOverlay.mat")));
            var renderer = emblem.Root.GetComponent<MeshRenderer>();
            var mesh = emblem.Root.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(renderer.enabled && !renderer.forceRenderingOff && emblem.Root.activeInHierarchy, Is.True);
            Assert.That(mesh.vertexCount, Is.GreaterThan(0));
            Assert.That(renderer.sortingOrder, Is.EqualTo(root.sortingOrder + 1));

            var scene = host.gameObject.scene;
            var sceneCanvas = host.GetComponent<Canvas>();
            var scaler = host.GetComponent<CanvasScaler>();
            var camera = sceneCanvas.worldCamera;
            var cameras = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<Camera>())
                .Where(value => value.enabled && !value.targetTexture).OrderBy(value => value.depth).ToArray();
            Assert.That(cameras, Does.Contain(camera));
            var originals = cameras.Select(value => (value.targetTexture, value.rect, value.aspect)).ToArray();
            float oldScale = sceneCanvas.scaleFactor;
            bool oldScaler = scaler.enabled;
            var viewport = camera.GetComponent<BattlePreviewViewport>();
            var apply = typeof(BattlePreviewViewport).GetMethod("ApplyScreen", Members);
            var target = RenderTexture.GetTemporary(2464, 1200, 24);
            var active = RenderTexture.active;
            Texture2D layered = null, below = null;
            Canvas winner = null;
            bool oldOverride = false;
            GameObject eventOwner = null;
            string output = Environment.GetEnvironmentVariable("ASTRAL_WINNER_LAYER_CAPTURE");
            try
            {
                foreach (var value in cameras) { value.targetTexture = target; value.rect = new Rect(0, 0, 1, 1); value.aspect = 2464f / 1200; }
                scaler.enabled = false; sceneCanvas.scaleFactor = Mathf.Min(2464f / 1920, 1200f / 1080);
                apply.Invoke(viewport, new object[] { new Vector2Int(2464, 1200), new Rect(0, 0, 2464, 1200) });
                Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
                var geometry = Geometry(map, camera);
                if (!string.IsNullOrWhiteSpace(output))
                {
                    Assert.That(Path.GetFullPath(output).StartsWith("D:\\", StringComparison.OrdinalIgnoreCase), Is.True);
                    Directory.CreateDirectory(output);
                    File.WriteAllText(Path.Combine(output, "Geometry.json"), geometry.ToString());
                }
                layered = Render(cameras, target);
                if (!string.IsNullOrWhiteSpace(output)) File.WriteAllBytes(Path.Combine(output, "Layered.png"), layered.EncodeToPNG());

                // Fail only after preserving a genuine native scene observation on
                // the original prefab. The RED must not be a synthetic empty scene.
                winner = map.Require<Canvas>("winnerLayer");
                oldOverride = winner.overrideSorting;
                Assert.That(winner.overrideSorting, Is.True);
                Assert.That(winner.sortingLayerID, Is.EqualTo(root.sortingLayerID));
                Assert.That(winner.sortingOrder, Is.EqualTo(root.sortingOrder + 2));
                Assert.That(backdrop.canvas, Is.SameAs(winner));
                Assert.That(winner.GetComponent<GraphicRaycaster>(), Is.Null, "The visual layer must not own a new input surface.");
                Assert.That(winner.GetComponent<CanvasGroup>(), Is.Null, "Do not substitute an alpha change for the original gradient.");
                foreach (string key in new[] { "winnerLabel", "winnerName", "realmName", "drawTitle" })
                    Assert.That(map.Require<GameText>(key).canvas, Is.SameAs(winner), key);
                foreach (string key in new[] { "avatar", "rank", "realmIcon" })
                    Assert.That(map.Require<Image>(key).canvas, Is.SameAs(winner), key);
                Assert.That(map.Require<RectTransform>("emblem").parent, Is.SameAs(map.Require<RectTransform>("layout")));

                var confirm = map.Require<GameButton>("confirm");
                Assert.That(confirm.GetComponentInParent<Canvas>(), Is.SameAs(root));
                Assert.That(map.Require<GameText>("confirmLabel").canvas, Is.SameAs(root));
                var raycaster = root.GetComponent<GraphicRaycaster>();
                Assert.That(raycaster && raycaster.enabled, Is.True);
                if (!EventSystem.current) eventOwner = new GameObject("WinnerInputTest", typeof(EventSystem));
                var input = new PointerEventData(EventSystem.current) {
                    position = RectTransformUtility.WorldToScreenPoint(camera, confirm.transform.TransformPoint(((RectTransform)confirm.transform).rect.center)) };
                var hits = new List<RaycastResult>(); raycaster.Raycast(input, hits);
                Assert.That(hits.Count, Is.GreaterThan(0));
                Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject), Is.SameAs(confirm.gameObject), "The actual root raycaster must still resolve the original confirm.");

                string before = Environment.GetEnvironmentVariable("ASTRAL_WINNER_LAYER_BEFORE");
                if (!string.IsNullOrWhiteSpace(before)) Compare(JObject.Parse(File.ReadAllText(before)), geometry);
                var colors = mesh.colors32;
                float nativeTime = emblem.Time;
                int originalWinnerOrder = winner.sortingOrder;
                // Same native mesh/time/material/alpha; change only the temporary
                // Canvas ordering to reproduce the old above-mask rendering.
                winner.overrideSorting = false; Canvas.ForceUpdateCanvases();
                below = Render(cameras, target);
                Assert.That(emblem.Time, Is.EqualTo(nativeTime));
                Assert.That(mesh.colors32, Is.EqualTo(colors));
                Assert.That((Color32)backdrop.color, Is.EqualTo(new Color32(255, 255, 255, 178)));
                if (!string.IsNullOrWhiteSpace(output)) File.WriteAllBytes(Path.Combine(output, "EmblemAbove.png"), below.EncodeToPNG());
                var label = map.Require<GameText>("winnerLabel").rectTransform;
                var center = RectTransformUtility.WorldToScreenPoint(camera, label.TransformPoint(label.rect.center));
                float maxDecrease = 0; int changed = 0;
                for (int y = Mathf.RoundToInt(center.y) - 31; y <= Mathf.RoundToInt(center.y) - 16; y++)
                for (int x = Mathf.RoundToInt(center.x) - 22; x <= Mathf.RoundToInt(center.x) + 22; x++)
                {
                    var original = below.GetPixel(x, y); var actual = layered.GetPixel(x, y);
                    float decrease = (original.r + original.g + original.b - actual.r - actual.g - actual.b) / 3f;
                    maxDecrease = Mathf.Max(maxDecrease, decrease); if (decrease > .04f) changed++;
                }
                if (!string.IsNullOrWhiteSpace(output)) File.WriteAllText(Path.Combine(output, "LayerProof.json"), new JObject {
                    ["sameNativeFrame"] = true, ["nativeTime"] = nativeTime, ["backdropAlpha"] = 178,
                    ["rootOrder"] = root.sortingOrder, ["nativeOrder"] = renderer.sortingOrder,
                    ["originalWinnerOrder"] = originalWinnerOrder, ["ABLoweredOrder"] = winner.sortingOrder,
                    ["ABOverrideSorting"] = winner.overrideSorting,
                    ["lowerDiamondMeanChannelMaximumDecrease"] = maxDecrease, ["pixelsDecreasedOverPoint04"] = changed,
                    ["limits"] = "Local public terminal DTO, actual eight-model scene. Ordering A/B proves original gradient coverage; not a reference pixel or audio acceptance." }.ToString());
                Assert.That(maxDecrease, Is.GreaterThan(.04f), "The original gradient must visibly weaken the lower native diamond rather than letting it cross the label at full brightness.");
                Assert.That(changed, Is.GreaterThan(3));
            }
            finally
            {
                if (winner) winner.overrideSorting = oldOverride;
                for (int i = 0; i < cameras.Length; i++) { cameras[i].targetTexture = originals[i].targetTexture; cameras[i].rect = originals[i].rect; cameras[i].aspect = originals[i].aspect; }
                sceneCanvas.scaleFactor = oldScale; scaler.enabled = oldScaler;
                apply.Invoke(viewport, new object[] { new Vector2Int(Screen.width, Screen.height), Screen.safeArea });
                Canvas.ForceUpdateCanvases(); RenderTexture.active = active; RenderTexture.ReleaseTemporary(target);
                if (layered) Object.Destroy(layered); if (below) Object.Destroy(below); if (eventOwner) Object.Destroy(eventOwner);
            }
        }

        static Texture2D Render(Camera[] cameras, RenderTexture target)
        {
            foreach (var camera in cameras) camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply(false, false);
            return image;
        }

        static JObject Geometry(BindingMap map, Camera camera)
        {
            var rows = new JObject();
            void Add(string key, RectTransform rect)
            {
                var corners = new Vector3[4]; rect.GetWorldCorners(corners);
                rows[key] = new JObject { ["active"] = rect.gameObject.activeSelf,
                    ["quad"] = new JArray(corners.Select(point => { var pixel = RectTransformUtility.WorldToScreenPoint(camera, point); return new JArray(pixel.x, pixel.y); })) };
            }
            foreach (string key in new[] { "winnerBackdrop", "winnerLabel", "winnerName", "realmName", "realmIcon", "avatarRoot", "rank", "drawTitle", "emblem", "confirm", "confirmLabel" })
                Add(key, (RectTransform)map.Require<Component>(key).transform);
            foreach (string role in new[] { "RuleLeft", "RuleRight" })
                Add(role, map.GetComponentsInChildren<RectTransform>(true).Single(value => value.name == NodeLabel.Format(role)));
            foreach (var rect in map.Require<RectTransform>("avatarRoot").GetComponentsInChildren<RectTransform>(true))
                Add("avatar/" + PathFrom(rect, map.Require<RectTransform>("avatarRoot")), rect);
            return new JObject { ["width"] = 2464, ["height"] = 1200, ["roles"] = rows };
        }
        static void Compare(JObject before, JObject after)
        {
            var a = (JObject)before["roles"]; var b = (JObject)after["roles"];
            Assert.That(b.Properties().Select(value => value.Name).OrderBy(value => value), Is.EqualTo(a.Properties().Select(value => value.Name).OrderBy(value => value)));
            foreach (var row in a.Properties())
            {
                Assert.That((bool)b[row.Name]["active"], Is.EqualTo((bool)row.Value["active"]), row.Name);
                var oldQuad = row.Value["quad"].SelectMany(value => value.Values<float>()).ToArray();
                var newQuad = b[row.Name]["quad"].SelectMany(value => value.Values<float>()).ToArray();
                for (int i = 0; i < oldQuad.Length; i++) Assert.That(newQuad[i], Is.EqualTo(oldQuad[i]).Within(.003f), row.Name + "/" + i);
            }
        }
        static string PathFrom(Transform node, Transform root) => node == root ? "." : PathFrom(node.parent, root) + "/" + node.name + "[" + node.GetSiblingIndex() + "]";
        static object Field(object target, string name) => target.GetType().GetField(name, Members).GetValue(target);
    }
}
#endif
