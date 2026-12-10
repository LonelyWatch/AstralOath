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
        public Action<CancellationToken> RefreshAccountWallet { private get; set; }

        private void PaintFormationFooter(BindingMap ui,TowerStageDto stage)
        {
            void Set(string key,string value)=>ui.Require<GameText>(key).text=value;
            SetRank("playerRank",pageData.playerRank,false);
            Set("playerName",pageData.playerName??"");
            Set("playerTier",locale.Resolve("tower.rank."+pageData.rankId));
            SetRank("opponentRank",pageData.opponentRank,true);
            Set("title",locale.Resolve("tower.defense_team"));
            Set("enemyInfo",Format("tower.stage",stage.stage));
            Set("streak",Format("tower.streak",pageData.winStreak));
            Set("reward",stage.cleared?locale.Resolve("tower.cleared"):Format("tower.points",stage.reward));
            Set("flagCost",Format("tower.flag_cost",pageData.flags));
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

        private async Task BindFormation(BindingScope scope,BindingMap ui,TowerStageDto stage,TowerHeroDto[] heroes,
            TowerSquadsDto saved,Action<string[]> showTeam)
        {
            RefreshAccountWallet?.Invoke(scope.Token);
            var writes=new SquadWrites(page.Token,saveSquad,selectSquad);
            var owned=heroes.ToDictionary(h=>h.instanceId,StringComparer.Ordinal);
            var squads=saved.squads.ToDictionary(s=>s.number);
            var selected=squads[saved.selectedSquad];
            var list=ui.Require<ScrollRect>("squads");
            var rows=new Dictionary<int,BindingMap>();
            var roster=ui.Require<ScrollRect>("list");
            var visible=Array.Empty<TowerHeroDto>();
            var cards=new List<HeroRosterCard>();
            var cardArt = new List<CharacterArtBinding<Sprite>>();
            var assigned=new List<TowerHeroDto>();
            var rename=ui.Require<TMP_InputField>("renameInput");
            var feedback=ui.Require<GameText>("feedback");
            var launch=ui.Require<GameButton>("confirm");
            var toggle=ui.Require<GameButton>("rosterAction");
            var toggleArt=(Image)toggle.targetGraphic;
            var pen=ui.Require<GameButton>("rename");
            var penGroup=pen.GetComponent<CanvasGroup>();
            var query=ui.Require<TMP_InputField>("query");
            var tools=new WindowCoordinator(scope.Token);
            scope.Add(tools.Dispose);
            await tools.ShowPageAsync(_=>Task.CompletedTask);
            ArenaDraftRosterFilter filters=null;
            var actionRect=(RectTransform)toggle.transform;
            var nativeLayout=view.Root.GetComponent<TowerNativeLayout>();
            if(nativeLayout)nativeLayout.BeginFormation();
            var playerLabels=new[]{"playerRank","playerName","playerTier"}.Select(key=>ui.Require<GameText>(key).rectTransform).ToArray();
            var labelPositions=playerLabels.Select(label=>label.anchoredPosition).ToArray();
            scope.Add(()=>{if(nativeLayout)nativeLayout.PlacePlayerLabels(0);else for(int i=0;i<playerLabels.Length;i++)if(playerLabels[i])playerLabels[i].anchoredPosition=labelPositions[i];});
            int focused=0,firstSlot=-1;
            bool adding=false;
            var renameDialog=ui.Require<GameObject>("renameDialog");
            var frontLight = new ArenaDraftPortrait[4];
            var backLight = new ArenaDraftPortrait[4];
            var particleTextures = draftArt ? draftArt.ParticleTextures.ToDictionary(t=>SourceAssetKey.Of(t)) : new Dictionary<string,Texture2D>();
            if (draftArt && draftArt.FormationStar) particleTextures[SourceAssetKey.Of(draftArt.FormationStar)] = draftArt.FormationStar;
            var seats=new RectTransform[4];
            var origin=new Vector2[4];
            var displacement=new Vector2[4];
            var moveStarted=new float[4];
            for(int i=0;i<4;i++)
            {
                // At 1080 design height, 640 source units span the 268-unit floor plate.
                var area = new Vector2(2560f,2560f);
                frontLight[i] = new ArenaDraftPortrait(ui.Require<RawImage>("positionFront"+i),nativeEffectSize:area,formationLight:true);
                backLight[i] = new ArenaDraftPortrait(ui.Require<RawImage>("positionBack"+i),nativeEffectSize:area,formationLight:true);
                seats[i]=ui.Require<RectTransform>("seat"+i);
                origin[i]=seats[i].anchoredPosition;
            }
            int lastFrame = -1;
            void AnimateSeats()
            {
                if (Time.frameCount == lastFrame) return;
                lastFrame = Time.frameCount;
                for(int i=0;i<4;i++)
                {
                    float t=Mathf.Clamp01((Time.unscaledTime-moveStarted[i])/.36f);
                    seats[i].anchoredPosition=origin[i]+displacement[i]*(1-Mathf.SmoothStep(0,1,t));
                    backLight[i].Tick(Time.unscaledDeltaTime);
                    frontLight[i].Tick(Time.unscaledDeltaTime);
                }
            }
            void PlayPosition(int slot,bool selectedSlot)
            {
                if (!draftArt) return;
                var back=draftArt.FormationBack;
                var front=draftArt.FormationFront;
                string clip=selectedSlot?"intro":"set";
                string loop=selectedSlot?"loop":null;
                backLight[slot].PlayOneShot(back.MakeSource(),clip,loopAfter:loop);
                frontLight[slot].PlayOneShot(front.MakeSource(),clip,loopAfter:loop);
                if (selectedSlot)
                {
                    foreach(string bone in new[]{"pati1","pati2"})
                        backLight[slot].AddParticleTrack(back.Particles,particleTextures,.5f,0,2,bone);
                }
                else frontLight[slot].AddParticleTrack(front.Particles,particleTextures,0,0,3);
            }
            Canvas.willRenderCanvases+=AnimateSeats;
            scope.Add(()=>{
                Canvas.willRenderCanvases-=AnimateSeats;
                for(int i=0;i<4;i++)
                {
                    if(seats[i])seats[i].anchoredPosition=origin[i];
                    frontLight[i].Dispose();
                    backLight[i].Dispose();
                }
                if(renameDialog)renameDialog.SetActive(false);
            });
            FocusedRosterScroll focus=null;
            filters=new ArenaDraftRosterFilter(ui.Require<BindingMap>("filters"),ui.Require<GameButton>("sort"),
                ui.Require<GameText>("order"),locale,tools,()=>Filter(query.text),formation:true,toolbarPower:ui.Require<Image>("orderPowerIcon"));
            focus=FocusedRosterScroll.Bind(roster,scope,null,index=>{focused=index;UpdateCards();});
            string Name(TowerHeroDto h)=>h.displayName??heroName?.Invoke(h.heroId)??(art.TryGetValue(h.heroId,out var a)?a.Name:h.heroId);
            string Title(TowerSquadDto squad)=>string.IsNullOrWhiteSpace(squad.name)?Format("tower.default_squad",squad.number):squad.name;
            bool SameHero(string id,TowerHeroDto hero)=>!string.IsNullOrEmpty(id) &&
                owned.TryGetValue(id,out var member) && member.heroId==hero.heroId;
            bool HasDuplicates()
            {
                var definitions=new HashSet<string>(StringComparer.Ordinal);
                return selected.heroInstanceIds.Any(id=>!string.IsNullOrEmpty(id) &&
                    owned.TryGetValue(id,out var hero) && !definitions.Add(hero.heroId));
            }
            void PlaceHero(TowerHeroDto hero,int slot)
            {
                // Copies keep their own growth/loadout, but occupy only one place for this definition.
                for(int i=0;i<selected.heroInstanceIds.Length;i++)
                    if(SameHero(selected.heroInstanceIds[i],hero))
                    {selected.heroInstanceIds[i]="";ClearPositionLight(i);}
                selected.heroInstanceIds[slot]=hero.instanceId;
                PlayPosition(slot,false);
            }

            async Task<bool> Save()
            {
                try {await writes.Flush(); return !scope.Token.IsCancellationRequested;}
                catch(OperationCanceledException) when(scope.Token.IsCancellationRequested){return false;}
                catch(Exception) when(!scope.Token.IsCancellationRequested)
                {feedback.text=locale.Resolve(HasDuplicates()?"tower.duplicate_hero":"tower.save_retry"); return false;}
            }
            void Apply()
            {
                showTeam(selected.heroInstanceIds);
                bool duplicates=HasDuplicates();
                string duplicateMessage=locale.Resolve("tower.duplicate_hero");
                if(duplicates)feedback.text=duplicateMessage;
                else if(feedback.text==duplicateMessage)feedback.text="";
                launch.interactable=!adding && !duplicates && selected.heroInstanceIds.Any(id=>!string.IsNullOrEmpty(id)) && pageData.flags>=1;
                UpdateCards();
                foreach(var entry in rows)
                {
                    entry.Value.Require<Image>("selection").enabled=entry.Key==selected.number;
                    var label=entry.Value.Require<GameText>("name");
                    label.text=Title(squads[entry.Key]);
                    label.color=entry.Key==selected.number?Color.white:new Color32(184,198,207,255);
                }
            }
            void StageChanges()
            {
                feedback.text="";
                writes.Stage(selected);
                Apply();
                _=Save();
            }
            void ClearPositionLight(int slot)
            {
                frontLight[slot].Clear();
                backLight[slot].Clear();
            }
            void ClearSelection(bool changingSquad=false)
            {
                for(int i=0;i<4;i++)
                {
                    if(changingSquad || i==firstSlot)ClearPositionLight(i);
                    if(changingSquad){displacement[i]=Vector2.zero;seats[i].anchoredPosition=origin[i];}
                    ui.Require<Image>("floor"+i).color=new Color32(54,159,235,255);
                    ui.Require<GameObject>("commands"+i).SetActive(false);
                }
                firstSlot=-1;
            }
            void PickSquad(int number)
            {
                if(adding || selected.number==number)return;
                renameDialog.SetActive(false);
                closeRename=null;
                selected=squads[number];
                ClearSelection(true); writes.Select(number); Apply(); BringSquadIntoView(); _=Save();
            }
            void EnsureSquadRows()
            {
                foreach(var squad in squads.Values.OrderBy(s=>s.number))
                {
                    if(rows.ContainsKey(squad.number))continue;
                    var row=Clone(ui.Require<GameObject>("squadRow"),list.content,scope);
                    int n=squad.number;
                    row.Require<GameButton>("choose").Bind(scope,_=>{PickSquad(n);return Task.CompletedTask;});
                    rows.Add(n,row);
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(list.content);
            }
            void PositionPen()
            {
                if(!rows.TryGetValue(selected.number,out var row))return;
                var rect=(RectTransform)row.transform;
                var center=rect.TransformPoint(rect.rect.center);
                bool onScreen=list.viewport.rect.Contains(list.viewport.InverseTransformPoint(center));
                penGroup.alpha=onScreen?1f:0f;penGroup.blocksRaycasts=onScreen;
                var penRect=(RectTransform)pen.transform;
                var edge=rect.TransformPoint(new Vector3(rect.rect.xMax,rect.rect.center.y));
                var local=penRect.parent.InverseTransformPoint(edge);
                penRect.localPosition=new Vector3(local.x+penRect.rect.width*.68f,local.y,0);
                // On the last visible squads the outward quill and the player's footer share the same height.
                var rank=playerLabels[0];var tier=playerLabels[2];
                var footer=rank.parent;
                float penRight=footer.InverseTransformPoint(penRect.TransformPoint(new Vector3(penRect.rect.xMax,0))).x;
                float penTop=footer.InverseTransformPoint(penRect.TransformPoint(new Vector3(0,penRect.rect.yMax))).y;
                float penBottom=footer.InverseTransformPoint(penRect.TransformPoint(new Vector3(0,penRect.rect.yMin))).y;
                float labelLeft=nativeLayout?nativeLayout.PlayerLabelBaseLeft:rank.localPosition.x+rank.rect.xMin+labelPositions[0].x-rank.anchoredPosition.x;
                bool besideLabels=onScreen && penTop>=tier.localPosition.y+tier.rect.yMin && penBottom<=rank.localPosition.y+rank.rect.yMax;
                float inset=besideLabels?Mathf.Max(0,penRight+10-labelLeft):0;
                if(nativeLayout)nativeLayout.PlacePlayerLabels(inset);else for(int i=0;i<playerLabels.Length;i++)playerLabels[i].anchoredPosition=labelPositions[i]+Vector2.right*inset;
            }
            void BringSquadIntoView()
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(list.content);
                var row=(RectTransform)rows[selected.number].transform;
                var point=list.viewport.InverseTransformPoint(row.TransformPoint(row.rect.center));
                var bounds=list.viewport.rect;
                float half=row.rect.height*.5f;
                float correction=point.y<bounds.yMin+half?bounds.yMin+half-point.y:
                    point.y>bounds.yMax-half?bounds.yMax-half-point.y:0;
                var offset=list.content.anchoredPosition;
                list.content.anchoredPosition=new Vector2(offset.x,Mathf.Clamp(offset.y+correction,0f,
                    Mathf.Max(0,list.content.rect.height-bounds.height)));
                PositionPen();
            }
            void ToggleHero()
            {
                if(adding || focused<0 || focused>=visible.Length)return;
                var hero=visible[focused];var id=hero.instanceId;var slots=selected.heroInstanceIds;
                int at=Array.IndexOf(slots,id);
                ClearSelection();
                if(at>=0)
                {
                    slots[at]="";
                    ClearPositionLight(at);
                }
                else
                {
                    int empty=Array.FindIndex(slots,slot=>SameHero(slot,hero));
                    if(empty<0)empty=Array.FindIndex(slots,string.IsNullOrEmpty);
                    if(empty<0){feedback.text=locale.Resolve("tower.squad_full");return;}
                    PlaceHero(hero,empty);
                }
                StageChanges();
            }
            void PickPosition(int i)
            {
                if(adding)return;
                var slots=selected.heroInstanceIds;
                if(firstSlot<0)
                {
                    if(string.IsNullOrEmpty(slots[i]))
                    {
                        if(focused<0 || focused>=visible.Length)return;
                        PlaceHero(visible[focused],i);StageChanges();return;
                    }
                    firstSlot=i;PlayPosition(i,true);
                    for(int j=0;j<4;j++)
                    {
                        ui.Require<GameObject>("commands"+j).SetActive(true);
                        ui.Require<GameButton>("change"+j).gameObject.SetActive(j!=i);
                        ui.Require<GameButton>("remove"+j).gameObject.SetActive(j==i);
                        ui.Require<GameButton>("inspectAlly"+j).gameObject.SetActive(j==i && ShowHero!=null);
                        BindPositionActions(j);
                    }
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
                ui.Require<GameButton>("change"+index).Bind(scope,_=>{PickPosition(index);return Task.CompletedTask;});
                ui.Require<GameButton>("remove"+index).Bind(scope,_=>{
                    if(!adding && firstSlot==index){selected.heroInstanceIds[index]="";ClearSelection();StageChanges();}
                    return Task.CompletedTask;
                });
                ui.Require<GameButton>("inspectAlly"+index).Bind(scope,async _=>{
                    var hero=heroes.FirstOrDefault(h=>h.instanceId==selected.heroInstanceIds[index]);
                    if(hero!=null && ShowHero!=null)await ShowHero(hero.heroId,hero.level,hero.stars,hero.awakenings,scope.Token);
                });
            }
            for(int i=0;i<4;i++)
            {
                int index=i;
                ui.Require<GameButton>("position"+i).Bind(scope,_=>{PickPosition(index);return Task.CompletedTask;});
            }
            toggle.Bind(scope,_=>{ToggleHero();return Task.CompletedTask;});
            pen.Bind(scope,ignored=>
            {
                if(adding)return Task.CompletedTask;
                renameDialog.SetActive(true);
                if(FadePanel!=null)_=FadePanel(renameDialog,true);
                rename.SetTextWithoutNotify("");
                ui.Require<GameText>("renameRules").text=locale.Resolve("tower.rename_rules");
                closeRename=CloseRename;
                ui.Require<GameButton>("renameCancel").Bind(scope,_=>CloseRename());
                ui.Require<GameButton>("renameConfirm").Bind(scope,ConfirmRename);
                return Task.CompletedTask;
            });
            async Task CloseRename()
            {
                if(FadePanel!=null && !await FadePanel(renameDialog,false))return;
                if(scope.Token.IsCancellationRequested)return;
                renameDialog.SetActive(false);
                closeRename=null;
            }
            async Task ConfirmRename(CancellationToken token)
            {
                string entered=rename.text.Trim();
                int limit=entered.All(c=>c<=127)?16:14;
                int length=entered.Length-entered.Count(char.IsLowSurrogate);
                if(entered.Length==0 || length>limit ||
                    entered.Any(c=>char.IsControl(c) || c=='<' || c=='>'))
                {ui.Require<GameText>("renameRules").text=locale.Resolve("tower.invalid_squad_name");return;}
                if(entered!=Title(selected))
                {
                    selected.name=entered;
                    writes.Stage(selected);
                    Apply();
                }
                if(!await Save())return;
                await CloseRename();
            }
            ui.Require<GameButton>("addSquad").Bind(scope,async _=>
            {
                if(adding)return;adding=true;Apply();
                try
                {
                    if(!await Save())return;
                    var expanded=await addSquad(scope.Token);
                    scope.Token.ThrowIfCancellationRequested();
                    squads=expanded.squads.ToDictionary(s=>s.number);selected=squads[expanded.selectedSquad];
                    ClearSelection(true);EnsureSquadRows();BringSquadIntoView();
                }
                catch(OperationCanceledException) when(scope.Token.IsCancellationRequested){}
                catch(Exception) when(!scope.Token.IsCancellationRequested){feedback.text=locale.Resolve("arena.error.request_failed");}
                finally {adding=false;if(!scope.Token.IsCancellationRequested)Apply();}
            });
            launch.interactable=true;
            launch.Bind(scope,async _=>
            {
                if(adding || HasDuplicates()){Apply();return;}
                adding=true;
                var slots=(string[])selected.heroInstanceIds.Clone();
                try
                {
                    if(await Save())await Begin(stage,slots);
                }
                finally {adding=false;if(!scope.Token.IsCancellationRequested)Apply();}
            });
            ui.Require<GameButton>("back").BindBack(scope,async ()=>
            {if(!adding && await Save())windows.CloseOverlay(TeamWindow);});
            foreach(string action in new[]{"bag","more","notifications","help"})
                ui.Require<GameButton>(action).Bind(scope,async _=>{if(!adding && await Save())headerAction?.Invoke(action);});

            void UpdateCards()
            {
                var height=((RectTransform)ui.transform).rect.height;
                float step=focus.LayoutCards(visible.Length,height,filters.Compact);
                if(step<=0)return;
                int nearest=focus.Nearest;
                var count=Mathf.Min(visible.Length,Mathf.CeilToInt(roster.viewport.rect.height/step)+6);
                int start=Mathf.Clamp(nearest-3,0,Mathf.Max(0,visible.Length-count));
                while(cards.Count<count)
                {
                    var row=Clone(ui.Require<GameObject>("row"),roster.content,scope);
                    int poolIndex=cards.Count;
                    var card=new HeroRosterCard(row);cards.Add(card);assigned.Add(null);
                    var face = row.Require<Image>("portrait");
                    cardArt.Add(new CharacterArtBinding<Sprite>(scope, sprite =>
                    {
                        if (!face) return;
                        face.sprite = sprite;
                        face.enabled = sprite;
                        HeroRosterCard.FitPortrait(face);
                    }, Debug.LogException));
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
                for(int i=0;i<cards.Count;i++)
                {
                    var card=cards[i];
                    card.Root.SetActive(i<count);
                    if(i>=count){assigned[i]=null;cardArt[i].Clear();continue;}
                    int index=start+i;
                    var hero=visible[index];
                    if(assigned[i]!=hero)
                    {
                        assigned[i]=hero;
                        art.TryGetValue(hero.heroId,out var a);
                        card.DisplayPower(Name(hero),card.Root.GetComponent<BindingMap>().Require<Image>("portrait").sprite,a?.ClassIcon,a?.ElementIcon,hero.stars,hero.combatPower);
                        HeroGradeStars.ShowRoster(card.Root.GetComponent<BindingMap>(),hero.stars,hero.awakenings);
                    }
                    _ = ArenaArt.BindPortrait(cardArt[i], characterArt, hero.heroId, card: true);
                    FocusedRosterPresentation.Place(focus,card.Rect,index,step);
                    card.Mark(index==nearest,Array.IndexOf(selected.heroInstanceIds,hero.instanceId)>=0);
                }
                FocusedRosterScroll.RaiseNearest(count,nearest-start,i=>cards[i].Rect.SetAsLastSibling());
                focused=nearest;
                toggle.interactable=count>0 && !adding;
                toggleArt.enabled=count>0;
                if(count==0)return;
                var active=cards[nearest-start].Rect;
                Vector3 edge=active.TransformPoint(new Vector3(active.rect.xMin+active.rect.width*.095f,active.rect.center.y));
                var local=actionRect.parent.InverseTransformPoint(edge);
                actionRect.localPosition=new Vector3(local.x-actionRect.rect.width*.36f,local.y,0);
                bool inTeam=Array.IndexOf(selected.heroInstanceIds,visible[nearest].instanceId)>=0;
                toggleArt.sprite=ui.Require<Image>(inTeam?"removeIcon":"addIcon").sprite;
            }
            void Filter(string term)
            {
                var q=term.Trim();
                visible=filters.OrderOwned(heroes.Where(h=>Name(h).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0
                    && filters.Matches(art.TryGetValue(h.heroId,out var definition)?definition:null,h.level,h.stars))).ToArray();
                ui.Require<GameText>("searchCaption").text=q.Length==0?locale.Resolve("arena.search"):q;
                focus.LayoutCards(visible.Length,((RectTransform)ui.transform).rect.height,filters.Compact);
                focus.Focus(0);focused=visible.Length>0?0:-1;UpdateCards();
            }
            filters.Bind(scope);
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
            Canvas.ForceUpdateCanvases();EnsureSquadRows();Filter("");ClearSelection();Apply();BringSquadIntoView();
        }

        // Keep the newest unsaved snapshot per squad. A failed response leaves it queued for retry.
        private sealed class SquadWrites
        {
            private readonly CancellationToken token;
            private readonly Func<TowerSquadDto,CancellationToken,Task> save;
            private readonly Func<int,CancellationToken,Task> select;
            private readonly Dictionary<int,TowerSquadDto> pending=new Dictionary<int,TowerSquadDto>();
            private int selected;
            private Task writing=Task.CompletedTask;
            public SquadWrites(CancellationToken token,Func<TowerSquadDto,CancellationToken,Task> save,Func<int,CancellationToken,Task> select)
            {this.token=token;this.save=save;this.select=select;}
            public void Select(int value)=>selected=value;
            public void Stage(TowerSquadDto row)=>pending[row.number]=new TowerSquadDto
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
