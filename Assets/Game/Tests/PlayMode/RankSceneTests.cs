#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class RankSceneTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        Scene original,uiScene,battleScene;
        GameObject uiRoot,apiRoot;
        IDisposable playback;
        BindingScope owner;

        [UnityTest,Timeout(15000)]
        public IEnumerator OverlayPlaybackSurvivesTransientBattleUnload()=>Check(false);
        [UnityTest,Timeout(15000)]
        public IEnumerator PersistentOverlaySurvivesTransientBattleUnload()=>Check(true);

        [UnityTest,Timeout(10000)]
        public IEnumerator PersistentUiSceneAcceptsAnUnparentedRoot()
        {
            PrepareUi(true);
            battleScene=SceneManager.CreateScene("RankApi"+Guid.NewGuid().ToString("N").Substring(0,6));
            Assert.That(SceneManager.SetActiveScene(battleScene),Is.True);
            apiRoot=new GameObject("RankSceneProbe"){hideFlags=HideFlags.HideAndDontSave};
            apiRoot.transform.position=new Vector3(11,12,13);
            var matrix=apiRoot.transform.localToWorldMatrix;
            Scene destination=uiRoot.scene;
            SceneManager.MoveGameObjectToScene(apiRoot,destination);
            Assert.That(apiRoot.scene,Is.EqualTo(destination));
            Assert.That(apiRoot.transform.parent,Is.Null);
            Assert.That(apiRoot.transform.localToWorldMatrix,Is.EqualTo(matrix));
            Save("Api",new JObject{["status"]="Passed",["uiScene"]=destination.name,["uiHandle"]=destination.handle,
                ["uiSceneLoaded"]=destination.isLoaded,["directMoveAccepted"]=true,["worldMatrixUnchanged"]=true});
            yield return null;
        }

        IEnumerator Check(bool persistent)
        {
            string variant=persistent?"Persistent":"Ordinary";
            PrepareUi(persistent);
            var output=new GameObject("RankSceneSurface",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
            output.transform.SetParent(uiRoot.transform,false);
            output.rectTransform.anchorMin=Vector2.zero;output.rectTransform.anchorMax=Vector2.one;
            output.rectTransform.offsetMin=output.rectTransform.offsetMax=Vector2.zero;
            // Keep the failing case from flooding the global Canvas callback before
            // recording the actual scene destruction. Re-enable the same renderer below.
            output.enabled=false;
            Scene destination=uiRoot.scene;
            battleScene=SceneManager.CreateScene("RankBattle"+Guid.NewGuid().ToString("N").Substring(0,6));
            Assert.That(SceneManager.SetActiveScene(battleScene),Is.True);
            var art=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<RankUpArt>("Assets/Game/Modules/FoundationDemo/Res/RankUp/RankUpArt.asset");
            var type=typeof(RankUp).Assembly.GetType("AstralOath.Client.FoundationDemo.RankUpPlayback",true);
            owner=new BindingScope(default);
            playback=(IDisposable)Activator.CreateInstance(type,Private,null,new object[]{art,output,70,owner},null);
            var stage=(GameObject)type.GetField("stage",Private).GetValue(playback);
            var camera=(Camera)type.GetField("camera",Private).GetValue(playback);
            var emblem=(ISkeletonPlayer)type.GetField("emblem",Private).GetValue(playback);
            var meshes=stage.GetComponentsInChildren<MeshFilter>(true);
            Assert.That(meshes.Length,Is.GreaterThanOrEqualTo(3));
            var world=stage.transform.localToWorldMatrix;
            var cameraLocal=camera.transform.localPosition;
            var record=new JObject{["status"]="BeforeUnload",["variant"]=variant,["uiScene"]=destination.name,["uiHandle"]=destination.handle,
                ["uiSceneLoaded"]=destination.isLoaded,["activeBattleHandle"]=battleScene.handle,["stageBeforeScene"]=stage.scene.name,
                ["stageBeforeHandle"]=stage.scene.handle,["meshCount"]=meshes.Length,["outputTemporarilyDisabledForObservation"]=true};
            Save(variant,record);
            // Match BattleOnlineLaunch: the return callback already constructed Rank,
            // then UnloadAsync selects home before unloading the previous battle scene.
            Assert.That(SceneManager.SetActiveScene(uiScene),Is.True);
            var unload=SceneManager.UnloadSceneAsync(battleScene);
            Assert.That(unload,Is.Not.Null);yield return unload;
            record["status"]="AfterUnload";record["stageSurvived"]=!!stage;record["cameraSurvived"]=!!camera;
            record["liveMeshes"]=meshes.Count(mesh=>mesh);record["uiSurvived"]=!!uiRoot;
            Save(variant,record);
            Assert.That(!!uiRoot,Is.True,"The UI still owns the open Rank overlay.");
            Assert.That(!!stage,Is.True,"An unrelated battle unload destroyed RankUpStage while its UI/scope remains open.");
            Assert.That(!!camera&&meshes.All(mesh=>mesh),Is.True,"The owned render tree must survive with the UI.");
            // Editor HideAndDontSave can mask an incorrect scene owner. Native
            // unload actually destroys that stage, so require the intended UI owner.
            record["stageAfterHandle"]=stage.scene.handle;
            record["stageOwnedByUiScene"]=stage.scene==destination;
            Save(variant,record);
            Assert.That(stage.scene,Is.EqualTo(destination),"The UI scene must own its unparented render stage.");
            Assert.That(stage.transform.parent,Is.Null,"Scene ownership must not parent this world-space rig to the Canvas.");
            Assert.That(stage.transform.localToWorldMatrix,Is.EqualTo(world));
            Assert.That(camera.transform.localPosition,Is.EqualTo(cameraLocal));
            output.enabled=true;uiRoot.GetComponent<Canvas>().enabled=true;
            yield return null;Canvas.ForceUpdateCanvases();
            yield return new WaitForSecondsRealtime(2.3f);Canvas.ForceUpdateCanvases();
            Assert.That(emblem.CurrentAnimation,Is.EqualTo("loop"));
            type.GetMethod("Step",Private).Invoke(playback,new object[]{.01f});
            var target=output.texture as RenderTexture;
            Assert.That(target&&target.IsCreated(),Is.True);
            int bright=Capture(target,variant);
            Assert.That(bright,Is.GreaterThan(Mathf.Max(20,target.width*target.height/5000)),"The surviving stage must still render real badge geometry.");
            record["brightUpperPixels"]=bright;record["animation"]=emblem.CurrentAnimation;
            owner.Dispose();yield return null;
            Assert.That(!stage&&!camera&&meshes.All(mesh=>!mesh),Is.True,"Closing the UI scope must release its persistent stage without orphans.");
            record["status"]="Passed";record["disposedWithoutOrphans"]=true;Save(variant,record);
        }

        void PrepareUi(bool persistent)
        {
            original=SceneManager.GetActiveScene();
            uiScene=SceneManager.CreateScene("RankUi"+Guid.NewGuid().ToString("N").Substring(0,6));
            Assert.That(SceneManager.SetActiveScene(uiScene),Is.True);
            uiRoot=new GameObject("RankSceneUi",typeof(RectTransform),typeof(Canvas));
            var canvas=uiRoot.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.enabled=false;
            if(persistent)Object.DontDestroyOnLoad(uiRoot);
        }

        static string Folder()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_RANK_SCENE_QA");
            if(string.IsNullOrWhiteSpace(folder))return null;
            if(!Path.IsPathRooted(folder))throw new InvalidDataException("Use an absolute Rank scene evidence directory.");
            Directory.CreateDirectory(folder);return folder;
        }
        static void Save(string variant,JObject row)
        {string folder=Folder();if(folder!=null)File.WriteAllText(Path.Combine(folder,variant+".json"),row.ToString());}
        static int Capture(RenderTexture target,string variant)
        {
            var previous=RenderTexture.active;var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=target;image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();
                string folder=Folder();if(folder!=null)File.WriteAllBytes(Path.Combine(folder,variant+".png"),image.EncodeToPNG());
                var pixels=image.GetPixels32();int bright=0;
                for(int y=target.height/2;y<target.height;y++)for(int x=target.width/4;x<target.width*3/4;x++)
                {var pixel=pixels[y*target.width+x];if(pixel.r>180&&pixel.g>180&&pixel.b>180)bright++;}
                return bright;
            }
            finally{RenderTexture.active=previous;Object.Destroy(image);}
        }

        [UnityTearDown]
        public IEnumerator ReleaseAllOwnedScenes()
        {
            if(original.IsValid()&&original.isLoaded)SceneManager.SetActiveScene(original);
            owner?.Dispose();playback?.Dispose();owner=null;playback=null;
            if(uiRoot)Object.Destroy(uiRoot);if(apiRoot)Object.Destroy(apiRoot);
            yield return null;
            if(battleScene.IsValid()&&battleScene.isLoaded)yield return SceneManager.UnloadSceneAsync(battleScene);
            if(uiScene.IsValid()&&uiScene.isLoaded)yield return SceneManager.UnloadSceneAsync(uiScene);
            uiRoot=null;apiRoot=null;battleScene=default;uiScene=default;
        }
    }
}
#endif
