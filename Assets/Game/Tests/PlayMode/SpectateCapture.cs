#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;
using Files = global::AstralOath.Editor.NameFiles;

namespace AstralOath.Client.Tests
{
    // Standalone real Binder/render fixture. Public synthetic DTOs are labelled in
    // every image. No accounts, room service, commands, purchases, or grants exist.
    public sealed class SpectateCapture
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string Room = "11111111111111111111111111111111";
        const string Draft = "22222222222222222222222222222222";
        const string ArtPath = "Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset";
        const string Transition = "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset";
        static readonly Assembly Battle = typeof(BattleOnlinePlayers).Assembly;

        sealed class Labels : ILocaleService
        {
            readonly Dictionary<string, string> values = JObject.Parse(Files.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"]
                .ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => values.TryGetValue(key, out var value) ? value : key;
        }

        sealed class PublicSource : HttpMessageHandler
        {
            internal JObject State;
            internal bool Offline;
            internal int Gets, Posts, Disposals;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Assert.That(request.RequestUri.AbsolutePath, Is.EqualTo("/api/arena/rooms/" + Room + "/spectate"));
                if (request.Method != HttpMethod.Get) { Posts++; throw new InvalidOperationException("Fixture may only observe."); }
                Gets++;
                if (Offline) throw new HttpRequestException("Explicit offline fixture.");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(State.ToString(Formatting.None)) });
            }
            protected override void Dispose(bool disposing) { if (disposing) Disposals++; base.Dispose(disposing); }
        }

        [UnityTest]
        public IEnumerator PublicDraftAndNativeWinnerRenderFromExplicitFixtures()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_SPECTATE_CAPTURE");
            if (string.IsNullOrWhiteSpace(output)) Assert.Ignore("ASTRAL_SPECTATE_CAPTURE is required for explicit image evidence.");
            Assert.That(Path.GetFullPath(output).StartsWith("D:\\", StringComparison.OrdinalIgnoreCase), Is.True);
            string folder = Path.Combine(output, "Run" + DateTime.UtcNow.ToString("MMddHHmmss") + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(folder);
            var captures = new JArray(); var references = new JArray(); var sourcePins = new JObject();
            var labels = new Labels();
            var canvasObject = new GameObject("SpectateCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.planeDistance = 1;
            var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1;
            var cameraObject = new GameObject("SpectateCamera", typeof(Camera)); var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(8, 15, 25, 255); camera.cullingMask = 1 << 30;
            canvas.worldCamera = camera;
            RenderTexture target = null;
            ArenaDraftArt art = null; BattleOnlineTransitionAssets transition = null; GameText tagText = null;
            JObject publicFixture = null;
            int returned = 0, launches = 0, confirmations = 0, totalGets = 0;
            try
            {
            art = NarrowArt(references, sourcePins);
            transition = MinimalResult(references, sourcePins, out var resultCopy, out var backdrop);
            var catalogText = Load<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");
            foreach (string path in new[] { "Assets/Game/Modules/BattleScene/Configs/battle-catalog.json",
                "Assets/Game/Modules/BattleScene/Configs/BattleOnlineZhHans.json", "Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab",
                "Assets/Game/Modules/BattleScene/Res/Prefab/MockResult.prefab", "Assets/Game/Common/Res/Fonts/EpicSeven.ttf" })
                sourcePins[path] = Sha(global::AstralOath.Editor.AssetNamePaths.Resolve(path));
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(catalogText.text);
            var actual = BattlePreviewFactory.Create(Draft, 7723, catalog,
                new[] { "c1001", "c1002", "c1008", "c1005" }, new[] { "c1003", "c1004", "c1062", "c1007" }, duel: true).Snapshot;
            var identities = new BattleOnlinePlayers("主办", "客席", "c1001", "c1003",
                art.Heroes.Single(hero => hero.Id == "c1001").Face, art.Heroes.Single(hero => hero.Id == "c1003").Face);
            var background = new GameObject("FixtureBackdrop", typeof(RectTransform), typeof(Image));
            background.transform.SetParent(canvasObject.transform, false); Stretch((RectTransform)background.transform);
            background.GetComponent<Image>().sprite = backdrop; background.GetComponent<Image>().raycastTarget = false;
            var fit = background.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = backdrop.rect.width / backdrop.rect.height;
            var tag = new GameObject("FixtureTag", typeof(RectTransform), typeof(GameText)); tag.transform.SetParent(canvasObject.transform, false);
            var tagRect = (RectTransform)tag.transform; tagRect.anchorMin = tagRect.anchorMax = new Vector2(.5f, 1); tagRect.sizeDelta = new Vector2(1600, 28); tagRect.anchoredPosition = new Vector2(0, -16);
            tagText = tag.GetComponent<GameText>(); tagText.font = Load<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            tagText.fontSize = 19; tagText.color = Color.cyan; tagText.alignment = TextAlignmentOptions.Center; tagText.raycastTarget = false;
            var tagCanvas = tag.AddComponent<Canvas>(); tagCanvas.overrideSorting = true; tagCanvas.sortingLayerID = canvas.sortingLayerID; tagCanvas.sortingOrder = 32000;
            tag.SetActive(false); // Test identity is recorded in JSON, never over the actual page.
                foreach (var size in new[] { new Vector2Int(2464, 1200), new Vector2Int(1920, 1080), new Vector2Int(3440, 1440), new Vector2Int(1600, 1200) })
                {
                    if (target) { camera.targetTexture = null; RenderTexture.ReleaseTemporary(target); }
                    target = RenderTexture.GetTemporary(size.x, size.y, 24); camera.targetTexture = target;
                    string ratio = size.x + "X" + size.y;
                    string ratioFolder = Path.Combine(folder, ratio); Directory.CreateDirectory(ratioFolder);
                    yield return null; Canvas.ForceUpdateCanvases(); yield return null;
                    // Compare against the original participant entry on this same
                    // prefab. The protocol stub is local and cannot start a match.
                    using (var beforeScope = new BindingScope(default))
                    using (var beforeWindows = new WindowCoordinator(beforeScope.Token))
                    {
                        var beforeData = PublicDraft(art, "pick", 1)["draft"].ToObject<ArenaDraftState>();
                        beforeData.mySide = "host";
                        var beforeTransport = new ParticipantSource { State = beforeData };
                        using var beforeApi = new ArenaApi(new Uri("http://127.0.0.1:1"), beforeScope.Token, null, beforeTransport);
                        var beforeRoot = Object.Instantiate(Load<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab"), canvasObject.transform, false);
                        var beforeView = new ArenaDraft(); Attach(beforeView, beforeRoot);
                        var beforeBinder = new ArenaDraftBinder(beforeView, beforeApi, labels, art, beforeWindows, null, null, () => Task.CompletedTask);
                        try
                        {
                            yield return Wait(beforeBinder.OpenAsync(beforeData, beforeScope));
                            typeof(ArenaDraftBinder).GetMethod("Select", Members).Invoke(beforeBinder, new object[] { "c1001", null });
                            yield return Settle(); Capture("ParticipantBefore", beforeRoot, "original participant OpenAsync; same draft source GUID; in-memory preview", ratioFolder);
                        }
                        finally { beforeScope.Dispose(); beforeBinder.Dispose(); Object.DestroyImmediate(beforeRoot); }
                    }
                    yield return null;
                    int stagesBefore = PortraitStages();
                    var transport = new PublicSource { State = PublicDraft(art, size.x == 2464 ? "preban" : "pick", 1) };
                    publicFixture = transport.State;
                    using (var scope = new BindingScope(default))
                    using (var session = new SpectatorSession(new SpectatorApi(new Uri("http://127.0.0.1:1"), "fixture-not-account", "fixture-archive", transport), Room, scope.Token))
                    {
                        yield return Wait(session.ReadAsync(0, scope.Token));
                        Assert.That(session.Current.ViewerRole, Is.EqualTo("spectator")); Assert.That(session.Current.CanCommand || session.Current.CanReady, Is.False);
                        var root = Object.Instantiate(Load<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab"), canvasObject.transform, false);
                        try
                        {
                            var view = new ArenaDraft(); Attach(view, root);
                            yield return Wait(ArenaDraftBinder.OpenSpectatorAsync(view, art, labels, session, scope,
                                () => { returned++; return Task.CompletedTask; },
                                (_, __, ___) => { launches++; throw new InvalidOperationException("This visual fixture must never launch a battle or flip cards."); }));
                            tag.transform.SetAsLastSibling();
                            if (size.x == 2464)
                            {
                                yield return Settle(); Capture("Preban", root, "public preban masks; no secret hero choices", ratioFolder);
                                foreach (string phase in new[] { "pick", "ban", "formation" })
                                {
                                    transport.State = PublicDraft(art, phase, transport.State["version"].Value<int>() + 1);
                                    publicFixture = transport.State;
                                    yield return Until(() => root.GetComponent<BindingMap>().Require<GameText>("title").text == labels.Resolve("arena.spectate." + phase));
                                    yield return NativeFeedbackFinished(root); yield return Settle();
                                    Capture(Title(phase), root, "public " + phase + "; original native feedback completed", ratioFolder);
                                }
                                transport.Offline = true;
                                yield return Until(() => root.GetComponent<BindingMap>().Require<GameText>("status").text == labels.Resolve("arena.spectate.reconnecting"));
                                Capture("Reconnecting", root, "explicit transport outage; no authority operation", ratioFolder);
                            }
                            else
                            {
                                yield return NativeFeedbackFinished(root); yield return Settle(); Capture("Pick", root, "public pick; responsive viewport; native feedback completed", ratioFolder);
                                transport.State = PublicDraft(art, "formation", 2);
                                publicFixture = transport.State;
                                yield return Until(() => root.GetComponent<BindingMap>().Require<GameText>("title").text == labels.Resolve("arena.spectate.formation"));
                                yield return NativeFeedbackFinished(root); yield return Settle(); Capture("Formation", root, "public revealed formation; no reorder controls; native feedback completed", ratioFolder);
                            }
                            scope.Dispose();
                            yield return null;
                            Assert.That(transport.Posts, Is.Zero); Assert.That(transport.Disposals, Is.EqualTo(1)); totalGets += transport.Gets;
                        }
                        finally { scope.Dispose(); if (root) Object.DestroyImmediate(root); }
                    }
                    yield return null; Assert.That(PortraitStages(), Is.EqualTo(stagesBefore), "Real portrait stage/camera owner must release.");
                    publicFixture = null;

                    foreach (var outcome in size.x == 2464 ? new[] { BattleOutcome.AllyVictory, BattleOutcome.EnemyVictory, BattleOutcome.Draw } : new[] { BattleOutcome.AllyVictory })
                    {
                        var snapshot = BattlePresentationWire.Snapshot(actual.BattleId, actual.RulesVersion, actual.LastCommandSequence,
                            actual.LastEventSequence, actual.TurnNumber, "", outcome, actual.AllySoul, actual.EnemySoul, actual.Units.ToArray(), actual.Frenzy);
                        var resultType = Battle.GetType("AstralOath.Client.BattleScene.MockResultBinder", true);
                        int before = confirmations;
                        using (var binder = (IDisposable)Activator.CreateInstance(resultType, Members, null,
                            new object[] { canvasObject.transform, transition, resultCopy, snapshot, identities, (Action)(() => confirmations++), null }, null))
                        {
                            var root = canvasObject.transform.Cast<Transform>().Single(node => node.GetComponent<BindingMap>() && node.GetComponent<BindingMap>().GetComponent<AudioSource>()).gameObject;
                            var map = root.GetComponent<BindingMap>();
                            string name = outcome == BattleOutcome.AllyVictory ? "HostWinner" : outcome == BattleOutcome.EnemyVictory ? "GuestWinner" : "Draw";
                            tag.transform.SetAsLastSibling(); yield return Settle();
                            Assert.That(map.Require<Image>("rank").gameObject.activeSelf, Is.False);
                            Assert.That(map.Require<GameText>("realmName").gameObject.activeSelf, Is.False, "No fixture realm must be presented as an account realm.");
                            Assert.That(map.Require<GameText>("winnerName").gameObject.activeSelf, Is.EqualTo(outcome != BattleOutcome.Draw));
                            if (outcome != BattleOutcome.Draw) Assert.That(map.Require<GameText>("winnerName").text,
                                Is.EqualTo(outcome == BattleOutcome.AllyVictory ? identities.LocalName : identities.OpponentName));
                            if (size.x == 2464 && outcome == BattleOutcome.AllyVictory)
                            {
                                var tick = resultType.GetMethod("Tick", Members); float previous = 0;
                                foreach (float seconds in new[] { 0f, .1f, .2f, .4f, .6f, .8f, 1f, 1.5f, 2f, 2.5f })
                                {
                                    tick.Invoke(binder, new object[] { seconds - previous }); previous = seconds;
                                    Capture("Emblem" + Mathf.RoundToInt(seconds * 1000).ToString("D4"), root,
                                        "native Spine Tick sample at " + seconds.ToString(CultureInfo.InvariantCulture) + " seconds; no generated effect", ratioFolder, seconds);
                                    yield return null;
                                }
                            }
                            else if (outcome != BattleOutcome.Draw)
                            {
                                // Binder-only capture has no scene Tick owner. Advance the
                                // actual native animation, keeping the original DTO unchanged.
                                resultType.GetMethod("Tick", Members).Invoke(binder, new object[] { 2.5f });
                            }
                            Capture(name, root, "explicit wire outcome fixture; settled native sample; no battle settlement", ratioFolder);
                            foreach (var button in root.GetComponentsInChildren<GameButton>(true)) button.FeedbackSound = GameUiFeedback.Sound.Silent;
                            map.Require<GameButton>("confirm").onClick.Invoke(); Assert.That(confirmations, Is.EqualTo(before + 1));
                        }
                        yield return null;
                    }
                }
                Assert.That(launches, Is.Zero); Assert.That(returned, Is.Zero);
                Assert.That(captures.Count, Is.EqualTo(31), "Four original participant Before images plus all BP/result/native samples must exist.");
                Assert.That(confirmations, Is.EqualTo(6)); Assert.That(totalGets, Is.GreaterThanOrEqualTo(11));
                var victory = (AudioClip)Field(transition, "resultVictory");
                var audioPath = Path.GetFullPath(Assets.GetAssetPath(victory));
                var receipt = new JObject
                {
                    ["fixture"] = true, ["complete"] = true, ["renderer"] = "Unity real Camera/RT and actual Binder",
                    ["accountNames"] = "Explicit fixture labels; no authenticated accounts", ["rankShown"] = false, ["realmShown"] = false,
                    ["battleActorsIncluded"] = false, ["background"] = "Actual arenaBackdrop image only; this is not full BattleScene acceptance",
                    ["openingFlip"] = false, ["posts"] = 0, ["gets"] = totalGets, ["launches"] = launches,
                    ["postsScope"] = "Observer transport only; participant Before previews use an in-memory stub, not a server.",
                    ["draftSourceGuid"] = Assets.AssetPathToGUID("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab"),
                    ["confirmations"] = confirmations,
                    ["sources"] = sourcePins, ["projectedAssetReferences"] = references, ["captures"] = captures,
                    ["audio"] = new JObject { ["clip"] = victory.name, ["absolutePath"] = audioPath, ["sha256"] = Sha(audioPath),
                        ["seconds"] = victory.length, ["channels"] = victory.channels, ["sampleRate"] = victory.frequency,
                        ["listenedByAgent"] = false, ["requiresRootListening"] = true },
                    ["sequence"] = "2464X1200/Emblem0000..2500.png are actual native Spine samples, not synthesized/interpolated frames"
                };
                File.WriteAllText(Path.Combine(folder, "Capture.json"), receipt.ToString());
                Debug.Log("ASTRAL_SPECTATE_CAPTURE " + Path.Combine(folder, "Capture.json"));
            }
            finally
            {
                camera.targetTexture = null; if (target) RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(canvasObject); Object.DestroyImmediate(cameraObject); Object.DestroyImmediate(art); Object.DestroyImmediate(transition);
            }

            void Capture(string name, GameObject root, string state, string destination, float? seconds = null)
            {
                tagText.text = "FIXTURE / PUBLIC DTO / " + target.width + "X" + target.height + " / " + name;
                Canvas.ForceUpdateCanvases();
                foreach (var text in canvasObject.GetComponentsInChildren<TMP_Text>(true)) if (text.gameObject.activeInHierarchy) text.ForceMeshUpdate();
                if (name == "Pick")
                {
                    var portrait = root.GetComponent<BindingMap>().Require<RawImage>("featured");
                    Assert.That(portrait.enabled && portrait.gameObject.activeInHierarchy, Is.True, "The real c1001 portrait must be visible.");
                    Assert.That(portrait.texture is RenderTexture actualTarget && actualTarget.IsCreated(), Is.True);
                }
                if (publicFixture != null)
                {
                    var map = root.GetComponent<BindingMap>();
                    foreach (string seat in new[] { "host", "guest" })
                    {
                        var banned = ((JArray)publicFixture["draft"][seat]["prebans"]).Values<string>().ToArray();
                        var row = map.Require<GameObject>(seat == "host" ? "revealedOwn" : "revealedEnemy");
                        var chips = row.transform.Cast<Transform>().Where(child => child.gameObject.activeSelf)
                            .Select(child => child.GetComponent<BindingMap>()).Where(value => value).ToArray();
                        Assert.That(chips.Length, Is.EqualTo(banned.Length));
                        for (int i = 0; i < banned.Length; i++)
                        {
                            var image = chips[i].Require<Image>("portrait");
                            Assert.That(image.gameObject.activeInHierarchy && image.enabled && image.sprite, Is.True,
                                "An existing shared preban chip must actually render: " + banned[i]);
                            Assert.That(image.sprite, Is.SameAs(art.Heroes.Single(hero => hero.Id == banned[i]).Face));
                        }
                    }
                }
                int nativeVertices = root.GetComponentsInChildren<MeshFilter>(true).Where(mesh => mesh.gameObject.activeInHierarchy && mesh.sharedMesh)
                    .Sum(mesh => mesh.sharedMesh.vertexCount);
                if (seconds.HasValue && seconds.Value >= .1f) Assert.That(nativeVertices, Is.GreaterThan(0), "The native emblem sample must contain real Spine geometry.");
                Layer(canvasObject.transform); camera.Render(); var previous = RenderTexture.active;
                var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                string path = Path.Combine(destination, name + ".png");
                try
                {
                    RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                    var png = pixels.EncodeToPNG(); Assert.That(png.Length, Is.GreaterThan(4000)); File.WriteAllBytes(path, png);
                }
                finally { RenderTexture.active = previous; Object.DestroyImmediate(pixels); }
                var rects = new JArray();
                foreach (var rect in root.GetComponentsInChildren<RectTransform>(true))
                {
                    var world = new Vector3[4]; rect.GetWorldCorners(world);
                    rects.Add(new JObject { ["path"] = Relative(rect, root.transform), ["active"] = rect.gameObject.activeInHierarchy,
                        ["size"] = new JArray(rect.rect.width, rect.rect.height),
                        ["screen"] = new JArray(world.Select(point => { var pixel = RectTransformUtility.WorldToScreenPoint(camera, point); return new JArray(pixel.x, pixel.y); })) });
                }
                var glyphs = new JArray();
                foreach (var text in root.GetComponentsInChildren<TMP_Text>(true).Where(text => text.gameObject.activeInHierarchy && !string.IsNullOrEmpty(text.text)))
                {
                    var used = new JArray(); var seen = new HashSet<string>();
                    for (int i = 0; i < text.textInfo.characterCount; i++)
                    {
                        var character = text.textInfo.characterInfo[i]; if (!character.isVisible || !character.fontAsset) continue;
                        string key = ((int)character.character) + ":" + character.fontAsset.name;
                        if (seen.Add(key)) used.Add(new JObject { ["unicode"] = (int)character.character, ["font"] = character.fontAsset.name,
                            ["assetPath"] = Assets.GetAssetPath(character.fontAsset), ["glyph"] = character.textElement?.glyphIndex });
                    }
                    glyphs.Add(new JObject { ["path"] = Relative(text.transform, root.transform), ["text"] = text.text,
                        ["style"] = text.fontStyle.ToString(), ["material"] = text.fontSharedMaterial ? text.fontSharedMaterial.name : null, ["glyphs"] = used });
                }
                captures.Add(new JObject { ["name"] = name, ["path"] = path, ["width"] = target.width, ["height"] = target.height,
                    ["state"] = state, ["fixture"] = true, ["publicDto"] = publicFixture?.DeepClone(),
                    ["emblemSeconds"] = seconds, ["nativeMeshVertices"] = nativeVertices, ["rects"] = rects, ["glyphAudit"] = glyphs,
                    ["graphics"] = new JArray(root.GetComponentsInChildren<Graphic>(true).Select(graphic => new JObject {
                        ["path"] = Relative(graphic.transform, root.transform), ["enabled"] = graphic.enabled,
                        ["canvasTint"] = new JArray(graphic.canvasRenderer.GetColor().r, graphic.canvasRenderer.GetColor().g, graphic.canvasRenderer.GetColor().b, graphic.canvasRenderer.GetColor().a),
                        ["material"] = graphic.material ? graphic.material.name : null })) });
                File.WriteAllText(Path.Combine(folder, "Partial.json"), new JObject { ["fixture"] = true, ["complete"] = false, ["captures"] = captures }.ToString());
            }
        }

        static JObject PublicDraft(ArenaDraftArt art, string phase, int version)
        {
            string[] ids = art.Heroes.Select(hero => hero.Id).ToArray();
            var hostPicks = phase == "preban" ? Array.Empty<string>() : phase == "pick" ? ids.Skip(1).Take(2).ToArray() : ids.Skip(1).Take(4).Append(ids[0]).ToArray();
            var guestPicks = phase == "preban" ? Array.Empty<string>() : phase == "pick" ? ids.Skip(5).Take(2).ToArray() : ids.Skip(5).Take(5).ToArray();
            bool revealed = phase == "formation";
            JObject Player(string id, string name, string avatar) => new JObject { ["id"] = id, ["displayName"] = name, ["avatarId"] = avatar, ["pvpRankId"] = null, ["guildName"] = null };
            var host = Player("33333333333333333333333333333333", "主办", "c1001");
            var guest = Player("44444444444444444444444444444444", "客席", "c1003");
            return new JObject
            {
                ["protocolVersion"] = 1, ["viewerRole"] = "spectator", ["canCommand"] = false, ["canReady"] = false,
                ["roomId"] = Room, ["draftId"] = Draft, ["phase"] = phase, ["version"] = version,
                ["presentationArchiveId"] = "fixture-archive", ["contentHash"] = "fixture-public-content", ["realmId"] = null,
                ["host"] = host, ["guest"] = guest, ["battle"] = null, ["winnerSide"] = null,
                ["draft"] = new JObject
                {
                    ["id"] = Draft, ["roomId"] = Room, ["phase"] = phase, ["version"] = version, ["mySide"] = "spectator",
                    ["prebanCount"] = 2, ["firstPick"] = "host", ["banProtection"] = true, ["eligibleHeroIds"] = new JArray(ids),
                    ["activeSide"] = phase == "pick" ? "host" : null, ["previewHeroId"] = phase == "pick" ? ids[0] : null,
                    ["deadlineAt"] = DateTimeOffset.UtcNow.AddSeconds(phase == "pick" ? 56 : 30).ToString("O"),
                    ["host"] = new JObject { ["player"] = host.DeepClone(), ["prebans"] = new JArray(phase == "preban" ? Array.Empty<string>() : ids.Skip(10).Take(2)),
                        ["picks"] = new JArray(hostPicks), ["ban"] = revealed ? guestPicks[0] : null, ["formation"] = new JArray(revealed ? hostPicks.Skip(1) : Array.Empty<string>()), ["submitted"] = phase == "preban" },
                    ["guest"] = new JObject { ["player"] = guest.DeepClone(), ["prebans"] = new JArray(phase == "preban" ? Array.Empty<string>() : ids.Skip(12).Take(2)),
                        ["picks"] = new JArray(guestPicks), ["ban"] = revealed ? hostPicks[0] : null, ["formation"] = new JArray(revealed ? guestPicks.Skip(1) : Array.Empty<string>()), ["submitted"] = false }
                }
            };
        }

        sealed class ParticipantSource : HttpMessageHandler
        {
            internal ArenaDraftState State;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Assert.That(request.Method == HttpMethod.Get || request.RequestUri.AbsolutePath.EndsWith("/preview", StringComparison.Ordinal), Is.True,
                    "Participant Before may preview locally, but cannot submit a choice.");
                if (request.Method == HttpMethod.Post)
                {
                    var preview = JObject.Parse(await request.Content.ReadAsStringAsync());
                    State.previewHeroId = (string)preview["heroId"]; State.previewSequence = (int)preview["sequence"];
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonUtility.ToJson(State)) };
            }
        }
        static ArenaDraftArt NarrowArt(JArray references, JObject pins)
        {
            string source = Files.ReadAllText(ArtPath); pins[ArtPath] = Sha(global::AstralOath.Editor.AssetNamePaths.Resolve(ArtPath));
            var art = ScriptableObject.CreateInstance<ArenaDraftArt>();
            try
            {
            var rows = Regex.Matches(source, @"(?ms)^  - Id: (c\d+)\r?\n.*?(?=^  - Id:|^  ScoreDigits:)").Cast<Match>().Take(14).ToArray();
            Assert.That(rows.Length, Is.EqualTo(14));
            art.Heroes = rows.Select(row =>
            {
                string id = row.Groups[1].Value, body = row.Value;
                string Text(string key) { string value = Regex.Match(body, @"(?m)^    " + key + @": (.*)\r?$").Groups[1].Value.Trim(); return value.StartsWith("\"") ? JsonConvert.DeserializeObject<string>(value) : value; }
                int Number(string key) => int.Parse(Text(key), CultureInfo.InvariantCulture);
                return new ArenaDraftArt.Hero { Id = id, Name = Text("Name"), Element = Text("Element"), Class = Text("Class"),
                    Level = Number("Level"), Stars = Number("Stars"), Awakenings = Number("Awakenings"), BaseStars = Number("BaseStars"),
                    Face = Reference<Sprite>(body, "Face", references, id), Card = Reference<Sprite>(body, "Card", references, id),
                    ElementIcon = Reference<Sprite>(body, "ElementIcon", references, id), ClassIcon = Reference<Sprite>(body, "ClassIcon", references, id),
                    PortraitSkeleton = id == "c1001" ? Reference<TextAsset>(body, "PortraitSkeleton", references, id) : null,
                    PortraitAtlas = id == "c1001" ? Reference<TextAsset>(body, "PortraitAtlas", references, id) : null,
                    PortraitPage = id == "c1001" ? Reference<Texture2D>(body, "PortraitPage", references, id) : null };
            }).ToArray();
            Assert.That(art.Heroes[0].Id, Is.EqualTo("c1001"));
            art.GradeGold = Reference<Sprite>(source, "GradeGold", references, "Art"); art.GradeAwakened = Reference<Sprite>(source, "GradeAwakened", references, "Art");
            string digits = Regex.Match(source, @"(?ms)^  ScoreDigits:\r?\n(.*?)(?=^  GradeGold:)").Groups[1].Value;
            var digitRefs = Regex.Matches(digits, @"\{fileID: \d+, guid: [0-9a-f]{32}, type: \d+\}").Cast<Match>().ToArray();
            Assert.That(digitRefs.Length, Is.EqualTo(10));
            art.ScoreDigits = digitRefs.Select((row, i) => LoadRef<Sprite>(row.Value, references, "Score" + i)).ToArray();
            ArenaDraftArt.NativeEffect Effect(string block, string role)
            {
                block = Regex.Replace(block, @"(?m)^(\s*)- (Skeleton:)", "$1$2");
                T Optional<T>(string field) where T : Object => Regex.IsMatch(block, @"(?m)^\s*" + field + @": \{fileID: 0\}\r?$") ?
                    null : Reference<T>(block, field, references, role);
                return new ArenaDraftArt.NativeEffect { Skeleton = Optional<TextAsset>("Skeleton"), Atlas = Optional<TextAsset>("Atlas"),
                    Page = Optional<Texture2D>("Page"), Particles = Optional<TextAsset>("Particles") };
            }
            string Block(string key) => Regex.Match(source, @"(?ms)^  " + key + @":\r?\n(.*?)(?=^  \w|\z)").Groups[1].Value;
            art.BluePick = Regex.Matches(Block("BluePick"), @"(?ms)^  - Skeleton:.*?(?=^  - Skeleton:|\z)").Cast<Match>().Select((m, i) => Effect(m.Value, "BluePick" + i)).ToArray();
            art.RedPick = Regex.Matches(Block("RedPick"), @"(?ms)^  - Skeleton:.*?(?=^  - Skeleton:|\z)").Cast<Match>().Select((m, i) => Effect(m.Value, "RedPick" + i)).ToArray();
            Assert.That(art.BluePick.Length, Is.EqualTo(5)); Assert.That(art.RedPick.Length, Is.EqualTo(5));
            art.FinalBan = Effect(Block("FinalBan"), "FinalBan");
            art.BlueGuide = Effect(Block("BlueGuide"), "BlueGuide"); art.RedGuide = Effect(Block("RedGuide"), "RedGuide");
            art.Preban = Effect(Block("Preban"), "Preban");
            art.ParticleTextures = Regex.Matches(Block("ParticleTextures"), @"\{fileID: \d+, guid: [0-9a-f]{32}, type: \d+\}")
                .Cast<Match>().Select((m, i) => LoadRef<Texture2D>(m.Value, references, "Particle" + i)).ToArray();
            return art;
            }
            catch { Object.DestroyImmediate(art); throw; }
        }
        static BattleOnlineTransitionAssets MinimalResult(JArray references, JObject pins, out object copy, out Sprite backdrop)
        {
            string raw = Files.ReadAllText(Transition); pins[Transition] = Sha(global::AstralOath.Editor.AssetNamePaths.Resolve(Transition));
            var asset = ScriptableObject.CreateInstance<BattleOnlineTransitionAssets>();
            try
            {
            Set(asset, "mockResultPrefab", Load<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/MockResult.prefab"));
            var nested = Battle.GetType("AstralOath.Client.BattleScene.BattleHudPreview+SpineEffect", true); var effect = Activator.CreateInstance(nested, true);
            string block = Regex.Match(raw, @"(?ms)^  resultEmblem:\r?\n(.*?)(?=^  \w|\z)").Groups[1].Value;
            Set(effect, "skeleton", Reference<TextAsset>(block, "skeleton", references, "Emblem"));
            Set(effect, "atlas", Reference<TextAsset>(block, "atlas", references, "Emblem"));
            Set(effect, "page", Reference<Texture2D>(block, "page", references, "Emblem")); Set(asset, "resultEmblem", effect);
            Set(asset, "resultVictory", Reference<AudioClip>(raw, "resultVictory", references, "Result"));
            backdrop = Reference<Sprite>(raw, "arenaBackdrop", references, "Result");
            var copyType = Battle.GetType("AstralOath.Client.BattleScene.BattleOnlineTransitionAssets+Copy", true);
            copy = copyType.GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,
                new object[] { Load<TextAsset>("Assets/Game/Modules/BattleScene/Configs/BattleOnlineZhHans.json") });
            return asset;
            }
            catch { Object.DestroyImmediate(asset); throw; }
        }
        static T Reference<T>(string yaml, string field, JArray refs, string owner) where T : Object
        {
            var match = Regex.Matches(yaml, @"(?m)^\s*" + Regex.Escape(field) + @": (\{[^\r\n]+\})\r?$");
            Assert.That(match.Count, Is.EqualTo(1), owner + "/" + field + " serialized identity");
            return LoadRef<T>(match[0].Groups[1].Value, refs, owner + "/" + field);
        }
        static T LoadRef<T>(string yaml, JArray refs, string role) where T : Object
        {
            string guid = Regex.Match(yaml, @"guid: ([0-9a-f]{32})").Groups[1].Value;
            long id = long.Parse(Regex.Match(yaml, @"fileID: (-?\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.That(guid.Length, Is.EqualTo(32), role); string path = Assets.GUIDToAssetPath(guid); Assert.That(path, Is.Not.Empty, role);
            var objects = Assets.LoadAllAssetsAtPath(path).OfType<T>().Where(value => UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out string actual, out long local) && actual == guid && local == id).ToArray();
            Assert.That(objects.Length, Is.EqualTo(1), role + " exact GUID/fileID");
            refs.Add(new JObject { ["role"] = role, ["guid"] = guid, ["fileID"] = id, ["path"] = path }); return objects[0];
        }
        static T Load<T>(string path) where T : Object { var value = Assets.LoadAssetAtPath<T>(path); Assert.That(value, Is.Not.Null, path); return value; }
        static object Field(object target, string name) => target.GetType().GetField(name, Members).GetValue(target);
        static void Set(object target, string name, object value) => target.GetType().GetField(name, Members).SetValue(target, value);
        static void Attach(UIBaseView view, GameObject root) => typeof(UIBaseView).GetMethod("Attach", Members).Invoke(view, new object[] { root });
        static string Sha(string path) { using var file = File.OpenRead(path); using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant(); }
        static string Title(string phase) => char.ToUpperInvariant(phase[0]) + phase.Substring(1);
        static string Relative(Transform node, Transform root) => node == root ? "." : Relative(node.parent, root) + "/" + node.name + "[" + node.GetSiblingIndex() + "]";
        static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        static void Layer(Transform node) { node.gameObject.layer = 30; foreach (Transform child in node) Layer(child); }
        static int PortraitStages()
        {
            var type = typeof(ArenaDraftBinder).Assembly.GetType("AstralOath.Client.Arena.ArenaDraftPortrait", true);
            var value = type.GetField("ActiveStages", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            return (int)value.GetType().GetProperty("Count").GetValue(value);
        }
        static IEnumerator Wait(Task task) { yield return Until(() => task.IsCompleted); task.GetAwaiter().GetResult(); }
        static IEnumerator Until(Func<bool> done) { float end = Time.realtimeSinceStartup + 8; while (!done()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end)); yield return null; } }
        static IEnumerator Settle() { yield return null; Canvas.ForceUpdateCanvases(); yield return null; }
        static IEnumerator NativeFeedbackFinished(GameObject root)
        {
            var map = root.GetComponent<BindingMap>();
            var featured = map.Require<RawImage>("featured");
            bool Busy()
            {
                if (map.Require<RawImage>("banFeedback").enabled) return true;
                foreach (string side in new[] { "blue", "red" })
                    for (int i = 0; i < 5; i++)
                        if (map.Require<BindingMap>(side + i).Require<RawImage>("confirm").enabled) return true;
                return featured.material && featured.material.HasProperty("_WhiteFlash") && featured.material.GetFloat("_WhiteFlash") > 0;
            }
            float end = Time.realtimeSinceStartup + 15;
            while (Busy()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), "Original native one-shots/portrait whiteflash did not actually finish."); yield return null; }
            Assert.That(Busy(), Is.False);
        }
    }
}
#endif
