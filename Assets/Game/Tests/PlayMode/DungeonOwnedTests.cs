#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonOwnedTests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        [UnityTest]
        public IEnumerator CurrencyShowsActualBalanceInsteadOfTheRewardAmount()
        {
            yield return CheckOwned("gold", "Owned 252,423", "/api/inventory/growth");
        }

        [UnityTest]
        public IEnumerator GrowthMaterialShowsItsActualOwnedQuantity()
        {
            yield return CheckOwned("ma_m8011", "Owned 17", "/api/inventory/growth");
        }

        // 使用 2,000 件装备的完整响应核对强化材料余额。无参数，返回 IEnumerator 供 PlayMode 推进。
        [UnityTest]
        public IEnumerator EnhancementMaterialUsesTheEquipmentMaterialBalance()
        {
            yield return CheckOwned("ma_est2e", "Owned 87", "/api/inventory/growth", "/api/inventory/equipment");
        }

        // 重铸材料只需请求一次完整装备库存，超过普通接口的响应限制仍显示实际余额。无参数，返回 IEnumerator。
        [UnityTest]
        public IEnumerator ReforgeMaterialShowsBalanceWithTwoThousandEquipmentPieces()
        {
            yield return CheckOwned("reforge_crystal", "Owned 213", "/api/inventory/equipment");
        }

        // id（string）为奖励键，footer（string）为实际持有数，paths（string[]）为预期读取路径。返回 IEnumerator。
        static IEnumerator CheckOwned(string id, string footer, params string[] paths)
        {
            using var fixture = new Fixture();
            var hold = fixture.Hold();
            var show = fixture.Show(id, hold);
            yield return Await(show); show.GetAwaiter().GetResult();
            var tip = fixture.Tooltip();
            Assert.That(tip.Require<GameText>("tooltipOwned").text, Is.EqualTo(footer),
                "The request grants 5000; its amount must never be presented as the current account balance.");
            var art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
            if (art.FrameForItem(id))
                Assert.That(tip.Require<Image>("tooltipItemBackground").sprite, Is.EqualTo(art.FrameForItem(id)), id);
            CollectionAssert.AreEqual(paths, fixture.Feed.Requests);
            Assert.That(fixture.Assets.RequestOwner, Is.SameAs(hold), "The original prefab lease belongs to this hold.");
        }

        [UnityTest]
        public IEnumerator ReleasingAnOldHoldCannotCloseTheNewTooltipButReleasingItsOwnHoldDoes()
        {
            using var fixture = new Fixture();
            var old = fixture.Hold(); var current = fixture.Hold();
            var first = fixture.Show("gold", old);
            yield return Await(first); first.GetAwaiter().GetResult();
            var second = fixture.Show("ma_m8011", current);
            yield return Await(second); second.GetAwaiter().GetResult();
            Assert.That(fixture.Tooltip().Require<GameText>("tooltipName").text, Is.EqualTo("item:ma_m8011"));
            old.Dispose();
            Assert.That(fixture.ActiveTooltips(), Is.EqualTo(1), "The first hold must not own the second tooltip.");
            current.Dispose();
            Assert.That(fixture.ActiveTooltips(), Is.Zero, "Release must hide immediately, before Unity's deferred Destroy.");
            Assert.That(fixture.Owner.Token.IsCancellationRequested, Is.False, "Closing a hold must not close the page.");
        }

        [UnityTest]
        public IEnumerator ReleasingDuringTheBalanceReadCancelsTheRequestAndPreventsALatePopup()
        {
            using var fixture = new Fixture(true);
            var hold = fixture.Hold();
            var showing = fixture.Show("gold", hold);
            yield return null;
            Assert.That(fixture.Feed.Requests, Is.EqualTo(new[] { "/api/inventory/growth" }),
                "The actual navigation must fetch an authoritative balance instead of opening from the reward DTO.");
            Assert.That(fixture.ActiveTooltips(), Is.Zero, "No stale balance or temporary grant footer may flash.");
            hold.Dispose();
            fixture.Feed.Complete();
            yield return Await(showing);
            Assert.That(showing.IsCanceled, Is.True);
            Assert.That(fixture.Feed.RequestToken.IsCancellationRequested, Is.True);
            Assert.That(fixture.ActiveTooltips(), Is.Zero);
        }

        [UnityTest]
        public IEnumerator UnknownMaterialsRejectAnInventedOwnedBalance()
        {
            using var fixture = new Fixture();
            var showing = fixture.Show("unknown_material", fixture.Hold());
            yield return Await(showing);
            Assert.That(showing.IsFaulted, Is.True);
            Assert.That(showing.Exception.GetBaseException(), Is.TypeOf<InvalidDataException>());
            Assert.That(fixture.ActiveTooltips(), Is.Zero);
        }

        [UnityTest]
        public IEnumerator EquipmentUsesTheSharedSlotPopupWithReceiptStatsAndNoBagActions()
        {
            using var fixture = new Fixture();
            var hold = fixture.Hold();
            var showing = fixture.ShowEquipment(hold);
            yield return Await(showing); showing.GetAwaiter().GetResult();
            var tip = fixture.Tooltip();
            Assert.That(fixture.Assets.RequestOwner, Is.Null, "An equipment receipt must never load the material tooltip.");
            Assert.That(tip.Require<GameObject>("popup").activeInHierarchy, Is.True);
            Assert.That(tip.Require<GameObject>("comparison").activeInHierarchy, Is.False);
            Assert.That(tip.Require<Image>("popupPlate").sprite, Is.EqualTo(tip.Require<Image>("popup_good").sprite));
            var detail = tip.Require<BindingMap>("popupItem");
            string Value(string key) => detail.Require<BindingMap>(key).Require<GameText>("value").text;
            Assert.That(detail.Require<BindingMap>("card").Require<GameText>("level").text, Is.EqualTo("30"));
            Assert.That(detail.Require<GameText>("name").text, Does.Contain("home.gear.boots"));
            Assert.That(Value("main"), Is.EqualTo("50"));
            Assert.That(Value("sub0"), Is.EqualTo("5%"));
            Assert.That(detail.Require<BindingMap>("sub1").gameObject.activeSelf, Is.False);
            Assert.That(Value("score"), Is.EqualTo("7"));
            Assert.That(detail.Require<GameText>("set").text, Does.Contain("home.gear.speedSet").And.Contain("(0/4)"));
            Assert.That(detail.Require<Image>("setIcon").sprite, Is.Not.Null);
            Assert.That(detail.GetComponentsInChildren<GameText>().Select(label => label.text),
                Does.Contain("home.gear.speedSetEffect"), "A held item must expose the set rule without a second click.");
            foreach (var key in new[] { "popupRemove", "change", "popupEnhance" })
                Assert.That(tip.Require<GameButton>(key).gameObject.activeInHierarchy, Is.False);
            Assert.That(fixture.Feed.Requests, Is.Empty, "Gear templates do not go through growth-material balance lookup.");
            hold.Dispose();
            Assert.That(fixture.ActiveTooltips(), Is.Zero, "The equipment override must honor the same held lifetime.");
        }

        [UnityTest]
        public IEnumerator WeaponRewardUsesItsOwnGradeAndPacksTheActualStatCount()
        {
            const string home = "Assets/Game/Modules/Home/";
            var inventory = AssetDatabase.LoadAssetAtPath<GameObject>(home + "Res/Prefab/HeroInventory.prefab");
            var browser = inventory.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>(home + "Configs/HomeHeroArt.asset");
            var labels = SummonClarityTests.Chinese();
            using var render = new AnchorRenderScope(new Vector2Int(1920, 1080));
            var popup = Object.Instantiate(browser.Require<BindingMap>("singleSlot"), render.Root.transform, false);
            var column = popup.Require<BindingMap>("popupItem");
            float shortHeight = 0;
            foreach (bool epic in new[] { false, true })
            {
                // Each receipt is a new snapshot. ToPiece caches its validated stats.
                var item = new EquipmentInventoryItem
                {
                    instanceId = epic ? "reward2" : "reward1", slot = "weapon", itemLevel = 30, setId = "torrent",
                    grade = epic ? "epic" : "normal", mainStat = new EquipmentStatValue { kind = "attack", value = 50 }
                };
                item.templateId = $"dungeon_30_{item.grade}_weapon_torrent";
                item.substats = epic ? new[]
                {
                    new EquipmentStatValue { kind = "speed", value = 4 },
                    new EquipmentStatValue { kind = "healthPct", value = 500 },
                    new EquipmentStatValue { kind = "critChanceBp", value = 400 },
                    new EquipmentStatValue { kind = "critDamageBp", value = 600 }
                } : Array.Empty<EquipmentStatValue>();
                SingleSlotEquipmentBinder.ShowPreview(popup, browser, labels, item, art.gearCards);
                popup.gameObject.SetActive(true);
                render.Layer();
                yield return null;
                Canvas.ForceUpdateCanvases();
                var frame = popup.Require<Image>("popupPlate");
                var bounds = render.Corners(frame.rectTransform);
                string folder = Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_GEAR_CAPTURE");
                if (!string.IsNullOrEmpty(folder))
                    render.Capture(new AnchorRenderScope.Frame { state = item.grade, crop = render.Crop(new[] { bounds }) }, folder, null);
                Assert.That(bounds[2].x-bounds[0].x,Is.LessThan(575),"Use the same narrow card as the shop preview.");
                Assert.That(bounds[2].y-bounds[0].y,Is.GreaterThan(615));
                Assert.That(column.GetComponentsInChildren<Image>().Any(image => image.name=="TemplateMainIcon"), Is.True);
                Assert.That(frame.sprite, Is.SameAs(popup.Require<Image>("popup_" + item.grade).sprite));
                Assert.That(column.Require<GameText>("name").text, Is.EqualTo(labels.Resolve("home.gear.item.eco3w.name")));
                Assert.That(column.Require<GameText>("description").text, Is.EqualTo(labels.Resolve("home.gear.item.eco3w.description")));
                var emblem = column.Require<Image>("setIcon");
                Assert.That(emblem.enabled && emblem.sprite, Is.True);
                Assert.That(emblem.sprite, Is.SameAs(art.gearCards.SetIcon("torrent")));
                Assert.That(column.Require<BindingMap>("main").Require<GameText>("value").text, Is.EqualTo("50"));
                Assert.That(column.Require<BindingMap>("score").Require<GameText>("value").text, Is.EqualTo(epic ? "28" : "2"));
                for (int i = 0; i < 4; i++)
                    Assert.That(column.Require<BindingMap>("sub" + i).gameObject.activeInHierarchy, Is.EqualTo(epic));
                var effect = column.GetComponentsInChildren<GameText>().SingleOrDefault(text => text.text == labels.Resolve("home.gear.torrentSetEffect"));
                Assert.That(effect, Is.Not.Null);
                Assert.That(effect.isTextTruncated, Is.False);
                var score = render.Corners((RectTransform)column.Require<BindingMap>("score").transform);
                var set = render.Corners(column.Require<GameText>("set").rectTransform);
                Assert.That(score[0].y - set[2].y, Is.InRange(0f, 45f), "No empty rows between score and set.");
                Assert.That(render.Corners(effect.rectTransform)[0].y - bounds[0].y, Is.InRange(0f, 115f));
                if (!epic) shortHeight = frame.rectTransform.rect.height;
                else Assert.That(frame.rectTransform.rect.height, Is.GreaterThan(shortHeight + 100));
            }
        }

        static readonly string[] ResultHolds = { "boots", "gold", "close", "unload" };

        [UnityTest]
        public IEnumerator ResultTooltipStaysVisibleUntilRelease([ValueSource(nameof(ResultHolds))] string scenario)
        {
            using var fixture = new Fixture();
            var result = fixture.CreateResult();
            bool gear = scenario != "gold";
            var reward = gear ? new DungeonItemDto { id = "boots", instanceId = "boots", itemLevel = 30, quantity = 1 }
                              : new DungeonItemDto { id = "gold", quantity = 5000 };
            var services = new DungeonUiServices
            {
                InspectItem = (item, origin, hold) => gear ? fixture.ShowEquipment(hold) : fixture.Show(item.id, hold, origin)
            };
            var opening = new DungeonRewardBinder(result, new Labels(), services, () => Task.CompletedTask)
                .OpenAsync(fixture.Owner, new DungeonRewardDto { battleId = "result", outcome = "ally_win", items = new[] { reward } });
            yield return Await(opening); opening.GetAwaiter().GetResult();
            yield return null;
            Canvas.ForceUpdateCanvases();
            var content = result.Root.GetComponent<BindingMap>().Require<ScrollRect>("rewardScroll").content;
            var row = content.Cast<Transform>().Single(child => child.gameObject.activeSelf).GetComponent<BindingMap>();
            var button = row.Require<GameButton>("button");
            var rect = (RectTransform)button.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                pointerId = -1, button = PointerEventData.InputButton.Left, eligibleForClick = true,
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            GameObject Hit()
            {
                hits.Clear();
                EventSystem.current.RaycastAll(pointer, hits);
                return hits.FirstOrDefault().gameObject;
            }
            Assert.That(ExecuteEvents.GetEventHandler<IPointerDownHandler>(Hit()), Is.EqualTo(button.gameObject));
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (fixture.ActiveTooltips() == 0 && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            var tip = fixture.Tooltip();
            for (int i = 0; i < 3; i++)
            {
                yield return null;
                var target = Hit();
                // The input module sends Exit when a newly rendered overlay takes the stationary pointer.
                if (!target || !target.transform.IsChildOf(button.transform))
                    ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerExitHandler);
                Assert.That(tip && tip.gameObject.activeInHierarchy, Is.True,
                    $"The held reward lost its pointer to {target?.name} before any movement or release.");
            }
            if (scenario == "unload")
            {
                // On exit Unity may unload the battle canvas before the navigation scope is disposed.
                Object.Destroy(result.Root);
                yield return null;
                Assert.That(!row, Is.True);
                Assert.DoesNotThrow(fixture.Owner.Dispose);
            }
            else if (scenario == "close") fixture.Owner.Dispose();
            else if (scenario == "gold") ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerExitHandler);
            else ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            Assert.That(fixture.ActiveTooltips(), Is.Zero);
            if (gear) Assert.That(fixture.Assets.RequestOwner, Is.Null);
            else Assert.That(fixture.Assets.RequestOwner.Token.IsCancellationRequested, Is.True);
            Assert.That(pointer.eligibleForClick, Is.False);
        }

        static IEnumerator Await(Task task)
        {
            double until = UnityEditor.EditorApplication.timeSinceStartup + 5;
            while (!task.IsCompleted && UnityEditor.EditorApplication.timeSinceStartup < until) yield return null;
            Assert.That(task.IsCompleted, Is.True, "Only an in-memory HTTP response is awaited.");
        }

        sealed class Fixture : IDisposable
        {
            readonly GameObject root = new GameObject("DungeonOwned", typeof(RectTransform), typeof(Canvas));
            readonly GameObject anchor = new GameObject("OwnedAnchor", typeof(RectTransform));
            readonly List<BindingScope> holds = new List<BindingScope>();
            readonly WindowCoordinator windows;
            readonly HttpClient http;
            readonly EquipmentInventoryApi equipment;
            readonly object navigation;
            readonly Type type;
            readonly DungeonUiArt art;
            bool equipmentOverlay;
            internal readonly BindingScope Owner = new BindingScope(default);
            internal readonly Feed Feed;
            internal readonly Prefabs Assets = new Prefabs();
            // delayed（bool）指是否挂起余额读取。构造与客户端一致的两种请求上限，构造函数无返回值。
            internal Fixture(bool delayed = false)
            {
                root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                anchor.transform.SetParent(root.transform, false);
                ((RectTransform)anchor.transform).sizeDelta = new Vector2(100, 100);
                windows = new WindowCoordinator(Owner.Token);
                windows.ShowPageAsync(_ => Task.CompletedTask).GetAwaiter().GetResult();
                Feed = new Feed(delayed);
                http = new HttpClient(Feed) { MaxResponseContentBufferSize = 512 * 1024 };
                var endpoint = new Uri("http://fixture.invalid/");
                Func<CancellationToken, Task<string>> bearer = _ => Task.FromResult("fixture");
                equipment = new EquipmentInventoryApi(endpoint, bearer, Owner.Token);
                var field = typeof(EquipmentInventoryApi).GetField("http", Members);
                using var original = (HttpClient)field.GetValue(equipment);
                field.SetValue(equipment, new HttpClient(Feed, false) { MaxResponseContentBufferSize = original.MaxResponseContentBufferSize });
                type = Assembly.Load("AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.StartupNavigation", true);
                navigation = FormatterServices.GetUninitializedObject(type);
                void Set(string name, object value) => type.GetField(name, Members).SetValue(navigation, value);
                Set("assets", Assets); Set("windows", windows); Set("parent", root.transform); Set("token", Owner.Token);
                Set("exchangeHttp", http); Set("endpoint", endpoint);
                Set("socialBearer", bearer); Set("equipment", equipment);
                Set("locale", new Labels());
                art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
                Assert.That(art, Is.Not.Null);
            }
            internal BindingScope Hold() { var hold = new BindingScope(Owner.Token); holds.Add(hold); return hold; }
            internal DungeonReward CreateResult()
            {
                root.AddComponent<GraphicRaycaster>();
                if (!EventSystem.current) new GameObject("ResultInput", typeof(EventSystem)).transform.SetParent(root.transform, false);
                var parent = (RectTransform)anchor.transform;
                parent.anchorMin = Vector2.zero; parent.anchorMax = Vector2.one;
                parent.offsetMin = parent.offsetMax = Vector2.zero;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReward.prefab");
                return new DungeonReward(Object.Instantiate(prefab, parent, false).GetComponent<BindingMap>());
            }
            internal Task Show(string id, BindingScope hold, RectTransform origin = null) => (Task)type.GetMethod("InspectDungeonItem", Members).Invoke(navigation,
                new object[] { new DungeonItemDto { id = id, quantity = 5000 }, origin ?? (RectTransform)anchor.transform, hold, art, new Labels() });
            internal Task ShowEquipment(BindingScope hold)
            {
                Assert.That(BattleOnlineLaunch.DungeonOverlayRoot, Is.Null, "The equipment fixture only owns its own temporary dungeon overlay.");
                typeof(BattleOnlineLaunch).GetMethod("BindDungeon", Static).Invoke(null,
                    new object[] { "owned-equipment", (RectTransform)root.transform, (Action<bool>)(_ => { }) });
                equipmentOverlay = true;
                const string json = @"{""equipment"":[{""instanceId"":""boots"",""templateId"":""dungeon_30_good_boots_speed"",
                    ""slot"":""boots"",""itemLevel"":30,""grade"":""good"",""setId"":""speed"",""enhanceLevel"":0,
                    ""mainStat"":{""kind"":""attack"",""value"":50},""substats"":[{""kind"":""healthPct"",""value"":500}]}]}";
                var loot = type.GetNestedType("DungeonLootRow", BindingFlags.NonPublic);
                var piece = ((Array)loot.GetField("equipment", Members).GetValue(JsonUtility.FromJson(json, loot))).GetValue(0);
                var inventory = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
                var browser = inventory.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
                return (Task)type.GetMethod("InspectDungeonEquipment", Members).Invoke(navigation,
                    new object[] { piece, hold, browser });
            }
            IEnumerable<BindingMap> Tooltips() => root.transform.Cast<Transform>().Where(child => child.gameObject.activeSelf && child != anchor.transform)
                .Select(child => child.GetComponent<BindingMap>()).Where(map => map);
            internal int ActiveTooltips() => Tooltips().Count();
            internal BindingMap Tooltip() => Tooltips().Single();
            // 释放提示、库存接口与公用响应源。无参数，返回 void。
            public void Dispose()
            {
                foreach (var hold in holds) hold.Dispose();
                if (equipmentOverlay) typeof(BattleOnlineLaunch).GetMethod("ClearDungeon", Static).Invoke(null, new object[] { "owned-equipment" });
                windows.Dispose(); Owner.Dispose(); equipment.Dispose(); http.Dispose(); Object.DestroyImmediate(root);
            }
        }

        sealed class Prefabs : IAssetService
        {
            internal BindingScope RequestOwner;
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                Assert.That(address, Is.EqualTo("common/item-tooltip")); scope.Token.ThrowIfCancellationRequested(); RequestOwner = scope;
                var prefab = AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Common/Res/Prefab/ItemTooltip.prefab");
                Assert.That(prefab, Is.Not.Null); return Task.FromResult(prefab);
            }
        }

        sealed class Feed : HttpMessageHandler
        {
            readonly bool delayed;
            readonly TaskCompletionSource<bool> response = new TaskCompletionSource<bool>();
            internal readonly List<string> Requests = new List<string>();
            internal CancellationToken RequestToken;
            internal Feed(bool delayed) { this.delayed = delayed; }
            internal void Complete() => response.TrySetResult(true);
            // 无参数，返回 string，包含 2,000 个独立实例及其两类材料余额的装备快照 JSON。
            private static string FullBag()
            {
                var pieces = Enumerable.Range(1, 2000).Select(i => new EquipmentInventoryItem
                {
                    instanceId = i.ToString("x32"), templateId = "dungeon_85_epic_weapon_speed",
                    slot = "weapon", itemLevel = 85, grade = "epic", setId = "speed",
                    mainStat = new EquipmentStatValue { kind = "attack", value = 100 },
                    substats = new[]
                    {
                        new EquipmentStatValue { kind = "healthPct", value = 500 },
                        new EquipmentStatValue { kind = "speed", value = 4 },
                        new EquipmentStatValue { kind = "critChanceBp", value = 400 },
                        new EquipmentStatValue { kind = "critDamageBp", value = 600 }
                    }
                }).ToArray();
                var json = JsonUtility.ToJson(new EquipmentInventorySnapshot
                {
                    capacity = 2000, used = pieces.Length, version = 1, items = pieces,
                    materials = new EquipmentEnhancementBalances
                    {
                        gold = 252423, items = new[] { new EquipmentEnhancementBalance { kind = "ma_est2e", quantity = 87 } },
                        reforge = new ReforgeCatalog { kind = "reforge_crystal", available = 213 }
                    }
                });
                Assert.That(System.Text.Encoding.UTF8.GetByteCount(json), Is.GreaterThan(512 * 1024));
                return json;
            }

            // request（HttpRequestMessage）为余额请求，ct（CancellationToken）随长按取消。返回 Task<HttpResponseMessage>，完成后提供内存响应流。
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                RequestToken = ct; Requests.Add(request.RequestUri.AbsolutePath);
                Assert.That(request.Headers.Authorization?.Scheme, Is.EqualTo("Bearer"));
                if (delayed) using (ct.Register(() => response.TrySetCanceled())) await response.Task;
                ct.ThrowIfCancellationRequested();
                string json = request.RequestUri.AbsolutePath switch
                {
                    "/api/inventory/growth" => "{\"gold\":252423,\"items\":[{\"itemId\":\"ma_m8011\",\"quantity\":17}]}",
                    "/api/inventory/equipment" => FullBag(),
                    _ => throw new InvalidDataException("Unexpected owned-balance route.")
                };
                return new HttpResponseMessage(HttpStatusCode.OK)
                    { Content = new StreamContent(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json))) };
            }
        }

        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => key == "dungeon.item.owned" ? "Owned {0}" : key == "dungeon.item.quantity" ? "Grant {0}" :
                key.StartsWith("dungeon.item.", StringComparison.Ordinal) ? "item:" + key.Substring("dungeon.item.".Length) : key;
        }
    }
}
#endif
