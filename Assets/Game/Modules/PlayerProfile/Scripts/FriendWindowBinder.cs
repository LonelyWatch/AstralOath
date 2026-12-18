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
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.PlayerProfile
{
    public sealed class FriendWindowBinder
    {
        private readonly FriendWindow view;
        private readonly FriendSession session;
        private readonly BindingScope owner;
        private readonly Func<string, CancellationToken, Task> profile;
        private readonly Func<string, BindingScope, Task<Sprite>> load;
        private readonly List<Slot> slots = new List<Slot>();
        private readonly CharacterArtBinding<Sprite> self;
        private readonly ScrollRect list;
        private readonly TMP_InputField query;
        private readonly CancellationToken token;
        private int tab, mode, sort, page;
        private readonly GameToastBinder toast;
        private bool ascending, busy, searched, failed;
        private Func<Task> retry;

        private sealed class Slot
        {
            public FriendRow data;
            public BindingMap map;
            public CharacterArtBinding<Sprite> avatar;
        }

        public FriendWindowBinder(FriendWindow view, FriendSession session, BindingScope owner,
            Func<string,CancellationToken,Task> profile, Func<string,BindingScope,Task<Sprite>> load)
        {
            this.view=view;
            this.session=session;
            this.owner=owner;
            this.profile=profile;
            this.load=load;
            token=owner.Token;
            list=view.At<ScrollRect>("list");
            query=view.At<TMP_InputField>("query");
            self=Portrait(view.At<Image>("avatar"));
            toast=new GameToastBinder(GameToast.ForInstance(view.At<GameObject>("messageChrome")));
            owner.Add(toast.Hide);
        }

        public Task OpenAsync(UIPanelBase.Panels panels, Action close, PlayerProfileData player,
            Func<CancellationToken,Task> account)
        {
            view.OpenScoped(panels,owner);
            owner.Add(() =>
            {
                session.Changed-=Render;
                foreach(var slot in slots)
                    if(slot.map) Object.Destroy(slot.map.gameObject);
                slots.Clear();
            });
            // Keep the account and list on the same scale while extending the
            // blue drawer to the right edge of a wide display.
            var board=view.At<RectTransform>("board");
            var paper=view.At<RectTransform>("tabBackground");
            var rail=view.At<RectTransform>("rail");
            var hint=view.At<CanvasGroup>("scrollHint");
            float visibleUntil=float.NegativeInfinity;
            void OnScroll(Vector2 position)
            {
                visibleUntil=Time.unscaledTime+.2f;
                hint.alpha=1;
            }
            list.onValueChanged.AddListener(OnScroll);
            owner.Add(()=> { if(list) list.onValueChanged.RemoveListener(OnScroll); });
            var root=(RectTransform)view.Root.transform;
            Vector2 lastSize=Vector2.zero;
            void Resize()
            {
                if(!root || token.IsCancellationRequested) return;
                if(hint.alpha>0)
                    hint.alpha=Mathf.Clamp01(1-(Time.unscaledTime-visibleUntil)/.18f);
                if(lastSize==root.rect.size) return;
                lastSize=root.rect.size;
                float scale=Mathf.Min(lastSize.x/1920f,lastSize.y/1080f);
                if(scale<=0) return;
                float room=Mathf.Max(0,lastSize.y/scale-1080);
                board.anchoredPosition=new Vector2(0,room*scale*.5f-(1-scale)*99);
                view.At<RectTransform>("choices").anchoredPosition=board.anchoredPosition;
                float extraHeight=room-(1-scale)*99/scale;
                float width=417+Mathf.Max(0,lastSize.x/scale-1920)*.5f;
                paper.sizeDelta=new Vector2(width+10,981+extraHeight);
                rail.sizeDelta=new Vector2(0,948+extraHeight);
                for(int i=0;i<4;i++)
                    ((RectTransform)view.At<GameButton>("tab"+i).transform)
                        .SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,width);
                ((RectTransform)list.transform.parent).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,981+extraHeight);
                var bottom=(RectTransform)view.At<GameButton>("selfProfile").transform.parent;
                bottom.anchoredPosition=new Vector2(bottom.anchoredPosition.x,-856.5f-extraHeight);
            }
            Resize();
            Canvas.willRenderCanvases+=Resize;
            owner.Add(()=>Canvas.willRenderCanvases-=Resize);
            session.Changed+=Render;
            ShowPlayer(player);
            Bind("back",close);
            BindAsync("account",()=>account(token));
            BindAsync("profile",()=>profile(null,token));
            BindAsync("selfProfile",()=>profile(null,token));
            for(int i=0;i<4;i++)
            {
                int index=i;
                Bind("tab"+i,()=>Select(index));
            }
            Bind("mode",()=>Dropdown("mode"));
            Bind("sort",()=>Dropdown("sort"));
            Bind("dismiss",()=>Dropdown(null));
            for(int i=0;i<3;i++)
            {
                int index=i;
                Bind("sort"+i,()=>OrderBy(index,sort==index && !ascending));
                Bind("sort"+i+"Asc",()=>OrderBy(index,true));
                Bind("sort"+i+"Desc",()=>OrderBy(index,false));
                if(i==2) continue;
                Bind("mode"+i,()=>
                {
                    if(mode!=index)
                    {
                        query.text="";
                        mode=index;
                        query.contentType=mode==1 ? TMP_InputField.ContentType.IntegerNumber : TMP_InputField.ContentType.Standard;
                        query.characterLimit=mode==1?10:32;
                        query.richText=false;
                        searched=false;
                        ShowList(true);
                    }
                    Dropdown(null);
                });
            }
            BindAsync("search",()=>Run(Search));
            void Enter(string value) { if(tab==1) _=Run(Search); }
            query.onSubmit.AddListener(Enter);
            owner.Add(()=> { if(query) query.onSubmit.RemoveListener(Enter); });
            BindAsync("refresh",()=>Run(RefreshRecommendations));
            BindAsync("retry",()=>Run(session.HasPending ? RetryAction : retry ?? Initial));
            Dropdown(null);
            Select(0);
            return Run(Initial);
        }

        public void ShowPlayer(PlayerProfileData player)
        {
            if(token.IsCancellationRequested || player==null) return;
            Text("name",player.displayName);
            Text("message",Greeting(player.greeting));
            Text("code",FriendLabels.Format("code",player.uid));
            bool known=player.rank?.available==true;
            Text("rank",known ? FriendLabels.Format("rank",player.rank.value) : "");
            var progress=player.rank?.Progress;
            view.At<Image>("progress").fillAmount=progress ?? 0;
            Text("exp",progress.HasValue ? FriendLabels.Format("exp",progress.Value*100) : "");
            ShowPortrait(self,player.avatarId);
        }

        private static string Greeting(string message)=>string.IsNullOrWhiteSpace(message)
            ? PlayerProfileLabels.Text("greetingDefault") : message;
        private void Text(string key,string text)=>view.At<GameText>(key).text=text;
        private void Bind(string key,Action click)=>view.At<GameButton>(key).BindForWindow(owner,click);
        private void BindAsync(string key,Func<Task> operation)=>view.At<GameButton>(key).BindBack(owner,operation);

        private Task Initial()=>session.RefreshAsync(0,token);

        private async Task RefreshRecommendations()
        {
            await session.RefreshAsync(page+1,token);
            token.ThrowIfCancellationRequested();
            page++;
            searched=false;
            query.text="";
            ShowList(true);
        }

        private async Task Search()
        {
            string value=query.text.Trim();
            if(value.Length==0)
            {
                searched=false;
                ShowList(true);
                return;
            }
            await session.SearchAsync(mode==0?"nickname":"uid",value,token);
            token.ThrowIfCancellationRequested();
            searched=true;
            ShowList(true);
        }

        private async Task RetryAction()
        {
            await session.RetryPendingAsync(token);
            Notify("sync");
        }

        private async Task Run(Func<Task> operation)
        {
            if(busy || token.IsCancellationRequested) return;
            busy=true;
            failed=false;
            try
            {
                await DelayedLoadingHint.RunAsync(operation,()=>
                {
                    if(!token.IsCancellationRequested && !session.Loaded)
                    {
                        Text("emptyText",PlayerProfileLabels.Text("loading"));
                        view.At<GameObject>("empty").SetActive(true);
                    }
                },token);
                retry=null;
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested) { }
            catch(PlayerProfileRequestException error)
            {
                failed=!session.Loaded;
                retry=Initial;
                Notify(error.Code);
            }
            catch(Exception error)
            {
                failed=true;
                retry=operation;
                Debug.LogWarning("Friend request: "+error.GetType().Name);
                Notify(session.HasPending?"pending":"failure");
            }
            finally
            {
                busy=false;
                if(!token.IsCancellationRequested) Render();
            }
        }

        private void Notify(string key)
        {
            if(token.IsCancellationRequested) return;
            var cue=key=="request.ok" ? view.At<AudioSource>("success").clip : null;
            toast.Show(FriendLabels.Get(key),owner,cue);
        }

        private void Select(int index)
        {
            if(busy) return;
            tab=index;
            Dropdown(null);
            for(int i=0;i<4;i++) view.At<GameObject>("selected"+i).SetActive(i==tab);
            bool find=tab==1;
            view.At<GameObject>("filter").SetActive(find);
            view.At<GameButton>("sort").gameObject.SetActive(!find);
            view.At<GameText>("total").gameObject.SetActive(!find);
            ((RectTransform)list.transform).offsetMax=new Vector2(0,find?-232.5f:-111f);
            list.GetComponent<RectTransform>().offsetMin=new Vector2(0,18);
            ShowList(true);
        }

        private void OrderBy(int index,bool increasing)
        {
            ascending=increasing;
            sort=index;
            Dropdown(null);
            ShowList(true);
        }

        private void Dropdown(string menu)
        {
            view.At<GameObject>("sheet").SetActive(menu!=null);
            foreach(string key in new[]{"mode","sort"})
            {
                view.At<GameObject>(key+"Menu").SetActive(menu==key);
                if(menu!=key) continue;
                for(int i=0;i<(key=="mode"?2:3);i++)
                {
                    bool selected=i==(key=="mode"?mode:sort);
                    var label=view.At<GameText>(key+i+"Text");
                    label.color=selected ? Color.black : Color.white;
                    if(key=="sort")
                    {
                        view.At<GameButton>(key+i+"Asc").gameObject.SetActive(selected);
                        view.At<GameButton>(key+i+"Desc").gameObject.SetActive(selected);
                        view.At<Image>(key+i+"Up").enabled=selected && ascending;
                        view.At<Image>(key+i+"Down").enabled=selected && !ascending;
                    }
                    view.At<GameButton>(key+i).targetGraphic.color=selected?Color.white:Color.clear;
                }
            }
        }

        private void Render()=>ShowList(false);

        private void ShowList(bool reset)
        {
            if(token.IsCancellationRequested) return;
            var data=session.Snapshot;
            Count(2,data.outgoing.Length);
            Count(3,data.incoming.Length);
            Text("title",FriendLabels.Get(tab==1 ? (searched?"results":"suggest") : "directory"));
            Text("total",session.Loaded?FriendLabels.Format("total",data.friends.Length,data.capacity):"");
            Text("sortText",FriendLabels.Get("sort"+sort));
            Text("modeText",FriendLabels.Get("mode"+mode));
            var rows=tab switch
            {
                1=>searched?session.SearchResults:data.recommendations,
                2=>data.outgoing,
                3=>data.incoming,
                _=>data.friends
            };
            if(tab!=1)
            {
                long Order(FriendRow r)=>sort switch
                {
                    1=>r.online ? long.MaxValue : r.lastActiveSeconds < 0 ? long.MinValue : -r.lastActiveSeconds,
                    2=>r.addedAtUnixSeconds,
                    _=>r.rank
                };
                rows=(ascending?rows.OrderBy(Order):rows.OrderByDescending(Order))
                    .ThenBy(r=>r.playerId,StringComparer.Ordinal).ToArray();
            }
            for(int i=0;i<rows.Length;i++)
            {
                if(i>=slots.Count) slots.Add(CreateSlot());
                Paint(slots[i],rows[i]);
            }
            for(int i=rows.Length;i<slots.Count;i++)
            {
                slots[i].map.gameObject.SetActive(false);
                slots[i].avatar.Clear();
                slots[i].data=null;
            }
            view.At<GameObject>("empty").SetActive(rows.Length==0 && (session.Loaded||failed));
            Text("emptyText",FriendLabels.Get(failed?"failure":tab==1&&searched?"notFound":"empty"));
            var retryButton=(RectTransform)view.At<GameButton>("retry").transform.parent;
            retryButton.anchoredPosition=new Vector2(retryButton.anchoredPosition.x,rows.Length==0?-571.5f:-855);
            retryButton.gameObject.SetActive(failed||session.HasPending);
            LayoutRebuilder.ForceRebuildLayoutImmediate(list.content);
            if(reset)
            {
                list.StopMovement();
                list.verticalNormalizedPosition=1;
            }
        }

        private void Count(int index,int count)
        {
            var badge=view.At<RectTransform>("badge"+index);
            UnreadCounter.Set(badge.gameObject,badge,view.At<GameText>("count"+index),count);
        }

        private CharacterArtBinding<Sprite> Portrait(Image target) =>
            new CharacterArtBinding<Sprite>(owner,sprite=>
            {
                if(!target) return;
                target.sprite=sprite;
                target.enabled=sprite;
            },error=>Debug.LogWarning("Friend portrait: "+error.GetType().Name));

        private void ShowPortrait(CharacterArtBinding<Sprite> binding,string id)
        {
            if(string.IsNullOrWhiteSpace(id)) { binding.Clear(); return; }
            _=binding.BindAsync(id,scope=>load(id,scope));
        }

        private Slot CreateSlot()
        {
            var map=Object.Instantiate(view.At<BindingMap>("row"),list.content,false);
            var slot=new Slot {map=map,avatar=Portrait(map.Require<Image>("avatar"))};
            Task Inspect()=>profile(slot.data.playerId,token);
            map.Require<GameButton>("profile").BindBack(owner,Inspect);
            map.Require<GameButton>("avatarButton").BindBack(owner,Inspect);
            map.Require<GameButton>("request").BindBack(owner,()=>Act("request",slot.data));
            map.Require<GameButton>("accept").BindBack(owner,()=>Act("accept",slot.data));
            map.Require<GameButton>("cancel").BindBack(owner,()=>Act(slot.data.relation switch
            {
                "friend"=>"remove",
                "incoming"=>"decline",
                _=>"cancel"
            },slot.data));
            return slot;
        }

        private void Paint(Slot slot,FriendRow row)
        {
            var map=slot.map;
            map.gameObject.SetActive(true);
            if(slot.data?.avatarId!=row.avatarId) ShowPortrait(slot.avatar,row.avatarId);
            slot.data=row;
            map.Require<GameText>("name").text=row.displayName;
            map.Require<GameText>("rank").text=FriendLabels.Format("rank",row.rank);
            var active=map.Require<GameText>("activity");
            active.text=FriendLabels.Activity(row);
            active.color=row.online ? new Color32(149,212,84,255) : new Color32(142,118,93,255);
            var text=map.Require<GameText>("message");
            text.text=Greeting(row.greeting);
            ((RectTransform)text.transform.parent).SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                Mathf.Clamp(text.preferredWidth+28,98,810));
            bool incoming=row.relation=="incoming";
            bool cancel=tab!=1 || incoming;
            map.Require<GameButton>("request").transform.parent.gameObject.SetActive(row.relation=="none");
            map.Require<GameButton>("accept").transform.parent.gameObject.SetActive(incoming);
            map.Require<GameButton>("cancel").gameObject.SetActive(cancel);
            map.Require<GameObject>("sent").SetActive(!cancel && (row.relation=="outgoing" || row.relation=="friend"));
            var details=(RectTransform)map.Require<GameButton>("profile").transform.parent;
            details.anchoredPosition=new Vector2((incoming?402:cancel?511:461)*1.5f,details.anchoredPosition.y);
        }

        private Task Act(string kind,FriendRow row) => Run(async ()=>
        {
            if(session.HasPending) { Notify("pending"); return; }
            if(kind=="remove" && !await ConfirmRemoval(view.At<BindingMap>("friendConfirm"),row.displayName,token)) return;
            await session.ActAsync(kind,row,token);
            Notify(kind+".ok");
        });

        public static async Task<bool> ConfirmRemoval(BindingMap prompt,string playerName,CancellationToken token)
        {
            using var scope=new BindingScope(token);
            var answer=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var cancel=token.Register(()=>answer.TrySetCanceled());
            var cover=prompt.transform.parent.gameObject;
            prompt.Require<GameText>("title").text=FriendLabels.Get("remove");
            var body=prompt.Require<GameText>("body");
            body.richText=false;
            body.text=FriendLabels.Format("removeBody",playerName);
            foreach(string key in new[]{"cancel","confirm"})
            {
                prompt.Require<GameText>(key+"Label").text=FriendLabels.Get(key);
                prompt.Require<GameButton>(key).BindForWindow(scope,()=>answer.TrySetResult(key=="confirm"));
            }
            new UIPanelBase.Panels(token).OpenScoped(cover,scope);
            return await answer.Task;
        }
    }
}
