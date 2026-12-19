#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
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

        [UnityTest, Timeout(60000)]
        public IEnumerator CrossingHalfStepSwapsWholeCardsWithoutFlashingNeighbors()
        {
            foreach (var size in new[] { new Vector2Int(2348,1320), new Vector2Int(1920,1080), new Vector2Int(1280,960), new Vector2Int(2560,1080) })
                yield return Exercise(false, compareFrames: true, viewportSize: size);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator SlowPortraitLoadsStayAheadOfScrollAndReversal() => Exercise(false, delaySprites: true);

        private sealed class DeferredSprites : IAssetService
        {
            internal bool Hold;
            internal readonly TaskCompletionSource<bool> Resume = new TaskCompletionSource<bool>();
            public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                if (Hold && typeof(T) == typeof(Sprite)) await Resume.Task;
                scope.Token.ThrowIfCancellationRequested();
                return Art.Read<T>(address);
            }
        }

        private static Color32[] CaptureStrip(AnchorRenderScope render, Rect crop, string state)
        {
            render.Layer();
            var output = Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(output))
                render.Capture(new AnchorRenderScope.Frame { state = state, crop = crop }, output, null);
            else render.Camera.Render();
            var previous = RenderTexture.active;
            var pixels = new Texture2D((int)crop.width, (int)crop.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = render.Target;
                pixels.ReadPixels(crop, 0, 0);
                return pixels.GetPixels32();
            }
            finally { RenderTexture.active = previous; Object.Destroy(pixels); }
        }

        private static IEnumerator Exercise(bool fromEnd, bool compareFrames = false, bool delaySprites = false, Vector2Int? viewportSize = null)
        {
            var size = viewportSize ?? new Vector2Int(1920, 1080);
            using var render = new AnchorRenderScope(size);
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
            var assets = new DeferredSprites();
            var uiArt = delaySprites ? CharacterUiArt.CreateAsync(assets, owner).GetAwaiter().GetResult() : Art.Open(owner);
            var binder = new HeroInventoryBinder(view, art, uiArt, SummonClarityTests.Chinese(),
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
                render.Capture(new AnchorRenderScope.Frame { state = state, crop = new Rect(0, 0, size.x, size.y) }, output, null);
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
            void Move(float index)
            {
                scroll.content.anchoredPosition = Vector2.up * (index * scroll.scrollSensitivity);
                scroll.onValueChanged.Invoke(scroll.normalizedPosition);
                Canvas.ForceUpdateCanvases();
            }
            if (compareFrames)
            {
                Move(4f);
                yield return null;
                var bounds = render.Crop(new[] { render.Corners(scroll.viewport) }, 0);
                var line = RectTransformUtility.WorldToScreenPoint(render.Camera,
                    scroll.viewport.TransformPoint(new Vector3(0, scroll.viewport.rect.yMax - focus.FocusLine))).y;
                var strip = new Rect(bounds.x, Mathf.Round(line) - 100, bounds.width, 200);
                Color32[] before = null;
                int changes = 0, outside = 0;
                bool clipped = false;
                float Slot(BindingMap row) =>
                    (-((RectTransform)row.transform).anchoredPosition.y - focus.FocusLine) / scroll.scrollSensitivity;
                foreach (float index in new[] { 4f, 4.25f, 4.49f, 4.4999f, 4.5001f, 4.51f, 4.75f, 5f, 4.51f, 4.49f, 4f })
                {
                    Move(index);
                    var rows = Rows();
                    var front = rows.OrderBy(row => row.transform.GetSiblingIndex()).Last();
                    Assert.That(Slot(front), Is.EqualTo(index < 4.5f ? 4f : 5f).Within(.001f), "Whole card in front at " + index);
                    foreach (var row in rows)
                    {
                        float units = Slot(row);
                        Assert.That(units, Is.EqualTo(Mathf.Round(units)).Within(.001f),
                            "Dragging must not displace a card vertically relative to its slot at " + index);
                        clipped |= row.TryGetComponent<RectMask2D>(out var mask) && mask.enabled && mask.padding != Vector4.zero;
                    }
                    if (index == 4.25f || index == 4.4999f || index == 4.5001f)
                        Capture("Moving" + Mathf.RoundToInt(index * 10000));
                    var rgb = CaptureStrip(render, strip, "HeroFocus" + Mathf.RoundToInt(index * 10000));
                    if (index == 4.4999f) before = rgb;
                    if (index != 4.5001f) continue;
                    Assert.That(before.Any(p => p.r > 100 && p.g > 100), Is.True, "No roster pixels captured.");
                    // Only the two card rectangles' intersection may change ownership.
                    var upper = render.Corners((RectTransform)rows.Single(row => Mathf.RoundToInt(Slot(row)) == 4).transform);
                    var lower = render.Corners((RectTransform)front.transform);
                    for (int i = 0; i < rgb.Length; i++)
                    {
                        if (Math.Abs(rgb[i].r - before[i].r) + Math.Abs(rgb[i].g - before[i].g)
                            + Math.Abs(rgb[i].b - before[i].b) <= 60) continue;
                        float y = strip.y + i / (int)strip.width;
                        if (y < upper[0].y - 1 || y > lower[1].y + 1) outside++;
                        else changes++;
                    }
                }
                TestContext.WriteLine($"Focus crossing changed {changes} overlap pixels and {outside} surrounding pixels.");
                Assert.False(clipped, "Dragging must not progressively cut either card at the overlap.");
                Assert.That(changes, Is.GreaterThan(before.Length / 50), "The lower card should cover the overlap in a single frame.");
                Assert.That(outside, Is.LessThan(before.Length / 50), "Cards outside the overlap must not flash.");
                foreach (var row in Rows())
                {
                    var shadow = row.Require<GameButton>("button").targetGraphic.GetComponent<Shadow>();
                    Assert.That(shadow.effectColor.a, Is.EqualTo(.4f).Within(.001f), "Resting shadow was not restored.");
                }
                yield break;
            }
            if (delaySprites)
            {
                Move(4f);
                yield return null;
                Canvas.ForceUpdateCanvases();
                var prior = Rows().OrderByDescending(row => ((RectTransform)row.transform).anchoredPosition.y).First();
                var face = prior.Require<Image>("portrait").sprite;
                Assert.That(face, Is.Not.Null);
                assets.Hold = true;
                try
                {
                    Move(5f);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    var viewport = render.Crop(new[] { render.Corners(scroll.viewport) }, 0);
                    var visible = Rows().Select(row => row.Require<Image>("portrait"))
                        .Where(portrait => render.Corners(portrait.rectTransform).Any(point => point.y > viewport.yMin + 4))
                        .ToArray();
                    int missing = visible.Count(portrait => !portrait.isActiveAndEnabled || !portrait.sprite);
                    Move(4f);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    var restored = Rows().OrderByDescending(row => ((RectTransform)row.transform).anchoredPosition.y)
                        .First().Require<Image>("portrait");
                    TestContext.WriteLine($"Newly visible blanks {missing}, returning face ready {restored.sprite == face}");
                    Assert.That(missing, Is.Zero, "The lower edge waited for a portrait after it was already visible.");
                    Assert.That(restored.sprite, Is.SameAs(face), "One step back reacquired a just-visible upper face.");
                }
                finally { assets.Resume.TrySetResult(true); }
                yield break;
            }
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
