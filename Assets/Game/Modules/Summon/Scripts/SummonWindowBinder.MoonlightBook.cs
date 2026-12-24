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
        /// <summary>
        /// 参数 scope 是背包子窗口生命周期，options 是服务端自选箱候选，owned 为持有的英雄模板，
        /// confirmationTemplate 为背包内含通用确认预制的遮罩，redeem 用已确认的英雄编号和取消令牌向背包兑换。返回 Task，在取消选择或获得演出结束时完成。
        /// 不打开卡池，不改抽卡请求、保底或历史。
        /// </summary>
        public async Task OpenMoonlightBookAsync(BindingScope scope, ChoiceBoxOptions options, string[] owned,
            GameObject confirmationTemplate, Func<string, CancellationToken, Task<ChoiceBoxReceipt>> redeem)
        {
            var ids = options?.templateIds;
            if (options?.itemId != HeroInventoryApi.MoonlightChoiceBook || options.kind != "hero" || options.quantity < 1 ||
                ids == null || ids.Length != 6 || ids.Distinct().Count() != ids.Length ||
                ids.Any(id => string.IsNullOrEmpty(id) || !heroes.TryGetValue(id, out var hero) ||
                    hero.elementId is not ("light" or "dark")))
                throw new InvalidDataException("Invalid moonlight choice roster.");
            scope.Token.ThrowIfCancellationRequested();
            screen = scope;
            images = new HeroArtImages(characterArt, scope);
            var root = view.Root.transform;
            int previous = root.GetSiblingIndex();
            root.SetAsLastSibling();
            scope.Add(() =>
            {
                if (!root) return;
                view.Hide();
                root.SetSiblingIndex(previous);
            });
            view.Show();
            view.BindCardLayout(scope);
            var layer = GroupBox(root, "MoonlightBook", 0, 0, 0, 0);
            layer.anchorMin = Vector2.zero;
            layer.anchorMax = Vector2.one;
            groupLayer = layer.gameObject;
            scope.Add(ReleaseGroup);
            layers = new UIPageLayers(
                new[] { view.Panel("mainPage"), view.Panel("resultPanel"), view.Panel("revealPanel"), groupLayer },
                new[] { view.Panel("confirmPanel"), view.Panel("infoPanel"), view.Panel("wishPanel"), view.Panel("storagePanel"), view.Panel("settingsPanel") });
            layers.ShowPage(groupLayer);
            BindReveal(scope);
            var done = new TaskCompletionSource<ChoiceBoxReceipt>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var cancel = scope.Token.Register(() => done.TrySetCanceled(scope.Token));
            var choice = groupScope = new BindingScope(scope.Token);
            groupIcons = new HeroArtImages(characterArt, choice);
            var current = heroes[ids[0]];
            bool posting = false;
            var sky = GroupImage(layer, "MoonSky", view.Image("lunarSky").sprite, 0, 0, 1280, 720);
            sky.color = new Color32(112, 115, 151, 255);
            sky.raycastTarget = true;
            var cover = sky.gameObject.AddComponent<AspectRatioFitter>();
            cover.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            cover.aspectRatio = sky.sprite.rect.width / sky.sprite.rect.height;
            var stage = GroupBox(layer, "Selection", 0, 0, 1280, 720);
            // 适应窗口、横屏安全区和分辨率变化。无参数，返回 void，保留标题和两侧按钮边距。
            void Fit()
            {
                if (stage && layer) stage.localScale = Vector3.one * Mathf.Min(layer.rect.width / 1220f, layer.rect.height / 708f);
            }
            Fit();
            Canvas.willRenderCanvases += Fit;
            choice.Add(() => Canvas.willRenderCanvases -= Fit);
            GroupImage(stage,"Plate",null,0,0,1158,635).color = new Color32(0,4,15,181);
            var frame = GroupImage(stage,"Frame",presentation.groupFrame,0,0,1176,652);
            frame.type = Image.Type.Sliced;
            frame.color = new Color32(201,216,232,255);
            var clip = GroupBox(stage,"ArtClip",-281,-33,581,562);
            clip.gameObject.AddComponent<RectMask2D>();
            var body = GroupBox(clip,"Portrait",35,-87,584,739).gameObject.AddComponent<RawImage>();
            body.raycastTarget = false;
            var portrait = new HeroRosterPortrait(body, 896, positionOffset:16000, framing:1.01f, headFocus:.21f, matchSurfaceAspect:true);
            portrait.Attach(characterArt, choice);
            Canvas.willRenderCanvases += portrait.Tick;
            choice.Add(() => { Canvas.willRenderCanvases -= portrait.Tick; portrait.Dispose(); });
            GroupLabel(stage,"Heading",L("book.title"),29,-270,282,552,50,TextAlignmentOptions.Left).fontStyle = FontStyles.Bold;
            GroupImage(stage,"Rule",presentation.groupRule,0,248,1116,12).type = Image.Type.Sliced;
            var detail = GroupLabel(stage,"Attributes","",19,-374,215,339,32,TextAlignmentOptions.Left);
            detail.color = new Color32(201,219,235,255);
            var name = GroupLabel(stage,"Name","",31,-351,171,394,48,TextAlignmentOptions.Left);
            name.fontStyle = FontStyles.Bold;
            for (int i = 0; i < 5; i++) GroupImage(stage,"Grade",presentation.groupStar,-530+i*28,130,34,34);
            var inspect = GroupImage(stage,"Inspect",presentation.groupZoom,-371,129,38,38);
            GroupTap(inspect, ct => OpenInformation?.Invoke(true,current.id,ct) ?? Task.CompletedTask);
            var skills = new Image[3];
            for (int i = 0; i < skills.Length; i++)
            {
                skills[i] = GroupImage(stage,"Skill"+i,null,-501+i*79,-255,72,72);
                GroupTap(skills[i],ct => OpenInformation?.Invoke(true,current.id,ct) ?? Task.CompletedTask);
            }
            GroupLabel(stage,"Prompt",L("book.prompt"),20,296,207,530,38).color = new Color32(210,226,240,255);
            var list = GroupBox(stage,"Roster",296,13,533,338);
            var checks = new GameObject[ids.Length];
            var stateLabel = GroupLabel(stage,"Status","",18,295,-181,525,32);
            // 在全屏层克隆背包的遮罩和 SourceConfirmation，保留原来的图层、按钮和布局。
            var popup = UnityEngine.Object.Instantiate(confirmationTemplate, layer, false);
            popup.name = "Confirmation";
            popup.SetActive(false);
            for (int i = 0; i < ids.Length; i++)
            {
                var hero = heroes[ids[i]];
                int index = i;
                var tile = GroupImage(list,hero.id,presentation.groupBlack,(i%3-1)*174,83-i/3*167,164,157);
                tile.type = Image.Type.Sliced;
                GroupTap(tile, _ => { Select(index); return Task.CompletedTask; });
                var mark = GroupImage(tile.transform,"Selection",presentation.groupWhite,0,0,162,153);
                mark.type = Image.Type.Sliced;
                mark.color = new Color32(21,81,149,242);
                checks[i] = mark.gameObject;
                var icon = GroupImage(tile.transform,"Face",null,0,18,104,104);
                groupIcons.Thumb(icon,hero.id);
                GroupImage(tile.transform,"Class",hero.role,-48,54,26,26).preserveAspect = true;
                GroupImage(tile.transform,"Element",hero.element,48,54,26,26).preserveAspect = true;
                for (int n = 0; n < 5; n++) GroupImage(tile.transform,"Grade",presentation.groupStar,-35+n*17.5f,-29,21,21);
                GroupLabel(tile.transform,"Label",hero.name,17,0,-56,155,29);
            }
            var panel = popup.GetComponentInChildren<BannerTextLayout>(true).GetComponent<BindingMap>();
            panel.Require<GameText>("title").text = L("book.title");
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
                    var receipt = await redeem(current.id,ct);
                    ct.ThrowIfCancellationRequested();
                    if (receipt?.itemId != options.itemId || receipt.kind != "hero" || receipt.templateId != current.id || receipt.stars != 5)
                        throw new InvalidDataException("Invalid moonlight choice receipt.");
                    done.TrySetResult(receipt);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
                catch (Exception) when (!ct.IsCancellationRequested)
                {
                    posting = false;
                    prompt.text = locale.Resolve("shop.ticket.retry");
                }
            });
            GroupButton(stage,"Cancel",L("button.cancel"),false,151,-251,242,67,_ =>
            {
                if (!posting) done.TrySetResult(null);
                return Task.CompletedTask;
            }).image.sprite = presentation.groupBrown;
            GroupButton(stage,"Choose",L("book.choose"),true,424,-251,257,67,_ =>
            {
                prompt.text = F("book.confirm", current.name);
                popup.transform.SetAsLastSibling();
                popup.SetActive(true);
                return Task.CompletedTask;
            });
            Select(0);

            // 参数 index 为服务器候选列表下标。返回 void，仅切换预览，不消耗自选箱。
            void Select(int index)
            {
                if (posting || popup.activeSelf) return;
                current = heroes[ids[index]];
                for (int i = 0; i < checks.Length; i++) checks[i].SetActive(i == index);
                name.text = current.name;
                detail.text = string.Join("   ",L("reveal.element."+current.elementId),L("reveal.role."+current.heroClass),L("reveal.zodiac."+current.zodiac));
                bool has = owned?.Contains(current.id) == true;
                stateLabel.color = has ? new Color32(250,211,108,255) : new Color32(180,205,220,255);
                stateLabel.text = L(has ? "book.owned" : "book.new");
                portrait.Show(current);
                for (int i = 0; i < skills.Length; i++)
                {
                    string id = current.skills?.ElementAtOrDefault(i)?.id;
                    skills[i].gameObject.SetActive(id != null);
                    if (id != null) groupIcons.Skill(skills[i], current.id, id);
                }
            }

            var grant = await done.Task;
            scope.Token.ThrowIfCancellationRequested();
            ClearGroupPanel();
            if (grant == null) return;
            await PlayRewardsAsync(new[] { new SummonReward
            {
                position = 1, kind = grant.kind, templateId = grant.templateId, stars = grant.stars,
                isNew = owned?.Contains(grant.templateId) == false
            } }, scope.Token);
        }
    }
}
