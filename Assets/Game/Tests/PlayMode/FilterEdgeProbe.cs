#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class FilterEdgeProbe
    {
        const string Source="Assets/Game/Modules/Arena/Res/Prefab/HeroRosterFilter.prefab";
        const string BeforeSource="46266a543376b3faadd659923f88188811c1b97303813c03db68d6479aa4a3aa";
        const string BeforeHome="9a53baf21a4d6945e7060b80940d1486046a42a1ceb925396e43248e365fbf94";
        const string Dynamic="8593203660524678055";
        const string IdText="1877536721932408793 3308234464490764591 4124922693371056993 4301493523458818442 4923837549487753840 5939856041618362464 6374905983104859155 6383664453343131849 81568500266093882 827190940544284518 8786347450376155279 8818459350916425 888504898535586644 8593203660524678055";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly string[] Kinds={"Source","Draft","Tower","Home","Promotion","Awakening"};

        [Test]
        public void Boundary14UsesStandardSourceAndExplicitFormationOwner()
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            var rects=(Dictionary<string,RectTransform>)typeof(FilterPanelProbe).GetMethod("Resolve",S).Invoke(null,new object[]{source.transform});
            foreach(string id in IdText.Split(' '))
                foreach(float value in new[]{rects[id].anchorMin.x,rects[id].anchorMin.y,rects[id].anchorMax.x,rects[id].anchorMax.y})
                    Assert.That(value==0||value==.5f||value==1,Is.True,"Boundary/dynamic source must use standard anchors: "+id);
            Assert.That(rects["1877536721932408793"].anchorMin,Is.EqualTo(Vector2.zero),"Responsive panel must receive its actual root's resize notification.");
            Assert.That(rects["1877536721932408793"].anchorMax,Is.EqualTo(Vector2.one));
            foreach(string kind in Kinds)
            {
                string path=(string)typeof(FilterSortLife).GetMethod("HostPath",S).Invoke(null,new object[]{kind});
                object toolbar=typeof(FilterSortLife).GetMethod("Map",S).Invoke(null,new object[]{AssetDatabase.LoadAssetAtPath<GameObject>(path),kind});
                var map=(BindingMap)toolbar.GetType().GetField("Filter",I).GetValue(toolbar);
                var layout=map.Require<RectTransform>("panel").GetComponent<RosterPanelLayout>();
                if(kind!="Promotion"&&kind!="Awakening")Assert.That(new SerializedObject(layout).FindProperty("formation").boolValue,Is.EqualTo(kind=="Tower"||kind=="Home"));
                Assert.That(map.Require<GameButton>("showAbility").GetComponents<Component>().Any(c=>c&&c.GetType().FullName=="AstralOath.Client.Common.CaptionIconLayout"),Is.True);
            }
            new FilterTailProbe().Remaining53StaticRolesUseSemanticStandardAnchors();
        }

        [UnityEngine.TestTools.UnityTest,Timeout(180000)]
        public IEnumerator ExistingSixOwnersKeepScrollBoundsAndFollowCaptionAfterResizeAndText()
        {
            string qa=Environment.GetEnvironmentVariable("ASTRAL_FILTER_PANEL_QA");Assert.That(string.IsNullOrWhiteSpace(qa),Is.False);
            string phase=Environment.GetEnvironmentVariable("ASTRAL_FILTER_EDGE_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);
            if(phase=="Before"){Assert.That(Hash(Source),Is.EqualTo(BeforeSource));Assert.That(Hash("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"),Is.EqualTo(BeforeHome));}
            string folder=Path.Combine(qa,"Edge");Directory.CreateDirectory(folder);
            string run=Path.Combine(folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+System.Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);
            var owners=new JArray();double maximumError=0;
            var proof=new JObject{["phase"]=phase,["sourceSha256"]=Hash(Source),["owners"]=owners,["complete"]=false,
                ["method"]="Existing approved fixture/identity/measure only. Six actual profiles at1920; original fourratio static data reused. Real popup state, viewport/content/normPos and active first/last quads. Root resize and direct text setter are isolated numerical seams; never invoke icon writer to conceal staleness. No prewarm/alphaoverride/PNG/audio/network."};
            string manifest=Path.Combine(run,phase+".json");Save(manifest,proof);var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            using(var canvas=new AnchorRenderScope(new Vector2Int(1920,1080)))
            foreach(string kind in Kinds)
            {
                using var fixture=new Fixture(kind,canvas.Root.transform);yield return fixture.Open();canvas.Layer();
                var mapped=((Dictionary<string,RectTransform> Rects,JObject Proof))typeof(FilterPanelProbe).GetMethod("ResolveClone",S).Invoke(null,new object[]{kind,fixture.Value,prefab});
                var states=new JArray();var owner=new JObject{["kind"]=kind,["identity"]=mapped.Proof,["states"]=states};
                Click(fixture.Toggle);yield return Shown(fixture.Filter.gameObject);Record("Main",false);
                foreach(string group in new[]{"enhance","weaken","general"})
                {
                    var trigger=fixture.Filter.Require<GameButton>("show_"+group);if(!CanClick(trigger))continue;
                    Click(trigger);yield return Shown(fixture.Filter.Require<BindingMap>(group).gameObject);Record("Effect"+group,false);
                    var scroll=fixture.Filter.Require<BindingMap>(group).GetComponentInChildren<ScrollRect>(true);float old=scroll.verticalNormalizedPosition;
                    scroll.verticalNormalizedPosition=.37f;yield return null;Canvas.ForceUpdateCanvases();Record("Scroll"+group,false);scroll.verticalNormalizedPosition=old;
                }
                var set=fixture.Filter.Require<GameButton>("chooseSet");
                if(CanClick(set))
                {
                    Click(set);yield return Shown(fixture.Filter.Require<GameObject>("sets"));Record("Sets",false);
                    var scroll=fixture.Filter.Require<GameObject>("sets").GetComponentInChildren<ScrollRect>(true);float old=scroll.verticalNormalizedPosition;
                    scroll.verticalNormalizedPosition=.37f;yield return null;Canvas.ForceUpdateCanvases();Record("ScrollSets",false);scroll.verticalNormalizedPosition=old;
                }
                var ability=fixture.Filter.Require<GameObject>("abilityList");var show=fixture.Filter.Require<GameButton>("showAbility");bool inline=!show.gameObject.activeSelf&&ability.activeSelf;
                if(!inline)Click(show);yield return Shown(ability);
                string key=kind=="Draft"?"attack":"power";Click(fixture.Filter.Require<GameButton>("sort_"+key));Assert.That(fixture.Controls.Sort,Is.EqualTo(key));
                if(!inline)
                {
                    double close=Time.realtimeSinceStartupAsDouble+2;while(fixture.Filter.gameObject.activeSelf&&Time.realtimeSinceStartupAsDouble<close)yield return null;
                    Assert.That(fixture.Filter.gameObject.activeSelf,Is.False);Click(fixture.Toggle);yield return Shown(fixture.Filter.gameObject);
                }
                var root=(RectTransform)fixture.Filter.transform;var caption=fixture.Filter.Require<GameText>("abilityCaption");var icon=fixture.Filter.Require<Image>("abilityPower");
                bool validate=kind!="Draft";Record("Normal",validate);
                Vector2 priorSize=root.sizeDelta;string priorText=caption.text;
                root.sizeDelta=priorSize+new Vector2(173,-79);yield return null;Canvas.ForceUpdateCanvases();yield return null;Record("Resize",validate);
                caption.text=priorText+" "+priorText;yield return null;Canvas.ForceUpdateCanvases();yield return null;Record("TextSeam",validate);
                caption.text=priorText;root.sizeDelta=priorSize;yield return null;Canvas.ForceUpdateCanvases();yield return null;Record("Restored",validate);
                if(phase=="After"&&show.gameObject.activeInHierarchy&&icon.enabled)
                {
                    var dismiss=fixture.Filter.Require<GameButton>("close");yield return Clickable(dismiss);Click(dismiss);
                    double close=Time.realtimeSinceStartupAsDouble+2;
                    while(fixture.Filter.gameObject.activeSelf&&Time.realtimeSinceStartupAsDouble<close)yield return null;
                    Assert.That(fixture.Filter.gameObject.activeSelf,Is.False);Click(fixture.Toggle);yield return Shown(fixture.Filter.gameObject);
                    Record("NaturalReopen",validate);
                    owner["naturalReopen"]=states.Last.DeepClone();states.RemoveAt(states.Count-1);
                }
                string file=Path.Combine(run,kind+".json");Save(file,owner);owners.Add(new JObject{["kind"]=kind,["file"]=file,["sha256"]=Hash(file)});Save(manifest,proof);

                void Record(string state,bool check)
                {
                    var coordinate=(RectTransform)fixture.Filter.transform;
                    JObject Measure(RectTransform rect)=>(JObject)typeof(FilterPanelProbe).GetMethod("Measure",S).Invoke(null,new object[]{rect,coordinate,canvas});
                    var target=fixture.Filter.Require<Image>("abilityPower");var label=fixture.Filter.Require<GameText>("abilityCaption");var parent=(RectTransform)target.transform.parent;
                    bool requested=check;
                    check=check&&label.gameObject.activeInHierarchy&&target.gameObject.activeInHierarchy&&target.enabled;
                    float width=label.GetPreferredValues(label.text,float.PositiveInfinity,float.PositiveInfinity).x;
                    var end=parent.InverseTransformPoint(label.transform.TransformPoint(new Vector3(label.rectTransform.rect.xMin+label.margin.x+width,label.rectTransform.rect.center.y,0)));
                    var expected=new Vector2(end.x+6+19.5f,end.y);var actual=(Vector2)parent.InverseTransformPoint(target.transform.position);
                    double error=check?Math.Max(Math.Abs(actual.x-expected.x),Math.Abs(actual.y-expected.y)):0;
                    if(check)error=Math.Max(error,Math.Max(Math.Abs(target.rectTransform.rect.width-39),Math.Abs(target.rectTransform.rect.height-39)));
                    maximumError=Math.Max(maximumError,error);
                    var scrolls=new JArray();
                    foreach(var scroll in fixture.Filter.GetComponentsInChildren<ScrollRect>(true))
                    {
                        var active=scroll.content.Cast<Transform>().Where(t=>t.gameObject.activeInHierarchy).ToArray();
                        scrolls.Add(new JObject{["id"]=mapped.Rects.Single(p=>p.Value==scroll.transform).Key,["path"]=Measure((RectTransform)scroll.transform)["path"],["active"]=scroll.gameObject.activeInHierarchy,["viewport"]=Measure(scroll.viewport),["content"]=Measure(scroll.content),
                            ["normalized"]=new JArray(scroll.normalizedPosition.x,scroll.normalizedPosition.y),["first"]=active.Length>0?Measure((RectTransform)active[0]):null,["last"]=active.Length>0?Measure((RectTransform)active[active.Length-1]):null});
                    }
                    states.Add(new JObject{["state"]=state,["root"]=Measure(coordinate),["parent"]=Measure((RectTransform)coordinate.parent),
                        ["rows"]=new JArray(mapped.Rects.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>{var row=Measure(p.Value);row["id"]=p.Key;return row;})),["scrolls"]=scrolls,
                        ["dynamic"]=new JObject{["checked"]=check,["requested"]=requested,["captionActive"]=label.gameObject.activeInHierarchy,["iconActive"]=target.gameObject.activeInHierarchy,
                            ["reason"]=check?"real selectedpower; active caption layout":requested?"Potion inline mode keeps this entire trigger inactive; TMP does not schedule hidden text layout. Hidden geometry is recorded; no fake activation.":"Draft does not supportpower; icon stays disabled",
                            ["label"]=label.text,["iconEnabled"]=target.enabled,["actual"]=new JArray(actual.x,actual.y),["expected"]=new JArray(expected.x,expected.y),["error"]=error}});
                }
            }
            proof["complete"]=true;proof["maximumExpectedIconError"]=maximumError;Save(manifest,proof);
            File.WriteAllText(Path.Combine(folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString(Formatting.Indented));
            if(phase=="After")
            {
                string before=Path.Combine(folder,"Before202612031209191c6b7616","Before.json");
                Assert.That(Hash(before),Is.EqualTo("2bd1817c48b7af821dd2392f6ac89dc9a99c2ad4cc0d8079df14f3b8483ad4e3"));
                CompareAddon(proof,JObject.Parse(File.ReadAllText(before)));
                Boundary14UsesStandardSourceAndExplicitFormationOwner();
                // Reuse the existing full105/fourratio run, preserving its prior
                // adopted pointer and every old dataset. The new pointer is kept here.
                string fullPointer=Path.Combine(qa,"Tail","AfterLatest.json");byte[] previous=File.ReadAllBytes(fullPointer);
                string previousPhase=Environment.GetEnvironmentVariable("ASTRAL_FILTER_TAIL_PHASE");
                try
                {
                    Environment.SetEnvironmentVariable("ASTRAL_FILTER_TAIL_PHASE","After");
                    yield return new FilterTailProbe().Natural53KeepAll105StaticRolesThroughSixProfilesAndRealStates();
                    File.WriteAllBytes(Path.Combine(run,"All105AfterLatest.json"),File.ReadAllBytes(fullPointer));
                }
                finally{Environment.SetEnvironmentVariable("ASTRAL_FILTER_TAIL_PHASE",previousPhase);File.WriteAllBytes(fullPointer,previous);}
            }
            Assert.That(maximumError,Is.LessThanOrEqualTo(.003),"Icon must follow real caption geometry after resize/text without a business redraw: "+manifest);
        }
        static void CompareAddon(JObject after,JObject before)
        {
            double maximum=0;int count=0;
            foreach(var owner in after["owners"])
            {
                var prior=before["owners"].Single(o=>(string)o["kind"]==(string)owner["kind"]);
                Assert.That(Hash((string)prior["file"]),Is.EqualTo((string)prior["sha256"]));
                var a=JObject.Parse(File.ReadAllText((string)owner["file"]));var b=JObject.Parse(File.ReadAllText((string)prior["file"]));
                Assert.That(a["states"].Select(s=>(string)s["state"]),Is.EqualTo(b["states"].Select(s=>(string)s["state"])));
                foreach(var state in a["states"])
                {
                    var old=b["states"].Single(s=>(string)s["state"]==(string)state["state"]);
                    Near(state["root"],old["root"]);Near(state["parent"],old["parent"]);
                    Assert.That(((JArray)state["rows"]).Count,Is.EqualTo(106));
                    foreach(var row in state["rows"])if((string)row["id"]!=Dynamic)Near(row,old["rows"].Single(r=>(string)r["id"]==(string)row["id"]));
                    foreach(var scroll in state["scrolls"])
                    {
                        var previous=old["scrolls"].Single(s=>(string)s["id"]==(string)scroll["id"]);
                        Assert.That((bool)scroll["active"],Is.EqualTo((bool)previous["active"]));
                        Near(scroll["viewport"],previous["viewport"]);Near(scroll["content"],previous["content"]);
                        foreach(string edge in new[]{"first","last"})
                            if(scroll[edge].Type!=JTokenType.Null||previous[edge].Type!=JTokenType.Null)
                            {Assert.That(scroll[edge].Type,Is.Not.EqualTo(JTokenType.Null));Assert.That(previous[edge].Type,Is.Not.EqualTo(JTokenType.Null));Near(scroll[edge],previous[edge]);}
                        for(int axis=0;axis<2;axis++)
                        {
                            double extent=(double)scroll["content"]["size"][axis]-(double)scroll["viewport"]["size"][axis];
                            double oldExtent=(double)previous["content"]["size"][axis]-(double)previous["viewport"]["size"][axis];
                            // With no scrolling range UGUI returns a boundary-dependent0/1.
                            // All viewport/content quads above remain strictly compared.
                            if(extent>.003||oldExtent>.003)
                                maximum=Math.Max(maximum,Math.Abs((double)scroll["normalized"][axis]-(double)previous["normalized"][axis]));
                        }
                    }
                }
            }
            TestContext.WriteLine("Edge static/scroll quads="+count+" maximumaxis="+maximum.ToString("R",CultureInfo.InvariantCulture));
            Assert.That(maximum,Is.LessThanOrEqualTo(.003),"Original static and scroll geometry/normalizedPosition must remain unchanged.");
            void Near(JToken a,JToken b)
            {
                count++;
                double[] Values(JToken t)=>t is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Where(v=>v.Type!=JTokenType.Null).Select(v=>Convert.ToDouble(v.Value,CultureInfo.InvariantCulture)).ToArray():Array.Empty<double>();
                foreach(string field in new[]{"parentSize","size","parentLocalPivot","corners","pivot","localScale"})
                {var x=Values(a[field]);var y=Values(b[field]);Assert.That(x.Length,Is.EqualTo(y.Length));for(int i=0;i<x.Length;i++)maximum=Math.Max(maximum,Math.Abs(x[i]-y[i]));}
            }
        }
        static IEnumerator Shown(GameObject target)
        {double start=Time.realtimeSinceStartupAsDouble;while(target.activeInHierarchy&&Alpha(target.transform)<=.1f&&Time.realtimeSinceStartupAsDouble-start<2)yield return null;Assert.That(target.activeInHierarchy&&Alpha(target.transform)>.1f,Is.True);Canvas.ForceUpdateCanvases();}
        static IEnumerator Clickable(GameButton button)
        {double until=Time.realtimeSinceStartupAsDouble+2;while(!CanClick(button)&&Time.realtimeSinceStartupAsDouble<until)yield return null;Assert.That(CanClick(button),Is.True,button.name+" must naturally finish opening.");}
        static float Alpha(Transform t)=>(float)typeof(FilterPanelProbe).GetMethod("Alpha",S).Invoke(null,new object[]{t});
        static bool CanClick(GameButton b)=>b.gameObject.activeInHierarchy&&b.IsInteractable();
        static void Click(GameButton b){Assert.That(CanClick(b),Is.True,b.name);b.onClick.Invoke();}
        static string Hash(string path){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-",string.Empty).ToLowerInvariant();}
        static void Save(string path,JObject value)=>File.WriteAllText(path,value.ToString(Formatting.None));
        sealed class Fixture:IDisposable
        {
            readonly Type type=typeof(FilterPanelProbe).GetNestedType("ExistingFixture",BindingFlags.NonPublic);internal readonly object Value;
            internal Fixture(string kind,Transform canvas){Value=Activator.CreateInstance(type,I,null,new object[]{kind,canvas},CultureInfo.InvariantCulture);}
            object Get(string key)=>type.GetProperty(key,I).GetValue(Value);internal BindingMap Filter=>(BindingMap)Get("Filter");internal RosterFilterControls Controls=>(RosterFilterControls)Get("Controls");internal GameButton Toggle=>(GameButton)Get("Toggle");
            internal IEnumerator Open()=>(IEnumerator)type.GetMethod("Open",I).Invoke(Value,null);public void Dispose()=>((IDisposable)Value).Dispose();
        }
    }
}
#endif
