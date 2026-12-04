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
using AstralOath.Client.Home;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class RosterStarProbe
    {
        const string Helper="Assets/Game/Modules/Home/Scripts/CenteredRarityStars.cs";
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Card="Assets/Game/Modules/Home/Res/Prefab/ArtifactInventoryCard.prefab";
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const BindingFlags Statics=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly string[] SlotIds={"1025737182862805809","428770177730379240","343486470966119159","7172868159344239753","3292014967825603475"};
        static readonly Vector2Int[] Sizes={new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1080)};

        [UnityTest,Timeout(180000)]
        public IEnumerator ActualSharedStarConstructorsAndShowThreeFiveKeepGeometryAndFollowPortrait()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_ROSTER_STAR_QA");Assert.That(string.IsNullOrWhiteSpace(folder),Is.False);
            string phase=Environment.GetEnvironmentVariable("ASTRAL_ROSTER_STAR_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);
            if(phase=="Before")Assert.That(Hash(Helper),Is.EqualTo("306a1c1f0b1d409f3e48a8d02d9264e04b7aa889d057e6307896b74b79930208"),"Capture the genuine unchanged helper before anchor-independent implementation.");
            string run=Path.Combine(folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+System.Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);
            var owners=new JArray();var hashes=new[]{Helper,Helper+".meta",Hero,Hero+".meta",Card,Card+".meta"}.ToDictionary(p=>p,Hash);
            var result=new JObject{["phase"]=phase,["complete"]=false,["owners"]=owners,["hashes"]=JObject.FromObject(hashes),
                ["fixtureCards"]=new JArray(),
                ["method"]="Reuse unchanged ArtifactUpProbe.Fixture: real HeroInventoryBinder.OpenAsync(false), complete memory heroes/artifacts and NoRequest; actual artifact card and HeroRow constructors. Existing helper objects, exact original Image arrays and real Show3/5. Natural artifact/hero bag cards are recorded separately from isolated direct-count helper states. WornRosterSlot switches only existing page visibility and actual FitInventoryLayout(true), with no native portrait Binder/GPU; this is a layout/helper seam, not natural equipped-roster acceptance. OffsetPortrait is a marked direct Rect seam after real layout. No API writes/network/PNG/audio/animation/prewarm.",
                ["slotIds"]=new JArray(SlotIds)};
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(Hero).GetComponent<BindingMap>();
            for(int i=0;i<5;i++){var rect=asset.Require<Image>("artifactSlotStar"+i).rectTransform;Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(rect,out string guid,out long id),Is.True);Assert.That(guid,Is.EqualTo("5df659e978850ac4abd5aaa2b21c121a"));Assert.That(id.ToString(CultureInfo.InvariantCulture),Is.EqualTo(SlotIds[i]));}
            string file=Path.Combine(run,phase+".json");Save(file,result);bool canonical=true;double maximumCenterError=0;
            foreach(var size in Sizes)
            {
                using var canvas=new AnchorRenderScope(size);canvas.Camera.enabled=false;
                var type=typeof(ArtifactUpProbe).GetNestedType("Fixture",BindingFlags.NonPublic);var fixture=Activator.CreateInstance(type,true);
                try
                {
                    var opening=(System.Threading.Tasks.Task)type.GetMethod("Open",Hidden).Invoke(fixture,new object[]{canvas.Root.transform});while(!opening.IsCompleted)yield return null;opening.GetAwaiter().GetResult();
                    var root=(GameObject)type.GetProperty("Root",Hidden).GetValue(fixture);var map=root.GetComponent<BindingMap>();canvas.Layer();
                    foreach(var button in root.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                    yield return Settle();
                    var artifacts=Field(fixture,"artifacts");var binder=Field(fixture,"binder");
                    var actualCards=((IEnumerable)Field(artifacts,"cards")).Cast<object>().ToArray();
                    ArtifactInventoryItem Item(object value)=>(ArtifactInventoryItem)value.GetType().GetProperty("Item",Hidden).GetValue(value);
                    RectTransform CardRoot(object value)=>(RectTransform)value.GetType().GetProperty("Root",Hidden).GetValue(value);
                    var artifactScroll=map.Require<ScrollRect>("artifactItems");
                    ((JArray)result["fixtureCards"]).Add(new JObject{["width"]=size.x,["height"]=size.y,["scrollNormalized"]=new JArray(artifactScroll.normalizedPosition.x,artifactScroll.normalizedPosition.y),
                        ["contentPosition"]=new JArray(artifactScroll.content.anchoredPosition.x,artifactScroll.content.anchoredPosition.y),
                        ["rows"]=new JArray(actualCards.Select(c=>new JObject{["itemId"]=Item(c)?.instanceId,["templateId"]=Item(c)?.templateId,["active"]=CardRoot(c).gameObject.activeInHierarchy,["name"]=CardRoot(c).name}))});Save(file,result);
                    var targetCards=actualCards.Where(c=>Item(c)?.instanceId=="Target"&&CardRoot(c).gameObject.activeInHierarchy).ToArray();
                    Assert.That(targetCards.Length,Is.EqualTo(1),"Real Target must be uniquely present in the actual virtual pool after fixture scroll; see fixtureCards in "+file);
                    var threeCards=actualCards.Where(c=>Item(c)!=null&&Item(c).instanceId.StartsWith("Spare",StringComparison.Ordinal)&&CardRoot(c).gameObject.activeInHierarchy).ToArray();
                    Assert.That(threeCards.Length,Is.GreaterThan(0),"Real three-star pool context must remain present; no invented replacement card.");
                    var samples=new[]{targetCards[0],threeCards[0]};
                    foreach(var card in samples)
                    {
                        var cardMap=CardRoot(card).GetComponent<BindingMap>();
                        Exercise(Item(card).instanceId=="Target"?"ArtifactCardFive":"ArtifactCardThree",Field(card,"rarity"),cardMap.Require<Image>("artifactCardPortrait").rectTransform,
                            new[]{cardMap.Require<GameText>("artifactCardName"),cardMap.Require<GameText>("artifactCardLimit")},true);
                    }
                    yield return Clickable(map.Require<GameButton>("tabHeroes"));Click(map,"tabHeroes");yield return Settle();
                    var heroCard=((IEnumerable)Field(binder,"bagCards")).Cast<object>().Single(c=>((HeroInventoryItem)c.GetType().GetProperty("Item",Hidden).GetValue(c)).instanceId=="Hero");
                    var heroRoot=(RectTransform)Field(heroCard,"Root");var heroMap=heroRoot.GetComponent<BindingMap>();
                    Exercise("HeroBagPortrait",Field(heroCard,"bagPortraitStars"),heroMap.Require<Image>("portrait").rectTransform,new[]{heroMap.Require<GameText>("name")},true);
                    Exercise("HeroBagArtifact",Field(heroCard,"artifactStars"),null,new[]{heroMap.Require<GameText>("name")},true);
                    // Original prefab, actual View fitter, and existing layout nodes only.
                    // No invented slot parent size and no equipped/page-rendering claim.
                    map.Require<GameObject>("bag").SetActive(false);map.Require<GameObject>("roster").SetActive(true);
                    var view=(HeroInventory)Field(fixture,"view");typeof(HeroInventory).GetMethod("FitInventoryLayout",Hidden).Invoke(view,new object[]{true});yield return Settle();
                    Exercise("WornRosterSlot",Field(artifacts,"slotStars"),null,new[]{map.Require<GameText>("detailName")},false);
                    Assert.That((int)Field(fixture,"Requests"),Is.Zero);

                    void Exercise(string kind,object helper,RectTransform portrait,GameText[] labels,bool natural)
                    {
                        var stars=(Image[])Field(helper,"stars");Assert.That(stars.Length,Is.EqualTo(kind=="HeroBagPortrait"?6:5));
                        var parent=stars[0].rectTransform.parent as RectTransform;Assert.That(parent,Is.Not.Null);Assert.That(parent.rect.width>0&&parent.rect.height>0,Is.True,"Actual caller layout must have positive star parent: "+kind);
                        Assert.That(stars.All(s=>s.rectTransform.parent==parent),Is.True);
                        var states=new JArray();var owner=new JObject{["kind"]=kind,["width"]=size.x,["height"]=size.y,["naturalCardContext"]=natural,["states"]=states,["helperType"]=helper.GetType().AssemblyQualifiedName};
                        Assert.That(((RectTransform)canvas.Root.transform).rect.width>0&&((RectTransform)canvas.Root.transform).rect.height>0,Is.True,"Actual Canvas owner must be resolved.");
                        if(kind=="WornRosterSlot"&&parent.parent is RectTransform marker&&marker.rect.width==0)
                        {
                            var element=marker.GetComponent<LayoutElement>();var row=marker.parent.GetComponent<HorizontalLayoutGroup>();
                            Assert.That(element,Is.Not.Null);Assert.That(element.preferredWidth,Is.Zero);Assert.That(element.flexibleWidth,Is.Zero);
                            Assert.That(row&&row.enabled&&row.childControlWidth&&row.childControlHeight,Is.True,"Use the actual original zero-width equipment column owner.");
                            Assert.That(marker.rect.height,Is.GreaterThan(0),"Actual column height must be resolved by its real HLayout.");
                            owner["zeroWidthLayoutMarker"]=new JObject{["name"]=marker.name,["size"]=new JArray(marker.rect.width,marker.rect.height),["preferredWidth"]=element.preferredWidth,["flexibleWidth"]=element.flexibleWidth,["owner"]=row.GetType().FullName,["method"]="Actual existing native zero-width column marker; star parent itself is positive. No substitute parent or forced size."};
                        }
                        var snapshots=stars.Select(s=>new Snapshot(s)).ToArray();var portraitPosition=portrait?portrait.anchoredPosition:Vector2.zero;
                        try
                        {
                            Record(natural?"Natural":"LayoutDefault",stars.Count(s=>s.enabled));
                            foreach(int count in new[]{3,5}){Show(helper,count);Assert.That(stars.Count(s=>s.enabled),Is.EqualTo(count));Record("Show"+count,count);}
                            if(portrait)
                            {
                                portrait.anchoredPosition=portraitPosition+new Vector2(23,-17);Show(helper,3);Record("OffsetPortrait",3);
                            }
                        }
                        finally{if(portrait)portrait.anchoredPosition=portraitPosition;foreach(var snapshot in snapshots)snapshot.Restore();}
                        owners.Add(owner);Save(file,result);
                        void Record(string state,int count)
                        {
                            JObject Measure(RectTransform rect)
                            {
                                // The positive star-parent check is above. Its own parent may
                                // legitimately be the native zero-width equipment column marker.
                                var p=rect.parent as RectTransform;var g=rect.GetComponent<Graphic>();
                                float alpha=(float)typeof(FilterPanelProbe).GetMethod("Alpha",Statics).Invoke(null,new object[]{rect});
                                JArray V(Vector2 v)=>new JArray(v.x,v.y);
                                return new JObject{["path"]=(string)typeof(FilterPanelProbe).GetMethod("NodePath",Statics).Invoke(null,new object[]{rect,root.transform}),
                                    ["parentSize"]=p?V(p.rect.size):null,["size"]=V(rect.rect.size),["pivot"]=V(rect.pivot),["localScale"]=new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),
                                    ["parentLocalPivot"]=p?V((Vector2)p.InverseTransformPoint(rect.position)):null,["corners"]=new JArray(canvas.Corners(rect).Select(v=>(JToken)V(v))),
                                    ["anchorMin"]=V(rect.anchorMin),["anchorMax"]=V(rect.anchorMax),["activeSelf"]=rect.gameObject.activeSelf,["activeInHierarchy"]=rect.gameObject.activeInHierarchy,
                                    ["graphicEnabled"]=g?(JToken)g.enabled:null,["graphicCulled"]=g?(JToken)g.canvasRenderer.cull:null,["canvasAlpha"]=alpha,["graphicEligible"]=g&&g.enabled&&rect.gameObject.activeInHierarchy&&!g.canvasRenderer.cull&&alpha>0};
                            }
                            float desired=portrait?parent.InverseTransformPoint(portrait.TransformPoint(portrait.rect.center)).x:parent.rect.center.x;
                            var visible=stars.Where(s=>s.enabled).ToArray();float actual=visible.Length==0?desired:(parent.InverseTransformPoint(visible[0].rectTransform.TransformPoint(visible[0].rectTransform.rect.center)).x+parent.InverseTransformPoint(visible[visible.Length-1].rectTransform.TransformPoint(visible[visible.Length-1].rectTransform.rect.center)).x)*.5f;
                            double error=Math.Abs(actual-desired);maximumCenterError=Math.Max(maximumCenterError,error);
                            if(state!="Natural")canonical&=stars.Take(count).All(s=>s.rectTransform.anchorMin.x==.5f&&s.rectTransform.anchorMax.x==.5f);
                            states.Add(new JObject{["state"]=state,["isolatedHelperState"]=state!="Natural",["count"]=count,["parent"]=Measure(parent),["portrait"]=portrait?Measure(portrait):null,["desiredCenterX"]=desired,["actualCenterX"]=actual,["centerError"]=error,
                                ["stars"]=new JArray(stars.Select((s,i)=>new JObject{["index"]=i,["enabled"]=s.enabled,["spriteGuid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(s.sprite)),["rect"]=Measure(s.rectTransform)})),
                                ["texts"]=new JArray(labels.Select(MeasureText))});
                            JObject MeasureText(GameText label)
                            {
                                var geometry=Measure(label.rectTransform);var glyphs=new JArray();
                                bool eligible=(bool)geometry["graphicEligible"]&&!string.IsNullOrWhiteSpace(label.text);
                                var info=label.textInfo;
                                if(info!=null&&info.characterInfo!=null)
                                {
                                    foreach(var c in info.characterInfo.Take(info.characterCount).Where(c=>c.isVisible))
                                        glyphs.Add(new JArray(new[]{c.vertex_BL.position,c.vertex_TL.position,c.vertex_TR.position,c.vertex_BR.position}.Select(v=>{
                                            Vector2 point=RectTransformUtility.WorldToScreenPoint(canvas.Camera,label.transform.TransformPoint(v));return (JToken)new JArray(point.x,point.y);
                                        })));
                                }
                                return new JObject{["value"]=label.text,["fontGuid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(label.font)),["materialGuid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(label.fontSharedMaterial)),
                                    ["fontSize"]=label.fontSize,["fontSizeMin"]=label.fontSizeMin,["fontSizeMax"]=label.fontSizeMax,["autoSize"]=label.enableAutoSizing,["fontStyle"]=(int)label.fontStyle,["alignment"]=(int)label.alignment,
                                    ["color"]=new JArray(label.color.r,label.color.g,label.color.b,label.color.a),["rect"]=geometry,["glyphEligible"]=eligible,
                                    ["glyphCapture"]=info==null?"Natural textInfo unavailable; geometry-only task":info.characterInfo==null?"Natural glyph storage unavailable; geometry-only task":glyphs.Count==0?"Natural mesh has no visible glyph; not a layout precondition":"Existing natural textInfo only; not glyph acceptance",["glyphs"]=glyphs};
                            }
                        }
                    }
                }
                finally{((IDisposable)fixture).Dispose();}
                yield return null;
            }
            Assert.That(owners.Count,Is.EqualTo(20));foreach(var hash in hashes)Assert.That(Hash(hash.Key),Is.EqualTo(hash.Value),"No asset/helper saves in numerical probe.");
            result["complete"]=true;result["canonicalX"]=canonical;result["maximumCenterError"]=maximumCenterError;Save(file,result);
            File.WriteAllText(Path.Combine(folder,phase+"Latest.json"),new JObject{["manifest"]=file,["sha256"]=Hash(file)}.ToString(Formatting.Indented));
            if(phase=="After")
            {
                string baseline=(string)JObject.Parse(File.ReadAllText(Path.Combine(folder,"BeforeLatest.json")))["manifest"];
                Assert.That(Hash(baseline),Is.EqualTo("901a3dd62660e1e5be3107d64e063c09819abf6044a5ec34c14e99a56e2ba530"),"Keep actual completeRun05 Before immutable.");
                Compare(result,JObject.Parse(File.ReadAllText(baseline)));
            }
            Assert.That(canonical,Is.True,"Complete20 original real-helper owner records saved; replace anchor-span reads/fractional X writer without losing original geometry: "+file);
            Assert.That(maximumCenterError,Is.LessThanOrEqualTo(.003),"Portrait center must use actual TransformPoint into star-parent coordinates, including the marked offset seam.");
        }
        static void Show(object helper,int count)=>helper.GetType().GetMethod("Show",Hidden).Invoke(helper,new object[]{count});
        static object Field(object owner,string key)=>owner.GetType().GetField(key,Hidden).GetValue(owner);
        static void Click(BindingMap map,string key){var b=map.Require<GameButton>(key);Assert.That(b.gameObject.activeInHierarchy&&b.IsInteractable(),Is.True,key);b.FeedbackSound=GameUiFeedback.Sound.Silent;b.onClick.Invoke();}
        static IEnumerator Clickable(GameButton button){double until=Time.realtimeSinceStartupAsDouble+2;while(!(button.gameObject.activeInHierarchy&&button.IsInteractable())&&Time.realtimeSinceStartupAsDouble<until)yield return null;Assert.That(button.gameObject.activeInHierarchy&&button.IsInteractable(),Is.True);}
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static void Compare(JObject a,JObject b)
        {
            Assert.That((bool)b["complete"],Is.True);double maximum=0;
            foreach(var owner in a["owners"])
            {
                var old=b["owners"].Single(o=>(string)o["kind"]==(string)owner["kind"]&&(int)o["width"]==(int)owner["width"]&&(int)o["height"]==(int)owner["height"]);
                foreach(var state in owner["states"].Where(s=>(string)s["state"]!="OffsetPortrait"))
                {
                    var prior=old["states"].Single(s=>(string)s["state"]==(string)state["state"]);Near(state["parent"],prior["parent"]);
                    foreach(var star in state["stars"]){var previous=prior["stars"].Single(s=>(int)s["index"]==(int)star["index"]);Assert.That((bool)star["enabled"],Is.EqualTo((bool)previous["enabled"]));Near(star["rect"],previous["rect"]);}
                    Assert.That(state["texts"].Select(t=>(string)t["value"]),Is.EqualTo(prior["texts"].Select(t=>(string)t["value"])));
                    for(int i=0;i<state["texts"].Count();i++)
                    {
                        var text=state["texts"][i];var previous=prior["texts"][i];Near(text["rect"],previous["rect"]);
                        foreach(string key in new[]{"fontGuid","materialGuid","fontStyle","alignment","autoSize"})Assert.That((string)text[key],Is.EqualTo((string)previous[key]),key);
                        foreach(string key in new[]{"fontSizeMin","fontSizeMax"})Assert.That(text[key].Value<float>(),Is.EqualTo(previous[key].Value<float>()),key);
                        if(!(bool)text["autoSize"])Assert.That(text["fontSize"].Value<float>(),Is.EqualTo(previous["fontSize"].Value<float>()));
                        for(int axis=0;axis<4;axis++)Assert.That(text["color"][axis].Value<float>(),Is.EqualTo(previous["color"][axis].Value<float>()));
                    }
                }
            }
            Assert.That(maximum,Is.LessThanOrEqualTo(.003),"Actual helper normal3/5 star/parent/text-box geometry and style identity must remain. Existing glyph data is observation only. OffsetPortrait intentionally uses the correct live portrait center.");
            void Near(JToken x,JToken y){foreach(string field in new[]{"size","parentSize","parentLocalPivot","corners","pivot","localScale"})Numbers(x[field],y[field]);}
            void Numbers(JToken x,JToken y){double[] Values(JToken t)=>t is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Select(v=>(double)v).ToArray():Array.Empty<double>();var xx=Values(x);var yy=Values(y);Assert.That(xx.Length,Is.EqualTo(yy.Length));for(int i=0;i<xx.Length;i++)maximum=Math.Max(maximum,Math.Abs(xx[i]-yy[i]));}
        }
        sealed class Snapshot
        {
            readonly Image image;readonly Vector2 min,max,position,size;readonly bool enabled;
            internal Snapshot(Image value){image=value;var r=value.rectTransform;min=r.anchorMin;max=r.anchorMax;position=r.anchoredPosition;size=r.sizeDelta;enabled=value.enabled;}
            internal void Restore(){var r=image.rectTransform;r.anchorMin=min;r.anchorMax=max;r.anchoredPosition=position;r.sizeDelta=size;image.enabled=enabled;}
        }
        static string Hash(string file){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(file))).Replace("-",string.Empty).ToLowerInvariant();}
        static void Save(string file,JObject value)=>File.WriteAllText(file,value.ToString(Formatting.None));
    }
}
#endif
