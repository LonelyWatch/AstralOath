#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed partial class HeroInventoryOnlineTests
    {
        [UnityTest]
        public IEnumerator BagArtifactLockSubmitsOnceWithoutDialogAndRecoversOnFailure()
        {
            using var scope = new BindingScope(default);
            var response = new TaskCompletionSource<string>();
            int requests = 0;
            Task<string> Hold(CancellationToken token)
            {
                ++requests;
                token.Register(() => response.TrySetCanceled());
                return response.Task;
            }
            using var api = new ArtifactInventoryApi(new System.Uri("http://127.0.0.1:7728"), Hold, scope.Token);
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var open = OpenBagWithOneArtifact(scope, api, art, art.Catalog.Templates.First().Id);
            yield return Wait(() => open.IsCompleted, "Bag did not open.");
            var map = open.GetAwaiter().GetResult();
            var button = map.Require<GameButton>("artifactAction_lock");
            var sell = map.Require<GameButton>("artifactAction_sell");
            Click(map, "artifactAction_lock");
            Assert.That(map.Require<GameObject>("artifactConfirmation").activeSelf, Is.False);
            Assert.That(button.FeedbackSound, Is.EqualTo(GameUiFeedback.Sound.Silent));
            Assert.That(button.interactable || sell.interactable, Is.False);
            button.onClick.Invoke();
            Assert.That(requests, Is.EqualTo(1));
            response.SetException(new System.IO.IOException("Simulated lost lock reply."));
            yield return Wait(() => button.interactable, "Lock did not recover after a failed write.");
            Assert.That(map.Require<GameObject>("artifactConfirmation").activeSelf, Is.False);
            Assert.That(map.Require<Image>("artifactLockOff").enabled && sell.interactable, Is.True);
            Assert.That(map.Require<GameText>("artifactStatus").gameObject.activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator BagArtifactLockPlaysOneRecordedCueForEachConfirmedState()
        {
            using var scope = new BindingScope(default);
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var template = art.Catalog.Templates.First().Id;
            var account = new HeroInventorySnapshot { capacity = 1000, used = 1, heroes = new[] {
                new HeroInventoryItem { instanceId = "hero", templateId = "c1001", level = 1, stars = 3 } } };
            var inventory = new ArtifactInventorySnapshot { capacity = 400, used = 1,
                materials = new ArtifactInventoryMaterials(), artifacts = new[] {
                    new ArtifactInventoryItem { instanceId = "target", templateId = template } } };
            int requests = 0;
            Task<string> LoseReply(CancellationToken _)
            {
                // The local authority fixture commits each operation and the write reply fails.
                // A single readback can prove the state without sending a second mutation.
                ++requests;
                inventory.artifacts[0] = new ArtifactInventoryItem
                    { instanceId = "target", templateId = template, locked = requests == 1 };
                return Task.FromException<string>(new System.IO.IOException("Simulated lost reply."));
            }
            using var api = new ArtifactInventoryApi(new System.Uri("http://127.0.0.1:7728"), LoseReply, scope.Token);
            var open = OpenArtifactMaterialReview(false, scope, api, art, account, inventory);
            yield return Wait(() => open.IsCompleted, "Bag did not open.");
            var page = open.GetAwaiter().GetResult();
            Click(page, "tabArtifacts");
            var canvas = page.GetComponentInParent<Canvas>().rootCanvas;
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Game/Common/Res/Sounds/UiItemLock.wav");
            Assert.That(clip, Is.Not.Null);
            canvas.gameObject.AddComponent<GameUiFeedback>().ConfigureAdditionalCues(
                new GameUiFeedback.SoundCue(GameUiFeedback.Sound.ItemLock, clip));
            var provider = typeof(UiAudioPlayback).GetProperty("AcquireClipLease");
            var previous = (System.Func<AudioClip, System.Action>)provider.GetValue(null);
            int cues = 0;
            UiAudioPlayback.AcquireClipLease = source =>
            {
                if (source == clip) ++cues;
                return previous?.Invoke(source);
            };
            try
            {
                foreach (bool locked in new[] { true, false })
                {
                    Click(page, "artifactAction_lock");
                    yield return Wait(() => page.Require<GameButton>("artifactAction_lock").interactable,
                        "Lock command did not settle.");
                    Assert.That(page.Require<GameObject>("artifactConfirmation").activeSelf, Is.False);
                    Assert.That(page.Require<Image>("artifactLockOn").enabled, Is.EqualTo(locked));
                    var glyph = page.Require<Image>(locked ? "artifactLockOn" : "artifactLockOff");
                    Canvas.ForceUpdateCanvases();
                    Assert.That(glyph.rectTransform.rect.height / ((RectTransform)glyph.transform.parent).rect.height,
                        Is.GreaterThan(.65f), "The lock glyph must remain legible in both states.");
                    Assert.That(page.Require<Image>("artifactSellGlyph").color.a, Is.EqualTo(1f),
                        "Only the button state should dim the sell icon.");
                    Assert.That(VisibleRows(page, "artifactItems").Single().Require<Image>("artifactCardLock").enabled,
                        Is.EqualTo(locked));
                    Assert.That(page.Require<GameButton>("artifactAction_sell").interactable, Is.EqualTo(!locked));
                    Assert.That(requests, Is.EqualTo(locked ? 1 : 2));
                    Assert.That(cues, Is.EqualTo(requests));
                }
            }
            finally { UiAudioPlayback.AcquireClipLease = previous; }
        }

        [UnityTest]
        public IEnumerator BagArtifactSaleShowsBothProceedsAndCancelDoesNotSubmit()
        {
            using var scope = new BindingScope(default);
            int requests = 0;
            Task<string> Reject(CancellationToken _) { ++requests; throw new System.IO.IOException("Unexpected sale."); }
            using var api = new ArtifactInventoryApi(new System.Uri("http://127.0.0.1:7728"), Reject, scope.Token);
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var item = art.Catalog.Templates.First(t => t.SellPowder > 0);
            var open = OpenBagWithOneArtifact(scope, api, art, item.Id);
            yield return Wait(() => open.IsCompleted, "Bag did not open.");
            var map = open.GetAwaiter().GetResult();
            Click(map, "artifactAction_sell");
            var sale = map.Require<BindingMap>("artifactSaleConfirm");
            Assert.That(sale.gameObject.activeInHierarchy, Is.True);
            Assert.That(map.Require<GameText>("artifactConfirmText").gameObject.activeInHierarchy, Is.False);
            Assert.That(sale.Require<GameText>("title").text, Is.EqualTo("出售"));
            yield return new WaitForSecondsRealtime(.25f);
            yield return Capture("artifact-sale", 1478, 720);
            yield return Capture("artifact-sale-single", 2348, 1320);
            Assert.That(sale.Require<GameText>("body").text, Is.EqualTo("确定要出售选中的1件道具？"));
            var tools = map.Require<BindingMap>("artifactSaleRewards");
            Assert.That(tools.Require<GameText>("goldAmount").text, Is.EqualTo(item.SellGold.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)));
            Assert.That(tools.Require<GameText>("powderAmount").text, Is.EqualTo(item.SellPowder.ToString()));
            var powder = tools.Require<GameButton>("powder");
            var tile = (RectTransform)powder.transform;
            var body = sale.Require<GameText>("body").rectTransform;
            Assert.That(body.TransformPoint(body.rect.center).y, Is.GreaterThan(tile.TransformPoint(tile.rect.max).y),
                "The confirmation question must stay above both reward cells.");
            var gesture = powder.GetComponent<GameLongPress>();
            var press = new PointerEventData(EventSystem.current) { pointerId = 1 };
            gesture.OnPointerDown(press);
            yield return new WaitForSecondsRealtime(.3f);
            var tooltip = tools.Require<BindingMap>("tooltip");
            Assert.That(tooltip.Require<GameText>("tooltipName").text, Is.EqualTo("知识粉末"));
            yield return Capture("artifact-sale-powder",2348,1320);
            gesture.OnPointerUp(press);
            yield return Wait(() => !tooltip.gameObject.activeSelf, "Release must hide the powder tooltip.");
            Click(sale, "cancel");
            yield return Wait(() => !map.Require<GameObject>("artifactConfirmation").activeSelf, "Sale did not close.");
            Assert.That(requests, Is.Zero);
            Assert.That(map.Require<GameText>("artifactTitle").text, Is.EqualTo(item.Name));
        }

        [UnityTest]
        public IEnumerator ArtifactBagBatchSaleSkipsLockedAndWornAndCancelsWithoutSubmitting()
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var account = new HeroInventorySnapshot { heroes = new[] {
                new HeroInventoryItem { instanceId = "worn", templateId = "c1001", level = 1, stars = 3 } }, used = 1, capacity = 1000 };
            var template = art.Catalog.Templates.First(t => t.Stars == 3 && t.SellPowder > 0);
            var inventory = new ArtifactInventorySnapshot { capacity = 100, used = 5,
                materials = new ArtifactInventoryMaterials(), artifacts = Enumerable.Range(0, 5).Select(index =>
                    new ArtifactInventoryItem { instanceId = "bag-" + index, templateId = template.Id, locked = index == 3,
                        heroInstanceId = index == 4 ? "worn" : null }).ToArray() };
            using var scope = new BindingScope(default);
            int requests = 0;
            Task<string> Reject(CancellationToken _) { ++requests; throw new System.IO.IOException("Unexpected sale."); }
            using var api = new ArtifactInventoryApi(new System.Uri("http://127.0.0.1:7728"), Reject, scope.Token);
            var open = OpenArtifactMaterialReview(false, scope, api, art, account, inventory);
            yield return Wait(() => open.IsCompleted, "Bag did not open.");
            var page = open.GetAwaiter().GetResult();
            Click(page, "tabArtifacts");
            yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("artifact-bag", 2348, 1320);
            Click(page, "artifactSort");
            yield return new WaitForSecondsRealtime(.25f);
            yield return Capture("artifact-options", 2348, 1320);
            var options = page.Require<BindingMap>("artifactListOptions");
            Assert.That(options.Require<GameText>("order2Text").text, Is.EqualTo("级别"));
            Click(options,"option0");
            Assert.That(VisibleRows(page, "artifactItems").Length, Is.EqualTo(4));
            Click(options,"option0");
            Click(page.Require<BindingMap>("artifactListOptions"), "dismiss");
            yield return new WaitForSecondsRealtime(.25f);
            var tools = page.Require<BindingMap>("artifactSaleTools");
            Click(tools, "manage");
            Assert.That(tools.Require<GameButton>("sell").interactable, Is.False);
            Assert.That(page.Require<GameObject>("artifactDetail").activeSelf, Is.False);
            var rows = VisibleRows(page, "artifactItems");
            Click(rows[3],"artifactCardButton");
            Click(rows[4],"artifactCardButton");
            Assert.That(tools.Require<GameButton>("sell").interactable, Is.False);
            Click(rows[0],"artifactCardButton");
            Assert.That(tools.Require<GameButton>("sell").interactable, Is.True);
            Click(rows[0],"artifactCardButton");
            Assert.That(tools.Require<GameButton>("sell").interactable, Is.False);
            Click(tools, "settings");
            Click(tools, "star3");
            yield return new WaitForSecondsRealtime(.25f);
            yield return Capture("artifact-auto-options", 2348, 1320);
            Click(tools, "dismiss");
            Click(tools, "auto");
            yield return new WaitForSecondsRealtime(.25f);
            yield return Capture("artifact-selected", 2348, 1320);
            Assert.That(tools.Require<GameText>("count").text, Does.Contain("3"));
            Click(tools, "sell");
            var sale = page.Require<BindingMap>("artifactSaleConfirm");
            yield return new WaitForSecondsRealtime(.25f);
            yield return Capture("artifact-sale-batch", 2348, 1320);
            Assert.That(sale.Require<GameText>("body").text, Is.EqualTo("确定要出售选中的3件道具？"));
            var rewards = page.Require<BindingMap>("artifactSaleRewards");
            Assert.That(rewards.Require<GameText>("goldAmount").text, Is.EqualTo((template.SellGold * 3).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)));
            Assert.That(rewards.Require<GameText>("powderAmount").text, Is.EqualTo((template.SellPowder * 3).ToString()));
            Click(sale, "cancel");
            yield return Wait(() => !page.Require<GameObject>("artifactConfirmation").activeSelf, "Sale did not close.");
            Click(tools, "reset");
            Assert.That(tools.Require<GameButton>("sell").interactable, Is.False);
            Assert.That(page.Require<GameObject>("artifactDetail").activeSelf, Is.False);
            Click(tools, "manage");
            Assert.That(requests, Is.Zero);
            Assert.That(VisibleRows(page, "artifactItems").Length, Is.EqualTo(5));
        }

        // 无参数。返回 IEnumerator，双列实绘、缩小及复用后核验星列与徽章的位置，结束后释放本地快照。
        [UnityTest]
        public IEnumerator ArtifactBagStarsFollowTheEmblemAcrossModes()
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var account = new HeroInventorySnapshot { heroes = new[] {
                new HeroInventoryItem { instanceId = "wearer", templateId = "c1001", level = 60, stars = 6 } }, used = 1, capacity = 1000 };
            var ids = new[] { "efw01", "efr02", "efm01", "efh01", "efk02", "efa01", "efr01", "efa07" };
            var inventory = new ArtifactInventorySnapshot { capacity = 300, used = ids.Length,
                materials = new ArtifactInventoryMaterials { gold = 148918046, powder = 233 },
                artifacts = ids.Select((id,i) => new ArtifactInventoryItem
                {
                    instanceId = "artifact-" + i, templateId = id, level = 30, limitBreaks = 5, locked = true,
                    experience = art.Catalog.ExperienceForLevel(30), heroInstanceId = i == 0 ? "wearer" : null
                }).ToArray() };
            using var scope = new BindingScope(default);
            using var api = new ArtifactInventoryApi(new System.Uri("http://127.0.0.1:7728"),
                _ => throw new System.InvalidOperationException("Unexpected artifact request."), scope.Token);
            var open = OpenArtifactMaterialReview(false, scope, api, art, account, inventory);
            yield return Wait(() => open.IsCompleted, "Artifact bag did not open.");
            var page = open.GetAwaiter().GetResult();
            Click(page, "tabArtifacts");
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture("artifact-stars-wide", 2608, 1200);
            yield return Capture("artifact-stars", 1920, 1080);
            yield return Capture("artifact-stars-narrow", 1400, 1080);
            var options = page.Require<BindingMap>("artifactListOptions");
            // compact（bool）为缩小画面状态。返回 void，验证间距、轴心以及最后一次布局后的星星数量。
            void CheckStars(bool compact)
            {
                Canvas.ForceUpdateCanvases();
                var rows = VisibleRows(page, "artifactItems");
                Assert.That(rows.Length, Is.AtLeast(2));
                foreach (var row in rows.Take(2))
                {
                    var root = (RectTransform)row.transform;
                    var emblem = row.Require<Image>("artifactCardPortrait").rectTransform;
                    var stars = Enumerable.Range(0, 5).Select(i => row.Require<Image>("star" + i)).ToArray();
                    Assert.That(stars.All(s => s.enabled), Is.True);
                    var first = stars[0].rectTransform;
                    var last = stars[4].rectTransform;
                    float pitch = (last.anchoredPosition.x - first.anchoredPosition.x) / 4;
                    Assert.That((last.anchoredPosition.x + first.anchoredPosition.x) / 2, Is.EqualTo(emblem.anchoredPosition.x).Within(.1f));
                    // 参考图中 640 像素宽的卡片，五星的首尾中心相距约 106 像素。
                    Assert.That(pitch / root.rect.width, Is.EqualTo(compact ? .059f : 106f / (4 * 640)).Within(.001f));
                    if (!compact)
                        Assert.That(-first.anchoredPosition.y / root.rect.height, Is.EqualTo(.34f).Within(.005f));
                    var badge = (RectTransform)row.Require<BindingMap>("artifactCardBadge").transform;
                    Assert.That(badge.rect.height / root.rect.height, Is.EqualTo(compact ? .176f : .234f).Within(.002f));
                    Assert.That(badge.anchoredPosition.y / root.rect.height, Is.EqualTo(compact ? .379f : .307f).Within(.002f));
                }
                var top = page.Require<Image>("artifactRarity0").rectTransform;
                var bottom = page.Require<Image>("artifactRarity4").rectTransform;
                float column = (top.anchoredPosition.y - bottom.anchoredPosition.y) / ((RectTransform)top.parent).rect.height;
                Assert.That(column, Is.EqualTo(.2f).Within(.001f));
                var detail = (RectTransform)page.Require<BindingMap>("artifactDetailBadge").transform;
                Assert.That(detail.rect.height / ((RectTransform)detail.parent).rect.height, Is.EqualTo(.077f).Within(.001f));
                var glyph = page.Require<Image>("artifactDetailSkillGlyph").rectTransform;
                var caption = page.Require<GameText>("artifactDetailSkillLabel").rectTransform;
                Assert.That(glyph.TransformPoint(glyph.rect.max).x, Is.LessThanOrEqualTo(caption.TransformPoint(caption.rect.min).x));
            }
            CheckStars(false);
            // 非截图模式也模拟窄屏，按真实列表宽度重新投放卡片，确保名称不会整行被截掉。
            var list = page.Require<ScrollRect>("artifactItems");
            var listRect = (RectTransform)list.transform;
            var prior = listRect.sizeDelta;
            try
            {
                listRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 660);
                Canvas.ForceUpdateCanvases();
                list.onValueChanged.Invoke(list.normalizedPosition);
                CheckStars(false);
                foreach (var row in VisibleRows(page, "artifactItems").Take(2))
                {
                    var label = row.Require<GameText>("artifactCardName");
                    label.ForceMeshUpdate(true, true);
                    Assert.That(label.GetParsedText(), Is.EqualTo(label.text));
                }
            }
            finally
            {
                listRect.sizeDelta = prior;
                list.onValueChanged.Invoke(list.normalizedPosition);
            }
            Click(page, "artifactSort");
            yield return new WaitForSecondsRealtime(.3f);
            Click(options, "option3");
            CheckStars(true);
            Click(options, "option3");
            CheckStars(false);
        }

        [UnityTest]
        public IEnumerator ArtifactBagReferenceSequenceKeepsGradeTiesInInventoryOrder()
        {
            // Dec 19, 15-20-40. The equipped axe is +1 but stays second when sorted by rarity.
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var account = new HeroInventorySnapshot { heroes = new[] {
                new HeroInventoryItem { instanceId = "keeper", templateId = "c2074", level = 1, stars = 5 } }, used = 1, capacity = 1000 };
            var ids = new[] { "ef321", "ef315", "ef312", "ef302", "ef302" };
            var inventory = new ArtifactInventorySnapshot { capacity = 100, used = ids.Length,
                materials = new ArtifactInventoryMaterials { gold = 50805652 },
                artifacts = ids.Select((id,i) => new ArtifactInventoryItem
                {
                    instanceId = "reference-" + i, templateId = id, level = i == 1 ? 1 : 0,
                    heroInstanceId = i == 1 ? "keeper" : null, locked = i == 1
                }).ToArray() };
            using var scope = new BindingScope(default);
            using var api = new ArtifactInventoryApi(new System.Uri("http://127.0.0.1:7728"),
                _ => throw new System.InvalidOperationException("Unexpected artifact request."), scope.Token);
            var open = OpenArtifactMaterialReview(false, scope, api, art, account, inventory);
            yield return Wait(() => open.IsCompleted, "Reference bag did not open.");
            var page = open.GetAwaiter().GetResult();
            Click(page, "tabArtifacts");
            yield return new WaitForSecondsRealtime(.4f);
            var rows = VisibleRows(page,"artifactItems");
            var names = rows.Select(row => row.Require<GameText>("artifactCardName").text).ToArray();
            Click(rows.Single(row => row.Require<GameText>("artifactCardName").text == "绿林图腾"), "artifactCardButton");
            Canvas.ForceUpdateCanvases();
            foreach (var text in new[] {rows[0].Require<GameText>("artifactCardLimit"),page.Require<GameText>("artifactLevel")})
            {
                Assert.That(text.richText,Is.True);
                Assert.That(text.textPreprocessor.PreprocessText(text.text),Does.Contain("<color="));
                text.ForceMeshUpdate(true,true);
                Assert.That(text.GetParsedText(), Is.EqualTo("1/6"), text.name);
                Assert.That(text.textPreprocessor.PreprocessText("Lv. Max / 11"), Does.StartWith("M<color=").And.EndWith("/11</color>"));
                Assert.That(text.textInfo.characterInfo[0].color.r, Is.GreaterThan(text.textInfo.characterInfo[2].color.r));
            }
            var wash = page.Require<Image>("artifactDetailPainting");
            var frame = page.Require<GameObject>("artifactDetail").GetComponent<ArtifactDetailLayout>().Frame;
            // The sliced frame starts 31 source pixels in from each side and 30 from the top.
            var picture = wash.rectTransform;
            var frameRect = frame.rectTransform;
            var lower = frameRect.InverseTransformPoint(picture.TransformPoint(picture.rect.min));
            var upper = frameRect.InverseTransformPoint(picture.TransformPoint(picture.rect.max));
            float unit = frame.pixelsPerUnit * frame.pixelsPerUnitMultiplier;
            Assert.That((lower.x - frameRect.rect.xMin) * unit, Is.InRange(34f, 37f));
            Assert.That((frameRect.rect.xMax - upper.x) * unit, Is.InRange(34f, 37f));
            Assert.That((frameRect.rect.yMax - upper.y) * unit, Is.InRange(34f, 37f));
            Assert.That((lower.y - frameRect.rect.yMin) * unit, Is.InRange(38f, 42f));
            void CheckButtonCaptions()
            {
                Canvas.ForceUpdateCanvases();
                foreach (string key in new[] { "artifactAction_unequip", "artifactChange", "artifactAction_enhance" })
                {
                    var button = page.Require<GameButton>(key);
                    var label = button.GetComponentInChildren<GameText>(true);
                    label.ForceMeshUpdate(true, true);
                    var rect = (RectTransform)button.transform;
                    Vector2 center = rect.InverseTransformPoint(label.transform.TransformPoint(label.textBounds.center));
                    Assert.That(Vector2.Distance(center, rect.rect.center), Is.LessThan(3f), key);
                }
            }
            CheckButtonCaptions();
            Assert.That(rows.All(row => !row.Require<Image>("artifactCardRole").enabled), Is.True);
            Assert.That(page.Require<Image>("artifactDetailClass").enabled, Is.False);
            Assert.That(rows[0].Require<Image>("artifactCardSelection").fillCenter, Is.False);
            yield return Capture("artifact-ref-105", 2348, 1320);
            Click(rows[1], "artifactCardButton");
            CheckButtonCaptions();
            yield return Capture("artifact-equipped", 2348, 1320);
            Click(rows.Last(row => row.Require<GameText>("artifactCardName").text == "迷惑之蛋"), "artifactCardButton");
            yield return Capture("artifact-ref-109", 2348, 1320);
            Click(page, "artifactAction_sell");
            yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("artifact-ref-116", 2348, 1320);
            var rewards = page.Require<BindingMap>("artifactSaleRewards");
            var powder = rewards.Require<GameButton>("powder").GetComponent<GameLongPress>();
            var press = new PointerEventData(EventSystem.current) { pointerId = 1 };
            powder.OnPointerDown(press);
            yield return new WaitForSecondsRealtime(.35f);
            yield return Capture("artifact-ref-119", 2348, 1320);
            powder.OnPointerUp(press);
            yield return new WaitForSecondsRealtime(.2f);
            Click(page.Require<BindingMap>("artifactSaleConfirm"), "cancel");
            yield return Wait(() => !page.Require<GameObject>("artifactConfirmation").activeSelf,"Sale stayed open.");
            // The next frame is after the sale, with three unlocked items. Change only our local snapshot.
            Click(page,"tabHeroes");
            inventory.artifacts = inventory.artifacts.Take(4).ToArray();
            inventory.used = inventory.artifacts.Length;
            inventory.materials.powder = 1;
            Click(page,"tabArtifacts");
            yield return new WaitForSecondsRealtime(.4f);
            Click(page,"artifactSort");
            yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("artifact-ref-125",2348,1320);
            var options = page.Require<BindingMap>("artifactListOptions");
            Click(options,"option3");
            Assert.That(rows[0].Require<Image>("artifactCardSelection").fillCenter, Is.True);
            var compactRank = rows[0].Require<GameText>("artifactCardLimit");
            compactRank.ForceMeshUpdate(true, true);
            Assert.That(compactRank.GetParsedText(), Is.EqualTo("1/6"));
            Click(options,"option3");
            Assert.That(rows[0].Require<Image>("artifactCardSelection").fillCenter, Is.False);
            Click(options,"option0");
            Click(options,"dismiss");
            yield return new WaitForSecondsRealtime(.3f);
            var tools = page.Require<BindingMap>("artifactSaleTools");
            Click(tools,"manage");
            Click(tools,"settings");
            Click(tools,"star3");
            Click(tools,"dismiss");
            Click(tools,"auto");
            yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("artifact-ref-129",2348,1320);
            Click(tools,"settings");
            Click(tools,"star3");
            yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("artifact-ref-133",2348,1320);
            var rules = tools.Require<RectTransform>("rules");
            var panel = rules.GetChild(0).GetComponent<Image>();
            var divider = rules.GetChild(1).GetComponent<Image>();
            Assert.That(panel.sprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(
                "Assets/Game/Common/Res/Textures/Formation/Controls/BoxBlackGold.png")));
            Assert.That(panel.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(panel.rectTransform.rect.width, Is.GreaterThan(rules.rect.width),
                "The outer shadow must not consume part of the opaque menu.");
            Assert.That(rules.GetComponent<Image>().color.a, Is.Zero);
            Assert.That(divider.transform.childCount, Is.EqualTo(2));
            var ornament = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/Formation/Controls/Bar4.png");
            for (int i=0; i<2; ++i)
            {
                var cap = divider.transform.GetChild(i).GetComponent<Image>();
                Assert.That(cap.sprite, Is.SameAs(ornament));
                Assert.That(cap.raycastTarget, Is.False);
                Assert.That(cap.type, Is.EqualTo(Image.Type.Filled));
                Assert.That(cap.fillAmount, Is.InRange(.1f,.2f));
                Assert.That(cap.rectTransform.anchorMin.y, Is.EqualTo(i == 0 ? 1f : 0f));
            }
            Click(tools,"dismiss");
            Click(tools,"sell");
            yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("artifact-ref-141",2348,1320);
            Assert.That(rewards.Require<GameText>("powderAmount").text,Is.EqualTo("3"));
            Assert.That(names,Is.EqualTo(ids.Select(id => art.Catalog.Get(id).Name).ToArray()));
        }

        private async Task<BindingMap> OpenBagWithOneArtifact(BindingScope scope, ArtifactInventoryApi api,
            ArtifactArtCatalog art, string id)
        {
            var account = new HeroInventorySnapshot { capacity = 1000, used = 1, heroes = new[] {
                new HeroInventoryItem { instanceId = "hero", templateId = "c1001", level = 1, stars = 3 } } };
            var inventory = new ArtifactInventorySnapshot { capacity = 400, used = 1,
                materials = new ArtifactInventoryMaterials(), artifacts = new[] {
                    new ArtifactInventoryItem { instanceId = "target", templateId = id } } };
            var page = await OpenArtifactMaterialReview(false, scope, api, art, account, inventory);
            Click(page, "tabArtifacts");
            return page;
        }

        [UnityTest]
        public IEnumerator RosterArtifactLevelStaysOnTheEmblemAtDifferentAspectRatios()
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var template = art.Catalog.Templates.First(item => item.Stars == 4);
            var account = new HeroInventorySnapshot { capacity = 1000, used = 1, heroes = new[] {
                new HeroInventoryItem { instanceId = "hero", templateId = "c1001", level = 1, stars = 3 } } };
            var inventory = new ArtifactInventorySnapshot { capacity = 400, used = 1,
                materials = new ArtifactInventoryMaterials(), artifacts = new[] {
                    new ArtifactInventoryItem { instanceId = "target", templateId = template.Id, level = 13, heroInstanceId = "hero" } } };
            using var scope = new BindingScope(default);
            using var api = new ArtifactInventoryApi(new System.Uri("http://127.0.0.1:7728"),
                _ => throw new System.InvalidOperationException("Unexpected inventory request"), scope.Token);
            var open = OpenArtifactMaterialReview(true, scope, api, art, account, inventory);
            yield return Wait(() => open.IsCompleted, "Roster did not open.");
            var page = open.GetAwaiter().GetResult();
            var original = page.transform.parent;
            var slot = page.Require<BindingMap>("artifactEquipmentSlot");
            var badge = slot.Require<BindingMap>("badge");
            var label = badge.Require<GameText>("label");
            Assert.That(label.text, Is.EqualTo("+13"));
            yield return new WaitForSecondsRealtime(.3f);
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(2464, 1200), new Vector2Int(1536, 960) })
            {
                using var render = new AnchorRenderScope(size);
                page.transform.SetParent(render.Root.transform, false);
                try
                {
                    render.Layer();
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    var icon = render.Corners(page.Require<Image>("artifactSlotImage").rectTransform);
                    var mark = render.Corners(badge.Require<Image>("mark").rectTransform);
                    string folder = System.Environment.GetEnvironmentVariable("ASTRAL_ROSTER_BADGE_CAPTURE");
                    if (!string.IsNullOrEmpty(folder))
                        render.Capture(new AnchorRenderScope.Frame { state = "roster13", crop = render.Crop(new[] { icon, mark }, 35) }, folder, null);
                    var center = (mark[0] + mark[2]) * .5f;
                    var relative = (center - icon[0]) / (icon[2] - icon[0]);
                    // Match the shoulder of the visible hexagon, allowing for the
                    // transparent border in the source Image and the number plate.
                    Assert.That(relative.x, Is.InRange(.83f, .90f), size.ToString());
                    Assert.That(relative.y, Is.InRange(.77f, .87f), size.ToString());
                    Assert.That(mark[2].y, Is.LessThan(icon[2].y));
                    Assert.That(label.isTextTruncated, Is.False);
                }
                finally { page.transform.SetParent(original, false); }
            }
        }

        // 无参数。返回 IEnumerator，挂起强化请求，确认聚光先于回执，失败后原材料和等级保持不变。
        [UnityTest]
        public IEnumerator ArtifactChargePrecedesReceiptAndRestoresRejectedOffer()
        {
            using var scope = new BindingScope(default);
            var response = new TaskCompletionSource<string>();
            int requests = 0;
            Task<string> Hold(CancellationToken token)
            {
                requests++;
                token.Register(() => response.TrySetCanceled());
                return response.Task;
            }
            using var api = new ArtifactInventoryApi(new System.Uri("http://127.0.0.1:7728"), Hold, scope.Token);
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var account = new HeroInventorySnapshot { capacity = 100, used = 1, heroes = new[] {
                new HeroInventoryItem { instanceId = "hero", templateId = "c1001", level = 1, stars = 3 } } };
            var inventory = new ArtifactInventorySnapshot { capacity = 400, used = 1,
                materials = new ArtifactInventoryMaterials { gold = 1000000, epicCharm = 2 },
                artifacts = new[] { new ArtifactInventoryItem { instanceId = "target", templateId = "efk03",
                    level = 1, limitBreaks = 5 } } };
            var open = OpenArtifactMaterialReview(false, scope, api, art, account, inventory);
            yield return Wait(() => open.IsCompleted, "Inventory did not open.");
            var bag = open.GetAwaiter().GetResult();
            Click(bag, "tabArtifacts");
            Click(bag, "artifactAction_enhance");
            var page = bag.Require<BindingMap>("artifactEnhancement");
            yield return new WaitForSecondsRealtime(.3f);
            Click(VisibleRows(page, "candidates").Single(card => card.name == NodeLabel.Format("epicCharm")), "artifactCardButton");
            var cost = page.Require<GameText>("cost").text;
            Click(page, "submit");
            page.Require<GameButton>("submit").onClick.Invoke();
            Assert.That(requests, Is.EqualTo(1));
            Assert.That(page.Require<Image>("material0").enabled, Is.False);
            yield return new WaitForSecondsRealtime(1.65f);
            Assert.That(page.Require<Image>("targetFlash").color.a, Is.LessThan(.2f));
            Assert.That(page.Require<GameText>("cost").text, Is.EqualTo(cost));
            response.SetException(new System.IO.IOException("Simulated lost enhancement receipt."));
            yield return Wait(() => page.Require<Image>("material0").enabled, "The offering was not restored.");
            Assert.That(page.Require<GameText>("status").text, Is.Not.Empty);
            Assert.That(inventory.artifacts[0].level, Is.EqualTo(1));
            Assert.That(inventory.materials.epicCharm, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator ArtifactEnhancementShowsSelectionAndKeepsCurrentExperience()
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var target = art.Catalog.Get("efk03");
            var account = new HeroInventorySnapshot { capacity = 1000, used = 1, heroes = new[] {
                new HeroInventoryItem { instanceId = "hero", templateId = "c1001", level = 1, stars = 3 } } };
            int start = art.Catalog.ExperienceForLevel(18);
            int offset = (art.Catalog.ExperienceForLevel(19) - start) * 45 / 100;
            var inventory = new ArtifactInventorySnapshot { capacity = 400, used = 3,
                materials = new ArtifactInventoryMaterials { gold = 148663236, epicCharm = 10, greaterCharm = 29, lesserCharm = 182 },
                artifacts = new[] {
                    new ArtifactInventoryItem { instanceId = "target", templateId = target.Id, level = 18,
                        experience = start + offset, limitBreaks = 5, locked = true },
                    new ArtifactInventoryItem { instanceId = "spare", templateId = "efw03" },
                    new ArtifactInventoryItem { instanceId = "spare2", templateId = "efm03" } } };
            using var scope = new BindingScope(default);
            using var api = new ArtifactInventoryApi(new System.Uri("http://127.0.0.1:7728"),
                _ => throw new System.InvalidOperationException("Unexpected artifact request"), scope.Token);
            HeroInventoryBinder binder = null;
            var open = OpenArtifactMaterialReview(false, scope, api, art, account, inventory, value => binder = value);
            yield return Wait(() => open.IsCompleted, "Inventory did not open.");
            var bag = open.GetAwaiter().GetResult();
            Click(bag, "tabArtifacts");
            Click(bag, "artifactAction_enhance");
            var page = bag.Require<BindingMap>("artifactEnhancement");
            var original = bag.transform.parent;
            yield return new WaitForSecondsRealtime(.3f);
            var folder = System.Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_FORGE_CAPTURE");
            var provider = typeof(UiAudioPlayback).GetProperty("AcquireClipLease");
            var previous = (System.Func<AudioClip, System.Action>)provider.GetValue(null);
            var cues = new System.Collections.Generic.List<AudioClip>();
            UiAudioPlayback.AcquireClipLease = clip =>
            {
                cues.Add(clip);
                return previous?.Invoke(clip);
            };
            scope.Add(() => UiAudioPlayback.AcquireClipLease = previous);
            var results = new System.Collections.Generic.List<float>();
            foreach (var size in new[] { new Vector2Int(2464,1200), new Vector2Int(1920,1080), new Vector2Int(1536,960) })
            {
                using var render = new AnchorRenderScope(size);
                bag.transform.SetParent(render.Root.transform, false);
                try
                {
                    void CapturePage(string state)
                    {
                        render.Layer();
                        Canvas.ForceUpdateCanvases();
                        if (!string.IsNullOrEmpty(folder))
                            render.Capture(new AnchorRenderScope.Frame { state = state, crop = new Rect(0,0,size.x,size.y) }, folder, null);
                    }
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    yield return null;
                    CapturePage("Empty");
                    float initial = page.Require<RectTransform>("fill").localScale.x;
                    Assert.That(initial, Is.EqualTo(.45f).Within(.001f));
                    for (int i = 0; i < 2; i++)
                        Click(VisibleRows(page, "candidates").Single(card => card.name == NodeLabel.Format("epicCharm")), "artifactCardButton");
                    CapturePage("Added");
                    Assert.That(page.Require<GameText>("experienceGain").text, Does.Contain("EXP"));
                    Assert.That(page.Require<Image>("materialFlash1").color.a, Is.GreaterThan(.9f));
                    Assert.That(page.Require<Image>("previewFill").enabled, Is.True);
                    Assert.That(page.Require<BindingMap>("gainBadge").gameObject.activeSelf, Is.True);
                    Assert.That(page.Require<Image>("nextArrow").enabled, Is.True);
                    yield return new WaitForSecondsRealtime(.32f);
                    CapturePage("Preview");
                    results.Add(page.Require<RectTransform>("fill").localScale.x);
                    Assert.That(page.Require<GameText>("nextRank").text, Is.Not.Empty);
                    Assert.That(page.Require<GameText>("gain").text, Is.Not.Empty);
                    Assert.That(page.Require<GameText>("level").text, Is.EqualTo("+18"));
                    Click(page, "remove1");
                    Click(page, "remove0");
                    CapturePage("Removed");
                    Assert.That(page.Require<Image>("previewFill").enabled, Is.False);
                    Assert.That(page.Require<BindingMap>("gainBadge").gameObject.activeSelf, Is.False);
                    Assert.That(page.Require<Image>("nextArrow").enabled, Is.False);
                    Assert.That(page.Require<GameText>("nextRank").text, Is.Empty);
                    Assert.That(page.Require<GameText>("gain").text, Is.Empty);
                    Assert.That(page.Require<GameText>("cost").text, Is.EqualTo("0"));

                    // Seek only the visual feedback on an already empty tray. No inventory write.
                    if (size.x != 2464) continue;
                    const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    var artifacts = typeof(HeroInventoryBinder).GetField("artifacts", flags).GetValue(binder);
                    var type = artifacts.GetType();
                    type.GetMethod("BeginEnhancementFeedback", flags).Invoke(artifacts, new object[] { 2 });
                    void Seek(float age, string state)
                    {
                        type.GetField("successTime", flags).SetValue(artifacts, Time.unscaledTime - age);
                        CapturePage(state);
                    }
                    Seek(.04f, "Consume");
                    Assert.That(page.Require<Image>("materialFlash1").color.a, Is.GreaterThan(.8f));
                    Assert.That(page.Require<Image>("materialFlash2").color.a, Is.Zero);
                    var light = page.Require<Image>("materialFlash1").material;
                    Assert.That(light.HasProperty("_Silhouette") && light.GetFloat("_Silhouette") == 1f, Is.True);
                    Assert.That(light.HasProperty("_Energy") && light.GetFloat("_Energy") > 1f, Is.True);
                    Seek(.68f, "Travel");
                    Assert.That(page.Require<Image>("materialFlash1").color.a, Is.GreaterThan(.1f),
                        "Consumed material should still be moving into the dial.");
                    Assert.That(page.Require<Image>("materialFlash1").rectTransform.anchoredPosition.y, Is.GreaterThan(0));
                    Seek(1.1f, "Surge");
                    Assert.That(page.Require<Image>("success").color.a, Is.GreaterThan(.9f));
                    Assert.That(page.Require<Image>("materialFlash1").color.a, Is.Zero);
                    Seek(1.60f, "Flash");
                    Assert.That(page.Require<Image>("targetFlash").color.a, Is.GreaterThan(.9f));
                    Assert.That(page.Require<BindingMap>("levelBadge").gameObject.activeSelf, Is.False);
                    Seek(2f, "Settled");
                    Assert.That(page.Require<BindingMap>("levelBadge").gameObject.activeSelf, Is.True);
                    Assert.That(page.Require<Image>("targetFlash").color.a, Is.Zero);
                    Assert.That(page.Require<Image>("surgeRing").color.a, Is.GreaterThan(.9f));
                    Seek(2.82f, "Rest");
                    Assert.That(page.Require<Image>("surgeRing").color.a, Is.Zero);
                    var forge = bag.Require<BindingMap>("gearEnhancement");
                    int Plays(string id) => cues.Count(c => c == forge.Require<AudioSource>(id).clip);
                    Assert.That(Plays("slotInSound"), Is.EqualTo(2));
                    Assert.That(Plays("slotOutSound"), Is.EqualTo(2));
                    Assert.That(Plays("startSound"), Is.EqualTo(1));
                    Assert.That(Plays("finishSound"), Is.EqualTo(1));
                    Assert.That(inventory.artifacts[0].experience, Is.EqualTo(start + offset));
                }
                finally { bag.transform.SetParent(original, false); }
            }
            Assert.That(results, Has.All.EqualTo(.45f).Within(.001f),
                "Selection previews must not overwrite the current XP fill.");
            Assert.That(page.Require<Image>("targetLock").enabled, Is.True);
            Assert.That(Enumerable.Range(0,5).Count(i => page.Require<Image>("star" + i).enabled), Is.EqualTo(target.Stars));
            Assert.That(page.Require<GameText>("experienceGain").text, Is.Empty);
        }

        [UnityTest]
        public IEnumerator WornArtifactTransferUsesTheCommonConfirmation()
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var template = art.Catalog.Templates.First(t => string.IsNullOrEmpty(t.HeroClass));
            var account = new HeroInventorySnapshot { heroes = new[] {
                new HeroInventoryItem { instanceId="receiver", templateId="c1001", level=60, stars=6 },
                new HeroInventoryItem { instanceId="owner", templateId="c1002", level=1, stars=3 } }, used=2, capacity=100 };
            var worn = new ArtifactInventoryItem { instanceId="held", templateId=template.Id, heroInstanceId="owner" };
            var inventory = new ArtifactInventorySnapshot { capacity=400, used=1,
                materials=new ArtifactInventoryMaterials(), artifacts=new[]{worn} };
            using var scope = new BindingScope(CancellationToken.None);
            Task<string> NoRequest(CancellationToken _) => throw new System.InvalidOperationException("Preview and cancel must not submit.");
            using var api = new ArtifactInventoryApi(new System.Uri("http://127.0.0.1:7728"),NoRequest,scope.Token);
            var open = OpenArtifactMaterialReview(true,scope,api,art,account,inventory);
            yield return new WaitUntil(() => open.IsCompleted);
            var page = open.GetAwaiter().GetResult();
            var popup = page.Require<BindingMap>("artifactHeroEquipment");
            Click(page,"artifactSlot");
            Assert.That(popup.Require<GameObject>("picker").activeInHierarchy,Is.True);
            Click(popup,"equip");
            yield return new WaitForSecondsRealtime(.4f);
            yield return Capture("artifact-transfer",2348,1320);
            var prompt = page.Require<BindingMap>("artifactSaleConfirm");
            Assert.That(prompt.gameObject.activeInHierarchy,Is.True,"Transfers use the shared SourceConfirmation panel.");
            Assert.That(page.Require<GameText>("artifactConfirmTitle").gameObject.activeInHierarchy,Is.False);
            Assert.That(page.Require<BindingMap>("artifactSaleRewards").gameObject.activeInHierarchy,Is.False);
            var body = prompt.Require<GameText>("body");
            Assert.That(body.text,Does.Contain(template.Name));
            Assert.That(Mathf.Abs(body.rectTransform.anchoredPosition.y),Is.LessThan(10),
                "The transfer question uses the centre of the banner without reserving space for sale rewards.");
            Assert.That(prompt.Require<GameButton>("confirm").interactable,Is.True);
            Click(prompt,"cancel");
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(prompt.gameObject.activeInHierarchy,Is.False);
            Assert.That(popup.Require<GameObject>("picker").activeInHierarchy,Is.True);
            Assert.That(worn.heroInstanceId,Is.EqualTo("owner"));
        }

        [UnityTest]
        public IEnumerator ArtifactMaterialReviewCapturesTheOriginalSixStates()
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var template = art.Catalog.Templates.OrderByDescending(t => t.DescriptionAt(0).Length).First();
            var account = new HeroInventorySnapshot { heroes = new[] {
                new HeroInventoryItem { instanceId="hero-review", templateId="c1001", level=1, stars=3 } }, used=1, capacity=1000 };
            var inventory = new ArtifactInventorySnapshot { capacity=400, used=2,
                materials=new ArtifactInventoryMaterials { gold=148663236, epicCharm=8, greaterCharm=29, lesserCharm=182 },
                artifacts=new[] {
                    new ArtifactInventoryItem { instanceId="artifact-review", templateId=template.Id, heroInstanceId="hero-review" },
                    new ArtifactInventoryItem { instanceId="artifact-review-2", templateId=template.Id } } };
            using var scope = new BindingScope(CancellationToken.None);
            var url = new System.Uri("http://127.0.0.1:7728");
            Task<string> NoRequest(CancellationToken _) => throw new System.InvalidOperationException("Complete review snapshots must stay local.");
            using var artifacts = new ArtifactInventoryApi(url,NoRequest,scope.Token);
            var open = OpenArtifactMaterialReview(true,scope,artifacts,art,account,inventory);
            yield return new WaitUntil(() => open.IsCompleted);
            var page = open.GetAwaiter().GetResult();
            var popup = page.Require<BindingMap>("artifactHeroEquipment");
            Click(page,"artifactSlot");
            Assert.That(popup.Require<GameObject>("popup").activeInHierarchy,Is.True);
            var frame = popup.Require<GameObject>("popup").transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Details panel"));
            Assert.That(frame.Find(global::AstralOath.Client.Core.NodeLabel.Path("Detail lining")) == null,Is.True,"The source gradient must remain visible.");
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(frame.GetComponent<Image>().sprite),Is.EqualTo("_box_equip_0_linear"));
            yield return Capture("artifact-material-worn-skill",1478,720);
            Click(popup,"storyTab");
            yield return Capture("artifact-material-worn-story",1478,720);
            Click(popup,"popupZoom");
            Assert.That(popup.Require<GameObject>("painting").activeInHierarchy,Is.True);
            yield return Capture("artifact-material-painting",1478,720);
            Click(popup,"paintBack");
            Click(popup,"change");
            Assert.That(popup.Require<GameObject>("picker").activeInHierarchy,Is.True);
            yield return Capture("artifact-material-picker",1478,720);
            Click(popup,"capacityClick");
            Assert.That(page.Require<GameObject>("artifactCapacityNotice").activeInHierarchy,Is.True);
            yield return Capture("artifact-material-capacity",1478,720);
            Click(page,"artifactCapacityOk");
            Click(popup,"training");
            var enhancement = page.Require<BindingMap>("artifactEnhancement");
            Assert.That(enhancement.gameObject.activeInHierarchy,Is.True);
            yield return null;
            Click(VisibleRows(enhancement,"candidates")[0],"artifactCardButton");
            yield return Capture("artifact-material-enhancement",1478,720);
        }

        [UnityTest]
        public IEnumerator BagArtifactPaintingFadesOutAndReopensWithoutLosingTheNewOpening()
        {
            var art=AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var account=new HeroInventorySnapshot { heroes=new[] {
                new HeroInventoryItem { instanceId="hero",templateId="c1001",level=1,stars=3 } },used=1,capacity=100 };
            var inventory=new ArtifactInventorySnapshot { capacity=100,used=1,materials=new ArtifactInventoryMaterials(),
                artifacts=new[]{new ArtifactInventoryItem {instanceId="owned-artifact",templateId=art.Catalog.Templates.First().Id,level=1}} };
            using var scope=new BindingScope(CancellationToken.None);
            Task<string> NoRequest(CancellationToken _) => throw new System.InvalidOperationException("Expected local fixture.");
            using var api=new ArtifactInventoryApi(new System.Uri("http://127.0.0.1:7728"),NoRequest,scope.Token);
            var opening=OpenArtifactMaterialReview(false,scope,api,art,account,inventory);
            yield return new WaitUntil(()=>opening.IsCompleted);
            var bag=opening.GetAwaiter().GetResult();
            Click(bag,"tabArtifacts");
            var hero=bag.Require<BindingMap>("artifactHeroEquipment");
            var painting=hero.Require<GameObject>("painting");
            Click(bag,"artifactDetailZoom");
            var opacity=painting.GetComponent<CanvasGroup>();
            Assert.That(bag.Require<RectTransform>("artifactBrowser").gameObject.activeInHierarchy,
                "Opening the painting must retain the bag behind its entrance.");
            yield return Wait(()=>opacity.alpha==1f,"Painting never reached full opacity.");
            Click(hero,"paintBack");
            Assert.That(painting.activeInHierarchy && !opacity.interactable && opacity.blocksRaycasts,
                "The bag must render behind the still-visible, non-interactive closing painting.");
            yield return Wait(()=>!hero.gameObject.activeSelf,"The gallery host must hide after the painting exits.");
            Assert.That(painting.activeSelf,Is.False);
            Click(bag,"artifactDetailZoom");
            Assert.That(opacity.alpha,Is.Zero,"Reopening a closed gallery must start at zero opacity.");
            yield return Wait(()=>opacity.alpha==1f,"Reopened painting did not finish fading in.");
            Click(hero,"paintBack");
            Click(bag,"artifactDetailZoom");
            yield return new WaitForSecondsRealtime(.25f);
            Assert.That(painting.activeInHierarchy && opacity.interactable && opacity.alpha==1f,
                "A completed close from the previous opening must not hide the new gallery.");
        }

        [UnityTest]
        public IEnumerator ArtifactMaterialReviewCapturesTheSharedCardsInTheBag()
        {
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var account = new HeroInventorySnapshot { heroes = new[] {
                new HeroInventoryItem { instanceId="hero-review", templateId="c1001", level=1, stars=3 } }, used=1, capacity=1000 };
            var inventory = new ArtifactInventorySnapshot { capacity=400, used=6,
                materials=new ArtifactInventoryMaterials(), artifacts=art.Catalog.Templates.Take(6).Select((template,index) =>
                    new ArtifactInventoryItem { instanceId="artifact-bag-review-"+index,templateId=template.Id,level=3 }).ToArray() };
            using var scope = new BindingScope(CancellationToken.None);
            var url = new System.Uri("http://127.0.0.1:7728");
            Task<string> NoRequest(CancellationToken _) => throw new System.InvalidOperationException("Complete review snapshots must stay local.");
            using var artifacts = new ArtifactInventoryApi(url,NoRequest,scope.Token);
            var open = OpenArtifactMaterialReview(false,scope,artifacts,art,account,inventory);
            yield return new WaitUntil(() => open.IsCompleted);
            var page = open.GetAwaiter().GetResult();
            Click(page,"tabArtifacts");
            yield return null;
            var rows=VisibleRows(page,"artifactItems");
            Assert.That(rows.Length,Is.GreaterThanOrEqualTo(3));
            foreach(var row in rows)
            {
                Assert.That(row.Require<GameText>("artifactCardName").fontSize,Is.EqualTo(30));
                Assert.That(row.Require<GameText>("artifactCardLimit").fontSize,Is.EqualTo(31));
            }
            yield return Capture("artifact-material-bag",1478,720);
            yield return Capture("artifact-material-bag-16x10",1536,960);
        }

        private async Task<BindingMap> OpenArtifactMaterialReview(bool roster,BindingScope scope,ArtifactInventoryApi api,
            ArtifactArtCatalog art,HeroInventorySnapshot account,ArtifactInventorySnapshot inventory,
            System.Action<HeroInventoryBinder> captureBinder = null)
        {
            priorScene=SceneManager.GetActiveScene();
            home=SceneManager.CreateScene("Artifact material review");
            SceneManager.SetActiveScene(home);
            new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Review camera"),typeof(Camera));
            var canvas=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Review canvas"),typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            scaler.matchWidthOrHeight=1;
            if(!EventSystem.current) new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Review events"),typeof(EventSystem));
            var assets=new InventoryPrefab();
            var registry=new UIViewRegistry();
            registry.Register<HeroInventory>();
            var view=await registry.CreateAsync<HeroInventory>(assets,canvas.transform,scope);
            var locale=await AstralOath.Client.Arena.ArenaLabels.LoadAsync(assets,scope,"zh-Hans","ja");
            var heroArt=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var binder=new HeroInventoryBinder(view, heroArt, global::AstralOath.Editor.TestCharacterArt.Open(view.Root),locale,_=>Task.FromResult(account),()=>Task.CompletedTask,
                art,api,fetchArtifacts:_=>Task.FromResult(inventory));
            await binder.OpenAsync(roster,scope,account,inventory);
            captureBinder?.Invoke(binder);
            return view.Root.GetComponent<BindingMap>();
        }
    }
}
#endif
