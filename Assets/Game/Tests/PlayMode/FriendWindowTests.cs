#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.PlayerProfile;
using AstralOath.Client.Home;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class FriendWindowTests
    {
        private sealed class Assets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T:Object =>
                Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(
                    "Assets/Game/Modules/PlayerProfile/Res/Prefab/FriendWindow.prefab"));
        }

        private sealed class Server : IFriendApi
        {
            internal readonly FriendRow[] rows=Enumerable.Range(1,10).Select(i=>new FriendRow
            {
                displayName="试炼者"+i,rank=i,playerId=i.ToString(),relation="none",avatarId="c1001",
                lastActiveSeconds=i*3700,uid=(1000000000+i).ToString()
            }).ToArray();
            public int page;
            public string request;
            public Task<FriendSnapshot> FriendsAsync(int index,CancellationToken ct)
            {
                page=index;
                FriendRow[] Group(string key)=>rows.Where(r=>r.relation==key).ToArray();
                return Task.FromResult(new FriendSnapshot {capacity=20,requestCapacity=20,
                    friends=Group("friend"),incoming=Group("incoming"),outgoing=Group("outgoing"),recommendations=Group("none")});
            }
            public Task<FriendRow[]> SearchFriendsAsync(string mode,string query,CancellationToken ct)
                =>Task.FromResult(rows.Where(r=>(mode=="uid"?r.uid:r.displayName)==query).ToArray());
            public Task<FriendReceipt> ActFriendAsync(FriendActionRequest req,CancellationToken ct)
            {
                request=req.kind;
                var item=rows.Single(r=>r.playerId==req.playerId);
                item.relation=req.kind switch { "request"=>"outgoing","accept"=>"friend",_=>"none" };
                item.relationId=item.relation=="none"?"":"abc";
                return Task.FromResult(new FriendReceipt{playerId=item.playerId,relation=item.relation,relationId=item.relationId});
            }
        }

        [UnityTest]
        public IEnumerator FriendMenuDotsUseCommonBadgeAndFollowOnlyIncomingRequests()
        {
            var server = new Server();
            using var session = new FriendSession(server);
            using var scope = new BindingScope(default);
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HomeWindow.prefab"));
            try
            {
                var maps = root.GetComponentsInChildren<BindingMap>(true);
                var entry = maps.First(map => map.name == NodeLabel.Format("ActionMore"));
                var source = maps.First(map => map.name == NodeLabel.Format("ChatEntry")).Require<BindingMap>("unreadBadge");
                var parent = entry.Require<GameButton>("button").transform;
                var badge = FoundationDemo.StartupNavigation.BindFriendDot(source, parent, session, scope, false);
                Assert.That(badge.gameObject.activeSelf, Is.False);
                server.rows[0].relation = "outgoing";
                session.Invalidate();
                Assert.That(badge.gameObject.activeSelf, Is.False);
                server.rows[1].relation = "incoming";
                session.Invalidate();
                Assert.That(badge.gameObject.activeSelf, Is.True);
                Assert.That(badge.Require<GameText>("label").enabled, Is.False);
                var mark = badge.Require<Image>("mark");
                Assert.That(mark.sprite, Is.SameAs(source.Require<Image>("mark").sprite));
                Assert.That(mark.raycastTarget, Is.False);
                Assert.That(source.gameObject.activeSelf, Is.False);
                server.rows[1].relation = "none";
                session.Invalidate();
                Assert.That(badge.gameObject.activeSelf, Is.False);
                scope.Dispose();
                yield return null;
                Assert.That(!badge, Is.True);
            }
            finally { Object.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator FindSendWithdrawAcceptSortAndConfirmRemoval()
        {
            var test=Exercise();
            while(!test.IsCompleted) yield return null;
            test.GetAwaiter().GetResult();
        }

        private async Task Exercise()
        {
            var server=new Server();
            foreach(var row in server.rows.Skip(7)) row.relationId="abc";
            server.rows[7].relation="outgoing";
            server.rows[8].relation="incoming";
            server.rows[9].relation="incoming";
            server.rows[0].displayName="白昼追梦人";
            server.rows[1].displayName="Evergreen";
            server.rows[2].displayName="夜航";
            server.rows[3].displayName="风起长河";
            server.rows[4].displayName="ABCDEFGHIJKL";
            server.rows[4].greeting=new string('海',100);
            for (int i=0;i<server.rows.Length;i++) server.rows[i].avatarId="c100"+(i%7+1);
            var canvas=new GameObject("Friend test",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            scaler.matchWidthOrHeight=1;
            try
            {
                using var session=new FriendSession(server);
                using var scope=new BindingScope(default);
                var registry=new UIViewRegistry();
                registry.Register<FriendWindow>();
                var view=await registry.CreateAsync<FriendWindow>(new Assets(),canvas.transform,scope);
                var header=view.Root.GetComponentsInChildren<BindingMap>(true)
                    .Single(map=>AccountHeader.TryGetPage(map,out _));
                AccountHeader.Amount(header,"energy",1010,161);
                AccountHeader.Amount(header,"gold",50663836);
                AccountHeader.Amount(header,"crystals",60);
                string inspected="";
                bool accountOpened=false;
                Sprite Face(string id)
                {
                    string code=id.ToUpperInvariant();
                    return AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Game/Modules/CharacterPresentation/Res/Characters/{code}/Ui/List/{code}S.png");
                }
                var binder=new FriendWindowBinder(view,session,scope,
                    (id,ct)=>{inspected=id;return Task.CompletedTask;},(id,lease)=>Task.FromResult(Face(id)));
                await binder.OpenAsync(new UIPanelBase.Panels(scope.Token),()=>{},new PlayerProfileData
                {
                    displayName="见习骑士",avatarId="c1001",uid="1234567890",
                    rank=new ProfileRank{available=true,value=8,experience=743,nextThreshold=1000}
                },_=>{accountOpened=true;return Task.CompletedTask;});
                var list=view.At<ScrollRect>("list");
                BindingMap First()=>list.content.GetChild(0).GetComponent<BindingMap>();
                void Click(string key, BindingMap row=null)
                {
                    var button=row ? row.Require<GameButton>(key) : view.At<GameButton>(key);
                    Assert.IsTrue(button.isActiveAndEnabled && button.IsInteractable(),key);
                    button.onClick.Invoke();
                }
                await Task.Delay(370);
                Assert.IsTrue(view.At<GameObject>("empty").activeSelf);
                await Capture(canvas,"Empty",2348,1320);
                Click("account");
                Assert.IsTrue(accountOpened);
                Click("tab1");
                Assert.AreEqual("1",view.At<GameText>("count2").text);
                await Capture(canvas,"Suggestions",2348,1320);
                Canvas.ForceUpdateCanvases();
                list.verticalNormalizedPosition=0;
                await Task.Yield();
                var longRow=list.content.GetChild(4).GetComponent<BindingMap>();
                foreach(var key in new[]{"name","message"})
                {
                    var text=longRow.Require<GameText>(key);
                    text.ForceMeshUpdate();
                    Assert.AreEqual(1,text.textInfo.lineCount,key);
                    Assert.AreEqual(TextOverflowModes.Ellipsis,text.overflowMode,key);
                }
                var hint=list.verticalScrollbar.GetComponent<CanvasGroup>();
                float deadline=Time.realtimeSinceStartup+1;
                while(hint.alpha<=0 && Time.realtimeSinceStartup<deadline) await Task.Yield();
                Assert.That(hint.alpha,Is.GreaterThan(0f));
                await Capture(canvas,"Scrolled",2348,1320);
                deadline=Time.realtimeSinceStartup+1.5f;
                while(hint.alpha>0 && Time.realtimeSinceStartup<deadline) await Task.Yield();
                Assert.That(hint.alpha,Is.Zero,"Idle list must not keep the thumb over the invite buttons.");
                list.verticalNormalizedPosition=1;
                await Capture(canvas,"Wide",2464,1200);
                await Capture(canvas,"Narrow",1280,1024);
                Click("profile",First());
                Assert.AreEqual("1",inspected);
                Click("request",First());
                await Task.Yield();
                Assert.AreEqual("request",server.request);
                var cue=view.At<AudioSource>("success").clip;
                Assert.AreEqual("FriendSent",cue.name);
                Assert.IsTrue(Object.FindObjectsOfType<UiAudioPlayback>().Any(play=>play.GetComponent<AudioSource>().clip==cue),
                    "Sending an invitation must play the success chime.");
                Assert.AreEqual("2",view.At<GameText>("count2").text);
                Assert.IsTrue(First().Require<GameObject>("sent").activeSelf);
                await Capture(canvas,"Sent",2348,1320);
                Click("tab2");
                await Capture(canvas,"Outgoing",2348,1320,1550);
                Click("sort");
                await Capture(canvas,"SentOrder",2348,1320);
                Click("sort0Asc");
                Assert.AreEqual("白昼追梦人",First().Require<GameText>("name").text);
                Click("sort");
                Click("sort0Asc");
                Assert.AreEqual("白昼追梦人",First().Require<GameText>("name").text);
                Click("sort");
                Click("sort0Desc");
                Assert.AreEqual(server.rows[7].displayName,First().Require<GameText>("name").text);
                Click("cancel",First());
                await Task.Yield();
                Assert.AreEqual("cancel",server.request);
                Click("tab3");
                Click("accept",First());
                await Task.Yield();
                Assert.AreEqual("accept",server.request);
                Click("cancel",First());
                await Task.Yield();
                Assert.AreEqual("decline",server.request);
                Assert.IsFalse(view.At<RectTransform>("badge3").gameObject.activeSelf);
                Click("tab1");
                Click("refresh");
                Assert.AreEqual(1,server.page);
                Click("mode");
                await Capture(canvas,"FindBy",2348,1320,1550);
                Click("mode1");
                view.At<TMP_InputField>("query").text=server.rows[2].uid;
                Click("search");
                await Task.Yield();
                Assert.AreEqual(server.rows[2].displayName,First().Require<GameText>("name").text);
                Click("tab0");
                Click("sort");
                await Capture(canvas,"Order",2348,1320);
                Click("sort2");
                Click("sort");
                var heading=view.At<GameText>("sortText");
                StringAssert.DoesNotContain("↓",heading.text,"Sort direction should use the paired control.");
                Assert.IsNotNull(list.verticalScrollbar);
                Assert.IsTrue(view.At<Image>("sort2Down").enabled);
                Assert.IsFalse(view.At<Image>("sort2Up").enabled);
                Click("sort2");
                Click("sort");
                Assert.IsTrue(view.At<Image>("sort2Up").enabled);
                Assert.IsFalse(view.At<Image>("sort2Down").enabled);
                Click("dismiss");
                Assert.AreEqual(1,session.Snapshot.friends.Length);
                var prompt=view.At<BindingMap>("friendConfirm");
                Click("cancel",First());
                await Task.Delay(280);
                Click("cancel",prompt);
                await Task.Delay(370);
                Assert.AreEqual(1,session.Snapshot.friends.Length);
                Click("cancel",First());
                await Task.Delay(280);
                Click("confirm",prompt);
                await Task.Delay(100);
                Assert.AreEqual("remove",server.request);
                Assert.AreEqual(0,session.Snapshot.friends.Length);
            }
            finally {Object.Destroy(canvas);}
        }

        private static async Task Capture(GameObject root,string name,int width,int height,int wait=350)
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_FRIEND_CAPTURE_DIR");
            bool save=!string.IsNullOrEmpty(folder);
            if(!save && name!="Suggestions" && name!="Scrolled") return;
            if(save) Directory.CreateDirectory(folder);
            var canvas=root.GetComponent<Canvas>();var originalMode=canvas.renderMode;var originalCamera=canvas.worldCamera;float originalDistance=canvas.planeDistance;
            var camera=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Friend camera"),typeof(Camera)).GetComponent<Camera>();var target=RenderTexture.GetTemporary(width,height,24);var previous=RenderTexture.active;var frame=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
                Canvas.ForceUpdateCanvases();await Task.Delay(wait);Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;frame.ReadPixels(new Rect(0,0,width,height),0,0);frame.Apply();
                if(save) File.WriteAllBytes(Path.Combine(folder,name+".png"),frame.EncodeToPNG());
                if(name=="Suggestions" || name=="Scrolled")
                {
                    // Check the visible ink against the paper at 2348 x 1320, including the last, ellipsized row.
                    int center=name=="Suggestions" ? 618 : 1194;
                    int top=height,bottom=-1,first=height,last=-1;
                    for(int y=center-44;y<center+44;y++)
                    {
                        int paper=0,ink=0;
                        for(int x=816;x<1065;x++)
                        {
                            float green=frame.GetPixel(x,height-1-y).g;
                            if(green>.75f) paper++;
                            if(green<.45f) ink++;
                        }
                        if(paper<=35) continue;
                        top=Mathf.Min(top,y);
                        bottom=y;
                        if(ink<3) continue;
                        first=Mathf.Min(first,y);
                        last=y;
                    }
                    Assert.That(bottom-top,Is.InRange(65,71),name+" greeting bubble");
                    Assert.That(last-first,Is.InRange(22,32),name+" greeting ink");
                    Assert.That((first+last-top-bottom)*.5f,Is.EqualTo(0f).Within(1.25f),name+" greeting offset");
                }
                if(name=="Suggestions")
                {
                    // Compare the rendered glyph bounds, not the rect controlled by the button layout.
                    // Coordinates are measured on a 1280 x 720 design, captured at 2348 x 1320.
                    void CheckCenter(string key,int left,int right,int expected,float threshold=.63f)
                    {
                        int first=height,last=-1;
                        for(int y=Mathf.RoundToInt((expected-16)*height/720f);y<Mathf.RoundToInt((expected+16)*height/720f);y++)
                        {
                            int hits=0;
                            for(int x=left*width/1280;x<right*width/1280;x++)
                                if(frame.GetPixel(x,height-1-y).g>threshold && ++hits>=3) break;
                            if(hits<3)continue;
                            first=Mathf.Min(first,y);
                            last=y;
                        }
                        Assert.That(last,Is.GreaterThan(first),key);
                        Assert.That((first+last+1)*360f/height,Is.EqualTo((float)expected).Within(1.1f),key);
                    }
                    CheckCenter("search",857,966,176);
                    CheckCenter("profile",759,861,283);
                    CheckCenter("invite",879,974,283);
                    CheckCenter("account",84,225,415,.32f);
                    CheckCenter("personal card",48,240,665);
                    CheckCenter("refresh",889,966,106,.34f);
                    for(int i=0;i<4;i++)CheckCenter("tab"+i,1069,1267,118+98*i);
                    var refreshInk=0f;
                    for(int y=175;y<211;y++)
                        for(int x=1650;x<1730;x++)
                            refreshInk=Mathf.Max(refreshInk,frame.GetPixel(x,height-1-y).g);
                    Assert.That(refreshInk,Is.InRange(.50f,.60f),"Refresh label tint");
                    Assert.That(frame.GetPixel(1934,height-1021).g,Is.LessThan(38f/255),"Tab paper behind icons");
                    Assert.That(frame.GetPixel(1347,height-30).r,Is.LessThan(26f/255),"Wallet backdrop");
                    // In the recording the amber light behind the title remains visible through the toolbar.
                    Color warm=frame.GetPixel(779,height-77);
                    Assert.That(warm.r,Is.InRange(45f/255,67f/255),"Warm light in toolbar");
                    Assert.Greater(warm.r-warm.b,20f/255,"Keep the hue of the light");
                    // Follow the bright centre of each tail until it joins the speech bubble.
                    for(int y=329;y<=342;y++)
                        Assert.Greater(frame.GetPixel(266,height-y-1).g,.7f,"Account greeting at "+y);
                    for(int x=774;x<=790;x++)
                        Assert.Greater(frame.GetPixel(x,height-619).g,.7f,"List greeting at "+x);
                    Assert.That(frame.GetPixel(1340,height-314).b,Is.InRange(.92f,.96f),"Search field paper");
                }
            }
            finally{canvas.renderMode=originalMode;canvas.worldCamera=originalCamera;canvas.planeDistance=originalDistance;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.Destroy(frame);UnityEngine.Object.Destroy(camera.gameObject);}
        }
    }
}
#endif
