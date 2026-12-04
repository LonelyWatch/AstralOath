#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    public sealed class CardCenterTests
    {
        const string Source="Assets/Game/Common/Res/Prefab/EquipmentItemCard.prefab";
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Temp="Assets/Game/Tests/LifeTemp";
        static string Bits(float v)=>BitConverter.ToInt32(BitConverter.GetBytes(v),0).ToString("X8");
        [Test]public void SavedSymmetricOutlineHasAnExactZeroCenter()
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Source);var outline=source.GetComponent<BindingMap>().Require<Image>("highlight").rectTransform;
            Save("Saved",new JObject{["sourceSHA"]=Hash(Source),["outline"]=Pose(outline)});
            AssertZero(outline.anchoredPosition,"The saved symmetric selection outline must not inherit tiny nonzero offsets into consumers.");
        }
        [TestCase(129f,166.5f,false,false)]
        [TestCase(147f,147f,true,false)]
        [TestCase(142f,177f,false,true)]
        public void NativeSymmetricFillKeepsAnExactZeroCenter(float width,float height,bool square,bool stack)
        {
            var root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Source));try
            {
                var rect=(RectTransform)root.transform;rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=new Vector2(width,height);var owner=root.GetComponent<EquipmentCardLayout>();var map=root.GetComponent<BindingMap>();var outline=map.Require<Image>("highlight").rectTransform;
                var before=Pose(outline);owner.SetSquareArtwork(square);owner.SetStackOutline(stack);owner.SetLayoutHorizontal();owner.SetLayoutVertical();
                var art=map.Require<RectTransform>("art");var icon=map.Require<Image>("icon").rectTransform;float ratio=6f/96f;var item=square?rect.rect.size:new Vector2(width,height*(86f/111f));var outset=new Vector2(width*(stack?.06f:.033f),height*(stack?.045f:.025f));
                Save("Scene"+width+"x"+height,new JObject{["square"]=square,["stack"]=stack,["sourceSHA"]=Hash(Source),["before"]=before,["outline"]=Pose(outline),["icon"]=Pose(icon),["art"]=Pose(art),["expectedOutlineDelta"]=new JArray(outset.x*2,outset.y*2),["expectedIconDelta"]=new JArray(-item.x*ratio*2,-item.y*ratio*2)});
                AssertZero(outline.anchoredPosition,"The actual native Fill must keep the symmetric outline center exact.");AssertZero(icon.anchoredPosition,"The symmetric item inset must keep its center exact.");if(square)AssertZero(art.anchoredPosition,"The square artwork fill is centered.");
                Assert.That(Vector2.Distance(outline.sizeDelta,outset*2),Is.LessThanOrEqualTo(.003f));Assert.That(Vector2.Distance(icon.sizeDelta,-item*ratio*2),Is.LessThanOrEqualTo(.003f));
            }
            finally{Object.DestroyImmediate(root);}
        }
        [UnityTest,Timeout(120000)]public IEnumerator ImportAndReloadConsumerDoesNotCreateOutlineOverrides()
        {
            string seed=Environment.GetEnvironmentVariable("ASTRAL_CARD_CENTER_SEED");Assert.That(Path.IsPathRooted(seed),Is.True);byte[] planned=File.ReadAllBytes(seed);Assert.That(Hash(planned),Is.EqualTo("de6fc79341259537c87a6eebff8618352e8923b13c71d77e65e4e87c89dd82eb"));
            var pins=new[]{Source,Source+".meta",Hero,Hero+".meta"}.ToDictionary(x=>x,Hash);if(!AssetDatabase.IsValidFolder(Temp))AssetDatabase.CreateFolder("Assets/Game/Tests","LifeTemp");string fixture=Temp+"/CardCenter"+Guid.NewGuid().ToString("N").Substring(0,8)+".prefab";var phases=new JArray();byte[] after=null;
            try
            {
                Assert.That(File.Exists(fixture),Is.False);File.WriteAllBytes(fixture,planned);AssetDatabase.ImportAsset(fixture,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
                for(int round=0;round<2;round++)
                {
                    var source=AssetDatabase.LoadAssetAtPath<GameObject>(fixture);var cards=source.GetComponentsInChildren<EquipmentCardLayout>(true);Assert.That(cards.Length,Is.GreaterThan(0));
                    phases.Add(Phase(source,cards,"Loaded"+round));foreach(var r in source.GetComponentsInChildren<RectTransform>(true)){var size=r.rect.size;Assert.That(float.IsNaN(size.x)||float.IsNaN(size.y),Is.False);}
                    yield return null;phases.Add(Phase(source,cards,"BeforeSave"+round));AssetDatabase.SaveAssetIfDirty(new GUID(AssetDatabase.AssetPathToGUID(fixture)));after=File.ReadAllBytes(fixture);phases.Add(new JObject{["phase"]="Saved"+round,["sha256"]=Hash(after)});AssetDatabase.ImportAsset(fixture,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);yield return null;
                }
                after=File.ReadAllBytes(fixture);string output=Output();File.WriteAllBytes(Path.Combine(output,"ConsumerObserved.prefab"),after);Save("Consumer",new JObject{["fixture"]=fixture,["seedSHA"]=Hash(planned),["observedSHA"]=Hash(after),["productionPins"]=JObject.FromObject(pins),["phases"]=phases,["scope"]="Exact de6 consumer in a disposable newGUID asset. Actual import/read positive Rects/two Editor updates/save-if-dirty-byGUID/reload; no generator/sourcechanges/scene/model/audio. Entire original consumer raw bytes must remain stable, not only the52SelectionOutline overrides."});Assert.That(after.SequenceEqual(planned),Is.True,"Import/reload must not manufacture52 inherited selection-center overrides or reserialize unknown bytes.");
            }
            finally{if(AssetDatabase.LoadAssetAtPath<GameObject>(fixture))AssetDatabase.DeleteAsset(fixture);foreach(var pin in pins)Assert.That(Hash(pin.Key),Is.EqualTo(pin.Value),"Production source changed: "+pin.Key);}
        }
        static JObject Phase(GameObject root,EquipmentCardLayout[] cards,string phase)
        {return new JObject{["phase"]=phase,["rootDirty"]=EditorUtility.IsDirty(root),["cards"]=new JArray(cards.Select(c=>{var r=c.GetComponent<BindingMap>().Require<Image>("highlight").rectTransform;return new JObject{["owner"]=c.name,["persistent"]=EditorUtility.IsPersistent(c),["sceneValid"]=c.gameObject.scene.IsValid(),["ownerDirty"]=EditorUtility.IsDirty(c),["outlineDirty"]=EditorUtility.IsDirty(r),["outline"]=Pose(r)};}))};}
        static JObject Pose(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),["positionBits"]=new JArray(Bits(r.anchoredPosition.x),Bits(r.anchoredPosition.y)),["delta"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y)};
        static void AssertZero(Vector2 v,string message){Assert.That(Bits(v.x),Is.EqualTo("00000000"),message+" x");Assert.That(Bits(v.y),Is.EqualTo("00000000"),message+" y");}
        static string Output(){string output=Environment.GetEnvironmentVariable("ASTRAL_CARD_CENTER_QA");Assert.That(Path.IsPathRooted(output),Is.True);Directory.CreateDirectory(output);return output;}
        static void Save(string label,JObject value){string path=Path.Combine(Output(),label+".json");Assert.That(File.Exists(path),Is.False);File.WriteAllText(path,value.ToString());}
        static string Hash(string p)=>Hash(File.ReadAllBytes(p));static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
    }
}
#endif
