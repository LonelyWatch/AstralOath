using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;
namespace AstralOath.Client.Mail
{
    public sealed class MailWindowBinder
    {
        private readonly MailWindow view;
        private readonly BindingScope scope;
        private readonly UIPanelBase.Panels panels;
        private readonly MailSession session;
        private readonly Action close;
        private readonly Func<MailClaimReceipt,CancellationToken,Task> reconcile;
        private readonly WindowCoordinator windows;
        private readonly MailRewardEffects effects;
        private readonly BindingMap itemTooltip;
        private readonly SingleItemRewardBinder singleReward;
        private readonly GameToastBinder notice;
        private readonly UiAudioPlayback.OneShots sounds = new UiAudioPlayback.OneShots();
        private readonly List<GameObject> rows = new List<GameObject>();
        private BindingScope rowScope;
        private MailLetter[] letters = Array.Empty<MailLetter>();
        private MailLetter detailLetter;
        private MailClaimReceipt shownReceipt;
        private Func<MailReward, Sprite> equipmentArt;
        public Func<string, Sprite> ExtraItemIcon { private get; set; }
        public Func<MailReward[], Task> PrepareRewardArt { private get; set; }
        public Func<RewardNoticeBinder.Presentation,CancellationToken,Task> PresentReward { private get; set; }
        private bool history, loading, submitting, showingCover;
        private int loadGeneration, detailGeneration;
        private bool firstPage = true;
        private CancellationTokenSource detailRead;
        private float layerOpened=-1, singleUntil=-1, singleStarted, summaryAt;
        private CanvasGroup animatedLayer;
        private RectTransform animatedPanel;
        private Vector2 panelOrigin;
        private bool Closed => scope.Token.IsCancellationRequested;
        private T Get<T>(string key) where T:Object => view.Map.Require<T>(key);
        private string L(string key) => MailLabels.Text(key);
        // 构造邮箱绑定并准备行模板，无返回值。MailWindow view 是视图，BindingScope scope 是窗口生命周期，
        // ILocaleService locale 提供本地化，MailSession session 为邮件会话，Action close 关闭窗口，
        // Func<MailClaimReceipt,CancellationToken,Task> reconcile 在领取回执到达后异步同步账户。
        public MailWindowBinder(MailWindow view, BindingScope scope, ILocaleService locale, MailSession session,
            Action close, Func<MailClaimReceipt,CancellationToken,Task> reconcile)
        {
            panels=new UIPanelBase.Panels(scope.Token);
            this.view=view;this.scope=scope;this.session=session;this.close=close;this.reconcile=reconcile;
            view.FitSenderPortraits();
            effects=new MailRewardEffects(view.Map);
            itemTooltip=Get<GameObject>("tooltip").GetComponentInChildren<BindingMap>(true);
            singleReward=new SingleItemRewardBinder(SingleItemReward.ForInstance(Get<GameObject>("singleReward")),scope);
            notice=new GameToastBinder(GameToast.ForInstance(Get<GameObject>("messageChrome")));
            scope.Add(notice.Hide);
            windows=new WindowCoordinator(scope.Token);windows.ShowPageAsync(_=>Task.CompletedTask).GetAwaiter().GetResult();
            scope.Add(windows.Dispose);
            Hook(scope,"back",()=>{if(!windows.TryCloseOverlay())close();});
            Hook(scope,"inbox",()=>{if(!history)return;history=false;CancelDetailRead();windows.TryCloseOverlay();_ = LoadAsync();});
            Hook(scope,"history",()=>{if(history)return;history=true;CancelDetailRead();windows.TryCloseOverlay();_ = LoadAsync();});
            Get<GameButton>("back").FeedbackSound=GameUiFeedback.Sound.PageBack;
            var bulk=Get<GameButton>("claimAll");
            var states=bulk.spriteState;
            states.disabledSprite=bulk.image.sprite;
            bulk.spriteState=states;
            Hook(scope,"claimAll",OpenConfirmation);
            Hook(scope,"sort",()=>Message("sortHint"));
            Get<GameButton>("sort").FeedbackSound=GameUiFeedback.Sound.Silent;
            session.Changed+=OnSummary;session.Invalidated+=OnInvalidated;
            scope.Add(()=>{session.Changed-=OnSummary;session.Invalidated-=OnInvalidated;CancelDetailRead();rowScope?.Dispose();foreach(var row in rows)if(row)Object.Destroy(row);rows.Clear();Get<GameObject>("singleReward").SetActive(false);effects.Stop();sounds.FadeOut();Canvas.willRenderCanvases-=Animate;});
            Canvas.willRenderCanvases+=Animate;
            OnSummary(session.Summary);
        }
        public async Task InitializeAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            view.Show();
            Play("MailOpen");
            bool retryFailed=false;
            try { await session.RetryPendingAsync(scope.Token); }
            catch (OperationCanceledException) when (Closed) { return; }
            catch (Exception error) when (IsRequestError(error)) { retryFailed=true; }
            if(await LoadAsync()&&retryFailed&&!Closed)Message("retry");
        }
        private void Hook(BindingScope owner,string key,UnityAction action)
        {
            var button=Get<GameButton>(key);button.onClick.AddListener(action);
            owner.Add(()=>{if(button)button.onClick.RemoveListener(action);});
        }
        private void OnSummary(MailSummary summary)
        {
            if(Closed || summary==null)return;summaryAt=Time.unscaledTime;
            Get<GameText>("capacity").text=MailLabels.Format("capacity",summary.effectiveCount,summary.capacity);
            if(summary.energy!=null)Get<GameText>("energy").text=MailLabels.Format("energyValue",Number(summary.energy.balance),Number(summary.energy.naturalCap));
            if(summary.balances!=null){Get<GameText>("flags").text=MailLabels.Format("energyValue",Number(summary.balances.flags),Number(summary.balances.flagCap));Get<GameText>("gold").text=Number(summary.balances.gold);Get<GameText>("crystals").text=Number(summary.balances.crystals);}
            // OpenConfirmation gates submissions. Swapping in the white disabled sprite for a pending single claim flickers.
            bool hasMail=!history&&summary.effectiveCount>0;
            Get<GameButton>("claimAll").interactable=hasMail;
            Get<Image>("allArrow").color=new Color(116f/255,220f/255,0,hasMail?1:.25f);
            Get<GameText>("claimAllLabel").color=new Color(1,1,1,hasMail?1:.4f);
        }
        private void OnInvalidated(long version)
        {
            if(!Closed && !submitting && !loading)_=LoadAsync();
        }
        /// <summary>无参数，返回 Task&lt;bool&gt;。获取列表和本页奖励图标，仅将最新请求交给窗口渲染。</summary>
        private async Task<bool> LoadAsync()
        {
            if(Closed)return false;
            int generation=++loadGeneration;bool requestedHistory=history;loading=true;
            Message(null);Get<ScrollRect>("scroll").verticalNormalizedPosition=1;
            try
            {
                var page=await session.ListAsync(requestedHistory,null,scope.Token);
                scope.Token.ThrowIfCancellationRequested();
                if(Closed || generation!=loadGeneration)return false;
                if(page==null) {loading=false;_ = LoadAsync();return false;}
                var incoming=page.items ?? Array.Empty<MailLetter>();
                await PrepareIcons(incoming.SelectMany(item => item.attachments ?? Array.Empty<MailReward>()).ToArray());
                if(Closed || generation!=loadGeneration)return false;
                letters=incoming;RenderRows();Message(null);
                if (firstPage)
                {
                    firstPage = false;
                    // Start when the first response is on screen, even on a slow connection.
                    var list = Get<ScrollRect>("scroll").viewport;
                    float height = ((RectTransform)view.Root.transform).rect.height;
                    new ListEntrance(scope).Play(list, Vector2.up * (height * .35f), .25f);
                }
                return true;
            }
            catch(OperationCanceledException) when(Closed) { return false; }
            catch(Exception error) when(IsRequestError(error)) { if(!Closed && generation==loadGeneration)Message("error");return false; }
            finally {if(generation==loadGeneration)loading=false;}
        }
        // 无参数，返回 void。按当前信件刷新收件箱或历史列表，附件使用与详情相同的图标和品质框。
        private void RenderRows()
        {
            rowScope?.Dispose();rowScope=new BindingScope(scope.Token);
            foreach(var item in rows){if(item)Object.Destroy(item);}rows.Clear();
            var template=Get<GameObject>("row");
            foreach(var letter in letters)
            {
                var row=Object.Instantiate(template,template.transform.parent,false);row.name=global::AstralOath.Client.Core.NodeLabel.Format("Mail "+letter.deliveryId);row.SetActive(true);rows.Add(row);
                var map=row.GetComponent<BindingMap>();
                map.Require<GameText>("sender").text=letter.senderName ?? "";
                map.Require<GameText>("title").text=letter.title ?? "";
                map.Require<GameObject>("gm").SetActive(letter.letterType=="gm");
                SetArt(map.Require<Image>("avatar"),letter.senderIcon ?? "npc1004_s");
                map.Require<GameText>("timeLabel").text=L(history?"readTime":"remaining");
                map.Require<GameText>("time").text=TimeLabel(letter,history);
                var attachment=Attachment(letter);
                var tile=map.Require<BindingMap>("rewardItem");
                tile.gameObject.SetActive(attachment!=null);
                if(attachment!=null)
                    RewardItemBinder.Show(tile,itemTooltip,attachment.key,RewardArt(attachment),
                        attachment.quantity>1?Number(attachment.quantity):"",frame:EquipmentFrame(attachment));
                var inspect=map.Require<GameButton>("attachment");inspect.gameObject.SetActive(attachment!=null);
                BindAttachment(rowScope,inspect,map.Require<Image>("icon"),attachment);
                UnityAction inspectAction = () =>
                {
                    if (letter.templateId == "rookieAttendance" || letter.attachments?.Length>1) _ = OpenDetailAsync(letter);
                    else OpenTooltip(attachment, null, (RectTransform)inspect.transform);
                };
                inspect.onClick.AddListener(inspectAction);
                rowScope.Add(()=>{if(inspect)inspect.onClick.RemoveListener(inspectAction);});
                var action=map.Require<GameButton>("action");var caption=map.Require<GameText>("actionLabel");
                bool isGm=letter.letterType=="gm";
                caption.text=L(history?(isGm?"replay":letter.outcome=="expired"?"deleted":"claimed"):"claim");
                action.SetAvailability(!history || isGm, submitting);
                if(history&&!isGm){((Image)action.targetGraphic).sprite=Get<Image>("art__btn_white_r_p").sprite;((Image)action.targetGraphic).color=Color.white;}
                UnityAction click=()=>{if(submitting)return;if(isGm||letter.templateId=="shopPack")_=OpenDetailAsync(letter);else if(!history)_=ClaimAsync(letter);};
                action.onClick.AddListener(click);rowScope.Add(()=>{if(action)action.onClick.RemoveListener(click);});
            }
            Get<Image>("emptyIcon").enabled=letters.Length==0;Get<GameText>("empty").text=letters.Length==0?L(history?"emptyHistory":"empty"):"";
            Get<Image>("inboxSelected").enabled=!history;Get<Image>("historySelected").enabled=history;
            var inactive=new Color(1,1,1,.46f);
            Get<Image>("inboxIcon").color=history?inactive:Color.white;
            Get<Image>("historyIcon").color=history?Color.white:inactive;
            Get<GameText>("capacity").gameObject.SetActive(!history);
            Get<GameButton>("claimAll").gameObject.SetActive(!history);
            Get<GameButton>("sort").gameObject.SetActive(!history);
            Get<GameText>("historyHint").gameObject.SetActive(history);Get<GameText>("historyHint").text=L("historyHint");
            OnSummary(session.Summary);
        }
        private void CancelDetailRead()
        {
            detailGeneration++;var previous=detailRead;detailRead=null;previous?.Cancel();previous?.Dispose();
        }
        private async Task OpenDetailAsync(MailLetter letter)
        {
            CancelDetailRead();int opening=detailGeneration,page=loadGeneration;bool requestedHistory=history;
            var request=CancellationTokenSource.CreateLinkedTokenSource(scope.Token);detailRead=request;
            try
            {
                var current=await session.Api.ReadAsync(letter.deliveryId,request.Token);
                if(Closed||opening!=detailGeneration||page!=loadGeneration||requestedHistory!=history)return;detailLetter=current;
                windows.CloseOverlay("detail");
                windows.ShowOverlay("detail",layer=>
                {
                    ShowLayer(layer,"detail","detailPanel");
                    SetArt(Get<Image>("detailAvatar"),current.senderIcon);Get<Image>("detailGm").enabled=current.letterType=="gm";
                    Get<GameText>("detailSender").text=current.senderName;Get<GameText>("detailTime").text=TimeLabel(current,false);
                    Get<GameText>("detailBody").richText=false;Get<GameText>("detailBody").text=current.body;
                    var attachment=Attachment(current);SetRewardArt(Get<Image>("detailIcon"),attachment);
                    Get<GameButton>("detailAttachment").gameObject.SetActive(attachment!=null);
                    BindAttachment(layer,Get<GameButton>("detailAttachment"),Get<Image>("detailIcon"),attachment);
                    // A nested coordinator retains the letter while its attachment tooltip is open.
                    var children=new WindowCoordinator(layer.Token);children.ShowPageAsync(_=>Task.CompletedTask).GetAwaiter().GetResult();layer.Add(children.Dispose);
                    Hook(layer,"detailClose",()=>windows.CloseOverlay("detail"));
                    Hook(layer,"detailAttachment",()=>OpenTooltip(attachment,children,(RectTransform)Get<GameButton>("detailAttachment").transform));
                    var button=Get<GameButton>("detailClaim");bool active=current.outcome=="active";
                    button.interactable=true;((Image)button.targetGraphic).color=active?Color.white:new Color(1,1,1,.3f);
                    Hook(layer,"detailClaim",()=>{if(submitting)return;if(current.outcome!="active"){Message("already");return;}_=ClaimAsync(current);});
                });
            }
            catch(OperationCanceledException) when(Closed||opening!=detailGeneration) { }
            catch(Exception error) when(IsRequestError(error)) {if(!Closed&&opening==detailGeneration)Message("error");}
            finally {if(detailRead==request){detailRead=null;request.Dispose();}}
        }
        private MailReward Attachment(MailLetter letter)
        {
            var items=letter.attachments;
            if(items==null||items.Length==0)return null;
            if(items.Length==1)return items[0];
            return new MailReward{kind="bundle",name=letter.title,icon="gm_gift",quantity=1,children=items};
        }

