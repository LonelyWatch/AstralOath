using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Dungeons
{
    public sealed class DungeonRewardBinder
    {
        readonly DungeonReward view;readonly ILocaleService locale;readonly DungeonUiServices services;readonly Func<Task> confirm;
        public DungeonRewardBinder(DungeonReward view,ILocaleService locale,DungeonUiServices services,Func<Task> confirm)
        {this.view=view;this.locale=locale;this.services=services;this.confirm=confirm;}
        public async Task OpenAsync(BindingScope scope,DungeonRewardDto result)
        {
            if(result==null||string.IsNullOrEmpty(result.battleId))throw new ArgumentException("An authoritative dungeon receipt is required.",nameof(result));
            scope.Token.ThrowIfCancellationRequested();view.Hide();scope.Add(()=>{if(view.Root)view.Hide();});
            DungeonUiBits.Fit(view,view.Get<RectTransform>("layout"),scope);
            var notice=new GameToastBinder(GameToast.ForInstance(view.Get<GameObject>("notice")));scope.Add(notice.Hide);
            var status=view.Get<GameText>("status");status.text="";
            var title=view.Get<GameText>("title");title.text=L(result.outcome=="ally_win"?"victory":"result");title.gameObject.SetActive(result.outcome!="ally_win");
            view.Get<GameText>("mvpName").text=result.mvp?.name??"";view.Get<GameText>("mvpLabel").text=L("mvp");
            view.Get<GameText>("mvpLabel").transform.parent.gameObject.SetActive(result.mvp!=null);
            view.Get<GameText>("rewardTitle").text=result.energyRefund>0&&result.outcome=="enemy_win"
                ? string.Format(CultureInfo.InvariantCulture,L("refund"),result.energyRefund) : L("received");
            view.Get<GameText>("rank").text=result.rank.ToString(CultureInfo.InvariantCulture);
            view.Get<GameText>("accountExp").text=string.Format(CultureInfo.InvariantCulture,L("accountExp"),result.accountExperience);
            var account=view.Get<BindingMap>("account");DungeonUiBits.Sprite(account.Require<Image>("face"),result.accountFace);
            bool progress=result.rankExpCurrent.HasValue&&result.rankExpRequired.HasValue&&result.rankExpCurrent.Value>=0&&result.rankExpRequired.Value>0&&result.rankExpCurrent.Value<=result.rankExpRequired.Value;
            account.Require<GameObject>("progressRoot").SetActive(progress);account.Require<GameText>("percent").gameObject.SetActive(progress);
            if(progress)
            {
                float fraction=(float)((double)result.rankExpCurrent.Value/result.rankExpRequired.Value);account.Require<Image>("progress").fillAmount=fraction;
                account.Require<GameText>("percent").text=(fraction*100d).ToString("0.0",CultureInfo.InvariantCulture)+"%";
            }
            view.Get<GameText>("confirmLabel").text=L("confirm");view.Get<GameText>("detailsLabel").text=L("statistics");view.Get<GameText>("sellLabel").text=L("sell");
            bool arranging=false,selling=false;var chosen=new HashSet<DungeonItemDto>();var sold=new HashSet<DungeonItemDto>();var cells=new Dictionary<DungeonItemDto,BindingMap>();
            var arrange=view.Get<GameButton>("arrange");var arrangeInk=(Image)arrange.targetGraphic;var normalSprite=arrangeInk.sprite;var originalState=arrange.spriteState;var label=view.Get<GameText>("arrangeLabel");var normalColor=label.color;
            bool CanSell(DungeonItemDto item)=>!sold.Contains(item)&&!string.IsNullOrEmpty(item.instanceId)&&services.SellRewards!=null&&(services.CanSellReward?.Invoke(item)??false);
            void Hint(string key){if(services.Notify!=null)services.Notify("dungeon."+key);else notice.Show(L(key),scope);}
            void PaintActions()
            {
                DungeonUiBits.Visible(view.Get<GameObject>("normalActions"),!arranging);DungeonUiBits.Visible(view.Get<GameObject>("sellActions"),arranging);
                label.text=L(arranging?"cancel":"arrange");label.color=arranging?Color.black:normalColor;
                arrangeInk.sprite=arranging?view.Get<Image>("arrangeWhite").sprite:normalSprite;
                var state=originalState;if(arranging)state.pressedSprite=view.Get<Image>("arrangeWhite").sprite;arrange.spriteState=state;
                view.Get<GameText>("selectedCount").text=string.Format(CultureInfo.InvariantCulture,L("selectedCount"),chosen.Count);
                view.Get<GameText>("rewardCount").text="+"+(result.items.Length-sold.Count).ToString(CultureInfo.InvariantCulture);
                arrange.interactable=!selling;view.Get<GameButton>("sell").interactable=!selling&&chosen.Count>0;
                foreach(var pair in cells)
                {
                    pair.Value.gameObject.SetActive(!sold.Contains(pair.Key));pair.Value.Require<GameObject>("unsellable").SetActive(arranging&&!CanSell(pair.Key));
                    pair.Value.Require<GameObject>("chosen").SetActive(arranging&&chosen.Contains(pair.Key));pair.Value.Require<GameButton>("button").interactable=!selling;
                    pair.Value.Require<GameObject>("chosenHighlight").SetActive(arranging&&chosen.Contains(pair.Key));
                }
            }
            arrange.Bind(scope,_=>{if(!selling){arranging=!arranging;chosen.Clear();PaintActions();}return Task.CompletedTask;});
            var inventory=view.Get<GameButton>("inventory");inventory.interactable=services.OpenInventory!=null;
            inventory.Bind(scope,_=>services.OpenInventory(scope),()=>services.OpenInventory!=null);
            view.Get<GameButton>("sell").Bind(scope,async _=>
            {
                if(selling||!arranging||chosen.Count==0||services.SellRewards==null)return;
                var selection=chosen.ToArray();if(selection.Any(item=>!CanSell(item))){Hint("unsellable");return;}
                selling=true;PaintActions();
                try
                {
                    if(!await services.SellRewards(selection,scope))return;
                    scope.Token.ThrowIfCancellationRequested();foreach(var item in selection)sold.Add(item);chosen.Clear();
                }
                finally{selling=false;if(!scope.Token.IsCancellationRequested)PaintActions();}
            },()=>!selling&&chosen.Count>0);
            view.Get<GameButton>("confirm").BindBack(scope,async()=>{if(!arranging&&!selling)await confirm();});
            var details=view.Get<GameButton>("details");details.interactable=services.ShowStatistics!=null;
            details.Bind(scope,_=>services.ShowStatistics(result,scope),()=>services.ShowStatistics!=null);
            for(int i=0;i<4;i++)
            {
                var row=view.Get<BindingMap>("hero"+i);var hero=i<result.heroes.Length?result.heroes[i]:null;row.gameObject.SetActive(hero?.hero!=null);if(hero?.hero==null)continue;
                PaintAvatar(row.Require<BindingMap>("avatar"),hero.hero);row.Require<GameText>("name").text=hero.hero.name;
                row.Require<GameText>("level").text=hero.hero.level.ToString(CultureInfo.InvariantCulture)+(hero.hero.maxLevel>0?"/"+hero.hero.maxLevel.ToString(CultureInfo.InvariantCulture):"");
                row.Require<GameObject>("mvp").SetActive(result.mvp?.instanceId==hero.hero.instanceId);
                var xp=row.Require<GameText>("experience");xp.gameObject.SetActive(hero.experience.HasValue);xp.text=hero.experience.HasValue?string.Format(CultureInfo.InvariantCulture,L("heroExp"),hero.experience.Value):"";
            }
            for(int i=0;i<result.items.Length;i++)
            {
                var item=result.items[i];var row=DungeonUiBits.Clone(view.Get<BindingMap>("rewardTemplate"),scope,"Reward"+i);DungeonUiBits.Item(row,item,services);cells.Add(item,row);
                row.Require<GameButton>("button").Bind(scope,_=>
                {
                    if(selling||!arranging)return Task.CompletedTask;
                    if(!CanSell(item)){Hint("unsellable");return Task.CompletedTask;}
                    if(!chosen.Add(item))chosen.Remove(item);PaintActions();
                    return Task.CompletedTask;
                });
                DungeonItemHold.Bind(row,item,services,scope,()=>!arranging&&!selling);
            }
            PaintActions();
            var image=view.Get<RawImage>("mvpImage");image.texture=null;if(result.mvp!=null&&services.ShowMvp!=null)await services.ShowMvp(result.mvp,image,scope);
            scope.Token.ThrowIfCancellationRequested();
            view.Show();
            string L(string key)=>locale.Resolve("dungeon."+key);
        }
        internal static void PaintAvatar(BindingMap map,DungeonHeroDto hero)
        {
            DungeonUiBits.Sprite(map.Require<Image>("face"),hero?.face);DungeonUiBits.Sprite(map.Require<Image>("role"),hero?.role);
            var level=map.Require<BindingMap>("level");DungeonUiBits.Sprite(level.Require<Image>("element"),hero?.element);HeroLevelBadgeBinder.Show(level,hero?.level??0);
            for(int i=0;i<6;i++){var star=map.Require<Image>("star"+i);star.sprite=map.Require<Image>(i<(hero?.awakenings??0)?"awakened":"gold").sprite;star.gameObject.SetActive(i<(hero?.stars??0));}
        }
    }
}
