using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    public sealed partial class BattleRecordsBinder
    {
        private BindingScope detailScope, statisticsScope;
        private readonly ArenaDraftArt draftArt;
        private BindingMap Lineup => view.Map.Require<BindingMap>("lineup");

        // 展开战绩统计，result 为 JObject 结算，detail 为 BindingScope 详情作用域。返回 Task 等待统计绑定完成。
        private async Task OpenStatistics(JObject result, BindingScope detail)
        {
            if (loadingReplay || showStatistics==null || detail.Token.IsCancellationRequested) return;
            statisticsScope?.Dispose();
            var opening=statisticsScope=new BindingScope(detail.Token);
            opening.Add(detail.Add(opening.Dispose));
            opening.Add(()=>{if(statisticsScope==opening)statisticsScope=null;});
            var replay=view.Map.Require<GameButton>("detailReplay");
            var previous=view.Map.Require<GameText>("detailStatus").text;
            replay.interactable=false;
            try
            {
                await showStatistics(result,opening);
                opening.Token.ThrowIfCancellationRequested();
                if(!opening.Token.IsCancellationRequested)ReplayStatus(previous);
            }
            catch(OperationCanceledException) when(opening.Token.IsCancellationRequested){}
            catch(Exception error)
            {
                if(!opening.Token.IsCancellationRequested)
                {
                    Debug.LogWarning("Battle statistics: "+error.GetType().Name);
                    ReplayStatus(L("record.error"));
                    opening.Dispose();
                }
            }
            finally
            {
                if(detailScope==detail&&!detail.Token.IsCancellationRequested&&replay)
                    replay.interactable=ReplayAvailable(selected);
            }
        }

        private void ReplayStatus(string message)
        {
            var label = view.Map.Require<GameText>("detailStatus");
            Text("detailStatus",message);
            bool showSummary = string.IsNullOrEmpty(message) || message == L("record.replay.timing");
            label.gameObject.SetActive(!showSummary);
            Lineup.Require<GameText>("summary").gameObject.SetActive(showSummary);
            Lineup.Require<GameText>("time").gameObject.SetActive(showSummary);
        }

        private async Task BindTeams(JObject detail, CancellationToken token)
        {
            detailScope?.Dispose();
            var scope=detailScope=new BindingScope(owner.Token);
            var map=Lineup;
            var record=detail["record"];
            Text("detailTitle",L("record.info"));
            Set(map,"closeHint",L("record.dismiss"));
            Set(map,"statsLabel",L("record.stats"));
            map.Require<GameObject>("teams").SetActive(true);
            view.Map.Require<GameText>("detailAlly").gameObject.SetActive(false);
            view.Map.Require<GameText>("detailEnemy").gameObject.SetActive(false);
            var stats=map.Require<GameButton>("stats");
            stats.gameObject.SetActive(true);
            stats.interactable=showStatistics!=null;
            stats.Bind(scope,_=>OpenStatistics((JObject)detail["result"],scope));
            view.Root.GetComponent<RecordsLayout>().SetLayoutHorizontal();
            try
            {
                var avatars=new List<string>();
                var prebans=new List<string>();
                var groups = new [] {RecordLineup.Prebans(detail,0),RecordLineup.Prebans(detail,1)};
                var mode = L((string)record["mode"]=="tower" ? "record.tower" : "record.arena");
                var slots=new List<(BindingMap card, RecordSlot slot)>();
                for(int side=0;side<2;side++)
                {
                    var player=record[side==0?"ally":"enemy"];
                    avatars.Add((string)player?["avatarId"]);
                    Set(map,"player"+side,(string)player?["name"]);
                    Set(map,"first"+side,L("record.first"));
                    Set(map,"mode"+side,mode);
                    bool first = RecordLineup.FirstPick(detail)==side;
                    map.Require<GameObject>("firstBadge"+side).SetActive(first);
                    map.Require<GameText>("first"+side).gameObject.SetActive(first);
                    prebans.AddRange(groups[side]);
                    var lineup=RecordLineup.Read(detail,side);
                    for(int i=0;i<lineup.Length;i++)
                        slots.Add((map.Require<BindingMap>((side==0?"blue":"red")+i),lineup[i]));
                }
                Set(map,"outcome",OutcomeLabel(record));
                Set(map,"resultTitle",L("record.result"));
                Set(map,"matchNumber",Format("record.matchNumber",(string)record["number"]));
                Set(map,"summary",Format("record.matchTurns",(int?)record["turns"]??0));
                Set(map,"time",Date(record["completedAt"]));
                bool draw = (int?)record["outcome"] is not (1 or 2);
                map.Require<Image>("resultIcon").enabled = !draw;
                map.Require<Image>("drawIcon").enabled = draw;
                Set(map,"banLabel",L("record.prebans"));
                map.Require<Image>("divider").enabled = groups[0].Length>0 && groups[1].Length>0;
                var ids=slots.Select(p=>p.slot.HeroId).Where(Known).Distinct().ToArray();
                var portraits=new Dictionary<string,Sprite>();
                CharacterThumbLease thumbs=null;
                if(characterArt!=null)
                {
                    var faces=characterArt.AcquireThumbnailsAsync(avatars.Concat(prebans).Where(Known),scope);
                    var cards=ids.Select(id=>LoadCard(id)).ToList();
                    await Task.WhenAll(cards.Append(faces));
                    token.ThrowIfCancellationRequested();
                    scope.Token.ThrowIfCancellationRequested();
                    thumbs=await faces;
                }
                for(int side=0;side<2;side++) Face(map,"avatar"+side,avatars[side],thumbs);
                map.Require<GameObject>("prebans").SetActive(prebans.Count>0);
                for(int side=0;side<groups.Length;side++)
                {
                    var group = groups[side];
                    for(int i=0;i<3;i++)
                    {
                        var key = "preban"+(side*3+i);
                        var avatar = map.Require<Image>(key).GetComponentInParent<BindingMap>(true);
                        avatar.gameObject.SetActive(i<group.Length);
                        if(i<group.Length) Face(map,key,group[i],thumbs);
                    }
                }
                foreach(var (card,slot) in slots)
                {
                    Sprite sprite=null;
                    if(slot.HeroId!=null && !portraits.TryGetValue(slot.HeroId,out sprite) && characterArt==null)
                        sprite=portrait?.Invoke(slot.HeroId);
                    PaintSlot(card,slot,sprite);
                }

                bool Known(string id) => !string.IsNullOrEmpty(id) && (!draftArt || draftArt.Heroes.Any(h=>h.Id==id));
                async Task LoadCard(string id)
                {
                    var lease=await characterArt.AcquireSpriteAsync(id,CharacterSpriteUse.Card,scope);
                    scope.Token.ThrowIfCancellationRequested();
                    portraits.Add(id,lease.Value);
                    lease.BeforeRelease(()=>
                    {
                        foreach(var (card,slot) in slots)
                            if(card && slot.HeroId==id)
                            {
                                var face=card.Require<Image>("portrait");
                                face.sprite=null;
                                face.enabled=false;
                            }
                    });
                }
            }
            catch
            {
                scope.Dispose();
                if(detailScope==scope) detailScope=null;
                throw;
            }
        }

        private void PaintSlot(BindingMap card,RecordSlot slot,Sprite sprite)
        {
            var hero=draftArt ? draftArt.Heroes.FirstOrDefault(h=>h.Id==slot.HeroId) : null;
            var plate=card.Require<Image>("plate");
            bool occupied=slot.HeroId!=null;
            plate.overrideSprite=occupied?card.Require<Image>("filled").sprite:null;
            var tint=slot.Banned?new Color(.36f,.36f,.36f):Color.white;
            plate.color=occupied?tint:new Color32(146,146,146,255);
            card.Require<GameObject>("starRoot").GetComponent<CanvasGroup>().alpha=slot.Banned?.35f:1;
            card.Require<GameObject>("levelRoot").GetComponent<CanvasGroup>().alpha=slot.Banned?.35f:1;
            var face=SetImage("portrait",sprite);
            if(sprite)
            {
                var rect=face.rectTransform;
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,rect.rect.height*sprite.rect.width/sprite.rect.height);
            }
            SetImage("element",hero?.ElementIcon);
            SetImage("role",hero?.ClassIcon);
            card.Require<GameObject>("levelRoot").SetActive(slot.Level>0);
            Set(card,"levelValue",slot.Level.ToString(CultureInfo.InvariantCulture));
            card.Require<GameObject>("starRoot").SetActive(slot.Stars>0 && draftArt);
            if(slot.Stars>0 && draftArt)
                for(int i=0;i<6;i++) HeroGradeStars.Paint(card.Require<Image>("star"+i),i,slot.Stars,slot.Awakenings,draftArt.GradeGold,draftArt.GradeAwakened);
            var dim=card.Require<Image>("dim");
            dim.gameObject.SetActive(slot.Banned);
            dim.color=new Color(.08f,.04f,.05f,.74f);
            card.Require<Image>("mark").enabled=slot.Banned;

            Image SetImage(string key,Sprite icon)
            {
                var image=card.Require<Image>(key);
                image.color=tint;
                image.sprite=icon;
                image.enabled=icon;
                return image;
            }
        }
    }
}
