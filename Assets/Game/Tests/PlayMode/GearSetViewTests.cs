#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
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
    public sealed class GearSetViewTests
    {
        const string Home = "Assets/Game/Modules/Home/";
        static readonly string[] Sets = ("attack health defense critical hit resistance speed destruction lifesteal counter unity immunity " +
            "rage revenge injury penetration protection torrent revenant riposte opener chase weak might").Split(' ');
        static HomeHeroArt ArtData => Assets.LoadAssetAtPath<HomeHeroArt>(Home + "Configs/HomeHeroArt.asset");
        static GameObject Inventory => Assets.LoadAssetAtPath<GameObject>(Home + "Res/Prefab/HeroInventory.prefab");
        static EquipmentInventoryItem Item(string id, string slot = "weapon", string wearer = null) => new EquipmentInventoryItem
        {
            instanceId = id + slot, templateId = $"dungeon_85_epic_{slot}_{id}",
            setId = id, slot = slot, grade = "epic", itemLevel = 85, equippedHeroId = wearer,
            mainStat = new EquipmentStatValue { kind = "attack", value = 100 },
            substats = Array.Empty<EquipmentStatValue>()
        };

        [Test]
        public void ForgeRosterAndRewardSetNamesMatchTheEquipmentDescription()
        {
            var locale = SummonClarityTests.Chinese();
            foreach (string id in Sets)
            {
                string name = SingleSlotEquipmentBinder.ResolveSetName(locale, id);
                Assert.That(name, Does.EndWith("套装"), id);
                Assert.That(locale.Resolve("arena.draft.filter.set." + id), Is.EqualTo(name), id);
                Assert.That(locale.Resolve("home.gear." + id + "Set"), Is.EqualTo(name), id);
                Assert.That(locale.Resolve("home.gear." + id + "SetEffect"), Does.EndWith("。"), id);
            }
        }

        [Test]
        public void ReadOnlyCatalogAndDropsUseTheSameScoreDividerAndShowOwnedProgress()
        {
            var browser = Inventory.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var preview = Object.Instantiate(browser.Require<BindingMap>("singleSlot"));
            var locale = SummonClarityTests.Chinese();
            var column = preview.Require<BindingMap>("popupItem");
            var item = Item("speed", "helmet");
            item.mainStat = new EquipmentStatValue {kind="health", value=553};
            item.substats = new[] {new EquipmentStatValue {kind="speed",value=5}};
            try
            {
                foreach (var id in new[] { "", "Reward", "" })
                {
                    item.instanceId = id;
                    SingleSlotEquipmentBinder.ShowPreview(preview, browser, locale, item, ArtData.gearCards);
                    var detail = column.Require<GameObject>("detail").transform;
                    var rule = detail.Find("ScoreRule");
                    Assert.That(rule, Is.Not.Null);
                    Assert.That(rule.gameObject.activeSelf, Is.True);
                    Assert.That(rule.GetComponent<Image>().raycastTarget, Is.False);
                    Assert.That(rule.GetComponent<Image>().type, Is.EqualTo(Image.Type.Sliced));
                    Assert.That(detail.Find("SetBand").gameObject.activeSelf, Is.False);
                    Assert.That(column.Require<GameText>("set").text.Contains("(0/4)"), Is.EqualTo(id.Length != 0));
                    Assert.That(detail.Cast<Transform>().Count(child => child.name == "SetEffect"), Is.EqualTo(1));
                    Assert.That(preview.Require<Image>("popupPlate").material.name, Is.EqualTo("ReferenceBackdrop"));
                }
            }
            finally { Object.DestroyImmediate(preview.gameObject); }
        }

        [Test]
        public void AwardedEquipmentShowsDistinctSetEmblemsAndTheActualPieceRequirement()
        {
            var browser = Inventory.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var preview = Object.Instantiate(browser.Require<BindingMap>("singleSlot"));
            var locale = SummonClarityTests.Chinese();
            var detail = preview.Require<BindingMap>("popupItem");
            var icons = new System.Collections.Generic.HashSet<Sprite>();
            try
            {
                foreach (string id in Sets)
                {
                    SingleSlotEquipmentBinder.ShowPreview(preview, browser, locale, Item(id), ArtData.gearCards);
                    var image = detail.Require<Image>("setIcon");
                    Assert.That(image.enabled && image.sprite && icons.Add(image.sprite), Is.True, id);
                    var card = detail.Require<BindingMap>("card");
                    Assert.That(card.Require<Image>("setIcon").sprite, Is.SameAs(image.sprite), id);
                    Assert.That(card.Require<Image>("icon").sprite, Is.Not.Null, id);
                    int required = id is "attack" or "speed" or "destruction" or "lifesteal" or "counter" or "rage"
                        or "revenge" or "injury" or "protection" or "revenant" or "riposte" or "opener" or "weak" ? 4 : 2;
                    Assert.That(detail.Require<GameText>("set").text, Does.Contain($"(0/{required})"), id);
                }
            }
            finally { Object.DestroyImmediate(preview.gameObject); }
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator ManagerRetainsChoicesAcrossSlotsUntilResetOrClose()
        {
            foreach (var size in new[]{new Vector2Int(2464,1200), new Vector2Int(1920,1080), new Vector2Int(1280,960)})
            {
                using var render = new AnchorRenderScope(size);
                using var scope = new BindingScope(default);
                using var api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"),
                    _ => throw new InvalidOperationException("Selection may not send a request."), scope.Token);
                var root = Object.Instantiate(Inventory, render.Root.transform, false);
                var view = new HeroInventory();
                typeof(UIBaseView).GetMethod("Attach", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(view, new object[] {root});
                using var artifactApi = new ArtifactInventoryApi(new Uri("http://127.0.0.1:1/"),
                    _ => throw new InvalidOperationException("Unexpected artifact request."), scope.Token);
                var catalog = Assets.LoadAssetAtPath<ArtifactArtCatalog>(Home + "Configs/ArtifactArtCatalog.asset");
                var hero = new HeroInventoryItem {instanceId = "Target", templateId = "c1001", level = 50, stars = 5};
                var binder = new HeroInventoryBinder(view, ArtData, Art.Open(scope), SummonClarityTests.Chinese(),
                    _ => throw new InvalidOperationException("Unexpected hero request"), () => Task.CompletedTask, artifactArt: catalog, artifactApi: artifactApi, equipmentApi: api);
                var slots = new[]{"weapon","helmet","armor","necklace","ring","boots"};
                var items = Sets.Select(set=>Item(set)).Concat(slots.Skip(1).Select(slot=>Item("speed",slot))).Append(Item("unity","helmet")).ToArray();
                items.First(item => item.instanceId == "speedweapon").enhancementSupported = true;
                foreach (var item in items)
                    item.substats = new[]{new EquipmentStatValue{kind="speed",value=4},
                        new EquipmentStatValue{kind="critChanceBp",value=500},new EquipmentStatValue{kind="defensePct",value=600},
                        new EquipmentStatValue{kind="healthPct",value=600}};
                var load = binder.OpenAsync(true,scope, new HeroInventorySnapshot {heroes=new[]{hero},used=1,capacity=500},
                    new ArtifactInventorySnapshot {artifacts=Array.Empty<ArtifactInventoryItem>(),capacity=400},
                    new EquipmentInventorySnapshot {version=9,used=items.Length,capacity=500,items=items,materials=new EquipmentEnhancementBalances()});
                while (!load.IsCompleted) yield return null;
                load.GetAwaiter().GetResult();
                var page = root.GetComponent<BindingMap>();
                var header = page.Require<RectTransform>("rosterHeaderComposition").Find("HeaderHero");
                var manager = page.Require<BindingMap>("gearBrowser");
                void Click(string key) => manager.Require<GameButton>(key).onClick.Invoke();
                BindingMap Card(string id)
                {
                    var content = manager.Require<ScrollRect>("items").content;
                    return content.GetComponentsInChildren<BindingMap>().Single(m=>m.transform.parent==content && m.name==NodeLabel.Format(id));
                }
                void Select(string id) => Card(id).Require<GameButton>("select").onClick.Invoke();
                bool Filled(string slot) => manager.Require<BindingMap>("managePreview_"+slot).Require<Image>("item").isActiveAndEnabled;
                void Shot(string state) => Capture(render,"Manager"+size.x+state);
                page.Require<GameButton>("gearManage").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.4f);
                Shot("Before");
                SlotCompareTests.CheckShade(render,(31,455,7,18,31),(742,717,11,33,63),(1261,245,15,43,94));
                var prompt = manager.Require<GameText>("managePrompt");
                Assert.That(prompt.richText && prompt.text.Contains("推荐装备"), Is.True);
                Select("speedweapon");
                yield return null;
                Shot("Preview");
                SlotCompareTests.CheckShade(render,(432,392,54,14,14),(490,1050,25,11,11));
                var pane = manager.Require<RectTransform>("manageComposition");
                var grid = manager.Require<ScrollRect>("items").content.GetComponent<GridLayoutGroup>();
                Assert.That(grid.cellSize.y + grid.spacing.y, Is.EqualTo(204.3f).Within(.6f));
                Assert.That(grid.cellSize.x + grid.spacing.x, Is.EqualTo(151.8f).Within(.6f));
                var clip = manager.Require<ScrollRect>("items").viewport;
                var last = (RectTransform)grid.transform.GetChild(20);
                var footer = (RectTransform)last.GetComponent<BindingMap>().Require<GameText>("stat").transform.parent;
                var lowerRight = footer.TransformPoint(new Vector2(footer.rect.xMax,footer.rect.yMin));
                Assert.That(clip.rect.Contains(clip.InverseTransformPoint(lowerRight)),Is.True,"Third row stat must fit inside the viewport.");
                Assert.That(pane.Find("CurrentlyWornLoadout/DualAttack").GetComponent<BindingMap>().Require<GameText>("value").text, Is.EqualTo("3.0%"));
                Assert.That(header.IsChildOf(pane), Is.True, "The wallet must stay above the equipment background.");
                Assert.That(header.GetComponent<BindingMap>().Require<GameButton>("help").gameObject.activeInHierarchy, Is.True);
                Assert.That(manager.Require<GameText>("manageSetEffect").fontSharedMaterial.IsKeywordEnabled("UNDERLAY_ON"), Is.True);
                Assert.That(manager.Require<BindingMap>("manageScore").Require<GameText>("value").fontSize, Is.GreaterThan(28));
                Assert.That(manager.Require<GameText>("wearer").color.r, Is.LessThan(.7f));
                Assert.That(manager.Require<Image>("manageDetailPlate").material.IsKeywordEnabled("REFERENCE_BLACK_LEVEL"),Is.False);
                foreach (string key in new[] {"attack","health","critChanceBp"})
                {
                    var delta = manager.Require<GameText>("manageDelta_"+key);
                    var mark = delta.transform.parent.Find("StatArrow"+Array.IndexOf(
                        new[]{"attack","defense","health","speed","critChanceBp"},key)).GetComponent<Image>();
                    Assert.That(mark.isActiveAndEnabled, Is.True,key);
                    Assert.That(mark.transform.position.y, Is.EqualTo(delta.transform.position.y).Within(1f),key);
                }
                var previewPower = pane.Find("ProposedPower").GetComponent<GameText>();
                Assert.That(previewPower.text, Does.Match("^[1-9][0-9,]*$"));
                Assert.That(pane.Find("EnhanceCandidate").GetComponent<GameButton>().IsInteractable(), Is.True);
                Click("apply");
                yield return new WaitForSecondsRealtime(.4f);
                Shot("Confirm");
                Assert.That(manager.Require<GameObject>("dialog").GetComponent<Image>().color.a, Is.EqualTo(.786f).Within(.005f));
                var quoteBefore = manager.Require<GameText>("manageQuoteBefore").rectTransform;
                var quoteAfter = manager.Require<GameText>("manageQuoteAfter").rectTransform;
                Assert.That(quoteAfter.anchoredPosition.x - quoteBefore.anchoredPosition.x,Is.EqualTo(432).Within(2));
                Assert.That(manager.Require<GameButton>("manageSort").transform.Find("SortSymbol").GetComponent<Image>().raycastTarget, Is.False);
                Assert.That(manager.Require<GameText>("manageQuoteAfter").text, Is.EqualTo(previewPower.text));
                Click("manageCancel");
                yield return new WaitForSecondsRealtime(.4f);
                Click("managePreviewSelect_helmet");
                yield return null;
                Shot("Tab");
                Assert.That(Filled("weapon"), Is.True, "Switching the active part discarded a pending weapon.");
                Assert.That(manager.Require<GameButton>("apply").interactable, Is.True);
                foreach (string slot in slots.Skip(1))
                {
                    Click("filter_"+slot);
                    Select("speed"+slot);
                    Assert.That(Filled(slot),Is.True,slot);
                }
                Assert.That(manager.Require<GameText>("manageSet").text,Does.Contain("6/4"));
                Click("filter_weapon");
                Click("manageSort");
                yield return null;
                Assert.That(slots.All(Filled),Is.True);
                Assert.That(Card("speedweapon").Require<Image>("highlight").enabled,Is.True);
                Shot("Full");
                Assert.That(pane.Find("RecommendGear").GetComponent<GameButton>().interactable,Is.False);
                Select("healthweapon");
                Assert.That(slots.All(Filled), Is.True);
                Assert.That(Card("speedweapon").Require<Image>("highlight").enabled,Is.False);
                Select("healthweapon");
                Assert.That(Filled("weapon"), Is.False);
                Assert.That(slots.Skip(1).All(Filled), Is.True);
                Click("manageReset");
                Assert.That(slots.Any(Filled), Is.False);
                Assert.That(manager.Require<GameButton>("apply").interactable, Is.False);
                Select("speedweapon");
                pane.Find("RecommendGear").GetComponent<GameButton>().onClick.Invoke();
                Assert.That(slots.All(Filled),Is.True);
                Assert.That(Card("speedweapon").Require<Image>("highlight").enabled,Is.True);
                Click("close");
                Assert.That(header.parent, Is.SameAs(page.Require<RectTransform>("rosterHeaderComposition")));
                items.First(item=>item.instanceId=="speedweapon").locked = true;
                page.Require<GameButton>("gearManage").onClick.Invoke();
                Assert.That(slots.Any(Filled), Is.False);
                Assert.That(items.All(item=>item.equippedHeroId==null),Is.True);
                Assert.That(Card("speedweapon").transform.Find("Protection").GetComponent<Image>().raycastTarget, Is.False);
                Select("unityweapon");
                Click("filter_helmet");
                Select("unityhelmet");
                Assert.That(pane.Find("ProposedLoadout/DualAttack").GetComponent<BindingMap>().Require<GameText>("value").text,Is.EqualTo("11.0%"));
            }
        }

        // render（AnchorRenderScope）、raycaster（GraphicRaycaster）和 events（EventSystem）定位真实命中物体。
        // expected（GameButton）是目标控件，point（Vector2?）默认取控件中心。返回 void，分发指针事件。
        private static void TapGear(AnchorRenderScope render, GraphicRaycaster raycaster, EventSystem events,
            GameButton expected, Vector2? point = null)
        {
            render.Layer();
            Canvas.ForceUpdateCanvases();
            var corners = render.Corners((RectTransform)expected.transform);
            var pointer = new PointerEventData(events) { position = point ?? (corners[0] + corners[2]) / 2f,
                button = PointerEventData.InputButton.Left };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            raycaster.Raycast(pointer, hits);
            Assert.That(hits, Is.Not.Empty, $"{expected.name} at {pointer.position}");
            var hit = hits[0].gameObject;
            Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit), Is.SameAs(expected.gameObject),
                $"{expected.name} at {pointer.position} hit {hit.name}");
            Assert.That(expected.IsInteractable(), Is.True, expected.name);
            ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.ExecuteHierarchy(hit, pointer, ExecuteEvents.pointerClickHandler);
        }

        private sealed class GearReply : HttpMessageHandler
        {
            internal int Calls;
            internal int Reads;
            internal string Updated;
            internal JObject Request;
            internal TaskCompletionSource<HttpResponseMessage> Pending;

            // 记录 request（HttpRequestMessage），token（CancellationToken）随窗口关闭而取消。
            // 返回 Task<HttpResponseMessage>，由测试控制回执时机，全程不访问网络。
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                if (request.Method == HttpMethod.Get)
                {
                    Reads++;
                    return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(Updated) };
                }
                Calls++;
                Request = JObject.Parse(await request.Content.ReadAsStringAsync());
                var pending = Pending = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var cancel = token.Register(() => pending.TrySetCanceled());
                return await pending.Task;
            }
        }

        // 英雄页一键配戴沿用管理页推荐，全部解除后能重新穿满六槽。无参数，返回 IEnumerator 驱动指针和模拟回执。
        [UnityTest, Timeout(60000)]
        public IEnumerator QuickGearActionsReuseThePreviewAndRefreshSlots()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2352, 1296));
            var events = EventSystem.current ? EventSystem.current : render.Root.AddComponent<EventSystem>();
            var raycaster = render.Root.AddComponent<GraphicRaycaster>();
            using var scope = new BindingScope(default);
            using var api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"), _ => Task.FromResult("offline"), scope.Token);
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            var reply = new GearReply();
            var http = typeof(EquipmentInventoryApi).GetField("http", hidden);
            ((HttpClient)http.GetValue(api)).Dispose();
            http.SetValue(api, new HttpClient(reply));
            using var artifactApi = new ArtifactInventoryApi(new Uri("http://127.0.0.1:1/"),
                _ => throw new InvalidOperationException("Unexpected artifact request"), scope.Token);
            var catalog = Assets.LoadAssetAtPath<ArtifactArtCatalog>(Home + "Configs/ArtifactArtCatalog.asset");
            var artifact = catalog.Catalog.Templates.First(t => t.Stars == 3 && catalog.Find(t.Id).combatIcon);
            var root = Object.Instantiate(Inventory, render.Root.transform, false);
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", hidden).Invoke(view, new object[] { root });
            var locale = SummonClarityTests.Chinese();
            var binder = new HeroInventoryBinder(view, ArtData, Art.Open(scope), locale,
                _ => throw new InvalidOperationException("Unexpected hero request"), () => Task.CompletedTask,
                artifactArt: catalog, artifactApi: artifactApi, equipmentApi: api);
            var hero = new HeroInventoryItem { instanceId = Guid.NewGuid().ToString("N"), templateId = "c1001", level = 50, stars = 5 };
            var artifacts = new ArtifactInventorySnapshot { used = 1, capacity = 400, artifacts = new[] {
                new ArtifactInventoryItem { instanceId = Guid.NewGuid().ToString("N"), templateId = artifact.Id, heroInstanceId = hero.instanceId } } };
            var items = new[] { Item("speed", "weapon", hero.instanceId), Item("speed", "helmet"), Item("speed", "armor"),
                Item("speed", "boots"), Item("health", "necklace"), Item("health", "ring"),
                Item("attack", "ring", Guid.NewGuid().ToString("N")) };
            foreach (var item in items) item.instanceId = Guid.NewGuid().ToString("N");
            items[0].locked = true;
            items[6].mainStat.value = 9999;
            var snapshot = new EquipmentInventorySnapshot { version = 9, used = items.Length, capacity = 500, items = items,
                materials = new EquipmentEnhancementBalances() };
            var result = JsonUtility.FromJson<EquipmentInventorySnapshot>(JsonUtility.ToJson(snapshot));
            var load = binder.OpenAsync(true, scope,
                new HeroInventorySnapshot { heroes = new[] { hero }, used = 1, capacity = 1000 }, artifacts, snapshot);
            while (!load.IsCompleted) yield return null;
            load.GetAwaiter().GetResult();
            var page = root.GetComponent<BindingMap>();
            var browser = page.Require<BindingMap>("gearBrowser");
            var detail = page.Require<RectTransform>("rosterDetail");
            var auto = detail.Find(NodeLabel.Path("roster_auto_equip")).GetComponent<GameButton>();
            var remove = detail.Find(NodeLabel.Path("roster_remove_all")).GetComponent<GameButton>();
            var settle = new WaitForSecondsRealtime(.35f);
            var requests = new System.Collections.Generic.HashSet<Guid>();

            // button（GameButton）为要点击的实际按钮，返回 void。
            void Tap(GameButton button) => TapGear(render, raycaster, events, button);
            // 无参数，返回 int 表示英雄详情实际显示的装备数量。
            int Worn() => new[] { "weapon", "helm", "armor", "neck", "ring", "boots" }.Count(key =>
                page.Require<BindingMap>("equipmentSlot_" + key).Require<BindingMap>("wornCard").gameObject.activeInHierarchy);

            // button（GameButton）触发 action（string），expected（string[]）为应提交的装备编号，worn（int）为回执后穿戴数。
            // 返回 IEnumerator，校验请求期间不重复发送且只在成功后刷新。
            IEnumerator Send(GameButton button, string action, string[] expected, int worn)
            {
                int before = Worn();
                Tap(button);
                yield return null;
                Assert.That(reply.Calls, Is.EqualTo(requests.Count + 1), action);
                Assert.That(requests.Add(Guid.ParseExact((string)reply.Request["requestId"], "N")), Is.True);
                Assert.That(auto.IsInteractable(), Is.False);
                Assert.That(remove.IsInteractable(), Is.False);
                auto.onClick.Invoke();
                remove.onClick.Invoke();
                Assert.That(reply.Calls, Is.EqualTo(requests.Count), "重复点击不能发出第二次请求");
                Assert.That(Worn(), Is.EqualTo(before));
                Assert.That((string)reply.Request["action"], Is.EqualTo(action));
                Assert.That((string)reply.Request["heroInstanceId"], Is.EqualTo(hero.instanceId));
                Assert.That((long)reply.Request["expectedVersion"], Is.EqualTo(result.version));
                var changes = reply.Request["changes"] as JArray ?? new JArray();
                CollectionAssert.AreEquivalent(expected, changes.Select(change => (string)change["instanceId"]));
                foreach (var change in changes)
                    Assert.That((string)change["slot"], Is.EqualTo(items.Single(item => item.instanceId == (string)change["instanceId"]).slot));
                result.version++;
                foreach (var item in result.items.Take(6)) item.equippedHeroId = worn == 0 ? null : hero.instanceId;
                reply.Pending.SetResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                    { Content = new StringContent(JsonUtility.ToJson(result)) });
                float deadline = Time.realtimeSinceStartup + 5;
                while (Worn() != worn && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(Worn(), Is.EqualTo(worn), action);
                Assert.That(auto.IsInteractable(), Is.EqualTo(worn == 0), "只剩他人的装备时不能继续一键配戴");
                Assert.That(remove.IsInteractable(), Is.EqualTo(worn > 0));
                Assert.That(browser.gameObject.activeInHierarchy, Is.False);
                Assert.That(page.Require<Image>("artifactSlotImage").sprite, Is.SameAs(catalog.Find(artifact.Id).combatIcon));
                var empty = locale.Resolve("home.hero_inventory.roster_no_set");
                var sets = Enumerable.Range(0, 3).Select(i => page.Require<GameText>("heroSetLabel" + i).text);
                CollectionAssert.AreEquivalent(worn == 0 ? new[] { empty, empty, empty } :
                    new[] { locale.Resolve("home.gear.speedSet"), locale.Resolve("home.gear.healthSet"), empty }, sets);
            }

            yield return settle;
            Assert.That(Worn(), Is.EqualTo(1));
            Capture(render, "QuickBefore");
            Tap(page.Require<GameButton>("gearManage"));
            yield return settle;
            Tap(browser.Require<RectTransform>("manageComposition").Find("RecommendGear").GetComponent<GameButton>());
            var gear = typeof(HeroInventoryBinder).GetField("equipment", hidden).GetValue(binder);
            var pending = (EquipmentInventoryItem[])gear.GetType().GetField("pendingGear", hidden).GetValue(gear);
            var preview = pending.Where(item => item != null).Select(item => item.instanceId).ToArray();
            CollectionAssert.AreEquivalent(items.Skip(1).Take(5).Select(item => item.instanceId), preview);
            Assert.That(reply.Calls, Is.Zero);
            browser.Require<GameButton>("close").onClick.Invoke();
            yield return settle;
            yield return Send(auto, "loadout", preview, 6);
            yield return settle;
            Capture(render, "QuickEquipped");
            yield return Send(remove, "unequipAll", Array.Empty<string>(), 0);
            yield return settle;
            Capture(render, "QuickRemoved");
            yield return Send(auto, "loadout", items.Take(6).Select(item => item.instanceId).ToArray(), 6);

            // 模拟另一台设备先移除一个部位。本次整套解除遇到冲突时应重新读取，不能重放请求。
            result.version++;
            result.items[0].equippedHeroId = null;
            reply.Updated = JsonUtility.ToJson(result);
            Tap(remove);
            yield return null;
            reply.Pending.SetResult(new HttpResponseMessage(System.Net.HttpStatusCode.Conflict)
                { Content = new StringContent("{}") });
            float end = Time.realtimeSinceStartup + 5;
            while (Worn() != 5 && Time.realtimeSinceStartup < end) yield return null;
            Assert.That(Worn(), Is.EqualTo(5));
            Assert.That(reply.Reads, Is.EqualTo(1));
            Assert.That(reply.Calls, Is.EqualTo(4));
            Assert.That(auto.IsInteractable() && remove.IsInteractable(), Is.True);

            // 单件卸下遭拒后退出，不能让旧的重试请求号拦住英雄页的快捷按钮。
            page.Require<GameButton>("gearOpen_helmet").onClick.Invoke();
            var single = browser.Require<BindingMap>("singleSlot");
            single.Require<GameButton>("popupRemove").onClick.Invoke();
            yield return null;
            Assert.That((string)reply.Request["action"], Is.EqualTo("unequip"));
            reply.Pending.SetResult(new HttpResponseMessage(System.Net.HttpStatusCode.BadRequest)
                { Content = new StringContent("{}") });
            yield return settle;
            single.Require<GameButton>("back").onClick.Invoke();
            yield return settle;
            Assert.That(browser.gameObject.activeInHierarchy, Is.False);
            Tap(auto);
            yield return null;
            Assert.That((string)reply.Request["action"], Is.EqualTo("loadout"));
            Assert.That(reply.Calls, Is.EqualTo(6));
            scope.Dispose();
            yield return null;
            Assert.That(reply.Pending.Task.IsCanceled, Is.True);
        }

        // 用完整背包预制验证满仓计数和最后一行可达。无参数，返回 IEnumerator 供 Unity 逐帧布局。
        [UnityTest, Timeout(90000)]
        public IEnumerator FullEquipmentBagDisplaysAllTwoThousandPieces()
        {
            using var render = new AnchorRenderScope(new Vector2Int(1920, 1080));
            using var scope = new BindingScope(default);
            using var api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"),
                _ => throw new InvalidOperationException("Unexpected equipment request"), scope.Token);
            var root = Object.Instantiate(Inventory, render.Root.transform, false);
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(view, new object[] { root });
            var binder = new HeroInventoryBinder(view, ArtData, Art.Open(scope), SummonClarityTests.Chinese(),
                _ => throw new InvalidOperationException("Unexpected hero request"), () => Task.CompletedTask, equipmentApi: api);
            var hero = new HeroInventoryItem { instanceId = "Hero", templateId = "c1001", level = 1, stars = 3 };
            var items = Enumerable.Range(0, 2000).Select(index =>
            {
                var piece = Item("speed");
                piece.instanceId = index.ToString("x32");
                return piece;
            }).ToArray();
            var load = binder.OpenAsync(false, scope,
                new HeroInventorySnapshot { heroes = new[] { hero }, used = 1, capacity = 1000 }, null,
                new EquipmentInventorySnapshot { version = 1, used = items.Length, capacity = 2000, items = items,
                    materials = new EquipmentEnhancementBalances() });
            while (!load.IsCompleted) yield return null;
            load.GetAwaiter().GetResult();
            var page = root.GetComponent<BindingMap>();
            page.Require<GameButton>("tabEquipment").onClick.Invoke();
            yield return null;
            var bag = page.Require<BindingMap>("gearBrowser").Require<BindingMap>("bagPane");
            var count = bag.Require<GameText>("capacity");
            count.ForceMeshUpdate();
            Assert.That(count.text, Is.EqualTo("2000/2000"));
            Assert.That(count.isTextTruncated || count.isTextOverflowing, Is.False);
            var scroll = bag.Require<ScrollRect>("items");
            var cards = scroll.content.Cast<Transform>().Where(t => t.gameObject.activeSelf).ToArray();
            Assert.That(cards.Length, Is.EqualTo(items.Length));
            scroll.verticalNormalizedPosition = 0f;
            yield return null;
            var last = scroll.viewport.InverseTransformPoint(cards.Last().position);
            Assert.That(scroll.viewport.rect.Contains(last), Is.True, "Last equipment outside the viewport");
        }

        // 从管理页切换装备等级与分数排序，叠加套装和主副属性筛选，验证顺序。无参数，返回 IEnumerator 驱动逐帧交互。
        [UnityTest, Timeout(60000)]
        public IEnumerator ManagementSetFilterAcceptsPointerAndCombinesWithStats()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2352, 1296));
            var events = EventSystem.current ? EventSystem.current : render.Root.AddComponent<EventSystem>();
            var raycaster = render.Root.AddComponent<GraphicRaycaster>();
            using var scope = new BindingScope(default);
            using var api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"),
                _ => throw new InvalidOperationException("Unexpected equipment request"), scope.Token);
            var root = Object.Instantiate(Inventory, render.Root.transform, false);
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(view, new object[] { root });
            var binder = new HeroInventoryBinder(view, ArtData, Art.Open(scope), SummonClarityTests.Chinese(),
                _ => throw new InvalidOperationException("Unexpected hero request"), () => Task.CompletedTask, equipmentApi: api);
            var hero = new HeroInventoryItem { instanceId = "Hero", templateId = "c1001", level = 1, stars = 3 };
            var items = new[] { Item("speed"), Item("speed"), Item("attack"), Item("might") };
            items[1].instanceId = "SecondSpeed";
            // 同级的两件 12 分装备须排在强化更高的 4 分装备前，另有一件等级较低的 18 分装备。
            items[1].enhanceLevel = 3;
            items[3].itemLevel = 70;
            items[3].templateId = "dungeon_70_epic_weapon_might";
            items[3].substats = new[] { new EquipmentStatValue { kind = "critDamageBp", value = 1200 } };
            foreach (var item in new[] {items[0], items[2]})
                item.substats = new[] { new EquipmentStatValue { kind = "speed", value = 4 } };
            var load = binder.OpenAsync(true, scope,
                new HeroInventorySnapshot { heroes = new[] { hero }, used = 1, capacity = 1000 }, null,
                new EquipmentInventorySnapshot { version = 1, used = items.Length, capacity = 500, items = items,
                    materials = new EquipmentEnhancementBalances() });
            while (!load.IsCompleted) yield return null;
            load.GetAwaiter().GetResult();
            var page = root.GetComponent<BindingMap>();
            var browser = page.Require<BindingMap>("gearBrowser");
            var sets = browser.Require<GameButton>("manageSetFilter");
            var content = browser.Require<ScrollRect>("items").content;
            var settle = new WaitForSecondsRealtime(.35f);

            // expected（GameButton）是目标控件，point（Vector2?）默认取控件中心。返回 void，向实际命中物体分发指针事件。
            void Tap(GameButton expected, Vector2? point = null) => TapGear(render, raycaster, events, expected, point);

            // indices（int[]）按预期顺序指定库存下标。返回 void，校验实际可见卡片及其顺序。
            void Expect(params int[] indices) => CollectionAssert.AreEqual(
                indices.Select(index => NodeLabel.Format(items[index].instanceId)),
                content.Cast<Transform>().Where(row => row.gameObject.activeInHierarchy).Select(row => row.name));

            yield return settle;
            Tap(page.Require<GameButton>("gearManage"));
            yield return settle;
            Expect(2, 0, 1, 3);
            Tap(browser.Require<GameButton>("manageSort"));
            yield return settle;
            Expect(3, 2, 0, 1);
            Tap(browser.Require<GameButton>("manageSort"));
            yield return settle;
            Expect(2, 0, 1, 3);
            Capture(render, "ManageSetBefore");
            Tap(sets);
            yield return settle;
            Capture(render, "ManageSetOpen");
            Tap(Choices(browser.gameObject)["speed"]);
            yield return settle;
            Expect(0, 1);
            Capture(render, "ManageSetSpeed");
            Tap(browser.Require<GameButton>("manageStatFilter0"));
            yield return settle;
            Tap(browser.Require<GameButton>("manageStatOption_health"));
            yield return settle;
            Expect();
            Tap(browser.Require<GameButton>("manageStatFilter0"));
            yield return settle;
            Tap(browser.Require<GameButton>("manageStatOption_attack"));
            yield return settle;
            Expect(0, 1);
            Tap(browser.Require<GameButton>("manageStatFilter1"));
            yield return settle;
            Tap(browser.Require<GameButton>("manageStatOption_speed"));
            yield return settle;
            Expect(0);
            Capture(render, "ManageSetCombined");
            Tap(sets);
            yield return settle;
            Tap(browser.GetComponentsInChildren<GameButton>().Single(button => button.name == NodeLabel.Format("Set all")));
            yield return settle;
            Expect(2, 0);
            Tap(browser.Require<GameButton>("manageStatFilter1"));
            yield return settle;
            Tap(browser.Require<GameButton>("manageStatOption_all"));
            yield return settle;
            Tap(browser.Require<GameButton>("manageStatFilter0"));
            yield return settle;
            Tap(browser.Require<GameButton>("manageStatOption_all"));
            yield return settle;
            Expect(2, 0, 1, 3);
            Capture(render, "ManageSetCleared");
            Tap(sets);
            yield return settle;
            var last = Choices(browser.gameObject)["might"];
            var backdrop = last.GetComponentsInParent<GameButton>().Last();
            Tap(backdrop, new Vector2(450, 420));
            yield return settle;
            Assert.That(last.gameObject.activeInHierarchy, Is.False);
            Expect(2, 0, 1, 3);
            Tap(sets);
            yield return settle;
            ScrollBottom(last.GetComponentInParent<ScrollRect>().gameObject);
            yield return null;
            Capture(render, "ManageSetBottom");
            Tap(last);
            yield return settle;
            Expect(3);
        }

        [UnityTest, Timeout(60000)]
        // 验证套装筛选、英雄页图标占比和管理页预览。无参数，返回 IEnumerator 供 Unity 逐帧验证。
        public IEnumerator OwnedHeroesAndManagementSupportTheWholeSetList()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            using var scope = new BindingScope(default);
            using var api = new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"),
                _ => throw new InvalidOperationException("Unexpected network request"), scope.Token);
            var root = Object.Instantiate(Inventory, render.Root.transform, false);
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(view, new object[] {root});
            var locale = SummonClarityTests.Chinese();
            var binder = new HeroInventoryBinder(view, ArtData, Art.Open(scope), locale,
                _ => throw new InvalidOperationException("Unexpected hero request"), () => Task.CompletedTask, equipmentApi: api);
            var hero = new HeroInventoryItem { instanceId = "Wearing", templateId = "c1001", level = 1, stars = 3 };
            var other = new HeroInventoryItem { instanceId = "Empty", templateId = "c1001", level = 1, stars = 3 };
            var items = new[] { Item("might", "ring", hero.instanceId), Item("might", "necklace", hero.instanceId),
                Item("opener"), Item("protection"), Item("speed") };
            var load = binder.OpenAsync(true, scope,
                new HeroInventorySnapshot { heroes = new[] { hero, other }, used = 2, capacity = 1000 }, null,
                new EquipmentInventorySnapshot { version = 1, used = items.Length, capacity = 500, items = items,
                    materials = new EquipmentEnhancementBalances() });
            while (!load.IsCompleted) yield return null;
            load.GetAwaiter().GetResult();
            var page = root.GetComponent<BindingMap>();
            var filter = page.Require<BindingMap>("rosterTools").Require<GameObject>("filters").GetComponent<BindingMap>();
            page.Require<GameButton>("rosterFilterButton").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            filter.Require<GameButton>("chooseSet").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            var options = Choices(filter.gameObject);
            ScrollBottom(filter.Require<GameObject>("sets"));
            yield return null;
            Capture(render, "GearRosterSets");
            options["might"].onClick.Invoke();
            yield return null;
            Assert.That(page.Require<GameText>("heroSetLabel0").text, Is.EqualTo("全力套装"));
            Assert.That(page.Require<Image>("heroSetIcon0").overrideSprite, Is.Not.Null);
            var rows = page.Require<ScrollRect>("rosterScroll").content;
            Assert.That(rows.GetComponentsInChildren<BindingMap>().Count(map => map.transform.parent == rows), Is.EqualTo(1));
            page.Require<GameButton>("rosterFilterButton").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Capture(render, "HeroSetSize");
            for (int slot = 0; slot < 3; slot++)
            {
                var badge = page.Require<Image>("heroSetIcon"+slot).rectTransform;
                var title = page.Require<GameText>("heroSetLabel"+slot).rectTransform;
                float pitch = ((RectTransform)badge.parent).rect.height / 3f;
                Assert.That(Mathf.Min(badge.rect.width, badge.rect.height) / pitch, Is.InRange(.9f, .97f));
                Assert.That(badge.localPosition.x+badge.rect.xMax, Is.LessThan(title.localPosition.x+title.rect.xMin));
            }
            page.Require<GameButton>("gearManage").onClick.Invoke();
            var browser = page.Require<BindingMap>("gearBrowser");
            browser.Require<GameButton>("manageSetFilter").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            var dropdown = Choices(browser.gameObject);
            ScrollBottom(dropdown["opener"].GetComponentInParent<ScrollRect>().gameObject);
            yield return null;
            Capture(render, "GearManagerSets");
            var header = (RectTransform)browser.GetComponentsInChildren<GameButton>()
                .Single(button => button.name == NodeLabel.Format("Set all")).transform;
            var contents = (RectTransform)header.parent; // Excludes the frame's transparent outer shadow.
            Assert.That(contents.rect.Contains(contents.InverseTransformPoint(header.TransformPoint(header.rect.max))), Is.True);
            Assert.That(contents.rect.Contains(contents.InverseTransformPoint(header.TransformPoint(header.rect.min))), Is.True);
            dropdown["opener"].onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(browser.Require<GameText>("manageSetFilterLabel").text, Is.EqualTo("开战套装"));
            var content = browser.Require<ScrollRect>("items").content;
            var card = content.GetComponentsInChildren<BindingMap>().Single(map => map.transform.parent == content);
            card.Require<GameButton>("select").onClick.Invoke();
            yield return null;
            Assert.That(browser.Require<GameText>("manageSet").text, Is.EqualTo("开战套装 (1/4)"));
            Assert.That(browser.Require<GameText>("manageSetEffect").text, Does.Contain("技能冷却时间重置"));
            Capture(render, "GearManagerPreview");
        }

        [UnityTest]
        public IEnumerator SharedFormationFiltersWornSetsIncludingTheLastRow()
        {
            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            using var scope = new BindingScope(default);
            var windows = new WindowCoordinator(scope.Token);
            scope.Add(windows.Dispose);
            windows.ShowPageAsync(_ => Task.CompletedTask).GetAwaiter().GetResult();
            var host = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/TeamFormation.prefab"),
                render.Root.transform, false);
            host.SetActive(true);
            var ui = host.GetComponent<BindingMap>();
            var filter = ui.Require<BindingMap>("filters");
            for (var p = filter.transform.parent; p && p != host.transform; p = p.parent)
                p.gameObject.SetActive(true);
            var roster = FormationPresenter.BindFilter(ui, null, SummonClarityTests.Chinese(), windows, scope, () => { },
                controls => controls.ConfigureSets(EquipmentSets.Ids, ArtData.gearCards.SetIcon));
            var heroes = Sets.Select(id => new FormationHero { instanceId = id, templateId = "c1001", level = 1,
                stars = 3, activeSets = new[] { id } }).ToArray();
            Assert.That(roster.Apply(heroes).Count(), Is.EqualTo(24));
            ui.Require<GameButton>("sort").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            filter.Require<GameButton>("chooseSet").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            var buttons = Choices(filter.gameObject);
            foreach (var id in Sets)
            {
                buttons[id].onClick.Invoke();
                Assert.That(roster.Apply(heroes).Single().instanceId, Is.EqualTo(id));
                buttons[id].onClick.Invoke();
                Assert.That(roster.Apply(heroes).Count(), Is.EqualTo(24));
            }
        }

        static System.Collections.Generic.Dictionary<string, GameButton> Choices(GameObject panel)
        {
            var buttons = panel.GetComponentsInChildren<GameButton>()
                .Where(b => b.interactable && b.transform.Find(NodeLabel.Path("Set icon"))).ToArray();
            Assert.That(buttons, Has.Length.EqualTo(24));
            return Sets.ToDictionary(id => id, id => buttons.Single(button => button.name == NodeLabel.Format("Set " + id)));
        }

        static void ScrollBottom(GameObject panel)
        {
            Canvas.ForceUpdateCanvases();
            panel.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition = 0;
        }

        static void Capture(AnchorRenderScope render, string state)
        {
            string directory = Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR");
            if (string.IsNullOrEmpty(directory)) return;
            render.Layer();
            Canvas.ForceUpdateCanvases();
            render.Capture(new AnchorRenderScope.Frame { state = state,
                crop = new Rect(0, 0, render.Resolution.x, render.Resolution.y) }, directory, null);
        }
    }
}
#endif
