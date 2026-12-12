#if UNITY_EDITOR
using System;
using AstralOath.Client.Common;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonEntryTests
    {
        const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        [TestCase(true)]
        [TestCase(false)]
        public void DungeonEntryDoesNotConstructArenaDoorsOrTheirAudioWhileArenaRetainsThem(bool dungeon)
        {
            var assets = Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>(
                "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            Assert.That(assets, Is.Not.Null);
            var type = typeof(BattleOnlineLaunch).Assembly.GetType("AstralOath.Client.BattleScene.BattleEntryTransition", true);
            var before = Object.FindObjectsOfType<Canvas>(true).Select(canvas => canvas.GetInstanceID()).ToHashSet();
            using var transition = (IDisposable)Activator.CreateInstance(type, Members, null,
                new object[] { assets, dungeon, CancellationToken.None }, null);
            var added = Object.FindObjectsOfType<Canvas>(true).Where(canvas => !before.Contains(canvas.GetInstanceID())).ToArray();
            var doors = added.Where(canvas => canvas.name == NodeLabel.Format("Online Battle Gate")).ToArray();
            Assert.That(doors.Length, Is.EqualTo(dungeon ? 0 : 1),
                "A dungeon uses the short black fade from the stage reference; the PvP door belongs only to arena entry.");
            if (dungeon)
            {
                Assert.That(added.SelectMany(canvas => canvas.GetComponentsInChildren<AudioSource>(true)), Is.Empty,
                    "A dungeon curtain cannot instantiate or play the arena door cues.");
                Assert.That(added.SelectMany(canvas => canvas.GetComponentsInChildren<UnityEngine.UI.RawImage>(true)), Is.Empty,
                    "The plain dungeon fade must not construct the native gate render target.");
            }
        }

        [UnityTest]
        public IEnumerator DungeonCurtainUsesTheSharedShortFadeAndHonorsCancellation()
        {
            var type = typeof(BattleOnlineLaunch).Assembly.GetType("AstralOath.Client.BattleScene.BattleEntryTransition", true);
            using var owner = new CancellationTokenSource();
            using var transition = (IDisposable)Activator.CreateInstance(type, Members, null,
                new object[] { null, true, owner.Token }, null);
            var surface = GameObject.Find("DungeonEntryFade").GetComponent<CanvasGroup>();
            Assert.That(surface.alpha, Is.Zero);
            Assert.That(surface.GetComponent<UnityEngine.UI.Image>().color, Is.EqualTo(Color.black));
            var close = (System.Threading.Tasks.Task)type.GetMethod("CloseAsync", Members).Invoke(transition, new object[] { owner.Token });
            Assert.That(close.IsCompleted, Is.False, "A fade must render intermediate frames.");
            double started = Time.realtimeSinceStartupAsDouble;
            while (!close.IsCompleted && Time.realtimeSinceStartupAsDouble - started < 3) yield return null;
            Assert.That(close.IsCompleted, Is.True);
            close.GetAwaiter().GetResult();
            Assert.That(surface.alpha, Is.EqualTo(1));
            var open = (System.Threading.Tasks.Task)type.GetMethod("OpenAsync", Members).Invoke(transition, new object[] { owner.Token });
            yield return null;
            owner.Cancel();
            while (!open.IsCompleted && Time.realtimeSinceStartupAsDouble - started < 3) yield return null;
            Assert.That(open.IsCanceled, Is.True, "Cancelling entry must stop its live WindowFade task.");
            transition.Dispose();
            Assert.That(surface.gameObject.activeSelf, Is.False);
            Assert.That(Object.FindObjectsOfType<AudioSource>().Any(source => source.transform.IsChildOf(surface.transform)), Is.False);
        }

        [UnityTest]
        public IEnumerator EntryStatusRestoresExistingCoverGroupAndOnlyDestroysItsOwnGroup()
        {
            var root = new GameObject("EntryStatusFixture", typeof(Canvas)); root.SetActive(false);
            var host = root.AddComponent<BattleHudPreview>(); host.AutoStartBattle = false;
            var hud = new GameObject("EntryHud", typeof(RectTransform), typeof(BindingMap)); hud.transform.SetParent(root.transform, false);
            var status = new GameObject(NodeLabel.Format("Unit Status"), typeof(RectTransform), typeof(CanvasGroup)); status.transform.SetParent(hud.transform, false);
            typeof(BattleHudPreview).GetField("hud", Members).SetValue(host, hud.GetComponent<BindingMap>());
            var group = status.GetComponent<CanvasGroup>(); group.alpha = .37f; group.ignoreParentGroups = false; group.blocksRaycasts = true;
            try
            {
                typeof(BattleHudPreview).GetMethod("AcquireEntryUnitStatus", Members).Invoke(host, null);
                Assert.That(status.GetComponents<CanvasGroup>(), Has.Length.EqualTo(1));
                Assert.That(group.alpha, Is.EqualTo(1)); Assert.That(group.ignoreParentGroups, Is.True); Assert.That(group.blocksRaycasts, Is.False);
                typeof(BattleHudPreview).GetMethod("ReleaseEntryUnitStatus", Members).Invoke(host, null);
                yield return null;
                Assert.That(group, Is.Not.Null); Assert.That(status.GetComponent<CanvasGroup>(), Is.SameAs(group));
                Assert.That(group.alpha, Is.EqualTo(.37f)); Assert.That(group.ignoreParentGroups, Is.False); Assert.That(group.blocksRaycasts, Is.True);
                Object.Destroy(group); yield return null;
                typeof(BattleHudPreview).GetMethod("AcquireEntryUnitStatus", Members).Invoke(host, null);
                var owned = status.GetComponent<CanvasGroup>(); Assert.That(owned, Is.Not.Null);
                typeof(BattleHudPreview).GetMethod("ReleaseEntryUnitStatus", Members).Invoke(host, null);
                yield return null;
                Assert.That(status.GetComponents<CanvasGroup>(), Is.Empty);
            }
            finally { Object.Destroy(root); }
        }
    }
}
#endif
