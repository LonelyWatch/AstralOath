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
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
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

        [UnityTest]
        public IEnumerator EnhancementMaterialUsesTheEquipmentMaterialBalance()
        {
            yield return CheckOwned("ma_est2e", "Owned 87", "/api/inventory/growth", "/api/inventory/equipment");
        }

        static IEnumerator CheckOwned(string id, string footer, params string[] paths)
        {
            using var fixture = new Fixture();
            var hold = fixture.Hold();
            var show = fixture.Show(id, hold);
            yield return Await(show); show.GetAwaiter().GetResult();
            var tip = fixture.Tooltip();
            Assert.That(tip.Require<GameText>("tooltipOwned").text, Is.EqualTo(footer),
                "The request grants 5000; its amount must never be presented as the current account balance.");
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
        public IEnumerator EquipmentKeepsItsRealDetailOverrideButReleaseStillClosesThatHold()
        {
            using var fixture = new Fixture();
            var hold = fixture.Hold();
            var showing = fixture.ShowEquipment(hold);
            yield return Await(showing); showing.GetAwaiter().GetResult();
            var tip = fixture.Tooltip();
            Assert.That(tip.Require<GameText>("tooltipBody").text, Does.Contain("47"), "Equipment retains its actual stat detail override.");
            Assert.That(tip.Require<GameObject>("tooltipOwnedFrame").activeSelf, Is.False, "A specific gear detail must not fabricate a material balance.");
            Assert.That(fixture.Feed.Requests, Is.Empty, "Gear templates do not go through growth-material balance lookup.");
            hold.Dispose();
            Assert.That(fixture.ActiveTooltips(), Is.Zero, "The equipment override must honor the same held lifetime.");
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
            readonly object navigation;
            readonly Type type;
            readonly DungeonUiArt art;
            bool equipmentOverlay;
            internal readonly BindingScope Owner = new BindingScope(default);
            internal readonly Feed Feed;
            internal readonly Prefabs Assets = new Prefabs();
            internal Fixture(bool delayed = false)
            {
                root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                anchor.transform.SetParent(root.transform, false);
                ((RectTransform)anchor.transform).sizeDelta = new Vector2(100, 100);
                windows = new WindowCoordinator(Owner.Token);
                windows.ShowPageAsync(_ => Task.CompletedTask).GetAwaiter().GetResult();
                Feed = new Feed(delayed); http = new HttpClient(Feed);
                type = Assembly.Load("AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.StartupNavigation", true);
                navigation = FormatterServices.GetUninitializedObject(type);
                void Set(string name, object value) => type.GetField(name, Members).SetValue(navigation, value);
                Set("assets", Assets); Set("windows", windows); Set("parent", root.transform); Set("token", Owner.Token);
                Set("exchangeHttp", http); Set("endpoint", new Uri("http://fixture.invalid/"));
                Set("socialBearer", new Func<CancellationToken, Task<string>>(_ => Task.FromResult("fixture")));
                Set("locale", new Labels());
                art = AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
                Assert.That(art, Is.Not.Null);
            }
            internal BindingScope Hold() { var hold = new BindingScope(Owner.Token); holds.Add(hold); return hold; }
            internal Task Show(string id, BindingScope hold) => (Task)type.GetMethod("InspectDungeonItem", Members).Invoke(navigation,
                new object[] { new DungeonItemDto { id = id, quantity = 5000 }, (RectTransform)anchor.transform, hold, art, new Labels() });
            internal Task ShowEquipment(BindingScope hold)
            {
                Assert.That(BattleOnlineLaunch.DungeonOverlayRoot, Is.Null, "The equipment fixture only owns its own temporary dungeon overlay.");
                typeof(BattleOnlineLaunch).GetMethod("BindDungeon", Static).Invoke(null,
                    new object[] { "owned-equipment", (RectTransform)root.transform, (Action<bool>)(_ => { }) });
                equipmentOverlay = true;
                var pieceType = type.GetNestedType("DungeonEquipRow", BindingFlags.NonPublic);
                var statType = type.GetNestedType("DungeonStat", BindingFlags.NonPublic);
                var stat = Activator.CreateInstance(statType, true);
                statType.GetField("kind", Members).SetValue(stat, "attack"); statType.GetField("value", Members).SetValue(stat, 47);
                var piece = Activator.CreateInstance(pieceType, true);
                pieceType.GetField("templateId", Members).SetValue(piece, "fixture-weapon");
                pieceType.GetField("slot", Members).SetValue(piece, "weapon"); pieceType.GetField("itemLevel", Members).SetValue(piece, 85);
                pieceType.GetField("mainStat", Members).SetValue(piece, stat); pieceType.GetField("substats", Members).SetValue(piece, Array.CreateInstance(statType, 0));
                var inventory = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
                var browser = inventory.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
                return (Task)type.GetMethod("InspectDungeonEquipment", Members).Invoke(navigation,
                    new object[] { piece, (RectTransform)anchor.transform, hold, browser, new Labels() });
            }
            IEnumerable<BindingMap> Tooltips() => root.transform.Cast<Transform>().Where(child => child.gameObject.activeSelf && child != anchor.transform)
                .Select(child => child.GetComponent<BindingMap>()).Where(map => map);
            internal int ActiveTooltips() => Tooltips().Count();
            internal BindingMap Tooltip() => Tooltips().Single();
            public void Dispose()
            {
                foreach (var hold in holds) hold.Dispose();
                if (equipmentOverlay) typeof(BattleOnlineLaunch).GetMethod("ClearDungeon", Static).Invoke(null, new object[] { "owned-equipment" });
                windows.Dispose(); Owner.Dispose(); http.Dispose(); Object.DestroyImmediate(root);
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
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                RequestToken = ct; Requests.Add(request.RequestUri.AbsolutePath);
                Assert.That(request.Headers.Authorization?.Scheme, Is.EqualTo("Bearer"));
                if (delayed) using (ct.Register(() => response.TrySetCanceled())) await response.Task;
                ct.ThrowIfCancellationRequested();
                string json = request.RequestUri.AbsolutePath switch
                {
                    "/api/inventory/growth" => "{\"gold\":252423,\"items\":[{\"itemId\":\"ma_m8011\",\"quantity\":17}]}",
                    "/api/inventory/equipment" => "{\"materials\":{\"gold\":252423,\"items\":[{\"kind\":\"ma_est2e\",\"quantity\":87}]}}",
                    _ => throw new InvalidDataException("Unexpected owned-balance route.")
                };
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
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
