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
using Assets = global::AstralOath.Editor.NameAssetDb;
using Art = global::AstralOath.Editor.TestCharacterArt;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class BagToolsTests
    {
        [UnityTest, Timeout(60000)]
        public IEnumerator EquipmentToolbarUsesScoreAndRetainsTheFilteredInventory()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            var events = EventSystem.current ? EventSystem.current : render.Root.AddComponent<EventSystem>();
            var raycaster = render.Root.AddComponent<GraphicRaycaster>();
            using var scope = new BindingScope(default);
            using var api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"),
                _ => throw new InvalidOperationException("Unexpected equipment request"), scope.Token);
            const string home = "Assets/Game/Modules/Home/";
            var root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(home + "Res/Prefab/HeroInventory.prefab"),
                render.Root.transform, false);
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(view, new object[] { root });
            var binder = new HeroInventoryBinder(view, Assets.LoadAssetAtPath<HomeHeroArt>(home + "Configs/HomeHeroArt.asset"),
                Art.Open(scope), SummonClarityTests.Chinese(), _ => throw new InvalidOperationException("Unexpected hero request"),
                () => Task.CompletedTask, equipmentApi: api);
            var hero = new HeroInventoryItem { instanceId = "Hero", templateId = "c1001", level = 1, stars = 3 };
            var items = new[]
            {
                Item("HighestLevel", 85, "normal", 100),
                Item("HighestScore", 70, "heroic", 84, new EquipmentStatValue { kind = "speed", value = 4 },
                    new EquipmentStatValue { kind = "healthPct", value = 600 },
                    new EquipmentStatValue { kind = "critChanceBp", value = 400 }),
                Item("LowestLevel", 44, "good", 63, new EquipmentStatValue { kind = "speed", value = 2 })
            };
            var loading = binder.OpenAsync(false, scope,
                new HeroInventorySnapshot { used = 1, capacity = 1000, heroes = new[] { hero } }, null,
                new EquipmentInventorySnapshot { version = 1, used = items.Length, capacity = 500, items = items,
                    materials = new EquipmentEnhancementBalances() });
            while (!loading.IsCompleted) yield return null;
            loading.GetAwaiter().GetResult();
            var page = root.GetComponent<BindingMap>();
            var pane = page.Require<BindingMap>("gearBrowser").Require<BindingMap>("bagPane");
            var sort = pane.Require<GameButton>("sort");
            var manage = pane.Require<GameButton>("review");
            var cleanup = pane.Require<GameButton>("cleanup");
            var capacity = pane.Require<GameText>("capacity");
            var content = pane.Require<ScrollRect>("items").content;
            page.Require<GameButton>("tabEquipment").onClick.Invoke();
            yield return null;
            yield return null;
            Canvas.ForceUpdateCanvases();

            var first = content.GetChild(0).GetComponent<BindingMap>();
            var glow = render.Corners(first.Require<Image>("highlight").rectTransform);
            var viewport = render.Corners(pane.Require<ScrollRect>("items").viewport);
            Assert.That(glow[0].x, Is.GreaterThanOrEqualTo(viewport[0].x), "Left glow clipped");
            Assert.That(glow[2].y, Is.LessThanOrEqualTo(viewport[2].y), "Top glow clipped");
            Assert.That(first.Require<GameText>("stat").font, Is.SameAs(capacity.font));

            void CheckHits(RectTransform rect, GameButton expected, bool click = false)
            {
                var box = render.Corners(rect);
                var center = (box[0] + box[2]) * .5f;
                foreach (var x in new[] { box[0].x + 1f, box[2].x - 1f, center.x })
                {
                    var point = new Vector2(x, center.y);
                    var pointer = new PointerEventData(events) { position = point, button = PointerEventData.InputButton.Left };
                    var hits = new List<RaycastResult>();
                    raycaster.Raycast(pointer, hits);
                    foreach (var hit in hits)
                    {
                        var button = hit.gameObject.GetComponentInParent<GameButton>();
                        if (button == cleanup || button == sort || button == manage)
                            Assert.That(button, Is.SameAs(expected), $"Overlapping toolbar hit at {point} on {rect.name}.");
                    }
                    if (!expected || x != center.x) continue;
                    Assert.That(hits, Is.Not.Empty, rect.name);
                    Assert.That(hits[0].gameObject.GetComponentInParent<GameButton>(), Is.SameAs(expected), rect.name);
                    if (click) ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
                }
            }

            void Click(GameButton button) => CheckHits((RectTransform)button.transform, button, true);

            void ExpectOrder(string key, params string[] ordered)
            {
                Assert.That(pane.Require<GameText>("sortLabel").text, Is.EqualTo(key));
                var rows = content.Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => t.name);
                CollectionAssert.AreEqual(ordered.Select(id => NodeLabel.Format(id)), rows);
                Assert.That(capacity.text, Is.EqualTo("3/500"), "Capacity counts all owned pieces, even in a filtered view.");
            }
            ExpectOrder("装备分数", "HighestScore", "LowestLevel", "HighestLevel");
            Assert.That(manage.GetComponent<BindingMap>().Require<GameText>("label").text, Is.EqualTo("管理"));
            var left = render.Corners((RectTransform)sort.transform);
            var middle = render.Corners((RectTransform)capacity.transform.parent);
            var right = render.Corners((RectTransform)manage.transform);
            var broom = render.Corners((RectTransform)cleanup.transform);
            Assert.That(broom[2].x, Is.LessThanOrEqualTo(left[0].x + .01f));
            Assert.That(left[2].x, Is.LessThanOrEqualTo(middle[0].x + .01f));
            Assert.That(middle[2].x, Is.LessThanOrEqualTo(right[0].x + .01f));
            foreach (var box in new[] { left, middle, right })
            {
                Assert.That(1200 - (box[0].y + box[2].y) / 2, Is.EqualTo(178).Within(4));
                // The plate's transparent border adds about four pixels above and below the 67px visible area.
                Assert.That(box[2].y - box[0].y, Is.EqualTo(77).Within(1));
            }
            CheckHits((RectTransform)capacity.transform.parent, null);
            Click(sort);
            yield return null;
            ExpectOrder("装备等级 ↓", "HighestLevel", "HighestScore", "LowestLevel");
            Click(sort);
            yield return null;
            ExpectOrder("装备等级 ↑", "LowestLevel", "HighestScore", "HighestLevel");
            Click(sort);
            yield return null;
            ExpectOrder("装备分数", "HighestScore", "LowestLevel", "HighestLevel");
            pane.Require<GameButton>("filter_ring").onClick.Invoke();
            yield return null;
            ExpectOrder("装备分数");
            var review = page.Require<BindingMap>("gearReview");
            foreach (var entry in new[] { manage, cleanup })
            {
                Assert.That(review.gameObject.activeInHierarchy, Is.False);
                Click(entry);
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(review.gameObject.activeInHierarchy, Is.True, entry.name);
                Assert.That(review.Require<GameText>("empty").gameObject.activeInHierarchy, Is.True);
                review.Require<GameButton>("close").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(review.gameObject.activeInHierarchy, Is.False);
                ExpectOrder("装备分数");
            }
        }

        private static EquipmentInventoryItem Item(string id, int level, string grade, int attack, params EquipmentStatValue[] substats) =>
            new EquipmentInventoryItem
            {
                instanceId = id, templateId = $"dungeon_{level}_{grade}_weapon_speed", setId = "speed",
                itemLevel = level, grade = grade, slot = "weapon", substats = substats,
                mainStat = new EquipmentStatValue { kind = "attack", value = attack }
            };
    }
}
#endif
