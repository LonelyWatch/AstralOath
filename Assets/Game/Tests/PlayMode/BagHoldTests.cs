#if UNITY_EDITOR
using System;
using System.Collections;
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
    public sealed class BagHoldTests
    {
        /// <summary>在背包实装中验证长按、滑动、刷新、整理多选与取消出售。无参数，返回 IEnumerator 供 PlayMode 逐帧运行。</summary>
        [UnityTest, Timeout(60000)]
        public IEnumerator HoldInspectsWithoutSelectingOrStealingScroll()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            using var scope = new BindingScope(default);
            using var api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"),
                _ => throw new InvalidOperationException("长按查看不应请求服务器"), scope.Token);
            const string home = "Assets/Game/Modules/Home/";
            var root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(home + "Res/Prefab/HeroInventory.prefab"),
                render.Root.transform, false);
            var view = new HeroInventory();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(UIBaseView).GetMethod("Attach", flags).Invoke(view, new object[] { root });
            var binder = new HeroInventoryBinder(view, Assets.LoadAssetAtPath<HomeHeroArt>(home + "Configs/HomeHeroArt.asset"),
                Art.Open(scope), SummonClarityTests.Chinese(), _ => throw new InvalidOperationException("意外请求英雄"),
                () => Task.CompletedTask, equipmentApi: api);
            var hero = new HeroInventoryItem { instanceId = "BagHero", templateId = "c1001", level = 1, stars = 3 };
            var pieces = new (string slot, string stat, int value, string set)[]
            {
                ("weapon", "attack", 100, "speed"), ("necklace", "critDamageBp", 1300, "critical"),
                ("helmet", "health", 540, "critical"), ("ring", "healthPct", 1200, "speed"),
                ("armor", "defense", 60, "speed"), ("boots", "speed", 4, "critical")
            };
            var items = Enumerable.Range(0, 48).Select(i =>
            {
                var (slot, stat, value, set) = pieces[i % pieces.Length];
                return new EquipmentInventoryItem
                {
                    instanceId = $"Hold{i:D2}", templateId = $"dungeon_85_epic_{slot}_{set}", itemLevel = 85,
                    slot = slot, grade = "epic", setId = set, saleGold = 25525, salePowder = 5,
                    salePowderKind = slot == "necklace" || slot == "ring" ? "ma_est1j" : "ma_est1e",
                    mainStat = new EquipmentStatValue { kind = stat, value = value },
                    substats = new[]
                    {
                        new EquipmentStatValue { kind = "effectivenessBp", value = 500 },
                        new EquipmentStatValue { kind = "resistanceBp", value = 700 },
                        new EquipmentStatValue { kind = "critChanceBp", value = 400 },
                        new EquipmentStatValue { kind = "defensePct", value = 500 }
                    }
                };
            }).ToArray();
            var load = binder.OpenAsync(false, scope,
                new HeroInventorySnapshot { heroes = new[] { hero }, used = 1, capacity = 1000 }, null,
                new EquipmentInventorySnapshot { version = 1, used = items.Length, capacity = 500, items = items,
                    materials = new EquipmentEnhancementBalances { gold = 6789 } });
            while (!load.IsCompleted) yield return null;
            load.GetAwaiter().GetResult();
            var page = root.GetComponent<BindingMap>();
            var browser = page.Require<BindingMap>("gearBrowser");
            var bag = browser.Require<BindingMap>("bagPane");
            string folder = Environment.GetEnvironmentVariable("ASTRAL_BAG_HOLD_QA");

            // 保存完整背包实拍。state 为截图名称，返回 void，未指定目录时仅执行断言。
            void Capture(string state)
            {
                if (string.IsNullOrEmpty(folder)) return;
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame { state = state,
                    crop = new Rect(0, 0, render.Resolution.x, render.Resolution.y) }, folder, null);
            }

            page.Require<GameButton>("tabEquipment").onClick.Invoke();
            yield return null;
            yield return null;
            var content = bag.Require<ScrollRect>("items").content;
            var cells = content.GetComponentsInChildren<BindingMap>()
                .Where(map => map.transform.parent == content).Select(map => map.Require<GameButton>("select")).ToArray();
            Assert.That(cells.Length, Is.GreaterThan(2));
            var equipment = typeof(HeroInventoryBinder).GetField("equipment", flags).GetValue(binder);
            var selected = equipment.GetType().GetField("selected", flags);
            var original = selected.GetValue(equipment);
            // 单件装备页淡出后会保留透明的 CanvasGroup，克隆预览必须恢复可见且不更改原页。
            var worn = browser.Require<BindingMap>("singleSlot").Require<GameObject>("popup");
            if (!worn.TryGetComponent<CanvasGroup>(out var faded)) faded = worn.AddComponent<CanvasGroup>();
            faded.alpha = 0;
            var pointer = new PointerEventData(EventSystem.current) { pointerId = 7, eligibleForClick = true };
            var right = cells.OrderByDescending(b => b.transform.position.x).First();
            BindingMap tip = null;
            foreach (var button in new[] { cells[0], right })
            {
                var origin = (RectTransform)button.transform;
                var cell = render.Corners(origin);
                pointer.position = (cell[0] + cell[2]) * .5f;
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                yield return new WaitForSecondsRealtime(.32f);
                yield return null;
                var popup = browser.transform.Find(NodeLabel.Format("BagHoldPreview"));
                Assert.That(popup && popup.gameObject.activeInHierarchy, Is.True, "按住装备应在列表外显示通用详情");
                var map = popup.GetComponent<BindingMap>();
                if (tip) Assert.That(map, Is.SameAs(tip));
                tip = map;
                var column = map.Require<BindingMap>("popupItem");
                var body = render.Corners((RectTransform)column.transform.parent);
                Assert.That(button == right ? body[2].x < cell[0].x : body[0].x > cell[2].x, Is.True);
                Assert.That(body[0].y, Is.GreaterThanOrEqualTo(0));
                Assert.That(body[2].y, Is.LessThanOrEqualTo(render.Resolution.y));
                Assert.That(map.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
                Assert.That(map.Require<GameObject>("popup").GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                Assert.That(faded.alpha, Is.Zero);
                Assert.That(map.Require<GameButton>("dismiss").gameObject.activeInHierarchy, Is.False);
                Assert.That(map.Require<GameButton>("change").gameObject.activeInHierarchy, Is.False);
                Assert.That(column.Require<BindingMap>("main").Require<GameText>("value").text,
                    Is.EqualTo(button.GetComponent<BindingMap>().Require<GameText>("stat").text));
                Capture(button == right ? "HoldLeft" : "HoldRight");
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                Assert.That(map.gameObject.activeSelf, Is.False);
                Assert.That(selected.GetValue(equipment), Is.SameAs(original));
            }
            ExecuteEvents.Execute(right.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            pointer.position += Vector2.up * 120;
            yield return new WaitForSecondsRealtime(.32f);
            Assert.That(tip.gameObject.activeSelf, Is.False);
            ExecuteEvents.Execute(right.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(right.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            Assert.That(selected.GetValue(equipment), Is.SameAs(original));
            ExecuteEvents.Execute(right.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(right.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(right.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            Assert.That(selected.GetValue(equipment), Is.Not.SameAs(original), "短按仍选择装备");
            ExecuteEvents.Execute(right.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            yield return new WaitForSecondsRealtime(.32f);
            Assert.That(tip.gameObject.activeSelf, Is.True);
            bag.Require<GameButton>("filter_helmet").onClick.Invoke();
            Assert.That(!tip || !tip.gameObject.activeSelf, Is.True, "换页应立即关闭只读详情");
            bag.Require<GameButton>("filter_all").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Capture("BagIdle");
            var review = bag.Require<GameButton>("review");
            review.onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Capture("BagOrganize");

            // 查询可见整理按钮。name 为节点名，返回对应的 GameButton。
            GameButton Tool(string name) => browser.GetComponentsInChildren<GameButton>()
                .Single(button => button.name == NodeLabel.Format(name));

            // 逐次查找以容许整理时复用或重建格子。index 是快照序号，返回装备格操作按钮。
            GameButton Cell(int index) => content.GetComponentsInChildren<BindingMap>()
                .Single(map => map.transform.parent == content && map.name == NodeLabel.Format(items[index].instanceId))
                .Require<GameButton>("select");

            // 同时核对计数和实际勾选遮罩。count 是期望件数，返回 void。
            void AssertChecked(int count)
            {
                var label = browser.GetComponentsInChildren<GameText>()
                    .Single(text => text.name == NodeLabel.Format("BagSaleCount"));
                Assert.That(label.text.Replace(" ", ""), Is.EqualTo($"[{count}]"));
                Assert.That(content.GetComponentsInChildren<Transform>().Count(t => t.name == NodeLabel.Format("BagChecked")),
                    Is.EqualTo(count));
            }

            AssertChecked(0);
            Assert.That(Tool("BagSell").IsInteractable(), Is.False);
            Cell(0).onClick.Invoke();
            Cell(1).onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            AssertChecked(2);
            Capture("BagTwo");
            var held = Cell(2);
            ExecuteEvents.Execute(held.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(tip.gameObject.activeInHierarchy, Is.True);
            Capture("BagOrganizeHold");
            ExecuteEvents.Execute(held.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(held.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            AssertChecked(2);
            Assert.That(Tool("BagSell").IsInteractable(), Is.True);
            Cell(2).onClick.Invoke();
            Cell(3).onClick.Invoke();
            AssertChecked(4);
            yield return null;
            Capture("BagFour");
            Tool("BagSell").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            var dialog = browser.Require<GameObject>("dialog");
            Assert.That(dialog.activeInHierarchy, Is.True);
            Capture("BagQuote");
            var prompt = dialog.GetComponentInChildren<BannerTextLayout>().GetComponent<BindingMap>();
            var labels = prompt.GetComponentsInChildren<GameText>().Select(text => text.text).ToArray();
            Assert.That(labels, Does.Contain("102,100"));
            Assert.That(labels.Count(t => t == "10"), Is.EqualTo(2), "装备和饰品粉末分开汇总");
            var rewards = prompt.GetComponentsInChildren<BindingMap>().Single(map => map.name.StartsWith(page.Require<BindingMap>("artifactSaleRewards").name));
            var gold = rewards.Require<GameButton>("gold");
            pointer.position = gold.transform.position;
            ExecuteEvents.Execute(gold.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            yield return new WaitForSecondsRealtime(.48f);
            Capture("BagProceeds");
            var owned = rewards.Require<BindingMap>("tooltip").Require<GameText>("tooltipOwned");
            Assert.That(owned.gameObject.activeInHierarchy, Is.True);
            Assert.That(owned.text.Replace(",", ""), Does.Contain("6789"));
            ExecuteEvents.Execute(gold.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            prompt.Require<GameButton>("cancel").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(dialog.activeSelf, Is.False);
            AssertChecked(4);
            Cell(0).onClick.Invoke();
            AssertChecked(3);
            Tool("BagReset").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            AssertChecked(0);
            Assert.That(Tool("BagSell").IsInteractable(), Is.False);
            review.onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(browser.GetComponentsInChildren<GameButton>().Any(b => b.name == NodeLabel.Format("BagSell")), Is.False);
        }
    }
}
#endif
