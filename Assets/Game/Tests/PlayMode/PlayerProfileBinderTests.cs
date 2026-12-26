#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.PlayerProfile;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using ProfileView=AstralOath.Client.PlayerProfile.PlayerProfile;
namespace AstralOath.Client.Tests
{
    public sealed class PlayerProfileBinderTests
    {
        private sealed class Assets:IAssetService
        {public GameObject prefab;public Task<T> LoadAsync<T>(string address,BindingScope scope)where T:UnityEngine.Object=>Task.FromResult(prefab as T);}
        private sealed class Api:IPlayerProfileApi
        {
            public TaskCompletionSource<PlayerProfileData> first, conflictRefresh;public int writes, refreshCalls;
            public PlayerProfileData self,other;
            public Task<PlayerProfileData> MeAsync(CancellationToken token)
            {
                if (conflictRefresh == null) return Task.FromResult(self ?? Data("self",true));
                refreshCalls++;
                return conflictRefresh.Task;
            }
            public Task<PlayerProfileData> PlayerAsync(string id,CancellationToken token)=>id=="slow"?first.Task:Task.FromResult(other?.playerId==id?other:Data(id,false));
            public Task<NicknameCheck> CheckNicknameAsync(string name,CancellationToken token)=>Task.FromResult(new NicknameCheck{available=true});
            public Task<PlayerProfileData> ActAsync(ProfileActionRequest request,CancellationToken token){writes++;
                if (conflictRefresh != null) throw new PlayerProfileRequestException(System.Net.HttpStatusCode.Conflict,"profile_version_conflict");
                return Task.FromResult(Data("self",true));}
            public void Dispose(){}
        }
        private static PlayerProfileData Data(string id,bool self)=>new PlayerProfileData{playerId=id,uid="1234567890",realmId="test",displayName="<b>"+id+"</b>",avatarId="c1001",isSelf=self,canEdit=self,version=1,greetingIsDefault=true,visibility=new ProfileVisibility(),seasonRecord=new ProfileRecord{visible=false},bestRecord=new ProfileRecord{visible=false}};
        private static IEnumerator Done(Task task){while(!task.IsCompleted)yield return null;if(task.IsFaulted)throw task.Exception.InnerException;Assert.That(task.IsCanceled,Is.False);}
        [UnityTest]public IEnumerator LateReadNeverReplacesNewSubjectAndOtherPlayerCannotEdit()=>Done(Late());

#if UNITY_EDITOR
        [UnityTest] public IEnumerator ReplacedProfileRejectsItsLateAvatar() => Done(LateAvatar());
        private async Task LateAvatar()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var canvas=new GameObject("ProfileLateAvatarTest",typeof(RectTransform),typeof(Canvas));
            try
            {
                using var scope=new BindingScope(default);
                var registry=new UIViewRegistry(); registry.Register<ProfileView>();
                var view=await registry.CreateAsync<ProfileView>(new Assets { prefab=prefab },canvas.transform,scope);
                var api=new Api { self=Data("self",true) }; api.self.avatarId="c1062";
                using var session=new PlayerProfileSession(api);
                var assets=new ProfileChatArtTestAssets { BlockedAddress="character/ui/thumbs/g0033", Gate=new TaskCompletionSource<bool>() };
                var art=await CharacterUiArt.CreateAsync(assets,scope);
                var binder=new PlayerProfileBinder(view,scope,session,()=>{},_=>{},characterArt:art);
                await binder.OpenAsync(null,default);
                Assert.That(assets.Requested,Does.Contain(assets.BlockedAddress));
                await binder.OpenAsync("other",default);
                var face=view.Map.Require<Image>("avatar");
                Assert.That(SourceAssetKey.Of(face.sprite),Is.EqualTo("c1001_s"));
                assets.Gate.SetResult(true);
                for(int frame=0; frame<12 && !assets.Released.Contains(assets.BlockedAddress);frame++)await Task.Yield();
                Assert.That(assets.Released,Does.Contain(assets.BlockedAddress));
                Assert.That(SourceAssetKey.Of(face.sprite),Is.EqualTo("c1001_s"));
                scope.Dispose();
                Assert.That(assets.Released,Is.EquivalentTo(assets.Requested));
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        private sealed class ProfileDirectory : IFriendApi
        {
            public PlayerProfileData player;
            public Task<FriendSnapshot> FriendsAsync(int page,CancellationToken token)
            {
                var row = new FriendRow {
                    playerId=player.playerId,uid=player.uid,displayName=player.displayName,avatarId=player.avatarId,
                    rank=player.rank.value,lastActiveSeconds=player.lastActiveSeconds,
                    relation=player.friendRelation,relationId=player.friendRelationId
                };
                var snapshot = new FriendSnapshot { capacity=20,requestCapacity=20 };
                switch(row.relation)
                {
                    case "outgoing":snapshot.outgoing=new[]{row};break;
                    case "incoming":snapshot.incoming=new[]{row};break;
                    case "friend":snapshot.friends=new[]{row};break;
                    default:snapshot.recommendations=new[]{row};break;
                }
                return Task.FromResult(snapshot);
            }
            public Task<FriendRow[]> SearchFriendsAsync(string mode,string query,CancellationToken token)=>throw new NotSupportedException();
            public Task<FriendReceipt> ActFriendAsync(FriendActionRequest request,CancellationToken token)=>throw new NotSupportedException();
        }

        [UnityTest] public IEnumerator ProfileFriendControlsRespectTheSubjectAndDiscardStaleReceipts() => Done(VerifyFriends());

        private async Task VerifyFriends()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var canvas=new GameObject("ProfileConnectionTest",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            scaler.matchWidthOrHeight=1;
            async Task CaptureProfile(string name)
            {
                await Capture(canvas,name,1920,1080);
                await Capture(canvas,"Full"+name,2348,1320);
            }
            try
            {
                using var scope=new BindingScope(default);
                var registry=new UIViewRegistry(); registry.Register<ProfileView>();
                registry.Register<FriendWindow>();
                var friendPrefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/FriendWindow.prefab");
                var directory=await registry.CreateAsync<FriendWindow>(new Assets { prefab=friendPrefab },canvas.transform,scope);
                var header=directory.Root.GetComponentsInChildren<BindingMap>(true).Single(map=>AccountHeader.TryGetPage(map,out _));
                AccountHeader.Amount(header,"energy",1010,161);
                AccountHeader.Amount(header,"gold",50663836);
                AccountHeader.Amount(header,"crystals",60);
                var view=await registry.CreateAsync<ProfileView>(new Assets { prefab=prefab },canvas.transform,scope);
                var api=new Api { self=Data("self",true) };
                api.self.displayName="见习骑士";
                api.self.friendCount=8;
                api.self.friendCapacity=20;
                api.self.avatarId="c1027";
                api.self.rank=new ProfileRank{available=true,value=9,experience=743,nextThreshold=1000};
                using var session=new PlayerProfileSession(api);
                int closed=0,calls=0;
                var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                var characterArt=await CharacterUiArt.CreateAsync(new ProfileChatArtTestAssets(),scope);
                var binder=new PlayerProfileBinder(view,scope,session,()=>closed++,_=>{},heroArt:art,characterArt:characterArt);
                var other=Data("other",false);
                other.displayName="白昼追梦人";
                other.uid="1234567891";
                other.avatarId="c1002";
                other.friendCapacity=20;
                other.lastActiveSeconds=18*3600+345;
                other.friendRelation="none";
                other.rank=new ProfileRank{available=true,value=7};
                api.other=other;
                using var friends=new FriendSession(new ProfileDirectory { player=other });
                Task opened=null;
                async Task<Sprite> Face(string id,BindingScope owner)
                {
                    var lease=await characterArt.AcquireThumbnailsAsync(new[]{id},owner);
                    return lease.Get(id);
                }
                var friendBinder=new FriendWindowBinder(directory,friends,scope,
                    (id,token)=>opened=binder.OpenAsync(id,token),Face);
                await friendBinder.OpenAsync(new UIPanelBase.Panels(scope.Token),()=>{},api.self,_=>Task.CompletedTask);
                var actions=view.Map.Require<GameObject>("otherActions");
                var button=view.Map.Require<GameButton>("friendAction");
                var caption=view.Map.Require<GameText>("friendActionLabel");
                var count=view.Map.Require<GameText>("friends");
                var seen=view.Map.Require<GameText>("lastActive");
                var greeting=view.Map.Require<GameText>("otherGreeting");
                await binder.OpenAsync("other",default);
                Assert.That(button.gameObject.activeInHierarchy,Is.False,"No callback installed");
                string kind=null;
                PlayerProfileData subject=null;
                CancellationToken owner=default;
                var gate=new TaskCompletionSource<bool>();
                binder.FriendAction=(data,action,token)=>
                {
                    calls++;subject=data;kind=action;owner=token;
                    return gate.Task;
                };
                await binder.OpenAsync(null,default);
                Assert.That(count.text,Is.EqualTo("好友人数：8/20"));
                Assert.That(actions.activeSelf,Is.False);
                await CaptureProfile("08-profile-self");
                button.onClick.Invoke();
                Assert.That(calls,Is.Zero);
                foreach(var row in new[]{("none","request","添加好友"),("incoming","accept","接受申请"),("outgoing",null,"已发送申请"),("friend","remove","删除好友")})
                {
                    other.friendRelation=row.Item1;
                    other.friendRelationId=row.Item1=="none"?null:"relation-1";
                    await friends.RefreshAsync(0,scope.Token);
                    directory.At<GameButton>(row.Item1 switch
                    {
                        "none"=>"tab1","outgoing"=>"tab2","incoming"=>"tab3",_=>"tab0"
                    }).onClick.Invoke();
                    var entry=directory.At<ScrollRect>("list").content.GetChild(0).GetComponent<BindingMap>();
                    Assert.That(entry.Require<GameText>("name").text,Is.EqualTo(other.displayName));
                    opened=null;
                    entry.Require<GameButton>("profile").onClick.Invoke();
                    Assert.That(opened,Is.Not.Null);
                    await opened;
                    Assert.That(view.Map.Require<GameText>("displayName").text,Is.EqualTo(other.displayName));
                    Assert.That(count.text,Is.EqualTo("好友人数：0/20"));
                    Assert.That(seen.text,Is.EqualTo("18小时前"));
                    Assert.That(greeting.text,Is.EqualTo("您好，请多多指教。"));
                    Assert.That(view.Map.Require<GameButton>("greeting").gameObject.activeSelf,Is.False);
                    var sent=view.Map.Require<GameObject>("friendSent");
                    Assert.That(sent.activeInHierarchy,Is.EqualTo(row.Item1=="outgoing"));
                    if(row.Item1=="outgoing")
                    {
                        Assert.That(button.gameObject.activeInHierarchy,Is.False,"Withdrawals belong in the sent list.");
                        Assert.That(view.Map.Require<GameText>("friendSentLabel").text,Is.EqualTo(row.Item3));
                        Assert.That(view.Map.Require<Image>("friendSentCheck").isActiveAndEnabled,Is.True);
                        int before=calls;
                        button.onClick.Invoke();
                        Assert.That(calls,Is.EqualTo(before),"A sent marker cannot withdraw a pending request.");
                        await CaptureProfile("09-profile-sent");
                        continue;
                    }
                    Assert.That(button.isActiveAndEnabled && button.interactable,Is.True);
                    Assert.That(caption.text,Is.EqualTo(row.Item3));
                    if(row.Item1=="none")await CaptureProfile("07-profile-friend");
                    int prior=calls;
                    button.onClick.Invoke();
                    button.onClick.Invoke();
                    Assert.That(calls,Is.EqualTo(prior+1));
                    Assert.That(button.interactable,Is.False);
                    Assert.That(subject,Is.SameAs(other));
                    Assert.That(kind,Is.EqualTo(row.Item2));
                    gate.SetResult(false);
                    await Task.Yield();
                    Assert.That(button.interactable,Is.True);
                    Assert.That(closed,Is.Zero);
                    gate=new TaskCompletionSource<bool>();
                }
                button.onClick.Invoke();
                await binder.OpenAsync(null,default);
                Assert.That(owner.IsCancellationRequested,Is.True);
                gate.SetResult(true);
                await Task.Yield();
                Assert.That(closed,Is.Zero);
                Assert.That(actions.activeSelf,Is.False);
                Assert.That(view.Map.Require<GameButton>("greeting").gameObject.activeSelf,Is.True);
                Assert.That(count.text,Is.EqualTo("好友人数：8/20"));
                other.online=true;
                other.friendRelation="unrecognized";
                await binder.OpenAsync("other",default);
                Assert.That(button.gameObject.activeInHierarchy,Is.False);
                other.friendRelation="incoming";
                other.friendRelationId=null;
                await binder.OpenAsync("other",default);
                Assert.That(button.gameObject.activeInHierarchy,Is.False,"No actionable request identifier");
                other.friendRelationId="relation-2";
                await binder.OpenAsync("other",default);
                Assert.That(seen.text,Is.EqualTo("在线"));
                button.onClick.Invoke();
                await Task.Yield();
                Assert.That(closed,Is.EqualTo(1));
                Assert.That(api.writes,Is.Zero);
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [UnityTest] public IEnumerator LateConflictRefreshKeepsTheNewProfile() => Done(VerifyLateConflict());
        private async Task VerifyLateConflict()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var canvas=new GameObject("ProfileConflictTest",typeof(RectTransform),typeof(Canvas));
            try
            {
                using var scope=new BindingScope(default);
                var registry=new UIViewRegistry(); registry.Register<ProfileView>();
                var view=await registry.CreateAsync<ProfileView>(new Assets { prefab=prefab },canvas.transform,scope);
                var api=new Api(); using var session=new PlayerProfileSession(api);
                string copied=null;
                var binder=new PlayerProfileBinder(view,scope,session,()=>{},_=>{},copyId:uid=>copied=uid);
                await binder.OpenAsync(null,default);
                api.conflictRefresh=new TaskCompletionSource<PlayerProfileData>();
                view.Map.Require<GameButton>("seasonPrivacy").onClick.Invoke();
                Assert.That(api.refreshCalls,Is.EqualTo(1));
                await binder.OpenAsync("other",default);
                var stale=Data("self",true); stale.version=2; stale.uid="old-account";
                api.conflictRefresh.SetResult(stale); await Task.Yield();
                view.Map.Require<GameButton>("copyId").onClick.Invoke();
                Assert.That(copied,Is.EqualTo("1234567890"));
            }
            finally { UnityEngine.Object.DestroyImmediate(canvas); }
        }

        [UnityTest] public IEnumerator ProfileUsesAuthoritativeAvatarAndRankAndKeepsUnknownRankDistinct() => Done(VerifyRankAndAvatar());

        private async Task VerifyRankAndAvatar()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var canvas = new GameObject("ProfileAvatarTest", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            try
            {
                using var scope = new BindingScope(default);
                var registry = new UIViewRegistry();
                registry.Register<ProfileView>();
                var view = await registry.CreateAsync<ProfileView>(new Assets { prefab = prefab }, canvas.transform, scope);
                var data = Data("self", true);
                data.avatarId = "c1019";
                data.rank = new ProfileRank { available = true, value = 14 };
                using var session = new PlayerProfileSession(new Api { self = data });
                var artAssets = new ProfileChatArtTestAssets();
                var characterArt = await CharacterUiArt.CreateAsync(artAssets,scope);
                var binder = new PlayerProfileBinder(view, scope, session, () => {}, _ => {}, heroArt: art, characterArt: characterArt);
                await binder.OpenAsync(null, default);
                var rank = view.Map.Require<GameText>("rank");
                var unknown = view.Map.Require<GameText>("rankUnknown");
                var face = view.Map.Require<Image>("avatar");
                rank.ForceMeshUpdate();
                Assert.That(rank.text, Is.EqualTo("14"));
                Assert.That(rank.textInfo.characterCount, Is.EqualTo(2));
                for (int i = 0; i < 2; i++)
                    Assert.That(rank.textInfo.characterInfo[i].fontAsset, Is.SameAs(rank.font));
                Assert.That(rank.enabled && !unknown.enabled, Is.True);
                Assert.That(SourceAssetKey.Of(face.sprite), Is.EqualTo("c1019_s"));
                AssertBelowNickname(rank);
                await Capture(canvas, "KnownRank", 1920, 1080);
                await Capture(canvas, "KnownRank900", 1600, 900);
                await Capture(canvas, "KnownRankWide", 2464, 1200);

                await binder.OpenAsync("other", default);
                Assert.That(!rank.enabled && unknown.enabled, Is.True);
                Assert.That(unknown.text, Is.EqualTo("—"));
                Assert.That(SourceAssetKey.Of(face.sprite), Is.EqualTo("c1001_s"));
                AssertBelowNickname(unknown);
                await Capture(canvas, "UnknownRank", 1920, 1080);

                void AssertBelowNickname(GameText rankLabel)
                {
                    Canvas.ForceUpdateCanvases();
                    var displayName = view.Map.Require<GameText>("displayName");
                    displayName.ForceMeshUpdate();
                    rankLabel.ForceMeshUpdate();
                    float nameBottom = displayName.transform.TransformPoint(displayName.textBounds.min).y;
                    float rankTop = rankLabel.transform.TransformPoint(rankLabel.textBounds.max).y;
                    Assert.That(rankTop, Is.LessThan(nameBottom), "Rendered Rank must clear the nickname.");
                }
            }
            finally { UnityEngine.Object.Destroy(canvas); }
        }
#endif

        private async Task Late()
        {
            GameObject prefab=null;
#if UNITY_EDITOR
            if(!prefab)prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
#endif
            Assert.That(prefab,Is.Not.Null);var canvas=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Profile test canvas"),typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            try
            {
                using var scope=new BindingScope(default);var registry=new UIViewRegistry();registry.Register<ProfileView>();
                var view=await registry.CreateAsync<ProfileView>(new Assets{prefab=prefab},canvas.transform,scope);var api=new Api{first=new TaskCompletionSource<PlayerProfileData>()};using var session=new PlayerProfileSession(api);
                HomeHeroArt art=null;
#if UNITY_EDITOR
                if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASTRAL_PROFILE_CAPTURE_DIR")))art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
#endif
                CharacterUiArt characterArt=null;
#if UNITY_EDITOR
                if(art)characterArt=await CharacterUiArt.CreateAsync(new ProfileChatArtTestAssets(),scope);
#endif
                string copied=null;var binder=new PlayerProfileBinder(view,scope,session,()=>{},_=>{},heroArt:art,characterArt:characterArt,copyId:id=>copied=id);
                var first=binder.OpenAsync("slow",default);await binder.OpenAsync("other",default);api.first.SetResult(Data("slow",false));await first;
                Assert.That(view.Map.Require<GameText>("displayName").text,Is.EqualTo("<b>other</b>"));Assert.That(view.Map.Require<GameText>("displayName").richText,Is.False);
                Assert.That(view.Map.Require<GameButton>("nickname").gameObject.activeSelf,Is.False);Assert.That(view.Map.Require<GameObject>("selfActions").activeSelf,Is.False);
                view.Map.Require<GameButton>("greeting").onClick.Invoke();Assert.That(view.Map.Require<GameObject>("greetingLayer").activeSelf,Is.False);Assert.That(api.writes,Is.Zero);
                view.Map.Require<GameButton>("copyId").onClick.Invoke();Assert.That(copied,Is.EqualTo("1234567890"));Assert.That(view.Map.Require<GameText>("seasonArena").text,Is.EqualTo("不公开"));
                if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASTRAL_PROFILE_CAPTURE_DIR")))
                {
                    await binder.OpenAsync("other",default);await Capture(canvas,"04-other-readonly",1920,1080);
                    await binder.OpenAsync(null,default);Assert.That(view.Map.Require<GameButton>("nickname").gameObject.activeSelf,Is.True);
                    await Capture(canvas,"01-self-default",1920,1080);await Capture(canvas,"05-self-4k",3840,2160);await Capture(canvas,"06-self-narrow",1280,1024);
                    view.Map.Require<GameButton>("nickname").onClick.Invoke();Assert.That(view.Map.Require<GameObject>("nicknameLayer").activeSelf,Is.True);await Capture(canvas,"02-nickname",1920,1080);
                    view.Map.Require<GameButton>("nicknameCancel").onClick.Invoke();view.Map.Require<GameButton>("greeting").onClick.Invoke();Assert.That(view.Map.Require<GameObject>("greetingLayer").activeSelf,Is.True);await Capture(canvas,"03-greeting",1920,1080);
                    File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("ASTRAL_PROFILE_CAPTURE_DIR"),"capture-scope.txt"),"Controlled Editor fixture; player IDs/names are test inputs, no authoritative Rank/friends supplied. UTF-8 markup in name is intentionally displayed literally. 3840x2160 is a camera render target, not a physical desktop claim. No audio listening or Native proof.\n");
                }
                scope.Dispose();Assert.That(view.Root==null||!view.Root.activeSelf,Is.True);
            }
            finally{UnityEngine.Object.DestroyImmediate(canvas);}
        }
        [UnityTest]
        public IEnumerator HomeAvatarFitsTheVisibleGoldRing() => Done(CheckRing());

