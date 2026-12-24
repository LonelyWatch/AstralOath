using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Home
{
    public sealed partial class HeroInventoryBinder
    {
        public IAssetService ChoiceAssets { private get; set; }
        public Func<ChoiceBoxReceipt,CancellationToken,Task> TicketReceived { private get; set; }
        public Func<string,string> ArtifactChoiceName { private get; set; }
        public Func<ChoiceBoxOptions, string[], GameObject, Func<string,CancellationToken,Task<ChoiceBoxReceipt>>,
            CancellationToken,Task> OpenMoonlightBook { private get; set; }
        private BindingScope ticketWindow;
        // Keep the operation through uncertain transport failures and re-opening the same item.
        private readonly Dictionary<string,ChoiceBoxRequest> ticketRequests=new();

        /// <summary>参数 itemId 为自选箱或随机券编号，chosen 为选中的模板或 random，ct 随窗口取消。
        /// 返回 Task&lt;ChoiceBoxReceipt&gt;，服务端确认后才能开始展示。网络中断时重试复用原操作编号。</summary>
        private async Task<ChoiceBoxReceipt> RedeemTicket(string itemId, string chosen, CancellationToken ct)
        {
            var key = itemId + "/" + chosen;
            if (!ticketRequests.TryGetValue(key, out var request))
                ticketRequests[key] = request = new ChoiceBoxRequest { requestId = Guid.NewGuid().ToString("N"), templateId = chosen };
            try
            {
                var result = await growthApi.RedeemChoiceAsync(itemId, request, ct);
                ct.ThrowIfCancellationRequested();
                if (result?.itemId != itemId || result.requestId != request.requestId || string.IsNullOrEmpty(result.templateId)
                    || chosen != "random" && result.templateId != chosen
                    || itemId == HeroInventoryApi.MoonlightChoiceBook && (result.kind != "hero" || result.stars != 5))
                    throw new InvalidOperationException("Choice receipt did not match the requested ticket.");
                ticketRequests.Remove(key);
                return result;
            }
            catch (HeroGrowthRejectedException)
            {
                ticketRequests.Remove(key);
                throw;
            }
        }

        /// <summary>参数 item 为选中的物品，page 为背包页生命周期。返回 Task，按道具类型打开选择或使用确认界面。</summary>
        private async Task OpenTicket(HeroGrowthItem item,BindingScope page)
        {
            if(ticketWindow!=null||growthApi==null||item.quantity<1)return;
            var owner=ticketWindow=new BindingScope(page.Token);
            owner.Add(page.Add(owner.Dispose));
            owner.Add(()=>ticketWindow=null);
            var ct=owner.Token;
            var overlay=Inv<GameObject>("transferPrompt");
            var panel=Inv<BindingMap>("transferQuestion");
            bool posting=false;
            bool random=HeroInventoryApi.IsTicket(item.itemId);
            bool heroChoice = item.itemId == "rookie_hero_choice";
            string chosen = random ? "random" : heroChoice && choosingHero ? potionTarget?.templateId : null;
            var body=panel.Require<GameText>("body");
            var confirm=panel.Require<GameButton>("confirm");
            QuantitySelectBinder picker=null;
            var status=growthBag.Require<GameText>("status");
            void Failed(){if(status)status.text=locale.Resolve("shop.ticket.retry");}
            try
            {
                status.text="";
                if (item.itemId == HeroInventoryApi.MoonlightChoiceBook)
                {
                    if (OpenMoonlightBook == null) throw new InvalidOperationException("Missing moonlight book presenter.");
                    var options = await growthApi.FetchChoicesAsync(item.itemId, ct);
                    ct.ThrowIfCancellationRequested();
                    var owned = snapshot?.heroes?.Select(hero => hero.templateId).ToArray() ?? Array.Empty<string>();
                    ChoiceBoxReceipt granted = null;
                    try
                    {
                        await OpenMoonlightBook(options, owned, overlay, async (id, token) =>
                            granted = await RedeemTicket(item.itemId, id, token), ct);
                    }
                    finally
                    {
                        owner.Dispose();
                        if (granted != null && !page.Token.IsCancellationRequested)
                        {
                            await LoadGrowthBag(page.Token);
                            if (!page.Token.IsCancellationRequested) await RefreshExternalAsync(page.Token);
                        }
                    }
                    return;
                }
                if (heroChoice && chosen == null)
                {
                    var options = await growthApi.FetchChoicesAsync(item.itemId, ct);
                    ct.ThrowIfCancellationRequested();
                    if (options?.kind != "hero" || options.itemId != item.itemId || options.quantity < 1 ||
                        options.templateIds == null || options.templateIds.Length == 0)
                        throw new InvalidOperationException("Invalid hero choice roster.");
                    owner.Dispose();
                    if (item == bagItem) await OpenPotionPicker(options);
                    return;
                }
                panel.Require<GameText>("title").text=random?locale.Resolve("shop.ticket.title"):item.name;
                panel.Require<GameText>("cancelLabel").text=locale.Resolve("shop.ticket.cancel");
                panel.Require<GameText>("confirmLabel").text=locale.Resolve(heroChoice ? "shop.ticket.confirm" : "shop.ticket.use");
                var margin=body.margin;
                owner.Add(()=>{if(body)body.margin=margin;});
                body.richText=false;
                body.margin=random || heroChoice ? Vector4.zero : new Vector4(0,-46,0,46);
                if(random)body.text=GameText.Format(locale,"shop.ticket.prompt",item.name);
                else if (heroChoice) body.text=GameText.Format(locale,"shop.ticket.choose",artwork[chosen].name);
                else
                {
                    var options=await growthApi.FetchChoicesAsync(item.itemId,ct);
                    ct.ThrowIfCancellationRequested();
                    if(options.templateIds==null||options.templateIds.Length==0)throw new InvalidOperationException();
                    var prefab=await ChoiceAssets.LoadAsync<GameObject>(new QuantitySelect().PrefabPath,owner);
                    ct.ThrowIfCancellationRequested();
                    var slider=UnityEngine.Object.Instantiate(prefab,panel.transform,false);
                    owner.Add(()=>{if(slider)UnityEngine.Object.Destroy(slider);});
                    var rect=(RectTransform)slider.transform;
                    rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                    rect.anchoredPosition=new Vector2(0,-36);
                    slider.SetActive(true);
                    void Select(int number)
                    {
                        chosen=options.templateIds[number-1];
                        var name=ArtifactChoiceName?.Invoke(chosen);
                        body.text=GameText.Format(locale,"shop.ticket.choose",name??chosen);
                    }
                    picker=new QuantitySelectBinder(new QuantitySelect(slider.GetComponent<BindingMap>()),locale,owner,Select);
                    picker.SetRange(1,options.templateIds.Length,1);
                    Select(1);
                }
                overlay.transform.SetAsLastSibling();
                panels.OpenScoped(overlay,owner);
                confirm.interactable=true;
                panel.Require<GameButton>("cancel").BindForWindow(owner,()=>{if(!posting)owner.Dispose();});
                confirm.BindBack(owner,async ()=>
                {
                    if(posting||ct.IsCancellationRequested)return;
                    posting=true;
                    picker?.SetInteractable(false);
                    ChoiceBoxReceipt result;
                    try
                    {
                        result=await RedeemTicket(item.itemId,chosen,ct);
                    }
                    catch(OperationCanceledException) when(ct.IsCancellationRequested){return;}
                    catch(Exception) when(!ct.IsCancellationRequested)
                    {
                        posting=false;
                        picker?.SetInteractable(true);
                        body.text=locale.Resolve("shop.ticket.retry");
                        return;
                    }
                    // 兑换已落账。先关闭确认弹层，再并行刷新背包与播放演出，不等待玩家点下一页才刷新库存。
                    owner.Dispose();
                    if (page.Token.IsCancellationRequested) return;
                    if (heroChoice) ReleasePotionPicker();
                    var play = TicketReceived?.Invoke(result,page.Token) ?? Task.CompletedTask;
                    await Task.WhenAll(play, LoadGrowthBag(page.Token), RefreshExternalAsync(page.Token));
                });
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){owner.Dispose();}
            catch(Exception) when(!page.Token.IsCancellationRequested){owner.Dispose();Failed();}
        }
    }
}
