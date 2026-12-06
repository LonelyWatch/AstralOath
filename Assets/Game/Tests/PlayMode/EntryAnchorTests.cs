#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class EntryAnchorTests
    {
        const string ScenePath = "Assets/Game/Modules/Home/Scenes/GameHome.unity";
        const string SourcePath = "Assets/Game/Bootstrap/EntryScreen.cs";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080), new Vector2Int(2464,1200), new Vector2Int(3440,1440), new Vector2Int(1280,1024) };

        // Reads saved production configuration without opening GameHome or starting services.
        sealed class Production
        {
            internal Vector2 Reference;
            internal TMP_FontAsset Font;
            internal JObject Proof;
            internal static Production Read()
            {
                var docs = Regex.Matches(File.ReadAllText(ScenePath), @"(?ms)^--- !u!\d+ &(?<id>\d+)\r?\n(?<body>.*?)(?=^--- !u!|\z)")
                    .Cast<Match>().ToDictionary(m => long.Parse(m.Groups["id"].Value), m => m.Groups["body"].Value);
                var bootstrap = docs.Values.Single(body => body.Contains("  viewRoot:"));
                var scaler = docs.Values.Single(body => body.Contains("  m_ReferenceResolution:"));
                Assert.That(Number(bootstrap,"showGameHome"), Is.EqualTo(1));
                Assert.That(Number(scaler,"m_UiScaleMode"), Is.EqualTo(1));
                Assert.That(Number(scaler,"m_ScreenMatchMode"), Is.EqualTo(0));
                Assert.That(Number(scaler,"m_MatchWidthOrHeight"), Is.EqualTo(1), "Do not silently assume match-height if the saved production CanvasScaler changes.");
                var reference = Pair(scaler,"m_ReferenceResolution");
                Assert.That(reference, Is.EqualTo(new Vector2(1920,1080)));
                long callerId = Ref(bootstrap,"viewRoot"), canvasGo = Ref(scaler,"m_GameObject");
                var caller = docs[callerId];
                long canvasRect = docs.Single(row => row.Value.StartsWith("RectTransform:",StringComparison.Ordinal) && Ref(row.Value,"m_GameObject") == canvasGo).Key;
                Assert.That(Ref(caller,"m_Father"), Is.EqualTo(canvasRect));
                Assert.That(Pair(caller,"m_AnchorMin"), Is.EqualTo(Vector2.zero));
                Assert.That(Pair(caller,"m_AnchorMax"), Is.EqualTo(Vector2.one));
                Assert.That(Pair(caller,"m_SizeDelta"), Is.EqualTo(Vector2.zero));
                Assert.That(Pair(caller,"m_AnchoredPosition"), Is.EqualTo(Vector2.zero));
                string safeGuid = Regex.Match(File.ReadAllText("Assets/Game/Common/SafeAreaLayout.cs.meta"),@"guid: (\w+)").Groups[1].Value;
                Assert.That(docs.Values.Any(body => body.Contains("guid: " + safeGuid) && Ref(body,"m_GameObject") == Ref(caller,"m_GameObject")), Is.True);
                string fontGuid = Regex.Match(bootstrap,@"entryFont: \{fileID: \d+, guid: (\w+)").Groups[1].Value;
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(fontGuid));
                Assert.That(font, Is.Not.Null);
                return new Production { Reference=reference, Font=font, Proof=new JObject {
                    ["scene"]=ScenePath,["sceneSha256"]=Hash(ScenePath),["viewRootFileId"]=callerId,
                    ["canvasRectFileId"]=canvasRect,["reference"]=V(reference),["matchHeight"]=1,["fontGuid"]=fontGuid,
                    ["callerSafeSavedFullStretch"]=true,["callerHasSafeAreaLayout"]=true } };
            }
            static float Number(string body,string field) => float.Parse(Regex.Match(body,@"(?m)^  " + field + @": ([-.\d]+)").Groups[1].Value,CultureInfo.InvariantCulture);
            static long Ref(string body,string field) => long.Parse(Regex.Match(body,@"(?m)^  " + field + @": \{fileID: (\d+)\}").Groups[1].Value,CultureInfo.InvariantCulture);
            static Vector2 Pair(string body,string field)
            {
                var match=Regex.Match(body,@"(?m)^  " + field + @": \{x: ([-.\d]+), y: ([-.\d]+)\}");
                return new Vector2(float.Parse(match.Groups[1].Value,CultureInfo.InvariantCulture),float.Parse(match.Groups[2].Value,CultureInfo.InvariantCulture));
            }
        }

        sealed class Fixture : IDisposable
        {
            internal readonly GameObject Root;
            internal readonly Camera Camera;
            internal readonly RenderTexture Target;
            internal readonly RectTransform Startup, Safe, Panel;
            internal readonly GameText Hint;
            internal readonly Image Glow;
            internal readonly Task Pending;
            internal readonly GameButton Tap;
            internal readonly float Scale;
            readonly IDisposable screen;
            readonly CancellationTokenSource cancel = new CancellationTokenSource();
            internal Fixture(Production production,Vector2Int size,Rect safePixels)
            {
                Root=new GameObject("EntryAnchorCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
                Camera=new GameObject("EntryAnchorCamera",typeof(Camera)).GetComponent<Camera>();
                Camera.enabled=false; Camera.clearFlags=CameraClearFlags.SolidColor; Camera.backgroundColor=new Color32(8,14,23,255);
                Camera.cullingMask=1<<31; Camera.nearClipPlane=.1f; Camera.farClipPlane=10;
                Target=RenderTexture.GetTemporary(size.x,size.y,24,RenderTextureFormat.ARGB32); Camera.targetTexture=Target;
                var canvas=Root.GetComponent<Canvas>(); canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.worldCamera=Camera; canvas.planeDistance=1;
                var scaler=Root.GetComponent<CanvasScaler>(); scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution=production.Reference; scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.MatchWidthOrHeight; scaler.matchWidthOrHeight=1;
                // Offscreen rendering uses the verified production scale, not the unrelated GameView Screen dimensions.
                scaler.enabled=false; Scale=size.y/production.Reference.y; canvas.scaleFactor=Scale;
                var caller=(RectTransform)new GameObject("CallerSafeArea",typeof(RectTransform)).transform;
                caller.SetParent(Root.transform,false); caller.anchorMin=new Vector2(.05f,.08f); caller.anchorMax=new Vector2(.95f,.96f);
                caller.offsetMin=caller.offsetMax=Vector2.zero;
                var template=new GameObject("EntryAnchorTemplate",typeof(RectTransform),typeof(GameText)).GetComponent<GameText>();
                template.transform.SetParent(caller,false); template.font=production.Font; template.gameObject.SetActive(false);
                var type=typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.EntryScreen");
                screen=(IDisposable)Activator.CreateInstance(type,Hidden,null,new object[]{caller,template},null);
                Startup=(RectTransform)type.GetField("root",Hidden).GetValue(screen);
                Safe=(RectTransform)type.GetField("safe",Hidden).GetValue(screen);
                Assert.That(Startup.parent,Is.SameAs(Root.transform),"EntryScreen must own a full rootCanvas surface, not nest inside its caller's safe area.");
                Safe.GetComponent<SafeAreaLayout>().enabled=false;
                Safe.anchorMin=new Vector2(safePixels.xMin/size.x,safePixels.yMin/size.y);
                Safe.anchorMax=new Vector2(safePixels.xMax/size.x,safePixels.yMax/size.y);
                Safe.offsetMin=Safe.offsetMax=Vector2.zero;
                var theme=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Entry/N26HalloweenBg.jpg");
                Assert.That(theme,Is.Not.Null);
                Pending=(Task)type.GetMethod("WaitForStartAsync").Invoke(screen,new object[]{theme,cancel.Token});
                Hint=Root.GetComponentsInChildren<GameText>(true).Single(x=>x.name==NodeLabel.Format("Start prompt"));
                Glow=Root.GetComponentsInChildren<Image>(true).Single(x=>x.name==NodeLabel.Format("StartGlow"));
                Tap=Root.GetComponentsInChildren<GameButton>(true).Single(x=>x.name==NodeLabel.Format("Tap to start"));
                Panel=(RectTransform)Hint.transform.parent;
                // Isolated layout fixture: hold Initialize's bright alpha, without rewriting pulse start/curve/materials.
                var pulse=(Behaviour)Hint.GetComponents<Component>().Single(x=>x.GetType().Name=="EntryScreenPulse"); pulse.enabled=false;
                foreach(var node in Root.GetComponentsInChildren<Transform>(true)) node.gameObject.layer=31;
                Canvas.ForceUpdateCanvases(); Hint.ForceMeshUpdate(true,true); Camera.Render();
            }
            internal void Validate(Vector2Int size,Rect safePixels)
            {
                Canvas.ForceUpdateCanvases(); Hint.ForceMeshUpdate(true,true);
                var root=(RectTransform)Root.transform;
                Assert.That(root.rect.height,Is.EqualTo(1080).Within(.1f),"Measure the actual laid-out root before inferring design offsets.");
                Assert.That(root.rect.width,Is.EqualTo(size.x/Scale).Within(.1f));
                Assert.That(Startup.rect.size.x,Is.EqualTo(root.rect.width).Within(.1f));
                Assert.That(Startup.rect.size.y,Is.EqualTo(root.rect.height).Within(.1f));
                Assert.That(Safe.rect.height,Is.EqualTo(safePixels.height/Scale).Within(.1f));
                Assert.That(Hint.text,Is.EqualTo("轻触画面开始")); Assert.That(Hint.alpha,Is.EqualTo(1).Within(.001f));
                Assert.That(Glow.color.a,Is.EqualTo(165f/255).Within(.001f)); Assert.That(Pending.IsCompleted,Is.False);
                Assert.That(Hint.rectTransform.sizeDelta,Is.EqualTo(new Vector2(181.5f,31.5f)));
                Assert.That(Glow.rectTransform.sizeDelta,Is.EqualTo(new Vector2(720,270)));
                Assert.That(Hint.fontSize,Is.EqualTo(28.5f)); Assert.That(Hint.fontStyle,Is.EqualTo(FontStyles.Normal));
                Assert.That(AssetDatabase.GetAssetPath(Glow.sprite),Is.EqualTo("Assets/Game/Bootstrap/Resources/Entry/StartGlow.png"));
            }
            internal JObject Geometry(RectTransform rect)
            {
                var corners=new Vector3[4]; rect.GetWorldCorners(corners);
                var center=RectTransformUtility.WorldToScreenPoint(Camera,rect.TransformPoint(rect.rect.center));
                return new JObject { ["anchorMin"]=V(rect.anchorMin),["anchorMax"]=V(rect.anchorMax),["position"]=V(rect.anchoredPosition),
                    ["size"]=V(rect.rect.size),["parentSize"]=V(((RectTransform)rect.parent).rect.size),["center"]=V(center),
                    ["corners"]=new JArray(corners.Select(point=>V(RectTransformUtility.WorldToScreenPoint(Camera,point)))) };
            }
            internal Texture2D Pixels(Rect crop)
            {
                var prior=RenderTexture.active; var pixels=new Texture2D((int)crop.width,(int)crop.height,TextureFormat.RGB24,false);
                try { Camera.Render(); RenderTexture.active=Target; pixels.ReadPixels(crop,0,0); pixels.Apply(); return pixels; }
                catch { Object.DestroyImmediate(pixels); throw; }
                finally { RenderTexture.active=prior; }
            }
            public void Dispose()
            {
                cancel.Cancel(); screen.Dispose(); cancel.Dispose(); if(Root)Object.DestroyImmediate(Root);
                if(Camera){Camera.targetTexture=null;Object.DestroyImmediate(Camera.gameObject);} RenderTexture.ReleaseTemporary(Target);
            }
        }

        [UnityTest]
        public IEnumerator PromptAndGlowUseBottomAnchorWithDesignOffset()
        {
            var production=Production.Read(); var size=Sizes[0];
            using var fixture=new Fixture(production,size,new Rect(0,0,size.x,size.y));
            yield return null; fixture.Validate(size,new Rect(0,0,size.x,size.y));
            string output=Output(); Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output,"CanonicalProbe.json"),new JObject { ["sourceSha256"]=Hash(SourcePath),["production"]=production.Proof,
                ["prompt"]=fixture.Geometry(fixture.Hint.rectTransform),["ellipse"]=fixture.Geometry(fixture.Glow.rectTransform) }.ToString());
            foreach(var rect in new[]{fixture.Hint.rectTransform,fixture.Glow.rectTransform})
            {
                Assert.That(rect.anchorMin,Is.EqualTo(new Vector2(.5f,0)),rect.name+" must use the bottom-center anchor.");
                Assert.That(rect.anchorMax,Is.EqualTo(rect.anchorMin));
                Assert.That(rect.anchoredPosition,Is.EqualTo(new Vector2(0,187.5f)),rect.name+" keeps the source125 units at1080 design scale.");
            }
            fixture.Tap.onClick.Invoke(); yield return null;
            Assert.That(fixture.Pending.IsCompletedSuccessfully,Is.True,"Only the actual tap must complete entry admission.");
        }

        [UnityTest]
        public IEnumerator CapturePromptAtFourRatios()
        {
            string phase=Environment.GetEnvironmentVariable("ASTRAL_ENTRY_ANCHOR_PHASE")??"Before";
            Assert.That(phase=="Before"||phase=="After",Is.True);
            string output=Output(), folder=Path.Combine(output,phase), manifest=Path.Combine(folder,"Rects.json");
            Assert.That(File.Exists(manifest),Is.False,"Keep the actual run immutable; choose a fresh output root for a new baseline.");
            JObject baseline=null;
            if(phase=="After")
            {
                string before=Path.Combine(output,"Before","Rects.json");
                Assert.That(File.Exists(before),Is.True,"Capture genuine old product before changing it; never reconstruct Before from the candidate.");
                baseline=JObject.Parse(File.ReadAllText(before));
                Assert.That((string)baseline["status"],Is.EqualTo("CapturedActualBefore"));
                Assert.That(((JArray)baseline["frames"]).Count,Is.EqualTo(5));
            }
            Directory.CreateDirectory(folder); var production=Production.Read(); var frames=new JArray();
            var content=new JObject();
            foreach(string asset in new[]{"Assets/Game/Bootstrap/Resources/Entry/StartGlow.png","Assets/Game/Bootstrap/Resources/Entry/StartGlowInk.mat",
                "Assets/Game/Bootstrap/Resources/Entry/StartPromptInk.mat","Assets/Game/Common/Res/Fonts/EpicSeven.asset",
                "Assets/Game/Modules/FoundationDemo/Res/Fonts/FoundationFont.asset","Assets/Game/Modules/Home/Res/Textures/Entry/N26HalloweenBg.jpg"}) content[asset]=Hash(asset);
            if(baseline!=null)Assert.That(JToken.DeepEquals(content,baseline["contentHashes"]),Is.True,"Same-content comparison must keep font, ink, sprite and theme files.");
            var proof=new JObject { ["phase"]=phase,["sourceSha256"]=Hash(SourcePath),["production"]=production.Proof,
                ["contentHashes"]=content,
                ["scope"]="Actual EntryScreen layout in isolated offscreen match-height fixture. Pulse disabled at Initialize alpha1. Full safe or declared synthetic inset; not natural animation or device-safe-area acceptance.",
                ["naturalFramesUntouched"]="TitlePromptFix/ActualCapture2's147 natural frames are separate evidence, never overwritten by this fixture.",["frames"]=frames };
            try
            {
                for(int i=0;i<Sizes.Length+1;i++)
                {
                    var size=Sizes[i%Sizes.Length]; bool inset=i==Sizes.Length;
                    var safe=inset?new Rect(32,96,size.x-96,size.y-120):new Rect(0,0,size.x,size.y);
                    string key=size.x+"x"+size.y+(inset?"Inset":"Full");
                    using var fixture=new Fixture(production,size,safe);
                    yield return null; fixture.Validate(size,safe);
                    if(phase=="Before") foreach(var rect in new[]{fixture.Hint.rectTransform,fixture.Glow.rectTransform})
                    {
                        Assert.That(Vector2.Distance(rect.anchorMin,new Vector2(.5f,125f/720)),Is.LessThan(.00001f),"Before requires the genuine old point anchor.");
                        Assert.That(rect.anchorMax,Is.EqualTo(rect.anchorMin)); Assert.That(rect.anchoredPosition,Is.EqualTo(Vector2.zero));
                    }
                    var prompt=fixture.Geometry(fixture.Hint.rectTransform); var ellipse=fixture.Geometry(fixture.Glow.rectTransform);
                    var previous=baseline==null?null:((JArray)baseline["frames"]).Single(row=>(string)row["key"]==key);
                    float centerY=safe.yMin+(phase=="Before"?safe.height*125f/720:187.5f*fixture.Scale);
                    Assert.That((float)prompt["center"][1],Is.EqualTo(centerY).Within(.5f));
                    Assert.That((float)ellipse["center"][1],Is.EqualTo(centerY).Within(.5f));
                    var crop=previous==null?Crop(ellipse,size):R((JArray)previous["crop"]);
                    var frame=new JObject { ["key"]=key,["width"]=size.x,["height"]=size.y,["safePixels"]=new JArray(safe.x,safe.y,safe.width,safe.height),
                        ["scale"]=fixture.Scale,["actualRootSize"]=V(((RectTransform)fixture.Root.transform).rect.size),["actualSafeSize"]=V(fixture.Safe.rect.size),
                        ["prompt"]=prompt,["ellipse"]=ellipse,["crop"]=new JArray(crop.x,crop.y,crop.width,crop.height),
                        ["textAlpha"]=fixture.Hint.alpha,["ellipseAlpha"]=fixture.Glow.color.a,["image"]=key+".png",["cropImage"]=key+"Prompt.png" };
                    frames.Add(frame);
                    WritePixels(fixture,new Rect(0,0,size.x,size.y),Path.Combine(folder,key+".png"));
                    using(var pixels=new PixelOwner(fixture.Pixels(crop)))
                    {
                        File.WriteAllBytes(Path.Combine(folder,key+"Prompt.png"),pixels.Value.EncodeToPNG());
                        if(previous!=null)
                        {
                            float shift=inset?120f*125f/720:0;
                            CompareGeometry(prompt,previous["prompt"],shift); CompareGeometry(ellipse,previous["ellipse"],shift);
                            frame["expectedCenterShiftY"]=shift;
                            frame["meanPixelDifference"]=PixelDifference(pixels.Value,Path.Combine(output,"Before",(string)previous["cropImage"]));
                            if(!inset) Assert.That((float)frame["meanPixelDifference"],Is.LessThanOrEqualTo(1.5f),key+" same-content fixed-phase prompt pixels");
                            else frame["insetLimit"]="Expected20.8333px upward shift; pixel identity is intentionally not claimed. Synthetic safe inset, no device/original-reference acceptance.";
                        }
                    }
                    Assert.That(fixture.Pending.IsCompleted,Is.False);
                    File.WriteAllText(manifest,proof.ToString());
                }
                proof["status"]="CapturedActual"+phase; File.WriteAllText(manifest,proof.ToString());
            }
            finally { if((string)proof["status"]==null){proof["status"]="IncompleteOrFailed";File.WriteAllText(manifest,proof.ToString());} }
        }

        sealed class PixelOwner : IDisposable { internal readonly Texture2D Value; internal PixelOwner(Texture2D value){Value=value;} public void Dispose()=>Object.DestroyImmediate(Value); }
        static void WritePixels(Fixture fixture,Rect crop,string path){using var pixels=new PixelOwner(fixture.Pixels(crop));File.WriteAllBytes(path,pixels.Value.EncodeToPNG());}
        static void CompareGeometry(JToken current,JToken before,float shift)
        {
            for(int i=0;i<4;i++)
            {
                Assert.That((float)current["corners"][i][0],Is.EqualTo((float)before["corners"][i][0]).Within(.5f));
                Assert.That((float)current["corners"][i][1],Is.EqualTo((float)before["corners"][i][1]+shift).Within(.5f));
            }
        }
        static Rect Crop(JObject geometry,Vector2Int size)
        {
            var points=(JArray)geometry["corners"]; int x=Mathf.Max(0,Mathf.FloorToInt(points.Min(p=>(float)p[0]))-32),y=Mathf.Max(0,Mathf.FloorToInt(points.Min(p=>(float)p[1]))-32);
            int right=Mathf.Min(size.x,Mathf.CeilToInt(points.Max(p=>(float)p[0]))+32),top=Mathf.Min(size.y,Mathf.CeilToInt(points.Max(p=>(float)p[1]))+32);
            return new Rect(x,y,right-x,top-y);
        }
        static float PixelDifference(Texture2D current,string path)
        {
            using var old=new PixelOwner(new Texture2D(2,2,TextureFormat.RGB24,false)); Assert.That(old.Value.LoadImage(File.ReadAllBytes(path)),Is.True);
            Assert.That(old.Value.width,Is.EqualTo(current.width));Assert.That(old.Value.height,Is.EqualTo(current.height));
            var a=old.Value.GetPixels32();var b=current.GetPixels32();double delta=0;
            for(int i=0;i<a.Length;i++)delta+=Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);
            return(float)(delta/(a.Length*3));
        }
        static string Output()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_ENTRY_ANCHOR_QA");
            if(string.IsNullOrWhiteSpace(folder))folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/entry-anchor-review/Capture"));
            folder=Path.GetFullPath(folder);Assert.That(Path.GetPathRoot(folder).TrimEnd('\\','/'),Is.EqualTo("D:").IgnoreCase,"All QA files belong on D drive.");return folder;
        }
        static JArray V(Vector2 value)=>new JArray(value.x,value.y);
        static Rect R(JArray value)=>new Rect((float)value[0],(float)value[1],(float)value[2],(float)value[3]);
        static string Hash(string path){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
