#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GalleryAnchorProbe
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/ArtifactInformation.prefab";
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";
            public event Action TextChanged{add{}remove{}}public void SelectText(string value){}public void SelectVoice(string value){}
            public string Resolve(string key)=>"画廊说明";
        }
        [Test]
        public void ActualGalleryRotationCallbacksKeepOriginalNodeGeometry()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_GALLERY_ANCHOR_PROBE");Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            string beforePath=Environment.GetEnvironmentVariable("ASTRAL_GALLERY_ANCHOR_BEFORE");JObject before=null;
            if(!string.IsNullOrEmpty(beforePath))
            {
                Assert.That(Hash(beforePath),Is.EqualTo("b90b802bcf45de1b7f150db1bcf03aff1956d295040fbecf2f68f575d63212bf"));
                before=JObject.Parse(File.ReadAllText(beforePath));Assert.That(((JArray)before["rows"]).Count,Is.EqualTo(120));
            }
            var scope=JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_GALLERY_ANCHOR_SCOPE")));var ids=scope["targets"].Select(x=>(string)x["id"]).ToArray();Assert.That(ids.Length,Is.EqualTo(10));
            var data=JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_GALLERY_ANCHOR_DATA")));
            var catalog=new ArtifactCatalog(JsonUtility.FromJson<ArtifactCatalogData>(data["artifact"]["catalog"].ToString()));
            string spriteGuid=(string)data["artifact"]["sprites"]["cards"][1]["guid"];
            var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(spriteGuid));Assert.That(sprite,Is.Not.Null);
            var entry=(ArtifactArtCatalog.Entry)Activator.CreateInstance(typeof(ArtifactArtCatalog.Entry),BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{catalog.Get("efw01"),sprite,sprite,sprite},null);
            var saved=AssetDatabase.LoadAssetAtPath<GameObject>(Page);string guid=AssetDatabase.AssetPathToGUID(Page);var rows=new JArray();
            foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
            {
                var surface=new GameObject("GalleryProbe",typeof(RectTransform)).GetComponent<RectTransform>();float scale=viewport.y/1080f;surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);
                var host=(GameObject)PrefabUtility.InstantiatePrefab(saved,surface);host.SetActive(false);var binding=new BindingScope(CancellationToken.None);
                try
                {
                    var view=new ArtifactInformation();typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,new object[]{host});
                    _=new ArtifactInformationBinder(view,entry,new Labels(),binding,()=>{});var map=host.GetComponent<BindingMap>();
                    // Explicit visual-layout seam: no asynchronous window transition,
                    // gesture tick, OS input, canvas render, or receipt is exercised.
                    map.Require<GameObject>("painting").SetActive(true);
                    foreach(int state in new[]{0,1,2})
                    {
                        map.Require<GameButton>("rotate").onClick.Invoke();
                        var found=host.GetComponentsInChildren<RectTransform>(true).Select(r=>new{Rect=r,Id=Identity(r,guid)}).Where(x=>ids.Contains(x.Id)).ToArray();Assert.That(found.Length,Is.EqualTo(10));
                        foreach(var x in found.OrderBy(x=>x.Id))rows.Add(new JObject{["id"]=x.Id,["width"]=viewport.x,["height"]=viewport.y,["state"]=state,["rect"]=Measure(x.Rect),["parent"]=Measure((RectTransform)x.Rect.parent),["active"]=x.Rect.gameObject.activeSelf});
                    }
                }
                finally{binding.Dispose();Object.DestroyImmediate(host);Object.DestroyImmediate(surface.gameObject);}
            }
            Assert.That(rows.Count,Is.EqualTo(120));Directory.CreateDirectory(output);
            var result=new JObject{["rows"]=rows,["scope"]="Actual ArtifactInformationBinder rotation callbacks,4whole-parent ratios,3rotated/normal states; explicit visible-layout seam. Same original2-template metadata and card Sprite. No asynchronous zoom/gesture/input/API/audio/font mesh/render or visual claim."};
            string file=Path.Combine(output,"Geometry.json");File.WriteAllText(file,result.ToString());
            if(before!=null)
            {
                Compare((JArray)before["rows"],rows);result["comparisonPassed"]=true;File.WriteAllText(file,result.ToString());
            }
        }
        [Test]
        public void SavedGalleryRolesUseStandardAnchors()
        {
            var scope=JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_GALLERY_ANCHOR_SCOPE")));var ids=scope["targets"].Select(x=>(string)x["id"]).ToArray();string guid=AssetDatabase.AssetPathToGUID(Page);
            var targets=AssetDatabase.LoadAssetAtPath<GameObject>(Page).GetComponentsInChildren<RectTransform>(true).Where(r=>ids.Contains(Identity(r,guid))).ToArray();Assert.That(targets.Length,Is.EqualTo(10));
            foreach(var r in targets)Assert.That(Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y),Is.True,r.name);
        }
        static void Compare(JArray before,JArray after)
        {
            string Key(JToken row)=>(string)row["id"]+"/"+(int)row["width"]+"/"+(int)row["height"]+"/"+(int)row["state"];
            var original=before.ToDictionary(Key);Assert.That(after.Select(Key),Is.EquivalentTo(original.Keys));
            foreach(var row in after)
            {
                string label=Key(row);var old=original[label];Assert.That((bool)row["active"],Is.EqualTo((bool)old["active"]),label+"/active");
                EqualRect(old["rect"],row["rect"],label+"/rect");EqualRect(old["parent"],row["parent"],label+"/parent");
                var min=row["rect"]["anchorMin"];var max=row["rect"]["anchorMax"];
                Assert.That(Axis((float)min[0],(float)max[0])&&Axis((float)min[1],(float)max[1]),Is.True,label+"/runtimeCanonical");
            }
        }
        static void EqualRect(JToken a,JToken b,string label)
        {
            var oldSize=new Vector2((float)a["size"][0],(float)a["size"][1]);var size=new Vector2((float)b["size"][0],(float)b["size"][1]);
            Assert.That(Vector2.Distance(oldSize,size),Is.LessThanOrEqualTo(.003f),label+"/size");
            foreach(string field in new[]{"pivot","localScale","rotation"})
            {
                Assert.That(b[field].Count(),Is.EqualTo(a[field].Count()),label+"/"+field);
                for(int i=0;i<a[field].Count();i++)Assert.That(b[field][i].Value<float>(),Is.EqualTo(a[field][i].Value<float>()),label+"/"+field+"/"+i);
            }
            Assert.That(b["corners"].Count(),Is.EqualTo(4),label);
            for(int i=0;i<4;i++)
            {
                var p=new Vector3((float)a["corners"][i][0],(float)a["corners"][i][1],(float)a["corners"][i][2]);var q=new Vector3((float)b["corners"][i][0],(float)b["corners"][i][1],(float)b["corners"][i][2]);
                Assert.That(Vector3.Distance(p,q),Is.LessThanOrEqualTo(.003f),label+"/worldCorner"+i);
            }
        }
        static string Hash(string path){using var sha=SHA256.Create();using var file=File.OpenRead(path);return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();}
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static string Identity(RectTransform r,string guid){var s=EditorUtility.IsPersistent(r)?r:PrefabUtility.GetCorrespondingObjectFromOriginalSource(r);return s&&AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s,out string g,out long id)&&g==guid?id.ToString():null;}
        static JObject Measure(RectTransform r){var points=new Vector3[4];r.GetWorldCorners(points);return new JObject{["size"]=new JArray(r.rect.width,r.rect.height),["anchorMin"]=new JArray(r.anchorMin.x,r.anchorMin.y),["anchorMax"]=new JArray(r.anchorMax.x,r.anchorMax.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y),["localScale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w),["corners"]=new JArray(points.Select(p=>new JArray(p.x,p.y,p.z)))};}
    }
}
#endif
