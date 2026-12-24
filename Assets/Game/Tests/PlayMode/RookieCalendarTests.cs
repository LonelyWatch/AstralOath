#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Assets = global::AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class RookieCalendarTests
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/RookieCalendar.prefab";

        private sealed class Content : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
                => Task.FromResult(Assets.LoadAssetAtPath<T>(address == HomeWindow.Address ?
                    "Assets/Game/Modules/Home/Res/Prefab/HomeWindow.prefab" : Page));
        }

        private static RookieState Days(int count, bool due)
        {
            var names = new[]{"icon_ma_m8021","token_ticket_rare","ma_moragora1","icon_eq_stone_equip_2","token_gold",
                "icon_ma_gradejump_1","sp_promotion_5starbox","icon_ma_m8031","ma_moragora1","token_ticket_rare",
                "icon_eq_stone_equip_2","token_crystal","icon_ma_awakenjump_1","sp_promotion_5starbox"};
            var amounts = new[]{10,30,10,12,300000,1,1,4,10,30,12,500,1,1};
            var calendar = new RookieState
            {
                serviceDay = "2026-12-10", rank = 9, canClaim = due, claimedDays = count, loginDays = count, completed = count == 14,
                rewards = names.Select((icon,i) => new RookieReward
                {
                    day = i + 1, icon = icon, itemId = icon, name = icon, kindLabel = "Item", quantity = amounts[i], claimed = i < count,
                    requiredRank = Math.Max(1, Math.Min(24, i * 4)), rarity = new[]{3,3,3,4,1,5,5,4,3,3,4,3,5,5}[i]
                }).ToArray(),
                streakRewards = new[]
                {
                    new RookieReward { icon="token_light", quantity=1, rarity=3 },
                    new RookieReward { icon="token_ticket_rare_2", quantity=20, rarity=3 }
                }
            };
            return calendar;
        }

        [Test]
        public void LostResponseReconcilesWithoutIssuingAgain()
        {
            int read = 0, sent = 0, refresh = 0;
            var result = RookieCalendarSession.OpenAsync(true, default,
                () => Task.FromResult(++read == 1 ? Days(2,true) : Days(3,false)),
                day => { sent++; throw new IOException("network_unavailable"); }, () => refresh++).GetAwaiter().GetResult();
            Assert.That((read,sent,refresh,result.Highlight), Is.EqualTo((2,1,1,3)));
        }

        [Test]
        public void NoExtraDeliveryForPreviewCompletedOrRankLockedDay()
        {
            int reads = 0;
            var state = Days(2, false);
            RookieState Check(bool automatic) => RookieCalendarSession.OpenAsync(automatic,
                default, () => Task.FromResult(state), day => { reads++; return Task.FromResult(state); },
                () => Assert.Fail("Preview cannot issue mail.")).GetAwaiter().GetResult().State;
            Assert.That(Check(true), Is.Null);
            Assert.That(Check(false), Is.SameAs(state));
            state = Days(14,false);
            Assert.That(Check(false), Is.Null);
            Assert.That(reads, Is.Zero);
            var result = RookieCalendarSession.OpenAsync(true, default, () => Task.FromResult(Days(2,true)),
                day => { var next = Days(2,false); next.loginDays++; return Task.FromResult(next); },
                () => Assert.Fail("Rank-locked reward has not been sent.")).GetAwaiter().GetResult();
            Assert.That(result.Highlight, Is.Zero);
            Assert.That(result.State.loginDays, Is.EqualTo(3));
        }

        [UnityTest, Timeout(20000)]
        public IEnumerator ClaimAndPreviewUseTheSameCalendar()
        {
            var labels = JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"]
                .ToDictionary(r => (string)r["key"],r => (string)r["text"]);
            var locale = new LocaleService(new Dictionary<string,IReadOnlyDictionary<string,string>> {["zh"]=labels},"zh","ja","ja");
            var registry = new UIViewRegistry();
            registry.Register<RookieCalendar>();
            registry.Register<HomeWindow>();
            var assets = new Content();
            var root = new GameObject("RookieTest", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            try
            {
                using var owner = new BindingScope(default);
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920,1080);
                scaler.matchWidthOrHeight = 1;
                var art = Assets.LoadAssetAtPath<RookieRewardArt>("Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
                var home = registry.CreateAsync<HomeWindow>(assets,root.transform,owner).GetAwaiter().GetResult();
                new HomeWindowBinder(home,locale,_ => Task.CompletedTask,_ => Task.CompletedTask,_ => Task.CompletedTask,null)
                    .OpenAsync(owner).GetAwaiter().GetResult();
                var view = registry.CreateAsync<RookieCalendar>(assets, root.transform, owner).GetAwaiter().GetResult();
                var data = Days(3,false);
                data.loginDays=4;
                data.consecutiveDays=4;
                foreach(var bonus in data.streakRewards)bonus.requiredRank=data.rewards[3].requiredRank;
                int closed = 0;
                new RookieCalendarBinder().Open(view, data, art, locale, owner, () => closed++, 3);
                var map = view.Root.GetComponent<BindingMap>();
                var day = map.Require<BindingMap>("day3");
                var stamp = day.Require<GameObject>("stamp");
                Assert.That(stamp.activeSelf, Is.False);
                var effect = map.Require<MerurinClaimEffect>("claimEffect");
                Assert.That(effect.transform.parent, Is.EqualTo(day.transform.parent));
                Assert.That(effect.transform.GetSiblingIndex(), Is.EqualTo(day.transform.GetSiblingIndex() + 1));
                var notice = map.Require<GameObject>("sent");
                var content = day.Require<CanvasGroup>("content");
                Assert.That(notice.activeSelf, Is.False);
                Assert.That(content.alpha, Is.EqualTo(1));
                yield return new WaitUntil(() => stamp.activeSelf);
                yield return null;
                Assert.That(content.alpha, Is.LessThan(1));
                Assert.That(notice.activeSelf, Is.False);
                yield return new WaitUntil(() => notice.activeSelf);
                Assert.That(GameToast.ForInstance(notice).Message.text, Is.EqualTo(locale.Resolve("rookie.sent")));
                Assert.That(map.Require<BindingMap>("day4").Require<GameObject>("stamp").activeSelf, Is.False);
                Assert.That(map.Require<BindingMap>("day5").Require<GameText>("quantity").text, Is.EqualTo("300,000"));
                var hold = day.Require<GameButton>("inspect").GetComponent<GameLongPress>();
                var press = new PointerEventData(EventSystem.current) { pointerId = 1, eligibleForClick = true };
                hold.OnPointerDown(press);
                yield return new WaitForSecondsRealtime(.65f);
                var tip = map.Require<BindingMap>("itemTooltip");
                Assert.That(tip.Require<GameText>("tooltipName").text, Is.EqualTo(data.rewards[2].name));
                Assert.That(tip.Require<Image>("tooltipIcon").sprite, Is.EqualTo(art.Icon(data.rewards[2].icon)));
                var panel = tip.Require<RectTransform>("tooltipPanel");
                var icon = day.Require<Image>("icon").rectTransform;
                var origin = (RectTransform)panel.parent;
                var rect = RectTransformUtility.CalculateRelativeRectTransformBounds(origin, panel);
                var center = origin.InverseTransformPoint(icon.TransformPoint(icon.rect.center));
                Assert.That(rect.min.x, Is.GreaterThan(center.x));
                Assert.That(Mathf.Abs(rect.center.y - center.y), Is.LessThan(panel.rect.height * .18f));
                hold.OnPointerUp(press);
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(tip.gameObject.activeSelf, Is.False);
                Assert.That(press.eligibleForClick, Is.False);
                if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR")))
                {
                    // 01-50-26 at 00:53 has the first three stamps and no reward toast.
                    var deadline=Time.realtimeSinceStartup+5;
                    while(notice.activeInHierarchy && Time.realtimeSinceStartup<deadline)yield return null;
                    yield return MailPresentationTests.Frame(root,"2348x1320RookieCalendar",2348,1320,"ASTRAL_RECORD_CAPTURE_DIR");
                }
                var hint=map.Require<RectTransform>("rankWarning");
                Assert.That(hint.gameObject.activeSelf,Is.True);
                var fourth=(RectTransform)map.Require<BindingMap>("day4").transform;
                Assert.That(hint.anchoredPosition.x,Is.EqualTo(fourth.anchoredPosition.x).Within(1));
                // Reference centre-to-centre gap is 121 px on the 1320px recording.
                Assert.That(hint.anchoredPosition.y-fourth.anchoredPosition.y,Is.EqualTo(99f).Within(1));
                var locked=map.Require<BindingMap>("bonus1");
                Assert.That(locked.Require<CanvasGroup>("content").alpha,Is.InRange(.08f,.11f));
                Assert.That(locked.Require<GameButton>("inspect").IsInteractable(),Is.True);
                Assert.That(map.Require<BindingMap>("day4").Require<CanvasGroup>("content").alpha,Is.EqualTo(1));
                map.Require<GameButton>("confirm").onClick.Invoke();
                Assert.That(closed, Is.EqualTo(1));

                using var preview=new BindingScope(default);
                var eligible=registry.CreateAsync<RookieCalendar>(assets,root.transform,preview).GetAwaiter().GetResult();
                data.rank=data.rewards[3].requiredRank;
                new RookieCalendarBinder().Open(eligible,data,art,locale,preview,()=>{},0);
                var live=eligible.Root.GetComponent<BindingMap>();
                Assert.That(live.Require<RectTransform>("rankWarning").gameObject.activeSelf,Is.False);
                Assert.That(live.Require<BindingMap>("bonus1").Require<CanvasGroup>("content").alpha,Is.EqualTo(1));
            }
            finally { Object.Destroy(root); }
        }

        [Test]
        public void BoxesUseServerCandidatesAndSendOnlyTheChoiceAndRetryId()
        {
            foreach(var id in new[]{"heroTicket45","heroTicket5","artifactTicket5","sp_herobox_3","sp_artibox_3"})
            {
                using var local=new HeroInventoryApi(new Uri("http://127.0.0.1"),_=>throw new InvalidOperationException(),default);
                // A pre-cancelled owner lets us exercise the item allowlist without a transport.
                Assert.Throws<OperationCanceledException>(()=>local.RedeemChoiceAsync(id,
                    new ChoiceBoxRequest{requestId=Guid.NewGuid().ToString("N"),templateId="random"},new CancellationToken(true)).GetAwaiter().GetResult());
                Assert.Throws<ArgumentException>(()=>local.RedeemChoiceAsync(id,
                    new ChoiceBoxRequest{requestId=Guid.NewGuid().ToString("N"),templateId="c1095"},default).GetAwaiter().GetResult());
            }
            using (var choiceApi = new HeroInventoryApi(new Uri("http://127.0.0.1"), _ => throw new InvalidOperationException(), default))
            {
                Assert.Throws<OperationCanceledException>(() => choiceApi.RedeemChoiceAsync("moonlight_hero_choice",
                    new ChoiceBoxRequest { requestId = Guid.NewGuid().ToString("N"), templateId = "c2007" },
                    new CancellationToken(true)).GetAwaiter().GetResult());
                Assert.Throws<ArgumentException>(() => choiceApi.RedeemChoiceAsync("moonlight_hero_choice",
                    new ChoiceBoxRequest { requestId = Guid.NewGuid().ToString("N"), templateId = "random" },
                    default).GetAwaiter().GetResult());
            }
            var options = JsonUtility.FromJson<ChoiceBoxOptions>(
                "{\"itemId\":\"rookie_hero_choice\",\"kind\":\"hero\",\"quantity\":1,\"templateIds\":[\"c1095\"]}");
            Assert.That(options.templateIds.Single(), Is.EqualTo("c1095"));
            var request = new ChoiceBoxRequest { requestId = Guid.NewGuid().ToString("N"), templateId = options.templateIds[0] };
            var fields = JObject.Parse(JsonUtility.ToJson(request)).Properties().Select(p => p.Name);
            CollectionAssert.AreEquivalent(new[] { "requestId", "templateId" }, fields);
            using var api = new HeroInventoryApi(new Uri("http://127.0.0.1"), _ =>
                throw new InvalidOperationException("Invalid request reached the network."), default);
            Assert.Throws<ArgumentException>(() => api.FetchChoicesAsync("../growth", default).GetAwaiter().GetResult());
            request.requestId = Guid.Empty.ToString("N");
            Assert.Throws<ArgumentException>(() => api.RedeemChoiceAsync(options.itemId, request, default).GetAwaiter().GetResult());
        }

        [Test]
        public void AllFourteenDaysAndBothStreakItemsAreInspectable()
        {
            var root = Assets.LoadAssetAtPath<GameObject>(Page);
            Assert.That(root, Is.Not.Null, "No separate new player calendar registered");
            var page = root.GetComponent<BindingMap>();
            for (int i = 1; i <= 16; i++)
            {
                var cell = page.Require<BindingMap>(i <= 14 ? "day" + i : "bonus" + (i - 14));
                cell.Require<GameButton>("inspect");
                cell.Require<Image>("icon");
                cell.Require<GameText>("quantity");
                if (i > 14) continue;
                cell.Require<GameText>("rank");
                cell.Require<GameText>("day");
                cell.Require<GameObject>("stamp");
            }
            page.Require<GameButton>("confirm");
            page.Require<BindingMap>("itemTooltip");
            page.Require<MerurinClaimEffect>("claimEffect");
        }
    }
}
#endif
