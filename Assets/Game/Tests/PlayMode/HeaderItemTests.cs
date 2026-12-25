#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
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
