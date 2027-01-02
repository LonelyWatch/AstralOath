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
        // 验证切页后缓存和回包都不播放位移动画。无参数，返回 IEnumerator 驱动真实预制体切页。
        [UnityTest, Timeout(30000)]
        public IEnumerator ArtifactRefreshDoesNotReplayTheEntranceOnReceipt()
        {
            using var render = new AnchorRenderScope(new Vector2Int(1920,1080));
            using var scope = new BindingScope(default);
            using var api = new ArtifactInventoryApi(new Uri("http://127.0.0.1:1/"),
                _ => throw new InvalidOperationException("Unexpected artifact request"),scope.Token);
            const string home = "Assets/Game/Modules/Home/";
            var root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(home+"Res/Prefab/HeroInventory.prefab"), render.Root.transform,false);
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(view,new object[]{root});
            var pending = new TaskCompletionSource<ArtifactInventorySnapshot>();
            var binder = new HeroInventoryBinder(view,Assets.LoadAssetAtPath<HomeHeroArt>(home+"Configs/HomeHeroArt.asset"),
                Art.Open(scope),SummonClarityTests.Chinese(),_ => throw new InvalidOperationException("Unexpected hero request"),
                () => Task.CompletedTask, Assets.LoadAssetAtPath<ArtifactArtCatalog>(home+"Configs/ArtifactArtCatalog.asset"),api,_=>pending.Task);
            var cached = new ArtifactInventorySnapshot{capacity=400,artifacts=Array.Empty<ArtifactInventoryItem>(),materials=new ArtifactInventoryMaterials()};
            var open = binder.OpenAsync(false,scope,new HeroInventorySnapshot{capacity=1000,heroes=Array.Empty<HeroInventoryItem>()},cached);
            while (!open.IsCompleted) yield return null;
            open.GetAwaiter().GetResult();
            var page = root.GetComponent<BindingMap>();
            page.Require<GameButton>("tabArtifacts").onClick.Invoke();
            var viewport = page.Require<ScrollRect>("artifactItems").viewport;
            Assert.That(!viewport.TryGetComponent(out CanvasGroup group) || group.blocksRaycasts && group.alpha == 1f,
                "切页当帧应可交互，不进行平移淡入。");
            var settled = viewport.anchoredPosition;
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(viewport.anchoredPosition, Is.EqualTo(settled));
            pending.SetResult(cached);
            yield return null;
            Assert.That(viewport.anchoredPosition, Is.EqualTo(settled),"回包不应将已显示的列表拉回左侧");
        }

        // 模拟背包首次布局反复写入视口原点及快速重开。无参数，返回 IEnumerator 验证同帧位置与逐帧收尾。
        [UnityTest, Timeout(10000)]
        public IEnumerator BagEntranceSurvivesRepeatedLayoutInOneFrame()
        {
            using var render = new AnchorRenderScope(new Vector2Int(1920,1080));
            using var owner = new BindingScope(default);
            var viewport = new GameObject(NodeLabel.Format("Bag test list"), typeof(RectTransform), typeof(CanvasGroup));
            var rect = (RectTransform)viewport.transform;
            rect.SetParent(render.Root.transform, false);
            var group = viewport.GetComponent<CanvasGroup>();
            var entrance = new ListEntrance(owner);
            var origin = new Vector2(35,6);
            rect.anchoredPosition = origin;
            for (int i=0;i<3;i++)
            {
                entrance.Play(rect, Vector2.left*100, .18f, .45f);
                Assert.That(rect.anchoredPosition, Is.EqualTo(origin+Vector2.left*100));
                rect.anchoredPosition = origin;
                Canvas.ForceUpdateCanvases();
                Assert.That(rect.anchoredPosition, Is.EqualTo(origin+Vector2.left*100), "重排不能提前露出终点");
                yield return null;
            }
            // BatchMode 下 90 帧可能只花 30ms，按实际时长约束进场，仍逐帧断言。
            double deadline = Time.realtimeSinceStartupAsDouble + 1;
            while (!group.blocksRaycasts && Time.realtimeSinceStartupAsDouble < deadline)
            {
                float previous = rect.anchoredPosition.x;
                float alpha = group.alpha;
                yield return null;
                Assert.That(rect.anchoredPosition.x - previous, Is.InRange(-.001f,30f));
                Assert.That(group.alpha, Is.GreaterThanOrEqualTo(alpha-.001f));
            }
            Assert.That(rect.anchoredPosition, Is.EqualTo(origin));
            Assert.That(group.blocksRaycasts, Is.True);
            entrance.Play(rect, Vector2.left*100, .18f);
            owner.Dispose();
            Canvas.ForceUpdateCanvases();
            Assert.That(rect.anchoredPosition, Is.EqualTo(origin));
        }

        // 无参数，返回 IEnumerator。用完整背包入口核验排序、部位选择、整理条件框的命中和键盘录入。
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
            Click(manage);
            yield return null;
            Assert.That(manage.GetComponent<BindingMap>().Require<GameText>("label").text, Is.EqualTo("取消"));
            Assert.That(pane.Require<GameButton>("filter_ring").gameObject.activeInHierarchy, Is.False);
            var tools = pane.transform.Find(NodeLabel.Format("BagSaleTools")).GetComponent<BindingMap>();
            Click(tools.Require<GameButton>("settings"));
            yield return null;
            var rules = tools.Require<RectTransform>("rules");
            var inputs = rules.GetComponentsInChildren<TMPro.TMP_InputField>();
            Assert.That(inputs.Length, Is.EqualTo(3));
            foreach (var input in inputs)
            {
                var corners = render.Corners((RectTransform)input.transform);
                var pointer = new PointerEventData(events) { position = (corners[0] + corners[2]) * .5f };
                var hits = new List<RaycastResult>();
                raycaster.Raycast(pointer, hits);
                Assert.That(hits, Is.Not.Empty, input.name);
                Assert.That(hits[0].gameObject.GetComponentInParent<TMPro.TMP_InputField>(), Is.SameAs(input));
                pointer.pointerPressRaycast = hits[0];
                ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerDownHandler);
                ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
                yield return null;
                Assert.That(input.isFocused, Is.True, input.name);
                foreach (char ch in "-7a.5") input.ProcessEvent(new Event { type = EventType.KeyDown, character = ch });
                Assert.That(input.text, Is.EqualTo("75"), input.name);
            }
            events.SetSelectedGameObject(null);
            Click(rules.Find("ClearLimits").GetComponent<GameButton>());
            Assert.That(inputs.All(input => input.text.Length == 0), Is.True);
            tools.Require<GameButton>("dismiss").onClick.Invoke();
            yield return null;
            Click(manage);
            yield return null;
            Assert.That(pane.Require<GameButton>("filter_ring").gameObject.activeInHierarchy, Is.True);
            Assert.That(review.gameObject.activeInHierarchy, Is.False);
            Click(cleanup);
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(review.gameObject.activeInHierarchy, Is.True, cleanup.name);
            Assert.That(review.Require<GameText>("empty").gameObject.activeInHierarchy, Is.True);
            review.Require<GameButton>("close").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(review.gameObject.activeInHierarchy, Is.False);
            ExpectOrder("装备分数");
        }

        // 无参数，返回 IEnumerator。用管理页允许的最长名称和说明核对装备详情，切回短文后不得残留滚动和点击阻挡。
        [UnityTest, Timeout(30000)]
        public IEnumerator MailGearLongDescriptionScrollsWithoutChangingTheNextPreview()
        {
            using var render = new AnchorRenderScope(new Vector2Int(1920, 1080));
            const string home = "Assets/Game/Modules/Home/";
            var inventory = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(home + "Res/Prefab/HeroInventory.prefab"),
                render.Root.transform, false);
            var browser = inventory.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var preview = Object.Instantiate(browser.Require<BindingMap>("singleSlot"), render.Root.transform, false);
            var cards = Assets.LoadAssetAtPath<HomeHeroArt>(home + "Configs/HomeHeroArt.asset").gearCards;
            var locale = SummonClarityTests.Chinese();
            var mail = Item("Gift",85,"epic",103);
            var title = new string('星',40);
            var body = string.Concat(Enumerable.Repeat("这是一件赛季纪念装备。",21)) + "专门用于测试详情。";
            JsonUtility.FromJsonOverwrite("{\"templateId\":\"mail_0123456789abcdef0123456789abcdef\",\"displayName\":\"" +
                title + "\",\"displayDescription\":\"" + body + "\"}",mail);
            SingleSlotEquipmentBinder.ShowPreview(preview, browser, locale, mail, cards);
            yield return null;
            var column = preview.Require<BindingMap>("popupItem");
            var name = column.Require<GameText>("name");
            var description = column.Require<GameText>("description");
            name.ForceMeshUpdate(true);
            description.ForceMeshUpdate(true);
            Assert.That(name.text, Is.EqualTo(title));
            Assert.That(name.isTextTruncated, Is.False);
            Assert.That(description.text, Is.EqualTo(body));
            var scroll = description.GetComponentInParent<ScrollRect>(true);
            Assert.That(scroll, Is.Not.Null);
            Assert.That(scroll.enabled && scroll.vertical && !scroll.horizontal, Is.True);
            Assert.That(description.raycastTarget, Is.True);
            Assert.That(description.isTextTruncated, Is.False);
            Assert.That(scroll.content.rect.height, Is.GreaterThan(scroll.viewport.rect.height));
            scroll.verticalNormalizedPosition = 0;
            Assert.That(scroll.content.anchoredPosition.y, Is.GreaterThan(0));
            SingleSlotEquipmentBinder.ShowPreview(preview, browser, locale, Item("Normal",85,"epic",103), cards);
            yield return null;
            Assert.That(scroll.enabled, Is.False);
            Assert.That(description.raycastTarget, Is.False);
            Assert.That(description.text, Is.Not.EqualTo(body));
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(0).Within(.01f));
        }

        // 无参数，返回 IEnumerator。加载背包和通用预览，核对普通、赛季及邮件装备的名称、说明和图片。
        [UnityTest, Timeout(60000)]
        public IEnumerator SelectedGearAndSharedPreviewUseConfiguredNameAndDescription()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            using var scope = new BindingScope(default);
            using var api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"),
                _ => throw new InvalidOperationException("Unexpected equipment request"), scope.Token);
            const string home = "Assets/Game/Modules/Home/";
            var root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(home + "Res/Prefab/HeroInventory.prefab"),
                render.Root.transform, false);
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(view, new object[] { root });
            var art = Assets.LoadAssetAtPath<HomeHeroArt>(home + "Configs/HomeHeroArt.asset");
            var locale = SummonClarityTests.Chinese();
            var binder = new HeroInventoryBinder(view, art, Art.Open(scope), locale,
                _ => throw new InvalidOperationException("Unexpected hero request"), () => Task.CompletedTask, equipmentApi: api);
            var hero = new HeroInventoryItem { instanceId = "Hero", templateId = "c1001", level = 1, stars = 3 };
            EquipmentInventoryItem Riposte(string slot, string stat, int value) => new EquipmentInventoryItem
            {
                instanceId = slot, templateId = $"dungeon_85_epic_{slot}_riposte", setId = "riposte",
                itemLevel = 85, grade = "epic", slot = slot,
                mainStat = new EquipmentStatValue { kind = stat, value = value },
                substats = new[]
                {
                    new EquipmentStatValue { kind = "healthPct", value = 600 },
                    new EquipmentStatValue { kind = "defensePct", value = 500 },
                    new EquipmentStatValue { kind = "critChanceBp", value = 400 },
                    new EquipmentStatValue { kind = "critDamageBp", value = 600 }
                }
            };
            var ring = Riposte("ring", "effectivenessBp", 1200);
            var boots = Riposte("boots", "speed", 8);
            var necklace = Riposte("necklace", "healthPct", 1200);
            necklace.itemLevel = 58;
            necklace.templateId = "dungeon_58_epic_necklace_riposte";
            var axe = Item("SeasonAxe", 88, "epic", 103,
                new EquipmentStatValue { kind = "attackPct", value = 800 },
                new EquipmentStatValue { kind = "critDamageBp", value = 700 },
                new EquipmentStatValue { kind = "critChanceBp", value = 500 },
                new EquipmentStatValue { kind = "speed", value = 5 });
            axe.templateId = "eah31w";
            var mail = Item("MailAxe", 85, "epic", 103, axe.substats);
            JsonUtility.FromJsonOverwrite(
                @"{""templateId"":""mail_0123456789abcdef0123456789abcdef"",""displayIcon"":""IconEqWeaponArena026"",""displayName"":""纪念战斧"",""displayDescription"":""为纪念赛季胜利而铸造。""}", mail);
            var items = new[] { boots, ring, necklace, axe, mail };
            var loading = binder.OpenAsync(false, scope,
                new HeroInventorySnapshot { used = 1, capacity = 1000, heroes = new[] { hero } }, null,
                new EquipmentInventorySnapshot { version = 1, used = items.Length, capacity = 500, items = items,
                    materials = new EquipmentEnhancementBalances() });
            while (!loading.IsCompleted) yield return null;
            loading.GetAwaiter().GetResult();
            var page = root.GetComponent<BindingMap>();
            var browser = page.Require<BindingMap>("gearBrowser");
            var pane = browser.Require<BindingMap>("bagPane");
            page.Require<GameButton>("tabEquipment").onClick.Invoke();
            yield return null;
            yield return null;

            var content = pane.Require<ScrollRect>("items").content;
            var preview = Object.Instantiate(browser.Require<BindingMap>("singleSlot"), render.Root.transform, false);
            foreach (var item in items)
            {
                var card = content.GetComponentsInChildren<BindingMap>()
                    .Single(map => map.transform.parent == content && map.name == NodeLabel.Format(item.instanceId));
                if (item == axe)
                {
                    Assert.That(card.Require<Image>("icon").sprite.name, Is.EqualTo("IconEqWeaponArena026"));
                    Assert.That(card.Require<GameText>("level").text, Is.EqualTo("88"));
                }
                card.Require<GameButton>("select").onClick.Invoke();
                yield return null;
                var name = pane.Require<GameText>("name").text;
                var description = pane.Require<GameText>("description").text;
                var key = item == axe ? "home.gear.item.eah31w." : item == ring ? "home.gear.item.ecp6r." :
                    item == necklace ? "home.gear.item.eco5n." : "home.gear.item.ecp6b.";
                var text = pane.Require<GameText>("description");
                text.ForceMeshUpdate();
                Assert.That(text.isTextTruncated, Is.False);
                Assert.That(text.textInfo.lineCount, Is.InRange(1, 3));
                if (item == mail) Assert.That(card.Require<Image>("icon").sprite, Is.SameAs(art.gearCards.TemplateIcon("eah31w")));
                Assert.That(name, Is.EqualTo(item == mail ? "纪念战斧" : locale.Resolve(key + "name")));
                Assert.That(description, Is.EqualTo(item == mail ? "为纪念赛季胜利而铸造。" : locale.Resolve(key + "description")));
                SingleSlotEquipmentBinder.ShowPreview(preview, browser, locale, item, art.gearCards);
                var column = preview.Require<BindingMap>("popupItem");
                Assert.That(column.Require<GameText>("name").text, Is.EqualTo(name));
                Assert.That(column.Require<GameText>("description").text, Is.EqualTo(description));
            }

            // Two event pieces can reuse artwork, level and stats without sharing copy.
            var custom = ScriptableObject.CreateInstance<GearCardArt>();
            try
            {
                var icon = art.gearCards.Icon(ring);
                var entries = new[] { "ecp6r", "eal1r" }.Select(id => new GearCardArt.Entry
                {
                    templateId = "sample_88_" + id, textId = id, grade = ring.grade,
                    setId = ring.setId, slot = ring.slot, level = 88, sprite = icon
                }).ToArray();
                custom.SetEntries(entries);
                custom.SetBadges(new[] { new GearCardArt.Badge { setId = ring.setId, sprite = art.gearCards.SetIcon(ring.setId) } });
                var grant = Riposte("ring", "effectivenessBp", 1200);
                grant.itemLevel = 88;
                foreach (var entry in entries)
                {
                    grant.templateId = entry.templateId;
                    SingleSlotEquipmentBinder.ShowPreview(preview, browser, locale, grant, custom);
                    var column = preview.Require<BindingMap>("popupItem");
                    var key = "home.gear.item." + entry.textId + ".";
                    Assert.That(column.Require<GameText>("name").text, Is.EqualTo(locale.Resolve(key + "name")));
                    Assert.That(column.Require<GameText>("description").text, Is.EqualTo(locale.Resolve(key + "description")));
                }
            }
            finally { Object.DestroyImmediate(custom); }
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
