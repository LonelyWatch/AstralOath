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
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class FilterPanelProbe
    {
        const string Source="Assets/Game/Modules/Arena/Res/Prefab/HeroRosterFilter.prefab";
        const string SourceGuid="35a816b11720e7641839f3379fefda41";
        const string SourceSha="7adc0ae75fa318469f4b13f85cdcb0ff5602b118d50260e2fc114e9a4b77d807";
        const string MetaSha="99fa2805a6758f781fdda88f32e8697648c139b159d4f2330b29698c4be67656";
        const string FixtureSha="febc411cc111a70fe5ae81d41c36ba00436636d91d58a321c6b9f311207517b5";
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly string[] Kinds={"Source","Draft","Tower","Home","Promotion","Awakening"};
        // The106 noncanonical self-owned source Rect IDs in the adopted PostBagDay snapshot.
        // Trait/Set/Sort interiors and every nested Common source are excluded.
        const string FrozenIds=@"1003135314369479636 103150478304996431 112556132760895245 1179812759011924179 125817884987012500 1304595934663455242
147473285434570641 1511644854144656278 1544454253109956241 1590110648788117754 16994631366835779 18062328527736659
181037504329660628 1877536721932408793 1900965597512407939 2373789041996666215 2492700203814878960 2509628778896741345
2558185136725842891 2611977967598164279 2650902303708434685 2675804374213282928 2685258751816440223 2862984696238023428
2906256179698295715 2918549614835425678 3023019267249509069 3180734577162031960 3222679844850151153 330185874384421601
3308234464490764591 3371937086621309475 3527514359478686533 3592210632689530218 3680673157321975589 38778785816458027
3887381303173200454 3951059106128624895 3992916107296377741 3993563031043174973 4056130792448213864 4100730568857241192
4122859998400212333 4124922693371056993 4203188629950118477 4275527220397177732 4301493523458818442 4350614383634591308
4397946205738078217 4418339908868495053 4444613793366215840 4561189643977386145 4561815202636862518 4579338767800121045
4614107130234113850 4706510438300161388 4712466959870424957 4839632857015742432 4923837549487753840 4974976451717342332
498754494660818585 5017797239343657423 504993097516633332 5050328412777898910 5093439119920175707 5113505512683157080
5268747969467273824 5451275979207228540 5459805570921478947 5595339973388301687 5670378984650627557 5939856041618362464
5977865447654257803 598235944786087609 6374905983104859155 6383664453343131849 6462746405729767727 6679755843023869046
6752029225294842141 6824265845859293591 6919894688282617214 6943881090463162159 7332447207694665705 7371862202850233176
7412242161099701396 7478863642497502163 7547808899646048338 7594883070841421583 7795893384115832060 7870591606294953313
7962123369436782470 7969185665077819228 8078422165336711527 81568500266093882 816901609985198410 827190940544284518
8357763497250478827 8437102603863247676 8593203660524678055 861172103150220568 8786347450376155279 8800593821487371651
8818459350916425 888504898535586644 9055667477584886165 9165890954512209809";
        static readonly HashSet<string> Ids=FrozenIds.Split(new[]{' ','\r','\n','\t'},StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        const string BeforeRun="Before2026120310270173f5c80c";
        const string BeforeSha="1100900eb186711755db52a35f5618e27cb9a3ce2aa93fb278d571b863497a2e";
        const string LayoutType="AstralOath.Client.Common.RosterPanelLayout";
        const string BatchIds=@"112556132760895245 1304595934663455242 1590110648788117754 16994631366835779 1900965597512407939 2611977967598164279 2650902303708434685 2675804374213282928 330185874384421601 3527514359478686533 3680673157321975589 38778785816458027 3993563031043174973 4056130792448213864 4100730568857241192 4275527220397177732 4444613793366215840 4561815202636862518 4706510438300161388 4712466959870424957 498754494660818585 5050328412777898910 5268747969467273824 5459805570921478947 5595339973388301687 6679755843023869046 6824265845859293591 6919894688282617214 6943881090463162159 7412242161099701396 7478863642497502163 7547808899646048338 7594883070841421583 7795893384115832060 816901609985198410 8357763497250478827 8437102603863247676 8800593821487371651 9165890954512209809";
        static readonly HashSet<string> Batch=BatchIds.Split(new[]{' ','\r','\n','\t'},StringSplitOptions.RemoveEmptyEntries).ToHashSet();

        [Test]
        public void StaticBatch39UsesCenteredSemanticSlotsInAllSavedProfiles()
        {
            Assert.That(Batch.Count,Is.EqualTo(39));
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            var sourceRects=Resolve(source.transform);
            foreach(string id in Batch)
            {
                Assert.That(sourceRects[id].anchorMin,Is.EqualTo(Vector2.one*.5f),"Frozen static39 source must use canonical center: "+id);
                Assert.That(sourceRects[id].anchorMax,Is.EqualTo(Vector2.one*.5f),"Frozen static39 source must use canonical center: "+id);
            }
            const BindingFlags statics=BindingFlags.Static|BindingFlags.NonPublic;
            foreach(string kind in Kinds)
            {
                string path=(string)typeof(FilterSortLife).GetMethod("HostPath",statics).Invoke(null,new object[]{kind});
                var host=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                object toolbar=typeof(FilterSortLife).GetMethod("Map",statics).Invoke(null,new object[]{host,kind});
                var filter=(BindingMap)toolbar.GetType().GetField("Filter",Members).GetValue(toolbar);
                var layout=filter.Require<RectTransform>("panel").GetComponents<Component>().SingleOrDefault(c=>c&&c.GetType().FullName==LayoutType);
                Assert.That(layout,Is.Not.Null,kind+" must use the shared semantic slot owner.");
                var serialized=new SerializedObject(layout);
                Assert.That(serialized.FindProperty("bindings").objectReferenceValue==filter,Is.True,kind+" layout owns this actual root map.");
                Assert.That(serialized.FindProperty("profile").intValue,Is.EqualTo(kind=="Promotion"?1:kind=="Awakening"?2:0),kind+" has an explicit semantic profile.");
            }
        }

        [UnityEngine.TestTools.UnityTest,Timeout(180000)]
        public IEnumerator BeforeRecordsSixActualOwnersAndNaturalStatesAtFourRatios()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_FILTER_PANEL_QA");
            Assert.That(string.IsNullOrWhiteSpace(folder),Is.False,"Set the isolated Before evidence directory.");
            string phase=Environment.GetEnvironmentVariable("ASTRAL_FILTER_PANEL_PHASE")??"Before";
            Assert.That(phase=="Before"||phase=="After",Is.True);
            if(phase=="Before")Assert.That(Hash(Source),Is.EqualTo(SourceSha),"Before requires the actual frozen original source.");
            Assert.That(Hash(Source+".meta"),Is.EqualTo(MetaSha));
            Assert.That(Hash("Assets/Game/Tests/PlayMode/FilterSortLife.cs"),Is.EqualTo(FixtureSha),"Reuse the already verified six-route fixture unchanged.");
            Assert.That(Ids.Count,Is.EqualTo(106));
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            Assert.That(source,Is.Not.Null);
            var sourceRects=Resolve(source.transform);
            Assert.That(sourceRects.Count,Is.EqualTo(106));
            var frozen=new JArray(Ids.OrderBy(id=>id,StringComparer.Ordinal).Select(id=>new JObject{
                ["id"]=id,["path"]=NodePath(sourceRects[id],source.transform),
                ["anchorMin"]=V(sourceRects[id].anchorMin),["anchorMax"]=V(sourceRects[id].anchorMax),
                ["pivot"]=V(sourceRects[id].pivot),["sizeDelta"]=V(sourceRects[id].sizeDelta),
                ["anchoredPosition"]=V(sourceRects[id].anchoredPosition)
            }));
            string run=Path.Combine(folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));
            Directory.CreateDirectory(run);
            var owners=new JArray();
            var proof=new JObject{
                ["phase"]=phase,["sourceSha256"]=Hash(Source),["metaSha256"]=MetaSha,["fixtureSha256"]=FixtureSha,
                ["targetCount"]=106,["targets"]=frozen,["owners"]=owners,["complete"]=false,
                ["method"]="Unchanged FilterSortLife private Fixture: actual six owner initialization/fake services, real RosterFilterControls callbacks, four height-scaled Canvas ratios. Normal Canvas/layout frames; closure waits for its real alpha exit. After alone also waits for real popup cumulative alpha>0.1 (2s timeout), without changing alpha or prewarming. Clone GameButton FeedbackSound is Silent; the isolated root Canvas has no GameUiFeedback audio. No PNG, pointer sound or HTTP.",
                ["visibilityMeaning"]="activeInHierarchy and Graphic.enabled/CanvasRenderer.cull plus cumulative CanvasGroup alpha are observations. Active/graphic coverage is listed separately; a hidden or disabled graphic is never counted as covered. This numerical node probe does not establish pixel visibility or Native acceptance.",
                ["dynamicWriter"]="AbilityPowerIcon source Rect8593203660524678055 remains owned by RosterFilterControls.PlaceCaptionIcon; observe its actual text-following geometry, do not migrate it from the saved anchor."
            };
            string manifest=Path.Combine(run,phase+".json");
            Save(manifest,proof);
            foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1024)})
            {
                using var canvas=new AnchorRenderScope(size);
                using var events=new Events();
                foreach(string kind in Kinds)
                {
                    using var fixture=new ExistingFixture(kind,canvas.Root.transform);
                    yield return fixture.Open();
                    canvas.Layer();
                    Assert.That(fixture.Controls,Is.Not.Null);
                    var resolved=ResolveClone(kind,fixture,source);
                    var rects=resolved.Rects;
                    Assert.That(rects.Keys.OrderBy(id=>id,StringComparer.Ordinal),Is.EqualTo(Ids.OrderBy(id=>id,StringComparer.Ordinal)),kind+" must preserve all106 actual source identities.");
                    var states=new JArray();var skipped=new JArray();
                    var owner=new JObject{
                        ["kind"]=kind,["width"]=size.x,["height"]=size.y,["sourceIds"]=106,["states"]=states,["notExercised"]=skipped,
                        ["initialization"]=(string)fixture.Field("Method"),["identity"]=resolved.Proof
                    };
                    var visibilityWaits=new JArray();owner["naturalVisibilityWaits"]=visibilityWaits;
                    fixture.Toggle.onClick.Invoke();
                    yield return null;Canvas.ForceUpdateCanvases();
                    Assert.That(fixture.Filter.gameObject.activeInHierarchy,Is.True);
                    Record("Main");

                    // A genuine selected trait, without making an inactive slot visible.
                    var option=fixture.Filter.Require<BindingMap>("element").Require<RectTransform>("options").Cast<Transform>()
                        .Select(t=>t.GetComponent<BindingMap>()).FirstOrDefault(m=>m&&m.gameObject.activeInHierarchy&&
                            global::AstralOath.Client.Core.NodeLabel.Original(m.name)!="all"&&m.Require<GameButton>("button").interactable);
                    Assert.That(option,Is.Not.Null,kind+" has no naturally active selectable element.");
                    option.Require<GameButton>("button").onClick.Invoke();
                    Assert.That(option.Require<Image>("on").enabled,Is.True);
                    yield return null;Canvas.ForceUpdateCanvases();Record("TraitSelected");

                    foreach(string group in new[]{"enhance","weaken","general"})
                    {
                        var trigger=fixture.Filter.Require<GameButton>("show_"+group);
                        if(!CanInvoke(trigger)){skipped.Add(group+": real trigger inactive/disabled in this owner");continue;}
                        trigger.onClick.Invoke();yield return null;Canvas.ForceUpdateCanvases();
                        Assert.That(fixture.Filter.Require<BindingMap>(group).gameObject.activeInHierarchy,Is.True);
                        if(phase=="After")yield return Shown(fixture.Filter.Require<BindingMap>(group).gameObject,"Effect"+group);
                        Record("Effect"+group);
                    }
                    var setTrigger=fixture.Filter.Require<GameButton>("chooseSet");
                    if(CanInvoke(setTrigger))
                    {
                        setTrigger.onClick.Invoke();yield return null;Canvas.ForceUpdateCanvases();
                        if(phase=="After")yield return Shown(fixture.Filter.Require<GameObject>("sets"),"Sets");
                        Assert.That(fixture.Filter.Require<GameObject>("sets").activeInHierarchy,Is.True);Record("Sets");
                        var speed=fixture.Filter.Require<GameButton>("set.speed");
                        Assert.That(CanInvoke(speed),Is.True);speed.onClick.Invoke();
                        Assert.That(fixture.Controls.SelectedSets.Contains("speed"),Is.True);
                        yield return null;Canvas.ForceUpdateCanvases();Record("SetSelected");
                    }
                    else skipped.Add("Sets: real chooseSet trigger inactive/disabled; hidden list not prewarmed");
                    var compact=fixture.Filter.Require<GameButton>("compact");
                    if(CanInvoke(compact))
                    {
                        bool prior=fixture.Controls.Compact;compact.onClick.Invoke();
                        Assert.That(fixture.Controls.Compact,Is.EqualTo(!prior));
                        yield return null;Canvas.ForceUpdateCanvases();Record("Compact");
                        compact.onClick.Invoke();Assert.That(fixture.Controls.Compact,Is.EqualTo(prior));
                    }
                    else skipped.Add("Compact: real trigger inactive/disabled");

                    var ability=fixture.Filter.Require<GameObject>("abilityList");
                    var showAbility=fixture.Filter.Require<GameButton>("showAbility");
                    bool inline=!showAbility.gameObject.activeSelf&&ability.activeSelf;
                    if(!inline)
                    {
                        Assert.That(CanInvoke(showAbility),Is.True);
                        showAbility.onClick.Invoke();yield return null;Canvas.ForceUpdateCanvases();
                    }
                    Assert.That(ability.activeInHierarchy,Is.True);
                    if(phase=="After")yield return Shown(ability,inline?"InlineAbility":"Ability");
                    Record(inline?"InlineAbility":"Ability");
                    string sort=kind=="Draft"?"attack":"power";
                    var chosen=fixture.Filter.Require<GameButton>("sort_"+sort);
                    Assert.That(CanInvoke(chosen),Is.True);chosen.onClick.Invoke();
                    Assert.That(fixture.Controls.Sort,Is.EqualTo(sort));
                    yield return null;Canvas.ForceUpdateCanvases();Record("AbilitySelected");
                    fixture.Controls.Close();
                    double deadline=Time.realtimeSinceStartupAsDouble+2;
                    while(fixture.Filter.gameObject.activeSelf&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
                    Assert.That(fixture.Filter.gameObject.activeSelf,Is.False,"Actual scope close must complete before reopening.");
                    Record("Closed");
                    fixture.Toggle.onClick.Invoke();yield return null;Canvas.ForceUpdateCanvases();
                    Assert.That(fixture.Filter.gameObject.activeInHierarchy,Is.True);
                    Assert.That(fixture.Controls.Sort,Is.EqualTo(sort));Record("Reopened");

                    var activeIds=new HashSet<string>();var graphicIds=new HashSet<string>();
                    foreach(var state in states)
                        foreach(var row in state["rows"])
                        {
                            if((bool)row["activeInHierarchy"]&&(float)row["canvasAlpha"]>0)activeIds.Add((string)row["id"]);
                            if((bool)row["graphicEligible"])graphicIds.Add((string)row["id"]);
                        }
                    owner["neverNaturallyActiveIds"]=new JArray(Ids.Except(activeIds).OrderBy(id=>id,StringComparer.Ordinal));
                    owner["neverGraphicEligibleIds"]=new JArray(Ids.Where(id=>rects[id].GetComponent<Graphic>()).Except(graphicIds).OrderBy(id=>id,StringComparer.Ordinal));
                    string ownerPath=Path.Combine(run,kind+size.x+"x"+size.y+".json");Save(ownerPath,owner);
                    owners.Add(new JObject{["kind"]=kind,["width"]=size.x,["height"]=size.y,["file"]=ownerPath,["sha256"]=Hash(ownerPath),
                        ["states"]=states.Count,["rows"]=states.Count*106,["neverNaturallyActiveIds"]=owner["neverNaturallyActiveIds"].DeepClone(),
                        ["neverGraphicEligibleIds"]=owner["neverGraphicEligibleIds"].DeepClone()});
                    Save(manifest,proof);

                    IEnumerator Shown(GameObject popup,string state)
                    {
                        double start=Time.realtimeSinceStartupAsDouble;
                        while(popup.activeInHierarchy&&Alpha(popup.transform)<=.1f&&Time.realtimeSinceStartupAsDouble-start<2)yield return null;
                        Assert.That(popup.activeInHierarchy&&Alpha(popup.transform)>.1f,Is.True,"Actual popup did not naturally fade in: "+kind+"/"+state);
                        Canvas.ForceUpdateCanvases();
                        visibilityWaits.Add(new JObject{["state"]=state,["canvasAlpha"]=Alpha(popup.transform),["waitedSeconds"]=Time.realtimeSinceStartupAsDouble-start,
                            ["method"]="Real callback and normal WindowFade only; never set alpha/activation directly or prewarm."});
                    }

                    void Record(string state)
                    {
                        var root=(RectTransform)fixture.Filter.transform;var parent=(RectTransform)root.parent;
                        states.Add(new JObject{
                            ["state"]=state,["sort"]=fixture.Controls.Sort,["ascending"]=fixture.Controls.Ascending,
                            ["compact"]=fixture.Controls.Compact,["root"]=Measure(root,root,canvas),["parent"]=Measure(parent,root,canvas),
                            ["rows"]=new JArray(Ids.OrderBy(id=>id,StringComparer.Ordinal).Select(id=>{
                                var row=Measure(rects[id],root,canvas);row["id"]=id;return row;
                            }))
                        });
                    }
                }
            }
            Assert.That(owners.Count,Is.EqualTo(24));
            if(phase=="Before")Assert.That(Hash(Source),Is.EqualTo(SourceSha));Assert.That(Hash(Source+".meta"),Is.EqualTo(MetaSha));
            proof["complete"]=true;Save(manifest,proof);
            if(phase=="After")
            {
                CompareGeometry(folder,proof);
                StaticBatch39UsesCenteredSemanticSlotsInAllSavedProfiles();
            }
            File.WriteAllText(Path.Combine(folder,phase=="Before"?"Latest.json":"AfterLatest.json"),new JObject{["phase"]=phase,["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString(Formatting.Indented));
            TestContext.WriteLine("Actual106 source IDs x24 owners recorded. Natural inactive/disabled coverage gaps remain listed: "+manifest);
        }

        static void CompareGeometry(string folder,JObject after)
        {
            string beforePath=Path.Combine(folder,BeforeRun,"Before.json");
            Assert.That(Hash(beforePath),Is.EqualTo(BeforeSha),"Never regenerate the actual Before.");
            var before=JObject.Parse(File.ReadAllText(beforePath));
            Assert.That((bool)before["complete"],Is.True);
            double maximum=0;
            foreach(var owner in after["owners"])
            {
                var prior=before["owners"].Single(o=>(string)o["kind"]==(string)owner["kind"]&&(int)o["width"]==(int)owner["width"]&&(int)o["height"]==(int)owner["height"]);
                Assert.That(Hash((string)prior["file"]),Is.EqualTo((string)prior["sha256"]));
                var old=JObject.Parse(File.ReadAllText((string)prior["file"]));
                var current=JObject.Parse(File.ReadAllText((string)owner["file"]));
                Assert.That(current["states"].Select(s=>(string)s["state"]),Is.EqualTo(old["states"].Select(s=>(string)s["state"])));
                foreach(var state in current["states"])
                {
                    var previous=old["states"].Single(s=>(string)s["state"]==(string)state["state"]);
                    Near(state["root"],previous["root"]);Near(state["parent"],previous["parent"]);
                    Assert.That(((JArray)state["rows"]).Count,Is.EqualTo(106));
                    foreach(var row in state["rows"])
                    {
                        string id=(string)row["id"];
                        if(id=="8593203660524678055")continue; // Actual text-following writer, never a static slot.
                        Near(row,previous["rows"].Single(r=>(string)r["id"]==id));
                    }
                }
            }
            TestContext.WriteLine("All105 static roles plus root/parent: maximum geometry axis delta="+maximum.ToString("R",CultureInfo.InvariantCulture));
            Assert.That(maximum,Is.LessThanOrEqualTo(.003),"All24 owners, every original state, source39 and untouched66 static roles.");
            void Near(JToken current,JToken old)
            {
                double[] Numbers(JToken token)=>token is JContainer container
                    ?container.DescendantsAndSelf().OfType<JValue>().Where(x=>x.Type!=JTokenType.Null).Select(x=>Convert.ToDouble(x.Value,CultureInfo.InvariantCulture)).ToArray()
                    :Array.Empty<double>();
                foreach(string field in new[]{"parentSize","size","parentLocalPivot","corners","pivot","localScale"})
                {
                    var a=Numbers(current[field]);var b=Numbers(old[field]);
                    Assert.That(a.Length,Is.EqualTo(b.Length),field);
                    for(int i=0;i<a.Length;i++)maximum=Math.Max(maximum,Math.Abs(a[i]-b[i]));
                }
                // Alpha/CanvasRenderer eligibility remain observations: one-frame fades do
                // not provide deterministic pixel visibility and are not geometry proof.
            }
        }

        static Dictionary<string,RectTransform> Resolve(Transform root)
        {
            var result=new Dictionary<string,RectTransform>();
            foreach(var rect in root.GetComponentsInChildren<RectTransform>(true))
            {
                var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
                if(!original)original=rect;
                if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long local)||guid!=SourceGuid)continue;
                string id=local.ToString(CultureInfo.InvariantCulture);
                if(Ids.Contains(id))result.Add(id,rect);
            }
            return result;
        }
        static (Dictionary<string,RectTransform> Rects,JObject Proof) ResolveClone(string kind,ExistingFixture fixture,GameObject source)
        {
            // Object.Instantiate is the real fixture's runtime factory. Its disconnected clone
            // need not retain Editor prefab associations. Prove IDs on the saved Host instead.
            const BindingFlags statics=BindingFlags.Static|BindingFlags.NonPublic;
            string hostPath=(string)typeof(FilterSortLife).GetMethod("HostPath",statics).Invoke(null,new object[]{kind});
            var savedHost=AssetDatabase.LoadAssetAtPath<GameObject>(hostPath);
            var cloneHost=(GameObject)fixture.Field("Host");
            BindingMap Filter(GameObject host)
            {
                object toolbar=typeof(FilterSortLife).GetMethod("Map",statics).Invoke(null,new object[]{host,kind});
                return (BindingMap)toolbar.GetType().GetField("Filter",Members).GetValue(toolbar);
            }
            var saved=Filter(savedHost);var clone=Filter(cloneHost);
            Assert.That(clone,Is.SameAs(fixture.Filter),"Exact unchanged owner BindingMap route must select this clone.");
            var origin=PrefabUtility.GetCorrespondingObjectFromOriginalSource(saved.gameObject);
            Assert.That(kind=="Source"?saved.gameObject==source:origin==source,Is.True,"Saved owner must reference the genuine source prefab GUID.");
            Assert.That(AssetDatabase.AssetPathToGUID(Source),Is.EqualTo(SourceGuid));
            var savedRects=Resolve(saved.transform);
            Assert.That(savedRects.Keys.OrderBy(id=>id,StringComparer.Ordinal),Is.EqualTo(Ids.OrderBy(id=>id,StringComparer.Ordinal)));

            void SameNode(Transform expected,Transform actual,bool hostRoot=false)
            {
                Assert.That(actual.name,Is.EqualTo(expected.name+(hostRoot?"(Clone)":"")),"Saved sibling address/name changed: "+expected.name);
                string[] Types(Transform node)=>node.GetComponents<Component>().Where(c=>!(c is CanvasGroup)).Select(c=>c?c.GetType().AssemblyQualifiedName:"MissingScript").ToArray();
                Assert.That(Types(actual),Is.EqualTo(Types(expected)),"Saved components changed: "+expected.name);
                // WindowFade alone may add a CanvasGroup; do not loosen any saved component.
                Assert.That(actual.GetComponents<CanvasGroup>().Length,Is.GreaterThanOrEqualTo(expected.GetComponents<CanvasGroup>().Length));
            }
            // The exact existing Map route anchors the subtree, even if the owner legitimately
            // brings a popup to the last sibling. Parent names/types still have to match in order.
            Transform a=saved.transform,b=clone.transform;
            while(a!=savedHost.transform)
            {
                Assert.That(a&&b&&b!=cloneHost.transform,Is.True,"Filter parent chain changed.");
                SameNode(a,b);a=a.parent;b=b.parent;
            }
            Assert.That(b,Is.SameAs(cloneHost.transform));SameNode(a,b,true);

            var mapped=new Dictionary<Transform,Transform>{{saved.transform,clone.transform}};
            Transform At(Transform node)
            {
                if(mapped.TryGetValue(node,out var result))return result;
                Assert.That(node.IsChildOf(saved.transform),Is.True,"A binding escaped the saved filter subtree.");
                var parent=At(node.parent);int index=node.GetSiblingIndex();
                Assert.That(index,Is.LessThan(parent.childCount),"Missing exact sibling address: "+NodePath(node,saved.transform));
                result=parent.GetChild(index);SameNode(node,result);mapped.Add(node,result);return result;
            }
            var result=new Dictionary<string,RectTransform>();var addresses=new JArray();
            foreach(var pair in savedRects.OrderBy(p=>p.Key,StringComparer.Ordinal))
            {
                var rect=At(pair.Value) as RectTransform;Assert.That(rect,Is.Not.Null,pair.Key);
                result.Add(pair.Key,rect);
                addresses.Add(new JObject{["id"]=pair.Key,["savedSiblingPath"]=NodePath(pair.Value,saved.transform),["cloneSiblingPath"]=NodePath(rect,clone.transform)});
            }
            int maps=0,references=0;
            foreach(var sourceMap in saved.GetComponentsInChildren<BindingMap>(true))
            {
                var actualMap=At(sourceMap.transform).GetComponent<BindingMap>();
                sourceMap.Validate();actualMap.Validate();maps++;
                var expectedEntries=new SerializedObject(sourceMap).FindProperty("entries");
                var actualEntries=new SerializedObject(actualMap).FindProperty("entries");
                Assert.That(actualEntries.arraySize,Is.EqualTo(expectedEntries.arraySize),"Complete BindingMap key set: "+sourceMap.name);
                for(int index=0;index<expectedEntries.arraySize;index++)
                {
                    var expectedEntry=expectedEntries.GetArrayElementAtIndex(index);var actualEntry=actualEntries.GetArrayElementAtIndex(index);
                    string key=expectedEntry.FindPropertyRelative("key").stringValue;
                    Assert.That(actualEntry.FindPropertyRelative("key").stringValue,Is.EqualTo(key),sourceMap.name);
                    Object expected=expectedEntry.FindPropertyRelative("component").objectReferenceValue;
                    Object target;
                    if(expected is GameObject go)target=At(go.transform).gameObject;
                    else
                    {
                        var component=(Component)expected;var peers=component.GetComponents(component.GetType());
                        int ordinal=Array.IndexOf(peers,component);Assert.That(ordinal,Is.GreaterThanOrEqualTo(0));
                        target=At(component.transform).GetComponents(component.GetType())[ordinal];
                    }
                    Assert.That(actualEntry.FindPropertyRelative("component").objectReferenceValue==target,Is.True,"Exact BindingMap reference: "+sourceMap.name+"/"+key);
                    references++;
                }
            }
            return(result,new JObject{
                ["method"]="Persistent exact Host/Map source GUID+106 source IDs; clone resolved only by saved filter-relative sibling indices, with names, parent chain, saved component types and every BindingMap key/component reference verified. No leaf-name lookup or runtime GUID assumption.",
                ["host"]=hostPath,["hostSha256"]=Hash(hostPath),["hostMetaSha256"]=Hash(hostPath+".meta"),["sourceGuid"]=SourceGuid,
                ["savedFilterPath"]=NodePath(saved.transform,savedHost.transform),["cloneFilterPath"]=NodePath(clone.transform,cloneHost.transform),
                ["bindingMapsVerified"]=maps,["bindingReferencesVerified"]=references,["targets"]=addresses
            });
        }
        static JObject Measure(RectTransform rect,Transform coordinate,AnchorRenderScope canvas)
        {
            var parent=rect.parent as RectTransform;var graphic=rect.GetComponent<Graphic>();
            float alpha=Alpha(rect);
            bool eligible=graphic&&graphic.enabled&&rect.gameObject.activeInHierarchy&&!graphic.canvasRenderer.cull&&alpha>0;
            if(parent&&rect.gameObject.activeInHierarchy&&alpha>0)
                Assert.That(parent.rect.width>0&&parent.rect.height>0,Is.True,"Naturally active Rect has an unresolved parent: "+rect.name);
            return new JObject{
                ["path"]=NodePath(rect,coordinate),["parentSize"]=parent?V(parent.rect.size):null,["size"]=V(rect.rect.size),
                ["pivot"]=V(rect.pivot),["localScale"]=new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),
                ["parentLocalPivot"]=parent?V((Vector2)parent.InverseTransformPoint(rect.position)):null,
                ["corners"]=new JArray(canvas.Corners(rect).Select(point=>(JToken)V(point))),
                ["anchorMin"]=V(rect.anchorMin),["anchorMax"]=V(rect.anchorMax),
                ["activeSelf"]=rect.gameObject.activeSelf,["activeInHierarchy"]=rect.gameObject.activeInHierarchy,
                ["graphicEnabled"]=graphic?(JToken)graphic.enabled:null,["graphicCulled"]=graphic?(JToken)graphic.canvasRenderer.cull:null,
                ["canvasAlpha"]=alpha,["graphicEligible"]=eligible
            };
        }
        static float Alpha(Transform node)
        {
            float value=1;
            foreach(var group in node.GetComponentsInParent<CanvasGroup>(true))
            {value*=group.alpha;if(group.ignoreParentGroups)break;}
            return value;
        }
        static string NodePath(Transform node,Transform root)
        {
            if(node==root)return ".";
            var names=new Stack<string>();
            for(var cursor=node;cursor&&cursor!=root;cursor=cursor.parent)
                names.Push(cursor.name+"["+cursor.GetSiblingIndex()+"]");
            return string.Join("/",names);
        }
        static bool CanInvoke(GameButton button)=>button.gameObject.activeInHierarchy&&button.interactable;
        static JArray V(Vector2 value)=>new JArray(value.x,value.y);
        static void Save(string path,JObject value)=>File.WriteAllText(path,value.ToString(Formatting.None));
        static string Hash(string path)
        {using var hash=SHA256.Create();return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-",string.Empty).ToLowerInvariant();}

        // Reuse initialization/fake services exactly; do not fork a simplified owner/BindingMap fixture.
        sealed class ExistingFixture:IDisposable
        {
            readonly object fixture;
            readonly Type type=typeof(FilterSortLife).GetNestedType("Fixture",BindingFlags.NonPublic);
            internal ExistingFixture(string kind,Transform canvas)
            {
                Assert.That(type,Is.Not.Null);fixture=Activator.CreateInstance(type,Members,null,new object[]{kind,canvas},CultureInfo.InvariantCulture);
                foreach(var button in ((GameObject)Field("Host")).GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                Toggle.FeedbackSound=GameUiFeedback.Sound.Silent;
            }
            internal object Field(string name)=>type.GetField(name,Members).GetValue(fixture);
            internal BindingMap Filter=>(BindingMap)type.GetProperty("Filter",Members).GetValue(fixture);
            internal RosterFilterControls Controls=>(RosterFilterControls)Field("Controls");
            internal GameButton Toggle
            {get{object toolbar=Field("Toolbar");return (GameButton)toolbar.GetType().GetField("Toggle",Members).GetValue(toolbar);}}
            internal IEnumerator Open()=>(IEnumerator)type.GetMethod("Open",Members).Invoke(fixture,null);
            public void Dispose()=>((IDisposable)fixture).Dispose();
        }
        sealed class Events:IDisposable
        {
            readonly GameObject root;
            internal Events(){if(!EventSystem.current)root=new GameObject("FilterProbeEvents",typeof(EventSystem),typeof(StandaloneInputModule));}
            public void Dispose(){if(root)Object.DestroyImmediate(root);}
        }
    }
}
#endif
