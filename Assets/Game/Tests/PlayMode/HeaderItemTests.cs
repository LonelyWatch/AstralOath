#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.Home;
using AstralOath.Client.Mail;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class HeaderItemTests
    {
        [UnityTest]
        public IEnumerator HeaderShowsOnlyLiveBarsAndCountsDownWhileHeld()
        {
            var template = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/ItemTooltip.prefab");
            var config = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json");
            var labels = JObject.Parse(config.text)["rows"].ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            var canvas = new GameObject("Header", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            var camera = new GameObject("HeaderCamera", typeof(Camera)).GetComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            var target = RenderTexture.GetTemporary(2464, 1200, 24);
            camera.targetTexture = target;
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceCamera;
            canvas.GetComponent<Canvas>().worldCamera = camera;
            var output = Environment.GetEnvironmentVariable("ASTRAL_ENTRY_CAPTURE_DIR");
            double seconds = 0;
            using var session = new MailSession(new MailApi(new Uri("https://localhost/"), _ => throw new InvalidOperationException()), () => seconds);
            using var owner = new BindingScope(default);
            try
            {
                var binder = new HeaderItemBinder(owner, () => Task.FromResult(template), key => labels[key], session);
                var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/AccountHeader.prefab");
                var header = Object.Instantiate(source, canvas.transform, false).GetComponent<BindingMap>();
                header.gameObject.SetActive(true);
                AccountHeader.ShowPage(header, AccountHeaderPage.Home);
                binder.BindAccount(header);
                void Set(bool full)
                {
                    AccountHeader.Amount(header, "flags", full ? 8 : 2, 5);
                    AccountHeader.Amount(header, "energy", full ? 360 : 67, 360);
                    session.ApplySummary(new MailSummary { serverUtc = full ? "2026-12-26T00:00:04Z" : "2026-12-26T00:00:00Z",
                        energy = new MailEnergy { balance = full ? 360 : 67, naturalCap = 360, recoverySeconds = 240,
                            nextRecoveryUtc = full ? null : "2026-12-26T00:01:30Z" },
                        balances = new MailBalances { flags = full ? 8 : 2, flagCap = 5, flagRecoverySeconds = 3600,
                            nextFlagUtc = full ? null : "2026-12-26T00:40:00Z" } });
                }
                Set(false);
                yield return null;
                GameLongPress Hold(string key) => header.Require<GameObject>(key + "Token").GetComponent<BindingMap>()
                    .Require<GameButton>("button").GetComponent<GameLongPress>();
                var pointer = new PointerEventData(EventSystem.current) { pointerId = 1, eligibleForClick = true };
                Hold("energy").OnPointerDown(pointer);
                yield return new WaitForSecondsRealtime(.35f);
                var tip = canvas.transform.GetChild(canvas.transform.childCount - 1).GetComponent<BindingMap>();
                var time = tip.Require<GameText>("recoveryText");
                Assert.That(time.gameObject.activeInHierarchy, Is.True);
                Assert.That(time.text, Is.EqualTo("下次补充：1分 30秒"));
                var clock = tip.Require<Image>("recoveryClock");
                Assert.That(clock.sprite, Is.Not.Null);
                void CheckClockBounds()
                {
                    Canvas.ForceUpdateCanvases();
                    time.ForceMeshUpdate();
                    var card = tip.Require<RectTransform>("tooltipPanel");
                    var top = RectTransformUtility.CalculateRelativeRectTransformBounds(canvas.transform, card);
                    Assert.That(top.max.y, Is.GreaterThan(500), "从顶栏长按应在上方显示卡片");
                    var textMin = card.InverseTransformPoint(time.transform.TransformPoint(time.textBounds.min));
                    var textMax = card.InverseTransformPoint(time.transform.TransformPoint(time.textBounds.max));
                    var icon = RectTransformUtility.CalculateRelativeRectTransformBounds(card, clock.rectTransform);
                    Assert.That(icon.max.x, Is.LessThan(textMin.x), "秒表不能遮住文字");
                    Assert.That(icon.min.y, Is.GreaterThan(card.rect.yMin + 8), "秒表不能伸出卡片");
                    Assert.That(textMax.x, Is.LessThan(card.rect.xMax - 8), "倒数不能伸出卡片");
                    Assert.That(Mathf.Abs((textMax.x + icon.min.x) * .5f - card.rect.center.x), Is.LessThan(6));
                }
                CheckClockBounds();
                Assert.That(tip.GetComponentsInChildren<Graphic>(true).Any(g => g.raycastTarget), Is.False);
                Image[] Bars() => header.GetComponentsInChildren<Image>().Where(i => i.name == "RecoveryFill").ToArray();
                Assert.That(Bars().Length, Is.EqualTo(2));
                Assert.That(Bars().All(i => i.rectTransform.rect.width > 1 && !i.raycastTarget), Is.True);
                UiProof.Save(canvas.GetComponent<Canvas>(), output, "Recovery");
                seconds += 2;
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(time.text, Is.EqualTo("下次补充：1分 28秒"));
                Hold("energy").OnPointerUp(pointer);
                Hold("flags").OnPointerDown(pointer);
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(time.text, Is.EqualTo("下次补充：39分 58秒"));
                CheckClockBounds();
                UiProof.Save(canvas.GetComponent<Canvas>(), output, "FlagTick");
                Set(true);
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(Bars(), Is.Empty);
                Assert.That(time.text, Is.EqualTo("补充时间：60分 0秒"));
                Assert.That(tip.Require<GameText>("tooltipOwned").text, Is.EqualTo("目前持有8个"));
                CheckClockBounds();
                UiProof.Save(canvas.GetComponent<Canvas>(), output, "FlagFull");
                Hold("flags").OnPointerUp(pointer);
                Hold("crystals").OnPointerDown(pointer);
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(time.gameObject.activeInHierarchy, Is.False);
                Hold("crystals").OnPointerUp(pointer);
                owner.Dispose();
                yield return null;
                Assert.That(header.GetComponentsInChildren<Image>(true).Any(i => i.name == "RecoveryFill"), Is.False);
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(camera.gameObject);
                Object.Destroy(canvas);
            }
        }

        [UnityTest]
        public IEnumerator HeaderHoldsShowLiveAmountsAndPreserveShortClicks()
        {

            var template = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/ItemTooltip.prefab");
            var config = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json");
            var labels = JObject.Parse(config.text)["rows"].ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            var canvas = new GameObject("Header", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            try
            {
                using var owner = new BindingScope(default);
                Func<Task<GameObject>> load = () => Task.FromResult(template);
                Func<string,string> resolve = key => labels[key];
                var binder = new HeaderItemBinder(owner, load, resolve);
                BindingMap Hook(string module, string prefab, Action<BindingMap> bind)
                {
                    var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/" + module + "/Res/Prefab/" + prefab + ".prefab");
                    var view = Object.Instantiate(source, canvas.transform, false).GetComponent<BindingMap>();
                    bind(view);
                    return view;
                }
                var header = Hook("Home", "AccountHeader", binder.BindAccount);
                header.gameObject.SetActive(true);
                var energy = header.Require<GameObject>("energyToken").GetComponent<BindingMap>();
                energy.gameObject.SetActive(true);
                var button = energy.Require<GameButton>("button");
                var hold = button.GetComponent<GameLongPress>();
                int buys = 0;
                button.onClick.AddListener(() => ++buys);
                var pointer = new PointerEventData(EventSystem.current) { pointerId = 1, eligibleForClick = true };
                hold.OnPointerDown(pointer);
                hold.OnPointerUp(pointer);
                if (pointer.eligibleForClick) button.OnPointerClick(pointer);
                Assert.That(buys, Is.EqualTo(1));
                foreach (var amount in new[] { "8", "139" })
                {
                    energy.Require<GameText>("value").text = amount + "<color=#888888>/183</color>";
                    pointer.eligibleForClick = true;
                    hold.OnPointerDown(pointer);
                    yield return new WaitForSecondsRealtime(.25f);
                    var tip = canvas.transform.GetChild(canvas.transform.childCount - 1).GetComponent<BindingMap>();
                    Assert.That(tip.gameObject.activeInHierarchy, Is.True);
                    Assert.That(tip.Require<GameText>("tooltipName").text, Is.EqualTo("行动力"));
                    Assert.That(tip.Require<GameText>("tooltipOwned").text, Is.EqualTo("目前持有" + amount + "个"));
                    Assert.That(tip.Require<Image>("tooltipIcon").sprite, Is.EqualTo(energy.Require<Image>("icon").sprite));
                    Assert.That(tip.GetComponentsInChildren<Graphic>(true).Any(graphic => graphic.raycastTarget), Is.False);
                    hold.OnPointerUp(pointer);
                    Assert.That(pointer.eligibleForClick, Is.False);
                    Assert.That(tip.gameObject.activeSelf, Is.False);
                }
                var summon = Hook("Summon", "SummonWindow", map => binder.BindSummon(map, () => "epicBookmarks"));
                foreach (string key in new[] { "transmitBalance", "moonBalance", "mysticBalance", "balance", "skyBalance" })
                    Assert.That(summon.Require<GameText>(key).transform.parent.GetComponent<GameLongPress>(), Is.Not.Null, key);
                var shop = Hook("Shop", "ShopWindow", binder.BindShop);
                Assert.That(shop.Require<GameButton>("goldShop").GetComponent<GameLongPress>(), Is.Not.Null);
                Assert.That(shop.Require<BindingMap>("currency.voucher").GetComponent<GameLongPress>(), Is.Not.Null);
                var mail = Hook("Mail", "MailWindow", binder.BindMail);
                Assert.That(mail.Require<GameText>("gold").transform.parent.GetComponent<GameLongPress>(), Is.Not.Null);
                var bag = Hook("Home", "HeroInventory", binder.BindEnhancement);
                foreach (string key in new[] { "gearEnhancement", "artifactEnhancement" })
                    Assert.That(bag.Require<BindingMap>(key).Require<GameText>("balance").GetComponent<GameLongPress>(), Is.Not.Null);
                owner.Dispose();
                Assert.That(hold.Held, Is.Null);
            }
            finally { Object.Destroy(canvas); }
        }
    }
}
#endif
