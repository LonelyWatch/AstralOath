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
using Object=UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    public sealed class CardAssetLifeTests
    {
        const string Source="Assets/Game/Common/Res/Prefab/EquipmentItemCard.prefab";
        const string Temp="Assets/Game/Tests/LifeTemp";
        static readonly Vector2 Canary=new Vector2(31.125f,17.75f);
        Dictionary<string,string> productionPins;
        [SetUp]public void FreezeProductionSources(){productionPins=new Dictionary<string,string>();foreach(string name in new[]{"EquipmentItemCard","NotificationBadge","PlayerAvatar"})foreach(string extension in new[]{".prefab",".prefab.meta"}){string path="Assets/Game/Common/Res/Prefab/"+name+extension;productionPins.Add(path,Hash(path));}}
        [TearDown]public void ProductionSourceBytesRemainUnchanged(){foreach(var pair in productionPins)Assert.That(Hash(pair.Key),Is.EqualTo(pair.Value),pair.Key);}

        [Test]public void PersistentCardAssetKeepsItsSerializedRectsWhenLayoutIsRequested()
        {
            string path=CreateFixture();try
            {
                var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);var owner=asset.GetComponent<EquipmentCardLayout>();Assert.That(EditorUtility.IsPersistent(owner),Is.True);Assert.That(asset.scene.IsValid(),Is.False);
                var icon=asset.GetComponent<BindingMap>().Require<UnityEngine.UI.Image>("icon").rectTransform;icon.anchoredPosition=Canary;Assert.That(icon.anchoredPosition,Is.EqualTo(Canary),"Persistent fixture canary must be present before the layout request");
                var before=Snapshot(asset);owner.SetLayoutHorizontal();owner.SetLayoutVertical();var after=Snapshot(asset);Save("Persistent",before,after,asset);
                Assert.That(icon.anchoredPosition,Is.EqualTo(Canary),"A layout request must not overwrite a loaded persistent asset; native caches otherwise become prefab overrides at import/shutdown.");Assert.That(JToken.DeepEquals(before,after),Is.True,"All persistent Rect fields must remain bit-exact.");
            }
            finally{AssetDatabase.DeleteAsset(path);}
        }
        [Test]public void SceneInstanceStillUpdatesItsNativeCardLayout()
        {
            string sourceHash=Hash(Source);var root=CreateScene();try{Assert.That(root.scene.IsValid(),Is.True);Assert.That(EditorUtility.IsPersistent(root),Is.False);var before=Snapshot(root);AssertNativeLayout(root);Save("Scene",before,Snapshot(root),root);}
            finally{Object.DestroyImmediate(root);Assert.That(Hash(Source),Is.EqualTo(sourceHash));}
        }
        [Test]public void PrefabContentsStillUpdatesItsNativeCardLayout()
        {
            string path=CreateFixture();GameObject root=null;try{root=PrefabUtility.LoadPrefabContents(path);Assert.That(root.scene.IsValid(),Is.True);Assert.That(EditorUtility.IsPersistent(root),Is.False);var before=Snapshot(root);AssertNativeLayout(root);Save("Contents",before,Snapshot(root),root);}
            finally{if(root)PrefabUtility.UnloadPrefabContents(root);AssetDatabase.DeleteAsset(path);}
        }
        [Test]public void PrefabStageStillUpdatesItsNativeCardLayout()
        {
            Assert.That(StageUtility.GetCurrentStageHandle(),Is.EqualTo(StageUtility.GetMainStageHandle()),"Run the isolated lifecycle fixture from the main stage.");string path=CreateFixture();PrefabStage stage=null;
            try
            {
                stage=PrefabStageUtility.OpenPrefab(path);Assert.That(stage,Is.Not.Null);var root=stage.prefabContentsRoot;Assert.That(root.scene.IsValid(),Is.True);Assert.That(EditorUtility.IsPersistent(root),Is.False);var before=Snapshot(root);AssertNativeLayout(root);Save("Stage",before,Snapshot(root),root);
            }
            finally
            {
                if(stage)
                {
                    // Save only this disposable fixture, avoiding an unsaved-stage confirmation in batchmode.
                    var save=typeof(PrefabStage).GetMethod("SavePrefab",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,Type.EmptyTypes,null);
                    if(save!=null)save.Invoke(stage,null);else PrefabUtility.SaveAsPrefabAsset(stage.prefabContentsRoot,path);
                    StageUtility.GoToMainStage();
                }
                AssetDatabase.DeleteAsset(path);
            }
        }
        static GameObject CreateScene()
        {
            var root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Source));root.name="CardLifeFixture";var r=(RectTransform)root.transform;r.anchorMin=r.anchorMax=Vector2.one*.5f;r.sizeDelta=new Vector2(180,240);r.anchoredPosition=Vector2.zero;root.GetComponent<EquipmentCardLayout>().SetLayoutHorizontal();root.GetComponent<EquipmentCardLayout>().SetLayoutVertical();return root;
        }
        static string CreateFixture()
        {
            if(!AssetDatabase.IsValidFolder(Temp))AssetDatabase.CreateFolder("Assets/Game/Tests","LifeTemp");string path=Temp+"/CardLife"+Guid.NewGuid().ToString("N").Substring(0,12)+".prefab";var root=CreateScene();try{Assert.That(PrefabUtility.SaveAsPrefabAsset(root,path),Is.Not.Null);}finally{Object.DestroyImmediate(root);}return path;
        }
        static void AssertNativeLayout(GameObject root)
        {
            var owner=root.GetComponent<EquipmentCardLayout>();var icon=root.GetComponent<BindingMap>().Require<UnityEngine.UI.Image>("icon").rectTransform;icon.anchoredPosition=Canary;owner.SetLayoutHorizontal();owner.SetLayoutVertical();Assert.That(icon.anchoredPosition,Is.Not.EqualTo(Canary));
            var size=((RectTransform)root.transform).rect.size;var art=owner.SquareArtwork?size:new Vector2(size.x,size.y*(86f/111f));var inset=art*(6f/96f);Assert.That(Vector2.Distance(icon.offsetMin,inset),Is.LessThanOrEqualTo(.0001f));Assert.That(Vector2.Distance(icon.offsetMax,-inset),Is.LessThanOrEqualTo(.0001f));
        }
        static JArray Snapshot(GameObject root)
        {
            var all=new JArray();foreach(var r in root.GetComponentsInChildren<RectTransform>(true))
            {var values=new[]{r.anchorMin.x,r.anchorMin.y,r.anchorMax.x,r.anchorMax.y,r.anchoredPosition.x,r.anchoredPosition.y,r.sizeDelta.x,r.sizeDelta.y,r.pivot.x,r.pivot.y,r.localScale.x,r.localScale.y,r.localScale.z,r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w};all.Add(new JObject{["path"]=PathOf(root.transform,r),["bits"]=new JArray(values.Select(x=>BitConverter.ToInt32(BitConverter.GetBytes(x),0).ToString("X8")))});}return all;
        }
        static string PathOf(Transform root,Transform node){var list=new Stack<int>();for(;node!=root;node=node.parent)list.Push(node.GetSiblingIndex());return string.Join("/",list);}
        static void Save(string mode,JArray before,JArray after,GameObject root)
        {
            string directory=Environment.GetEnvironmentVariable("ASTRAL_CARD_ASSET_LIFE");Assert.That(Path.IsPathRooted(directory),Is.True);Directory.CreateDirectory(directory);string file=Path.Combine(directory,mode+".json");Assert.That(File.Exists(file),Is.False);File.WriteAllText(file,new JObject{["mode"]=mode,["sourceSHA"]=Hash(Source),["rootPersistent"]=EditorUtility.IsPersistent(root),["ownerPersistent"]=EditorUtility.IsPersistent(root.GetComponent<EquipmentCardLayout>()),["sceneValid"]=root.scene.IsValid(),["before"]=before,["after"]=after,["scope"]="Disposable original-card clone/prefab only; actual persistent,normal scene,PrefabContents andPrefabStage. Direct native layout request; no Canvas/PNG/mesh/network/audio. Original source asset is never edited."}.ToString());
        }
        static string Hash(string path){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
