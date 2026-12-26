using System;
using System.Collections.Generic;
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
        public Func<CancellationToken,Task> RepresentativeChanged { get; set; }
        public Func<RewardNoticeBinder.Presentation,CancellationToken,Task> TransferReward { get; set; }
        const string ActionText = "home.heroAction.";
        GameToastBinder actionToast;
        bool acting;

        // 参数 owner（BindingScope）管理本页事件与取消令牌。返回 void，绑定英雄标记和传送，锁音在操作成功后播放。
        void BindHeroActions(BindingScope owner)
        {
            actionToast = new GameToastBinder(GameToast.ForInstance(Inv<GameObject>("heroToast")));
            // The unselected crown/star in the Dec 19 recording reach RGB 128 over
            // black. These are white UI/Default glyphs, not a darkening overlay.
            const float level=128f/255f;
            float alpha=QualitySettings.activeColorSpace==ColorSpace.Linear?Mathf.GammaToLinearSpace(level):level;
            for (int i=0;i<3;++i)
            {
                int which = i;
                Inv<Image>("heroIcon"+i).color=new Color(1f,1f,1f,alpha);
                var button = Inv<GameButton>("heroMark"+which);
                if (which==2)
                {
                    button.FeedbackSound=GameUiFeedback.Sound.Silent;
                    button.KeepBrightnessWhenDisabled=true;
                }
                button.BindBack(owner,()=>MarkHero(which,owner.Token));
            }
            BindTransfer(owner);
        }

        // 无参数。返回 void，按选中英雄的代表、收藏、锁定状态同步显示预制中的白底和黑色图标。
        void PaintHeroActions()
        {
            if(actionToast==null) return;
            for(int i=0;i<3;++i)
            {
                bool on=selected!=null && (i==0?selected.representative:i==1?selected.favorite:selected.locked);
                Inv<Image>("heroPlate"+i).enabled=on;
                Inv<Image>("heroOn"+i).enabled=on;
                Inv<Image>("heroIcon"+i).enabled=!on;
                Inv<GameButton>("heroMark"+i).interactable=growthApi!=null && selected!=null;
            }
        }

        void HeroNotice(string key, string argument=null)
        {
            if(screen==null || screen.Token.IsCancellationRequested)return;
            actionToast.Show(argument==null ? locale.Resolve(ActionText+key) : GameText.Format(locale,ActionText+key,argument),screen);
        }

        // 提交英雄标记，index 为 int 操作序号，token 为 CancellationToken 页面生命周期，返回 Task 至回执处理完成。
        async Task MarkHero(int index,CancellationToken token)
        {
            if(acting || sending || switchingForm || growthApi==null || selected==null || transferOpen)return;
            var target=selected;
            if(index==0 && target.representative){HeroNotice("already");return;}
            var command=new HeroActionRequest
            {
                kind=index==0?"representative":index==1?"favorite":"lock",
                enabled=index==0 || (index==1?!target.favorite:!target.locked),
                instanceIds=new[]{target.instanceId}
            };
            acting=true;
            try
            {
                await growthApi.SendHeroAction(command,token);
                token.ThrowIfCancellationRequested();
                if(index==2) GameUiFeedback.Play(view.Back,GameUiFeedback.Sound.ItemLock);
                if(index==0)
                {
                    foreach(var hero in snapshot.heroes)hero.representative=hero.instanceId==target.instanceId;
                    HeroNotice("set",Name(target));
                }
                else if(index==1)
                {
                    target.favorite=command.enabled;
                    HeroNotice(command.enabled?"favoriteOn":"favoriteOff",Name(target));
                }
                else
                {
                    target.locked=command.enabled;
                    HeroNotice(command.enabled?"lockOn":"lockOff");
                }
                Refresh(resetScroll:index==1,revealSelected:true);
                if(index==0) await RefreshRepresentative(token);
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(Exception e)
            {
                Debug.LogWarning("Hero preference: "+e.GetType().Name);
                HeroNotice("error");
                await RecheckHeroes(token);
            }
            finally {acting=false;}
        }

        async Task RefreshRepresentative(CancellationToken token)
        {
            if (RepresentativeChanged==null || token.IsCancellationRequested) return;
            try { await RepresentativeChanged(token); }
            catch(OperationCanceledException) when(token.IsCancellationRequested){}
            // The write already succeeded. A profile refresh failure must not retry the operation.
            catch(Exception error){Debug.LogWarning("Profile refresh: "+error.GetType().Name);}
        }

        async Task RecheckHeroes(CancellationToken token)
        {
            try
            {
                var fresh=await growthApi.FetchAsync(token);
                token.ThrowIfCancellationRequested();
                snapshot=fresh;
                Refresh(true,true);
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(Exception e){Debug.LogWarning("Hero roster reload: "+e.GetType().Name);}
        }

        IEnumerable<HeroInventoryItem> ArrangeRoster(HeroInventoryItem[] owned,string query)
        {
            var sorted=RosterHeroes(owned,query);
            if(transferOpen)
                return sorted.Where(h=>!transferSelection.Contains(h.instanceId)).OrderByDescending(h=>h.canTransfer);
            return sorted.OrderByDescending(h=>h.favorite);
        }
    }
}
