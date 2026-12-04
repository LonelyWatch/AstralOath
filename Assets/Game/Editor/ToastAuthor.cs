using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Editor
{
    internal static class ToastAuthor
    {
        const string Source="Assets/Game/Common/Res/Prefab/GameToast.prefab",Script="Assets/Game/Common/ToastLayout.cs",NewId="8476390598322731145";
        static readonly string[] Fields={"m_AnchorMin","m_AnchorMax","m_AnchoredPosition","m_SizeDelta"};
        static RectTransform[] Roles(BindingMap map)
        {
            var content=map.Require<RectTransform>("content");var message=map.Require<GameText>("message").rectTransform;var notice=message.parent as RectTransform;
            if(!notice||notice.parent!=content||!notice.GetComponent<AspectRatioFitter>()||notice.GetComponent<AspectRatioFitter>().aspectRatio!=624f/140f)throw new InvalidDataException("Original toast fitter/content hierarchy changed.");
            var background=notice.Find(NodeLabel.Path("Background")) as RectTransform;if(!background||!background.GetComponent<Image>())throw new InvalidDataException("Original background Image missing.");return new[]{content,message,background};
        }
        static ToastLayout Configure(BindingMap map)
        {var r=Roles(map);var notice=r[1].parent;var layout=notice.GetComponent<ToastLayout>()??notice.gameObject.AddComponent<ToastLayout>();layout.Configure(r[0],r[1],r[2]);return layout;}
        internal static void ConfigureNew(BindingMap map)
        {
            var root=(RectTransform)map.transform;var oldParent=root.parent;int sibling=root.GetSiblingIndex();var state=(root.anchorMin,root.anchorMax,root.pivot,root.anchoredPosition3D,root.sizeDelta,root.localScale,root.localRotation);var host=(RectTransform)new GameObject("ToastDesignFrame",typeof(RectTransform)).transform;host.sizeDelta=new Vector2(1920,1080);
            if(root.gameObject.scene.IsValid()&&host.gameObject.scene!=root.gameObject.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host.gameObject,root.gameObject.scene);
            try{root.SetParent(host,false);Configure(map).EnsureLayout();}
            finally{root.SetParent(oldParent,false);root.SetSiblingIndex(sibling);root.anchorMin=state.Item1;root.anchorMax=state.Item2;root.pivot=state.Item3;root.anchoredPosition3D=state.Item4;root.sizeDelta=state.Item5;root.localScale=state.Item6;root.localRotation=state.Item7;Object.DestroyImmediate(host.gameObject);}
        }
        static string Id(Object o){if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o,out string guid,out long id)||guid!=AssetDatabase.AssetPathToGUID(Source))throw new InvalidDataException("Original concrete toast localID missing.");return id.ToString(CultureInfo.InvariantCulture);}
        static bool Canonical(RectTransform r)=>Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y);
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static string V(Vector2 v)=>"{x: "+v.x.ToString("R",CultureInfo.InvariantCulture)+", y: "+v.y.ToString("R",CultureInfo.InvariantCulture)+"}";
        static string Hash(byte[] b){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant();}
        [MenuItem("Tools/UI/迁移共享提示锚点")]
        public static void GenerateToastAnchors()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_TOAST_ANCHOR_GENERATE");if(!Path.IsPathRooted(output)||Directory.Exists(output)&&Directory.EnumerateFileSystemEntries(output).Any())throw new InvalidDataException("Use fresh absolute ASTRAL_TOAST_ANCHOR_GENERATE.");
            var before=File.ReadAllBytes(Source);var meta=File.ReadAllBytes(Source+".meta");var source=AssetDatabase.LoadAssetAtPath<GameObject>(Source);var sourceMap=source.GetComponent<BindingMap>();var own=Roles(sourceMap);var owner=own[1].parent.GetComponent<ToastLayout>();int pending=own.Count(r=>!Canonical(r));if(pending!=0&&pending!=3||pending==0&&!owner||pending==3&&owner)throw new InvalidDataException("Unknown partial toast migration.");
            var commands=new JObject();var changes=new Dictionary<string,Vector2[]>();string noticeGo=Id(own[1].parent.gameObject);string scriptGuid=AssetDatabase.AssetPathToGUID(Script);if(string.IsNullOrEmpty(scriptGuid))throw new InvalidDataException("New shared layout script GUID missing.");
            if(pending==3)
            {
                var host=(RectTransform)new GameObject("ToastDesignFrame",typeof(RectTransform)).transform;host.sizeDelta=new Vector2(1920,1080);GameObject preview=null;
                try
                {
                    preview=Object.Instantiate(source,host,false);if(preview.activeSelf)throw new InvalidDataException("Original toast must start inactive.");var map=preview.GetComponent<BindingMap>();var r=Roles(map);Configure(map).EnsureLayout();
                    for(int i=0;i<3;i++){string id=Id(own[i]);var saved=new SummonRectPatch.SavedVectors(before);saved.Require(id,"m_AnchorMin",own[i].anchorMin.x,own[i].anchorMin.y);saved.Require(id,"m_AnchorMax",own[i].anchorMax.x,own[i].anchorMax.y);saved.Require(id,"m_AnchoredPosition",own[i].anchoredPosition.x,own[i].anchoredPosition.y);saved.Require(id,"m_SizeDelta",own[i].sizeDelta.x,own[i].sizeDelta.y);if(!Canonical(r[i])||r[i].rect.width<=0||r[i].rect.height<=0||((RectTransform)r[i].parent).rect.width<=0||((RectTransform)r[i].parent).rect.height<=0)throw new InvalidDataException("Positive native toast design/fitter dimensions were not resolved.");var v=new[]{r[i].anchorMin,r[i].anchorMax,r[i].anchoredPosition,r[i].sizeDelta};changes.Add(id,v);commands[id]=new JObject(Fields.Select((f,n)=>new JProperty(f,V(v[n]))));}
                }
                finally{if(preview)Object.DestroyImmediate(preview);Object.DestroyImmediate(host.gameObject);}
            }
            var after=before;string componentDoc=null;
            if(pending==3)
            {
                after=EnhanceLayoutAuthor.MergeRects(before,changes);string text=Encoding.UTF8.GetString(after),nl=text.Contains("\r\n")?"\r\n":"\n";if(Regex.IsMatch(text,@"(?m)^--- !u!\d+ &"+NewId+@"(?: |\r?$)"))throw new InvalidDataException("New layout UID collides.");
                var doc=Regex.Match(text,@"(?ms)^--- !u!1 &"+noticeGo+@"\r?\nGameObject:\r?\n.*?(?=^--- !u!|\z)");if(!doc.Success)throw new InvalidDataException("Original Notice GameObject missing.");var list=Regex.Match(doc.Value,@"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+");if(!list.Success)throw new InvalidDataException("Original Notice component list not recognized.");int insert=doc.Index+list.Index+list.Length;text=text.Insert(insert,"  - component: {fileID: "+NewId+"}"+nl);
                componentDoc=string.Join(nl,new[]{"--- !u!114 &"+NewId,"MonoBehaviour:","  m_ObjectHideFlags: 0","  m_CorrespondingSourceObject: {fileID: 0}","  m_PrefabInstance: {fileID: 0}","  m_PrefabAsset: {fileID: 0}","  m_GameObject: {fileID: "+noticeGo+"}","  m_Enabled: 1","  m_EditorHideFlags: 0","  m_Script: {fileID: 11500000, guid: "+scriptGuid+", type: 3}","  m_Name: ","  m_EditorClassIdentifier: ","  content: {fileID: "+Id(own[0])+"}","  message: {fileID: "+Id(own[1])+"}","  background: {fileID: "+Id(own[2])+"}"})+nl;
                if(!text.EndsWith(nl,StringComparison.Ordinal))throw new InvalidDataException("Original source must end with its newline.");after=Encoding.UTF8.GetBytes(text+componentDoc);
            }
            Directory.CreateDirectory(output);File.WriteAllBytes(Path.Combine(output,"BeforeToast.prefab"),before);File.WriteAllBytes(Path.Combine(output,"BeforeToast.prefab.meta"),meta);File.WriteAllBytes(Path.Combine(output,"CandidateToast.prefab"),after);File.WriteAllText(Path.Combine(output,"Commands.json"),new JObject{["rects"]=commands,["noticeGameObject"]=noticeGo,["newComponent"]=pending==3?NewId:null,["scriptGuid"]=scriptGuid,["componentDocument"]=componentDoc==null?JValue.CreateNull():new JValue(componentDoc)}.ToString());bool written=false;
            try
            {
                if(pending==3)
                {
                    if(!File.ReadAllBytes(Source).SequenceEqual(before)||!File.ReadAllBytes(Source+".meta").SequenceEqual(meta))throw new IOException("Source changed during planning.");File.WriteAllBytes(Source,after);written=true;AssetDatabase.ImportAsset(Source,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
                    if(!File.ReadAllBytes(Source).SequenceEqual(after)||!File.ReadAllBytes(Source+".meta").SequenceEqual(meta))throw new InvalidDataException("Import exceeded threeRect/oneNoticeComponent raw boundary.");var map=AssetDatabase.LoadAssetAtPath<GameObject>(Source).GetComponent<BindingMap>();var r=Roles(map);if(r[1].parent.GetComponents<ToastLayout>().Length!=1||r.Any(x=>!Canonical(x)))throw new InvalidDataException("Toast owner/standard role closure incomplete.");var serialized=new SerializedObject(r[1].parent.GetComponent<ToastLayout>());foreach(var p in new[]{("content",r[0]),("message",r[1]),("background",r[2])})if(serialized.FindProperty(p.Item1).objectReferenceValue!=p.Item2)throw new InvalidDataException("Original owned rect reference changed.");var vectors=new SummonRectPatch.SavedVectors(after);foreach(var pair in changes)for(int i=0;i<4;i++)vectors.Require(pair.Key,Fields[i],pair.Value[i].x,pair.Value[i].y);
                }
                File.WriteAllText(Path.Combine(output,"Applied.json"),new JObject{["status"]=pending==3?"ThreeToastRolesAndOneSemanticNativeOwnerGenerated":"AlreadyCanonicalNoAssetWrite",["beforeSHA"]=Hash(before),["sha256"]=Hash(after),["metaSHA"]=Hash(meta),["rects"]=pending,["newDocuments"]=pending==3?1:0,["boundary"]="Only3originalRTfourvectors+originalNoticeGOonecomponentreference+oneToastLayoutMonoDoc. Allotheroldraw/UIDs/Map/ARF/GUID/Meta exact. No consumerPFI rebuild, noAssetSave, noaudio/clock/business changes. ActiveBinder follows ownerBaseChanged with lifetimeunsubscription andretains actualanimationdisplacement."}.ToString());
            }
            catch{if(written){File.WriteAllBytes(Source,before);File.WriteAllBytes(Source+".meta",meta);AssetDatabase.ImportAsset(Source,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);}throw;}
        }
    }
}
