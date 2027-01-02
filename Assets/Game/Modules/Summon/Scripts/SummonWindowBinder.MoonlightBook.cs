using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        // scope 为选择页生命周期，choice 为灵药、适用的持有实例和成长操作。返回 Task，取消或确认用药时结束。
        public Task OpenPotionAsync(BindingScope scope, PotionChoice choice)
        {
            var targets = choice?.Heroes;
            if (targets == null || targets.Length == 0 || choice.Item?.action is not ("ascend" or "awaken") ||
                choice.Item.quantity < 1 || !choice.Confirmation || choice.LevelBackground == null ||
                choice.Read == null || choice.Apply == null ||
                targets.Any(h => h == null || string.IsNullOrEmpty(h.instanceId) || string.IsNullOrEmpty(h.templateId) || !heroes.ContainsKey(h.templateId)) ||
                targets.Select(h => h.instanceId).Distinct().Count() != targets.Length)
                throw new InvalidDataException("Invalid potion roster.");

            return ShowSelectionAsync(scope, targets.Select(h => h.templateId).ToArray(), choice.Item.name,
                choice.Confirmation, potion: choice);
        }

        // 打开普通英雄、月光英雄或神器自选箱。scope（BindingScope）是窗口生命周期，options（ChoiceBoxOptions）
        // 指定服务端名单与物品，owned（string[]）为同类持有模板，confirmationTemplate（GameObject）为通用确认预制。
        // redeem（Func<string,CancellationToken,Task<ChoiceBoxReceipt>>）按模板编号及取消令牌兑换。
        // 返回 Task，取消或通用获得演出结束时完成，不提交抽卡请求，不写历史或保底。
        public Task OpenChoiceAsync(BindingScope scope, ChoiceBoxOptions options, string[] owned,
            GameObject confirmationTemplate, Func<string, CancellationToken, Task<ChoiceBoxReceipt>> redeem)
        {
            bool moon = options?.itemId == HeroInventoryApi.MoonlightChoiceBook;
            bool artifact = options?.itemId == "rookie_artifact_choice";
            var ids = options?.templateIds;
            if (options == null || !moon && !artifact && options.itemId != "rookie_hero_choice" ||
                options.kind != (artifact ? "artifact" : "hero") || options.quantity < 1 ||
                ids == null || ids.Length == 0 || ids.Distinct().Count() != ids.Length || moon && ids.Length != 6 ||
                ids.Any(id => string.IsNullOrEmpty(id) || (artifact ? artifactArt.Find(id) == null :
                    !heroes.TryGetValue(id, out var hero) || moon && hero.elementId is not ("light" or "dark"))))
                throw new InvalidDataException("Invalid choice roster.");

            var title = L(moon ? "book.title" : artifact ? "book.artifact" : "book.hero");
            return ShowSelectionAsync(scope, ids, title, confirmationTemplate, options, owned, redeem);
        }

        // scope 管理窗口，ids 为按格子排列的模板，title 为标题，confirmationTemplate 为通用确认预制。
        // 自选箱提供 options 名单配置、owned 持有模板和 redeem 兑换回调，灵药仅提供 potion 实例操作。
        // 返回 Task，等待关闭或完成操作，只有自选箱的真实发放回执才进入获得演出。
        private async Task ShowSelectionAsync(BindingScope scope, string[] ids, string title, GameObject confirmationTemplate,
            ChoiceBoxOptions options = null, string[] owned = null,
            Func<string,CancellationToken,Task<ChoiceBoxReceipt>> redeem = null, PotionChoice potion = null)
        {
            bool artifact = options?.kind == "artifact";
            var choice = new BindingScope(scope.Token);
            scope.Add(choice.Dispose);
            var faces = artifact ? null : await characterArt.AcquireThumbnailsAsync(ids, choice);
            var info = artifact ? null : await assets.LoadAsync<GameObject>(HeroInformation.Address, choice);
            scope.Token.ThrowIfCancellationRequested();
            var root = view.Root.transform;
            var layer = GroupBox(root, "ChoiceBox", 0, 0, 0, 0);
            layer.anchorMin = Vector2.zero;
            layer.anchorMax = Vector2.one;
            groupLayer = layer.gameObject;
            scope.Add(ReleaseGroup);
            BindTicketReveal(scope, reveal: potion == null);
            layers.ShowPage(groupLayer);
            var done = new TaskCompletionSource<ChoiceBoxReceipt>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var cancel = scope.Token.Register(() => done.TrySetCanceled(scope.Token));
            groupScope = choice;
            groupIcons = new HeroArtImages(characterArt, choice);
            string current = null;
            bool posting = false;
            var shade = GroupImage(layer, "Mask", null, 0, 0, 0, 0);
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.one;
            shade.color = new Color32(0, 0, 0, 201);
            var stage = GroupBox(layer, "Selection", 0, 0, 1280, 720);
            var popup = UnityEngine.Object.Instantiate(confirmationTemplate, layer, false);
            popup.name = "Confirmation";
            popup.SetActive(false);
            // 背包的共用确认框可能刚淡出。克隆层独立开关，不能继承透明但仍拦截点按的退出状态。
            if (popup.TryGetComponent<CanvasGroup>(out var surface))
            {
                surface.alpha = 1f;
                surface.interactable = surface.blocksRaycasts = true;
            }
            var panel = popup.GetComponentInChildren<BannerTextLayout>(true).GetComponent<BindingMap>();
            panel.Require<GameText>("title").text = title;
            panel.Require<GameText>("cancelLabel").text = L("button.cancel");
            panel.Require<GameText>("confirmLabel").text = L("group.confirm");
            var prompt = panel.Require<GameText>("body");
            prompt.margin = Vector4.zero;
            prompt.richText = false;
            var cancelButton = panel.Require<GameButton>("cancel");
            var confirmButton = panel.Require<GameButton>("confirm");
            cancelButton.interactable = confirmButton.interactable = true;
            cancelButton.BindForWindow(choice, () =>
            {
                if (posting && potion?.CancelPreparation == null) return;
                popup.SetActive(false);
                potion?.CancelPreparation?.Invoke();
            });
            confirmButton.BindBack(choice, async () =>
            {
                if (posting || done.Task.IsCompleted) return;
                var ct = choice.Token;
                posting = true;
                try
                {
                    if (potion != null)
                    {
                        await potion.Apply(current, ct);
                        ct.ThrowIfCancellationRequested();
                        done.TrySetResult(null);
                        return;
                    }
                    var receipt = await redeem(current,ct);
                    ct.ThrowIfCancellationRequested();
                    if (receipt?.itemId != options.itemId || receipt.kind != options.kind || receipt.templateId != current || receipt.stars != 5)
                        throw new InvalidDataException("Invalid choice receipt.");
                    done.TrySetResult(receipt);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
                catch (OperationCanceledException) when (potion != null && !popup.activeSelf) { posting = false; }
                catch (Exception) when (!ct.IsCancellationRequested)
                {
                    posting = false;
                    prompt.text = locale.Resolve(potion == null ? "shop.ticket.retry" : "bag.growth.failed");
                }
            });
            // 无参数，返回 void。先收起筛选或说明，未提交时允许退出自选。
            void Cancel()
            {
                if (posting) return;
                if (groupBack != null) { var back = groupBack; groupBack = null; back(); }
                else done.TrySetResult(null);
            }
            GroupTap(shade, _ => { Cancel(); return Task.CompletedTask; });
            var entries = ids.Select(id => artifact ? new GroupCandidate { artifactId = id } :
                new GroupCandidate { heroId = id }).ToArray();
            BindSelection(stage, entries, faces, info, owned, title, Cancel, id =>
            {
                if (posting || popup.activeSelf || done.Task.IsCompleted) return;
                current = id;
                if (potion == null)
                    prompt.text = F("book.confirm", artifact ? artifactArt.Find(current).template.Name : heroes[current].name);
                else
                {
                    var target = potion.Heroes.Single(h => h.instanceId == id);
                    prompt.text = GameText.Format(locale, "bag.growth.confirmPotion", heroes[target.templateId].name,
                        target.level, target.stars, target.awakenings, title);
                }
                popup.transform.SetAsLastSibling();
                popup.SetActive(true);
            }, potion);

            var grant = await done.Task;
            scope.Token.ThrowIfCancellationRequested();
            ClearGroupPanel();
            if (grant == null) return;
            await PlayGrantAsync(grant, owned?.Contains(grant.templateId) == false);
        }
    }
}
