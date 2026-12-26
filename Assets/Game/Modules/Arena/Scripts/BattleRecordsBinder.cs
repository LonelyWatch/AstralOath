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
        private readonly BattleRecords view;
        private readonly BattleRecordApi api;
        private readonly ILocaleService locale;
        private readonly Func<string,Sprite> portrait;
        private readonly CharacterUiArt characterArt;
        private readonly Func<JObject,BindingScope,Task> showStatistics;
        private readonly Func<Task> back;
        private readonly Func<JObject,string,CancellationToken,Task> play;
        private readonly Func<string,bool> canLoadArchive;
        private readonly GameToastBinder expiredToast;
        private readonly List<string> cursors=new List<string>{null};
        private BindingScope owner,rows;
        private CancellationTokenSource request,replayRequest;
        private UIPanelBase.Panels panels;
        private bool all,busy,loadingReplay;
        private int page;
        private string next;
        private JObject selected;
        public BattleRecordsBinder(BattleRecords view,BattleRecordApi api,ILocaleService locale,
            Func<string,Sprite> portrait,Func<JObject,BindingScope,Task> showStatistics,Func<Task> back,
            Func<JObject,string,CancellationToken,Task> play,Func<string,bool> canLoadArchive,CharacterUiArt characterArt=null,ArenaDraftArt draftArt=null,GameToastBinder expiredToast=null)
        {this.draftArt=draftArt;this.characterArt=characterArt;this.view=view;this.api=api;this.locale=locale;this.portrait=portrait;this.showStatistics=showStatistics;this.back=back;this.play=play;this.canLoadArchive=canLoadArchive;this.expiredToast=expiredToast;}

        public async Task OpenAsync(BindingScope scope)
        {
            owner=scope;panels=new UIPanelBase.Panels(scope.Token);
            if (expiredToast != null) scope.Add(expiredToast.Hide);
            scope.Add(()=>{request?.Cancel();request?.Dispose();request=null;replayRequest?.Cancel();detailScope?.Dispose();detailScope=null;rows?.Dispose();rows=null;selected=null;owner=null;if(view.Root)view.Hide();});
            var m=view.Map;view.Show();m.Require<GameObject>("row").SetActive(false);m.Require<GameObject>("detail").SetActive(false);
            Text("title",L("record.title"));Text("mineLabel",L("record.mine"));Text("allLabel",L("record.all"));
            Text("previousLabel",L("record.previous"));Text("nextLabel",L("record.next"));Text("detailReplayLabel",L("record.replay"));
            m.Require<GameButton>("back").BindBack(scope,()=>panels.IsOpen(m.Require<GameObject>("detail"))?CloseDetail():back());
            m.Require<GameButton>("mine").Bind(scope,_=>ChangeScope(false),()=>!busy);m.Require<GameButton>("all").Bind(scope,_=>ChangeScope(true),()=>!busy);
            m.Require<GameButton>("previous").Bind(scope,_=>{if(!busy&&page>0){page--;return ReadPage();}return Task.CompletedTask;},()=>!busy&&page>0);
            m.Require<GameButton>("next").Bind(scope,_=>{if(!busy&&next!=null){if(cursors.Count>page+1)cursors.RemoveRange(page+1,cursors.Count-page-1);cursors.Add(next);page++;return ReadPage();}return Task.CompletedTask;},()=>!busy&&next!=null);
            m.Require<GameButton>("detailClose").BindBack(scope,CloseDetail);
            await ReadPage();
        }
        private Task ChangeScope(bool value)
        {
            if(busy||all==value)return Task.CompletedTask;
            all=value;page=0;cursors.Clear();cursors.Add(null);return ReadPage();
        }
        private async Task ReadPage()
        {
            if(owner==null)return;
            request?.Cancel();request?.Dispose();var current=request=CancellationTokenSource.CreateLinkedTokenSource(owner.Token);
            SetBusy(true);Text("status","");
            try
            {
                var result=await DelayedLoadingHint.RunAsync(()=>api.ListAsync(all,cursors[page],current.Token),
                    ()=>Text("status",L("record.loading")),current.Token);current.Token.ThrowIfCancellationRequested();
                rows?.Dispose();rows=new BindingScope(owner.Token);
                var items=result["records"] as JArray??throw new InvalidOperationException();
                if(items.Count>20)throw new InvalidOperationException("Unbounded record page.");
                var records=items.OfType<JObject>().Where(Competitive).ToArray();
                CharacterThumbLease pageFaces = null;
                if (characterArt != null)
                {
                    var ids = records.SelectMany(record => new[] {
                        (string)record["ally"]?["avatarId"], (string)record["enemy"]?["avatarId"]
                    }).Where(id => !string.IsNullOrEmpty(id));
                    pageFaces = await characterArt.AcquireThumbnailsAsync(ids, rows);
                    current.Token.ThrowIfCancellationRequested();
                }
                var template=view.Map.Require<GameObject>("row");var parent=view.Map.Require<ScrollRect>("list").content;
                foreach(var record in records)
                {
                    var go=UnityEngine.Object.Instantiate(template,parent,false);go.name="RecordRow";go.SetActive(true);
                    rows.Add(()=>{if(go){go.SetActive(false);UnityEngine.Object.Destroy(go);}});
                    var map=go.GetComponent<BindingMap>();
                    Set(map,"number",Format("record.number",(string)record["number"]));
                    Set(map,"ally",(string)record["ally"]?["name"]);Set(map,"enemy",(string)record["enemy"]?["name"]);
                    Set(map,"outcome",OutcomeLabel(record));
                    int winner=(string)record["terminalReason"]=="abandoned"?0:(int)record["outcome"];
                    map.Require<GameObject>("allyWin").SetActive(winner==1);
                    map.Require<GameObject>("enemyWin").SetActive(winner==2);
                    Set(map,"allyWinText",L("record.winBadge"));
                    Set(map,"enemyWinText",L("record.winBadge"));
                    Set(map,"metadata",Format("record.summary",L((string)record["mode"]=="tower"?"record.tower":"record.arena"),
                        (int)record["turns"],Date(record["completedAt"])));
                    Set(map,"resultLabel",L("record.result"));Set(map,"replayLabel",L("record.replay"));
                    Face(map,"allyFace",(string)record["ally"]?["avatarId"], pageFaces);Face(map,"enemyFace",(string)record["enemy"]?["avatarId"], pageFaces);
                    map.Require<GameButton>("result").Bind(rows,token=>OpenResult((string)record["id"],false,token));
                    var replay=map.Require<GameButton>("replay");replay.interactable=(bool?)record["replayAvailable"]==true&&play!=null;
                    replay.Bind(rows,token=>OpenResult((string)record["id"],true,token));
                }
                next=result["nextCursor"]?.Type==JTokenType.Null?null:(string)result["nextCursor"];
                Text("status",records.Length==0?L("record.empty"):"");Text("page",Format("record.page",page+1));
                view.Map.Require<ScrollRect>("list").verticalNormalizedPosition=1;
            }
            catch(OperationCanceledException)when(current.IsCancellationRequested){}
            catch(Exception)when(!current.IsCancellationRequested){Text("status",L("record.error"));}
            finally{if(request==current&&!current.IsCancellationRequested)SetBusy(false);}
        }
        // detail 为 JObject 战报详情，返回 bool，只有当前版本允许加载磁带。
        private bool MatchesPresentation(JObject detail) =>
            canLoadArchive?.Invoke((string)detail?["presentation"]?["archiveId"]) == true;

        // 无参数，返回 void。复用战报页的通用底部提示，不改变列表位置或关闭详情。
        private void ShowExpired()
        {
            if (owner == null || owner.Token.IsCancellationRequested) return;
            string text = L("record.replay.archiveMismatch");
            if (expiredToast != null) expiredToast.Show(text, owner);
            else if (view.Map.Require<GameObject>("detail").activeSelf) ReplayStatus(text);
            else Text("status", text);
        }

        // id 为 string 战报编号，start 为 bool 是否直接播放，token 为 CancellationToken。
        // 返回 Task，完成时已展示详情、启动回放或提示过期。
        private async Task OpenResult(string id,bool start,CancellationToken token)
        {
            if(busy)return;SetBusy(true);Text("status","");
            try
            {
                var detail=await DelayedLoadingHint.RunAsync(()=>api.DetailAsync(id,token),
                    ()=>Text("status",L("record.loading")),token);token.ThrowIfCancellationRequested();
                if(!Competitive(detail?["record"])) throw new InvalidOperationException("Unexpected battle record mode.");
                if (start && ReplayAvailable(detail) && !MatchesPresentation(detail))
                {
                    Text("status", "");
                    ShowExpired();
                    return;
                }
                selected=detail;
                await DelayedLoadingHint.RunAsync(()=>BindTeams(detail,token),
                    ()=>Text("status",L("record.loading")),token);
                token.ThrowIfCancellationRequested();
                bool available=ReplayAvailable(detail);
                var playButton = view.Map.Require<GameButton>("detailReplay");
                playButton.interactable=available;
                playButton.Bind(detailScope,ct=>Play(selected,ct),()=>ReplayAvailable(selected));
                ReplayStatus(available ? L("record.replay.timing") : L("record.replay.unavailable"));
                await panels.SetVisibleAsync(view.Map.Require<GameObject>("detail"),true);Text("status","");
                if(start&&available)await Play(detail,token);
            }
            catch(OperationCanceledException)when(token.IsCancellationRequested){}
            catch(Exception)when(!token.IsCancellationRequested){Text("status",L("record.error"));}
            finally{if(owner!=null&&!token.IsCancellationRequested)SetBusy(false);}
        }
        // detail 为 JObject 详情，token 为 CancellationToken。返回 Task，仅在身份相符时读取磁带并启动回放。
        private async Task Play(JObject detail,CancellationToken token)
        {
            if(owner==null||!ReplayAvailable(detail)||loadingReplay)return;
            token.ThrowIfCancellationRequested();
            if (!MatchesPresentation(detail)) { ShowExpired(); return; }
            using var preparation=CancellationTokenSource.CreateLinkedTokenSource(token,owner.Token);
            replayRequest=preparation;
            var preparing=preparation.Token;
            loadingReplay=true;SetBusy(true);view.Map.Require<GameButton>("detailReplay").interactable=false;
            try
            {
                await DelayedLoadingHint.RunAsync(async()=>
                {
                    var tape=await api.TapeAsync((string)detail["record"]["id"],preparing);preparing.ThrowIfCancellationRequested();
                    await play(detail,tape,preparing);
                },()=>ReplayStatus(L("record.replay.preparing")),preparing);
                if(owner!=null&&!preparing.IsCancellationRequested)ReplayStatus(L("record.replay.timing"));
            }
            catch(OperationCanceledException)when(preparing.IsCancellationRequested){}
            catch(Exception error)when(!preparing.IsCancellationRequested)
            {
                if (error.Message == "record.replay.archiveMismatch")
                {
                    ReplayStatus("");
                    ShowExpired();
                }
                else ReplayStatus(L("record.error"));
            }
            finally
            {
                if(replayRequest==preparation)replayRequest=null;
                loadingReplay=false;
                if(owner!=null&&!owner.Token.IsCancellationRequested){SetBusy(false);view.Map.Require<GameButton>("detailReplay").interactable=ReplayAvailable(selected);}
            }
        }
        private async Task CloseDetail()
        {
            replayRequest?.Cancel();
            statisticsScope?.Dispose();
            var scope=detailScope;
            await panels.SetVisibleAsync(view.Map.Require<GameObject>("detail"),false);
            if (scope==detailScope)
            {
                scope?.Dispose();
                detailScope=null;
            }
        }
        private static bool Competitive(JToken record) => (string)record?["mode"] is "arena" or "tower";

        private bool ReplayAvailable(JObject detail)
        {
            string archive=(string)detail?["presentation"]?["archiveId"];
            return play!=null&&Competitive(detail?["record"])&&(bool?)detail?["record"]?["replayAvailable"]==true&&archive?.Length==32&&
                archive.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
        }
        private void SetBusy(bool value)
        {
            busy=value;var m=view.Map;
            m.Require<GameButton>("mine").interactable=!value;m.Require<GameButton>("all").interactable=!value;
            m.Require<GameButton>("previous").interactable=!value&&page>0;m.Require<GameButton>("next").interactable=!value&&next!=null;
            m.Require<GameObject>("mineSelected").SetActive(!all);m.Require<GameObject>("allSelected").SetActive(all);
        }
        private void Text(string key,string text)=>Set(view.Map,key,text);
        private static void Set(BindingMap map,string key,string text){var t=map.Require<GameText>(key);t.richText=false;t.text=text??"";}
        private void Face(BindingMap map, string key, string id, CharacterThumbLease faces)
        {
            var image = map.Require<Image>(key);
            image.sprite = faces == null ? portrait?.Invoke(id) : faces.Get(id);
            image.enabled = image.sprite;
            void ClearFace()
            {
                if (!image) return;
                image.sprite = null;
                image.enabled = false;
            }
            if (faces != null) faces.BeforeRelease(ClearFace);
            else rows.Add(ClearFace);
        }
        private string L(string key)=>locale.Resolve(key);
        private string Format(string key,params object[] args)=>string.Format(CultureInfo.InvariantCulture,L(key),args);
        private string OutcomeLabel(JToken record)=>(string)record["terminalReason"]=="abandoned"?
            L("record.abandoned"):(int)record["outcome"] is 1 or 2 ? string.Empty : L("record.draw");
        private static string Date(JToken value)=>DateTimeOffset.TryParse((string)value,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var time)?time.ToLocalTime().ToString("MM-dd HH:mm",CultureInfo.InvariantCulture):"";
    }
}
