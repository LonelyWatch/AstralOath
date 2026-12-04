#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    public sealed class CardImportProbe:AssetPostprocessor
    {
        const string Source="Assets/Game/Common/Res/Prefab/EquipmentItemCard.prefab";
        const string Temp="Assets/Game/Tests/LifeTemp";
        static readonly Vector2 Canary=new Vector2(31.125f,17.75f);
        static string armedPath;
        static readonly List<JObject> observed=new List<JObject>();

        void OnPostprocessPrefab(GameObject root)
        {
            if(string.IsNullOrEmpty(armedPath)||assetPath!=armedPath)return;
            var owner=root.GetComponent<EquipmentCardLayout>();if(!owner)throw new InvalidDataException("Disposable import lost its original card owner.");
            var outline=root.GetComponent<BindingMap>().Require<UnityEngine.UI.Image>("highlight").rectTransform;
            var rects=root.GetComponentsInChildren<RectTransform>(true);var original=rects.Select(r=>new Pose(r)).ToArray();
            var stage=PrefabStageUtility.GetPrefabStage(root);
            var item=new JObject{
                ["path"]=assetPath,["ownerPersistent"]=EditorUtility.IsPersistent(owner),["rootPersistent"]=EditorUtility.IsPersistent(root),["outlinePersistent"]=EditorUtility.IsPersistent(outline),
                ["sceneValid"]=root.scene.IsValid(),["sceneName"]=root.scene.name??"",["sceneHandle"]=root.scene.handle,["prefabStage"]=stage!=null,["partOfPrefabAsset"]=PrefabUtility.IsPartOfPrefabAsset(root),["partOfPrefabInstance"]=PrefabUtility.IsPartOfPrefabInstance(root),
                ["rootHideFlags"]=root.hideFlags.ToString(),["ownerHideFlags"]=owner.hideFlags.ToString(),["rootSize"]=new JArray(((RectTransform)root.transform).rect.width,((RectTransform)root.transform).rect.height),["originalOutline"]=V(outline.anchoredPosition),["before"]=Snapshot(root),["stack"]=Environment.StackTrace};
            try
            {
                outline.anchoredPosition=Canary;item["canaryInstalled"]=V(outline.anchoredPosition);
                owner.SetLayoutHorizontal();owner.SetLayoutVertical();
                item["afterCanary"]=V(outline.anchoredPosition);item["after"]=Snapshot(root);
            }
            finally
            {
                // The witness belongs only to this disposable importer object; do not
                // persist its canary or layout cache into even the scratch source.
                foreach(var pose in original)pose.Restore();
                item["restored"]=Snapshot(root);observed.Add(item);
            }
        }

        [Test]public void PersistentImporterKeepsItsSerializedChildren()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_CARD_IMPORT_QA");Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            Assert.That(string.IsNullOrEmpty(armedPath),Is.True);var pins=new Dictionary<string,string>();foreach(string source in new[]{"EquipmentItemCard","NotificationBadge","PlayerAvatar"})foreach(string ext in new[]{".prefab",".prefab.meta"}){string p="Assets/Game/Common/Res/Prefab/"+source+ext;pins.Add(p,Hash(p));}
            if(!AssetDatabase.IsValidFolder(Temp))AssetDatabase.CreateFolder("Assets/Game/Tests","LifeTemp");
            string fixture=Temp+"/CardImport"+Guid.NewGuid().ToString("N").Substring(0,8)+".prefab";observed.Clear();
            try
            {
                armedPath=fixture;Assert.That(AssetDatabase.CopyAsset(Source,fixture),Is.True);AssetDatabase.ImportAsset(fixture,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
                Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"Importer.json"),new JObject{["fixture"]=fixture,["observed"]=new JArray(observed),["sourceHashes"]=JObject.FromObject(pins),["scope"]="Actual AssetPostprocessor.OnPostprocessPrefab temporary import objects. Direct original EquipmentCardLayout request with a disposable outline canary, followed by full Rect restoration. Original production prefabs/Meta are never written. Not a scene/PrefabContents/PrefabStage replacement or geometry pass."}.ToString());
                Assert.That(observed.Count,Is.GreaterThan(0),"The real import callback must execute before any lifecycle claim.");
                foreach(var item in observed)
                {
                    Assert.That(item["ownerPersistent"].Value<bool>(),Is.True,"Actual OnPostprocessPrefab objects are already registered persistent assets; this is a late-phase positive control.");
                    Assert.That(item["sceneValid"].Value<bool>(),Is.False,"The observed persistent import object has no scene owner.");
                    Assert.That(item["prefabStage"].Value<bool>(),Is.False);
                    Assert.That(item["rootSize"][0].Value<float>(),Is.GreaterThan(0));Assert.That(item["rootSize"][1].Value<float>(),Is.GreaterThan(0));
                    Assert.That(item["canaryInstalled"][0].Value<float>(),Is.EqualTo(Canary.x));Assert.That(item["canaryInstalled"][1].Value<float>(),Is.EqualTo(Canary.y));
                    Assert.That(item["afterCanary"][0].Value<float>(),Is.EqualTo(Canary.x),"A temporary asset-import card has no scene owner; its layout must not overwrite serialized child data.");Assert.That(item["afterCanary"][1].Value<float>(),Is.EqualTo(Canary.y));
                    Assert.That(JToken.DeepEquals(item["before"],item["restored"]),Is.True,"The witness must restore every scratch Rect bit.");
                }
            }
            finally
            {
                armedPath=null;if(AssetDatabase.LoadAssetAtPath<GameObject>(fixture))AssetDatabase.DeleteAsset(fixture);
                foreach(var pair in pins)Assert.That(Hash(pair.Key),Is.EqualTo(pair.Value),"Production source changed: "+pair.Key);
            }
        }
        sealed class Pose
        {
            readonly RectTransform rect;readonly Vector2 min,max,position,size,pivot;readonly Vector3 scale;readonly Quaternion rotation;
            internal Pose(RectTransform r){rect=r;min=r.anchorMin;max=r.anchorMax;position=r.anchoredPosition;size=r.sizeDelta;pivot=r.pivot;scale=r.localScale;rotation=r.localRotation;}
            internal void Restore(){rect.anchorMin=min;rect.anchorMax=max;rect.pivot=pivot;rect.sizeDelta=size;rect.anchoredPosition=position;rect.localScale=scale;rect.localRotation=rotation;}
        }
        static JArray V(Vector2 v)=>new JArray(v.x,v.y);
        static JArray Snapshot(GameObject root)
        {
            var result=new JArray();foreach(var r in root.GetComponentsInChildren<RectTransform>(true)){var v=new[]{r.anchorMin.x,r.anchorMin.y,r.anchorMax.x,r.anchorMax.y,r.anchoredPosition.x,r.anchoredPosition.y,r.sizeDelta.x,r.sizeDelta.y,r.pivot.x,r.pivot.y,r.localScale.x,r.localScale.y,r.localScale.z,r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w};result.Add(new JObject{["path"]=Address(root.transform,r),["bits"]=new JArray(v.Select(x=>BitConverter.ToInt32(BitConverter.GetBytes(x),0).ToString("X8")))});}return result;
        }
        static string Address(Transform root,Transform child){var path=new Stack<int>();for(;child!=root;child=child.parent)path.Push(child.GetSiblingIndex());return string.Join("/",path);}
        static string Hash(string p){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