        private string Describe(MailReward item) => item.children?.Length>0
            ? string.Join("\n",item.children.Select(child=>MailLabels.Format("bundleLine",child.name,Number(child.quantity))))
            : MailItemDescriptions.GetDescription(item);
        private string Kind(MailReward item)
        {
            var kind=MailItemDescriptions.GetKind(item);
            if(!string.IsNullOrEmpty(kind))return kind;
            return L(item.kind=="bundle"?"bundle":item.kind=="currency"?"currency":"attachment");
        }
        private string Owned(MailReward item) => item.kind=="energy"&&session.Summary?.energy!=null
            ? MailItemDescriptions.Owned(session.Summary.energy.balance):null;
        private string ReceiptFooter(MailReward item)
        {
            if(item.key=="dailyGoldBoost" && DateTimeOffset.TryParse(session.Summary?.dailyGoldBoostUntil,
                CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var until))
                return MailLabels.Format("boostUntil",until.ToLocalTime());
            return Owned(item);
        }
        // owner（BindingScope）为行级生命周期，button（GameButton）为附件入口，icon（Image）为附件图片，
        // item（MailReward）为当前奖励。返回 void，为长按信息绑定与列表一致的品质框。
        private void BindAttachment(BindingScope owner,GameButton button,Image icon,MailReward item)
        {
            if(item==null)return;
            HoldTooltipBinding.BindItem(owner,button.gameObject,(RectTransform)button.transform,itemTooltip,
                icon.sprite,Kind(item),item.name,Describe(item),Owned(item),EquipmentFrame(item) ?? ItemFrames.Resolve(itemTooltip,item.key,icon.sprite));
        }
        private void OpenTooltip(MailReward attachment,WindowCoordinator parent,RectTransform origin)
        {
            if(Closed||attachment==null)return;
            var coordinator=parent??windows;
            coordinator.ShowOverlay("tooltip",layer=>
            {
                ShowLayer(layer,"tooltip");SetRewardArt(Get<Image>("tooltipIcon"),attachment);
                Get<GameText>("tooltipName").richText=Get<GameText>("tooltipBody").richText=false;
                var description=Describe(attachment);
                var footer=Owned(attachment);
                float height=HoldTooltipBinding.FitDescription(view.Map,description,footer);
                ItemTooltipBinder.Show(view.Map,origin,Kind(attachment),attachment.name,description,
                    Mathf.Max(MailItemDescriptions.DesignHeight(attachment),height),footer);
                Hook(layer,"tooltipClose",()=>coordinator.CloseOverlay("tooltip"));
            });
        }
        private void OpenConfirmation()
        {
            if(Closed||submitting||history||session.Summary?.effectiveCount==0)return;
            string[] snapshot=letters.Select(m=>m.deliveryId).ToArray();
            windows.ShowOverlay("confirmation",layer=>
            {
                ShowLayer(layer,"confirmation");
                Hook(layer,"confirmCancel",()=>windows.CloseOverlay("confirmation"));
                Hook(layer,"confirmOk",()=>{if(submitting)return;windows.CloseOverlay("confirmation");_=ClaimAllAsync(snapshot);});
            });
        }
        private async Task ClaimAsync(MailLetter letter)
        {
            await SubmitAsync(()=>session.ClaimAsync(letter.deliveryId,scope.Token),false);
        }
        private async Task ClaimAllAsync(string[] snapshot)
        {
            await SubmitAsync(()=>session.ClaimAllAsync(snapshot,scope.Token),true);
        }
        private async Task SubmitAsync(Func<Task<MailClaimReceipt>> operation,bool bulk)
        {
            if(Closed||submitting)return;submitting=true;Message(null);OnSummary(session.Summary);
            foreach(var row in rows)
            {
                if(!row)continue;
                var action=row.GetComponent<BindingMap>().Require<GameButton>("action");
                action.SetAvailability(action.interactable, true);
            }
            try
            {
                var receipt=await operation();if(Closed)return;
                windows.TryCloseOverlay();
                // Only the authoritative receipt reaches resource reconciliation and presentation.
                if(reconcile!=null)await reconcile(receipt,scope.Token);
                if(Closed)return;
                await LoadAsync();if(Closed)return;
                await PresentReceipt(receipt,bulk);
            }
            catch(OperationCanceledException) when(Closed) { }
            catch(MailRequestException error)
            {
                if(!Closed&&await LoadAsync()&&!Closed)Message(error.Code=="no_eligible_mail"?"noEligible":error.Code);
            }
            catch(Exception error) when(IsRequestError(error)) {if(!Closed)Message("retry");}
            finally
            {
                submitting=false;
                if(!Closed)
                {
                    OnSummary(session.Summary);
                    foreach(var row in rows)
                    {
                        if(!row)continue;
                        var action=row.GetComponent<BindingMap>().Require<GameButton>("action");
                        bool allowed=!history||letters.FirstOrDefault(m=>row.name==global::AstralOath.Client.Core.NodeLabel.Format("Mail "+m.deliveryId))?.letterType=="gm";
                        action.SetAvailability(allowed, false);
                    }
                }
            }
        }
        /// <summary>MailReward[] items 是当前列表或领取回执的附件。返回 Task，资源加载失败时保留原内置图标与文字。</summary>
        private async Task PrepareIcons(MailReward[] items)
        {
            if(PrepareRewardArt==null || items==null || items.Length==0)return;
            try { await PrepareRewardArt(items); }
            catch(OperationCanceledException) when(Closed) { }
            catch(Exception error) { Debug.LogWarning("Mail attachment art: "+error.GetType().Name); }
        }

