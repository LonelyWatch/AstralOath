#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GmEntryProbe
    {
        const string Asset="Assets/Game/Modules/FoundationDemo/Res/Prefab/DevelopmentGmWindow.prefab";
        const string Guid="c1a029901a9b35042a270c04b77305cf",EntryId="6704292642523888929";
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_GM_ENTRY_QA");
        static GameObject Source(out RectTransform entry)
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Asset);entry=(RectTransform)source.GetComponent<BindingMap>().Require<GameButton>("entry").transform;
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(entry,out string guid,out long id),Is.True);Assert.That(guid,Is.EqualTo(Guid));Assert.That(id.ToString(CultureInfo.InvariantCulture),Is.EqualTo(EntryId));return source;
        }
        [Test] public void SavedGmEntryUsesCenterAnchor()
        {Source(out var entry);Assert.That(entry.anchorMin,Is.EqualTo(Vector2.one*.5f),"Only the saved draggable entry root remains noncanonical.");Assert.That(entry.anchorMax,Is.EqualTo(Vector2.one*.5f));}

        [UnityTest,Timeout(60000)] public IEnumerator ActualEntryDragClampSafeAreaAndResizeKeepGeometry()
        {
            Assert.That(Application.isPlaying,Is.True);Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);Directory.CreateDirectory(Folder);
            string phase=Environment.GetEnvironmentVariable("ASTRAL_GM_ENTRY_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);
            var source=Source(out var saved);string original=File.ReadAllText(Asset);string document=Regex.Match(original,@"(?ms)^--- !u!224 &6704292642523888929\r?\n.*?(?=^--- |\z)").Value;Assert.That(document,Is.Not.Empty);
            string nonLayout=HashText(Regex.Replace(document,@"(?m)^  m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{[^\r\n]+\}","LAYOUT"));
            string contractPath=Path.Combine(Folder,"Scope.json");Assert.That(Hash(contractPath),Is.EqualTo("c7b71e22cfa280bcbcddbb9894bdff6f1e34e5bbbe4477bacfea8188efdd107a"));
            var contract=JObject.Parse(File.ReadAllText(contractPath));Assert.That(nonLayout,Is.EqualTo((string)contract["entryNonLayoutSha256"]));
            if(phase=="Before")Assert.That(HashText(document),Is.EqualTo((string)contract["entryDocumentSha256"]));
            string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+System.Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);
            var owners=new JArray();var proof=new JObject{["phase"]=phase,["complete"]=false,["owners"]=owners,["prefabSha256"]=Hash(Asset),["entryNonLayoutSha256"]=nonLayout,
                ["method"]="Actual saved GM prefab/entry and actual DevelopmentGmEntryDrag EventTrigger handlers through ExecuteEvents; isolated camera Canvas with actual pointer screen/local conversion. Direct helper seam, not fullBinder/API, scene transition or a whole native input module. Camera disabled; no image/audio/glyph/network.",
                ["safeAreaBoundary"]="DeviceSafeArea uses current Screen.safeArea/Screen dimensions mapped by the actual SafeAreaLayout fraction formula onto the offscreen Canvas. ControlledSafe andResize stages are explicit parent geometry seams, not proof of a physical device cutout or OS display resize."};
            string manifest=Path.Combine(run,phase+".json");Save();
            foreach(var dimensions in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1024)})
            {
                using var render=new AnchorRenderScope(dimensions);render.Camera.enabled=false;using var owner=new BindingScope(CancellationToken.None);GameObject events=null,host=null;
                try
                {
                    if(!EventSystem.current)events=new GameObject("GmEntryEvents",typeof(EventSystem));var eventSystem=EventSystem.current;
                    var raycaster=render.Root.AddComponent<GraphicRaycaster>();var safe=AnchorRenderScope.Box(render.Root.transform,"EntrySafe",Vector2.zero,Vector2.zero);safe.anchorMin=Vector2.zero;safe.anchorMax=Vector2.one;
                    host=Object.Instantiate(source,safe,false);var entry=host.GetComponent<BindingMap>().Require<GameButton>("entry");entry.FeedbackSound=GameUiFeedback.Sound.Silent;var rect=(RectTransform)entry.transform;var area=(RectTransform)rect.parent;
                    var drag=new DevelopmentGmEntryDrag(entry,owner);render.Layer();yield return Settle();
                    var stages=new JArray();var data=new JObject{["width"]=dimensions.x,["height"]=dimensions.y,["stages"]=stages};owners.Add(data);
                    var screen=new Vector2Int(Screen.width,Screen.height);var actual=Screen.safeArea;Assert.That(screen.x>0&&screen.y>0,Is.True);
                    Record("Initial");Initial();
                    safe.anchorMin=new Vector2(actual.xMin/screen.x,actual.yMin/screen.y);safe.anchorMax=new Vector2(actual.xMax/screen.x,actual.yMax/screen.y);yield return Settle();Record("DeviceSafeArea");Initial();
                    Safe(.04f,.06f,.93f,.90f);yield return Settle();Record("InitialResizeSafe");Initial();
                    Safe(0,0,1,1);yield return Settle();Record("RestoreFull");Initial();
                    var pointer=Press();Move(pointer,new Vector2(.31f,.72f));yield return Settle();Record("InteriorDuringDrag");Travel(new Vector2(.31f,.72f));
                    Safe(.09f,.03f,.88f,.94f);yield return Settle();Record("SafeResizeDuringDrag");Travel(new Vector2(.31f,.72f));
                    Move(pointer,new Vector2(.47f,.19f));yield return Settle();Record("DragContinuesAfterResize");Travel(new Vector2(.47f,.19f));Release(pointer);yield return Settle();Record("Released");
                    Safe(.02f,.11f,.96f,.83f);yield return Settle();Record("ResizeAfterRelease");Travel(new Vector2(.47f,.19f));
                    foreach(var target in new[]{new Vector2(-.3f,-.4f),new Vector2(1.3f,1.4f),new Vector2(-.2f,1.2f),new Vector2(1.2f,-.2f),new Vector2(.5f,.5f)})
                    {pointer=Press();Move(pointer,target);Release(pointer);yield return Settle();Record("Clamp"+stages.Count);Travel(new Vector2(Mathf.Clamp01(target.x),Mathf.Clamp01(target.y)));}
                    pointer=Press();drag.Cancel();var unchanged=rect.localPosition;Move(pointer,new Vector2(.12f,.87f));yield return Settle();Assert.That(Vector3.Distance(rect.localPosition,unchanged),Is.LessThanOrEqualTo(.003f));Record("CancelledMove");
                    Safe(.13f,.07f,.91f,.88f);yield return Settle();Record("ResizeAfterCancel");Travel(new Vector2(.5f,.5f));Save();

                    void Safe(float x,float y,float right,float top){safe.anchorMin=new Vector2(x,y);safe.anchorMax=new Vector2(right,top);safe.offsetMin=safe.offsetMax=Vector2.zero;}
                    Vector2 CurrentTravel(){var lower=area.rect.min+Vector2.Scale(rect.rect.size,rect.pivot);var upper=area.rect.max-Vector2.Scale(rect.rect.size,Vector2.one-rect.pivot);var local=(Vector2)area.InverseTransformPoint(rect.position);return new Vector2(Mathf.InverseLerp(lower.x,upper.x,local.x),Mathf.InverseLerp(lower.y,upper.y,local.y));}
                    void Initial(){var local=(Vector2)area.InverseTransformPoint(rect.position);Assert.That(Mathf.Abs(area.rect.xMax-local.x-8),Is.LessThanOrEqualTo(.003f),"Untouched entry retains eight design units from right edge.");Assert.That(Mathf.Abs(local.y-(area.rect.yMin+area.rect.height*.67f)),Is.LessThanOrEqualTo(.003f),"Untouched vertical placement follows parent height.");}
                    void Travel(Vector2 target){var value=CurrentTravel();Assert.That(Mathf.Abs(value.x-target.x),Is.LessThanOrEqualTo(.00001f));Assert.That(Mathf.Abs(value.y-target.y),Is.LessThanOrEqualTo(.00001f));}
                    PointerEventData Press()
                    {
                        var p=new PointerEventData(eventSystem){button=PointerEventData.InputButton.Left,pointerId=0,eligibleForClick=true,position=ScreenPoint(area.InverseTransformPoint(rect.TransformPoint(rect.rect.center))),pointerPressRaycast=new RaycastResult{module=raycaster,gameObject=entry.gameObject}};
                        Assert.That(p.pressEventCamera,Is.SameAs(render.Camera));ExecuteEvents.Execute(entry.gameObject,p,ExecuteEvents.pointerDownHandler);ExecuteEvents.Execute(entry.gameObject,p,ExecuteEvents.beginDragHandler);Assert.That(p.eligibleForClick,Is.False);return p;
                    }
                    void Move(PointerEventData p,Vector2 fraction)
                    {
                        var lower=area.rect.min+Vector2.Scale(rect.rect.size,rect.pivot);var upper=area.rect.max-Vector2.Scale(rect.rect.size,Vector2.one-rect.pivot);
                        var desired=lower+Vector2.Scale(upper-lower,fraction);var grab=Vector2.Scale(rect.rect.size,rect.pivot-Vector2.one*.5f);p.position=ScreenPoint(desired-grab);ExecuteEvents.Execute(entry.gameObject,p,ExecuteEvents.dragHandler);
                    }
                    void Release(PointerEventData p){ExecuteEvents.Execute(entry.gameObject,p,ExecuteEvents.pointerUpHandler);ExecuteEvents.Execute(entry.gameObject,p,ExecuteEvents.endDragHandler);Assert.That(p.eligibleForClick,Is.False);}
                    Vector2 ScreenPoint(Vector2 point)=>RectTransformUtility.WorldToScreenPoint(render.Camera,area.TransformPoint(point));
                    JObject Measure(RectTransform r){var parent=r.parent as RectTransform;return new JObject{["size"]=V(r.rect.size),["parentSize"]=parent?V(parent.rect.size):null,["parentLocalPivot"]=parent?V(parent.InverseTransformPoint(r.position)):null,["corners"]=new JArray(render.Corners(r).Select(x=>(JToken)V(x))),["pivot"]=V(r.pivot),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["anchorMin"]=V(r.anchorMin),["anchorMax"]=V(r.anchorMax),["active"]=r.gameObject.activeInHierarchy};}
                    void Record(string state)
                    {
                        Assert.That(area.rect.width>rect.rect.width&&area.rect.height>rect.rect.height,Is.True);Assert.That(Vector2.Distance(rect.rect.size,new Vector2(86,74)),Is.LessThanOrEqualTo(.003f));
                        if(phase=="After"){Assert.That(rect.anchorMin,Is.EqualTo(Vector2.one*.5f),"Runtime drag must keep center anchor: "+state);Assert.That(rect.anchorMax,Is.EqualTo(Vector2.one*.5f));}
                        var children=new JArray();foreach(Transform child in rect)children.Add(new JObject{["name"]=child.name,["rect"]=Measure((RectTransform)child)});
                        stages.Add(new JObject{["state"]=state,["entry"]=Measure(rect),["area"]=Measure(area),["safe"]=Measure(safe),["travel"]=V(CurrentTravel()),["children"]=children,["deviceScreen"]=new JArray(Screen.width,Screen.height),["deviceSafeArea"]=new JArray(actual.x,actual.y,actual.width,actual.height)});Save();
                    }
                }
                finally{owner.Dispose();if(host)Object.DestroyImmediate(host);if(events)Object.DestroyImmediate(events);}
                yield return null;
            }
            Assert.That(owners.Count,Is.EqualTo(4));Assert.That(owners.All(x=>x["stages"].Count()==16),Is.True);proof["complete"]=true;Save();
            File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString());
            if(phase=="After")
            {
                string baseline=(string)JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")))["manifest"];
                Assert.That(Hash(baseline),Is.EqualTo("ebdf7ce6a045659b30e1838b2185b9715cebd4728764e04ddddf5c83f38efc8d"),"Keep the genuine64state entry Before immutable.");Compare(proof,JObject.Parse(File.ReadAllText(baseline)));
            }
            void Save()=>File.WriteAllText(manifest,proof.ToString(Formatting.None));
        }
        static void Compare(JObject after,JObject before)
        {
            Assert.That((bool)before["complete"],Is.True);double maximum=0;
            foreach(var owner in after["owners"]){var old=before["owners"].Single(x=>(int)x["width"]==(int)owner["width"]&&(int)x["height"]==(int)owner["height"]);foreach(var stage in owner["stages"]){var prior=old["stages"].Single(x=>(string)x["state"]==(string)stage["state"]);foreach(string role in new[]{"entry","area","safe"})Near(stage[role],prior[role]);Assert.That(stage["children"].Count(),Is.EqualTo(prior["children"].Count()));foreach(var child in stage["children"]){var oldChild=prior["children"].Single(x=>(string)x["name"]==(string)child["name"]);Near(child["rect"],oldChild["rect"]);}}}
            Assert.That(maximum,Is.LessThanOrEqualTo(.003),"Real entry drag/resize/safe geometry andoriginal twochildren must match.");
            void Near(JToken x,JToken y){foreach(string field in new[]{"size","parentSize","parentLocalPivot","corners","pivot","scale"}){double[] Values(JToken z)=>z is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Select(v=>(double)v).ToArray():Array.Empty<double>();var a=Values(x[field]);var b=Values(y[field]);Assert.That(a.Length,Is.EqualTo(b.Length));for(int i=0;i<a.Length;i++)maximum=Math.Max(maximum,Math.Abs(a[i]-b[i]));}Assert.That((bool)x["active"],Is.EqualTo((bool)y["active"]));}
        }
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static JArray V(Vector2 value)=>new JArray(value.x,value.y);
        static string Hash(string path){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-",string.Empty).ToLowerInvariant();}
        static string HashText(string text){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
