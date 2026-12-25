using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    // Actual HeroInformation and original MonsterArt; level and entry navigation are display fixtures.
    public static class DungeonEnemyCapture
    {
        static GameObject root,page;static Camera camera;static RenderTexture target;static BindingScope scope;static string folder;
        // 跨帧拍摄时编辑器会清理新场景未引用的资产，整组截图结束再释放两个索引。
        static MonsterArtIndex index;
        static HomeHeroArt glyphs;
        // 无参数，返回 void。进入编辑器后延迟一帧拍摄怪物详情。
        public static void Run()=>EditorApplication.delayCall+=Capture;
        // 无参数，返回 void。读取实际怪物目录，按各自属性采集首领和普通敌人的详情与技能面板。
        static async void Capture()
        {
            try
            {
                var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-dungeon-enemy-root");if(at<0||at+1>=args.Length)throw new ArgumentException("Explicit enemy capture root required.");folder=Path.GetFullPath(args[at+1]);Directory.CreateDirectory(folder);EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                root=new GameObject("EnemyCapture",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));new GameObject("CaptureEvents",typeof(EventSystem));var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;
                camera=new GameObject("CaptureCamera",typeof(Camera)).GetComponent<Camera>();camera.orthographic=true;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.02f,.015f,.01f);camera.nearClipPlane=.1f;camera.farClipPlane=100;canvas.worldCamera=camera;canvas.planeDistance=1;
                var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
                index=AssetDatabase.LoadAssetAtPath<MonsterArtIndex>("Assets/Game/Modules/CharacterPresentation/Res/Monsters/Prepared/MonsterArtIndex.asset");if(!index)throw new InvalidOperationException("Generate the actual original monster index first.");
                glyphs=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");var copy=new Locale(index.texts);var registry=new UIViewRegistry();registry.Register<HeroInformation>();var assets=new CaptureAssets();
                var method=AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name=="AstralOath.Client.FoundationDemo").GetType("AstralOath.Client.FoundationDemo.StartupNavigation").GetMethod("BindDungeonEnemyDetails",BindingFlags.Static|BindingFlags.NonPublic);
                var enemies = Newtonsoft.Json.Linq.JObject.Parse(index.catalog.text)["definitions"]
                    .Where(row => ((string)row["id"]).StartsWith("spirit_", StringComparison.Ordinal) || (string)row["id"]=="skeleton_d_n_mon1")
                    .ToDictionary(row => (string)row["id"], row => (string)row["element"]);
                foreach(var size in new[]{new Vector2Int(2348,1320),new Vector2Int(2560,1080),new Vector2Int(1280,960)})
                {
                    target=new RenderTexture(size.x,size.y,24);target.Create();camera.targetTexture=target;
                    foreach(var id in enemies.Keys)
                    {
                        scope=new BindingScope(default);var view=await registry.CreateAsync<HeroInformation>(assets,root.transform,scope);view.UseContainerTransition();page=view.Root;var map=page.GetComponent<BindingMap>();var monster=index.Find(id);method.Invoke(null,new object[]{view,monster,10,enemies[id],glyphs,copy,scope,(Action)(()=>{})});
                        await Save(id+size.x);var skill=map.Require<GameButton>("skill0").GetComponent<GameLongPress>();skill.Held?.Invoke();await Save(id+"Skill"+size.x);skill.Cancel();scope.Dispose();scope=null;if(page)Object.DestroyImmediate(page);page=null;
                    }
                    camera.targetTexture=null;target.Release();Object.DestroyImmediate(target);target=null;
                }
                File.WriteAllText(Path.Combine(folder,"Capture.json"),"{\"fixture\":true,\"actualHeroInformationPrefab\":true,\"actualMonsterMetadataAndPortrait\":true,\"actualInspectionPanel\":true,\"levelFixture\":10,\"httpEntryVerified\":false,\"humanAudioReviewed\":false}");Cleanup();EditorApplication.Exit(0);
            }
            catch(Exception error){Debug.LogException(error);Cleanup();EditorApplication.Exit(1);}
        }
        // name（string）为不含扩展名的截图名。返回 Task，在静态立绘和最终 UI 均可见并保存后完成。
        static async Task Save(string name)
        {
            await Task.Delay(320,scope.Token);
            Canvas.ForceUpdateCanvases();
            Canvas.ForceUpdateCanvases();
            // 详情使用一次性离屏相机。重绘已经隐藏的舞台会擦除静态立绘，实际页面只渲染主相机。
            camera.Render();
            var portrait=page.GetComponent<BindingMap>().Require<RawImage>("animated");
            if (!portrait.isActiveAndEnabled || !(portrait.texture is RenderTexture surface))
                throw new InvalidOperationException("Missing enemy preview surface: "+name);
            var prior=RenderTexture.active;
            var pixels=new Texture2D(surface.width,surface.height,TextureFormat.RGBA32,false);
            var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=surface;
                pixels.ReadPixels(new Rect(0,0,surface.width,surface.height),0,0);
                if (pixels.GetPixels32().Count(p=>p.a>64)<surface.width*surface.height/100)
                    throw new InvalidOperationException("Empty enemy portrait: "+name);
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(folder,name+".png"),image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=prior;
                Object.DestroyImmediate(pixels);
                Object.DestroyImmediate(image);
            }
        }
        // 无参数，返回 void。在正常完成或异常退出时，清理临时摄像机、纹理、面板及索引引用。
        static void Cleanup(){scope?.Dispose();scope=null;if(page)Object.DestroyImmediate(page);if(root)Object.DestroyImmediate(root);if(camera)Object.DestroyImmediate(camera.gameObject);if(target){target.Release();Object.DestroyImmediate(target);}index=null;glyphs=null;}
        sealed class CaptureAssets:IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope owner)where T:Object
            {owner.Token.ThrowIfCancellationRequested();if(address!=HeroInformation.Address)throw new ArgumentException("Unexpected enemy capture asset address.");var value=AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Home/Res/Prefab/HeroInformation.prefab");return Task.FromResult(value?value:throw new InvalidOperationException("Missing actual HeroInformation source."));}
        }
        [Serializable]sealed class Texts{public Row[] rows;}[Serializable]sealed class Row{public string key,text;}[Serializable]sealed class Messages{public Message[] messages;}[Serializable]sealed class Message{public string key,zhCn;}
        sealed class Locale:ILocaleService
        {
            readonly Dictionary<string,string> labels=new Dictionary<string,string>();
            public Locale(TextAsset source){foreach(string p in new[]{"Assets/Game/Modules/Arena/Configs/ArenaZhHans.json","Assets/Game/Modules/Dungeons/Configs/Labels.json"})foreach(var row in JsonUtility.FromJson<Texts>(File.ReadAllText(p)).rows)labels[row.key]=row.text;foreach(var row in JsonUtility.FromJson<Messages>(source.text).messages)labels[row.key]=row.zhCn;}
            public string TextLocale=>"zh-CN";public string VoiceLocale=>"ja-JP";public event Action TextChanged{add{}remove{}}public void SelectText(string s){}public void SelectVoice(string s){}public string Resolve(string key)=>string.IsNullOrEmpty(key)?"":labels.TryGetValue(key,out var text)?text:throw new KeyNotFoundException(key);
        }
    }
}