        /// <summary>MailClaimReceipt receipt 为已入账回执，bool bulk 表示是否批量领取。返回 Task，按本次实际奖励准备展示。</summary>
        private async Task PresentReceipt(MailClaimReceipt receipt,bool bulk)
        {
            await PrepareIcons(receipt.rewards);
            if(Closed)return;
            if(PresentReward==null){ShowReceipt(receipt,bulk);return;}
            var rewards=receipt.rewards??Array.Empty<MailReward>();
            if(receipt.presentation=="gmGift"&&!string.IsNullOrEmpty(receipt.cover))
            {
                // A GM cover and the itemized receipt are two views of the same already confirmed claim.
                var next=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var cancelled=scope.Token.Register(()=>next.TrySetCanceled());
                windows.ShowOverlay("reward",layer=>
                {
                    ShowLayer(layer,"reward");
                    shownReceipt=receipt;showingCover=true;
                    Get<GameText>("rewardBody").text=L("bundleResult");
                    PresentRewards();effects.Play();Play("BundleReward");Play("RewardTitle");
                    layer.Add(()=>{effects.Stop();showingCover=false;next.TrySetResult(false);});
                    Hook(layer,"rewardClose",()=>{next.TrySetResult(true);windows.CloseOverlay("reward");});
                });
                if(!await next.Task||Closed)return;
            }
            await PresentReward(new RewardNoticeBinder.Presentation
            {
                Title=L("rewardTitle"),CloseLabel=L("clickClose"),
                Message=bulk?L("bulkResult"):rewards.Length>1?L("bundleResult"):null,
                Items=rewards.Select(item=>new RewardNoticeBinder.Item
                {
                    ItemId=item.key,Icon=RewardArt(item),Frame=EquipmentFrame(item),
                    Name=item.name,Kind=Kind(item),Description=Describe(item),Footer=ReceiptFooter(item),
                    Quantity=Number(item.quantity)
                }).ToArray()
            },scope.Token);
        }

