#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using TestArt = global::AstralOath.Editor.TestCharacterArt;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonPartyTests
    {
        static readonly string[] Heroes = { "c1001", "c1005", "c1007", "c1010" };

        [UnityTest]
        public IEnumerator ActualPartyStatisticsSortSlotsSkipSlimesAndReleaseTheirListeners()
        {
            yield return new EnterPlayMode();
            // Create captured locals after the domain reload. Unity resumes the
            // outer iterator, but cannot serialize a compiler-generated closure.
            yield return ExercisePartyStatistics();
        }

        // 无参数。返回 IEnumerator，逐帧验证副本统计只读取我方各列的头像、按站位展示数据，并在关闭时移除监听。
        static IEnumerator ExercisePartyStatistics()
        {
            var host = new GameObject("DungeonPartyTest", typeof(RectTransform), typeof(Canvas));
            IDisposable panel = null;
            try
            {
                var assets = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>(
                    "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
                Assert.That(assets, Is.Not.Null, "The real transition asset is a fixture dependency.");
                var catalogAsset = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json");
                Assert.That(catalogAsset, Is.Not.Null);
                var catalog = JsonUtility.FromJson<BattleCatalogData>(catalogAsset.text);
                var original = BattlePreviewFactory.Create("dungeon-party", 83, catalog, allyHeroIds: Heroes).Snapshot;
                Assert.That(original.Units.Count(u => u.Slot.Side == BattleSide.Ally), Is.EqualTo(4));
                Assert.That(original.Units.Where(u => u.Slot.Side == BattleSide.Enemy).All(u => u.DefinitionId == "preview.slime"), Is.True);
                foreach (var unit in original.Units)
                {
                    int slot = unit.Slot.Position;
                    var stats = unit.Slot.Side == BattleSide.Ally
                        ? new BattleContribution(slot * 100, slot * 10, slot * 3, 1, slot, slot * 2, 0, slot)
                        : new BattleContribution(9999999, 9999999, 9999999, 0, 999, 999, 0, 1);
                    typeof(BattleUnitSnapshot).GetProperty(nameof(BattleUnitSnapshot.Contribution)).SetValue(unit, stats);
                }
                var result = BattlePresentationWire.Snapshot(original.BattleId, original.RulesVersion, 40, 95, 17,
                    original.CurrentActorId, BattleOutcome.AllyVictory, 0, 0, original.Units.Reverse().ToArray(), mode: BattleMode.Pve);
                var faces = new HeroFaces(Heroes.ToDictionary(id => id + "_s", TestArt.Thumb));
                int closes = 0;
                panel = BattlePartyStats.Open(host.transform, assets, result, faces, () => { closes++; panel.Dispose(); });
                yield return null;
                var view = host.GetComponentsInChildren<BindingMap>(true).Single(map =>
                    map.name == global::AstralOath.Client.Core.NodeLabel.Format("BattleResult"));
                Assert.That(view.Require<GameObject>("statistics").activeSelf, Is.True);
                Assert.That(view.Require<GameButton>("details").gameObject.activeSelf, Is.False);
                Assert.That(view.Require<GameButton>("confirm").gameObject.activeSelf, Is.False);
                Assert.That(view.Require<RectTransform>("emblem").gameObject.activeSelf, Is.False);
                Assert.That(view.Require<RectTransform>("emblem").childCount, Is.Zero, "Statistics must not create a second victory emblem.");
                var sound = view.GetComponent<AudioSource>();
                Assert.That(sound, Is.Not.Null);
                Assert.That(sound.clip, Is.Null, "Opening party statistics must not assign/play a second victory cue.");
                Assert.That(sound.isPlaying, Is.False);
                var ordered = result.Units.Where(u => u.Slot.Side == BattleSide.Ally).OrderBy(u => u.Slot.Position).ToArray();
                for (int i = 0; i < 4; i++)
                {
                    var column = view.Require<BindingMap>("unit" + i);
                    Assert.That(column.gameObject.activeSelf, Is.True);
                    Assert.That(column.Require<Image>("face").sprite, Is.SameAs(faces.ValuesByKey[ordered[i].DefinitionId + "_s"]));
                    Assert.That(column.Require<GameText>("amount0").text, Is.EqualTo(((i + 1) * 101).ToString()));
                    Assert.That(view.Require<BindingMap>("unit" + (i + 4)).gameObject.activeSelf, Is.False);
                    Assert.That(view.Require<GameObject>("hero" + i).activeSelf, Is.False, "单独打开统计不展示好感度栏。");
                }
                Assert.That(faces.Reads, Is.EqualTo(ordered.Select(unit => unit.DefinitionId + "_s").ToArray()),
                    "统计列按站位逐个读取我方头像，隐藏的好感度栏无需再次读取。");
                Assert.That(faces.Reads.Any(key => key.StartsWith("preview.slime", StringComparison.Ordinal)), Is.False);
                view.Require<GameButton>("tab1").onClick.Invoke();
                Assert.That(view.Require<BindingMap>("unit0").Require<GameText>("amount0").text, Is.EqualTo("100"));
                Assert.That(view.Require<BindingMap>("unit3").Require<GameText>("amount2").text, Is.EqualTo("12"));
                view.Require<GameButton>("tab2").onClick.Invoke();
                Assert.That(view.Require<BindingMap>("unit2").Require<GameText>("amount0").text, Is.EqualTo("3"));
                Assert.That(view.Require<BindingMap>("unit2").Require<GameText>("amount1").text, Is.EqualTo("6"));
                var close = view.Require<GameButton>("close");
                close.onClick.Invoke();
                Assert.That(closes, Is.EqualTo(1));
                Assert.That(view.gameObject.activeSelf, Is.False);
                Assert.That(view.transform.parent, Is.Null);
                Assert.DoesNotThrow(panel.Dispose);
                close.onClick.Invoke();
                Assert.That(closes, Is.EqualTo(1), "Dispose removes the callback, including repeated disposal.");
                yield return null;
                Assert.That(!view, Is.True, "The owned real result instance is destroyed at the end of the frame.");
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                panel?.Dispose();
                Object.Destroy(host);
            }
        }

        [UnityTest]
        public IEnumerator ReturningPortraitBelongsToItsOutputSceneWhileTheOldBattleIsActive()
        {
            yield return new EnterPlayMode();
            var oldBattle = SceneManager.CreateScene("DungeonOldScene");
            var home = SceneManager.CreateScene("DungeonHomeScene");
            var outputObject = new GameObject("DungeonPortrait", typeof(RectTransform), typeof(RawImage));
            SceneManager.MoveGameObjectToScene(outputObject, home);
            var output = outputObject.GetComponent<RawImage>();
            output.rectTransform.sizeDelta = new Vector2(384, 512);
            var portrait = new HeroRosterPortrait(output, 128, animated: false);
            try
            {
                SceneManager.SetActiveScene(oldBattle);
                Assert.That(outputObject.scene, Is.EqualTo(home));
                Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(oldBattle));
                Assert.That(portrait.ShowSource(TestArt.Source("c1001")), Is.True,
                    "Requires the actual C1001 portrait skeleton, atlas/page and native RenderTexture.");
                var target = output.texture as RenderTexture;
                Assert.That(target && target.IsCreated(), Is.True);
                var camera = Resources.FindObjectsOfTypeAll<Camera>().Single(value => value.targetTexture == target);
                var stage = camera.transform.parent.gameObject;
                Assert.That(stage.GetComponentsInChildren<MeshFilter>(true).Any(mesh => mesh.sharedMesh && mesh.sharedMesh.vertexCount > 0), Is.True);
                Assert.That(stage.scene, Is.EqualTo(home), "The active old battle must not acquire the new home portrait stage.");
                SceneManager.SetActiveScene(home);
                var unload = SceneManager.UnloadSceneAsync(oldBattle);
                while (!unload.isDone) yield return null;
                Assert.That(stage && camera, Is.True, "Unloading the old battle must keep the home-owned portrait alive.");
                Assert.That(target && target.IsCreated(), Is.True);
                Assert.That(output.texture, Is.SameAs(target));
                portrait.Tick();
                portrait.Dispose();
                portrait.Dispose();
                Assert.That(camera.targetTexture, Is.Null);
                Assert.That(output.texture, Is.Null);
                Assert.That(target.IsCreated(), Is.False);
                yield return null;
                Assert.That(!stage && !camera && !target, Is.True);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                portrait.Dispose();
                if (outputObject) Object.Destroy(outputObject);
            }
        }

        [UnityTearDown]
        public IEnumerator LeaveOwnedPlaySession()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }

        sealed class HeroFaces : IReadOnlyDictionary<string, Sprite>
        {
            internal readonly Dictionary<string, Sprite> ValuesByKey;
            internal readonly List<string> Reads = new List<string>();
            internal HeroFaces(Dictionary<string, Sprite> values) { ValuesByKey = values; }
            public Sprite this[string key] { get { Reads.Add(key); return ValuesByKey[key]; } }
            public IEnumerable<string> Keys => ValuesByKey.Keys;
            public IEnumerable<Sprite> Values => ValuesByKey.Values;
            public int Count => ValuesByKey.Count;
            public bool ContainsKey(string key) => ValuesByKey.ContainsKey(key);
            public bool TryGetValue(string key, out Sprite value) { Reads.Add(key); return ValuesByKey.TryGetValue(key, out value); }
            public IEnumerator<KeyValuePair<string, Sprite>> GetEnumerator() => ValuesByKey.GetEnumerator();
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
#endif