        private async Task CheckRing()
        {
            var root = new GameObject("Header ring", typeof(RectTransform), typeof(Canvas));
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            try
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HomeWindow.prefab");
                using var scope = new BindingScope(default);
                var registry = new UIViewRegistry();
                registry.Register<HomeWindow>();
                var view = await registry.CreateAsync<HomeWindow>(new Assets { prefab = source }, root.transform, scope);
                view.Root.SetActive(true);
                var face = view.ProfileAvatar;
                var frame = view.ProfileFrame;
                var binder = new HomeWindowBinder(view, null, null, null, null, default);
                binder.ApplyPlayerHeader("旅行者", AssetDatabase.LoadAssetAtPath<Sprite>(
                    "Assets/Game/Modules/CharacterPresentation/Res/Characters/C2062/Ui/List/C2062S.png"),
                    rank: 20, experience: .28f);
                Assert.That(face.sprite, Is.Not.Null);
                Canvas.ForceUpdateCanvases();
                await Capture(root, "HeaderRing", 2464, 1200);
                var mask = (RectTransform)face.transform.parent;
                // ProfileBorderBase 的 148 像素画布中，内径约 106，描边外径约 118。
                float diameter = frame.rectTransform.rect.height;
                Assert.That(mask.rect.height, Is.InRange(diameter * 108 / 148, diameter * 115 / 148));
                Assert.That(face.rectTransform.rect.height, Is.EqualTo(mask.rect.height).Within(.1f));
                Assert.That(mask.GetComponent<Mask>(), Is.Not.Null);
                Assert.That(mask.rect.width, Is.EqualTo(mask.rect.height).Within(.1f));
            }
            finally { UnityEngine.Object.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator ProfileUmbrellaUsesTheWholeForestViewport() => Done(CheckForest());

        private async Task CheckForest()
        {
            var root = new GameObject("Profile forest", typeof(RectTransform), typeof(Canvas));
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            try
            {
                using var scope = new BindingScope(default);
                var registry = new UIViewRegistry();
                registry.Register<ProfileView>();
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/PlayerProfile/Res/Prefab/PlayerProfile.prefab");
                var view = await registry.CreateAsync<ProfileView>(new Assets { prefab = prefab }, root.transform, scope);
                var data = Data("self", true);
                data.avatarId = "c2062";
                data.displayName = "旅行者";
                data.rank = new ProfileRank { available = true, value = 20 };
                using var session = new PlayerProfileSession(new Api { self = data });
                var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                var characters = await CharacterUiArt.CreateAsync(new ProfileChatArtTestAssets(), scope);
                var binder = new PlayerProfileBinder(view, scope, session, () => {}, _ => {}, heroArt: art, characterArt: characters);
                await binder.OpenAsync(null, default);
                var image = view.Map.Require<RawImage>("portrait");
                for (int i = 0; i < 120 && !image.texture; i++) await Task.Yield();
                Canvas.ForceUpdateCanvases();
                await Capture(root, "Forest", 1920, 1080);
                await Capture(root, "ForestWide", 2464, 1200);
                Assert.That(image.texture, Is.TypeOf<RenderTexture>());
                var card = (RectTransform)image.transform.parent;
                var corners = new Vector3[4];
                image.rectTransform.GetWorldCorners(corners);
                var min = card.InverseTransformPoint(corners[0]);
                var max = card.InverseTransformPoint(corners[2]);
                Assert.That(card.GetComponent<RectMask2D>().enabled, Is.True, "保留卡面外沿的剪裁");
                Assert.That(max.y, Is.GreaterThanOrEqualTo(card.rect.yMax - .1f), "上方不能有空白带");
                Assert.That(min.y, Is.LessThanOrEqualTo(card.rect.yMin + .1f));
                Assert.That(max.x, Is.GreaterThanOrEqualTo(card.rect.xMax - .1f));
                Assert.That(min.x, Is.LessThanOrEqualTo(card.rect.xMin + .1f));
                Assert.That(max.x - min.x, Is.EqualTo(max.y - min.y).Within(.1f), "方形画面不能拉伸");
            }
            finally { UnityEngine.Object.Destroy(root); }
        }

        private static async Task Capture(GameObject root,string name,int width,int height)
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_PROFILE_CAPTURE_DIR");if(string.IsNullOrEmpty(folder))return;Directory.CreateDirectory(folder);
            var canvas=root.GetComponent<Canvas>();var originalMode=canvas.renderMode;var originalCamera=canvas.worldCamera;float originalDistance=canvas.planeDistance;
            var camera=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Profile capture camera"),typeof(Camera)).GetComponent<Camera>();var target=RenderTexture.GetTemporary(width,height,24);var previous=RenderTexture.active;var frame=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
                Canvas.ForceUpdateCanvases();await Task.Delay(350);Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;frame.ReadPixels(new Rect(0,0,width,height),0,0);frame.Apply();File.WriteAllBytes(Path.Combine(folder,name+".png"),frame.EncodeToPNG());
                if(name=="08-profile-self")
                {
                    // 02-15-36 at 02:36. Charles's cape extends well left of the
                    // frame. Centring the mesh displaced the face by 120 pixels.
                    var patch=frame.GetPixels(284+176,1080-133-208,256,119);
                    var face=Enumerable.Range(0,patch.Length).Where(i=>
                    {
                        var c=(Color32)patch[i];
                        return c.r>225&&c.g>175&&c.b>141&&c.r-c.b>27&&c.r>c.g&&c.g>c.b;
                    }).ToArray();
                    Assert.That(face.Length,Is.GreaterThan(650));
                    // 02-15-36, 155s and 156s: the same face centre in card-local 1080p pixels.
                    var x=face.Select(i=>176+i%256).OrderBy(v=>v).ElementAt(face.Length/2);
                    var y=207-face[face.Length/2]/256; // ReadPixels starts at the bottom.
                    Assert.That(x,Is.EqualTo(244).Within(8));
                    Assert.That(y,Is.EqualTo(144).Within(8));
                }
            }
            finally{canvas.renderMode=originalMode;canvas.worldCamera=originalCamera;canvas.planeDistance=originalDistance;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.Destroy(frame);UnityEngine.Object.Destroy(camera.gameObject);}
        }
    }
}
