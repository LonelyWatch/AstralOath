using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Common
{
    // Both Arena and PvE bind this one authored formation, preserving inventory identity and slot order.
    public sealed class TeamFormationBinder
    {
        // 由配队页面在绑定前按英雄实例注入，未刻印、未锁定的状态不占对应条目。
        public IReadOnlyDictionary<string, Sprite> ImprintBadges { private get; set; }
        public IReadOnlyDictionary<string, Sprite> LockBadges { private get; set; }
        readonly BindingMap ui;readonly TeamFormationOptions options;readonly FormationCopy copy;
        Func<Task<bool>> flush;
        Func<Task<bool>> fillEmpty;
        Func<bool> busy;
        Action<bool> rosterVisibility;
        Action refreshStart;
        Action<string,int> setPower;
        // instanceId 为英雄实例编号，power 为服务端快照重新计算的个人战力。返回 void，不改变队伍、焦点和站位。
        public void SetHeroPower(string instanceId,int power)=>setPower?.Invoke(instanceId,power);
        // 外部入场条件变化时，仅重新判断开始按钮，不改变队伍、选中项或名册位置。无参数，返回 void。
        public void RefreshStartAvailability()=>refreshStart?.Invoke();
        public TeamFormationBinder(TeamFormation view,TeamFormationOptions options)
        {ui=view.Map;this.options=options??throw new ArgumentNullException(nameof(options));copy=options.Copy??throw new ArgumentException("Formation copy is required.",nameof(options));}
        public Task<bool> FlushAsync()=>flush?.Invoke()??Task.FromResult(true);
        public bool IsBusy=>busy?.Invoke()??false;
        /// <summary>按页面状态切换名册，第一次展开时才准备列表。</summary>
        /// <param name="visible">bool，为真时展开，为假时收起并保留已创建的卡片。</param>
        /// <returns>void，直接更新当前页面。</returns>
        public void SetRosterVisible(bool visible)=>rosterVisibility?.Invoke(visible);

        // 无参数。返回 Task<bool>，明确确认自动配置后仅填空队，持久化成功才返回 true。
        public Task<bool> FillEmptyTeamAsync()=>fillEmpty?.Invoke()??Task.FromResult(false);

        /// <summary>绑定队伍和站位。页面可选择初始隐藏名册，切队仍正常刷新阵容。</summary>
        /// <param name="scope">BindingScope，管理本次页面事件、头像和渲染资源。</param>
        /// <param name="heroes">FormationHero[]，可选英雄及其实例属性。</param>
        /// <param name="saved">FormationSquads，当前账号的队伍和所选编号。</param>
        /// <returns>Task，初始阵容和当前可见的控件绑定完成后结束。</returns>
        public async Task OpenAsync(BindingScope scope,FormationHero[] heroes,FormationSquads saved)
        {
            if(heroes==null||saved?.squads==null||saved.squads.Length==0)throw new ArgumentException("Formation requires owned heroes and squads.");
            ui.GetComponent<FormationLayout>()?.BeginFormation();
            var writes=new SquadWrites(scope.Token,options.SaveSquad,options.SelectSquad);
            var owned=heroes.ToDictionary(h=>h.instanceId,StringComparer.Ordinal);
            var squads=saved.squads.ToDictionary(s=>s.number);
            var selected=squads[saved.selectedSquad];int maximumSquads=saved.maximumSquads;
            var effectButton=ui.Require<GameButton>("formationEffects");effectButton.interactable=options.ShowEffects!=null;
            effectButton.Bind(scope,_=>options.ShowEffects?.Invoke((string[])selected.heroInstanceIds.Clone())??Task.CompletedTask);
            var list=ui.Require<ScrollRect>("squads");
            var rows=new Dictionary<int,(RectTransform rect,Image selection,GameText label)>();
            var roster=ui.Require<ScrollRect>("list");
            bool rosterShown=options.IsRosterVisible?.Invoke()??true;
            bool filterPending=true;
            var visible=Array.Empty<FormationHero>();
            var cards=new List<HeroRosterCard>();
            var picked=new List<GameObject>();
            var cardArt = new List<BindingScope>();
            var assigned=new List<FormationHero>();
            int orderedFocus=-1,orderedStart=-1,orderedCount=-1,orderedPool=-1;
            string[] displayed=null;
            int paintedSquad=selected.number;
            var rename=ui.Require<TMP_InputField>("renameInput");
            var feedback=ui.Require<GameText>("feedback");
            var launch=ui.Require<GameButton>("confirm");var addTeamButton=ui.Require<GameButton>("addSquad");
            var toggle=ui.Require<GameButton>("rosterAction");
            var toggleArt=(Image)toggle.targetGraphic;
            var addIcon=ui.Require<Image>("addIcon").sprite;
            var removeIcon=ui.Require<Image>("removeIcon").sprite;
            var totalPower=ui.Require<GameText>("teamSize");
            long shownPower=0;
            int powerVersion=0;

            // long target 为新编队的总战斗力，int version 标识当前切换。返回 Task，数字在 180 毫秒内跟随新队伍过渡。
            async Task AnimatePower(long target,int version)
            {
                long from=shownPower;
                double begin=Time.realtimeSinceStartupAsDouble;
                while(version==powerVersion&&!scope.Token.IsCancellationRequested)
                {
                    double t=Math.Min(1,(Time.realtimeSinceStartupAsDouble-begin)/.18);
                    long value=t>=1?target:from+(long)((target-from)*t*(2-t));
                    if(shownPower!=value){shownPower=value;totalPower.text=value.ToString("N0");}
                    if(t>=1)return;
                    await Task.Yield();
                }
            }
            var pen=ui.Require<GameButton>("rename");
            var penGroup=pen.GetComponent<CanvasGroup>();
            var query=ui.Require<TMP_InputField>("query");
            var tools=new WindowCoordinator(scope.Token);
            scope.Add(tools.Dispose);
            await tools.ShowPageAsync(_=>Task.CompletedTask);
            FormationFilter filters=null;
            var actionRect=(RectTransform)toggle.transform;
            int focused=0,firstSlot=-1,targetSeat=-1;
            bool manageRoster=options.AlreadyAssigned!=null;
            FormationHero pendingSeat=null;
            var swaps=Enumerable.Range(0,4).Select(i=>ui.Require<GameButton>("change"+i)).ToArray();
            var swapArt=swaps[0].image.sprite;
            var seatArt=ui.Require<Image>("seatAdd").sprite;
            bool adding=false;
            busy=()=>adding;
            scope.Add(()=>{flush=null;fillEmpty=null;busy=null;rosterVisibility=null;refreshStart=null;setPower=null;options.RenameBackChanged?.Invoke(null);});
            var renameDialog=ui.Require<GameObject>("renameDialog");
            var renameRect=(RectTransform)renameDialog.transform;var renameParent=renameRect.parent;int renameIndex=renameRect.GetSiblingIndex();
            var renameMin=renameRect.anchorMin;var renameMax=renameRect.anchorMax;var renamePivot=renameRect.pivot;
            var renameSize=renameRect.sizeDelta;var renamePosition=renameRect.anchoredPosition3D;
            var renameScale=renameRect.localScale;var renameRotation=renameRect.localRotation;
            var renameCorners=new Vector3[4];
            void FitRename()
            {
                if(!renameDialog.activeSelf)return;
                var owner=renameParent.GetComponentInParent<Canvas>();if(owner)owner=owner.rootCanvas;
                if(!owner)return;
                ((RectTransform)owner.transform).GetWorldCorners(renameCorners);
                Vector2 lo=renameParent.InverseTransformPoint(renameCorners[0]),hi=lo;
                for(int i=1;i<4;i++){Vector2 point=renameParent.InverseTransformPoint(renameCorners[i]);lo=Vector2.Min(lo,point);hi=Vector2.Max(hi,point);}
                renameRect.anchorMin=renameRect.anchorMax=renameRect.pivot=Vector2.one*.5f;
                renameRect.sizeDelta=hi-lo;renameRect.anchoredPosition=(lo+hi)*.5f-((RectTransform)renameParent).rect.center;
                renameRect.localScale=Vector3.one;renameRect.localRotation=Quaternion.identity;
            }
            void RestoreRename()
            {
                if(!renameRect||!renameParent)return;
                renameRect.SetSiblingIndex(renameIndex);
                renameRect.anchorMin=renameMin;renameRect.anchorMax=renameMax;renameRect.pivot=renamePivot;
                renameRect.sizeDelta=renameSize;renameRect.anchoredPosition3D=renamePosition;
                renameRect.localScale=renameScale;renameRect.localRotation=renameRotation;
            }
            var seats=Enumerable.Range(0,4).Select(i=>ui.Require<RectTransform>("seat"+i)).ToArray();
            var floors=Enumerable.Range(0,4).Select(i=>ui.Require<Image>("floor"+i)).ToArray();
            var commands=Enumerable.Range(0,4).Select(i=>ui.Require<GameObject>("commands"+i)).ToArray();
            var health=Enumerable.Range(0,4).Select(i=>ui.Require<GameObject>("health"+i)).ToArray();
            var origin=seats.Select(s=>s.anchoredPosition).ToArray();
            var displacement=new Vector2[4];var moveStarted=new float[4];int lastFrame=-1;
            bool allowWarmup=true;
            int warmVersion=0;
            void AnimateSeats()
            {
                if(Time.frameCount==lastFrame)return;lastFrame=Time.frameCount;
                for(int i=0;i<4;i++)
                {
                    if(displacement[i]==Vector2.zero)continue;
                    float t=Mathf.Clamp01((Time.unscaledTime-moveStarted[i])/.36f);
                    seats[i].anchoredPosition=origin[i]+displacement[i]*(1-Mathf.SmoothStep(0,1,t));
                    if(t>=1)displacement[i]=Vector2.zero;
                }
            }
            void PlayPosition(int slot,bool selectedSlot)=>options.Rendering?.PlayPosition?.Invoke(slot,selectedSlot);
            Canvas.willRenderCanvases+=AnimateSeats;Canvas.willRenderCanvases+=FitRename;
            scope.Add(()=>{Canvas.willRenderCanvases-=AnimateSeats;Canvas.willRenderCanvases-=FitRename;for(int i=0;i<4;i++)if(seats[i])seats[i].anchoredPosition=origin[i];if(renameDialog){renameDialog.SetActive(false);RestoreRename();}});
            FocusedRosterScroll focus=null;
            string Name(FormationHero h)=>h.name??h.templateId;
            string Title(FormationSquad row)=>string.IsNullOrWhiteSpace(row.name)?string.Format(copy.defaultSquad,row.number):row.name;
            bool SameHero(string id,FormationHero hero)=>!string.IsNullOrEmpty(id) &&
                owned.TryGetValue(id,out var member) && member.templateId==hero.templateId;
            bool HasDuplicates()
            {
                var definitions=new HashSet<string>(StringComparer.Ordinal);
                return selected.heroInstanceIds.Any(id=>!string.IsNullOrEmpty(id) &&
                    owned.TryGetValue(id,out var hero) && !definitions.Add(hero.templateId));
            }
            bool HasMissingHero()=>selected.heroInstanceIds.Any(id=>!string.IsNullOrEmpty(id)&&(!owned.TryGetValue(id,out var hero)||string.IsNullOrEmpty(hero.templateId)));
            bool ReadyToLaunch(bool duplicates)=>!adding && !writes.IsWriting && !duplicates && !HasMissingHero()
                && selected.heroInstanceIds.Any(id=>!string.IsNullOrEmpty(id)) && (options.CanStart?.Invoke()??true);
            bool CanLaunch()=>ReadyToLaunch(HasDuplicates());
            refreshStart=()=>launch.interactable=CanLaunch();
            void PlaceHero(FormationHero hero,int slot)
            {
                var next=FormationSelection.Assign(selected.heroInstanceIds,slot+1,hero.instanceId,id=>owned.TryGetValue(id,out var h)?h.templateId:null);
                for(int i=0;i<selected.heroInstanceIds.Length;i++)
                    if(SameHero(selected.heroInstanceIds[i],hero))
                        ClearPositionLight(i);
                selected.heroInstanceIds=next;
                PlayPosition(slot,false);
            }

            async Task<bool> Save()
            {
                try {await writes.Flush(); return !scope.Token.IsCancellationRequested;}
                catch(OperationCanceledException) when(scope.Token.IsCancellationRequested){return false;}
                catch(Exception) when(!scope.Token.IsCancellationRequested)
                {feedback.text=HasDuplicates()?copy.duplicateHero:copy.saveRetry; return false;}
            }
            bool CanAddSquad()=>!adding&&options.AddSquad!=null&&(maximumSquads<=0||squads.Count<maximumSquads);
            void PaintSquad(int number)
            {
                var row=rows[number];
                bool active=number==selected.number;
                row.selection.enabled=active;
                var label=row.label;
                label.text=Title(squads[number]);
                label.color=active?Color.white:new Color32(184,198,207,255);
            }
            // 无参数，返回 void。副本始终显示加号，竞技场按当前英雄在队状态切换图案。
            void RefreshRosterAction()
            {
                bool available=focused>=0 && focused<visible.Length;
                toggle.interactable=available&&!adding;
                toggleArt.enabled=available;
                if(!available)return;
                bool inTeam=Array.IndexOf(selected.heroInstanceIds,visible[focused].instanceId)>=0;
                toggleArt.sprite=inTeam&&!manageRoster?removeIcon:addIcon;
            }
            // 根据已确认队伍更新站位、战力和可操作状态。无参数，返回 void，隐藏名册的标记留到展开时刷新。
            void Apply()
            {
                addTeamButton.interactable=CanAddSquad();
                var slots=selected.heroInstanceIds;
                // Selection, save completion and retry all refresh the controls. Only a changed
                // ordered lineup needs another preview. Keep a copy because edits mutate slots.
                if(displayed==null || !displayed.SequenceEqual(slots))
                {
                    options.Rendering?.ShowTeam?.Invoke(slots);
                    long power=0;
                    for(int i=0;i<4;i++)
                    {
                        bool occupied=!string.IsNullOrEmpty(slots[i]);
                        if(occupied&&owned.TryGetValue(slots[i],out var hero))power+=hero.combatPower;
                        if(displayed==null||displayed[i]!=slots[i])
                            health[i].SetActive(options.ShowHealthBars&&
                                (occupied||options.Rendering?.OwnsSeatVisibility==true));
                    }
                    ++powerVersion;
                    if(displayed!=null&&paintedSquad!=selected.number&&shownPower!=power)
                        _=ObservePortrait(AnimatePower(power,powerVersion),scope.Token);
                    else
                    {
                        shownPower=power;
                        totalPower.text=power.ToString("N0");
                    }
                    displayed??=new string[4];Array.Copy(slots,displayed,4);
                    // The roster already knows its focus, row order and portrait leases. Switching
                    // squads only changes which of its existing cards are marked.
                    for(int i=0;rosterShown&&i<assigned.Count;i++)
                    {
                        if(assigned[i]==null)continue;
                        bool member=Array.IndexOf(slots,assigned[i].instanceId)>=0;
                        if(picked[i].activeSelf==member)continue;
                        picked[i].SetActive(member);
                        PlaceCheck(cards[i],assigned[i],member);
                    }
                }
                bool duplicates=HasDuplicates();
                string duplicateMessage=copy.duplicateHero;
                if(duplicates)feedback.text=duplicateMessage;
                else if(feedback.text==duplicateMessage)feedback.text="";
                launch.interactable=ReadyToLaunch(duplicates);
                RefreshRosterAction();
                if(paintedSquad!=selected.number)PaintSquad(paintedSquad);
                PaintSquad(selected.number);paintedSquad=selected.number;
            }
            void StageChanges()
            {
                allowWarmup=false;
                feedback.text="";
                writes.Stage(selected);
                var saving=Save();
                Apply();
                _=FinishSave(saving);
            }
            async Task FinishSave(Task<bool> task){await task;if(!scope.Token.IsCancellationRequested)Apply();}
            void ClearPositionLight(int slot)
            {
                options.Rendering?.ClearPosition?.Invoke(slot);
            }
            // bool changingSquad 表示切队时也要重置过渡位移。返回 void，清理目标位和所有临时操作。
            void ClearSelection(bool changingSquad=false)
            {
                for(int i=0;i<4;i++)
                {
                    if(changingSquad || i==firstSlot || i==targetSeat)ClearPositionLight(i);
                    if(changingSquad&&displacement[i]!=Vector2.zero){displacement[i]=Vector2.zero;seats[i].anchoredPosition=origin[i];}
                    floors[i].color=new Color32(54,159,235,255);
                    if(commands[i].activeSelf)commands[i].SetActive(false);
                    if(pendingSeat!=null)swaps[i].image.sprite=swapArt;
                }
                pendingSeat=null;firstSlot=targetSeat=-1;
            }
            int selecting=0,queuedSquad=0;
            // int number 为点击的队伍编号。返回 Task，串行确认选队，等待回执时合并后续点击，仅追赶最后一次选择。
            async Task PickSquad(int number)
            {
                if(selecting!=0)
                {
                    queuedSquad=number;
                    return;
                }
                if(adding || selected.number==number)return;
                selecting=number;
                allowWarmup=false;
                ++warmVersion;
                // Keep the last confirmed team on screen while the selection is in flight.
                // A temporary input lock must not flash disabled artwork on available actions.
                static bool Lock(GameButton button)
                {
                    bool prior=button.KeepBrightnessWhenDisabled;
                    if(button.interactable)button.KeepBrightnessWhenDisabled=true;
                    button.interactable=false;
                    return prior;
                }
                adding=true;
                bool launchTint=Lock(launch),addTint=Lock(addTeamButton),toggleTint=Lock(toggle);
                try
                {
                    writes.Select(number);
                    var saving=Save();
                    var next=squads[number];
                    if(!saving.IsCompleted && (displayed==null || !displayed.SequenceEqual(next.heroInstanceIds)))
                        options.Rendering?.PreloadTeam?.Invoke(next.heroInstanceIds);
                    if(!await saving)
                    {
                        options.Rendering?.CancelPreload?.Invoke();
                        writes.CancelSelect(number);
                        return;
                    }
                    selected=next;
                    GameUiFeedback.Play(ui,GameUiFeedback.Sound.TeamSwitch);
                    if(renameDialog.activeSelf){renameDialog.SetActive(false);RestoreRename();}
                    ClearSelection(true);BringSquadIntoView();
                    if(options.Rendering?.WarmSources!=null && squads.Count>2)
                    {
                        allowWarmup=true;
                        _=ObservePortrait(PrepareNeighbor(false),scope.Token);
                    }
                }
                finally
                {
                    adding=false;
                    selecting=0;
                    if(!scope.Token.IsCancellationRequested)Apply();
                    if(launch)launch.KeepBrightnessWhenDisabled=launchTint;
                    if(addTeamButton)addTeamButton.KeepBrightnessWhenDisabled=addTint;
                    if(toggle)toggle.KeepBrightnessWhenDisabled=toggleTint;
                    if(queuedSquad!=0&&!scope.Token.IsCancellationRequested)
                    {
                        int last=queuedSquad;queuedSquad=0;
                        if(last!=selected.number)await PickSquad(last);
                    }
                }
            }
            // 无参数，返回 void。补齐新增队签，管理模式下将加队入口保留在滚动列表末尾。
            void EnsureSquadRows()
            {
                foreach(var squad in squads.Values.OrderBy(s=>s.number))
                {
                    if(rows.ContainsKey(squad.number))continue;
                    var row=Clone(ui.Require<GameObject>("squadRow"),list.content,scope);
                    int n=squad.number;row.name="Squad"+n;
                    var choose=row.Require<GameButton>("choose");
                    choose.KeepBrightnessWhenDisabled=true;
                    choose.FeedbackSound=GameUiFeedback.Sound.Silent;
                    // 选队已有自己的串行队列，按钮立即释放，允许等回执时再次点击同一行。
                    choose.Bind(scope,token=>{_=ObservePortrait(PickSquad(n),token);return Task.CompletedTask;});
                    rows.Add(n,((RectTransform)row.transform,row.Require<Image>("selection"),row.Require<GameText>("name")));
                }
                if(manageRoster&&options.AddSquad!=null)addTeamButton.transform.SetAsLastSibling();
                foreach(int number in rows.Keys)PaintSquad(number);
                paintedSquad=selected.number;
                LayoutRebuilder.ForceRebuildLayoutImmediate(list.content);
            }
            void PositionPen()
            {
                if(!rows.TryGetValue(selected.number,out var row))return;
                var rect=row.rect;
                var center=rect.TransformPoint(rect.rect.center);
                bool onScreen=list.viewport.rect.Contains(list.viewport.InverseTransformPoint(center));
                penGroup.alpha=onScreen?1f:0f;penGroup.blocksRaycasts=onScreen;
                var penRect=(RectTransform)pen.transform;
                var edge=rect.TransformPoint(new Vector3(rect.rect.xMax,rect.rect.center.y));
                var local=penRect.parent.InverseTransformPoint(edge);
                penRect.localPosition=new Vector3(local.x+penRect.rect.width*.68f,local.y,0);
                options.PositionPen?.Invoke(penRect);
            }
            void BringSquadIntoView()
            {
                // Rows are measured when the pool grows. An ordinary selection only scrolls it.
                var row=rows[selected.number].rect;
                var point=list.viewport.InverseTransformPoint(row.TransformPoint(row.rect.center));
                var bounds=list.viewport.rect;
                float half=row.rect.height*.5f;
                float correction=point.y<bounds.yMin+half?bounds.yMin+half-point.y:
                    point.y>bounds.yMax-half?bounds.yMax-half-point.y:0;
                var offset=list.content.anchoredPosition;
                float y=Mathf.Clamp(offset.y+correction,0f,Mathf.Max(0,list.content.rect.height-bounds.height));
                if(!Mathf.Approximately(offset.y,y))list.content.anchoredPosition=new Vector2(offset.x,y);
                PositionPen();
            }
            // 无参数，返回 void。加号将所选英雄放入指定位置，未指定位置时展示四个可选位置。
            void ToggleHero()
            {
                if(adding || focused<0 || focused>=visible.Length)return;
                var hero=visible[focused];var id=hero.instanceId;var slots=selected.heroInstanceIds;
                if(pendingSeat==hero){ClearSelection();return;}
                int at=Array.IndexOf(slots,id);
                if(at>=0&&manageRoster)
                {
                    options.AlreadyAssigned();
                    return;
                }
                int target=targetSeat>=0?targetSeat:firstSlot;
                ClearSelection();
                if(at>=0)
                {
                    slots[at]="";
                    ClearPositionLight(at);
                }
                else
                {
                    int duplicate=Array.FindIndex(slots,slot=>SameHero(slot,hero));
                    if(duplicate<0 && (!manageRoster || target<0))
                    {
                        pendingSeat=hero;
                        ShowPositions(-1);
                        return;
                    }
                    PlaceHero(hero,duplicate>=0?duplicate:target);
                }
                StageChanges();
            }
            void ShowPositions(int from)
            {
                for(int j=0;j<4;j++)
                {
                    var swap=swaps[j];
                    bool empty=string.IsNullOrEmpty(selected.heroInstanceIds[j]);
                    swap.image.sprite=pendingSeat!=null && empty?seatArt:swapArt;
                    swap.gameObject.SetActive(j!=from);
                    ui.Require<GameButton>("remove"+j).gameObject.SetActive(j==from);
                    ui.Require<GameButton>("inspectAlly"+j).gameObject.SetActive(j==from && options.InspectHero!=null);
                    commands[j].SetActive(true);
                }
            }
            // int i 是从零开始的席位序号。返回 void，首次点关卡席位展开名册，不自动装入上次聚焦的英雄。
            void PickPosition(int i)
            {
                if(adding)return;
                var slots=selected.heroInstanceIds;
                if(!rosterShown&&options.RevealRoster!=null)
                {
                    options.RevealRoster();
                    if(string.IsNullOrEmpty(slots[i]))
                    {
                        targetSeat=i;
                        PlayPosition(i,true);
                        return;
                    }
                }
                if(targetSeat>=0)ClearSelection();
                if(pendingSeat!=null)
                {
                    var candidate=pendingSeat;
                    ClearSelection();
                    PlaceHero(candidate,i);
                    StageChanges();
                    return;
                }
                if(firstSlot<0)
                {
                    if(string.IsNullOrEmpty(slots[i]))
                    {
                        if(focused<0 || focused>=visible.Length)return;
                        if(manageRoster&&Array.IndexOf(slots,visible[focused].instanceId)>=0){options.AlreadyAssigned();return;}
                        PlaceHero(visible[focused],i);StageChanges();return;
                    }
                    firstSlot=i;PlayPosition(i,true);
                    ShowPositions(i);
                    return;
                }
                if(firstSlot==i){ClearSelection();return;}
                int from=firstSlot;
                (slots[i],slots[from])=(slots[from],slots[i]);
                ClearSelection();
                PlayPosition(i,false);
                if (!string.IsNullOrEmpty(slots[from])) PlayPosition(from,false);
                moveStarted[i]=moveStarted[from]=Time.unscaledTime;
                var delta=(Vector2)seats[i].parent.InverseTransformVector(seats[from].parent.position-seats[i].parent.position);
                displacement[i]=delta;displacement[from]=-delta;
                seats[i].anchoredPosition=origin[i]+delta;seats[from].anchoredPosition=origin[from]-delta;
                StageChanges();
            }
            void BindPositionActions(int index)
            {
                BindAssignment(swaps[index],()=>PickPosition(index));
                ui.Require<GameButton>("remove"+index).BindBack(scope,()=>{
                    if(!adding && firstSlot==index){selected.heroInstanceIds[index]="";ClearSelection();StageChanges();}
                    return Task.CompletedTask;
                });
                ui.Require<GameButton>("inspectAlly"+index).BindBack(scope,async ()=>{
                    var hero=heroes.FirstOrDefault(h=>h.instanceId==selected.heroInstanceIds[index]);
                    if(hero!=null && options.InspectHero!=null)await options.InspectHero(hero,scope.Token);
                });
            }
            // Both the roster action and an empty seat can add the focused hero. Decide after
            // the edit so revealing the roster, swapping seats or a full squad cannot play add.
            void BindAssignment(GameButton button,Action edit)
            {
                button.FeedbackSound=GameUiFeedback.Sound.Silent;
                button.BindBack(scope,()=>
                {
                    if(adding)return Task.CompletedTask;
                    var id=focused>=0&&focused<visible.Length?visible[focused].instanceId:null;
                    bool outside=!string.IsNullOrEmpty(id)&&Array.IndexOf(selected.heroInstanceIds,id)<0;
                    edit();
                    bool joined=outside&&Array.IndexOf(selected.heroInstanceIds,id)>=0;
                    GameUiFeedback.Play(ui,joined?GameUiFeedback.Sound.TeamAdd:GameUiFeedback.Sound.Normal);
                    return Task.CompletedTask;
                });
            }
            for(int i=0;i<4;i++)
            {
                int index=i;
                BindPositionActions(index);
                BindAssignment(ui.Require<GameButton>("position"+i),()=>PickPosition(index));
            }
            BindAssignment(toggle,ToggleHero);
            pen.Bind(scope,ignored=>
            {
                if(adding||!options.CanRename)return Task.CompletedTask;
                // The design-sized formation can be letterboxed within a larger canvas.
                // Its existing modal must cover that canvas, including external page controls,
                // while staying inside the BindingMap's original owned hierarchy.
                var owner=renameParent.GetComponentInParent<Canvas>();if(owner)owner=owner.rootCanvas;
                renameDialog.SetActive(true);
                if(owner)
                {
                    FitRename();
                    // Configure after activation. A canvas on an inactive object did not
                    // retain overrideSorting on its first enable in the native regression.
                    var canvas=renameDialog.GetComponent<Canvas>();if(!canvas)canvas=renameDialog.AddComponent<Canvas>();
                    canvas.overrideSorting=true;canvas.sortingLayerID=owner.sortingLayerID;
                    canvas.sortingOrder=owner.sortingOrder+1;canvas.worldCamera=owner.worldCamera;
                    if(!renameDialog.GetComponent<GraphicRaycaster>())renameDialog.AddComponent<GraphicRaycaster>();
                }
                if(options.FadePanel!=null)_=options.FadePanel(renameDialog,true);
                rename.SetTextWithoutNotify("");
                ui.Require<GameText>("renameRules").text=copy.renameRules;
                options.RenameBackChanged?.Invoke(CloseRename);
                ui.Require<GameButton>("renameCancel").Bind(scope,_=>CloseRename());
                ui.Require<GameButton>("renameConfirm").Bind(scope,ConfirmRename);
                return Task.CompletedTask;
            });
            async Task CloseRename()
            {
                if(options.FadePanel!=null && !await options.FadePanel(renameDialog,false))return;
                if(scope.Token.IsCancellationRequested)return;
                renameDialog.SetActive(false);
                RestoreRename();
                options.RenameBackChanged?.Invoke(null);
            }
            async Task ConfirmRename(CancellationToken token)
            {
                string entered=rename.text.Trim();
                int limit=entered.All(c=>c<=127)?16:14;
                int length=entered.Length-entered.Count(char.IsLowSurrogate);
                if(entered.Length==0 || length>limit ||
                    entered.Any(c=>char.IsControl(c) || c=='<' || c=='>'))
                {ui.Require<GameText>("renameRules").text=copy.invalidSquadName;return;}
                if(entered!=Title(selected))
                {
                    selected.name=entered;
                    writes.Stage(selected);
                    Apply();
                }
                if(!await Save())return;
                await CloseRename();
            }
            addTeamButton.Bind(scope,async _=>
            {
                if(!CanAddSquad())return;allowWarmup=false;adding=true;Apply();
                try
                {
                    if(!await Save())return;
                    var expanded=await options.AddSquad(scope.Token);
                    scope.Token.ThrowIfCancellationRequested();
                    squads=expanded.squads.ToDictionary(s=>s.number);maximumSquads=expanded.maximumSquads;selected=squads[expanded.selectedSquad];
                    ClearSelection(true);EnsureSquadRows();BringSquadIntoView();
                }
                catch(OperationCanceledException) when(scope.Token.IsCancellationRequested){}
                catch(Exception) when(!scope.Token.IsCancellationRequested){feedback.text=copy.saveRetry;}
                finally {adding=false;if(!scope.Token.IsCancellationRequested)Apply();}
            },CanAddSquad);
            launch.interactable=true;
            launch.Bind(scope,async _=>
            {
                if(!CanLaunch()){Apply();return;}
                adding=true;
                var slots=(string[])selected.heroInstanceIds.Clone();
                try
                {
                    if(await Save()&&options.Start!=null&&(options.CanStart?.Invoke()??true))await options.Start(slots,scope.Token);
                }
                finally {adding=false;if(!scope.Token.IsCancellationRequested)Apply();}
            },CanLaunch);
            flush=Save;
            if(options.BackButton)options.BackButton.BindBack(scope,async ()=>
            {
                if(renameDialog.activeSelf){await CloseRename();return;}
                if(manageRoster&&tools.TryCloseOverlay())return;
                if(!adding&&options.Back!=null&&((manageRoster&&rosterShown)||await Save()))await options.Back();
            });
            pen.gameObject.SetActive(options.CanRename);
            ui.Require<GameButton>("addSquad").gameObject.SetActive(options.AddSquad!=null);
            if(manageRoster&&options.AddSquad!=null)
            {
                var add=(RectTransform)addTeamButton.transform;
                var parent=add.parent;int order=add.GetSiblingIndex();
                add.SetParent(list.content,false);
                add.anchorMin=add.anchorMax=Vector2.up;
                add.sizeDelta=new Vector2(list.viewport.rect.width,90);
                var element=add.gameObject.GetComponent<LayoutElement>()??add.gameObject.AddComponent<LayoutElement>();
                element.preferredHeight=90;
                scope.Add(()=>{if(add&&parent){add.SetParent(parent,false);add.SetSiblingIndex(order);}});
            }
            fillEmpty=async ()=>
            {
                if(adding||selected.heroInstanceIds.Any(id=>!string.IsNullOrEmpty(id)))return false;
                var candidates=heroes.Where(h=>!string.IsNullOrEmpty(h.templateId)&&!string.IsNullOrEmpty(h.instanceId))
                    .OrderByDescending(h=>h.combatPower).ThenByDescending(h=>h.level)
                    .GroupBy(h=>h.templateId,StringComparer.Ordinal).Take(4).Select(group=>group.First()).ToArray();
                if(candidates.Length==0)return false;
                adding=true;
                try
                {
                    for(int i=0;i<candidates.Length;i++)PlaceHero(candidates[i],i);
                    allowWarmup=false;feedback.text="";
                    writes.Stage(selected);
                    Apply();
                    return await Save();
                }
                finally{adding=false;if(!scope.Token.IsCancellationRequested)Apply();}
            };

            // 仅在名册可见且筛选结果就绪时更新视口中的卡片。无参数，返回 void。
            void UpdateCards()
            {
                if(!rosterShown || filterPending)return;
                var height=((RectTransform)ui.transform).rect.height;
                float step=focus.LayoutCards(visible.Length,height,filters.Compact());
                if(step<=0)return;
                int nearest=focus.Nearest;
                var count=Mathf.Min(visible.Length,Mathf.CeilToInt(roster.viewport.rect.height/step)+6);
                int start=Mathf.Clamp(nearest-3,0,Mathf.Max(0,visible.Length-count));
                while(cards.Count<count)
                {
                    var row=Clone(ui.Require<GameObject>("row"),roster.content,scope);
                    int poolIndex=cards.Count;row.name="RosterCard"+poolIndex;
                    var card=new HeroRosterCard(row);cards.Add(card);assigned.Add(null);
                    picked.Add(row.Require<Image>("pickedIcon").gameObject);
                    cardArt.Add(null);
                    scope.Add(()=>cardArt[poolIndex]?.Dispose());
                    void Click()
                    {
                        int index=Array.IndexOf(visible,assigned[poolIndex]);
                        if(index<0)return;
                        focused=index;focus.Focus(index);UpdateCards();
                    }
                    UnityAction click=Click;
                    card.Button.onClick.AddListener(click);
                    scope.Add(()=>{if(card.Button)card.Button.onClick.RemoveListener(click);});
                }
                // Rotate the window by absolute index. Only a card leaving the window
                // can be acquired by a new hero, even while portraits are loading.
                int Slot(int relative)=>(start+relative)%cards.Count;
                for(int row=0;row<cards.Count;row++)
                {
                    int i=Slot(row);
                    var card=cards[i];
                    card.Root.SetActive(row<count);
                    if(row>=count){assigned[i]=null;cardArt[i]?.Dispose();cardArt[i]=null;continue;}
                    int index=start+row;
                    var hero=visible[index];
                    if(assigned[i]!=hero)
                    {
                        cardArt[i]?.Dispose();cardArt[i]=null;assigned[i]=hero;

                        PaintPower(card,hero);
                    }
                    if(cardArt[i]==null)
                    {
                        var artwork=cardArt[i]=new BindingScope(scope.Token);
                        var target=card.Root.GetComponent<BindingMap>().Require<Image>("portrait");
                        target.sprite=hero.portrait;target.enabled=target.sprite;
                        if(options.BindPortrait!=null)_=ObservePortrait(options.BindPortrait(hero,target,artwork),artwork.Token);
                    }
                    FocusedRosterPresentation.Place(focus,card.Rect,index,step);
                    bool inSquad=Array.IndexOf(selected.heroInstanceIds,hero.instanceId)>=0;
                    card.Mark(index==nearest,inSquad);
                    PlaceCheck(card,hero,inSquad);
                }
                if(nearest!=orderedFocus || start!=orderedStart || count!=orderedCount || cards.Count!=orderedPool)
                {
                    FocusedRosterScroll.RaiseNearest(count,nearest-start,i=>cards[Slot(i)].Rect.SetAsLastSibling());
                    orderedFocus=nearest;orderedStart=start;orderedCount=count;orderedPool=cards.Count;
                }
                if(pendingSeat!=null && (nearest<0 || nearest>=visible.Length || visible[nearest]!=pendingSeat))
                    ClearSelection();
                focused=nearest;
                RefreshRosterAction();
                if(count==0)return;
                var active=cards[Slot(nearest-start)].Rect;
                Vector3 edge=active.TransformPoint(new Vector3(active.rect.xMin+active.rect.width*.095f,active.rect.center.y));
                var local=actionRect.parent.InverseTransformPoint(edge);
                actionRect.localPosition=new Vector3(local.x-actionRect.rect.width*.36f,local.y,0);
            }
            // card（HeroRosterCard）为已绑定行，hero（FormationHero）是对应实例，member（bool）是当前上阵状态。
            // 返回 void。右下角有刻印时，上阵勾跟随皇冠左移，切队时也为英雄名留出实际空间。
            void PlaceCheck(HeroRosterCard card, FormationHero hero, bool member)
            {
                if(!hero.representative || ImprintBadges?.ContainsKey(hero.instanceId)!=true)return;
                var map=card.Root.GetComponent<BindingMap>();
                var crown=map.Require<Image>("representative");
                var check=map.Require<Image>("pickedIcon");
                check.rectTransform.anchoredPosition=new Vector2(crown.rectTransform.anchoredPosition.x-29.5f,30);
                HeroGradeStars.FitName(map,member?check:crown);
            }

            // card 为 HeroRosterCard 已绑定行，hero 为 FormationHero 对应实例。返回 void，战力位数变化时一并移动属性与星级。
            void PaintPower(HeroRosterCard card,FormationHero hero)
            {
                var map=card.Root.GetComponent<BindingMap>();
                card.DisplayPower(Name(hero),map.Require<Image>("portrait").sprite,hero.role,hero.element,hero.stars,
                    hero.combatPower,hero.skillPlus,hero.favorite,hero.representative);
                HeroGradeStars.ShowRoster(map,hero.stars,hero.awakenings);
                HeroGradeStars.ShowImprint(map,ImprintBadges!=null && ImprintBadges.TryGetValue(hero.instanceId,out var badge) ? badge : null);
                HeroGradeStars.ShowLock(map,LockBadges!=null && LockBadges.TryGetValue(hero.instanceId,out var padlock) ? padlock : null);
            }
            setPower=(id,power)=>
            {
                if(!owned.TryGetValue(id,out var hero)||hero.combatPower==power)return;
                hero.combatPower=power;
                ++powerVersion;
                shownPower=selected.heroInstanceIds.Where(slot=>!string.IsNullOrEmpty(slot)&&owned.ContainsKey(slot))
                    .Sum(slot=>(long)owned[slot].combatPower);
                totalPower.text=shownPower.ToString("N0");
                // 原地刷新可见卡片，保留头像租约和当前位置。
                int row=assigned.IndexOf(hero);
                if(row>=0)
                {
                    PaintPower(cards[row],hero);
                    PlaceCheck(cards[row],hero,picked[row].activeSelf);
                }
            };
            // term 为当前搜索文本。首次显示时绑定筛选和滚动，隐藏时仅记录待刷新状态。返回 void。
            void Filter(string term)
            {
                if(!rosterShown){filterPending=true;return;}
                if(filters==null)
                {
                    filters=options.BindFilter?.Invoke(ui,tools,scope,()=>Filter(query.text))??new FormationFilter();
                    focus=FocusedRosterScroll.Bind(roster,scope,null,index=>{focused=index;UpdateCards();});
                }
                if(pendingSeat!=null)ClearSelection();
                var q=term.Trim();
                visible=filters.Apply(heroes.Where(h=>Name(h).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)).ToArray();
                ui.Require<GameText>("searchCaption").text=q.Length==0?copy.search:q;
                focus.LayoutCards(visible.Length,((RectTransform)ui.transform).rect.height,filters.Compact());
                focus.Focus(0);focused=visible.Length>0?0:-1;filterPending=false;UpdateCards();
            }

            var formationPanels = new UIPanelBase.Panels(scope.Token);
            query.SetTextWithoutNotify("");
            ui.Require<GameButton>("search").Bind(scope,_=>
            {
                tools.ShowOverlay("tower/formation/search",owner=>
                {
                    var search=ui.Require<BindingMap>("searchPanel");
                    search.transform.SetAsLastSibling();
                    formationPanels.OpenScoped(search.gameObject,owner);
                    owner.Add(() => query.DeactivateInputField());
                    search.Require<GameButton>("dismiss").BindBack(owner,Close);
                    search.Require<GameButton>("submit").Bind(owner,_=>Close());
                    search.Require<GameButton>("clear").Bind(owner,_=>{query.text="";query.ActivateInputField();return Task.CompletedTask;});
                    UnityAction<string> submit=_=>tools.CloseOverlay("tower/formation/search");
                    query.onSubmit.AddListener(submit);
                    owner.Add(()=>query.onSubmit.RemoveListener(submit));
                    query.Select();query.ActivateInputField();
                    Task Close(){tools.CloseOverlay("tower/formation/search");return Task.CompletedTask;}
                });
                return Task.CompletedTask;
            });
            query.onValueChanged.AddListener(Filter);scope.Add(()=>query.onValueChanged.RemoveListener(Filter));
            UnityAction<Vector2> layout=_=>UpdateCards();roster.onValueChanged.AddListener(layout);
            scope.Add(()=>roster.onValueChanged.RemoveListener(layout));
            UnityAction<Vector2> follow=_=>PositionPen();list.onValueChanged.AddListener(follow);
            scope.Add(()=>list.onValueChanged.RemoveListener(follow));
            var size=Vector2.zero;
            void Resize()
            {
                if(scope.Token.IsCancellationRequested || size==((RectTransform)ui.transform).rect.size)return;
                size=((RectTransform)ui.transform).rect.size;UpdateCards();PositionPen();
            }
            Canvas.willRenderCanvases+=Resize;scope.Add(()=>Canvas.willRenderCanvases-=Resize);
            // showRoster 为本次显隐目标。返回 void，重新展开时保留滚动位置和已绑定头像。
            rosterVisibility=showRoster=>
            {
                rosterShown=showRoster;
                SetPanelVisible(roster.transform.parent.gameObject,showRoster);SetPanelVisible(toggle.gameObject,showRoster);
                if(focus)focus.enabled=showRoster;
                if(!showRoster)
                {
                    ClearSelection();roster.StopMovement();
                    while(tools.TryCloseOverlay()){}
                    query.DeactivateInputField();
                }
                else if(filterPending)Filter(query.text);
                else UpdateCards();
            };
            Canvas.ForceUpdateCanvases();EnsureSquadRows();
            if(rosterShown)Filter("");
            ClearSelection();Apply();BringSquadIntoView();
            if(squads.Count>1 && options.Rendering?.OwnsSeatVisibility==true && options.Rendering.PreloadTeam!=null)
                _=ObservePortrait(PrepareNeighbor(true),scope.Token);

            // bool opening 区分首次进页和切队。返回 Task，空闲时预热邻队，切队后保留上一队的即时回切能力。
            async Task PrepareNeighbor(bool opening)
            {
                int epoch=++warmVersion;
                await Task.Delay(opening?40:160,scope.Token);
                if(!allowWarmup || epoch!=warmVersion || scope.Token.IsCancellationRequested)return;
                var current=selected.heroInstanceIds;
                var neighbors=squads.Values.Where(row=>row.number!=selected.number&&row.heroInstanceIds.Any(id=>
                        !string.IsNullOrEmpty(id)&&owned.ContainsKey(id)&&Array.IndexOf(current,id)<0))
                    .OrderBy(row=>Math.Abs(row.number-selected.number)).ThenByDescending(row=>row.number).ToArray();
                if(neighbors.Length==0)return;
                var until=Time.realtimeSinceStartupAsDouble+3;
                for(int i=0;i<4;i++)
                {
                    if(string.IsNullOrEmpty(current[i]))continue;
                    var slot=ui.Require<RawImage>("allyModel"+i);
                    while(!slot.enabled || !slot.texture)
                    {
                        if(Time.realtimeSinceStartupAsDouble>=until)return;
                        await Task.Yield();
                        if(!allowWarmup || epoch!=warmVersion || scope.Token.IsCancellationRequested)return;
                    }
                }
                var next=neighbors[0].heroInstanceIds;
                if(opening)options.Rendering.PreloadTeam(next);
                if(options.Rendering.WarmSources==null)return;
                var later=neighbors.Skip(opening?1:0).SelectMany(row=>row.heroInstanceIds)
                    .Where(id=>!string.IsNullOrEmpty(id)&&owned.ContainsKey(id)&&Array.IndexOf(current,id)<0&&
                        (!opening||Array.IndexOf(next,id)<0)).Distinct().Take(4).ToArray();
                if(later.Length>0)await options.Rendering.WarmSources(later);
            }
        }

        static void SetPanelVisible(GameObject panel,bool visible)
        {
            if(!panel.TryGetComponent<CanvasGroup>(out var group))group=panel.AddComponent<CanvasGroup>();
            if(!panel.activeSelf)panel.SetActive(true);group.alpha=visible?1:0;group.interactable=group.blocksRaycasts=visible;
        }
        static async Task ObservePortrait(Task task,CancellationToken token)
        {try{await task;}catch(OperationCanceledException)when(token.IsCancellationRequested){}catch(Exception error){Debug.LogException(error);}}
        static BindingMap Clone(GameObject source,RectTransform parent,BindingScope scope)
        {var row=Object.Instantiate(source,parent,false);row.SetActive(true);scope.Add(()=>{if(!row)return;if(Application.isPlaying)Object.Destroy(row);else Object.DestroyImmediate(row);});return row.GetComponent<BindingMap>();}
        // Keep the newest unsaved snapshot per squad. A failed response leaves it queued for retry.
        private sealed class SquadWrites
        {
            private readonly CancellationToken token;
            private readonly Func<FormationSquad,CancellationToken,Task> save;
            private readonly Func<int,CancellationToken,Task> select;
            private readonly Dictionary<int,FormationSquad> pending=new Dictionary<int,FormationSquad>();
            private int selected;
            private Task writing=Task.CompletedTask;
            public SquadWrites(CancellationToken token,Func<FormationSquad,CancellationToken,Task> save,Func<int,CancellationToken,Task> select)
            {this.token=token;this.save=save;this.select=select;}
            public bool IsWriting=>!writing.IsCompleted;
            public void Select(int value)=>selected=value;
            public void CancelSelect(int value){if(selected==value)selected=0;}
            public void Stage(FormationSquad row)=>pending[row.number]=new FormationSquad
                {number=row.number,name=row.name,heroInstanceIds=(string[])row.heroInstanceIds.Clone()};
            public Task Flush()=>!writing.IsCompleted?writing:writing=Drain();
            private async Task Drain()
            {
                while(pending.Count!=0 || selected!=0)
                {
                    token.ThrowIfCancellationRequested();
                    if(pending.Count>0)
                    {
                        var row=pending.First().Value;
                        await save(row,token);
                        if(ReferenceEquals(pending[row.number],row))pending.Remove(row.number);
                    }
                    else
                    {
                        int target=selected;await select(target,token);
                        if(selected==target)selected=0;
                    }
                }
            }
        }
    }
}
