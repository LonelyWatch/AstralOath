#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    public sealed class NativeAssetLifeTests
    {
        const string Avatar="Assets/Game/Common/Res/Prefab/PlayerAvatar.prefab",Artifact="Assets/Game/Modules/Home/Res/Prefab/ArtifactInventoryCard.prefab",Temp="Assets/Game/Tests/LifeTemp";
        static readonly Vector2 Canary=new Vector2(31.125f,17.75f);
        Dictionary<string,string> productionPins;
        [SetUp]public void FreezeProductionSources(){productionPins=new Dictionary<string,string>();foreach(string path in new[]{Avatar,Artifact,"Assets/Game/Common/Res/Prefab/NotificationBadge.prefab","Assets/Game/Common/Res/Prefab/EquipmentItemCard.prefab"})foreach(string extension in new[]{"",".meta"})productionPins.Add(path+extension,Hash(path+extension));}
        [TearDown]public void ProductionSourceBytesRemainUnchanged(){foreach(var pair in productionPins)Assert.That(Hash(pair.Key),Is.EqualTo(pair.Value),pair.Key);}
        [TestCase("Avatar"),TestCase("Artifact")]
        public void PersistentAssetKeepsSerializedRectsWhenNativeLayoutIsRequested(string kind)
        {
            string path=CreateFixture(kind);try
            {
                var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);var owner=Owner(asset,kind);Assert.That(EditorUtility.IsPersistent(owner),Is.True);Assert.That(asset.scene.IsValid(),Is.False);var target=Target(asset,kind);target.anchoredPosition=Canary;Assert.That(target.anchoredPosition,Is.EqualTo(Canary));var before=Snapshot(asset);Layout(owner);var after=Snapshot(asset);Save(kind,"Persistent",before,after,asset,owner);
                Assert.That(target.anchoredPosition,Is.EqualTo(Canary),"Native layout must not mutate loaded persistent asset; only scene/contents/stage objects are presentation owners.");Assert.That(JToken.DeepEquals(before,after),Is.True,"Every persistent Rect field remains bit-exact.");
            }
            finally{AssetDatabase.DeleteAsset(path);}
        }
        [TestCase("Avatar"),TestCase("Artifact")]
        public void SceneInstanceStillUpdatesNativeLayout(string kind)
        {var root=CreateScene(kind);try{Assert.That(root.scene.IsValid(),Is.True);Assert.That(EditorUtility.IsPersistent(root),Is.False);var before=Snapshot(root);AssertNative(root,kind);Save(kind,"Scene",before,Snapshot(root),root,Owner(root,kind));}finally{Object.DestroyImmediate(root);}}
        [TestCase("Avatar"),TestCase("Artifact")]
        public void PrefabContentsStillUpdatesNativeLayout(string kind)
        {string path=CreateFixture(kind);GameObject root=null;try{root=PrefabUtility.LoadPrefabContents(path);Assert.That(root.scene.IsValid(),Is.True);Assert.That(EditorUtility.IsPersistent(root),Is.False);var before=Snapshot(root);AssertNative(root,kind);Save(kind,"Contents",before,Snapshot(root),root,Owner(root,kind));}finally{if(root)PrefabUtility.UnloadPrefabContents(root);AssetDatabase.DeleteAsset(path);}}
        [TestCase("Avatar"),TestCase("Artifact")]
        public void ActualPrefabStageStillUpdatesNativeLayout(string kind)
        {
            Assert.That(StageUtility.GetCurrentStageHandle(),Is.EqualTo(StageUtility.GetMainStageHandle()));string path=CreateFixture(kind);PrefabStage stage=null;
            try{stage=PrefabStageUtility.OpenPrefab(path);Assert.That(stage,Is.Not.Null);var root=stage.prefabContentsRoot;Assert.That(root.scene.IsValid(),Is.True);Assert.That(EditorUtility.IsPersistent(root),Is.False);var before=Snapshot(root);AssertNative(root,kind);Save(kind,"Stage",before,Snapshot(root),root,Owner(root,kind));}
            finally{if(stage){var save=typeof(PrefabStage).GetMethod("SavePrefab",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,Type.EmptyTypes,null);if(save!=null)save.Invoke(stage,null);else PrefabUtility.SaveAsPrefabAsset(stage.prefabContentsRoot,path);StageUtility.GoToMainStage();}AssetDatabase.DeleteAsset(path);}
        }
        static string Source(string kind)=>kind=="Avatar"?Avatar:Artifact;
        static Component Owner(GameObject root,string kind)=>kind=="Avatar"?(Component)root.GetComponent<PlayerAvatarLayout>():root.GetComponent<ArtifactCardLayout>();
        static RectTransform Target(GameObject root,string kind)=>root.GetComponent<BindingMap>().Require<Image>(kind=="Avatar"?"portrait":"artifactCardPortrait").rectTransform;
        static void Layout(Component owner){Assert.That(owner,Is.Not.Null);var controller=(ILayoutController)owner;controller.SetLayoutHorizontal();controller.SetLayoutVertical();}
        static GameObject CreateScene(string kind)
        {var root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Source(kind)));root.name="NativeLifeFixture";var r=(RectTransform)root.transform;r.anchorMin=r.anchorMax=Vector2.one*.5f;r.sizeDelta=new Vector2(180,240);r.anchoredPosition=Vector2.zero;Layout(Owner(root,kind));return root;}
        static string CreateFixture(string kind)
        {if(!AssetDatabase.IsValidFolder(Temp))AssetDatabase.CreateFolder("Assets/Game/Tests","LifeTemp");string path=Temp+"/NativeLife"+Guid.NewGuid().ToString("N").Substring(0,10)+".prefab";var root=CreateScene(kind);try{Assert.That(PrefabUtility.SaveAsPrefabAsset(root,path),Is.Not.Null);}finally{Object.DestroyImmediate(root);}return path;}
        static void AssertNative(GameObject root,string kind)
        {var target=Target(root,kind);target.anchoredPosition=Canary;Layout(Owner(root,kind));Assert.That(target.anchoredPosition,Is.Not.EqualTo(Canary));Assert.That(target.rect.width,Is.GreaterThan(0));Assert.That(target.rect.height,Is.GreaterThan(0));Assert.That(Axis(target.anchorMin.x,target.anchorMax.x)&&Axis(target.anchorMin.y,target.anchorMax.y),Is.True);}
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static JArray Snapshot(GameObject root)
        {var all=new JArray();foreach(var r in root.GetComponentsInChildren<RectTransform>(true)){var values=new[]{r.anchorMin.x,r.anchorMin.y,r.anchorMax.x,r.anchorMax.y,r.anchoredPosition.x,r.anchoredPosition.y,r.sizeDelta.x,r.sizeDelta.y,r.pivot.x,r.pivot.y,r.localScale.x,r.localScale.y,r.localScale.z,r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w};all.Add(new JObject{["path"]=PathOf(root.transform,r),["bits"]=new JArray(values.Select(x=>BitConverter.ToInt32(BitConverter.GetBytes(x),0).ToString("X8")))});}return all;}
        static string PathOf(Transform root,Transform node){var list=new Stack<int>();for(;node!=root;node=node.parent)list.Push(node.GetSiblingIndex());return string.Join("/",list);}
        static void Save(string kind,string mode,JArray before,JArray after,GameObject root,Component owner)
        {string directory=Environment.GetEnvironmentVariable("ASTRAL_NATIVE_ASSET_LIFE");Assert.That(Path.IsPathRooted(directory),Is.True);Directory.CreateDirectory(directory);string file=Path.Combine(directory,kind+mode+".json");Assert.That(File.Exists(file),Is.False);File.WriteAllText(file,new JObject{["kind"]=kind,["mode"]=mode,["owner"]=owner.GetType().FullName,["sourceSHA"]=Hash(Source(kind)),["rootPersistent"]=EditorUtility.IsPersistent(root),["ownerPersistent"]=EditorUtility.IsPersistent(owner),["sceneValid"]=root.scene.IsValid(),["before"]=before,["after"]=after,["scope"]="Disposable exact originalAvatar/ArtifactCard clone only; persistent asset vs actualscene/PrefabContents/PrefabStage, original nativeILayoutController.8production files pinned unchanged. No Canvas/PNG/mesh/network/audio."}.ToString());}
        static string Hash(string path){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
