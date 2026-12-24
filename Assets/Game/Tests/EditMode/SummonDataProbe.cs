#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SummonDataProbe
    {
        const string Page="Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab";
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        sealed class Entry{internal string Id,Role,Path;internal RectTransform Source;}
        internal sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";
            public event Action TextChanged{add{}remove{}}public void SelectText(string x){}public void SelectVoice(string x){}
            public string Resolve(string key)=>key=="summon.entry.unknown"?"未知神器":key=="summon.entry.hero"?"英雄":key=="summon.entry.artifact"?"神器":key;
        }
        [Test]
        public void All66SavedTemplateAndWriterAxesAreStandard()
        {
            var scope=JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_SUMMON_DATA_SCOPE")));
            var root=AssetDatabase.LoadAssetAtPath<GameObject>(Page);string guid=AssetDatabase.AssetPathToGUID(Page);
            var rects=root.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());
            foreach(var item in scope["candidates"]){string id=(string)item["id"];Assert.That(rects.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1),id);
                var r=found[0];Assert.That(Axis(r.anchorMin.x,r.anchorMax.x)&&Axis(r.anchorMin.y,r.anchorMax.y),Is.True,id);}
            var wish=root.GetComponent<BindingMap>().Require<GameObject>("wishTemplate");
            Assert.That(wish.GetComponent<BindingMap>().Require<GameText>("name").transform.parent,Is.SameAs(wish.transform),"Fixed-size wish text is outside the image scaling layer.");
        }
        static bool Axis(float a,float b)=>(a==b&&(a==0||a==.5f||a==1))||a==0&&b==1;
        [Test]
        public void MeasureAll66TemplateAndWriterRectsThroughActualPresenters()
        {
            string scopePath=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_DATA_SCOPE"),output=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_DATA_PROBE");
            Assert.That(scopePath,Is.Not.Null.And.Not.Empty);Assert.That(output,Is.Not.Null.And.Not.Empty);Assert.That(Path.IsPathRooted(output),Is.True);
            Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=JObject.Parse(File.ReadAllText(scopePath));Assert.That((string)scope["sourceAsset"],Is.EqualTo(Page));
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var sourceMap=source.GetComponent<BindingMap>();string guid=AssetDatabase.AssetPathToGUID(Page);
            var savedRects=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());var entries=new List<Entry>();
            foreach(var row in scope["candidates"])
            {
                string id=(string)row["id"];Assert.That(savedRects.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1),id);
                entries.Add(new Entry{Id=id,Role=(string)row["role"],Path=(string)row["path"],Source=found[0]});
            }
            Assert.That(entries.Count,Is.EqualTo(66));Assert.That(entries.Select(e=>e.Id).Distinct().Count(),Is.EqualTo(66));
            var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[scopePath]=Hash(scopePath)};
            Assert.That((string)pins[Page+".meta"],Is.EqualTo((string)scope["sourceMetaSHA"]));
            var rows=new JArray();var wishBoundaries=new JArray();var coverage=new HashSet<string>();var sourceRows=new JArray(entries.Select(e=>new JObject{
                ["id"]=e.Id,["role"]=e.Role,["path"]=e.Path,["parent"]=Reference(e.Source.parent),["rect"]=Saved(e.Source),["appearance"]=Appearance(e.Source)}));
            foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
            foreach(int count in new[]{1,10})
            {
                float scale=viewport.y/1080f;var surface=new GameObject("SummonData",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();
                var canvas=surface.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.enabled=false;surface.sizeDelta=new Vector2(viewport.x/scale,1080);
                surface.localScale=new Vector3(scale,scale,1);surface.gameObject.SetActive(false);var binding=new BindingScope(CancellationToken.None);
                var art=ScriptableObject.CreateInstance<HomeHeroArt>();var presentation=ScriptableObject.CreateInstance<global::AstralOath.Client.Summon.SummonPresentation>();var artifacts=ScriptableObject.CreateInstance<ArtifactArtCatalog>();GameObject instance=null;HeroRosterPortrait portrait=null;
                try
                {
                    instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);var map=instance.GetComponent<BindingMap>();
                    foreach(var behaviour in instance.GetComponentsInChildren<Behaviour>(true))
                        if(behaviour is RawImage||behaviour is AudioSource||behaviour is Animator||behaviour is Animation||(behaviour.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)behaviour.enabled=false;
                    foreach(var system in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=system.main;main.playOnAwake=false;}
                    // A cached UI sprite exercises actual sprite-size arithmetic without loading actors/catalogs.
                    var sprite=sourceMap.Require<GameObject>("resultCardTemplate").GetComponent<BindingMap>().Require<Image>("frame_fire").sprite;
                    Assert.That(sprite,Is.Not.Null);art.heroes=new[]{new HomeHeroArt.Hero{id="c1001",name="拉斯",heroClass="knight",elementId="fire",zodiac="libra",element=sprite,cardElement=sprite,role=sprite,zodiacIcon=sprite},
                        new HomeHeroArt.Hero{id="c1002",name="伊赛丽亚测量名字",heroClass="ranger",elementId="light",zodiac="leo",element=sprite,cardElement=sprite,role=sprite,zodiacIcon=sprite}};
                    Set(artifacts,"entries",new Dictionary<string,ArtifactArtCatalog.Entry>(StringComparer.Ordinal));
                    var viewType=Module("SummonWindow");Assert.That(typeof(UIBaseView).IsAssignableFrom(viewType),Is.True);var view=Activator.CreateInstance(viewType);
                    Invoke(typeof(UIBaseView),view,"Attach",instance);Invoke(viewType,view,"BindCardLayout",binding);Invoke(viewType,view,"LayoutConfirmation",count==10,false);
                    var binderType=Module("SummonWindowBinder");var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(binding);var binder=Activator.CreateInstance(binderType,new object[]{view,null,art,imageArt,artifacts,presentation,null,new Labels(),null,null});
                    Set(binder,"images",new HeroArtImages(imageArt,binding));
                    var pages=new[]{"mainPage","resultPanel","revealPanel"}.Select(k=>map.Require<GameObject>(k)).ToArray();
                    var overlays=new[]{"confirmPanel","infoPanel","wishPanel","storagePanel","settingsPanel"}.Select(k=>map.Require<GameObject>(k)).ToArray();
                    var layers=new UIPageLayers(pages,overlays);layers.ShowPage(pages[0]);Set(binder,"layers",layers);Set(binder,"screen",binding);
                    var rewards=new JArray(Enumerable.Range(1,count).Select(i=>Reward(i,i%2==0?"artifact":"hero",i%3+3,count==1?"c1001":"c1002")));
                    var banner=new JObject{["id"]="iseria",["bookmarksPerDraw"]=5,["entries"]=new JArray(
                        new JObject{["kind"]="hero",["templateId"]="c1001",["stars"]=3,["weight"]=500},new JObject{["kind"]="hero",["templateId"]="c1002",["stars"]=5,["weight"]=100},
                        new JObject{["kind"]="artifact",["templateId"]="ProbeArtifact",["stars"]=4,["weight"]=400})};
                    Set(binder,"state",Dto("SummonState",new JObject{["banners"]=new JArray(banner),["wishHeroes"]=new JArray(),["wishArtifacts"]=new JArray()}));
                    Set(binder,"bannerId","iseria");
                    Set(binder,"lastReceipt",Dto("SummonReceipt",new JObject{["bannerId"]="iseria",["payment"]="bookmarks",["count"]=count,["results"]=rewards}));
                    surface.gameObject.SetActive(true);Invoke(binderType,binder,"ShowSummary");Flush();
                    var summary=map.Require<RectTransform>("resultItems");Assert.That(summary.childCount,Is.EqualTo(count));
                    for(int i=0;i<count;i++)
                    {
                        var row=summary.GetChild(i);
                        Assert.That(row.GetComponentsInChildren(Glow,true).Length,Is.EqualTo((int)rewards[i]["stars"]-3),"结果卡动态光效层数");
                        MeasureRole("Summary",sourceMap.Require<GameObject>("resultCardTemplate").transform,row,"Summary"+count+"/"+(i+1));
                    }
                    // Each remaining template is measured only after its real Binder creates/places it.
                    map.Require<GameObject>("wishPanel").SetActive(true);
                    foreach(string list in new[]{"wishItems","wishSelectedHeroes","wishSelectedArtifacts"})
                    {
                        bool chosen=list!="wishItems";Invoke(binderType,binder,"ResizeWishGrid",list,chosen);
                        bool artifact=list=="wishSelectedArtifacts";string id=artifact?"ProbeArtifact":"c1001";
                        var selected=new HashSet<string>(StringComparer.Ordinal);
                        if(count==10||chosen)selected.Add(id);
                        Invoke(binderType,binder,"RenderWishCards",list,artifact?"artifact":"hero",new[]{id},selected,chosen);
                    }
                    Flush();
                    foreach(string list in new[]{"wishItems","wishSelectedHeroes","wishSelectedArtifacts"})
                    {var content=map.Require<RectTransform>(list);Assert.That(content.childCount,Is.EqualTo(1));MeasureRole("WishCard",sourceMap.Require<GameObject>("wishTemplate").transform,content.GetChild(0),"Wish/"+list+"/"+count);
                        var wishMap=content.GetChild(0).GetComponent<BindingMap>();var name=wishMap.Require<GameText>("name");
                        Assert.That(name.transform.parent,Is.SameAs(content.GetChild(0)),"Fixed-size name stays outside native image scaling.");
                        Assert.That(name.fontSize,Is.EqualTo(sourceMap.Require<GameObject>("wishTemplate").GetComponent<BindingMap>().Require<GameText>("name").fontSize));
                        var actualStyle=Appearance(name.rectTransform);bool active=name.gameObject.activeSelf;bool visible=name.isActiveAndEnabled;
                        var actualGlyphs=visible?Glyphs(name.rectTransform,viewport):new JArray();JArray sample;
                        if(visible)sample=actualGlyphs;
                        else
                        {
                            Assert.That(sourceMap.Require<GameObject>("wishTemplate").GetComponent<BindingMap>().Require<GameText>("name").gameObject.activeSelf,Is.False,"Only this authored hidden Name gets a separate controlled clone preview.");
                            Assert.That(name.enabled,Is.True);Assert.That(name.gameObject.activeSelf,Is.False);Assert.That(name.transform.parent.gameObject.activeInHierarchy,Is.True);
                            try{name.gameObject.SetActive(true);Canvas.ForceUpdateCanvases();Assert.That(name.isActiveAndEnabled,Is.True);sample=Glyphs(name.rectTransform,viewport);}
                            finally{name.gameObject.SetActive(active);}
                        }
                        Assert.That(name.gameObject.activeSelf,Is.EqualTo(active));
                        wishBoundaries.Add(new JObject{["context"]="Wish/"+list+"/"+count,["width"]=viewport.x,["height"]=viewport.y,["count"]=count,
                            ["nameRect"]=Measure(name.rectTransform,surface,viewport),["nameStyle"]=actualStyle,["nameGlyphs"]=sample,["actualNameGlyphs"]=actualGlyphs,
                            ["nameVisible"]=visible,["nameEnabled"]=name.enabled,["nameProbeMode"]=visible?"ActualVisibleName":"ControlledClonePreviewOfAuthoredHiddenName",
                            ["nameClip"]=Clips(name.transform,surface,viewport),["ownerClip"]=Clips(content.GetChild(0),surface,viewport)}); }
                    MeasureStatic("StaticWishGrid","Wish/"+count);
                    map.Require<GameObject>("infoPanel").SetActive(true);Invoke(binderType,binder,"ShowRateTab",true);Flush();MeasureStatic("RatesStatic","Rates/"+count);
                    foreach(string key in new[]{"infoHeroColumn","infoArtifactColumn"})
                    {var column=map.Require<RectTransform>(key);Assert.That(column.childCount,Is.GreaterThan(0));for(int i=0;i<column.childCount;i++)MeasureRole("RateRow",sourceMap.Require<GameObject>("infoRowTemplate").transform,column.GetChild(i),key+"/"+count+"/"+i);}
                    Set(binder,"storage",Dto("SummonStorage",new JObject{["capacity"]=50,["items"]=new JArray(Reward(1,"hero",5,"c1001"),Reward(2,"artifact",4,"ProbeArtifact"))}));
                    map.Require<GameObject>("storagePanel").SetActive(true);Invoke(binderType,binder,"RenderStorage");Flush();var storage=map.Require<RectTransform>("storageItems");
                    Assert.That(storage.childCount,Is.EqualTo(2));
                    // 仓库仅布局当前页签，按上方样本的英雄、神器顺序分别切换后再测量。
                    for(int i=0;i<storage.childCount;i++)
                    {
                        Invoke(binderType,binder,"ShowStorage",i==1);Flush();
                        Assert.That(storage.GetChild(i).gameObject.activeInHierarchy,Is.True);
                        MeasureRole("StorageRow",sourceMap.Require<GameObject>("rowTemplate").transform,storage.GetChild(i),"Storage/"+count+"/"+i);
                    }
                    MeasureStatic("CurrencyCaption","Confirmation/"+count);
                    portrait=new HeroRosterPortrait(null,64,animated:false);portrait.Attach(imageArt,binding);Set(binder,"revealPortrait",portrait);
                    map.Require<GameObject>("revealPanel").SetActive(true);Invoke(binderType,binder,"FillReveal",Dto("SummonReward",Reward(1,"hero",5,count==1?"c1001":"c1002")));Flush();
                    MeasureStatic("RevealGrade","Name/"+count);
                    Assert.That(map.Require<RawImage>("revealHero").texture,Is.Null,"The geometry fixture supplies no portrait output surface.");
                    void Flush(){LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();}
                    void MeasureStatic(string role,string context){foreach(var e in entries.Where(e=>e.Role==role)){var r=(RectTransform)At(instance.transform,Address(source.transform,e.Source));Record(e,r,context,(RectTransform)r.parent);}}
                    void MeasureRole(string role,Transform prototype,Transform clone,string context)
                    {
                        Assert.That(clone.GetComponent<BindingMap>(),Is.Not.Null);BindingShape(prototype.GetComponent<BindingMap>(),clone.GetComponent<BindingMap>());
                        foreach(var e in entries.Where(e=>e.Role==role)){Assert.That(e.Source==prototype||e.Source.IsChildOf(prototype),Is.True,e.Id);Record(e,(RectTransform)At(clone,Address(prototype,e.Source)),context,(RectTransform)clone);}
                    }
                    void Record(Entry e,RectTransform rect,string context,RectTransform owner)
                    {
                        var parent=(RectTransform)rect.parent;Assert.That(rect.rect.width,Is.GreaterThan(0),e.Id+"/"+context);Assert.That(rect.rect.height,Is.GreaterThan(0),e.Id+"/"+context);
                        Assert.That(parent.rect.width,Is.GreaterThan(0),e.Id);Assert.That(parent.rect.height,Is.GreaterThan(0),e.Id);coverage.Add(e.Id);
                        rows.Add(new JObject{["id"]=e.Id,["role"]=e.Role,["context"]=context,["width"]=viewport.x,["height"]=viewport.y,["count"]=count,
                            ["rect"]=Measure(rect,surface,viewport),["parent"]=Measure(parent,surface,viewport),["owner"]=Measure(owner,surface,viewport),["actualAnchors"]=Saved(rect),["appearance"]=Appearance(rect),["glyphs"]=Glyphs(rect,viewport),
                            ["nativeImageSpace"]=NativeSpace(e,rect,owner),["drawQuad"]=e.Role=="WishCard"&&rect!=owner?DrawQuad(rect.GetComponent<Image>(),viewport):null});
                    }
                }
                finally{portrait?.Dispose();binding.Dispose();if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(art);Object.DestroyImmediate(artifacts);Object.DestroyImmediate(presentation);Object.DestroyImmediate(surface.gameObject);}
            }
            foreach(var pin in pins.Properties())Assert.That(Hash(pin.Name),Is.EqualTo((string)pin.Value),"Read-only source changed.");
            Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"Geometry.json"),new JObject{["status"]="CapturedActualRuntimeTemplatesAndWriters",["sourceHashes"]=pins,["savedSources"]=sourceRows,["rows"]=rows,
                ["wishBoundaries"]=wishBoundaries,["coveredIds"]=new JArray(coverage),["scope"]="Actual ShowSummary executes the source current ordering; actual ResizeWishGrid/RenderWishCards, ShowRateTab, RenderStorage/ShowStorage, LayoutConfirmation and FillReveal. DTO data and locale isolated in memory. Existing UI sprite exercises native sprite dimensions, no character visual claim. Empty artifact index does not load external catalogs. Real portrait wrapper with absent skeleton/page/atlas creates no actor/RT; no OpenAsync/API/network/award/input/audio/render/PNG."}.ToString());
            Assert.That(coverage,Is.EquivalentTo(entries.Select(e=>e.Id)),"Every66 ID must be measured under an actual runtime owner; bare templates do not count.");
            string baseline=Environment.GetEnvironmentVariable("ASTRAL_SUMMON_DATA_BEFORE");
            if(!string.IsNullOrEmpty(baseline))
            {
                var delta=Compare(JObject.Parse(File.ReadAllText(baseline)),JObject.Parse(File.ReadAllText(Path.Combine(output,"Geometry.json"))));
                delta["beforeFileSHA"]=Hash(baseline);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());
            }
        }
        static JObject Compare(JObject before,JObject after)
        {
            float maximum=0;int axes=0,glyphs=0;
            void Exact(JToken a,JToken b,string path)
            {
                Assert.That(a==null,Is.EqualTo(b==null),path);if(a==null)return;
                if(a.Type==JTokenType.Integer||a.Type==JTokenType.Float){Assert.That(b.Type==JTokenType.Integer||b.Type==JTokenType.Float,Is.True,path);Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),path);return;}
                if(a is JObject ao){Assert.That(b,Is.TypeOf<JObject>(),path);Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(ao.Properties().Select(p=>p.Name)),path);foreach(var p in ao.Properties())Exact(p.Value,b[p.Name],path+"/"+p.Name);return;}
                if(a is JArray aa){Assert.That(b,Is.TypeOf<JArray>(),path);Assert.That(b.Count(),Is.EqualTo(aa.Count),path);for(int i=0;i<aa.Count;i++)Exact(aa[i],b[i],path+"/"+i);return;}
                Assert.That(JToken.DeepEquals(a,b),Is.True,path);
            }
            void Vector(JToken a,JToken b,string path)
            {
                Assert.That(a.Count(),Is.EqualTo(b.Count()),path);var d=new Vector3();for(int i=0;i<a.Count();i++){d[i]=b[i].Value<float>()-a[i].Value<float>();axes++;}
                maximum=Mathf.Max(maximum,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),path);
            }
            void Rect(JToken a,JToken b,string path,bool nativeImage=false)
            {if(!nativeImage)Vector(a["size"],b["size"],path+"/size");Exact(a["scale"],b["scale"],path+"/scale");foreach(string key in new[]{"physicalCanvasCorners","relativeCorners"})for(int i=0;i<4;i++)Vector(a[key][i],b[key][i],path+"/"+key+"/"+i);}
            string Key(JToken r)=>r["id"]+":"+r["role"]+":"+r["context"]+":"+r["width"]+":"+r["height"]+":"+r["count"];
            var prior=((JArray)before["rows"]).ToDictionary(Key);var current=((JArray)after["rows"]).ToDictionary(Key);Assert.That(current.Keys,Is.EquivalentTo(prior.Keys));Assert.That(current.Count,Is.EqualTo(2072));
            foreach(var pair in prior)
            {
                var a=pair.Value;var b=current[pair.Key];bool nativeImage=Wrapped(b);
                if(nativeImage)
                {
                    Assert.That((string)b["role"],Is.EqualTo("WishCard"));Assert.That(b["appearance"]["text"],Is.Null);Assert.That(b["appearance"]["image"],Is.Not.Null);
                    Assert.That((bool?)((JObject)a["nativeImageSpace"])["wrapped"],Is.False,"Baseline must be original native Wish image space.");
                    var scale=b["parent"]["scale"];var mapped=new JArray(b["rect"]["size"][0].Value<float>()*scale[0].Value<float>(),b["rect"]["size"][1].Value<float>()*scale[1].Value<float>());
                    Vector(a["rect"]["size"],mapped,pair.Key+"/declared100-image-space-to-original-size");
                    Exact(b["nativeImageSpace"]["logicalParentSize"],new JArray(100,100),pair.Key+"/nativeParent");
                }
                Rect(a["rect"],b["rect"],pair.Key+"/rect",nativeImage);Rect(a["owner"],b["owner"],pair.Key+"/originalOwner");Exact(a["appearance"],b["appearance"],pair.Key+"/appearance");
                Assert.That(b["glyphs"].Count(),Is.EqualTo(a["glyphs"].Count()),pair.Key+"/glyphCount");
                for(int i=0;i<a["glyphs"].Count();i++)
                {
                    var x=a["glyphs"][i];var y=b["glyphs"][i];foreach(string field in new[]{"character","visible","font"})Exact(x[field],y[field],pair.Key+"/glyph/"+field);
                    for(int j=0;j<4;j++)Vector(x["quad"][j],y["quad"][j],pair.Key+"/glyph/"+i+"/"+j);glyphs++;
                }
                if((string)b["role"]=="WishCard"&&b["drawQuad"]!=null&&b["drawQuad"].Type!=JTokenType.Null)
                    {Assert.That(b["drawQuad"].Count(),Is.EqualTo(a["drawQuad"].Count()));for(int i=0;i<a["drawQuad"].Count();i++)Vector(a["drawQuad"][i],b["drawQuad"][i],pair.Key+"/native-image-drawing/"+i);}
                var anchors=b["actualAnchors"];Assert.That(Axis(anchors["min"][0].Value<float>(),anchors["max"][0].Value<float>())&&Axis(anchors["min"][1].Value<float>(),anchors["max"][1].Value<float>()),Is.True,pair.Key+"/actual standard axes");
            }
            Assert.That(current.Values.Count(Wrapped),Is.EqualTo(264),"Only eleven image roles in each of24 Wish owners use the native100 space.");
            var oldWish=((JArray)before["wishBoundaries"]).ToDictionary(r=>r["context"]+":"+r["width"]+":"+r["height"]+":"+r["count"]);
            var newWish=((JArray)after["wishBoundaries"]).ToDictionary(r=>r["context"]+":"+r["width"]+":"+r["height"]+":"+r["count"]);Assert.That(newWish.Keys,Is.EquivalentTo(oldWish.Keys));Assert.That(newWish.Count,Is.EqualTo(24));
            foreach(var pair in oldWish)
            {
                var a=pair.Value;var b=newWish[pair.Key];Rect(a["nameRect"],b["nameRect"],pair.Key+"/fixedName");Exact(a["nameStyle"],b["nameStyle"],pair.Key+"/fixedNameStyle");
                foreach(string field in new[]{"nameVisible","nameEnabled","nameProbeMode"})Exact(a[field],b[field],pair.Key+"/"+field);
                Assert.That(b["actualNameGlyphs"].Count(),Is.EqualTo(a["actualNameGlyphs"].Count()));
                if(!(bool)b["nameVisible"])Assert.That(b["actualNameGlyphs"].Count(),Is.Zero,"An authored hidden label is not counted as visible rendering.");
                Assert.That(b["nameGlyphs"].Count(),Is.EqualTo(a["nameGlyphs"].Count()));Assert.That(b["nameGlyphs"].Count(),Is.GreaterThan(0));
                for(int i=0;i<a["nameGlyphs"].Count();i++){var x=a["nameGlyphs"][i];var y=b["nameGlyphs"][i];foreach(string f in new[]{"character","visible","font"})Exact(x[f],y[f],pair.Key+"/nameGlyph/"+f);for(int j=0;j<4;j++)Vector(x["quad"][j],y["quad"][j],pair.Key+"/nameGlyph/"+i);glyphs++;}
                foreach(string clip in new[]{"nameClip","ownerClip"}){Assert.That(b[clip].Count(),Is.EqualTo(a[clip].Count()));for(int i=0;i<a[clip].Count();i++){var x=a[clip][i];var y=b[clip][i];Exact(x["id"],y["id"],pair.Key+"/clipId");Exact(x["type"],y["type"],pair.Key+"/clipType");Exact(x["enabled"],y["enabled"],pair.Key+"/clipEnabled");Rect(x["rect"],y["rect"],pair.Key+"/clipRect");}}
            }
            var saved=((JArray)before["savedSources"]).ToDictionary(s=>(string)s["id"]);Assert.That(after["savedSources"].Count(),Is.EqualTo(66));
            foreach(var s in after["savedSources"]){var old=saved[(string)s["id"]];Exact(old["appearance"],s["appearance"],"Saved source appearance");Exact(old["rect"]["pivot"],s["rect"]["pivot"],"Saved pivot");Exact(old["rect"]["scale"],s["rect"]["scale"],"Saved scale");}
            foreach(var pin in ((JObject)before["sourceHashes"]).Properties())if(pin.Name!=Page)Exact(pin.Value,after["sourceHashes"][pin.Name],"Unchanged pin");
            return new JObject{["passed"]=true,["rows"]=2072,["glyphCount"]=glyphs,["axes"]=axes,["maximumDistance"]=maximum,["tolerance"]=.003f,
                ["nativeImageRows"]=264,["wishNameBoundaries"]=24,["parentPolicy"]="Compare original runtime row owner, retained as ancestor when image/native-layout wrappers are added; direct-parent logical boxes intentionally change. Original IDs/Map/ancestor relationships are separately restricted by structural raw merge."};
        }
        static bool Wrapped(JToken row)=>row["nativeImageSpace"] is JObject space&&(bool?)space["wrapped"]==true;
        static JObject NativeSpace(Entry e,RectTransform rect,RectTransform owner)
        {
            if(e.Role!="WishCard"||rect==owner)return null;
            Assert.That(rect.GetComponent<Image>(),Is.Not.Null);Assert.That(rect.GetComponent<GameText>(),Is.Null);
            var layout=owner.GetComponent<AuthoredHeightLayout>();if(!layout){Assert.That(rect.parent,Is.SameAs(owner));return new JObject{["wrapped"]=false};}
            var content=(RectTransform)new SerializedObject(layout).FindProperty("content").objectReferenceValue;
            Assert.That(content,Is.Not.Null);Assert.That(content.name,Is.EqualTo("NativeImages"));Assert.That(content.parent,Is.SameAs(owner));Assert.That(rect.parent,Is.SameAs(content));
            Assert.That(content.GetComponents<Component>().Select(c=>c.GetType()),Is.EqualTo(new[]{typeof(RectTransform)}),"The only inserted ancestor has no rendering or clipping component.");
            Assert.That(layout.AuthoredHeight,Is.EqualTo(100));Assert.That(content.rect.size,Is.EqualTo(new Vector2(100,100)));
            Assert.That(content.localScale.x,Is.EqualTo(owner.rect.height/100));Assert.That(content.localScale.y,Is.EqualTo(owner.rect.height/100));
            return new JObject{["wrapped"]=true,["logicalParentSize"]=new JArray(content.rect.width,content.rect.height)};
        }
        static JArray DrawQuad(Image image,Vector2Int viewport)
        {
            Assert.That(image,Is.Not.Null);Assert.That(image.type,Is.EqualTo(Image.Type.Simple));
            if(!image.sprite){Assert.That(image.enabled,Is.False,"The isolated missing artifact sprite draws nothing.");return new JArray();}
            var method=typeof(Image).GetMethod("GetDrawingDimensions",BindingFlags.Instance|BindingFlags.NonPublic);Assert.That(method,Is.Not.Null);
            var v=(Vector4)method.Invoke(image,new object[]{image.preserveAspect});
            return new JArray(new[]{new Vector3(v.x,v.y),new Vector3(v.x,v.w),new Vector3(v.z,v.w),new Vector3(v.z,v.y)}.Select(p=>{var q=image.transform.TransformPoint(p);return new JArray(q.x+viewport.x*.5f,q.y+viewport.y*.5f,q.z);}));
        }
        static JArray Clips(Transform node,Transform surface,Vector2Int viewport)
        {
            var result=new JArray();for(;node&&node!=surface;node=node.parent)foreach(var b in node.GetComponents<Behaviour>().Where(b=>b is Mask||b is RectMask2D))
                result.Add(new JObject{["id"]=Reference(PrefabUtility.GetCorrespondingObjectFromOriginalSource(b)),["type"]=b.GetType().FullName,["enabled"]=b.enabled,["rect"]=Measure((RectTransform)node,surface,viewport)});
            return result;
        }
        static Type Module(string name)=>Type.GetType("AstralOath.Client.Summon."+name+", AstralOath.Client.Summon",true);
        // 按召唤协议创建测试样本。name 是类型短名，data 是字段和值，返回对应的协议对象 object。
        internal static object Dto(string name,JObject data)=>JsonConvert.DeserializeObject(data.ToString(),Module(name));
        static JObject Reward(int position,string kind,int stars,string hero)=>new JObject{["position"]=position,["kind"]=kind,["stars"]=stars,["templateId"]=kind=="hero"?hero:"ProbeArtifact",["instanceId"]="Probe"+position,["isNew"]=position%2==0,["inStorage"]=position%3==0};
        // 为布局测试注入已有私有字段。target 是目标实例，name 是字段名，value 是样本值，返回 void。
        internal static void Set(object target,string name,object value){var field=target.GetType().GetField(name,Hidden);Assert.That(field,Is.Not.Null,name);field.SetValue(target,value);}
        static void Invoke(Type type,object target,string name,params object[] args){var method=type.GetMethod(name,Hidden|BindingFlags.Public);Assert.That(method,Is.Not.Null,name);method.Invoke(target,args);}
        static void BindingShape(BindingMap source,BindingMap clone)
        {
            var field=typeof(BindingMap).GetField("entries",Hidden);var original=(Array)field.GetValue(source);var current=(Array)field.GetValue(clone);Assert.That(current.Length,Is.EqualTo(original.Length));
            for(int i=0;i<original.Length;i++)
            {
                var a=original.GetValue(i);var b=current.GetValue(i);var type=a.GetType();Assert.That(type.GetField("key").GetValue(b),Is.EqualTo(type.GetField("key").GetValue(a)));
                var ao=(Object)type.GetField("component").GetValue(a);var bo=(Object)type.GetField("component").GetValue(b);Assert.That(bo.GetType(),Is.EqualTo(ao.GetType()));
                Transform Tr(Object x)=>x is GameObject go?go.transform:((Component)x).transform;
                Assert.That(Address(clone.transform,Tr(bo)),Is.EqualTo(Address(source.transform,Tr(ao))));
            }
        }
        static JObject Appearance(RectTransform r)
        {
            var value=new JObject{["active"]=r.gameObject.activeSelf};var text=r.GetComponent<GameText>();var image=r.GetComponent<Image>();
            if(text)value["text"]=new JObject{["value"]=text.text,["font"]=Reference(text.font),["material"]=Reference(text.fontSharedMaterial),["size"]=text.fontSize,["style"]=text.fontStyle.ToString(),["alignment"]=text.alignment.ToString()};
            if(image)value["image"]=new JObject{["sprite"]=Reference(image.sprite),["enabled"]=image.enabled,["type"]=image.type.ToString(),["aspect"]=image.preserveAspect};return value;
        }
        static JArray Glyphs(RectTransform rect,Vector2Int viewport)
        {
            var text=rect.GetComponent<GameText>();var result=new JArray();if(!text)return result;
            Assert.That(EditorUtility.IsPersistent(text),Is.False,"Mesh belongs only to runtime clones.");text.ForceMeshUpdate(true,false);Assert.That(text.textInfo,Is.Not.Null);
            if(!string.IsNullOrEmpty(text.text))Assert.That(text.textInfo.characterCount,Is.GreaterThan(0));
            for(int i=0;i<text.textInfo.characterCount;i++)
            {
                var c=text.textInfo.characterInfo[i];var points=new[]{c.vertex_BL.position,c.vertex_TL.position,c.vertex_TR.position,c.vertex_BR.position};
                result.Add(new JObject{["character"]=(int)c.character,["visible"]=c.isVisible,["font"]=Reference(c.fontAsset),["quad"]=new JArray(points.Select(p=>{var q=text.transform.TransformPoint(p);return new JArray(q.x+viewport.x*.5f,q.y+viewport.y*.5f,q.z);}))});
            }
            return result;
        }
        static JObject Saved(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),["size"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z)};
        static JObject Measure(RectTransform r,Transform space,Vector2Int viewport)
        {var corners=new Vector3[4];r.GetWorldCorners(corners);return new JObject{["size"]=new JArray(r.rect.width,r.rect.height),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["physicalCanvasCorners"]=new JArray(corners.Select(p=>new JArray(p.x+viewport.x*.5f,p.y+viewport.y*.5f,p.z))),["relativeCorners"]=new JArray(corners.Select(p=>{var q=space.InverseTransformPoint(p);return new JArray(q.x,q.y,q.z);}))};}
        static string Reference(Object x)=>!x?"null":AssetDatabase.TryGetGUIDAndLocalFileIdentifier(x,out string guid,out long id)?guid+":"+id:x.GetType().Name+":"+x.name;
        static readonly Type Glow=Module("SummonResultGlow");

        // 计算预制层级路径。root 为模板或实例根，node 为待测节点，返回 int[]，仅移除运行时新增的光效兄弟序号。
        static int[] Address(Transform root,Transform node)
        {
            var path=new Stack<int>();
            for(;node!=root;node=node.parent)
            {
                Assert.That(node,Is.Not.Null);
                int index=node.GetSiblingIndex();
                for(int i=index-1;i>=0;i--)if(node.parent.GetChild(i).GetComponent(Glow))--index;
                path.Push(index);
            }
            return path.ToArray();
        }

        // 在实例中定位预制节点。root 为实例根，path 为模板索引路径，返回 Transform，保留全部原有节点的次序检查。
        static Transform At(Transform root,int[] path)
        {
            foreach(int index in path)
            {
                int actual=index;
                for(int i=0;i<=actual;i++)if(root.GetChild(i).GetComponent(Glow))++actual;
                root=root.GetChild(actual);
            }
            return root;
        }
        static string Hash(string path){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
