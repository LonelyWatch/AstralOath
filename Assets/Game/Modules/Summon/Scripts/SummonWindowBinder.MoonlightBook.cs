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
        // 打开普通英雄、月光英雄或神器自选箱。scope（BindingScope）是窗口生命周期，options（ChoiceBoxOptions）
        // 指定服务端名单与物品，owned（string[]）为同类持有模板，confirmationTemplate（GameObject）为通用确认预制。
        // redeem（Func<string,CancellationToken,Task<ChoiceBoxReceipt>>）按模板编号及取消令牌兑换。
        // 返回 Task，取消或通用获得演出结束时完成，不提交抽卡请求，不写历史或保底。
        public async Task OpenChoiceAsync(BindingScope scope, ChoiceBoxOptions options, string[] owned,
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

            var choice = new BindingScope(scope.Token);
            scope.Add(choice.Dispose);
            var faces = artifact ? null : await characterArt.AcquireThumbnailsAsync(ids, choice);
            scope.Token.ThrowIfCancellationRequested();
            var root = view.Root.transform;
            var layer = GroupBox(root, "ChoiceBox", 0, 0, 0, 0);
            layer.anchorMin = Vector2.zero;
            layer.anchorMax = Vector2.one;
            groupLayer = layer.gameObject;
            scope.Add(ReleaseGroup);
            BindTicketReveal(scope);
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
            string title = L(moon ? "book.title" : artifact ? "book.artifact" : "book.hero");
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
                if (!posting) popup.SetActive(false);
            });
            confirmButton.BindBack(choice, async () =>
            {
                if (posting || done.Task.IsCompleted) return;
                var ct = choice.Token;
                posting = true;
                try
                {
                    var receipt = await redeem(current,ct);
                    ct.ThrowIfCancellationRequested();
                    if (receipt?.itemId != options.itemId || receipt.kind != options.kind || receipt.templateId != current || receipt.stars != 5)
                        throw new InvalidDataException("Invalid choice receipt.");
                    done.TrySetResult(receipt);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
                catch (Exception) when (!ct.IsCancellationRequested)
                {
                    posting = false;
                    prompt.text = locale.Resolve("shop.ticket.retry");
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
            BindSelection(stage, entries, faces, owned, title, Cancel, id =>
            {
                if (posting || popup.activeSelf || done.Task.IsCompleted) return;
                current = id;
                prompt.text = F("book.confirm", artifact ? artifactArt.Find(current).template.Name : heroes[current].name);
                popup.transform.SetAsLastSibling();
                popup.SetActive(true);
            });

            var grant = await done.Task;
            scope.Token.ThrowIfCancellationRequested();
            ClearGroupPanel();
            if (grant == null) return;
            await PlayGrantAsync(grant, owned?.Contains(grant.templateId) == false);
        }
    }
}
