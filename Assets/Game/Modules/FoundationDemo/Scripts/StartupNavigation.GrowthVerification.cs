using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        // Both calendars are optional. The second waits for the first to finish closing.
        private async Task VerifyCalendarsAsync(CancellationToken ct, Func<BindingMap, Task> confirm)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(60));
            while (openingAttendance || attendancePanel?.IsOpen == true)
            {
                var panel = attendancePanel;
                var calendar = panel?.IsOpen == true
                    ? panel.Parent.GetComponentsInChildren<BindingMap>().FirstOrDefault(map =>
                        map.name.Split('(')[0] is "MerurinAttendance" or "RookieCalendar") : null;
                if (calendar)
                {
                    await confirm(calendar);
                    while (panel.IsOpen) await Task.Delay(50, deadline.Token);
                }
                else await Task.Delay(50, deadline.Token);
            }
        }

        // 在专用本地账号上验收英雄培养及两种灵药的背包选人流程。cancellation（CancellationToken）用于中止等待和请求。
        // 返回 Task，在完成截图、核对服务端英雄状态与物品余额并回到背包后结束，校验失败时抛出异常。
        internal async Task VerifyGrowthAsync(CancellationToken cancellation)
        {
            string name = Environment.GetEnvironmentVariable("ASTRAL_ARENA_PLAYER_NAME");
            if (!EquipmentPlayerSmoke.GrowthRequested || !endpoint.IsLoopback || (endpoint.Port != 7867 && endpoint.Port != 7868) ||
                equipmentSmokeBearer == null || name?.StartsWith("GrowthQA", StringComparison.Ordinal) != true ||
                name != api.Player?.displayName)
                throw new InvalidOperationException("Growth verification requires a dedicated local QA guest.");
            string directory = Environment.GetEnvironmentVariable("ASTRAL_EQUIPMENT_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(directory) || !Path.GetFullPath(directory).StartsWith("D:\\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Growth verification requires a capture directory on D.");
            await VerifyCalendarsAsync(cancellation, calendar =>
            {
                VerifyClick(calendar, "confirm");
                return Task.CompletedTask;
            });
            using var gm = new DevelopmentGmApi(endpoint, equipmentSmokeBearer);
            var owner = await gm.SendAsync(null, cancellation);
            if (owner.playerId != api.Player.id || owner.realmId != "undying-memory")
                throw new InvalidOperationException("Growth fixture identity changed.");
            var inventory = await heroInventory.FetchAsync(cancellation);
            var ras = inventory.heroes.Single(h => h.templateId == "c1001" && h.level == 1 && h.stars == 3);
            foreach (string id in new[] { "gold", "ma_m8011", "ma_elemental_1", "ma_gradejump_1", "ma_awakenjump_1" })
            {
                int amount = id == "gold" ? 10000000 : id.EndsWith("jump_1", StringComparison.Ordinal) ? 2 : 250;
                await gm.SendAsync(new GmAction { requestId = Guid.NewGuid().ToString("N"), action = "set", key = id, value = amount }, cancellation);
            }
            await OpenInventory(true, cancellation);
            var page = (await pages.Inventory.Get()).Root.GetComponent<BindingMap>();
            var growth = page.Require<BindingMap>("growth");
            var card = page.Require<ScrollRect>("rosterScroll").content.Find(global::AstralOath.Client.Core.NodeLabel.Path(ras.instanceId)).GetComponent<GameButton>();
            card.onClick.Invoke();
            VerifyClick(page, "growthHeroTab");
            await VerifyUntil(() => page.Require<GameButton>("growthOpenlevel").IsInteractable() &&
                page.Require<GameButton>("growthOpenlevel").gameObject.activeInHierarchy, cancellation);
            await CaptureEquipmentVerification("hero-overview", cancellation);
            VerifyClick(page, "growthOpenlevel");
            await VerifyUntil(() => growth.Require<GameButton>("autofill").isActiveAndEnabled &&
                growth.Require<GameButton>("autofill").IsInteractable(), cancellation);
            VerifyClick(growth, "autofill");
            await CaptureEquipmentVerification("penguin-preview", cancellation);
            VerifyClick(growth, "submit");
            await CloseResult("penguin");
            var before = await heroInventory.FetchGrowthAsync(ras.instanceId, cancellation);
            if (before.level != before.levelCap || before.stars != 3)
                throw new InvalidDataException("The penguin submission did not reach the first promotion.");
            await VerifyUntil(() => growth.Require<RawImage>("promotionLight").texture &&
                growth.Require<GameButton>("submit").IsInteractable(), cancellation);
            await CaptureEquipmentVerification("flower-preview", cancellation);
            await SubmitAndCapture(growth, "submit", "promotionLight", "flower");
            var raised = await heroInventory.FetchGrowthAsync(ras.instanceId, cancellation);
            if (raised.stars != before.stars + 1 || raised.level != before.level ||
                raised.gold != before.gold - before.promotion.gold ||
                Balance(raised, before.promotion.itemId) != Balance(before, before.promotion.itemId) - before.promotion.quantity)
                throw new InvalidDataException("The flower result does not match the committed promotion.");
            await VerifyUntil(() => growth.Require<GameButton>("autofill").isActiveAndEnabled, cancellation);
            await CaptureEquipmentVerification("flower-return", cancellation);
            VerifyClick(growth, "back");
            await VerifyUntil(() => !growth.Require<GameObject>("page").activeSelf, cancellation);
            await OpenInventory(false, cancellation);
            page = (await pages.Inventory.Get()).Root.GetComponent<BindingMap>();
            growth = page.Require<BindingMap>("growth");
            VerifyClick(page, "tabTools");
            var bag = page.Require<BindingMap>("bagGrowth");
            foreach (string action in new[] { "ascend", "awaken" })
            {
                var prior = await heroInventory.FetchGrowthAsync(ras.instanceId, cancellation);
                string potion = prior.items.Single(x => x.action == action).itemId;
                var grid = bag.Require<GridLayoutGroup>("grid").transform;
                await VerifyUntil(() => grid.Find(global::AstralOath.Client.Core.NodeLabel.Path(potion)) && grid.Find(global::AstralOath.Client.Core.NodeLabel.Path(potion)).gameObject.activeInHierarchy, cancellation);
                VerifyClick(grid.Find(global::AstralOath.Client.Core.NodeLabel.Path(potion)).GetComponent<BindingMap>(), "select");
                await CaptureEquipmentVerification(action + "-inventory", cancellation);
                VerifyClick(bag, "use");
                var window = pages.Summon.Get();
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                {
                    deadline.CancelAfter(TimeSpan.FromSeconds(30));
                    await WaitForPageLoadAsync(window, deadline.Token);
                }
                var root = (await window).Root.transform;
                // 同名英雄可能有多份，按实例定位，并等通用面板的选中框和立绘真正出现再截图。
                string path = "ChoiceBox/Selection/Candidates/Roster/Pair" + ras.instanceId;
                GameButton target = null;
                await VerifyUntil(() =>
                {
                    target = root.Find(path)?.GetComponent<GameButton>();
                    return target && target.isActiveAndEnabled && target.IsInteractable();
                }, cancellation);
                target.onClick.Invoke();
                var picker = root.Find("ChoiceBox");
                var selection = picker.Find("Selection");
                var focus = target.transform.Find("Selection");
                var portrait = selection.Find("ArtClip/Portrait").GetComponent<RawImage>();
                var fallback = selection.Find("ArtClip/Artwork").GetComponent<Image>();
                var choose = selection.Find("Choose").GetComponent<GameButton>();
                await VerifyUntil(() => focus.gameObject.activeInHierarchy && choose.isActiveAndEnabled && choose.IsInteractable() &&
                    (portrait.isActiveAndEnabled && portrait.texture || fallback.isActiveAndEnabled && fallback.sprite), cancellation);
                await CaptureEquipmentVerification(action + "-selection", cancellation);
                choose.onClick.Invoke();
                var confirmation = picker.Find("Confirmation").GetComponentInChildren<BannerTextLayout>(true).GetComponent<BindingMap>();
                var confirm = confirmation.Require<GameButton>("confirm");
                await VerifyUntil(() => confirm.isActiveAndEnabled && confirm.IsInteractable(), cancellation);
                await CaptureEquipmentVerification(action + "-confirm", cancellation);
                await SubmitAndCapture(confirmation, "confirm", "potionLight", action);
                var after = await heroInventory.FetchGrowthAsync(ras.instanceId, cancellation);
                if ((action == "ascend" ? after.stars : after.awakenings) != 6 ||
                    Balance(after, potion) != Balance(prior, potion) - 1)
                    throw new InvalidDataException("The potion result does not match the server.");
                await VerifyUntil(() => (!picker || !picker.gameObject.activeInHierarchy) && !growth.Require<GameObject>("potionPrelude").activeSelf &&
                    bag.gameObject.activeInHierarchy && bag.Require<GameButton>("use").IsInteractable(), cancellation);
                await CaptureEquipmentVerification(action + "-return", cancellation);
            }
            Debug.Log("ASTRAL_GROWTH_PLAYER_OK flower=true ascend=true awaken=true foreground=true restored=true");

            async Task SubmitAndCapture(BindingMap source, string button, string lightKey, string tag)
            {
                await VerifyUntil(() => !GameObject.Find(global::AstralOath.Client.Core.NodeLabel.Path("UI audio: HeroLevelUp")), cancellation);
                VerifyClick(source, button);
                await VerifyUntil(() => GameObject.Find(global::AstralOath.Client.Core.NodeLabel.Path("UI audio: HeroLevelUp")), cancellation);
                var sound = GameObject.Find(global::AstralOath.Client.Core.NodeLabel.Path("UI audio: HeroLevelUp")).GetComponent<AudioSource>();
                double started = Time.realtimeSinceStartupAsDouble - sound.time;
                var surface = growth.Require<RawImage>(lightKey);
                await VerifyUntil(() => surface.isActiveAndEnabled && surface.texture is RenderTexture rt &&
                    rt.IsCreated() && rt.width >= 256 && surface.material, cancellation);
                foreach (int ms in new[] { 240, 366, 489, 777 })
                {
                    while (Time.realtimeSinceStartupAsDouble < started + ms / 1000.0)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        await Task.Yield();
                    }
                    if (!surface.isActiveAndEnabled || growth.Require<GameObject>("result").activeSelf)
                        throw new InvalidDataException("The foreground was hidden before capture.");
                    string file = tag + "-light-" + ms;
                    int elapsed = Mathf.RoundToInt((float)(Time.realtimeSinceStartupAsDouble - started) * 1000);
                    Debug.Log("ASTRAL_GROWTH_CAPTURE " + file + " elapsedMs=" + elapsed + " rt=" + surface.texture.width);
                    ScreenCapture.CaptureScreenshot(Path.Combine(directory, file + ".png"));
                }
                await CloseResult(tag);
                foreach (int ms in new[] { 240, 366, 489, 777 })
                    await VerifyUntil(() => File.Exists(Path.Combine(directory, tag + "-light-" + ms + ".png")), cancellation);
            }

            async Task CloseResult(string tag)
            {
                var result = growth.Require<GameObject>("result");
                await VerifyUntil(() => result.activeInHierarchy && result.GetComponent<CanvasGroup>()?.alpha >= .999f, cancellation);
                await CaptureEquipmentVerification(tag + "-result", cancellation);
                VerifyClick(growth, "closeResult");
                await VerifyUntil(() => !result.activeSelf, cancellation);
            }

            static long Balance(HeroGrowthState state, string id) => state.items.Single(x => x.itemId == id).quantity;
        }
    }
}