        // receipt（MailClaimReceipt）为已领取奖励，bulk（bool）表示批量领取。返回 void，供未接入通用奖励层的窗口使用。
        private void ShowReceipt(MailClaimReceipt receipt,bool bulk)
        {
            shownReceipt=receipt;var rewards=receipt.rewards??Array.Empty<MailReward>();
            if(!bulk&&receipt.presentation=="item"&&rewards.Length==1)
            {
                var reward=rewards[0];
                windows.ShowOverlay("singleReward",toast=>
                {
                    var single=Get<GameObject>("singleReward");single.transform.SetAsLastSibling();
                    var kind = reward.kind == "material" ? MailItemDescriptions.GetKind(reward) : null;
                    if (string.IsNullOrEmpty(kind))
                        kind = L(reward.kind=="energy"?"entryCurrency":reward.kind=="currency"||reward.key=="gold"?"currency":reward.kind=="material"?"enhancementStone":"attachment");
                    singleReward.PlayWithFrame(RewardArt(reward),Number(reward.quantity),kind,reward.name,reward.key,EquipmentFrame(reward));
                    toast.Add(()=>{singleReward.Stop();singleUntil=-1;});singleStarted=Time.unscaledTime;singleUntil=singleStarted+singleReward.Duration;
                });
                Play("SingleReward");return;
            }
            windows.ShowOverlay("reward",layer=>
            {
                ShowLayer(layer,"reward");showingCover=receipt.presentation=="gmGift"&&!string.IsNullOrEmpty(receipt.cover);
                Get<GameText>("rewardBody").text=L(bulk?"bulkResult":"bundleResult");
                PresentRewards();effects.Play();Play("BundleReward");Play("RewardTitle");
                Hook(layer,"rewardClose",()=>
                {
                    if(showingCover){showingCover=false;PresentRewards();effects.Play();Play("RewardTitle");}
                    else {effects.Stop();windows.CloseOverlay("reward");}
                });
            });
        }
        private void PresentRewards()
        {
            var rewards=shownReceipt.rewards??Array.Empty<MailReward>();
            Get<RectTransform>("rewardItems").gameObject.SetActive(!showingCover);
            var cover=Get<Image>("rewardCover");Get<GameObject>("rewardCoverCard").SetActive(showingCover);
            if(showingCover)SetArt(cover,"cover_"+shownReceipt.cover);
            int count=Math.Min(rewards.Length,20),limit=count<=6?3:7,columns=Math.Min(count,limit),rowCount=Math.Max(1,(count+limit-1)/limit);
            float side=count<=6?144f:76f,xPitch=count<=6?159f:side*1.24f,yPitch=count<=6?150f:side;
            for(int i=0;i<20;i++)
            {
                var tile=Get<GameObject>("rewardTile"+i);tile.SetActive(!showingCover&&i<count);
                if(i>=count)continue;
                var rt=(RectTransform)tile.transform;rt.anchorMin=rt.anchorMax=rt.pivot=Vector2.one*.5f;rt.sizeDelta=Vector2.one*side;
                rt.anchoredPosition=new Vector2((i%limit-(columns-1)/2f)*xPitch,((rowCount-1)/2f-i/limit)*yPitch+(count<=6?10:0));
                SetRewardArt(Get<Image>("rewardIcon"+i),rewards[i]);
                Get<GameText>("rewardQuantity"+i).text=Number(rewards[i].quantity);
            }
            Get<GameObject>("reward").GetComponent<MailLayout>().PresentGrid(count);
        }
        private void ShowLayer(BindingScope layer,string key,string panel=null)
        {
            var root=Get<GameObject>(key);root.transform.SetAsLastSibling();panels.OpenScoped(root,layer);
            layer.Add(()=>{if(animatedLayer&&animatedLayer.gameObject==root){if(animatedPanel)animatedPanel.anchoredPosition=panelOrigin;animatedLayer=null;animatedPanel=null;}});
            if(animatedPanel)animatedPanel.anchoredPosition=panelOrigin;
            animatedLayer=root.GetComponent<CanvasGroup>();layerOpened=Time.unscaledTime;
            animatedPanel=panel==null?null:Get<RectTransform>(panel);if(animatedPanel){panelOrigin=animatedPanel.anchoredPosition;animatedPanel.anchoredPosition=panelOrigin+new Vector2(0,-18);}
        }
        private void Animate()
        {
            if(Closed||!view.Root)return;
            var panel=Get<RectTransform>("detailPanel");var bounds=((RectTransform)view.Root.transform).rect.size;float fit=Mathf.Min(1f,Mathf.Min(bounds.x*.90f/1440f,bounds.y*.84f/765f));panel.localScale=Vector3.one*fit;var balances=Get<RectTransform>("balancesFrame");balances.localScale=Vector3.one*Mathf.Min(1f,Mathf.Max(.5f,(bounds.x-700f)/Mathf.Max(1f,balances.rect.width)));
            effects.Update();
            if(animatedLayer)
            {
                float progress=Mathf.SmoothStep(0,1,Mathf.Clamp01((Time.unscaledTime-layerOpened)/.16f));
                if(animatedPanel)animatedPanel.anchoredPosition=panelOrigin+new Vector2(0,-18*(1-progress));
            }
            if(singleUntil>=0)
            {
                singleReward.Update(Time.unscaledTime-singleStarted);
                if(Time.unscaledTime>=singleUntil){windows.CloseOverlay("singleReward");singleUntil=-1;}
            }
        }
        private void Message(string key)
        {
            if(key==null){notice.Hide();return;}
            Get<GameObject>("messageChrome").transform.SetAsLastSibling();
            notice.Show(L(key),scope);
            if(key!="loading")Play(key=="sortHint"?"UiConfirm":"UiBlocked");
        }
        // resolve（Func<MailReward, Sprite>）为启动页注入的装备图册查询。返回 void，邮箱不直接依赖背包模块。
        public void ConfigureGearCards(Func<MailReward, Sprite> resolve) => equipmentArt = resolve;

