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
                string inspected="";
                bool accountOpened=false;
                var face=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/CharacterPresentation/Res/Characters/C1001/Ui/List/C1001S.png");
                var binder=new FriendWindowBinder(view,session,scope,
                    (id,ct)=>{inspected=id;return Task.CompletedTask;},(id,lease)=>Task.FromResult(face));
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
                Click("mode");Click("mode1");
                view.At<TMP_InputField>("query").text=server.rows[2].uid;
                Click("search");
                await Task.Yield();
                Assert.AreEqual(server.rows[2].displayName,First().Require<GameText>("name").text);
                Click("tab0");
                Click("sort");
                await Capture(canvas,"Order",2348,1320);
                Click("sort2");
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

        private static async Task Capture(GameObject root,string name,int width,int height)
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_FRIEND_CAPTURE_DIR");if(string.IsNullOrEmpty(folder))return;Directory.CreateDirectory(folder);
            var canvas=root.GetComponent<Canvas>();var originalMode=canvas.renderMode;var originalCamera=canvas.worldCamera;float originalDistance=canvas.planeDistance;
            var camera=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Friend camera"),typeof(Camera)).GetComponent<Camera>();var target=RenderTexture.GetTemporary(width,height,24);var previous=RenderTexture.active;var frame=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
                Canvas.ForceUpdateCanvases();await Task.Delay(350);Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;frame.ReadPixels(new Rect(0,0,width,height),0,0);frame.Apply();File.WriteAllBytes(Path.Combine(folder,name+".png"),frame.EncodeToPNG());
            }
            finally{canvas.renderMode=originalMode;canvas.worldCamera=originalCamera;canvas.planeDistance=originalDistance;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.Destroy(frame);UnityEngine.Object.Destroy(camera.gameObject);}
        }
    }
}
#endif
