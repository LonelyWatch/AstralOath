#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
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
    public sealed class EntryAnchorProbe
    {
        const string ScopeSHA = "16130519f0121d7f149b94ea672f51216c7fafcd0350f1887f12db8347f8526d";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type ScreenType = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.EntryScreen", true);
        static readonly string[] States = { "Login", "AuthLogin", "AuthLoginMessage", "AuthRegister", "AuthRegisterMessage", "AuthBusy", "Realm", "Checking", "Consent", "DownloadZero", "DownloadHalf", "DownloadFull", "Restart", "ForceVersion", "ForceNoVersion", "Failure", "Ready", "FallbackPatch" };
        static JObject Scope()
        {
            string path = Environment.GetEnvironmentVariable("ASTRAL_ENTRY_ANCHOR_SCOPE");
            Assert.That(Hash(path), Is.EqualTo(ScopeSHA));
            return JObject.Parse(File.ReadAllText(path));
        }

        [Test]
        public void FixedStartupControlsUseStandardSemanticAxes()
        {
            Scope();
            using var fixture = new Fixture();
            fixture.Resize(1920, 1080);
            fixture.Show("Login");
            fixture.Layout();
            var roles = fixture.Owned();
            Assert.That(roles.Count, Is.GreaterThan(5));
            foreach (var r in roles)
                if (!Boundary(r)) Assert.That(Standard(r), Is.True, PathOf(r, fixture.Root));
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator MeasureActualStartupStatesAndResizeWithoutAdmission()
        {
            var scope = Scope();
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASTRAL_ENTRY_ANCHOR_BEFORE")))
                Assert.That(Hash("Assets/Game/Bootstrap/EntryScreen.cs"), Is.EqualTo((string)scope["sourceHashes"]["Assets/Game/Bootstrap/EntryScreen.cs"]), "Before must run the original startup presenter.");
            string output = Environment.GetEnvironmentVariable("ASTRAL_ENTRY_ANCHOR_OUT");
            Assert.That(System.IO.Path.IsPathRooted(output), Is.True);
            Assert.That(!Directory.Exists(output) || !Directory.EnumerateFileSystemEntries(output).Any(), Is.True);
            Directory.CreateDirectory(output);
            var pins = new JObject();
            foreach (string kind in new[] { "assetHashes", "metaHashes" })
                foreach (var p in ((JObject)scope[kind]).Properties())
                {
                    Assert.That(Hash(p.Name), Is.EqualTo((string)p.Value), p.Name);
                    pins[p.Name] = Hash(p.Name);
                }
            var rows = new JArray();
            var frames = new JArray();
            var result = new JObject
            {
                ["complete"] = false, ["scopeSHA"] = ScopeSHA, ["sourceHashes"] = pins,
                ["runtimeSourceHashes"] = new JObject(((JObject)scope["sourceHashes"]).Properties().Select(p => new JProperty(p.Name, Hash(p.Name)))),
                ["projection"] = scope["projection"], ["boundaries"] = scope["boundaries"],
                ["rows"] = rows, ["frames"] = frames
            };
            if (File.Exists("Assets/Game/Bootstrap/EntryLayout.cs"))
                result["runtimeSourceHashes"]["Assets/Game/Bootstrap/EntryLayout.cs"] = Hash("Assets/Game/Bootstrap/EntryLayout.cs");
            try
            {
                using var fixture = new Fixture();
                foreach (string state in States)
                {
                    fixture.Show(state);
                    yield return null; // Let ReleasePanel destroy only its previous page and TMP finish native setup.
                    int resize = 0;
                    foreach (var size in (JArray)scope["ratios"])
                    {
                        int width = (int)size[0], height = (int)size[1];
                        fixture.Resize(width, height);
                        fixture.Layout();
                        yield return null;
                        fixture.Layout();
                        var owned = new HashSet<RectTransform>(fixture.Owned());
                        Assert.That(owned.Count, Is.GreaterThan(5), state);
                        foreach (var rect in fixture.Root.GetComponentsInChildren<RectTransform>(true))
                        {
                            Assert.That(rect.parent, Is.Not.Null);
                            var parent = rect.parent as RectTransform;
                            Assert.That(parent, Is.Not.Null);
                            string role = PathOf(rect, fixture.Root);
                            bool target = owned.Contains(rect) && !Boundary(rect);
                            if (owned.Contains(rect))
                            {
                                Assert.That(parent.rect.width, Is.GreaterThan(0), state + "/" + role + "/parentWidth");
                                Assert.That(parent.rect.height, Is.GreaterThan(0), state + "/" + role + "/parentHeight");
                                Assert.That(rect.rect.width, Is.GreaterThanOrEqualTo(0), state + "/" + role);
                                Assert.That(rect.rect.height, Is.GreaterThan(0), state + "/" + role);
                            }
                            rows.Add(new JObject
                            {
                                ["state"] = state, ["resize"] = resize, ["width"] = width, ["height"] = height,
                                ["path"] = role, ["owned"] = owned.Contains(rect), ["target"] = target,
                                ["boundary"] = Boundary(rect), ["root"] = Rect(rect, fixture.Surface),
                                ["parent"] = Rect(parent, fixture.Surface), ["saved"] = Saved(rect), ["visual"] = Visual(rect)
                            });
                        }
                        var fill = fixture.Fill;
                        if (state.StartsWith("Download", StringComparison.Ordinal))
                        {
                            Assert.That(fill, Is.Not.Null);
                            float fraction = state == "DownloadZero" ? 0 : state == "DownloadHalf" ? .5f : 1;
                            Assert.That(fill.anchorMin, Is.EqualTo(Vector2.zero));
                            Assert.That(fill.anchorMax, Is.EqualTo(new Vector2(fraction, 1)));
                        }
                        fixture.AssertReadOnly();
                        frames.Add(new JObject
                        {
                            ["state"] = state, ["resize"] = resize++, ["width"] = width, ["height"] = height,
                            ["surface"] = Rect(fixture.Surface, fixture.Surface), ["scale"] = fixture.Scale,
                            ["ownedCount"] = owned.Count, ["pending"] = fixture.Pending == null ? "None" : fixture.Pending.IsCompleted ? "Completed" : "Waiting",
                            ["audioPlaying"] = 0, ["httpOrBootstrapStarted"] = false,
                            ["inputFields"] = new JArray(fixture.Root.GetComponentsInChildren<TMP_InputField>(true).Select(x => new JObject
                            {
                                ["path"] = PathOf(x.transform, fixture.Root), ["limit"] = x.characterLimit,
                                ["contentType"] = x.contentType.ToString(), ["interactable"] = x.interactable,
                                ["viewport"] = PathOf(x.textViewport, fixture.Root), ["text"] = PathOf(x.textComponent.transform, fixture.Root)
                            }))
                        });
                    }
                }
                Assert.That(frames.Count, Is.EqualTo(90));
                Assert.That(rows.Select(x => x["state"] + "|" + x["resize"] + "|" + x["path"]).Distinct().Count(), Is.EqualTo(rows.Count), "Every repeated FieldLabel and native child needs a unique sibling address.");
                foreach (var p in pins.Properties()) Assert.That(Hash(p.Name), Is.EqualTo((string)p.Value), "No persistent assets may be saved by this fixture.");
                result["complete"] = true;
                string prior = Environment.GetEnvironmentVariable("ASTRAL_ENTRY_ANCHOR_BEFORE");
                if (!string.IsNullOrEmpty(prior))
                {
                    Assert.That(Hash(prior), Is.EqualTo("de8535d006cd79edc0b9af58171faca1667367829d7c10ef1b0a729ec7047096"), "Compare only the genuine original V2 source's 90 frames.");
                    File.WriteAllText(System.IO.Path.Combine(output, "GeometryDelta.json"), Compare(JObject.Parse(File.ReadAllText(prior)), result).ToString());
                }
            }
            finally { File.WriteAllText(System.IO.Path.Combine(output, "Geometry.json"), result.ToString()); }
        }

        sealed class Fixture : IDisposable
        {
            internal readonly RectTransform Surface, Root;
            internal readonly object Screen;
            internal Task Pending;
            internal float Scale;
            readonly CancellationTokenSource cancel = new CancellationTokenSource();
            readonly HashSet<string> names;
            internal RectTransform Fill => (RectTransform)Get(Screen, "progressFill");
            internal Fixture()
            {
                try
                {
                    Surface = (RectTransform)new GameObject("EntryAnchorCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GameUiFeedback)).transform;
                    Surface.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                    Surface.GetComponent<Canvas>().enabled = false;
                    var scaler = Surface.GetComponent<CanvasScaler>();
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
                    scaler.matchWidthOrHeight = 1; scaler.enabled = false;
                    var template = new GameObject("EntryFontTemplate", typeof(RectTransform), typeof(GameText)).GetComponent<GameText>();
                    template.transform.SetParent(Surface, false); template.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
                    Assert.That(template.font, Is.Not.Null); template.gameObject.SetActive(false);
                    Screen = Activator.CreateInstance(ScreenType, Hidden, null, new object[] { Surface, template }, null);
                    Root = (RectTransform)Get(Screen, "root");
                    foreach (var safe in Root.GetComponentsInChildren<SafeAreaLayout>(true))
                    {
                        safe.enabled = false;
                        var r = (RectTransform)safe.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
                    }
                    string source = File.ReadAllText("Assets/Game/Bootstrap/EntryScreen.cs");
                    names = new HashSet<string>(Regex.Matches(source, "Box\\(\"([^\"]+)\"").Cast<Match>().Select(x => NodeLabel.Format(x.Groups[1].Value)));
                    foreach (string name in new[] { "Login dialog", "Registration dialog", "Authentication pending", "Realm selection", "entry.account", "entry.password", "entry.email", "entry.code" }) names.Add(NodeLabel.Format(name));
                    Resize(1920, 1080);
                }
                catch { Dispose(); throw; }
            }
            internal void Resize(int width, int height)
            {
                Scale = height / 1080f; Surface.sizeDelta = new Vector2(width / Scale, 1080);
                Surface.localScale = Vector3.one * Scale; Surface.position = new Vector3(width * .5f, height * .5f, 0);
            }
            internal List<RectTransform> Owned() => Root.GetComponentsInChildren<RectTransform>(true).Where(x => names.Contains(x.name)).ToList();
            internal void Show(string state)
            {
                object value;
                switch (state)
                {
                    case "Login": value = Call("WaitForLoginAsync", cancel.Token); break;
                    case "AuthLogin": value = Call("ShowAuthAsync", false, "NodeAccount", "", "", cancel.Token); break;
                    case "AuthLoginMessage": value = Call("ShowAuthAsync", false, "NodeAccount", "", "节点测试提示", cancel.Token); break;
                    case "AuthRegister": value = Call("ShowAuthAsync", true, "NodeAccount", "node@example.invalid", "", cancel.Token); break;
                    case "AuthRegisterMessage": value = Call("ShowAuthAsync", true, "NodeAccount", "node@example.invalid", "节点测试提示", cancel.Token); break;
                    case "AuthBusy": value = Call("ShowAuthBusy"); break;
                    case "Realm": value = Call("SelectRealmAsync", "节点测试服务器", cancel.Token); break;
                    case "Checking": value = Call("ShowChecking"); break;
                    case "Consent": value = Call("ConfirmDownloadAsync", 1048576L, cancel.Token); break;
                    case "DownloadZero": value = Call("ShowDownload", 0L, 1048576L, 0d); break;
                    case "DownloadHalf": value = Call("ShowDownload", 524288L, 1048576L, 32768d); break;
                    case "DownloadFull": value = Call("ShowDownload", 1048576L, 1048576L, 32768d); break;
                    case "Restart": value = Call("ShowRestartAsync", cancel.Token); break;
                    case "ForceVersion": value = Call("ShowForceAsync", "0.2.0", cancel.Token); break;
                    case "ForceNoVersion": value = Call("ShowForceAsync", "", cancel.Token); break;
                    case "Failure": value = Call("ShowFailureAsync", "节点测试连接提示", cancel.Token); break;
                    case "Ready": value = Call("WaitForStartAsync", null, cancel.Token); break;
                    case "FallbackPatch":
                        var art = (IDictionary<string, Sprite>)Get(Screen, "art"); art["PatchPanel"] = null; art["Divider"] = null;
                        value = Call("ShowChecking"); break;
                    default: throw new ArgumentOutOfRangeException(nameof(state));
                }
                Pending = value as Task;
                foreach (var b in Root.GetComponentsInChildren<MonoBehaviour>(true))
                    if (b.GetType().FullName == "AstralOath.Client.Bootstrap.EntryScreenPulse") b.enabled = false;
            }
            internal void Layout()
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(Root);
                foreach (var aspect in Root.GetComponentsInChildren<AspectRatioFitter>(true)) { aspect.SetLayoutHorizontal(); aspect.SetLayoutVertical(); }
                Canvas.ForceUpdateCanvases();
            }
            object Call(string method, params object[] args) => ScreenType.GetMethod(method, Hidden).Invoke(Screen, args);
            internal void AssertReadOnly()
            {
                Assert.That(Surface.GetComponentsInChildren<FoundationBootstrap>(true), Is.Empty);
                Assert.That(Surface.GetComponentsInChildren<AudioSource>(true).Any(x => x.isPlaying), Is.False);
                Assert.That(Surface.GetComponentsInChildren<MeshRenderer>(true), Is.Empty);
                if (Pending != null) Assert.That(Pending.IsCompleted, Is.False);
            }
            public void Dispose()
            {
                cancel.Cancel(); (Screen as IDisposable)?.Dispose();
                if (Surface) Object.DestroyImmediate(Surface.gameObject); cancel.Dispose();
            }
        }

        static JObject Compare(JObject a, JObject b)
        {
            Assert.That((bool)a["complete"], Is.True);
            float maximum = 0; int vectors = 0;
            void V(JToken x, JToken y, string path)
            {
                Assert.That(x.Count(), Is.EqualTo(y.Count()), path); float square = 0;
                for (int i = 0; i < x.Count(); i++) { float d = (float)x[i] - (float)y[i]; square += d * d; }
                float distance = Mathf.Sqrt(square); maximum = Mathf.Max(maximum, distance); vectors++;
                Assert.That(distance, Is.LessThanOrEqualTo(.003f), path);
            }
            void B(JToken x, JToken y, string path)
            {
                V(x["size"], y["size"], path + "/size"); Exact(x["scale"], y["scale"], path + "/scale");
                foreach (string space in new[] { "world", "relative" }) for (int i = 0; i < 4; i++) V(x[space][i], y[space][i], path + "/" + space);
            }
            string Key(JToken x) => x["state"] + "|" + x["resize"] + "|" + x["path"];
            var old = a["rows"].ToDictionary(Key); Assert.That(b["rows"].Select(Key), Is.EquivalentTo(old.Keys));
            foreach (var row in b["rows"])
            {
                var before = old[Key(row)];
                foreach (string f in new[] { "owned", "target", "boundary", "visual" }) Exact(before[f], row[f], Key(row) + "/" + f);
                Exact(before["saved"]["pivot"], row["saved"]["pivot"], Key(row) + "/pivot");
                B(before["root"], row["root"], Key(row)); B(before["parent"], row["parent"], Key(row) + "/parent");
                if ((bool)row["target"]) Assert.That(Standard(row["saved"]), Is.True, Key(row));
                else Exact(before["saved"], row["saved"], Key(row) + "/nativeOrBoundary");
            }
            Assert.That(a["frames"].Count(), Is.EqualTo(b["frames"].Count()));
            for (int i = 0; i < a["frames"].Count(); i++)
            {
                var x = a["frames"][i]; var y = b["frames"][i]; B(x["surface"], y["surface"], "frames/" + i);
                foreach (string f in new[] { "state", "resize", "width", "height", "scale", "ownedCount", "pending", "audioPlaying", "httpOrBootstrapStarted", "inputFields" }) Exact(x[f], y[f], "frames/" + i + "/" + f);
            }
            Exact(a["sourceHashes"], b["sourceHashes"], "assetMeta");
            return new JObject { ["passed"] = true, ["rows"] = old.Count, ["frames"] = 90, ["vectors"] = vectors, ["maximumEuclidean"] = maximum, ["tolerance"] = .003f };
        }
        static void Exact(JToken a, JToken b, string path)
        {
            bool number = a.Type == JTokenType.Float || a.Type == JTokenType.Integer;
            Assert.That(number ? b.Type == JTokenType.Float || b.Type == JTokenType.Integer : a.Type == b.Type, Is.True, path);
            if (number) { Assert.That((float)a, Is.EqualTo((float)b), path); return; }
            if (a is JArray array) { Assert.That(b.Count(), Is.EqualTo(array.Count), path); for (int i = 0; i < array.Count; i++) Exact(array[i], b[i], path + "/" + i); return; }
            if (a is JObject obj) { Assert.That(((JObject)b).Properties().Select(x => x.Name), Is.EquivalentTo(obj.Properties().Select(x => x.Name)), path); foreach (var p in obj.Properties()) Exact(p.Value, b[p.Name], path + "/" + p.Name); return; }
            Assert.That(JToken.DeepEquals(a, b), Is.True, path);
        }
        static bool Boundary(RectTransform r) => r.name == NodeLabel.Format("Download fill") || r.name == NodeLabel.Format("Title background") || r.name == NodeLabel.Format("Startup safe area");
        static bool Axis(float min, float max) => min == max && (min == 0 || min == .5f || min == 1) || min == 0 && max == 1;
        static bool Standard(RectTransform r) => Axis(r.anchorMin.x, r.anchorMax.x) && Axis(r.anchorMin.y, r.anchorMax.y);
        static bool Standard(JToken saved) => Axis((float)saved["min"][0], (float)saved["max"][0]) && Axis((float)saved["min"][1], (float)saved["max"][1]);
        static JObject Saved(RectTransform r) => new JObject { ["min"] = new JArray(r.anchorMin.x, r.anchorMin.y), ["max"] = new JArray(r.anchorMax.x, r.anchorMax.y), ["position"] = new JArray(r.anchoredPosition.x, r.anchoredPosition.y), ["size"] = new JArray(r.sizeDelta.x, r.sizeDelta.y), ["pivot"] = new JArray(r.pivot.x, r.pivot.y) };
        static JObject Rect(RectTransform r, Transform relative)
        {
            var points = new Vector3[4]; r.GetWorldCorners(points);
            return new JObject { ["size"] = new JArray(r.rect.width, r.rect.height), ["scale"] = new JArray(r.localScale.x, r.localScale.y, r.localScale.z), ["world"] = new JArray(points.Select(p => new JArray(p.x, p.y, p.z))), ["relative"] = new JArray(points.Select(p => { var v = relative.InverseTransformPoint(p); return new JArray(v.x, v.y, v.z); })) };
        }
        static JObject Visual(RectTransform r)
        {
            var result = new JObject { ["active"] = r.gameObject.activeSelf, ["hierarchy"] = r.gameObject.activeInHierarchy, ["parent"] = r.parent.name };
            var image = r.GetComponent<Image>();
            if (image) result["image"] = new JObject { ["enabled"] = image.enabled, ["sprite"] = SourceAssetKey.Of(image.sprite), ["material"] = AssetDatabase.GetAssetPath(image.material), ["type"] = image.type.ToString(), ["color"] = new JArray(image.color.r, image.color.g, image.color.b, image.color.a), ["raycast"] = image.raycastTarget, ["preserveAspect"] = image.preserveAspect };
            var text = r.GetComponent<GameText>();
            if (text) result["text"] = new JObject { ["value"] = text.text == null ? JValue.CreateNull() : new JValue(text.text), ["font"] = AssetDatabase.GetAssetPath(text.font), ["fontSize"] = text.fontSize, ["fontStyle"] = text.fontStyle.ToString(), ["weight"] = text.fontWeight.ToString(), ["autosize"] = text.enableAutoSizing, ["min"] = text.fontSizeMin, ["max"] = text.fontSizeMax, ["wrapping"] = text.enableWordWrapping, ["alignment"] = text.alignment.ToString(), ["overflow"] = text.overflowMode.ToString(), ["color"] = new JArray(text.color.r, text.color.g, text.color.b, text.color.a), ["raycast"] = text.raycastTarget };
            var button = r.GetComponent<GameButton>();
            if (button) result["button"] = new JObject { ["enabled"] = button.enabled, ["interactable"] = button.interactable, ["transition"] = button.transition.ToString(), ["target"] = button.targetGraphic ? button.targetGraphic.name : "", ["sound"] = button.FeedbackSound.ToString() };
            var aspect = r.GetComponent<AspectRatioFitter>();
            if (aspect) result["aspect"] = new JObject { ["mode"] = aspect.aspectMode.ToString(), ["ratio"] = aspect.aspectRatio, ["enabled"] = aspect.enabled };
            return result;
        }
        static object Get(object value, string key) => value.GetType().GetField(key, Hidden).GetValue(value);
        static string PathOf(Transform t, Transform root) { var q = new Stack<string>(); for (; t && t != root; t = t.parent) q.Push(t.name + "[" + t.GetSiblingIndex() + "]"); return string.Join("/", q); }
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
    }
}
#endif
