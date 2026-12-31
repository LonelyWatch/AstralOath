#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
using Assets=global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    // Actual prefab/Binder/Stage and native scene rendering. Only the accepted
    // opening snapshot/page rows are injected; this is not an HTTP battle test.
    public sealed class DungeonThemeCapture
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Vector2Int[] Sizes={new Vector2Int(2348,1320),new Vector2Int(2560,1080),new Vector2Int(1280,960)};
        Scene scene;BindingScope assetsOwner,pageOwner;IDisposable session;
        GameObject menuRoot,menuCameraRoot,page,eventRoot;
        static object Field(object target,string name)=>target.GetType().GetField(name,Members).GetValue(target);
        static object Call(object target,string name,params object[] args)=>target.GetType().GetMethod(name,Members).Invoke(target,args);
        static JObject Json(object value)=>JObject.FromObject(value,JsonSerializer.Create(new JsonSerializerSettings{ContractResolver=new CamelCasePropertyNamesContractResolver()}));
        static IEnumerator Done(Task task){while(!task.IsCompleted)yield return null;task.GetAwaiter().GetResult();}
        static string Title(string id)=>string.Concat(id.Split('_').Select(part=>char.ToUpperInvariant(part[0])+part.Substring(1)));

        // 无参数。返回 IEnumerator，按八种玩法的真实关卡编号验证菜单和战斗，背景资源仍只有七组。
        [UnityTest,Timeout(240000)]
        public IEnumerator EightTypesHaveActualMenuAndWorldFramesAtThreeAspectRatios()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_THEME_CAPTURE")??Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/DungeonRedo/ThemeNative"));
            Directory.CreateDirectory(output);
            var art=Assets.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
            var wave=Assets.LoadAssetAtPath<DungeonWaveArt>("Assets/Game/Modules/BattleScene/Configs/DungeonWaveArt.asset");
            var types=DungeonSelection.Categories.SelectMany(DungeonSelection.Types).ToArray();
            Assert.That(types,Has.Length.EqualTo(8));Assert.That(art.stageBackdrops,Has.Length.EqualTo(7));
            var requested=(Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_THEME_TYPES")??"")
                .Split(new[]{','},StringSplitOptions.RemoveEmptyEntries);
            Assert.That(requested.All(type=>types.Contains(type)),Is.True,"A capture may select only real configured types.");
            var selectedTypes=requested.Length==0?types:types.Where(requested.Contains).ToArray();
            string captureView=Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_THEME_VIEW")??"All";
            Assert.That(new[]{"All","Menu","World"},Does.Contain(captureView));
            Assert.That(types.Select(art.StageBackdrop).All(value=>value),Is.True);
            Assert.That(types.Select(art.StageBackdrop).Distinct().Count(),Is.EqualTo(7));
            var suffixes=new[]{"starter","1","10","20","30","40","50","60"};
            var ids=types.ToDictionary(type=>type,type=>suffixes.Select(suffix=>type+"_"+suffix).ToArray());
            var stages=types.ToDictionary(type=>type,type=>wave.ResolveStage(ids[type][0]));
            Assert.That(ids.Values.SelectMany(group=>group).Distinct().Count(),Is.EqualTo(64));
            Assert.That(types.All(type=>stages[type]!=null && ids[type].All(id=>wave.ResolveStage(id)==stages[type])),Is.True);
            Assert.That(stages["artifact_stone"],Is.SameAs(stages["accessory"]));
            Assert.That(stages.Values.All(value=>value.stageIds.Length==8),Is.True);
            Assert.That(stages.Values.SelectMany(value=>value.stageIds).Distinct().Count(),Is.EqualTo(56));
            Assert.That(stages["equipment"].coverViewport,Is.False);
            Assert.That(stages.Where(pair=>pair.Key!="equipment").All(pair=>pair.Value.coverViewport),Is.True);
            var locale=new Locale();var catalogAsset=Assets.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/BattleCatalog.json");
            var catalog=JsonConvert.DeserializeObject<BattleCatalogData>(catalogAsset.text);
            var monsterArt=Assets.LoadAssetAtPath<BattleMonsterAssets>("Assets/Game/Modules/BattleScene/Configs/BattleMonsterAssets.asset");
            var monsters=new BattleMonsterCatalog(JsonConvert.DeserializeObject<BattleMonsterCatalog.Data>(monsterArt.catalog.text));
            SceneManager.sceneLoaded+=DisableOffline;
            scene=BattleScenePreviewTests.LoadPlayerOpeningScene();yield return null;
            var host=scene.GetRootGameObjects().Select(root=>root.GetComponent<BattleHudPreview>()).Single(value=>value);
            assetsOwner=new BindingScope(CancellationToken.None);
            if(!Object.FindObjectsOfType<AudioListener>().Any(value=>value.isActiveAndEnabled))
            {var listener=new GameObject("ThemeAudioListener",typeof(AudioListener));SceneManager.MoveGameObjectToScene(listener,scene);}
            var providerType=typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattlePreviewAssets",true);
            host.BindRosterAssets((IAssetService)Activator.CreateInstance(providerType,Members,null,new[]{Field(host,"rosterIndex")},null),assetsOwner);
            var transitions=Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            using var sha=SHA256.Create();string digest=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(catalogAsset.text.TrimStart('\ufeff').Replace("\r\n","\n")))).Replace("-","");
            var sessionType=typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession",true);
            var mode=Enum.Parse(sessionType.Assembly.GetType("AstralOath.Client.BattleScene.OnlineBattleMode"),"Dungeon");
            var captures=new List<object>();
            foreach(string type in captureView=="Menu"?Array.Empty<string>():selectedTypes)
            {
                var guards=Enumerable.Range(1,3).Select(slot=>BattleUnit.CreateMonster("theme-enemy-"+slot,monsters.GetDefinition("skeleton_d_n_mon1"),
                    new BattleSlot(BattleSide.Enemy,slot),10,MonsterRank.Normal,new BattleStats(1,5000,0,1,0,15000,0,0))).ToArray();
                var allies=new[]{"c1001","c1002","c1005","c2007"}.Select(id=>new BattleOwnedHero(id,60,6,6)).ToArray();
                var match=BattlePreviewFactory.CreateOwnedEncounter("theme-"+type,73,catalog,allies,guards,monsters:monsters,
                    waves:new[]{new BattleWaveDefinition("theme",guards,false)});
                session=(IDisposable)Activator.CreateInstance(sessionType,Members,null,new object[]{new Uri("http://127.0.0.1:1"),match.Snapshot.BattleId,match.Snapshot.BattleId,"fixture-rules","fixture",true,mode,digest},null);
                sessionType.GetField("nextPoll",Members).SetValue(session,float.MaxValue);
                var accepted=new JObject{["contentHash"]="fixture-rules",["snapshot"]=Json(match.Snapshot),["events"]=new JArray(match.OpeningEvents.Select(Json)),["snapshotReset"]=false};
                var display=(BattleCatalogData)Call(host,"AcceptOnlineSnapshot",session,(accepted,0d,0d));
                yield return Done((Task)Call(host,"ConfigureOnlineRosterAsync",match.Snapshot,assetsOwner.Token));
                string stageId=ids[type][1];
                Call(host,"SetDungeonUi",new DungeonBattleUi(locale.Resolve("dungeon.type."+type),_=>Task.CompletedTask,_=>Task.CompletedTask,stageId));
                Call(host,"PrepareOnline",session,transitions,display);Call(host,"FinishOnlineEntry");
                yield return new WaitForSecondsRealtime(.35f);
                for(int size=0;size<Sizes.Length;size++)
                {
                    string name="World"+Title(type)+(char)('A'+size);var pixels=Sizes[size];
                    yield return BattleActionFeedbackVisualTests.CaptureScene(scene,name,output,pixels.x,pixels.y);
                    captures.Add(new{file=name+".png",kind="actual-world-scene",typeId=type,stageId,stageArt=stages[type].id,width=pixels.x,height=pixels.y});
                }
                Call(host,"ClearBinding");session.Dispose();session=null;yield return null;
            }
            // The scene's real world owner has finished. Hide it before a separate
            // actual menu Canvas so no battle fragment leaks through a UI capture.
            foreach(var root in scene.GetRootGameObjects())root.SetActive(false);
            SceneManager.SetActiveScene(scene);
            menuRoot=new GameObject("ThemeMenuCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            menuCameraRoot=new GameObject("ThemeMenuCamera",typeof(Camera));eventRoot=new GameObject("ThemeMenuEvents",typeof(EventSystem));
            var camera=menuCameraRoot.GetComponent<Camera>();camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.01f,.02f,.04f);
            camera.nearClipPlane=.1f;camera.farClipPlane=100;
            var canvas=menuRoot.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
            var scaler=menuRoot.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
            var ranks=new[]{1,1,10,20,30,40,50,60};
            var pageData=new DungeonPageDto{revision=1,rank=70,energy=200,naturalEnergyCap=120,
                stages=types.SelectMany(type=>ids[type].Select((id,index)=>new DungeonStageDto{
                    id=id,typeId=type,difficulty=index,displayName=index==0?"入门":"难度"+index,
                    unlockRank=ranks[index],unlocked=true,cleared=index==0,battleAvailable=true,equipmentAvailable=true,energyCost=8})).ToArray()};
            foreach(string type in captureView=="World"?Array.Empty<string>():selectedTypes)
            for(int size=0;size<Sizes.Length;size++)
            {
                var pixels=Sizes[size];pageOwner=new BindingScope(CancellationToken.None);
                page=Object.Instantiate(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonMenu.prefab"),menuRoot.transform,false);
                var services=new DungeonUiServices{Art=art,ReadPage=_=>Task.FromResult(pageData),BindHeader=(header,_)=>{
                    AccountHeader.ShowPage(header,AccountHeaderPage.Hero);AccountHeader.Amount(header,"energy",200,120);AccountHeader.Amount(header,"gold",50000);AccountHeader.Amount(header,"crystals",1000);}};
                Func<Task> opening=()=>new DungeonMenuBinder(new DungeonMenu(page.GetComponent<BindingMap>()),locale,services,(_,__)=>Task.CompletedTask,()=>Task.CompletedTask)
                    .OpenAsync(pageOwner,pageData.stages.First(stage=>stage.typeId==type));
                string name="Menu"+Title(type)+(char)('A'+size);
                yield return MenuShot(camera,canvas,scaler,pixels,Path.Combine(output,name+".png"),opening);
                var scroll=page.GetComponent<BindingMap>().Require<ScrollRect>("typeScroll");
                var selectedCard=scroll.content.GetComponentsInChildren<BindingMap>()
                    .Single(row=>row.Require<GameObject>("selected").activeSelf);
                var corners=new Vector3[4];selectedCard.Require<Image>("art").rectTransform.GetWorldCorners(corners);
                foreach(var corner in corners)
                {
                    float y=scroll.viewport.InverseTransformPoint(corner).y;
                    Assert.That(y,Is.InRange(scroll.viewport.rect.yMin-.75f,scroll.viewport.rect.yMax+.75f),name+": actual screenshot selected portrait is fully visible.");
                }
                var selected=page.GetComponent<BindingMap>().Require<Image>("categoryArt");
                Assert.That(selected.sprite,Is.SameAs(art.StageBackdrop(type)));
                Assert.That(selected.GetComponent<AspectRatioFitter>().aspectRatio,Is.EqualTo(selected.sprite.rect.width/selected.sprite.rect.height).Within(.0001f));
                captures.Add(new{file=name+".png",kind="actual-menu-prefab-binder",typeId=type,width=pixels.x,height=pixels.y,sprite=Assets.GetAssetPath(selected.sprite)});
                pageOwner.Dispose();pageOwner=null;Object.Destroy(page);page=null;yield return null;
            }
            Assert.That(captures.Count,Is.EqualTo(selectedTypes.Length*Sizes.Length*(captureView=="All"?2:1)));
            File.WriteAllText(Path.Combine(output,"Fixture.json"),JsonConvert.SerializeObject(new{mode="Actual Prefab/Binder/Stage/Scene; injected accepted snapshot and page rows; no HTTP, no whole-game claim",
                captions="Difficulty captions and costs mirror the 8-energy catalog; stage IDs resolve through the runtime WaveArt lookup",
                selectedTypes,captureView,captures},Formatting.Indented));
        }

        static IEnumerator MenuShot(Camera camera,Canvas canvas,CanvasScaler scaler,Vector2Int size,string file,Func<Task> opening)
        {
            var target=RenderTexture.GetTemporary(size.x,size.y,24);var active=RenderTexture.active;Texture2D image=null;
            try
            {
                camera.targetTexture=target;camera.aspect=size.x/(float)size.y;scaler.enabled=false;
                canvas.scaleFactor=Mathf.Min(size.x/1920f,size.y/1080f);Canvas.ForceUpdateCanvases();yield return null;
                // Reveal uses the viewport, so establish this capture's real size before opening.
                yield return Done(opening());
                Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;
                image=new Texture2D(size.x,size.y,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,size.x,size.y),0,0);image.Apply();File.WriteAllBytes(file,image.EncodeToPNG());
            }
            finally{camera.targetTexture=null;RenderTexture.active=active;RenderTexture.ReleaseTemporary(target);if(image)Object.Destroy(image);}
        }
        void DisableOffline(Scene loaded,LoadSceneMode mode)
        {
            if(loaded.path!=BattleOnlineLaunch.ScenePath)return;SceneManager.sceneLoaded-=DisableOffline;
            foreach(var root in loaded.GetRootGameObjects()){var host=root.GetComponent<BattleHudPreview>();if(host)host.AutoStartBattle=false;}
        }
        [UnityTearDown]public IEnumerator Cleanup()
        {
            SceneManager.sceneLoaded-=DisableOffline;pageOwner?.Dispose();pageOwner=null;
            if(scene.IsValid()&&scene.isLoaded)yield return SceneManager.UnloadSceneAsync(scene);
            assetsOwner?.Dispose();assetsOwner=null;session?.Dispose();session=null;
        }
        sealed class Locale:ILocaleService
        {
            [Serializable]sealed class Texts{public Row[] rows;}[Serializable]sealed class Row{public string key,text;}
            readonly Dictionary<string,string> rows=new Dictionary<string,string>(StringComparer.Ordinal);
            public Locale(){foreach(string path in new[]{"Assets/Game/Modules/Arena/Configs/ArenaZhHans.json","Assets/Game/Modules/Dungeons/Configs/Labels.json"})
                foreach(var row in JsonUtility.FromJson<Texts>(Assets.LoadAssetAtPath<TextAsset>(path).text).rows)rows[row.key]=row.text;}
            public string TextLocale=>"zh-CN";public string VoiceLocale=>"ja-JP";public event Action TextChanged{add{}remove{}}
            public void SelectText(string locale){}public void SelectVoice(string locale){}public string Resolve(string key)=>rows.TryGetValue(key,out var text)?text:key;
        }
    }
}
#endif
