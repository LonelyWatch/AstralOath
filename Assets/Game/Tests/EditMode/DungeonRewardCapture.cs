using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object=UnityEngine.Object;
using NameAssets=global::AstralOath.Editor.NameAssetDb;
namespace AstralOath.Client.Tests
{
    // Real Reward source/binder/portrait and BattlePartyStats; receipt is explicitly a display fixture.
    [InitializeOnLoad]
    public static class DungeonRewardCapture
    {
        static GameObject canvasRoot,page;static Camera camera;static RenderTexture target;static BindingScope life;static IDisposable statistics;
        static string folder;static DungeonHeroDto[] heroes;static DungeonRewardDto receipt;static DungeonUiArt art;
        static DungeonRewardCapture()
        {
            EditorApplication.playModeStateChanged+=state=>
            {
                if(state==PlayModeStateChange.EnteredPlayMode&&Environment.GetCommandLineArgs().Contains("-dungeon-reward-play"))
                    EditorApplication.delayCall+=Capture;
            };
        }
        public static void Run()=>EditorApplication.delayCall+=Capture;
        public static void RunPlay()
        {
            if(!Environment.GetCommandLineArgs().Contains("-dungeon-reward-play"))throw new ArgumentException("An explicit PlayMode capture marker is required.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }
        static async void Capture()
        {
            try
            {
                var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-dungeon-reward-root");if(at<0||at+1>=args.Length)throw new ArgumentException("An explicit reward capture root is required.");folder=Path.GetFullPath(args[at+1]);Directory.CreateDirectory(folder);
                Debug.Log("ASTRAL_REWARD_CAPTURE_PLAYMODE="+Application.isPlaying);
                if(!Application.isPlaying)EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                else SceneManager.SetActiveScene(SceneManager.CreateScene("RewardCaptureScene"));
                canvasRoot=new GameObject("RewardCapture",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));new GameObject("CaptureEvents",typeof(EventSystem));
                var canvas=canvasRoot.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;
                camera=new GameObject("CaptureCamera",typeof(Camera)).GetComponent<Camera>();camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.01f,.02f,.04f);camera.nearClipPlane=.1f;camera.farClipPlane=100;canvas.worldCamera=camera;canvas.planeDistance=1;
                if(Application.isPlaying)camera.gameObject.AddComponent<AudioListener>();
                var scaler=canvasRoot.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
                art=NameAssets.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
                heroes=new[]{Hero("c2007",27,50,1),Hero("c1001",18,40,2),Hero("c1062",10,40,3),Hero("c3002",11,30,4)};
                receipt=new DungeonRewardDto{battleId="DisplayFixture",outcome="ally_win",rank=8,rankExpCurrent=743,rankExpRequired=1000,accountExperience=3960,accountFace=heroes[1].face,mvp=heroes[0],heroes=heroes.Select(h=>new DungeonRewardHero{hero=h,experience=null}).ToArray(),items=new[]{new DungeonItemDto{id="ma_est2e",quantity=6},new DungeonItemDto{id="ma_elemental_1",quantity=4},new DungeonItemDto{id="ma_m8011",quantity=9},new DungeonItemDto{id="gold",quantity=9308}}};
                foreach(var size in new[]{new Vector2Int(2348,1320),new Vector2Int(1920,1080),new Vector2Int(2560,1080),new Vector2Int(1280,960)})
                {
                    ResetPage(size);var map=page.GetComponent<BindingMap>();
                    var services=new DungeonUiServices{Art=art,RewardIcon=art.Material,RewardFrame=art.FrameForItem,ShowMvp=ShowMvp,ShowStatistics=(_,owner)=>{OpenStatistics(owner);return Task.CompletedTask;},OpenInventory=_=>Task.CompletedTask};
                    await new DungeonRewardBinder(new DungeonReward(map),new Locale(),services,()=>Task.CompletedTask).OpenAsync(life,receipt);
                    await Save("Mvp"+size.x);map.Require<GameButton>("arrange").onClick.Invoke();await Save("Arrange"+size.x);
                    var row=map.Require<ScrollRect>("rewardScroll").content.Cast<Transform>().First(t=>t.gameObject.activeSelf).GetComponent<BindingMap>();row.Require<GameButton>("button").onClick.Invoke();await Task.Delay(280);await Save("Unsellable"+size.x);
                    await Task.Delay(1600);map.Require<GameButton>("arrange").onClick.Invoke();map.Require<GameButton>("details").onClick.Invoke();await Task.Delay(750);
                    var stats=canvasRoot.GetComponentsInChildren<BindingMap>(true).Single(m=>m.name=="BattleResult");
                    await Save("StatsAll"+size.x);stats.Require<GameButton>("tab1").onClick.Invoke();await Task.Delay(350);await Save("StatsAmounts"+size.x);stats.Require<GameButton>("tab2").onClick.Invoke();await Task.Delay(350);await Save("StatsSupport"+size.x);
                    stats.Require<GameButton>("close").onClick.Invoke();await Save("StatsClosed"+size.x);
                    map.Require<RectTransform>("layout").gameObject.SetActive(false);var terminal=map.Require<BindingMap>("terminal");terminal.gameObject.SetActive(true);
                    foreach(string key in new[]{"leave","lobby","repeat","next"})terminal.Require<GameText>(key+"Label").text=new Locale().Resolve("dungeon."+key);
                    terminal.Require<GameText>("repeatCost").text="9/970";terminal.Require<GameText>("nextCost").text="10/970";await Save("Terminal"+size.x);
                }
                File.WriteAllText(Path.Combine(folder,"Fixture.json"),"{\"fixture\":\"synthetic receipt and battle contribution values; actual authored Reward, common controls, original character skeleton, BattlePartyStats and GameToast\",\"http\":false,\"saleCommitted\":false,\"audioHumanListening\":false,\"terminalBackdrop\":\"display-only result background; real field transition requires HTTP battle verification\"}\n");
                Cleanup();EditorApplication.Exit(0);
            }
            catch(Exception error){Debug.LogException(error);Cleanup();EditorApplication.Exit(1);}
        }
        static void ResetPage(Vector2Int size)
        {
            statistics?.Dispose();statistics=null;life?.Dispose();if(page)Object.DestroyImmediate(page);if(target){camera.targetTexture=null;target.Release();Object.DestroyImmediate(target);}
            target=new RenderTexture(size.x,size.y,24);camera.targetTexture=target;canvasRoot.GetComponent<CanvasScaler>().SendMessage("Update",SendMessageOptions.DontRequireReceiver);Canvas.ForceUpdateCanvases();life=new BindingScope(CancellationToken.None);
            page=Object.Instantiate(NameAssets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReward.prefab"),canvasRoot.transform,false);
        }
        static async Task ShowMvp(DungeonHeroDto hero,RawImage image,BindingScope owner)
        {
            var characters=global::AstralOath.Editor.TestCharacterArt.Open(owner);var source=await characters.AcquireSkeletonAsync(hero.templateId,CharacterSkeletonUse.Portrait,owner);owner.Token.ThrowIfCancellationRequested();
            var player=new HeroRosterPortrait(image,1024,true,60000,1.08f,0,matchSurfaceAspect:true);source.BeforeRelease(player.Dispose);
            if(!player.ShowSource(source.Value))throw new InvalidOperationException("The actual MVP skeleton source is required.");Canvas.willRenderCanvases+=player.Tick;owner.Add(()=>{Canvas.willRenderCanvases-=player.Tick;player.Dispose();});
        }
        static void OpenStatistics(BindingScope owner)
        {
            var data=new[]{new BattleContribution(13550,863,0,3,4,2,0,0),new BattleContribution(4773,1727,0,2,1,4,0,0),new BattleContribution(1820,143,3648,1,0,8,0,0),new BattleContribution(2280,143,0,1,0,0,0,0)};
            var units=heroes.Select((h,i)=>BattlePresentationWire.Unit(h.instanceId,new BattleCatalogData.HeroRow{id=h.templateId,nameKey=h.templateId},h.level,BattleElement.Fire,new BattleSlot(BattleSide.Ally,i+1),new BattleUnitForm("normal",h.templateId,Array.Empty<string>()),new BattleStats(100,1000,100,100),1000,0,new Dictionary<string,int>(),Array.Empty<BattleStatusSnapshot>(),0,0,0,false,false,data[i])).ToArray();
            var snapshot=BattlePresentationWire.Snapshot("StatsDisplayFixture",1,1,1,10,heroes[0].instanceId,BattleOutcome.AllyVictory,0,0,units);
            var transition=NameAssets.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            statistics=BattlePartyStats.Open(canvasRoot.transform,transition,snapshot,heroes.ToDictionary(h=>h.templateId+"_s",h=>h.face),()=>{statistics?.Dispose();statistics=null;});owner.Add(()=>{statistics?.Dispose();statistics=null;});
        }
        static DungeonHeroDto Hero(string id,int level,int maximum,int index)
        {
            var source=NameAssets.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset").heroes.Single(h=>h.id==id);
            return new DungeonHeroDto{instanceId="hero"+index,templateId=id,name=source.name,level=level,maxLevel=maximum,stars=maximum/10,elementId=source.elementId,role=source.role,element=source.element,face=global::AstralOath.Editor.TestCharacterArt.Thumb(id)};
        }
        static async Task Save(string name)
        {
            await Task.Delay(100);Canvas.ForceUpdateCanvases();Canvas.ForceUpdateCanvases();
            foreach(var native in Resources.FindObjectsOfTypeAll<Camera>())if(native!=camera&&native.targetTexture&&native.gameObject.scene==canvasRoot.scene)native.Render();camera.Render();
            var before=RenderTexture.active;RenderTexture.active=target;var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try{image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();File.WriteAllBytes(Path.Combine(folder,name+".png"),image.EncodeToPNG());}
            finally{Object.DestroyImmediate(image);RenderTexture.active=before;}
        }
        static void Cleanup(){statistics?.Dispose();statistics=null;life?.Dispose();life=null;if(page)Object.DestroyImmediate(page);if(canvasRoot)Object.DestroyImmediate(canvasRoot);if(camera)Object.DestroyImmediate(camera.gameObject);if(target){target.Release();Object.DestroyImmediate(target);}}
        [Serializable]sealed class Labels{public Label[] rows;}[Serializable]sealed class Label{public string key,text;}
        sealed class Locale:ILocaleService
        {
            readonly Dictionary<string,string> rows=JsonUtility.FromJson<Labels>(File.ReadAllText("Assets/Game/Modules/Dungeons/Configs/Labels.json")).rows.ToDictionary(r=>r.key,r=>r.text);
            public string TextLocale=>"zh-CN";public string VoiceLocale=>"ja-JP";public event Action TextChanged{add{}remove{}}public void SelectText(string value){}public void SelectVoice(string value){}public string Resolve(string key)=>rows.TryGetValue(key,out var value)?value:key;
        }
    }
}
