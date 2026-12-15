#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;
using Art = global::AstralOath.Editor.TestCharacterArt;

namespace AstralOath.Client.Tests
{
    public sealed class RosterScrollTests
    {
        [UnityTest, Timeout(60000)]
        public IEnumerator CardsKeepTheirPortraitAndOnlyTwoPrecedeFocus() => Exercise(false);

        [UnityTest, Timeout(60000)]
        public IEnumerator EndOfRosterAndExpandedGridKeepExistingCards() => Exercise(true);

        private static IEnumerator Exercise(bool fromEnd)
        {
            using var render = new AnchorRenderScope(new Vector2Int(1920, 1080));
            using var owner = new BindingScope(default);
            var host = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"), render.Root.transform, false);
            var art = Assets.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(view, new object[] { host });
            var items = Enumerable.Range(0, fromEnd ? 68 : 34).Select(i => new HeroInventoryItem
            {
                instanceId = "Scroll" + i, templateId = art.heroes[i % 17].id, level = 1, stars = 3
            }).ToArray();
            var binder = new HeroInventoryBinder(view, art, Art.Open(owner), SummonClarityTests.Chinese(),
                _ => throw new InvalidOperationException("Unexpected inventory request"), () => Task.CompletedTask);
            var open = binder.OpenAsync(!fromEnd, owner,
                new HeroInventorySnapshot { heroes = items, used = items.Length, capacity = 1000 }, null);
            while (!open.IsCompleted) yield return null;
            open.GetAwaiter().GetResult();
            const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
            if (fromEnd)
            {
                var sorted = (IEnumerable<HeroInventoryItem>)typeof(HeroInventoryBinder).GetMethod("RosterHeroes", instance)
                    .Invoke(binder, new object[] { items, "" });
                typeof(HeroInventoryBinder).GetMethod("VisitWearer", instance).Invoke(binder, new object[] { sorted.Last(), false });
            }
            var map = host.GetComponent<BindingMap>();
            var scroll = map.Require<ScrollRect>("rosterScroll");
            var focus = scroll.GetComponent<FocusedRosterScroll>();
            var output = Environment.GetEnvironmentVariable("ASTRAL_ROSTER_SCROLL_CAPTURE");
            var cards = new Dictionary<string, (BindingMap row, Sprite face)>();
            int maxAbove = 0, checkedFaces = 0, dropped = 0, swapped = 0, samples = 0;
            void Capture(string state)
            {
                if (string.IsNullOrEmpty(output)) return;
                render.Layer();
                render.Capture(new AnchorRenderScope.Frame { state = state, crop = new Rect(0, 0, 1920, 1080) }, output, null);
            }
            BindingMap[] Rows() => scroll.content.GetComponentsInChildren<BindingMap>()
                .Where(row => row.transform.parent == scroll.content).ToArray();
            void Sample()
            {
                var next = new Dictionary<string, (BindingMap, Sprite)>();
                int above = 0;
                foreach (var row in Rows())
                {
                    var rect = (RectTransform)row.transform;
                    var image = row.Require<Image>("portrait");
                    float distance = (-rect.anchoredPosition.y - focus.FocusLine) / scroll.scrollSensitivity - focus.Nearest;
                    if (distance < -.5f) above++;
                    if (distance < -1.1f || distance > 3.1f) continue;
                    if (cards.TryGetValue(row.name, out var old))
                    {
                        checkedFaces++;
                        if (old.row != row) swapped++;
                        if (!image.isActiveAndEnabled || image.sprite != old.face) dropped++;
                    }
                    if (image.isActiveAndEnabled && image.sprite) next.Add(row.name, (row, image.sprite));
                }
                cards = next;
                samples++;
                maxAbove = Mathf.Max(maxAbove, above);
            }
            yield return null;
            yield return null;
            Canvas.ForceUpdateCanvases();
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            focus.OnBeginDrag(pointer);
            // Check before the Canvas pass can repair a transient null from an unnecessary rebind.
            if (fromEnd) Assert.That(focus.Nearest, Is.EqualTo(items.Length - 1));
            var ticks = fromEnd ? Enumerable.Range((items.Length - 11) * 4, 41).Reverse()
                : Enumerable.Range(0, 41).Concat(Enumerable.Range(0, 40).Reverse()).Concat(Enumerable.Range(1, 17));
            foreach (int tick in ticks)
            {
                scroll.content.anchoredPosition = Vector2.up * (tick * .25f * scroll.scrollSensitivity);
                scroll.onValueChanged.Invoke(scroll.normalizedPosition);
                Sample();
                if (tick == 16 || tick == 20) Capture("Step" + tick);
                yield return null;
            }
            focus.OnEndDrag(pointer);
            scroll.velocity = Vector2.up * (scroll.scrollSensitivity * 6f);
            for (int i = 0; i < 12; i++)
            {
                yield return null;
                Sample();
            }
            scroll.StopMovement();
            yield return new WaitForSecondsRealtime(.55f);
            Sample();
            Capture(fromEnd ? "EndSettled" : "Settled");
            TestContext.WriteLine($"Samples {samples}, comparisons {checkedFaces}, rebound {swapped}, lost {dropped}, above {maxAbove}");
            Assert.That(checkedFaces, Is.GreaterThan(100));
            Assert.That(maxAbove, Is.EqualTo(2), "Third preceding card leaked into the viewport.");
            Assert.That(Rows().Count(row => row.Require<Image>("selection").enabled), Is.EqualTo(1));
            map.Require<GameButton>("expand").onClick.Invoke();
            yield return null;
            Assert.That(Rows().Length, Is.GreaterThan(12));
            if (fromEnd)
            {
                float pitch = (float)typeof(HeroInventoryBinder).GetProperty("GridRowHeight", instance).GetValue(binder);
                scroll.content.anchoredPosition = Vector2.up * (pitch * 1.8f);
                scroll.onValueChanged.Invoke(scroll.normalizedPosition);
                yield return null;
                Canvas.ForceUpdateCanvases();
                var grid = Rows().ToDictionary(row => row.name, row => row);
                scroll.content.anchoredPosition = Vector2.up * (pitch * 2.2f);
                scroll.onValueChanged.Invoke(scroll.normalizedPosition);
                var overlap = Rows().Where(row => grid.ContainsKey(row.name)).ToArray();
                Assert.That(overlap.Length, Is.GreaterThan(12));
                Assert.That(overlap.Any(row => row.TryGetComponent<CanvasGroup>(out var group) &&
                    (group.alpha != 1f || !group.blocksRaycasts)), Is.False);
                Assert.That(overlap.Count(row => row != grid[row.name]), Is.Zero, "Expanded grid moved existing instances.");
            }
            Assert.That(swapped, Is.Zero, "Unchanged instances moved to another card during scrolling.");
            Assert.That(dropped, Is.Zero, "A visible portrait was cleared or replaced.");
            map.Require<GameButton>("expand").onClick.Invoke();
            yield return null;
            Assert.That(Rows().Count(row => row.Require<Image>("selection").enabled), Is.EqualTo(1));
        }
    }
}
#endif
