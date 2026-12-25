using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed partial class HeroInventoryBinder
    {
        const string TransferQuestion="home/transfer-confirm";
        const int SlotCount=12;
        // HeroBgSlot is a 361x112 sprite with a 334x97 visible plate. Keep the
        // transparent gutters outside the grid and out of the card's hit area.
        static readonly Vector4 TransferGutter=new Vector4(18,9,9,6);
        static readonly Vector2 TransferPlate=new Vector2(334,97);
        bool transferOpen,excludeMoonlight;
        readonly bool[] transferGrades={false,true,true};
        readonly List<string> transferSelection=new List<string>();
        readonly Card[] transferCards=new Card[SlotCount];
        BindingMap transfer;
        GameObject transferFilter;
        string priorHero;
        RosterPageLayout TransferHeader => inventoryMap.Require<RectTransform>("rosterHeaderComposition").GetComponent<RosterPageLayout>();
        T Tr<T>(string key) where T:UnityEngine.Object => transfer.Require<T>(key);

        // owner（BindingScope）管理英雄页的事件、按钮文字轻投影与临时卡片。返回 void，绑定传送页面并初始化空槽。
        void BindTransfer(BindingScope owner)
        {
            transfer=Inv<BindingMap>("transfer");
            transferFilter=Tr<GameObject>("filter");
            transfer.gameObject.SetActive(false);
            transferOpen=false;
            transferSelection.Clear();
            for(int i=0;i<SlotCount;i++)
            {
                var empty=(RectTransform)Tr<RectTransform>("slot"+i).Find("Empty");
                empty.anchorMin=new Vector2(-TransferGutter.x/TransferPlate.x,-TransferGutter.y/TransferPlate.y);
                empty.anchorMax=Vector2.one+new Vector2(TransferGutter.z/TransferPlate.x,TransferGutter.w/TransferPlate.y);
            }
            var entry=Inv<GameButton>("openTransfer");
            new SoftTextShadow(owner).Bind(entry.GetComponentInChildren<GameText>(true));
            entry.BindBack(owner,()=>BeginTransfer(owner.Token));
            Tr<GameButton>("auto").BindForWindow(owner,AutoTransfer);
            Tr<GameButton>("submit").BindForWindow(owner,ConfirmTransfer);
            Tr<GameButton>("options").BindForWindow(owner,()=>
            {
                if (acting)return;
                transferFilter.SetActive(!transferFilter.activeSelf);
                PaintAutoSelection();
            });
            Tr<GameButton>("exclude").BindForWindow(owner,()=>{excludeMoonlight=!excludeMoonlight;PaintAutoSelection();});
            for(int i=0;i<3;++i)
            {
                int grade=i;
                Tr<GameButton>("stars"+i).BindForWindow(owner,()=>{transferGrades[grade]=!transferGrades[grade];PaintAutoSelection();});
            }
            Canvas.willRenderCanvases+=FitTransferCards;
            owner.Add(()=>
            {
                Canvas.willRenderCanvases-=FitTransferCards;
                if (transfer)transfer.gameObject.SetActive(false);
                if (transferOpen && inventoryMap)TransferHeader.SetTransferHeader(false);
                if (transferOpen && formHeader)AccountHeader.ShowPage(formHeader,AccountHeaderPage.Hero);
                transferSelection.Clear();
                transferOpen=false;
                foreach(var card in transferCards)
                    if(card?.Root){card.ClearArt();UnityEngine.Object.Destroy(card.Root.gameObject);}
                Array.Clear(transferCards,0,transferCards.Length);
            });
        }

        void PaintAutoSelection()
        {
            for(int i=0;i<3;++i)
            {
                var button=Tr<GameButton>("stars"+i);
                button.image.sprite=Tr<Image>(transferGrades[i]?"optionOn":"optionOff").sprite;
                var label=Tr<GameText>("grade"+i);
                label.text=GameText.Format(locale,ActionText+"rarity",4-i);
                label.color=transferGrades[i]?Color.black:Color.white;
            }
            Tr<Image>("check").enabled=excludeMoonlight;
        }

        async Task BeginTransfer(CancellationToken token)
        {
            if(acting||transferOpen||growthApi==null||switchingForm||GrowthOverlayVisible||sending)return;
            acting=true;
            try
            {
                // Re-read equipment, flags, team membership and server prices after any edits.
                var fresh=await DelayedLoadingHint.RunAsync(()=>growthApi.FetchAsync(token),()=>HeroNotice("busy"),token);
                token.ThrowIfCancellationRequested();
                snapshot=fresh;
                priorHero=selected?.instanceId;
                transferOpen=true;
                transferSelection.Clear();
                transferFilter.SetActive(false);
                growthTooltip.Hide();
                CloseRosterTools();
                SetExpanded(false);
                portrait.SetVisible(false);
                view.RosterDetail.gameObject.SetActive(false);
                view.RosterCollapsedFooter.gameObject.SetActive(false);
                view.Expand.gameObject.SetActive(false);
                TransferHeader.SetTransferHeader(true);
                if(formHeader)AccountHeader.ShowPage(formHeader,AccountHeaderPage.Growth);
                preferredRosterId=null;
                selected=null;
                ++growthRead;
                selectedGrowthId=null;
                Refresh(true);
                PaintTransfer();
                await panels.SetVisibleAsync(transfer.gameObject,true);
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(Exception e)
            {
                Debug.LogWarning("Open transfer: "+e.GetType().Name);
                if (token.IsCancellationRequested)return;
                if(transferOpen)RestoreRosterAfterTransfer();
                HeroNotice("error");
            }
            finally {acting=false;}
        }

        async Task LeaveTransfer()
        {
            if (acting || CloseRosterTools())return;
            if (transferFilter.activeSelf){transferFilter.SetActive(false);return;}
            acting=true;
            try
            {
                await panels.SetVisibleAsync(transfer.gameObject,false);
                if(screen==null||screen.Token.IsCancellationRequested)return;
                RestoreRosterAfterTransfer();
            }
            finally {acting=false;}
        }

        void RestoreRosterAfterTransfer()
        {
            transferOpen=false;
            transfer.gameObject.SetActive(false);
            transferSelection.Clear();
            foreach(var card in transferCards)
            {
                if(card==null || !card.Root)continue;
                card.ClearArt();
                card.Root.gameObject.SetActive(false);
            }
            preferredRosterId=priorHero;
            view.Expand.gameObject.SetActive(true);
            TransferHeader.SetTransferHeader(false);
            SetExpanded(false);
            if(formHeader)AccountHeader.ShowPage(formHeader,AccountHeaderPage.Hero);
            Refresh(true,true);
        }

        // 无参数，返回 void。按星级和月光筛选重新分配槽位，在原阅读位置刷新候选与收益。
        void AutoTransfer()
        {
            if(acting)return;
            transferFilter.SetActive(false);
            transferSelection.Clear();
            foreach(var hero in RosterHeroes(snapshot.heroes,view.Search.text.Trim()).Reverse())
            {
                if(transferSelection.Count>=Math.Min(SlotCount,snapshot.heroes.Length-1))break;
                if(!hero.canTransfer||hero.stars<2||hero.stars>4||!transferGrades[4-hero.stars])continue;
                if(!artwork.TryGetValue(hero.templateId,out var art))continue;
                if(excludeMoonlight && (art.elementId=="dark"||art.elementId=="light"))continue;
                transferSelection.Add(hero.instanceId);
            }
            if(transferSelection.Count==0)HeroNotice("none");
            Refresh(resetScroll:false);
            PaintTransfer();
        }

        // hero（HeroInventoryItem）是候选行或已选槽位的英雄。返回 void，切换其选择状态，列表缩短时仅收回超出尾端的偏移。
        void ToggleTransfer(HeroInventoryItem hero)
        {
            if(acting || hero==null || !transferOpen || rosterWindows.IsOverlayOpen(TransferQuestion))return;
            if(transferFilter.activeSelf){transferFilter.SetActive(false);return;}
            if(!transferSelection.Remove(hero.instanceId))
            {
                if(!hero.canTransfer){HeroNotice("blocked");return;}
                if(transferSelection.Count>=SlotCount){HeroNotice("limit");return;}
                if(transferSelection.Count>=snapshot.heroes.Length-1){HeroNotice("last");return;}
                transferSelection.Add(hero.instanceId);
            }
            Refresh(resetScroll:false);
            PaintTransfer();
        }

        void FitTransferCards()
        {
            if(!transferOpen || !transfer || !transfer.gameObject.activeInHierarchy)return;
            foreach(var card in transferCards)
            {
                if(card==null || !card.Root || !card.Root.gameObject.activeSelf)continue;
                var bounds=((RectTransform)card.Root.parent).rect;
                // Empty plates and unit bars share a footprint, including the sloping edges.
                card.Root.localScale=new Vector3(bounds.width/TransferPlate.x,bounds.height/TransferPlate.y,1);
            }
        }

        void PaintTransfer()
        {
            var rewards=new Dictionary<string,int>{{"gold",0},{"silverTransmitStones",0}};
            for(int i=0;i<SlotCount;i++)
            {
                var card=transferCards[i];
                if(i>=transferSelection.Count)
                {
                    if(card!=null){card.ClearArt();card.Root.gameObject.SetActive(false);}
                    continue;
                }
                var hero=snapshot.heroes.First(h=>h.instanceId==transferSelection[i]);
                if(card==null)
                {
                    var row=UnityEngine.Object.Instantiate(view.RosterRow,Tr<RectTransform>("slot"+i),false);
                    transferCards[i]=card=new Card(row,true){Images=images};
                    card.Root.anchorMin=card.Root.anchorMax=Vector2.one*.5f;
                    card.Root.pivot=new Vector2((TransferGutter.x+TransferPlate.x*.5f)/FocusedRosterScroll.CardSize.x,
                        (TransferGutter.y+TransferPlate.y*.5f)/FocusedRosterScroll.CardSize.y);
                    row.GetComponent<Image>().raycastPadding=TransferGutter;
                    card.Root.anchoredPosition=Vector2.zero;
                    card.Root.sizeDelta=FocusedRosterScroll.CardSize;
                    card.Button.BindForWindow(screen,()=>ToggleTransfer(card.Item));
                }
                artwork.TryGetValue(hero.templateId,out var art);
                card.Display(hero,Name(hero),Level(hero),art,star,awakenedStar,false,hero.level);
                rewards["gold"]+=hero.transferGold;
                rewards["silverTransmitStones"]+=hero.transferStones;
                if(hero.transferFlowers>0)
                {
                    rewards.TryGetValue(hero.transferFlower,out int amount);
                    rewards[hero.transferFlower]=amount+hero.transferFlowers;
                }
            }
            var sorted=rewards.Where(x=>x.Key=="gold"||x.Value>0).ToArray();
            for(int i=0;i<5;++i)
            {
                var frame=Tr<Image>("frame"+i);
                frame.gameObject.SetActive(i<sorted.Length);
                if(i>=sorted.Length)continue;
                var item=TransferItem(sorted[i].Key,sorted[i].Value);
                frame.sprite=item.Frame;
                SetSprite(Tr<Image>("icon"+i),item.Icon);
                Tr<GameText>("count"+i).text=item.Quantity;
            }
        }

        RewardNoticeBinder.Item TransferItem(string id,long count)
        {
            var item=new HeroGrowthItem{icon=id=="gold"?"token_gold":id=="silverTransmitStones"?"token_hero1":id,
                rarity=id=="gold"?1:id=="ma_elemental_1"?2:id=="ma_elemental_3"?4:3};
            return new RewardNoticeBinder.Item{Icon=GrowthItemIcon(item), Frame=Quality(item), HasMaterialFrame=true,
                Name=locale.Resolve("shop.rewardName."+id),
                Kind=locale.Resolve(id is "gold" or "silverTransmitStones"?"commerce.kind.currency":"shop.kind.grade"),
                Quantity=count.ToString("N0",CultureInfo.InvariantCulture)};
        }

        void ConfirmTransfer()
        {
            if(acting || !transferOpen)return;
            transferFilter.SetActive(false);
            if(transferSelection.Count==0){HeroNotice("empty");return;}
            var operation=new HeroActionRequest{kind="transfer",instanceIds=transferSelection.ToArray()};
            var panel=Inv<BindingMap>("transferQuestion");
            rosterWindows.ShowOverlay(TransferQuestion,opening=>
            {
                var prompt=Inv<GameObject>("transferPrompt");
                panels.OpenScoped(prompt,opening);
                panel.Require<GameText>("title").text="";
                var body=panel.Require<GameText>("body");
                // The common two-line warning sits 65 screen pixels above the
                // default centre at 1320 high. Leave its wrapping area unchanged.
                body.margin=new Vector4(0,-53,0,53);
                body.richText=true;
                body.text=GameText.Format(locale,ActionText+"confirm",operation.instanceIds.Length);
                panel.Require<GameText>("cancelLabel").text=locale.Resolve("arena.cancel");
                panel.Require<GameText>("confirmLabel").text=locale.Resolve("arena.confirm");
                panel.Require<GameButton>("cancel").BindForWindow(opening,()=>{if(!acting)rosterWindows.CloseOverlay(TransferQuestion);});
                panel.Require<GameButton>("confirm").BindBack(opening,()=>SubmitTransfer(operation,screen.Token));
            });
        }

        // command（HeroActionRequest）为确认的传送名单，token（CancellationToken）随页面关闭取消。返回 Task，服务端处理和奖励展示结束后完成。
        async Task SubmitTransfer(HeroActionRequest command,CancellationToken token)
        {
            if(acting || !transferOpen)return;
            acting=true;
            try
            {
                var result=await DelayedLoadingHint.RunAsync(()=>growthApi.SendHeroAction(command,token),()=>HeroNotice("busy"),token);
                token.ThrowIfCancellationRequested();
                rosterWindows.CloseOverlay(TransferQuestion);
                transferSelection.Clear();
                snapshot.heroes=snapshot.heroes.Where(h=>!command.instanceIds.Contains(h.instanceId)).ToArray();
                snapshot.used=snapshot.heroes.Length;
                Refresh(resetScroll:false);
                PaintTransfer();
                if(TransferReward!=null)
                    await TransferReward(new RewardNoticeBinder.Presentation
                    {
                        Title=locale.Resolve(ActionText+"earned"),Message=locale.Resolve(ActionText+"received"),
                        CloseLabel=locale.Resolve(ActionText+"close"),
                        Items=result.rewards.Select(r=>TransferItem(r.itemId,r.quantity)).ToArray()
                    },token);
                else HeroNotice("received");
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(Exception e)
            {
                Debug.LogWarning("Transfer: "+e.GetType().Name);
                if(token.IsCancellationRequested)return;
                rosterWindows.CloseOverlay(TransferQuestion);
                transferSelection.Clear();
                PaintTransfer();
                await RecheckHeroes(token);
                HeroNotice(e is HeroGrowthRejectedException?"blocked":"error");
            }
            finally {acting=false;}
        }
    }
}
