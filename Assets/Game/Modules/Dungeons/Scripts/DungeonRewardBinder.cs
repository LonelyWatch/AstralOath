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
        public async Task OpenAsync(BindingScope scope,DungeonRewardDto result,Action<float> fadeOutcome=null)
        {
            if(result==null||string.IsNullOrEmpty(result.battleId))throw new ArgumentException("An authoritative dungeon receipt is required.",nameof(result));
            scope.Token.ThrowIfCancellationRequested();view.Hide();scope.Add(()=>{if(view.Root)view.Hide();});
            DungeonUiBits.Fit(view,view.Get<RectTransform>("layout"),scope);
            var notice=new GameToastBinder(GameToast.ForInstance(view.Get<GameObject>("notice")));scope.Add(notice.Hide);
            var status=view.Get<GameText>("status");status.text="";
            bool victory=result.outcome=="ally_win";
            bool failed=!victory && result.items.Length==0;
            bool hasMvp=victory && result.mvp!=null;
            var title=view.Get<GameText>("title");
            title.text=result.energyRefund>0?string.Format(CultureInfo.InvariantCulture,L("refund"),result.energyRefund):L("result");
            title.gameObject.SetActive(!victory);
            view.Get<GameText>("mvpName").text=hasMvp?result.mvp.name:"";
            view.Get<GameText>("mvpLabel").text=L("mvp");
            view.Get<GameText>("mvpLabel").transform.parent.gameObject.SetActive(hasMvp);
            view.Get<RawImage>("mvpImage").gameObject.SetActive(hasMvp);
            view.Get<GameText>("rewardTitle").text=L("received");
            if(failed)
            {
                // The scene's FAILED animation continues above the dim stage. Keep
                // statistics and confirmation available without an empty sale panel.
                foreach(var key in new[]{"leftDecor","rightDecor","rewardPane"})view.Get<GameObject>(key).SetActive(false);
                var stageShade=view.Get<GameObject>("backdrop").GetComponent<Image>();
                stageShade.sprite=null;
                // Keep the running scene's shade behind the FAILED crest. Only
                // a standalone receipt without a scene must provide its own.
                stageShade.enabled=fadeOutcome==null;
                if(stageShade.enabled)stageShade.color=QualitySettings.activeColorSpace==ColorSpace.Linear
                    ? new Color32(20,20,20,216) : new Color32(20,20,20,156);
                ((RectTransform)view.Get<GameObject>("normalActions").transform).anchoredPosition=new Vector2(-679,206);
            }
            view.AlignRank();
            view.Get<GameText>("rank").text=result.rank.ToString(CultureInfo.InvariantCulture);
            view.Get<GameText>("accountExp").text=string.Format(CultureInfo.InvariantCulture,L("accountExp"),result.accountExperience);
            var account=view.Get<BindingMap>("account");account.gameObject.SetActive(!failed);DungeonUiBits.Sprite(account.Require<Image>("face"),result.accountFace);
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
                    pair.Value.Require<GameButton>("button").interactable=!selling;
                    if (!pair.Key.IsEquipment) continue;
                    bool selected = arranging && chosen.Contains(pair.Key);
                    pair.Value.Require<GameObject>("chosen").SetActive(selected);
                    pair.Value.Require<GameObject>("chosenHighlight").SetActive(selected);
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
                var row=view.Get<BindingMap>("hero"+i);var hero=!failed&&i<result.heroes.Length?result.heroes[i]:null;row.gameObject.SetActive(hero?.hero!=null);if(hero?.hero==null)continue;
                PaintAvatar(row.Require<BindingMap>("avatar"),hero.hero);DungeonReward.ShowHeroName(row,hero.hero.name);
                row.Require<GameText>("level").text=hero.hero.level.ToString(CultureInfo.InvariantCulture)+(hero.hero.maxLevel>0?"/"+hero.hero.maxLevel.ToString(CultureInfo.InvariantCulture):"");
                row.Require<GameObject>("mvp").SetActive(hasMvp&&result.mvp.instanceId==hero.hero.instanceId);
                var xp=row.Require<GameText>("experience");xp.gameObject.SetActive(hero.experience.HasValue);xp.text=hero.experience.HasValue?string.Format(CultureInfo.InvariantCulture,L("heroExp"),hero.experience.Value):"";
            }
            var grid=view.Get<ScrollRect>("rewardScroll").content.GetComponent<GridLayoutGroup>();
            grid.cellSize=new Vector2(128,128);
            grid.spacing=new Vector2(3,6);
            grid.padding=new RectOffset(2,2,8,8);
            for(int i=0;i<result.items.Length;i++)
            {
                var item=result.items[i];
                var row = DungeonUiBits.Clone(view.Get<BindingMap>(item.IsEquipment ? "rewardTemplate" : "itemTemplate"), scope, "Reward"+i);
                if (item.IsEquipment)
                {
                    foreach (RectTransform layer in row.transform)
                    {
                        layer.anchorMin = Vector2.zero;
                        layer.anchorMax = Vector2.one;
                        layer.offsetMin = layer.offsetMax = Vector2.zero;
                    }
                    DungeonUiBits.Equipment(row,item,services);
                }
                else DungeonUiBits.Reward(row,item,services);
                cells.Add(item,row);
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
            var image=view.Get<RawImage>("mvpImage");image.texture=null;if(hasMvp&&services.ShowMvp!=null)await services.ShowMvp(result.mvp,image,scope);
            scope.Token.ThrowIfCancellationRequested();
            view.Show();
            if(fadeOutcome!=null)
                await RevealAsync(scope,fadeOutcome,hasMvp?image.rectTransform:null,
                    result.items.Take(4).Reverse().Select(item=>cells[item]).ToArray());
            string L(string key)=>locale.Resolve("dungeon."+key);
        }
        // 01-50-26, 16:47.03–16:47.45: backdrop dissolves first, portrait sweeps
        // in from the left, then badge, name and party settle in a short cascade.
        async Task RevealAsync(BindingScope scope,Action<float> fadeOutcome,RectTransform portrait,
            BindingMap[] rewards)
        {
            CanvasGroup Group(GameObject node)=>node.TryGetComponent<CanvasGroup>(out var group)?group:node.AddComponent<CanvasGroup>();
            var cover=Group(view.Root);
            var start=Time.realtimeSinceStartupAsDouble;
            var origin=portrait?portrait.anchoredPosition:Vector2.zero;
            var labels=new List<(CanvasGroup Group,float At)>();
            if(portrait)
            {
                labels.Add((Group(view.Get<GameText>("mvpLabel").transform.parent.gameObject),.24f));
                labels.Add((Group(view.Get<GameText>("mvpName").gameObject),.24f));
            }
            for(int i=0;i<4;i++)
            {
                var row=view.Get<BindingMap>("hero"+i);
                if(row.gameObject.activeSelf)labels.Add((Group(row.gameObject),.18f+i*.05f));
            }
            // The first row glints from right to left. Its existing shade is unused
            // before arrangement is enabled. Return it unchanged before granting input.
            var plates=rewards.Select(row=>row.Require<GameObject>("unsellable").GetComponent<Image>()).ToArray();
            var colors=plates.Select(plate=>plate.color).ToArray();
            cover.interactable=cover.blocksRaycasts=false;
            float duration=Mathf.Max(labels.Count>0 ? .48f : .18f,plates.Length>0 ? .34f+.075f*(plates.Length-1) : 0f);
            try
            {
                foreach(var plate in plates)plate.gameObject.SetActive(true);
                for(;;)
                {
                    scope.Token.ThrowIfCancellationRequested();
                    float seconds=(float)(Time.realtimeSinceStartupAsDouble-start);
                    float Fade(float at,float span)=>Mathf.SmoothStep(0,1,(seconds-at)/span);
                    cover.alpha=Fade(0,.18f);
                    fadeOutcome(cover.alpha);
                    if(portrait)portrait.anchoredPosition=origin+Vector2.left*(480f*Mathf.Pow(1-Mathf.Clamp01((seconds-.03f)/.2f),2));
                    foreach(var label in labels)label.Group.alpha=Fade(label.At,.15f);
                    for(int i=0;i<plates.Length;i++)
                    {
                        float at=.13f+.075f*i;
                        plates[i].color=new Color(1f,.98f,.9f,Fade(at,.05f)*(1-Fade(at+.07f,.14f)));
                    }
                    if(seconds>=duration)break;
                    await Task.Yield();
                }
                cover.interactable=cover.blocksRaycasts=true;
            }
            finally
            {
                for(int i=0;i<plates.Length;i++)
                    if(plates[i]){plates[i].gameObject.SetActive(false);plates[i].color=colors[i];}
            }
        }

        internal static void PaintAvatar(BindingMap map,DungeonHeroDto hero)
        {
            DungeonUiBits.Sprite(map.Require<Image>("face"),hero?.face);DungeonUiBits.Sprite(map.Require<Image>("role"),hero?.role);
            var level=map.Require<BindingMap>("level");DungeonUiBits.Sprite(level.Require<Image>("element"),hero?.element);HeroLevelBadgeBinder.Show(level,hero?.level??0);
            for(int i=0;i<6;i++){var star=map.Require<Image>("star"+i);star.sprite=map.Require<Image>(i<(hero?.awakenings??0)?"awakened":"gold").sprite;star.gameObject.SetActive(i<(hero?.stars??0));}
        }
    }
}
