using System;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Dungeons
{
    public sealed class DungeonReadyBinder
    {
        readonly DungeonReady view;readonly ILocaleService locale;readonly DungeonUiServices services;readonly Func<Task> back;
        TeamFormationBinder formation;bool rosterVisible;WindowCoordinator overlays;
        DungeonSweep sweep;
        WindowFade detailFade;
        public DungeonReadyBinder(DungeonReady view,ILocaleService locale,DungeonUiServices services,Func<Task> back)
        {this.view=view;this.locale=locale;this.services=services;this.back=back;}
        sealed class Loaded {public DungeonHeroDto[] Heroes;public DungeonSquadsDto Squads;public DungeonPageDto Page;public DungeonEnemyDto[] Enemies;}
        // BindingScope scope 管理页面生命周期，DungeonStageDto selected 是所选关卡。
        // 返回 Task，加载队伍和敌情并在首次进入空队伍时询问是否自动配置。
        public async Task OpenAsync(BindingScope scope,DungeonStageDto selected)
        {
            double started=Time.realtimeSinceStartupAsDouble;
            view.Show();overlays=new WindowCoordinator(scope.Token);scope.Add(overlays.Dispose);await overlays.ShowPageAsync(_=>Task.CompletedTask);scope.Add(()=>{formation=null;if(view.Root)view.Hide();});
            DungeonUiBits.Fit(view,view.Get<RectTransform>("layout"),scope);
            services.BindHeader?.Invoke(view.Get<BindingMap>("header"),scope);
            view.Get<GameText>("title").text=locale.Resolve("dungeon.prepareTitle");
            view.Get<GameText>("stageName").text=selected.displayName;
            view.Get<GameText>("category").text=locale.Resolve("dungeon.type."+selected.typeId);
            view.Get<GameText>("mission").text=locale.Resolve("dungeon.noMission");
            view.Get<GameText>("guardianLabel").text=locale.Resolve("dungeon.guardian");
            view.Get<GameText>("assistUnavailable").text=locale.Resolve("dungeon.assistUnavailable");
            view.Get<GameText>("bossGuideLabel").text=locale.Resolve("dungeon.bossGuide");
            view.Get<GameText>("enemyTitle").text=locale.Resolve("dungeon.enemies");
            view.Get<GameText>("rewardTitle").text=locale.Resolve("dungeon.rewards");
            view.Get<GameText>("enemyTitle").color=view.Get<GameText>("rewardTitle").color=new Color32(190,190,195,255);
            var status=view.Get<GameText>("status");
            var map=view.Get<BindingMap>("formation");map.gameObject.SetActive(false);
            var toggle=view.Get<GameButton>("rosterToggle");toggle.interactable=false;
            var teamNotice=new GameToastBinder(GameToast.ForInstance(view.Get<GameObject>("teamNotice")));
            view.Get<GameText>("toggleLabel").text=locale.Resolve("dungeon.manageTeam");
            rosterVisible=false;detailFade=null;
            var sweepButton=view.Get<GameButton>("sweep");sweepButton.gameObject.SetActive(false);
            view.Get<GameText>("sweepLabel").text=locale.Resolve("dungeon.sweep.action");
            view.Get<GameButton>("back").BindBack(scope,Back);
            var loaded=await DungeonUiBits.Request(scope,status,locale,async ct=>
            {
                var assets=new BindingScope(ct);scope.Add(assets.Dispose);
                var heroTask=services.ReadHeroes(assets);var squadTask=services.ReadSquads(ct);var pageTask=services.ReadPage(ct);
                var enemyTask=services.ReadEnemies==null?Task.FromResult(Array.Empty<DungeonEnemyDto>()):services.ReadEnemies(selected,assets);
                await Task.WhenAll(heroTask,squadTask,pageTask,enemyTask);
                return new Loaded{Heroes=await heroTask,Squads=await squadTask,Page=await pageTask,Enemies=await enemyTask};
            });
            scope.Token.ThrowIfCancellationRequested();
            if(loaded==null||loaded.Heroes==null||loaded.Squads?.squads==null||loaded.Squads.squads.Length==0)return;
            var stage=loaded.Page.stages.FirstOrDefault(s=>s.id==selected.id)??throw new System.IO.InvalidDataException("The selected dungeon is no longer available.");
            var heroes=loaded.Heroes;
            double dataReady=Time.realtimeSinceStartupAsDouble;
            var records=heroes.Select(h=>new FormationHero{instanceId=h.instanceId,templateId=h.templateId,name=h.name,
                skillPlus=h.skillPlus,favorite=h.favorite,representative=h.representative,
                    level=h.level,stars=h.stars,awakenings=h.awakenings,combatPower=h.combatPower,elementId=h.elementId,classId=h.classId,activeSets=h.activeSets??Array.Empty<string>(),filterEffects=h.filterEffects??Array.Empty<string>(),
                portrait=h.card?h.card:h.face,role=h.role,element=h.element,levelBackground=services.Art?services.Art.LevelElement(h.elementId):null}).ToArray();
            if(services.CreateFormationRendering==null)throw new InvalidOperationException("Dungeon composition must supply the shared formation presenter.");
            var rendering=await services.CreateFormationRendering(map,records,scope);scope.Token.ThrowIfCancellationRequested();
            double artReady=Time.realtimeSinceStartupAsDouble;
            map.gameObject.SetActive(true);
            ReadyFormationFit.Bind(map,services.Art,scope);
            map.Require<GameText>("startLabel").text=locale.Resolve("dungeon.start");
            map.Require<GameButton>("confirm").FeedbackSound=GameUiFeedback.Sound.DungeonStart;
            var cost=map.Require<GameText>("flagCost");
            cost.fontSizeMax=cost.fontSize;cost.fontSizeMin=Mathf.Min(16f,cost.fontSizeMax);cost.enableAutoSizing=true;
            void PaintEnergy()
            {
                cost.text=DungeonUiBits.Number(stage.energyCost)+"/"+DungeonUiBits.Number(loaded.Page.energy);
                services.ShowEnergy?.Invoke(view.Get<BindingMap>("header"),loaded.Page.energy,loaded.Page.naturalEnergyCap);
                formation?.RefreshStartAvailability();
                RefreshSweep();
            }
            var controller=formation=new TeamFormationBinder(new TeamFormation(map),new TeamFormationOptions
            {
                Copy=new FormationCopy{defaultSquad=locale.Resolve("tower.default_squad"),duplicateHero=locale.Resolve("dungeon.duplicate"),
                    saveRetry=locale.Resolve("tower.save_retry"),squadFull=locale.Resolve("tower.squad_full"),renameRules=locale.Resolve("tower.rename_rules"),
                    invalidSquadName=locale.Resolve("tower.invalid_squad_name"),search=locale.Resolve("dungeon.search")},
                Rendering=rendering,CanRename=true,ShowHealthBars=true,FadePanel=WindowFade.ForPanels(scope.Token),
                CanStart=()=>sweep?.Busy!=true&&DungeonSelection.CanEnter(stage,loaded.Page.rank)&&loaded.Page.energy>=stage.energyCost,
                SaveSquad=async(row,ct)=>{await services.SaveSquad(new DungeonSquadDto{number=row.number,name=row.name,heroInstanceIds=(string[])row.heroInstanceIds.Clone()},ct);},
                AddSquad=services.AddSquad==null?null:async ct=>FormationRows(await services.AddSquad(ct)),
                SelectSquad=async(number,ct)=>{await services.SelectSquad(number,ct);},
                Start=async (ids,ct)=>
                {
                    try { await services.Start(stage,ids,ct); }
                    catch (System.IO.IOException error) when (error.Message=="equipment_inventory_full" && !ct.IsCancellationRequested)
                    {
                        ShowInventoryWarning();
                    }
                },
                Back=Back,BackButton=view.Get<GameButton>("back"),
                InspectHero=services.InspectHero==null?null:(h,ct)=>services.InspectHero(heroes.First(x=>x.instanceId==h.instanceId),ct),
                BindPortrait=services.BindFormationPortrait,BindFilter=services.BindFormationFilter,
                ShowEffects=ids=>ShowEffects(ids,heroes),
                AlreadyAssigned=()=>teamNotice.Show(locale.Resolve("dungeon.alreadyAssigned"),scope),
                IsRosterVisible=()=>rosterVisible,RevealRoster=()=>{rosterVisible=true;Panels();}
            });
            controller.ImprintBadges=heroes.Where(h=>h.imprintBadge).ToDictionary(h=>h.instanceId,h=>h.imprintBadge,StringComparer.Ordinal);
            controller.LockBadges=heroes.Where(h=>h.lockBadge).ToDictionary(h=>h.instanceId,h=>h.lockBadge,StringComparer.Ordinal);
            var rows=FormationRows(loaded.Squads);
            await controller.OpenAsync(scope,records,rows);
            var icon=view.Get<Image>("sweepIcon");
            void RefreshSweep()
            {
                // Keep the hit target live so a locked entry can explain its requirements.
                bool available=sweep.Available;
                icon.color=available?Color.white:new Color32(45,42,46,255);
                sweepButton.targetGraphic.color=available?Color.white:new Color32(255,255,255,48);
            }
            sweep=new DungeonSweep(services,locale,loaded.Page,stage,scope,PaintEnergy,
                ()=>{overlays.CloseOverlay("sweep");RefreshSweep();});
            PaintEnergy();
            services.BindEnergyChanges?.Invoke(scope,(amount,cap)=>
            {
                if(scope.Token.IsCancellationRequested)return;
                loaded.Page.energy=amount;
                loaded.Page.naturalEnergyCap=cap;
                PaintEnergy();
            });
            sweepButton.gameObject.SetActive(true);
            sweepButton.Bind(scope,_=>{if(!sweep.Busy)OpenPanel("sweep",sweep.Open);return Task.CompletedTask;});
            PaintEnemies(loaded.Enemies??Array.Empty<DungeonEnemyDto>(),scope);
            PaintRewards(view.Get<BindingMap>("rewardTemplate"), stage, scope, "Reward");
            var guide=view.Get<GameButton>("bossGuide");guide.interactable=loaded.Enemies?.Length>0;guide.Bind(scope,_=>{ShowBossGuide(stage,loaded.Enemies);return Task.CompletedTask;});
            // GameButton restores the availability observed at Bind after each click.
            toggle.interactable=true;
            toggle.Bind(scope,_=>{rosterVisible=!rosterVisible;Panels();return Task.CompletedTask;});
            view.Get<GameButton>("dismissRoster").Bind(scope,_=>
            {
                if(rosterVisible){rosterVisible=false;Panels();}
                return Task.CompletedTask;
            });
            status.text="";Panels();
            var info=view.Get<GameObject>("infoPanel").GetComponent<CanvasGroup>();
            var list=map.Require<ScrollRect>("list").transform.parent.GetComponent<CanvasGroup>();
            var action=map.Require<GameButton>("rosterAction").GetComponent<CanvasGroup>();
            detailFade=new WindowFade(info,scope.Token,opacity=>
            {
                if(list)list.alpha=1f-opacity;
                if(action)action.alpha=1f-opacity;
            });
            info.alpha=1f;
            scope.Add(()=>detailFade=null);
            var selectedRow=rows.squads.FirstOrDefault(row=>row.number==rows.selectedSquad)??rows.squads[0];
            if(records.Length>0&&selectedRow.heroInstanceIds.All(string.IsNullOrEmpty))
            {
                // 共用备战页的确认弹板，自动配置不触发扫荡请求，也不在队签切换时反复打断。
                OpenPanel("sweep",(panel,owner)=>
                {
                    panel.Require<GameText>("title").text=locale.Resolve("dungeon.autoTeam");
                    panel.Require<GameText>("summary").text=locale.Resolve("dungeon.autoTeamPrompt");
                    panel.Require<GameText>("closeHint").text="";
                    var banner=(RectTransform)panel.Require<BindingMap>("banner").transform;
                    banner.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,564);
                    panel.Require<BindingMap>("quantity").gameObject.SetActive(false);
                    panel.Require<GameText>("cost").gameObject.SetActive(false);
                    var cancel=panel.Require<GameButton>("cancel");
                    var confirm=panel.Require<GameButton>("confirm");
                    cancel.gameObject.SetActive(true);confirm.gameObject.SetActive(true);
                    cancel.interactable=confirm.interactable=true;
                    var cr=(RectTransform)cancel.transform;
                    cr.anchoredPosition=new Vector2(-((RectTransform)confirm.transform).anchoredPosition.x,cr.anchoredPosition.y);
                    panel.Require<GameText>("cancelLabel").text=locale.Resolve("dungeon.cancel");
                    panel.Require<GameText>("confirmLabel").text=locale.Resolve("dungeon.confirm");
                    cancel.BindBack(owner,()=>{overlays.CloseOverlay("sweep");return Task.CompletedTask;});
                    confirm.BindBack(owner,async ()=>
                    {
                        overlays.CloseOverlay("sweep");
                        if(await controller.FillEmptyTeamAsync()&&!scope.Token.IsCancellationRequested)
                            teamNotice.Show(locale.Resolve("dungeon.autoTeamDone"),scope);
                    });
                });
            }
            if(Debug.isDebugBuild)
            {
                static string Ms(double value)=>(value*1000d).ToString("F0",System.Globalization.CultureInfo.InvariantCulture);
                Debug.Log("ASTRAL_DUNGEON_READY dataMs="+Ms(dataReady-started)+" artMs="+Ms(artReady-dataReady)+
                    " bindingMs="+Ms(Time.realtimeSinceStartupAsDouble-artReady)+" totalMs="+Ms(Time.realtimeSinceStartupAsDouble-started));
            }
        }
        static FormationSquads FormationRows(DungeonSquadsDto rows)=>new FormationSquads{selectedSquad=rows.selectedSquad,maximumSquads=rows.maximumSquads,squads=rows.squads.Select(s=>new FormationSquad{number=s.number,name=s.name,heroInstanceIds=DungeonSelection.CopySlots(s.heroInstanceIds)}).ToArray()};
        // 无参，返回 void。切换右侧敌情和名册，只有名册打开时让背景响应收起操作。
        void Panels()
        {
            var panel=view.Get<GameObject>("infoPanel");
            var previous=detailFade==null?1f:panel.GetComponent<CanvasGroup>().alpha;
            DungeonUiBits.Visible(panel,!rosterVisible);
            view.Get<GameButton>("dismissRoster").targetGraphic.raycastTarget=rosterVisible;
            formation?.SetRosterVisible(rosterVisible);
            if(detailFade!=null)
            {
                panel.GetComponent<CanvasGroup>().alpha=previous;
                _=rosterVisible?detailFade.ExitAsync(.16f):detailFade.EnterAsync(.16f);
            }
        }
        void BindEnemy(BindingMap row,DungeonEnemyDto enemy,BindingScope scope)
        {
            // Awaiting an inspection temporarily disables the GameButton; never dim its artwork.
            var button=row.Require<GameButton>("button");
            button.KeepBrightnessOnPress=true;
            button.KeepBrightnessWhenDisabled=true;
            button.interactable=services.InspectEnemy!=null;
            button.Bind(scope,_=>services.InspectEnemy?.Invoke(enemy,scope)??Task.CompletedTask);
        }
        void PaintEnemies(DungeonEnemyDto[] enemies,BindingScope scope)
        {
            var shown=enemies.OrderByDescending(enemy=>enemy.isBoss).ToArray();
            for(int i=0;i<shown.Length;i++)
            {
                var enemy=shown[i];var row=DungeonUiBits.Clone(view.Get<BindingMap>("enemyTemplate"),scope,"Enemy"+i);
                row.Require<GameText>("name").text=enemy.name;
                var badge=row.Require<BindingMap>("badge");
                DungeonUiBits.Sprite(badge.Require<Image>("frame"),services.Art?services.Art.levelFrame:null);
                DungeonUiBits.Sprite(badge.Require<Image>("element"),services.Art?services.Art.LevelElement(enemy.element):null);
                HeroLevelBadgeBinder.Show(badge,enemy.level);DungeonUiBits.Sprite(row.Require<Image>("face"),enemy.face);row.Require<Image>("bossFrame").gameObject.SetActive(enemy.isBoss);
                BindEnemy(row,enemy,scope);
            }
        }
        // 无参，返回 Task。返回时依次关闭弹板、收起管理界面、退出备战页面。
        async Task Back()
        {
            if(currentEffects!=null){currentEffects.Back();return;}
            if(sweep?.Busy==true||overlays.TryCloseOverlay())return;
            if(rosterVisible){rosterVisible=false;Panels();return;}
            await back();
        }
        public void ShowInventoryWarning()
        {
            if (sweep != null) OpenPanel("sweep", sweep.OpenInventoryWarning);
        }

        void OpenPanel(string key,Action<BindingMap,BindingScope> paint)
        {
            overlays.ShowOverlay(key,scope=>
            {
                var root=view.Get<GameObject>(key+"Root");var map=view.Get<BindingMap>(key+"Panel");root.SetActive(true);root.transform.SetAsLastSibling();
                scope.Add(()=>{if(root)root.SetActive(false);});
                map.Require<GameText>("closeHint").text=locale.Resolve("dungeon.tapClose");
                map.Require<GameButton>("close").BindBack(scope,()=>{if(sweep?.Busy!=true)overlays.CloseOverlay(key);return Task.CompletedTask;});paint(map,scope);
            });
        }
        FormationMarkBinder currentEffects;
        // slots 为 string[] 当前四个站位，heroes 为 DungeonHeroDto[] 当前名册。返回 Task，弹板打开后完成。
        Task ShowEffects(string[] slots,DungeonHeroDto[] heroes)
        {
            overlays.ShowOverlay("effect",owner=>
            {
                var effects=currentEffects=new FormationMarkBinder(view.Get<BindingMap>("effectPanel"),
                    view.Get<BindingMap>("sweepPanel"),owner,services,locale,formation.SetHeroPower,
                    ()=>overlays.CloseOverlay("effect"));
                owner.Add(()=>currentEffects=null);
                effects.Open(slots,heroes);
            });
            return Task.CompletedTask;
        }
        // DungeonStageDto stage 是当前关卡，DungeonEnemyDto[] enemies 为敌人列表。
        // 返回 void。展示首领攻略并让主头像和其他敌人的头像共用敌人详情入口。
        void ShowBossGuide(DungeonStageDto stage,DungeonEnemyDto[] enemies)
        {
            if(enemies==null||enemies.Length==0)return;var boss=enemies.FirstOrDefault(e=>e.isBoss)??enemies[0];
            OpenPanel("boss",(map,scope)=>
            {
                map.Require<GameText>("title").text=locale.Resolve("dungeon.bossGuide");map.Require<GameText>("bossName").text=boss.name;
                BindEnemy(map.Require<BindingMap>("boss"),boss,scope);
                DungeonUiBits.Sprite(map.Require<BindingMap>("boss").Require<Image>("face"),boss.face);map.Require<BindingMap>("boss").Require<Image>("bossFrame").gameObject.SetActive(boss.isBoss);DungeonUiBits.Sprite(map.Require<Image>("element"),boss.elementIcon);DungeonUiBits.Sprite(map.Require<Image>("role"),boss.roleIcon);
                var level=map.Require<GameText>("level");
                // The 58-wide guide slot fits all three HeroLevelDigits glyphs at native size.
                level.fontSize=boss.level>=100?30f:40f;
                level.text=boss.level.ToString(System.Globalization.CultureInfo.InvariantCulture);
                map.Require<GameText>("otherTitle").text=locale.Resolve("dungeon.otherEnemies");map.Require<GameText>("rewardTitle").text=locale.Resolve("dungeon.specialRewards");
                map.Require<GameText>("strategyTitle").text=locale.Resolve("dungeon.bossGuide");map.Require<GameText>("strategy").text=boss.strategy??boss.intro??"";
                int enemyIndex=0;foreach(var enemy in enemies.Where(e=>!ReferenceEquals(e,boss)))
                {
                    var row=DungeonUiBits.Clone(map.Require<BindingMap>("enemyTemplate"),scope,"OtherEnemy"+enemyIndex++);DungeonUiBits.Sprite(row.Require<Image>("face"),enemy.face);var badge=row.Require<BindingMap>("badge");DungeonUiBits.Sprite(badge.Require<Image>("frame"),services.Art?services.Art.levelFrame:null);DungeonUiBits.Sprite(badge.Require<Image>("element"),services.Art?services.Art.LevelElement(enemy.element):null);HeroLevelBadgeBinder.Show(badge,enemy.level);BindEnemy(row,enemy,scope);
                }
                PaintRewards(map.Require<BindingMap>("rewardTemplate"), stage, scope, "GuideReward");
            });
        }
        // template（BindingMap）为物品模板，stage（DungeonStageDto）提供关卡预览，scope（BindingScope）管理长按生命周期，
        // prefix（string）区分备战和攻略行名。返回 void。只有概率奖励在格子上沿显示掉率，数量仍为单次命中所得。
        void PaintRewards(BindingMap template, DungeonStageDto stage, BindingScope scope, string prefix)
        {
            int index = 0;
            foreach (var item in stage.fixedRewards ?? Array.Empty<DungeonItemDto>()) Add(item);
            foreach (var item in stage.chanceRewards ?? Array.Empty<DungeonItemDto>())
            {
                if (item == null || item.probabilityBp <= 0 || item.probabilityBp > 10000) continue;
                var tile = Add(item);
                var caption = tile.Require<GameText>("caption");
                var frame = tile.Require<Image>("frame").rectTransform;
                caption.rectTransform.sizeDelta = new Vector2(frame.sizeDelta.x - 4f, 32f);
                caption.rectTransform.anchoredPosition = frame.anchoredPosition + Vector2.up * (frame.sizeDelta.y * .5f - 15f);
                caption.fontSharedMaterial = tile.Require<GameText>("quantity").fontSharedMaterial;
                caption.color = new Color32(255, 219, 114, 255);
                caption.fontSize = 26;
                caption.enableWordWrapping = false;
                caption.raycastTarget = false;
                caption.text = (item.probabilityBp / 100m).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "%";
                caption.gameObject.SetActive(true);
            }

            BindingMap Add(DungeonItemDto item)
            {
                var row = DungeonUiBits.Clone(template, scope, prefix + index++);
                DungeonUiBits.Reward(row, item, services);
                DungeonItemHold.Bind(row, item, services, scope);
                return row.Require<BindingMap>("item");
            }
        }
    }
}
