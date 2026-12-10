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
            public PlayerProfileData self;
            public Task<PlayerProfileData> MeAsync(CancellationToken token)
            {
                if (conflictRefresh == null) return Task.FromResult(self ?? Data("self",true));
                refreshCalls++;
                return conflictRefresh.Task;
            }
            public Task<PlayerProfileData> PlayerAsync(string id,CancellationToken token)=>id=="slow"?first.Task:Task.FromResult(Data(id,false));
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
        private static async Task Capture(GameObject root,string name,int width,int height)
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_PROFILE_CAPTURE_DIR");if(string.IsNullOrEmpty(folder))return;Directory.CreateDirectory(folder);
            var canvas=root.GetComponent<Canvas>();var originalMode=canvas.renderMode;var originalCamera=canvas.worldCamera;float originalDistance=canvas.planeDistance;
            var camera=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Profile capture camera"),typeof(Camera)).GetComponent<Camera>();var target=RenderTexture.GetTemporary(width,height,24);var previous=RenderTexture.active;var frame=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
                Canvas.ForceUpdateCanvases();await Task.Delay(100);Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;frame.ReadPixels(new Rect(0,0,width,height),0,0);frame.Apply();File.WriteAllBytes(Path.Combine(folder,name+".png"),frame.EncodeToPNG());
            }
            finally{canvas.renderMode=originalMode;canvas.worldCamera=originalCamera;canvas.planeDistance=originalDistance;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.Destroy(frame);UnityEngine.Object.Destroy(camera.gameObject);}
        }
    }
}
