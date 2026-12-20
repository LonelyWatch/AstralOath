#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
#else
using File = global::System.IO.File;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class BattleResultTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [UnityTest]
        public IEnumerator ResultEmblemReusesOnlyItsBattleParseAcrossVictoryAndDefeat()
        {
            var resources = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>(
                "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset"));
            var canvas = new GameObject("ResultProbe", typeof(RectTransform), typeof(Canvas));
            try
            {
                var effect = typeof(BattleOnlineTransitionAssets).GetField("resultEmblem", Members).GetValue(resources);
                var type = effect.GetType();
                var prepare = type.GetMethod("PrepareResultAsync", Members);
                Assert.That(prepare, Is.Not.Null, "Prepare the shared result skeleton before the final blow.");
                var field = type.GetField("preparedResult", Members);
                var create = type.GetMethod("Create", Members);
                Vector3 Measure(string clip, float scale)
                {
                    bool prepared = field.GetValue(effect) != null;
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    using var player = (AstralOath.Client.Skeletons.ISkeletonPlayer)create.Invoke(effect,
                        new object[] { canvas.transform, "ResultProbe", scale, 10 });
                    player.Root.SetActive(true);
                    player.Play(clip, false);
                    player.Tick(.3f);
                    timer.Stop();
                    TestContext.WriteLine($"{clip} prepared={prepared} create, play and first mesh {timer.Elapsed.TotalMilliseconds:F2} ms");
                    if (prepared)
                        Assert.That(player.Root.transform.localScale.x, Is.EqualTo(scale).Within(.001f));
                    return player.Root.GetComponent<MeshRenderer>().bounds.size;
                }
                const float victoryScale = .75f * .85f;
                var cold = Measure("victory_instant", victoryScale);
                Assert.That(cold.sqrMagnitude, Is.GreaterThan(0f));
                using (var owner = new AstralOath.Client.Core.BindingScope(System.Threading.CancellationToken.None))
                {
                    var task = (System.Threading.Tasks.Task)prepare.Invoke(effect, new object[] { owner });
                    while (!task.IsCompleted) yield return null;
                    task.GetAwaiter().GetResult();
                    var source = field.GetValue(effect);
                    Assert.That(source, Is.Not.Null);
                    var warm = Measure("victory_instant", victoryScale);
                    Assert.That(Vector3.Distance(cold, warm), Is.LessThan(Mathf.Max(1f, cold.magnitude) * .001f));
                    Assert.That(field.GetValue(effect), Is.SameAs(source));
                    Measure("defeat_instant", .75f * .90f);
                    Assert.That(field.GetValue(effect), Is.SameAs(source));
                }
                Assert.That(field.GetValue(effect), Is.Null, "No parsed result or borrowed atlas survives the scene lease.");
            }
            finally
            {
                UnityEngine.Object.Destroy(canvas);
                UnityEngine.Object.Destroy(resources);
            }
        }

        [UnityTest]
        public IEnumerator FinishedSnapshotsShowTeamContributionsAcrossAllThreeTabs()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleResult.prefab");
            Assert.That(prefab, Is.Not.Null, "Online battles require a fixed result screen.");
            var scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            try
            {
                yield return null;
                var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
                var simulation = typeof(BattleHudPreview).GetField("simulation", Members).GetValue(host);
                var original = (BattleSnapshot)simulation.GetType().GetProperty("Snapshot", Members).GetValue(simulation);
                var sprites = ((Sprite[])typeof(BattleHudPreview).GetField("battleSprites", Members).GetValue(host)).ToDictionary(s => global::AstralOath.Client.Common.SourceAssetKey.Of(s));
                var resources = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
                using var owner = new AstralOath.Client.Core.BindingScope(System.Threading.CancellationToken.None);
                var effect = typeof(BattleOnlineTransitionAssets).GetField("resultEmblem", Members).GetValue(resources);
                var prepared = (System.Threading.Tasks.Task)effect.GetType().GetMethod("PrepareResultAsync", Members)
                    .Invoke(effect, new object[] { owner });
                while (!prepared.IsCompleted) yield return null;
                prepared.GetAwaiter().GetResult();
                var copyType = typeof(BattleOnlineTransitionAssets).GetNestedType("Copy", BindingFlags.NonPublic);
                var copy = copyType.GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,
                    new[] { typeof(BattleOnlineTransitionAssets).GetField("zhHans", Members).GetValue(resources) });
                var alliesInOrder = original.Units.Where(u => u.Slot.Side == BattleSide.Ally).OrderBy(u => u.Slot.Position).ToArray();
                var sample = new BattleContribution(1200, 300, 210, 2, 3, 4, 1, 2);
                typeof(BattleUnitSnapshot).GetProperty(nameof(BattleUnitSnapshot.Contribution)).SetValue(alliesInOrder[0], sample);
                foreach (var outcome in new[] { BattleOutcome.AllyVictory, BattleOutcome.EnemyVictory, BattleOutcome.Draw })
                {
                    var result = (BattleSnapshot)typeof(BattleSnapshot).GetConstructors(Members).Single().Invoke(new object[] {
                        original.BattleId, original.RulesVersion, 40UL, 95UL, 17, original.CurrentActorId, outcome,
                        original.AllySoul, original.EnemySoul, original.Units.ToArray(), original.Frenzy, original.Mode, original.Wave });
                    var type = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleResultBinder", true);
                    int exits = 0;
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    using var panel = (IDisposable)Activator.CreateInstance(type, Members, null, new object[] {
                        host.transform, resources, copy, result, sprites, (Action)(() => exits++), false }, null);
                    double mounted = timer.Elapsed.TotalMilliseconds;
                    type.GetMethod("Tick", Members).Invoke(panel, new object[] { 1f / 60f });
                    Canvas.ForceUpdateCanvases();
                    timer.Stop();
                    TestContext.WriteLine($"{outcome} prepared panel including audio and both teams {mounted:F2} ms, " +
                        $"through first tick and canvas layout {timer.Elapsed.TotalMilliseconds:F2} ms");
                    if (outcome != BattleOutcome.Draw)
                    {
                        var emblem = (AstralOath.Client.Skeletons.ISkeletonPlayer)type.GetField("emblem", Members).GetValue(panel);
                        Assert.That(emblem.Time, Is.GreaterThan(0f));
                        Assert.That(emblem.CurrentAnimation, Does.EndWith("_instant"));
                        Assert.That(emblem.Root.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.Positive,
                            "The opening emblem must have visible geometry on its first frame.");
                    }
                    type.GetMethod("Tick", Members).Invoke(panel, new object[] { 2f });
                    var view = host.GetComponentsInChildren<BindingMap>(true).Single(map => map.name == global::AstralOath.Client.Core.NodeLabel.Format("BattleResult"));
                    var sound = view.GetComponent<AudioSource>();
                    Assert.That(sound, Is.Not.Null, "Opening the result must trigger the corresponding native event.");
                    string cue = outcome == BattleOutcome.AllyVictory ? "ResultVictory" : outcome == BattleOutcome.EnemyVictory ? "ResultDefeat" : null;
                    Assert.That(sound.clip ? global::AstralOath.Client.Common.SourceAssetKey.Of(sound.clip) : null, Is.EqualTo(cue));
                    if (cue != null)
                    {
                        Assert.That(sound.playOnAwake || sound.loop, Is.False);
                        Assert.That(UiAudioLifetimeTests.Playing(sound.clip), Is.Not.Empty);
                    }
                    foreach (string key in new[] { "details", "confirm" })
                    {
                        var button = view.Require<GameButton>(key);
                        var label = view.Require<GameText>(key + "Label");
                        Assert.That(label.font.name, Is.EqualTo("EpicSeven"), "Result labels must use the game's regular UI font.");
                        Assert.That(label.color, Is.EqualTo(Color.white));
                        var shade = view.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Shade"));
                        Assert.That(button.transform.parent, Is.EqualTo(shade.parent));
                        Assert.That(button.transform.GetSiblingIndex(), Is.GreaterThan(shade.GetSiblingIndex()));
                        Assert.That(button.transform.GetSiblingIndex(), Is.GreaterThan(view.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Vignette")).GetSiblingIndex()));
                        Assert.That(label.transform.IsChildOf(button.transform));
                        Assert.That(label.canvasRenderer.GetInheritedAlpha(), Is.EqualTo(1f).Within(.005f));
                    }
                    var allies = result.Units.Where(unit => unit.Slot.Side == BattleSide.Ally).OrderBy(unit => unit.Slot.Position).ToArray();
                    for (int i = 0; i < allies.Length; ++i)
                    {
                        Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(view.Require<Image>("face" + i).sprite), Is.EqualTo(allies[i].DefinitionId + "_s"));
                        Assert.That(view.Require<GameText>("friendship" + i).text, Is.EqualTo("1"));
                    }
                    var badge = view.Require<RectTransform>("emblem");
                    Assert.That(badge.GetComponentsInChildren<MeshFilter>().Any(mesh => mesh.sharedMesh && mesh.sharedMesh.vertexCount > 0),
                        Is.EqualTo(outcome != BattleOutcome.Draw));
                    Assert.That(view.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Draw")), Is.Null, "The emblem area has no additional result caption.");
                    Assert.That(view.Require<GameText>("title").text, Is.EqualTo(outcome == BattleOutcome.Draw ? "平局" : "战斗结果"));
                    string capture = Environment.GetEnvironmentVariable("ASTRAL_RESULT_CAPTURE_DIR");
                    yield return BattleActionFeedbackVisualTests.CaptureScene(scene, outcome.ToString(), capture);
                    if (outcome == BattleOutcome.AllyVictory && !string.IsNullOrWhiteSpace(capture))
                    {
                        var shade = view.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Shade")).gameObject;
                        var vignette = view.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Vignette")).gameObject;
                        shade.SetActive(false);
                        vignette.SetActive(false);
                        yield return BattleActionFeedbackVisualTests.CaptureScene(scene, "VictoryWithoutBackdrop", capture);
                        shade.SetActive(true);
                        vignette.SetActive(true);
                    }
                    var statistics = view.Require<GameObject>("statistics");
                    var finish = view.Require<GameButton>("confirm");
                    var details = view.Require<GameButton>("details");
                    var close = view.Require<GameButton>("close");
                    var input = EventSystem.current;
                    Assert.That(input,Is.Not.Null);
                    var camera = host.GetComponent<Canvas>().worldCamera;
                    var confirmPoint = Point(finish);
                    Assert.That(Click(Point(details)),Is.SameAs(details.gameObject));
                    Assert.That(statistics.activeSelf);
                    var group = statistics.GetComponent<CanvasGroup>();
                    var visibleColumns = Enumerable.Range(0,8).Select(i => view.Require<BindingMap>("unit"+i))
                        .Where(item => item.gameObject.activeSelf).ToArray();
                    var columnGroups = visibleColumns.Select(item => item.GetComponent<CanvasGroup>()).ToArray();
                    Assert.That(columnGroups.All(item => item && item.alpha == 0f),
                        "The 05:03.625 panel has its title and grid, but no hero columns yet.");
                    float firstOpacity = group ? group.alpha : 1f;
                    if (!group && outcome == BattleOutcome.AllyVictory)
                        yield return BattleActionFeedbackVisualTests.CaptureScene(scene, "Open-00", capture);
                    Assert.That(firstOpacity,Is.LessThan(.99f),"Statistics must start fading from the visible result.");
                    yield return Transition(true);
                    Assert.That(group.alpha,Is.EqualTo(1f).Within(.001f));
                    Assert.That(badge.GetComponentsInChildren<MeshRenderer>().Any(),Is.EqualTo(outcome != BattleOutcome.Draw),
                        "The original emblem remains visible underneath the completed translucent statistics panel.");
                    var opacityBlock=new MaterialPropertyBlock();
                    foreach(var mesh in badge.GetComponentsInChildren<MeshRenderer>())
                    {
                        mesh.GetPropertyBlock(opacityBlock);
                        Assert.That(opacityBlock.GetFloat("_PresentationOpacity"),Is.InRange(.002f,.012f),
                            "At 05:04.50 the underlying VICTORY is a dark silhouette behind the statistics.");
                    }
                    bool staggered = false;
                    double revealDeadline = Time.realtimeSinceStartupAsDouble + 3;
                    var last = visibleColumns.Last();
                    int lastIndex = Enumerable.Range(0,8).Single(i=>view.Require<BindingMap>("unit"+i)==last);
                    float settledX = (-384f + 110f*lastIndex)*1.5f;
                    while (Mathf.Abs(((RectTransform)last.transform).anchoredPosition.x-settledX) > .01f &&
                           Time.realtimeSinceStartupAsDouble < revealDeadline)
                    {
                        if (columnGroups.First().alpha > 0 && columnGroups.Last().alpha == 0)
                        {
                            if (!staggered && outcome == BattleOutcome.AllyVictory && !string.IsNullOrEmpty(capture))
                            {
                                var stage = CaptureCurrentFrame(scene,camera);
                                File.WriteAllBytes(Path.Combine(capture,"statistics-columns-entering.png"),stage.EncodeToPNG());
                                UnityEngine.Object.Destroy(stage);
                            }
                            staggered = true;
                        }
                        yield return null;
                    }
                    Assert.That(staggered,"Hero columns must arrive in display order.");
                    Assert.That(columnGroups.All(item => item.alpha == 1f));
                    Assert.That(((RectTransform)last.transform).anchoredPosition.x,Is.EqualTo(settledX).Within(.02f));
                    Assert.That(visibleColumns[0].GetComponentInParent<RectMask2D>(),Is.Not.Null);
                    var soundTracks = cue == null ? null : UiAudioLifetimeTests.Playing(sound.clip);
                    var column = view.Require<BindingMap>("unit0");
                    Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(column.Require<Image>("face").sprite), Is.EqualTo(allies[0].DefinitionId + "_s"));
                    Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(column.Require<Image>("kill").sprite), Is.EqualTo("_battle_pvp_2kill"));
                    var badgePlate = column.Require<GameObject>("mvp").GetComponent<Image>();
                    Assert.That(badgePlate.type, Is.EqualTo(Image.Type.Sliced));
                    Assert.That(badgePlate.pixelsPerUnitMultiplier, Is.EqualTo(1f / (.49f * 1.5f)).Within(.001f));
                    Assert.That(column.Require<GameObject>("mvp").activeSelf, Is.EqualTo(outcome == BattleOutcome.AllyVictory));
                    Assert.That(column.Require<GameText>("turnLabel").text, Is.EqualTo("2"));
                    var percentage = column.Require<GameText>("percent");
                    var hour = (RectTransform)column.Require<GameObject>("turn").transform;
                    Assert.That(hour.anchoredPosition.x + hour.rect.width * .5f, Is.LessThan(-percentage.GetPreferredValues(percentage.text).x * .5f));
                    string[][] expected = { new[] { "1,203", "515" }, new[] { "1,200", "300", "210" }, new[] { "3", "4", "1" } };
                    for (int tab = 0; tab < expected.Length; tab++)
                    {
                        var selector = view.Require<GameButton>("tab" + tab);
                        Assert.That(Click(Point(selector)),Is.SameAs(selector.gameObject));
                        Assert.That(group.alpha,Is.EqualTo(1f).Within(.001f),"Switching statistics tabs must keep the panel visible.");
                        for (int i = 0; i < 3; ++i)
                        {
                            Assert.That(view.Require<GameObject>("selected" + i).activeSelf, Is.EqualTo(i == tab));
                            Assert.That(column.Require<RectTransform>("track" + i).gameObject.activeSelf, Is.EqualTo(i < expected[tab].Length));
                            if (i < expected[tab].Length) Assert.That(column.Require<GameText>("amount" + i).text, Is.EqualTo(expected[tab][i]));
                        }
                        if (outcome == BattleOutcome.AllyVictory)
                            yield return BattleActionFeedbackVisualTests.CaptureScene(scene, "Statistics-" + tab, capture,2464,1200);
                    }
                    Assert.That(Click(confirmPoint),Is.SameAs(close.gameObject),"The overlay must catch a click over the underlying exit button.");
                    Assert.That(statistics.activeSelf,"Statistics must remain on screen through their fade-out.");
                    Assert.That(group.blocksRaycasts,"A fading modal must continue intercepting pointer input.");
                    Click(confirmPoint);
                    Assert.That(exits,Is.Zero,"Repeated clicks during closing must not exit the result.");
                    yield return Transition(false);
                    Assert.That(statistics.activeSelf, Is.False);
                    Assert.That(badge.GetComponentsInChildren<MeshRenderer>().Any(), Is.EqualTo(outcome != BattleOutcome.Draw));
                    foreach(var mesh in badge.GetComponentsInChildren<MeshRenderer>())
                    {
                        mesh.GetPropertyBlock(opacityBlock);
                        Assert.That(opacityBlock.GetFloat("_PresentationOpacity"),Is.EqualTo(1f).Within(.001f));
                    }
                    if (soundTracks != null)
                        Assert.That(UiAudioLifetimeTests.Playing(sound.clip).Except(soundTracks), Is.Empty, "Closing statistics must resume the original pose without starting another cue.");
                    Assert.That(Click(confirmPoint),Is.SameAs(finish.gameObject));
                    Assert.That(exits, Is.EqualTo(1));

                    Vector2 Point(GameButton button) => RectTransformUtility.WorldToScreenPoint(camera,button.transform.position);

                    GameObject Click(Vector2 point)
                    {
                        Canvas.ForceUpdateCanvases();
                        var pointer = new PointerEventData(input){position=point,button=PointerEventData.InputButton.Left};
                        var hits = new List<RaycastResult>();
                        input.RaycastAll(pointer,hits);
                        Assert.That(hits,Is.Not.Empty,"Expected a UI hit at "+point);
                        return ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,pointer,ExecuteEvents.pointerClickHandler);
                    }

                    IEnumerator Transition(bool opening)
                    {
                        bool intermediate=false;
                        float previous=group.alpha;
                        var samples=new List<(float Alpha,Texture2D Frame)>();
                        string sequence=opening?"opening":"closing";
                        bool record=outcome==BattleOutcome.AllyVictory && !string.IsNullOrEmpty(capture);
                        try
                        {
                            double timeout=Time.realtimeSinceStartupAsDouble+3d;
                            for(int frame=0;Time.realtimeSinceStartupAsDouble<timeout;frame++)
                            {
                                float alpha=group.alpha;
                                if(opening) Assert.That(alpha,Is.GreaterThanOrEqualTo(previous-.001f));
                                else Assert.That(alpha,Is.LessThanOrEqualTo(previous+.001f));
                                if(opening && alpha < .99f)
                                    Assert.That(columnGroups.All(item=>item.alpha==0f),"Figures appeared through the opening animation.");
                                if(record && (frame==0 || Mathf.Abs(samples[samples.Count-1].Alpha-alpha)>.04f ||
                                    alpha == 1f && samples[samples.Count-1].Alpha != 1f || !statistics.activeSelf))
                                    samples.Add((alpha,CaptureCurrentFrame(scene,camera)));
                                previous=alpha;
                                intermediate|=alpha>.015f && alpha<.985f;
                                if(opening ? alpha==1f : !statistics.activeSelf)break;
                                yield return null;
                            }
                            // The coroutine and the async callback that hides the finished emblem
                            // can run on different passes of the same player-loop frame.
                            yield return null;
                            Assert.That(intermediate,"The rendered "+sequence+" must have intermediate opacity.");
                        }
                        finally
                        {
                            for(int index=0;index<samples.Count;index++)
                            {
                                var entry=samples[index];
                                string file=sequence+"-"+index.ToString("00")+"-"+Mathf.RoundToInt(entry.Alpha*100).ToString("000")+".png";
                                File.WriteAllBytes(Path.Combine(capture,file),entry.Frame.EncodeToPNG());
                                UnityEngine.Object.Destroy(entry.Frame);
                            }
                        }
                    }
                }
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
        }

        private static Texture2D CaptureCurrentFrame(Scene scene,Camera hudCamera)
        {
            // Preserve the recording's active 2464:1200 area for the overlay comparison.
            const int width=770,height=375;
            var cameras=scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<Camera>())
                .Where(item=>item.enabled && !item.targetTexture).OrderBy(item=>item.depth).ToArray();
            var prior=cameras.Select(item=>(item.rect,item.aspect)).ToArray();
            var host=scene.GetRootGameObjects().Select(root=>root.GetComponent<BattleHudPreview>()).Single(item=>item);
            var canvas=host.GetComponent<Canvas>();
            var scaler=host.GetComponent<CanvasScaler>();
            float priorScale=canvas.scaleFactor;
            bool priorEnabled=scaler.enabled;
            var viewport=hudCamera.GetComponent<BattlePreviewViewport>();
            var apply=typeof(BattlePreviewViewport).GetMethod("ApplyScreen",Members);
            var target=RenderTexture.GetTemporary(width,height,24);
            var previous=RenderTexture.active;
            try
            {
                foreach(var item in cameras)
                {
                    item.targetTexture=target;
                    item.rect=new Rect(0,0,1,1);
                    item.aspect=width/(float)height;
                }
                scaler.enabled=false;
                canvas.scaleFactor=height/1080f;
                apply.Invoke(viewport,new object[]{new Vector2Int(width,height),new Rect(0,0,width,height)});
                Canvas.ForceUpdateCanvases();
                foreach(var item in cameras)item.Render();
                RenderTexture.active=target;
                var image=new Texture2D(width,height,TextureFormat.RGB24,false);
                image.ReadPixels(new Rect(0,0,width,height),0,0);
                image.Apply(false,false);
                return image;
            }
            finally
            {
                for(int i=0;i<cameras.Length;i++)
                {
                    cameras[i].targetTexture=null;
                    cameras[i].rect=prior[i].rect;
                    cameras[i].aspect=prior[i].aspect;
                }
                canvas.scaleFactor=priorScale;
                scaler.enabled=priorEnabled;
                apply.Invoke(viewport,new object[]{new Vector2Int(Screen.width,Screen.height),Screen.safeArea});
                Canvas.ForceUpdateCanvases();
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
#endif
