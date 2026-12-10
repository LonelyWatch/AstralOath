#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using TestArt = global::AstralOath.Editor.TestCharacterArt;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class DraftWatchTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string Room = "11111111111111111111111111111111";

        [UnityTest]
        public IEnumerator PickTitleShowsTheCompleteLocalizedSentenceAndRestoresItsParticipantRect()
        {
            using var fixture = NewFixture(); using var owner = new BindingScope(default);
            var view = Field<ArenaDraft>(fixture, "View"); var art = Field<ArenaDraftArt>(fixture, "Art");
            var title = GetMap(view).Require<GameText>("title"); var rect = title.rectTransform;
            var original = (title.overflowMode, rect.anchorMin, rect.anchorMax, rect.pivot,
                rect.anchoredPosition, rect.sizeDelta, rect.localScale);
            var labels = new SourceLabels();
            string expected = labels.Resolve("arena.spectate.pick");
            Assert.That(expected, Is.EqualTo("正在选择要出战的英雄。"), "Actual Simplified Chinese source text.");
            var feed = new Feed { State = Public(art, 1) }; using var session = Session(feed, owner);
            yield return Done(session.ReadAsync(0, owner.Token));
            yield return Done(ArenaDraftBinder.OpenSpectatorAsync(view, art, TestArt.Open(owner), labels, session, owner,
                () => Task.CompletedTask, (_, __, ___) => throw new InvalidOperationException("No battle in title fixture.")));
            var frames = new JArray(); var failures = new List<string>();
            foreach (var size in new[] { new Vector2Int(2464, 1200), new Vector2Int(1920, 1080), new Vector2Int(3440, 1440), new Vector2Int(1600, 1200) })
            {
                fixture.GetType().GetMethod("Resize", Instance).Invoke(fixture, new object[] { size });
                yield return null; Canvas.ForceUpdateCanvases(); yield return null;
                title.ForceMeshUpdate(true, true);
                var characters = title.textInfo.characterInfo.Take(title.textInfo.characterCount).ToArray();
                string rendered = new string(characters.Where(value => value.isVisible || char.IsWhiteSpace(value.character)).Select(value => value.character).ToArray());
                frames.Add(new JObject { ["width"] = size.x, ["height"] = size.y, ["text"] = title.text,
                    ["renderedCharacters"] = rendered, ["truncated"] = title.isTextTruncated,
                    ["overflowMode"] = title.overflowMode.ToString(), ["rectSize"] = new JArray(rect.rect.width, rect.rect.height),
                    ["fontSize"] = title.fontSize, ["preferredWidth"] = title.preferredWidth });
                if (title.text != expected || title.isTextTruncated || rendered != expected)
                    failures.Add(size + ": visible='" + rendered + "', truncated=" + title.isTextTruncated + ", source='" + title.text + "'");
            }
            owner.Dispose(); yield return null;
            Assert.That(title.overflowMode, Is.EqualTo(original.overflowMode), "Restore participant overflow exactly.");
            Assert.That(rect.anchorMin, Is.EqualTo(original.anchorMin)); Assert.That(rect.anchorMax, Is.EqualTo(original.anchorMax));
            Assert.That(rect.pivot, Is.EqualTo(original.pivot)); Assert.That(rect.anchoredPosition, Is.EqualTo(original.anchoredPosition));
            Assert.That(rect.sizeDelta, Is.EqualTo(original.sizeDelta)); Assert.That(rect.localScale, Is.EqualTo(original.localScale));
            Assert.That(feed.Posts, Is.Zero);
            string output = Environment.GetEnvironmentVariable("ASTRAL_WATCH_TITLE_QA");
            if (!string.IsNullOrWhiteSpace(output))
            {
                Assert.That(Path.GetFullPath(output).StartsWith("D:\\", StringComparison.OrdinalIgnoreCase), Is.True);
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, "TitleFrames.json"), new JObject { ["source"] = "Same ArenaDraft prefab + true readonly Binder; no participant command bindings",
                    ["participantRectAndOverflowRestored"] = true, ["posts"] = feed.Posts, ["frames"] = frames }.ToString());
            }
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
        }

        [UnityTest]
        public IEnumerator InitialHistoryIsSilentAndNewPublicPickUsesTheOriginalNativeConfirm()
        {
            using var fixture = NewFixture(); using var owner = new BindingScope(default);
            var view = Field<ArenaDraft>(fixture, "View"); var art = Field<ArenaDraftArt>(fixture, "Art");
            var map = GetMap(view); var feed = new Feed { State = Public(art, 1) };
            using var session = Session(feed, owner); yield return Done(session.ReadAsync(0, owner.Token));
            yield return Done(ArenaDraftBinder.OpenSpectatorAsync(view, art, TestArt.Open(owner), new Labels(), session, owner,
                () => Task.CompletedTask, (_, __, ___) => throw new InvalidOperationException("No battle in feedback fixture.")));
            foreach (string side in new[] { "blue", "red" })
                for (int i = 0; i < 5; i++) Assert.That(map.Require<BindingMap>(side + i).Require<UnityEngine.UI.RawImage>("confirm").enabled, Is.False,
                    "Joining history must not replay earlier confirmations.");
            var next = (JObject)feed.State.DeepClone(); next["version"] = next["draft"]["version"] = 2;
            ((JArray)next["draft"]["host"]["picks"]).Add("c1004"); feed.State = next;
            var effect = map.Require<BindingMap>("blue2").Require<UnityEngine.UI.RawImage>("confirm");
            yield return Until(() => session.Current.Version == 2 && effect.enabled && effect.texture is RenderTexture rt && rt.IsCreated());
            Assert.That(effect.texture.width, Is.GreaterThan(0)); Assert.That(feed.Posts, Is.Zero);
            Assert.That(map.Require<GameObject>("reveal").activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator ClosingWatchRestoresOriginalGeometryVisibilityButtonsAndTextStyle()
        {
            using var fixture = NewFixture(); using var owner = new BindingScope(default);
            var view = Field<ArenaDraft>(fixture, "View"); var art = Field<ArenaDraftArt>(fixture, "Art"); var map = GetMap(view);
            // The original participant constructor retires the legacy preban
            // caption/chips, and Close hides the page/reveal. Compare against
            // that same implementation, not a requirement to show legacy UI.
            Dictionary<string, bool> participantClosed = null;
            yield return ParticipantClosedVisibility(result => participantClosed = result);
            var nodes = view.Root.GetComponentsInChildren<Transform>(true).Select(n => (n.gameObject, n.gameObject.activeSelf)).ToArray();
            var reveal = map.Require<GameObject>("reveal");
            var caption = reveal.transform.Find(NodeLabel.Path("Preban result caption"));
            Assert.That(caption, Is.Not.Null);
            // These exact shared lifecycle roles are hidden by the original
            // reveal constructor/Close. Every other original node must restore
            // its opening value, not the participant preban mode's content.
            var closedRoles = new HashSet<string>(new[] { ".", Address(reveal.transform, view.Root.transform),
                Address(map.Require<GameObject>("revealHeroes").transform, view.Root.transform), Address(caption, view.Root.transform) });
            Assert.That(closedRoles.Count, Is.EqualTo(4), "Four distinct original lifecycle roles.");
            foreach (string role in closedRoles)
            {
                Assert.That(participantClosed.ContainsKey(role), Is.True, role + " same-source original close identity");
                Assert.That(participantClosed[role], Is.False, role + " actual participant close proof");
            }
            var buttons = view.Root.GetComponentsInChildren<GameButton>(true).Select(b => (b, b.enabled, b.interactable, b.navigation.mode)).ToArray();
            var layout = map.Require<RectTransform>("layout"); var stage = (RectTransform)map.Require<BindingMap>("blue0").transform.parent;
            var railPairs = new[] { "blue", "red" }.Select(side =>
            {
                var unlit = stage.Find(NodeLabel.Path(side == "blue" ? "Blue active arc unlit rail" : "Red active arc unlit rail")) as RectTransform;
                Assert.That(unlit, Is.Not.Null);
                var glow = map.Require<UnityEngine.UI.Image>(side).rectTransform;
                return (unlit, glow, delta: CenterInStage(unlit, stage) - CenterInStage(glow, stage));
            }).ToArray();
            var roles = new[] { layout, stage, map.Require<GameText>("title").rectTransform, map.Require<GameText>("hint").rectTransform }
                .Concat(new[] { "blue", "red" }.SelectMany(side => Enumerable.Range(0, 5).Select(i => (RectTransform)map.Require<BindingMap>(side + i).transform)))
                .Concat(railPairs.SelectMany(pair => new[] { pair.unlit, pair.glow }))
                .ToArray();
            var rectangles = roles.Select(r => (r, r.anchorMin, r.anchorMax, r.sizeDelta, r.anchoredPosition, r.localScale)).ToArray();
            var texts = new[] { map.Require<GameText>("title"), map.Require<GameText>("hint"), map.Require<GameText>("host"), map.Require<GameText>("guest") }
                .Select(t => (t, t.fontSize, t.fontStyle, t.color, t.overflowMode, t.enableWordWrapping)).ToArray();
            var feed = new Feed { State = Public(art, 1) }; using var session = Session(feed, owner);
            yield return Done(session.ReadAsync(0, owner.Token));
            yield return Done(ArenaDraftBinder.OpenSpectatorAsync(view, art, TestArt.Open(owner), new Labels(), session, owner,
                () => Task.CompletedTask, (_, __, ___) => Task.CompletedTask));
            // watching.csb LEFT/n_my_info/txt_name and RIGHT/n_enemy_info/txt_name.
            Assert.That((Color32)map.Require<GameText>("host").color, Is.EqualTo(new Color32(68, 148, 255, 255)), "Original watch host ink");
            Assert.That((Color32)map.Require<GameText>("guest").color, Is.EqualTo(new Color32(254, 30, 30, 255)), "Original watch guest ink");
            foreach (var size in new[] { new Vector2Int(2464, 1200), new Vector2Int(1920, 1080), new Vector2Int(3440, 1440), new Vector2Int(1600, 1200) })
            {
                fixture.GetType().GetMethod("Resize", Instance).Invoke(fixture, new object[] { size });
                yield return null; Canvas.ForceUpdateCanvases(); yield return null;
                foreach (var pair in railPairs)
                    Assert.That(Vector2.Distance(CenterInStage(pair.unlit, stage) - CenterInStage(pair.glow, stage), pair.delta),
                        Is.LessThan(.003f), size + " existing unlit rail must retain its authored registration to the same active arc.");
            }
            owner.Dispose(); yield return null;
            foreach (var saved in rectangles)
            {
                Assert.That(saved.r.anchorMin, Is.EqualTo(saved.anchorMin)); Assert.That(saved.r.anchorMax, Is.EqualTo(saved.anchorMax));
                Assert.That(saved.r.sizeDelta, Is.EqualTo(saved.sizeDelta)); Assert.That(saved.r.anchoredPosition, Is.EqualTo(saved.anchoredPosition));
                Assert.That(saved.r.localScale, Is.EqualTo(saved.localScale));
            }
            foreach (var saved in texts)
            { Assert.That(saved.t.fontSize, Is.EqualTo(saved.fontSize)); Assert.That(saved.t.fontStyle, Is.EqualTo(saved.fontStyle)); Assert.That(saved.t.color, Is.EqualTo(saved.color), saved.t.name + " original color");
                Assert.That(saved.t.overflowMode, Is.EqualTo(saved.overflowMode)); Assert.That(saved.t.enableWordWrapping, Is.EqualTo(saved.enableWordWrapping)); }
            foreach (var saved in nodes)
            {
                string address = Address(saved.gameObject.transform, view.Root.transform);
                Assert.That(saved.gameObject.activeSelf,
                    Is.EqualTo(closedRoles.Contains(address) ? participantClosed[address] : saved.activeSelf),
                    saved.gameObject.name + " (original close-owned role or exact opening visibility)");
            }
            foreach (var saved in buttons)
            { Assert.That(saved.b.enabled, Is.EqualTo(saved.enabled)); Assert.That(saved.b.interactable, Is.EqualTo(saved.interactable)); Assert.That(saved.b.navigation.mode, Is.EqualTo(saved.mode)); }
            Assert.That(feed.Posts, Is.Zero);
        }
        static Vector2 CenterInStage(RectTransform rect, RectTransform stage) => stage.InverseTransformPoint(rect.TransformPoint(rect.rect.center));
        static IEnumerator ParticipantClosedVisibility(Action<Dictionary<string, bool>> result)
        {
            using var original = NewFixture(); using var owner = new BindingScope(default);
            using var windows = new WindowCoordinator(owner.Token);
            var view = Field<ArenaDraft>(original, "View"); var art = Field<ArenaDraftArt>(original, "Art");
            var initial = new ArenaDraftState { id = "22222222222222222222222222222222", roomId = Room,
                phase = "preban", version = 1, mySide = "host", firstPick = "host", prebanCount = 0,
                eligibleHeroIds = art.Heroes.Select(hero => hero.Id).ToArray(),
                host = new ArenaDraftSeat { player = new ArenaPlayer { id = "host", displayName = "fixture host", avatarId = "c1001" } },
                guest = new ArenaDraftSeat { player = new ArenaPlayer { id = "guest", displayName = "fixture guest", avatarId = "c1003" } } };
            // Reuse the already executed participant-positive local transport.
            // The exact original OpenAsync owns Close; a constructor alone does not.
            var source = (HttpMessageHandler)Activator.CreateInstance(typeof(DraftObserverTests).GetNestedType("ParticipantFeed", BindingFlags.NonPublic), true);
            source.GetType().GetField("State", Instance).SetValue(source, initial);
            using var api = new ArenaApi(new Uri("http://127.0.0.1:1"), owner.Token, null, source);
            var binder = new ArenaDraftBinder(view, api, new Labels(), art, TestArt.Open(owner),
                windows, null, null, () => Task.CompletedTask);
            try
            {
                yield return Done(binder.OpenAsync(initial, owner));
                Assert.That(view.Root.activeSelf, Is.True, "The actual original participant must first open its page.");
            }
            finally { owner.Dispose(); binder.Dispose(); }
            yield return null;
            Assert.That(view.Root.activeSelf, Is.False, "The original participant Close hides its page.");
            Assert.That((int)source.GetType().GetField("Actions", Instance).GetValue(source), Is.Zero, "Opening/closing the positive control must not submit a choice.");
            result(view.Root.GetComponentsInChildren<Transform>(true)
                .ToDictionary(node => Address(node, view.Root.transform), node => node.gameObject.activeSelf));
        }
        static string Address(Transform node, Transform root)
        {
            if (node == root) return ".";
            // Native reveal initialization reorders its shadow/slash. Identify
            // siblings by original name + same-name ordinal, never absolute index.
            int ordinal = Enumerable.Range(0, node.GetSiblingIndex()).Count(i => node.parent.GetChild(i).name == node.name);
            return Address(node.parent, root) + "/" + node.name + "[" + ordinal + "]";
        }
        static IDisposable NewFixture() => (IDisposable)Activator.CreateInstance(typeof(DraftObserverTests).GetNestedType("Fixture", BindingFlags.NonPublic), true);
        static T Field<T>(object value, string name) => (T)value.GetType().GetField(name, Instance).GetValue(value);
        static BindingMap GetMap(ArenaDraft view) => view.Root.GetComponent<BindingMap>();
        static JObject Public(ArenaDraftArt art, int version) => (JObject)typeof(SpectateCapture).GetMethod("PublicDraft", Static).Invoke(null, new object[] { art, "pick", version });
        static SpectatorSession Session(Feed feed, BindingScope owner) => new SpectatorSession(
            new SpectatorApi(new Uri("http://127.0.0.1:1"), "fixture", "fixture-archive", feed), Room, owner.Token);
        sealed class Feed : HttpMessageHandler
        {
            internal JObject State; internal int Posts;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested(); if (request.Method != HttpMethod.Get) { Posts++; throw new InvalidOperationException("Observer write."); }
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(State.ToString()) });
            }
        }
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } } public void SelectText(string s) { } public void SelectVoice(string s) { }
            public string Resolve(string key) => key;
        }
        sealed class SourceLabels : ILocaleService
        {
            readonly Dictionary<string, string> values = JObject.Parse(global::AstralOath.Editor.NameFiles.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"]
                .ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } } public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => values.TryGetValue(key, out var value) ? value : key;
        }
        static IEnumerator Done(Task task) { yield return Until(() => task.IsCompleted); task.GetAwaiter().GetResult(); }
        static IEnumerator Until(Func<bool> done)
        { float end = Time.realtimeSinceStartup + 12; while (!done()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end)); yield return null; } }
    }
}
#endif