        // reward（MailReward）为附件或领取回执。返回 Sprite，仅为自定义装备指定品质框，其余由物品表解析。
        private Sprite EquipmentFrame(MailReward reward)
        {
            if (reward?.kind != "equipment" || reward.key?.StartsWith("mail_",StringComparison.Ordinal) != true) return null;
            var key = reward.equipment?.grade switch
            {
                "normal" => "rewardGrade1", "good" => "rewardGrade2", "rare" => "rewardGrade3",
                "heroic" => "rewardGrade4", "epic" => "rewardGrade5", _ => null
            };
            return key == null ? null : itemTooltip.Require<Image>(key).sprite;
        }

        // image（Image）为显示节点，reward（MailReward）为附件。返回 void，同步图片、可见性和底框。
        private void SetRewardArt(Image image, MailReward reward)
        {
            image.sprite=RewardArt(reward);
            image.enabled=image.sprite;
            // List, detail, tooltip and legacy reward tiles all own a parent frame.
            image.transform.parent.GetComponent<Image>().sprite=EquipmentFrame(reward) ?? ItemFrames.Resolve(itemTooltip,reward?.key,image.sprite);
        }

        // reward（MailReward）为附件或领取回执。返回 Sprite，装备交给背包的同一查询入口，其他物品按原图标解析。
        private Sprite RewardArt(MailReward reward)
        {
            if (reward?.kind == "equipment" && equipmentArt != null)
                return equipmentArt(reward);
            var sprite = ExtraItemIcon?.Invoke(reward?.icon);
            if (sprite)return sprite;
            if(string.IsNullOrEmpty(reward?.icon))return null;
            // Shop and attendance mail can carry the inventory catalog's icon id for the same currency.
            var art=reward.icon switch
            {
                "token_ticket_special"=>"to_mystic",
                "token_ticket_moon"=>"to_galaxy",
                _=>reward.icon
            };
            try{return Get<Image>("art_"+art).sprite;}
            catch(InvalidOperationException){return null;}
        }

