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
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class FilterTailProbe
    {
        const string Source="Assets/Game/Modules/Arena/Res/Prefab/HeroRosterFilter.prefab";
        const string SourceGuid="35a816b11720e7641839f3379fefda41";
        const string BeforeSource="5d30274151ce1aa97435ed807a261f6c4b29a0c9bd9bd9438ea939d2fe493051";
        const string BeforeHome="bd462c3162c3dab7fdad682c8f1524e316db73abd67ad7f63ca8859e5f852f27";
        const string PanelProbeSha="8be97a41782fa4c52a450d6603e28af873aade7eec8f7b95f7c679a164b5436a";
        const string OriginalRun="Before2026120310270173f5c80c",OriginalSha="1100900eb186711755db52a35f5618e27cb9a3ce2aa93fb278d571b863497a2e";
        const string IdText=@"1003135314369479636 103150478304996431 1179812759011924179 125817884987012500 147473285434570641 1511644854144656278 1544454253109956241 18062328527736659 181037504329660628 2373789041996666215 2492700203814878960 2509628778896741345 2558185136725842891 2685258751816440223 2862984696238023428 2906256179698295715 2918549614835425678 3023019267249509069 3180734577162031960 3222679844850151153 3371937086621309475 3592210632689530218 3887381303173200454 3951059106128624895 3992916107296377741 4122859998400212333 4203188629950118477 4350614383634591308 4397946205738078217 4418339908868495053 4561189643977386145 4579338767800121045 4614107130234113850 4839632857015742432 4974976451717342332 5017797239343657423 504993097516633332 5093439119920175707 5113505512683157080 5451275979207228540 5670378984650627557 5977865447654257803 598235944786087609 6462746405729767727 6752029225294842141 7332447207694665705 7371862202850233176 7870591606294953313 7962123369436782470 7969185665077819228 8078422165336711527 861172103150220568 9055667477584886165";
        const string DynamicId="8593203660524678055";
        const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly string[] Kinds={"Source","Draft","Tower","Home","Promotion","Awakening"};
        static readonly HashSet<string> Targets=IdText.Split(new[]{' ','\r','\n','\t'},StringSplitOptions.RemoveEmptyEntries).ToHashSet();

        [Test]
        public void Remaining53StaticRolesUseSemanticStandardAnchors()
        {
            Assert.That(Targets.Count,Is.EqualTo(53));var source=AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            var rects=(Dictionary<string,RectTransform>)typeof(FilterPanelProbe).GetMethod("Resolve",Static).Invoke(null,new object[]{source.transform});
            foreach(string id in Targets.OrderBy(x=>x,StringComparer.Ordinal))
            {
                var rect=rects[id];
                Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect,out string guid,out long local),Is.True);
                Assert.That(guid,Is.EqualTo(SourceGuid));Assert.That(local.ToString(CultureInfo.InvariantCulture),Is.EqualTo(id));
                foreach(float value in new[]{rect.anchorMin.x,rect.anchorMin.y,rect.anchorMax.x,rect.anchorMax.y})
                    Assert.That(value==0f||value==.5f||value==1f,Is.True,"Frozen53 source must express center/edge/stretch, not a decimal rectangle: "+id);
            }
            new FilterPanelProbe().StaticBatch39UsesCenteredSemanticSlotsInAllSavedProfiles();
        }

        [UnityEngine.TestTools.UnityTest,Timeout(180000)]
        public IEnumerator Natural53KeepAll105StaticRolesThroughSixProfilesAndRealStates()
        {
            string original=Environment.GetEnvironmentVariable("ASTRAL_FILTER_PANEL_QA");Assert.That(string.IsNullOrWhiteSpace(original),Is.False);
            string phase=Environment.GetEnvironmentVariable("ASTRAL_FILTER_TAIL_PHASE")??"Before";
            Assert.That(phase=="Before"||phase=="After",Is.True);
            Assert.That(Hash("Assets/Game/Tests/PlayMode/FilterPanelProbe.cs"),Is.EqualTo(PanelProbeSha));
            if(phase=="Before")
            {Assert.That(Hash(Source),Is.EqualTo(BeforeSource));Assert.That(Hash("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"),Is.EqualTo(BeforeHome));}
            string originalBefore=Path.Combine(original,OriginalRun,"Before.json");Assert.That(Hash(originalBefore),Is.EqualTo(OriginalSha));
            string folder=Path.Combine(original,"Tail");Directory.CreateDirectory(folder);
            string run=Path.Combine(folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+System.Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);
            var owners=new JArray();
            var proof=new JObject{["phase"]=phase,["sourceSha256"]=Hash(Source),["homeSha256"]=Hash("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"),
                ["targets"]=new JArray(Targets.OrderBy(x=>x,StringComparer.Ordinal)),["owners"]=owners,["complete"]=false,
                ["method"]="Unchanged exact ExistingFixture/ResolveClone/Measure from frozen FilterPanelProbe. Natural Main/popup states wait real cumulativealpha>.1 and ancestor CanvasGroup.interactable; buttons must IsInteractable before dispatch. Same fake services, no prewarm, alpha override, PNG/audio/network. All106 IDs recorded,105 static plusroot/parent compared; dynamic power caption observed only."};
            string manifest=Path.Combine(run,phase+".json");Save(manifest,proof);var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1024)})
            {
                using var canvas=new AnchorRenderScope(size);using var events=new Events();
                foreach(string kind in Kinds)
                {
                    using var fixture=new Fixture(kind,canvas.Root.transform);yield return fixture.Open();canvas.Layer();
                    var mapped=((Dictionary<string,RectTransform> Rects,JObject Proof))typeof(FilterPanelProbe).GetMethod("ResolveClone",Static).Invoke(null,new object[]{kind,fixture.Value,prefab});
                    Assert.That(mapped.Rects.Count,Is.EqualTo(106));var states=new JArray();var waits=new JArray();var skipped=new JArray();
                    var owner=new JObject{["kind"]=kind,["width"]=size.x,["height"]=size.y,["identity"]=mapped.Proof,["states"]=states,["waits"]=waits,["notExercised"]=skipped};
                    Click(fixture.Toggle);yield return Shown(fixture.Filter.gameObject,"Main");Record("Main");
                    var option=fixture.Filter.Require<BindingMap>("element").Require<RectTransform>("options").Cast<Transform>().Skip(1)
                        .Select(t=>t.GetComponent<BindingMap>()).First(m=>m&&CanClick(m.Require<GameButton>("button")));
                    Click(option.Require<GameButton>("button"));Assert.That(option.Require<Image>("on").enabled,Is.True);
                    yield return null;Canvas.ForceUpdateCanvases();Record("TraitSelected");
                    foreach(string group in new[]{"enhance","weaken","general"})
                    {
                        var trigger=fixture.Filter.Require<GameButton>("show_"+group);
                        if(!CanClick(trigger)){skipped.Add(group+": actual profile trigger inactive/disabled");continue;}
                        Click(trigger);yield return Shown(fixture.Filter.Require<BindingMap>(group).gameObject,"Effect"+group);Record("Effect"+group);
                    }
                    var sets=fixture.Filter.Require<GameButton>("chooseSet");
                    if(CanClick(sets))
                    {
                        Click(sets);yield return Shown(fixture.Filter.Require<GameObject>("sets"),"Sets");Record("Sets");
                        Click(fixture.Filter.Require<GameButton>("set.speed"));Assert.That(fixture.Controls.SelectedSets.Contains("speed"),Is.True);
                        yield return null;Canvas.ForceUpdateCanvases();Record("SetSelected");
                    }
                    else skipped.Add("Sets: actual profile has no visible selectable trigger");
                    var compact=fixture.Filter.Require<GameButton>("compact");
                    if(CanClick(compact))
                    {
                        bool prior=fixture.Controls.Compact;Click(compact);Assert.That(fixture.Controls.Compact,Is.EqualTo(!prior));
                        yield return null;Canvas.ForceUpdateCanvases();Record("Compact");Click(compact);Assert.That(fixture.Controls.Compact,Is.EqualTo(prior));
                    }
                    else skipped.Add("Compact: actual profile hides/blocks this control");
                    var max=fixture.Filter.Require<GameButton>("hideMax");
                    if(CanClick(max))
                    {
                        bool prior=fixture.Filter.Require<Image>("hideMaxCheck").enabled;Click(max);
                        Assert.That(fixture.Filter.Require<Image>("hideMaxCheck").enabled,Is.EqualTo(!prior));
                        yield return null;Canvas.ForceUpdateCanvases();Record("HideMaxSelected");Click(max);
                        Assert.That(fixture.Filter.Require<Image>("hideMaxCheck").enabled,Is.EqualTo(prior));
                    }
                    else skipped.Add("HideMaxSelected: actual profile hides/blocks this control");
                    var ability=fixture.Filter.Require<GameObject>("abilityList");var show=fixture.Filter.Require<GameButton>("showAbility");
                    bool inline=!show.gameObject.activeSelf&&ability.activeSelf;if(!inline)Click(show);
                    yield return Shown(ability,inline?"InlineAbility":"Ability");Record(inline?"InlineAbility":"Ability");
                    string key=kind=="Draft"?"attack":"power";Click(fixture.Filter.Require<GameButton>("sort_"+key));Assert.That(fixture.Controls.Sort,Is.EqualTo(key));
                    yield return null;Canvas.ForceUpdateCanvases();Record("AbilitySelected");fixture.Controls.Close();
                    double deadline=Time.realtimeSinceStartupAsDouble+2;
                    while(fixture.Filter.gameObject.activeSelf&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
                    Assert.That(fixture.Filter.gameObject.activeSelf,Is.False);Record("Closed");
                    Click(fixture.Toggle);yield return Shown(fixture.Filter.gameObject,"Reopened");Assert.That(fixture.Controls.Sort,Is.EqualTo(key));Record("Reopened");
                    string ownerFile=Path.Combine(run,kind+size.x+"x"+size.y+".json");Save(ownerFile,owner);
                    owners.Add(new JObject{["kind"]=kind,["width"]=size.x,["height"]=size.y,["file"]=ownerFile,["sha256"]=Hash(ownerFile),["states"]=states.Count});Save(manifest,proof);
                    IEnumerator Shown(GameObject target,string state)
                    {
                        double start=Time.realtimeSinceStartupAsDouble;
                        while(target.activeInHierarchy&&(Alpha(target.transform)<=.1f||!Interactive(target.transform))&&Time.realtimeSinceStartupAsDouble-start<2)yield return null;
                        Assert.That(target.activeInHierarchy&&Alpha(target.transform)>.1f&&Interactive(target.transform),Is.True,kind+" natural/interactable "+state);
                        Canvas.ForceUpdateCanvases();waits.Add(new JObject{["state"]=state,["alpha"]=Alpha(target.transform),["interactableAncestors"]=true,["seconds"]=Time.realtimeSinceStartupAsDouble-start});
                    }
                    void Record(string state)
                    {
                        var root=(RectTransform)fixture.Filter.transform;
                        JObject Measure(RectTransform rect)=>(JObject)typeof(FilterPanelProbe).GetMethod("Measure",Static).Invoke(null,new object[]{rect,root,canvas});
                        states.Add(new JObject{["state"]=state,["sort"]=fixture.Controls.Sort,["compact"]=fixture.Controls.Compact,
                            ["root"]=Measure(root),["parent"]=Measure((RectTransform)root.parent),["rows"]=new JArray(mapped.Rects.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>{var row=Measure(p.Value);row["id"]=p.Key;return row;}))});
                    }
                }
            }
            Assert.That(owners.Count,Is.EqualTo(24));proof["complete"]=true;Save(manifest,proof);Compare(proof,JObject.Parse(File.ReadAllText(originalBefore)),false);
            if(phase=="After")
            {
                var pointer=JObject.Parse(File.ReadAllText(Path.Combine(folder,"BeforeLatest.json")));string before=(string)pointer["manifest"];
                Assert.That(Hash(before),Is.EqualTo((string)pointer["sha256"]));Compare(proof,JObject.Parse(File.ReadAllText(before)),true);Remaining53StaticRolesUseSemanticStandardAnchors();
            }
            else {Assert.That(Hash(Source),Is.EqualTo(BeforeSource));Assert.That(Hash("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"),Is.EqualTo(BeforeHome));}
            File.WriteAllText(Path.Combine(folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString(Formatting.Indented));Assert.That(Hash(originalBefore),Is.EqualTo(OriginalSha));
        }

        static void Compare(JObject current,JObject before,bool exactStates)
        {
            double max=0;int quads=0;
            foreach(var item in current["owners"])
            {
                var prior=before["owners"].Single(o=>(string)o["kind"]==(string)item["kind"]&&(int)o["width"]==(int)item["width"]&&(int)o["height"]==(int)item["height"]);
                Assert.That(Hash((string)prior["file"]),Is.EqualTo((string)prior["sha256"]));
                var a=JObject.Parse(File.ReadAllText((string)item["file"]));var b=JObject.Parse(File.ReadAllText((string)prior["file"]));
                if(exactStates)Assert.That(a["states"].Select(s=>(string)s["state"]),Is.EqualTo(b["states"].Select(s=>(string)s["state"])));
                foreach(var state in a["states"])
                {
                    var old=b["states"].SingleOrDefault(s=>(string)s["state"]==(string)state["state"]);if(old==null){Assert.That(exactStates,Is.False);continue;}
                    Near(state["root"],old["root"]);Near(state["parent"],old["parent"]);Assert.That(((JArray)state["rows"]).Count,Is.EqualTo(106));
                    foreach(var row in state["rows"])if((string)row["id"]!=DynamicId)Near(row,old["rows"].Single(x=>(string)x["id"]==(string)row["id"]));
                }
            }
            TestContext.WriteLine("Natural all105+root/parent comparedquads="+quads+" maximumaxis="+max.ToString("R",CultureInfo.InvariantCulture));Assert.That(max,Is.LessThanOrEqualTo(.003));
            void Near(JToken a,JToken b)
            {
                quads++;
                double[] Values(JToken t)=>t is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Where(x=>x.Type!=JTokenType.Null).Select(x=>Convert.ToDouble(x.Value,CultureInfo.InvariantCulture)).ToArray():Array.Empty<double>();
                foreach(string field in new[]{"parentSize","size","parentLocalPivot","corners","pivot","localScale"})
                {var x=Values(a[field]);var y=Values(b[field]);Assert.That(x.Length,Is.EqualTo(y.Length));for(int axis=0;axis<x.Length;axis++)max=Math.Max(max,Math.Abs(x[axis]-y[axis]));}
            }
        }
        static bool CanClick(GameButton b)=>b.gameObject.activeInHierarchy&&b.IsInteractable();
        static void Click(GameButton b){Assert.That(CanClick(b),Is.True,"Real button and ancestor groups must permit interaction: "+b.name);b.onClick.Invoke();}
        static bool Interactive(Transform t){foreach(var g in t.GetComponentsInParent<CanvasGroup>(true)){if(!g.interactable)return false;if(g.ignoreParentGroups)break;}return true;}
        static float Alpha(Transform t)=>(float)typeof(FilterPanelProbe).GetMethod("Alpha",Static).Invoke(null,new object[]{t});
        static string Hash(string path){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-",string.Empty).ToLowerInvariant();}
        static void Save(string path,JObject data)=>File.WriteAllText(path,data.ToString(Formatting.None));
        sealed class Fixture:IDisposable
        {
            readonly Type type=typeof(FilterPanelProbe).GetNestedType("ExistingFixture",BindingFlags.NonPublic);internal readonly object Value;
            internal Fixture(string kind,Transform canvas){Value=Activator.CreateInstance(type,Instance,null,new object[]{kind,canvas},CultureInfo.InvariantCulture);}
            object Get(string key)=>type.GetProperty(key,Instance).GetValue(Value);
            internal BindingMap Filter=>(BindingMap)Get("Filter");internal RosterFilterControls Controls=>(RosterFilterControls)Get("Controls");internal GameButton Toggle=>(GameButton)Get("Toggle");
            internal IEnumerator Open()=>(IEnumerator)type.GetMethod("Open",Instance).Invoke(Value,null);public void Dispose()=>((IDisposable)Value).Dispose();
        }
        sealed class Events:IDisposable
        {readonly GameObject root;internal Events(){if(!EventSystem.current)root=new GameObject("FilterTailEvents",typeof(EventSystem),typeof(StandaloneInputModule));}public void Dispose(){if(root)Object.DestroyImmediate(root);}}
    }
}
#endif
