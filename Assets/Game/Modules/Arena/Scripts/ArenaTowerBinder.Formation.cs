using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    public sealed partial class ArenaTowerBinder
    {
        public Action<RosterFilterControls> ConfigureFormationFilter { private get; set; }
        public Action<CancellationToken> RefreshAccountWallet { private get; set; }
        public Action<BindingScope,Action<long>> BindFlagChanges { private get; set; }
        public Func<BindingScope,BindingMap,string[],Action<string,int>,Task> ShowImprints { private get; set; }

        // ui 为备战 BindingMap，stage 为对手 TowerStageDto。返回 void，显示当前对手与玩家的旗帜等信息。
        private void PaintFormationFooter(BindingMap ui,TowerStageDto stage)
        {
            void Set(string key,string value)=>ui.Require<GameText>(key).text=value;
            SetRank("playerRank",pageData.playerRank,false);
            Set("playerName",pageData.playerName??"");
            Set("playerTier",Format("tower.score", ScoreText(pageData.score)));
            SetRank("opponentRank",pageData.opponentRank,true);
            Set("title",locale.Resolve("tower.defense_team"));
            Set("enemyInfo",Format("tower.stage",stage.stage));
            Set("streak",Format("tower.streak",pageData.winStreak));
            Set("reward", CanEarnScore(stage)
                ? Format("tower.score_gain", pageData.scorePerClear)
                : Format("tower.formation_bonus", pageData.nextWinBonus));
            Set("rewardTotal",Format("tower.formation_total",stage.reward+pageData.nextWinBonus));
            PaintFlagCost(ui);
            Set("feedback","");

            void SetRank(string key,int rank,bool right)
            {
                var value=ui.Require<GameText>(key);
                value.text=rank.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if(right)
                {
                    var prefix=ui.Require<Image>("opponentRankPrefix").rectTransform;
                    prefix.anchoredPosition=new Vector2(-value.GetPreferredValues(value.text,float.PositiveInfinity,float.PositiveInfinity).x,0);
                }
            }
        }

        // ui 为备战 BindingMap。返回 void，仅刷新出战费用，保留队伍编辑和反馈状态。
        private void PaintFlagCost(BindingMap ui) =>
            ui.Require<GameText>("flagCost").text=Format("tower.flag_cost",pageData.flags);

        private Action refreshFormationFlags;
        private FormationPresenter.PreviewCache previews;
        private Task<TowerHeroDto[]> readyHeroes;
        private Task<TowerSquadsDto> readySquads;
        private double primedAt;

        // scope 是竞技场列表的生命周期，stage 是当前推荐关卡。返回 Task，复用本次进页的请求，提前解析双方待机动作。
        private async Task PrimeFormation(BindingScope scope,TowerStageDto stage)
        {
            try
            {
                await Task.Yield();
                if(scope.Token.IsCancellationRequested||closeTeam!=null)return;
                primedAt=Time.realtimeSinceStartupAsDouble;
                var roster=readyHeroes=inventory(scope.Token);
                var teams=readySquads=loadSquads(scope.Token);
                await Task.WhenAll(roster,teams);
                if(scope.Token.IsCancellationRequested || readySquads!=teams)return;
                var squad=teams.Result.squads.FirstOrDefault(row=>row.number==teams.Result.selectedSquad);
                var members=roster.Result.Where(h=>squad!=null && Array.IndexOf(squad.heroInstanceIds,h.instanceId)>=0)
                    .Select(h=>h.heroId);
                var ids=members.Concat(stage.heroIds).Where(id=>!string.IsNullOrEmpty(id)).Distinct().Take(8).ToArray();
                await previews.PrimeAsync(characterArt,ids);
            }
            catch(OperationCanceledException) when(scope.Token.IsCancellationRequested){}
            catch(Exception error)
            {
                if(!scope.Token.IsCancellationRequested)Debug.LogWarning("Formation preload failed: "+error.Message);
            }
        }
        // scope 控制配队生命周期，ui 绑定页面，stage 是当前关卡，heroes 和 saved 为名册与编队。
        // showTeam 提交战斗预热信息，first 发布初始席位就绪任务。返回 Task，表示交互控件已绑定。
        private async Task BindFormation(BindingScope scope,BindingMap ui,TowerStageDto stage,TowerHeroDto[] heroes,
            TowerSquadsDto saved,Action<string[]> showTeam,Action<Task<bool>> first)
        {
            var records=heroes.Select(hero=>
            {
                art.TryGetValue(hero.heroId,out var source);
                return new FormationHero{instanceId=hero.instanceId,templateId=hero.heroId,name=hero.displayName??heroName?.Invoke(hero.heroId)??source?.Name??hero.heroId,
                    skillPlus=hero.skillPlus,favorite=hero.favorite,representative=hero.representative,
                    level=hero.level,stars=hero.stars,awakenings=hero.awakenings,combatPower=hero.combatPower,
                    activeSets=hero.activeSets??Array.Empty<string>(),elementId=source?.Element,classId=source?.Class,
                    role=source?.ClassIcon,element=source?.ElementIcon,levelBackground=source!=null?view.Element(source.Element):null};
            }).ToArray();
            var shared=ui.Require<BindingMap>("formation");
            var rendering=FormationPresenter.BindModels(shared,characterArt,draftArt,scope,records,first,previews);
            var render=rendering.ShowTeam;
            string[] currentSlots=null;
            rendering.ShowTeam=ids=>{currentSlots=ids;render(ids);showTeam(ids);};
            var native=view.Root.GetComponent<TowerNativeLayout>();if(native)native.BeginFormation();
            var labels=new[]{"playerRank","playerName","playerTier"}.Select(k=>ui.Require<GameText>(k).rectTransform).ToArray();
            var origins=labels.Select(r=>r.anchoredPosition).ToArray();
            scope.Add(()=>{if(native)native.PlacePlayerLabels(0);else for(int i=0;i<labels.Length;i++)if(labels[i])labels[i].anchoredPosition=origins[i];});
            TeamFormationBinder controller=null;
            var options=new TeamFormationOptions
            {
                Copy=new FormationCopy{defaultSquad=locale.Resolve("tower.default_squad"),duplicateHero=locale.Resolve("tower.duplicate_hero"),
                    saveRetry=locale.Resolve("tower.save_retry"),squadFull=locale.Resolve("tower.squad_full"),renameRules=locale.Resolve("tower.rename_rules"),
                    invalidSquadName=locale.Resolve("tower.invalid_squad_name"),search=locale.Resolve("arena.search")},
                Rendering=rendering,CanRename=true,CanStart=()=>pageData.flags>=1,
                ShowEffects=ShowImprints==null?null:slots=>ShowImprints(scope,ui,slots,controller.SetHeroPower),
                SaveSquad=(row,ct)=>saveSquad(new TowerSquadDto{number=row.number,name=row.name,heroInstanceIds=(string[])row.heroInstanceIds.Clone()},ct),
                SelectSquad=selectSquad,AddSquad=addSquad==null?null:async ct=>FormationRows(await addSquad(ct)),
                Start=(ids,ct)=>Begin(stage,ids),Back=()=>{windows.CloseOverlay(TeamWindow);return Task.CompletedTask;},BackButton=ui.Require<GameButton>("back"),
                InspectHero=ShowOwnedHero==null && ShowHero==null ? null : (hero,ct)=>
                    ShowOwnedHero!=null && !string.IsNullOrEmpty(hero.instanceId)
                        ? ShowOwnedHero(hero.templateId,hero.level,hero.stars,hero.awakenings,hero.instanceId,ct)
                        : ShowHero?.Invoke(hero.templateId,hero.level,hero.stars,hero.awakenings,ct) ?? Task.CompletedTask,
                BindPortrait=(hero,image,owner)=>FormationPresenter.BindPortrait(hero,image,characterArt,owner),
                BindFilter=(map,coordinator,owner,changed)=>FormationPresenter.BindFilter(map,draftArt,locale,coordinator,owner,changed,ConfigureFormationFilter),
                FadePanel=FadePanel,RenameBackChanged=action=>closeRename=action,
                PositionPen=pen=>
                {
                    var rank=labels[0];var tier=labels[2];var footer=rank.parent;
                    float right=footer.InverseTransformPoint(pen.TransformPoint(new Vector3(pen.rect.xMax,0))).x;
                    float top=footer.InverseTransformPoint(pen.TransformPoint(new Vector3(0,pen.rect.yMax))).y;
                    float bottom=footer.InverseTransformPoint(pen.TransformPoint(new Vector3(0,pen.rect.yMin))).y;
                    float left=native?native.PlayerLabelBaseLeft:rank.localPosition.x+rank.rect.xMin+origins[0].x-rank.anchoredPosition.x;
                    float inset=top>tier.localPosition.y+tier.rect.yMin&&bottom<rank.localPosition.y+rank.rect.yMax?Mathf.Max(0,right+16-left):0;
                    if(native)native.PlacePlayerLabels(inset);else for(int i=0;i<labels.Length;i++)labels[i].anchoredPosition=origins[i]+Vector2.right*inset;
                }
            };
            controller=new TeamFormationBinder(new TeamFormation(shared),options);
            controller.ImprintBadges=heroes.Where(h=>h.imprintBadge).ToDictionary(h=>h.instanceId,h=>h.imprintBadge,StringComparer.Ordinal);
            controller.LockBadges=heroes.Where(h=>h.lockBadge).ToDictionary(h=>h.instanceId,h=>h.lockBadge,StringComparer.Ordinal);
            // 无参数，返回 void。旗帜补足后，同步按钮并为当前阵容补做先前跳过的预热。
            void RefreshFlags()
            {
                PaintFlagCost(ui);
                controller.RefreshStartAvailability();
                if(currentSlots!=null)showTeam(currentSlots);
            }
            refreshFormationFlags=RefreshFlags;
            scope.Add(()=>{if(refreshFormationFlags==RefreshFlags)refreshFormationFlags=null;});
            RefreshAccountWallet?.Invoke(scope.Token);
            await controller.OpenAsync(scope,records,FormationRows(saved));
            foreach(string action in new[]{"bag","more","notifications","help"})
                ui.Require<GameButton>(action).Bind(scope,async _=>{if(!controller.IsBusy&&await controller.FlushAsync())headerAction?.Invoke(action);});
        }

        static FormationSquads FormationRows(TowerSquadsDto rows)=>new FormationSquads
        {selectedSquad=rows.selectedSquad,squads=rows.squads.Select(row=>new FormationSquad{number=row.number,name=row.name,heroInstanceIds=(string[])row.heroInstanceIds.Clone()}).ToArray()};
    }
}