        private void SetArt(Image image,string id)
        {
            if(string.IsNullOrEmpty(id)){image.enabled=false;return;}
            try {image.sprite=Get<Image>("art_"+id).sprite;image.enabled=image.sprite;}
            catch(InvalidOperationException){image.sprite=null;image.enabled=false;}
        }
        private void Play(string name)=>sounds.Play(Get<AudioSource>("audio"),Get<AudioSource>("sound_"+name).clip);
        private static string Number(long value)=>value.ToString("N0",CultureInfo.InvariantCulture);
        private string TimeLabel(MailLetter letter,bool read)
        {
            if(!read&&letter.outcome=="expired")return L("expired");
            if(!DateTimeOffset.TryParse(read?letter.historyAt:letter.expiresAt,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var time))return "";
            DateTimeOffset now=DateTimeOffset.UtcNow;
            if(DateTimeOffset.TryParse(session.Summary?.serverUtc,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var server))now=server+TimeSpan.FromSeconds(Time.unscaledTime-summaryAt);
            TimeSpan span=read?now-time:time-now;
            if(span.TotalSeconds<=0)return L(read?"now":"expired");
            if(span.TotalDays>=1)return MailLabels.Format(read?"agoDays":"days",(int)Math.Ceiling(span.TotalDays));
            if(span.TotalHours>=1)return MailLabels.Format(read?"agoHours":"hours",(int)Math.Ceiling(span.TotalHours));
            return MailLabels.Format(read?"agoMinutes":"minutes",Math.Max(1,(int)Math.Ceiling(span.TotalMinutes)));
        }
        private static bool IsRequestError(Exception error)=>error is System.IO.IOException||error is HttpRequestException||error is OperationCanceledException;
    }
}
