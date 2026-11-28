using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
        private void PaintFormationFooter(BindingMap ui,TowerStageDto stage)
        {
            void Set(string key,string value)=>ui.Require<GameText>(key).text=value;
            Set("playerRank",Format("tower.rank_format",pageData.playerRank));
            Set("playerName",pageData.playerName??"");
            Set("playerTier",locale.Resolve("tower.rank."+pageData.rankId));
            Set("opponentRank",Format("tower.rank_format",pageData.opponentRank));
            Set("title",locale.Resolve("tower.defense_team"));
            Set("enemyInfo",Format("tower.stage",stage.stage));
            Set("streak",Format("tower.streak",pageData.winStreak));
            Set("reward",stage.cleared?locale.Resolve("tower.cleared"):Format("tower.points",stage.reward));
            Set("flags",Format("tower.flags",pageData.flags));
            Set("flagCost",Format("tower.flag_cost",pageData.flags));
            Set("conquestPoints",pageData.conquestPoints.ToString("N0"));
            Set("gold",pageData.gold.ToString("N0")); Set("crystals",pageData.crystals.ToString("N0"));
            Set("feedback","");
        }

        private void BindFormation(BindingScope scope,BindingMap ui,TowerStageDto stage,TowerHeroDto[] heroes,
            TowerSquadsDto saved,Action<string[]> showTeam)
        {
            var writes=new SquadWrites(page.Token,saveSquad,selectSquad);
            var squads=saved.squads.ToDictionary(s=>s.number);
            var selected=squads[saved.selectedSquad];
            var list=ui.Require<ScrollRect>("squads");
            var rows=new Dictionary<int,BindingMap>();
            var roster=ui.Require<ScrollRect>("list");
            var visible=Array.Empty<TowerHeroDto>();
            var cards=new List<HeroRosterCard>();
            var assigned=new List<TowerHeroDto>();
            var rename=ui.Require<TMP_InputField>("renameInput");
            var feedback=ui.Require<GameText>("feedback");
            var launch=ui.Require<GameButton>("confirm");
            var toggle=ui.Require<GameButton>("rosterAction");
            var toggleArt=(Image)toggle.targetGraphic;
            var pen=ui.Require<GameButton>("rename");
            var penGroup=pen.GetComponent<CanvasGroup>();
            var query=ui.Require<TMP_InputField>("query");
            var order=ui.Require<GameText>("order");
            var swapImage=ui.Require<Image>("swapIcon");
            var actionRect=(RectTransform)toggle.transform;
            var playerLabels=new[]{"playerRank","playerName","playerTier"}.Select(key=>ui.Require<GameText>(key).rectTransform).ToArray();
            var labelPositions=playerLabels.Select(label=>label.anchoredPosition).ToArray();
            scope.Add(()=>{for(int i=0;i<playerLabels.Length;i++)if(playerLabels[i])playerLabels[i].anchoredPosition=labelPositions[i];});
            int focused=0,firstSlot=-1;
            bool moving=false,adding=false,descending=true,quick=false;
            FocusedRosterScroll focus=null;
            focus=FocusedRosterScroll.Bind(roster,scope,null,index=>{focused=index;UpdateCards();});
            string Name(TowerHeroDto h)=>h.displayName??heroName?.Invoke(h.heroId)??(art.TryGetValue(h.heroId,out var a)?a.Name:h.heroId);
            string Title(TowerSquadDto squad)=>string.IsNullOrWhiteSpace(squad.name)?Format("tower.default_squad",squad.number):squad.name;

            async Task<bool> Save()
            {
                try {await writes.Flush(); return !scope.Token.IsCancellationRequested;}
                catch(OperationCanceledException) when(scope.Token.IsCancellationRequested){return false;}
                catch(Exception) when(!scope.Token.IsCancellationRequested)
                {feedback.text=locale.Resolve("tower.save_retry"); return false;}
            }
            void Apply()
            {
                showTeam(selected.heroInstanceIds);
                launch.interactable=!adding && selected.heroInstanceIds.Any(id=>!string.IsNullOrEmpty(id)) && pageData.flags>=1;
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
            void MoveMode(bool value)
            {
                moving=value; firstSlot=-1;
                swapImage.color=value?new Color32(127,212,255,255):Color.white;
                feedback.text=value?locale.Resolve("tower.move_hint"):"";
                for(int i=0;i<4;i++)ui.Require<Image>("floor"+i).color=new Color32(54,159,235,255);
            }
            void PickSquad(int number)
            {
                if(adding || selected.number==number)return;
                rename.DeactivateInputField();rename.gameObject.SetActive(false);
                selected=squads[number];
                MoveMode(false); writes.Select(number); Apply(); BringSquadIntoView(); _=Save();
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
                float labelLeft=rank.localPosition.x+rank.rect.xMin+labelPositions[0].x-rank.anchoredPosition.x;
                bool besideLabels=onScreen && penTop>=tier.localPosition.y+tier.rect.yMin && penBottom<=rank.localPosition.y+rank.rect.yMax;
                float inset=besideLabels?Mathf.Max(0,penRight+10-labelLeft):0;
                for(int i=0;i<playerLabels.Length;i++)playerLabels[i].anchoredPosition=labelPositions[i]+Vector2.right*inset;
                if(rename.gameObject.activeSelf)
                    rename.transform.position=center;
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
                var id=visible[focused].instanceId;var slots=selected.heroInstanceIds;
                int at=Array.IndexOf(slots,id);
                if(at>=0)slots[at]="";
                else
                {
                    int empty=Array.FindIndex(slots,string.IsNullOrEmpty);
                    if(empty<0){feedback.text=locale.Resolve("tower.squad_full");return;}
                    slots[empty]=id;
                }
                MoveMode(false);StageChanges();
            }
            void PickPosition(int i)
            {
                if(adding)return;
                var slots=selected.heroInstanceIds;
                if(!moving)
                {
                    if(string.IsNullOrEmpty(slots[i]))
                    {
                        if(focused<0 || focused>=visible.Length)return;
                        string id=visible[focused].instanceId;
                        int prev=Array.IndexOf(slots,id);if(prev>=0)slots[prev]="";
                        slots[i]=id;StageChanges();return;
                    }
                    MoveMode(true);
                }
                if(firstSlot<0)
                {
                    firstSlot=i;ui.Require<Image>("floor"+i).color=Color.yellow;return;
                }
                if(firstSlot!=i)(slots[i],slots[firstSlot])=(slots[firstSlot],slots[i]);
                MoveMode(false);StageChanges();
            }
            for(int i=0;i<4;i++)
            {
                int index=i;ui.Require<GameButton>("position"+i).Bind(scope,_=>{PickPosition(index);return Task.CompletedTask;});
            }
            ui.Require<GameButton>("swap").Bind(scope,_=>{MoveMode(!moving);return Task.CompletedTask;});
            toggle.Bind(scope,_=>{ToggleHero();return Task.CompletedTask;});
            pen.Bind(scope,_=>
            {
                if(adding)return Task.CompletedTask;
                rename.gameObject.SetActive(true);PositionPen();
                rename.SetTextWithoutNotify(Title(selected));rename.Select();rename.ActivateInputField();
                return Task.CompletedTask;
            });
            UnityAction<string> endEdit=value=>
            {
                if(!rename.gameObject.activeSelf)return;
                rename.gameObject.SetActive(false);
                if(rename.wasCanceled || value.Trim()==Title(selected))return;
                string entered=value.Trim();
                if(string.IsNullOrEmpty(entered))return;
                if(entered.Any(c=>char.IsControl(c) || c=='<' || c=='>'))
                {feedback.text=locale.Resolve("tower.invalid_squad_name");return;}
                selected.name=entered;StageChanges();
            };
            rename.onEndEdit.AddListener(endEdit);
            scope.Add(()=>{if(rename){rename.onEndEdit.RemoveListener(endEdit);rename.gameObject.SetActive(false);}});
            ui.Require<GameButton>("addSquad").Bind(scope,async _=>
            {
                if(adding)return;adding=true;Apply();
                try
                {
                    if(!await Save())return;
                    var expanded=await addSquad(scope.Token);
                    scope.Token.ThrowIfCancellationRequested();
                    squads=expanded.squads.ToDictionary(s=>s.number);selected=squads[expanded.selectedSquad];
                    MoveMode(false);EnsureSquadRows();BringSquadIntoView();
                }
                catch(OperationCanceledException) when(scope.Token.IsCancellationRequested){}
                catch(Exception) when(!scope.Token.IsCancellationRequested){feedback.text=locale.Resolve("arena.error.request_failed");}
                finally {adding=false;if(!scope.Token.IsCancellationRequested)Apply();}
            });
            launch.interactable=true;
            launch.Bind(scope,async _=>
            {
                if(adding)return;
                adding=true;
                var slots=(string[])selected.heroInstanceIds.Clone();
                try
                {
                    if(await Save())await Begin(stage.stage,slots,quick);
                }
                finally {adding=false;if(!scope.Token.IsCancellationRequested)Apply();}
            });
            var quickButton=ui.Require<GameButton>("quick");
            quickButton.interactable=quickBattle!=null;
            void DrawMode()
            {
                ui.Require<Image>("quickSelected").enabled=quick;
                ui.Require<Image>("quickIcon").color=quick?new Color32(29,40,53,255):new Color32(161,172,186,255);
                ui.Require<GameText>("startLabel").text=locale.Resolve(quick?"tower.quick_start":"tower.start");
            }
            DrawMode();
            quickButton.Bind(scope,_=>{if(!adding){quick=!quick;DrawMode();}return Task.CompletedTask;});
            ui.Require<GameButton>("back").BindBack(scope,async ()=>
            {if(!adding && await Save())windows.CloseOverlay(TeamWindow);});
            foreach(string action in new[]{"bag","more","notifications","help"})
                ui.Require<GameButton>(action).Bind(scope,async _=>{if(!adding && await Save())headerAction?.Invoke(action);});

            void UpdateCards()
            {
                var height=((RectTransform)ui.transform).rect.height;
                float step=focus.LayoutCards(visible.Length,height);
                if(step<=0)return;
                int nearest=focus.Nearest;
                var count=Mathf.Min(visible.Length,Mathf.CeilToInt(roster.viewport.rect.height/step)+6);
                int start=Mathf.Clamp(nearest-3,0,Mathf.Max(0,visible.Length-count));
                while(cards.Count<count)
                {
                    var row=Clone(ui.Require<GameObject>("row"),roster.content,scope);
                    int poolIndex=cards.Count;
                    var card=new HeroRosterCard(row);cards.Add(card);assigned.Add(null);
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
                    if(i>=count){assigned[i]=null;continue;}
                    int index=start+i;
                    var hero=visible[index];
                    if(assigned[i]!=hero)
                    {
                        assigned[i]=hero;
                        art.TryGetValue(hero.heroId,out var a);
                        card.DisplayPower(Name(hero),a!=null && a.Card?a.Card:portrait(hero.heroId),a?.ClassIcon,a?.ElementIcon,hero.stars,hero.combatPower);
                    }
                    focus.PlaceCard(card.Rect,index);
                    card.Mark(index==nearest,Array.IndexOf(selected.heroInstanceIds,hero.instanceId)>=0);
                }
                FocusedRosterScroll.RaiseNearest(count,nearest-start,i=>cards[i].Rect.SetAsLastSibling());
                focused=nearest;
                toggle.interactable=count>0 && !adding;
                toggleArt.enabled=count>0;
                if(count==0)return;
                var active=cards[nearest-start].Rect;
                Vector3 edge=active.TransformPoint(new Vector3(active.rect.xMin+12f,active.rect.center.y));
                var local=actionRect.parent.InverseTransformPoint(edge);
                actionRect.localPosition=new Vector3(local.x-actionRect.rect.width*.34f,local.y,0);
                bool inTeam=Array.IndexOf(selected.heroInstanceIds,visible[nearest].instanceId)>=0;
                toggleArt.sprite=ui.Require<Image>(inTeam?"removeIcon":"addIcon").sprite;
            }
            void Filter(string term)
            {
                var q=term.Trim();
                var ordered=(descending?heroes.OrderByDescending(h=>h.combatPower):heroes.OrderBy(h=>h.combatPower)).ThenBy(h=>h.instanceId,StringComparer.Ordinal);
                visible=ordered.Where(h=>Name(h).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                focus.LayoutCards(visible.Length,((RectTransform)ui.transform).rect.height);
                focus.Focus(0);focused=visible.Length>0?0:-1;UpdateCards();
            }
            ui.Require<GameButton>("sort").Bind(scope,_=>
            {descending=!descending;order.text=locale.Resolve(descending?"tower.power_order":"tower.power_ascending");Filter(query.text);return Task.CompletedTask;});
            query.SetTextWithoutNotify("");order.text=locale.Resolve("tower.power_order");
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
            Canvas.ForceUpdateCanvases();EnsureSquadRows();Filter("");MoveMode(false);Apply();BringSquadIntoView();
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
