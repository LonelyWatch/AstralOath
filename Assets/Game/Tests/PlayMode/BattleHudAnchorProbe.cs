#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class BattleHudAnchorProbe
    {
        const string ScopeSHA="b4cc4acb4728d12fc5bfcd10f6c5b1eaf020899a6f179432b7734272d332ac7c";
        const string Hud="Assets/Game/Modules/BattleScene/Res/Prefab/BattleHud.prefab",Assets="Assets/Game/Modules/BattleScene/Configs/AstrOaOnlTransit4EDB.asset",Effects="Assets/Game/Modules/BattleScene/Res/Effects/Hud/";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Type OnlineType=typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineHud",true),SessionType=typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession",true),RailType=typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOpponentSoulRail",true);
        static JObject Scope(){string p=Environment.GetEnvironmentVariable("ASTRAL_BATTLE_HUD_SCOPE");Assert.That(Hash(p),Is.EqualTo(ScopeSHA));Assert.That(Hash(Path.Combine(Path.GetDirectoryName(p),"ScopeMigrationV3/SourceKeysProof.json")),Is.EqualTo("26694b33cf4a3a02dbbe36f494d2382c48d507ea7aa5612c08599854df3c0a25"));return JObject.Parse(File.ReadAllText(p));}
        [Test] public void All22DynamicHeaderOriginsUseStandardSemanticAxes()
        {
            var scope=Scope();using var fixture=new Fixture("MockArena");fixture.Resize(1920,1080);fixture.Frame();var roles=fixture.Targets(scope);Assert.That(roles.Count,Is.EqualTo(22));foreach(var p in roles){Assert.That(Axis(p.Value.anchorMin.x,p.Value.anchorMax.x)&&Axis(p.Value.anchorMin.y,p.Value.anchorMax.y),Is.True,p.Key);}
        }

        [TestCase(3)]
        [TestCase(30)]
        [TestCase(120)]
        public void NativeTurnClockUsesOneLabelForEveryVisibleDigit(int seconds)
        {
            using var fixture = new Fixture("MockArena");
            fixture.Resize(1920, 1080);
            fixture.Surface.gameObject.SetActive(true);
            fixture.Surface.GetComponent<Canvas>().enabled = true;
            var clock = (RectTransform)Get(fixture.Online, "clockRoot");
            clock.gameObject.SetActive(true);
            Call(fixture.Online, "ShowSeconds", seconds);
            fixture.Frame();

            var label = clock.GetComponentsInChildren<GameText>().Single();
            Assert.That(label.text, Is.EqualTo(seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            Assert.That(label.font.name, Is.EqualTo("ScoreClockDigits"));
            Assert.That(clock.GetComponentsInChildren<Image>().Length, Is.EqualTo(2), "Keep the frame and radial progress Images.");
            label.ForceMeshUpdate(true, true);
            Assert.That(label.textInfo.characterCount, Is.EqualTo(label.text.Length));
            var previousX = float.NegativeInfinity;
            for (int i = 0; i < label.text.Length; i++)
            {
                var character = label.textInfo.characterInfo[i];
                var vertices = label.textInfo.meshInfo[character.materialReferenceIndex].vertices;
                int index = character.vertexIndex;
                Assert.That(vertices[index].x, Is.GreaterThan(previousX));
                Assert.That(vertices[index + 2].x - vertices[index].x, Is.GreaterThan(10f));
                previousX = vertices[index].x;
            }
        }

        [UnityTest,Timeout(300000)] public IEnumerator MeasureActualOnlineHeaderRailAndArrivalAcrossExpandResize()
        {
            var scope=Scope();string output=Environment.GetEnvironmentVariable("ASTRAL_BATTLE_HUD_PROBE");Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);Directory.CreateDirectory(output);var pins=new JObject();foreach(string field in new[]{"assetHashes","metaHashes"})foreach(var p in ((JObject)scope[field]).Properties()){Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value),p.Name);pins[p.Name]=Hash(p.Name);}
            var rows=new JArray();var frames=new JArray();var result=new JObject{["complete"]=false,["scopeSHA"]=ScopeSHA,["sourceHashes"]=pins,["runtimeSourceHashes"]=new JObject(((JObject)scope["sourceHashes"]).Properties().Select(p=>new JProperty(p.Name,Hash(p.Name)))),["rows"]=rows,["frames"]=frames,["method"]=scope["projection"],["canvas"]=scope["canvas"],["notAcceptance"]=scope["notAcceptance"]};
            try
            {
                foreach(string mode in new[]{"MockArena","Tower"})
                {
                    using(var fixture=new Fixture(mode))
                    {
                        int resize=0;foreach(var viewport in scope["viewports"])
                        {
                            int width=(int)viewport[0],height=(int)viewport[1];fixture.Resize(width,height);Call(fixture.Online,"SetHealth",1000L,1000L,700L,700L);fixture.Frame();
                            foreach(string state in new[]{"Full","DamageHold","DamageSettled"})
                            {
                                if(state=="DamageHold"){Call(fixture.Online,"SetHealth",600L,1000L,175L,700L);Call(fixture.Online,"Tick",.24f);}
                                if(state=="DamageSettled")Call(fixture.Online,"Tick",1.06f);
                                fixture.Frame();var targets=fixture.Targets(scope);var root=(RectTransform)Get(fixture.Online,"root");var rail=(RectTransform)Get(fixture.Rail,"root");Assert.That(rail.childCount,Is.EqualTo(8));
                                foreach(var p in targets)
                                {
                                    var r=p.Value;Assert.That(r.parent,Is.Not.Null);Assert.That(((RectTransform)r.parent).rect.width,Is.GreaterThan(0));Assert.That(((RectTransform)r.parent).rect.height,Is.GreaterThan(0));bool origin=p.Key.EndsWith("Soul Burn Anchor",StringComparison.Ordinal)||p.Key=="Opponent Soul Rail";if(origin)Assert.That(r.rect.size,Is.EqualTo(Vector2.zero),p.Key);else{Assert.That(r.rect.width,Is.GreaterThan(0),p.Key);Assert.That(r.rect.height,Is.GreaterThan(0),p.Key);}
                                    rows.Add(new JObject{["mode"]=mode,["resize"]=resize,["width"]=width,["height"]=height,["state"]=state,["role"]=p.Key,["path"]=NodePath(r,fixture.Surface),["root"]=Box(r,fixture.Surface),["parent"]=Box((RectTransform)r.parent,fixture.Surface),["anchors"]=Saved(r),["visual"]=Visual(r)});
                                }
                                fixture.AssertReadOnly();frames.Add(new JObject{["mode"]=mode,["resize"]=resize,["width"]=width,["height"]=height,["state"]=state,["surface"]=Box(fixture.Surface,fixture.Surface),["scaleFactor"]=fixture.Scale,["logicalViewport"]=new JArray(fixture.Surface.rect.width,fixture.Surface.rect.height),["legalHeaderBoundaries"]=Boundary(root,fixture.Surface,targets.Values),["railSlots"]=new JArray(rail.Cast<Transform>().Select(r=>new JObject{["path"]=NodePath(r,rail),["root"]=Box((RectTransform)r,fixture.Surface),["anchors"]=Saved((RectTransform)r),["visual"]=Visual((RectTransform)r)})),["requestPending"]=false,["snapshotPresent"]=false,["simulationPresent"]=false,["audioPlaying"]=0,["skeletonPlayersCreated"]=0});
                            }
                            resize++;
                        }
                    }
                    yield return null;
                }
                Assert.That(frames.Count,Is.EqualTo(30));Assert.That(rows.Count,Is.EqualTo(660));foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value),"Fixture cannot save original assets.");result["complete"]=true;string prior=Environment.GetEnvironmentVariable("ASTRAL_BATTLE_HUD_BEFORE");if(!string.IsNullOrEmpty(prior)){Assert.That(Hash(prior),Is.EqualTo("9ca8ffddf21bd7e51e184275bb30260e6cf2b01191e2bafb7e1361ab4e54a882"));var delta=Compare(JObject.Parse(File.ReadAllText(prior)),result);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
            }
            finally{File.WriteAllText(Path.Combine(output,"Geometry.json"),result.ToString());}
        }
        sealed class Fixture:IDisposable
        {
            internal readonly RectTransform Surface;internal readonly object Online,Rail,Session;readonly BattleHudPreview preview;readonly BattleOnlineTransitionAssets projection;internal float Scale;
            internal Fixture(string mode)
            {
                try
                {
                Surface=(RectTransform)new GameObject("BattleHeaderProbe",typeof(RectTransform),typeof(Canvas)).transform;Surface.gameObject.SetActive(false);Surface.sizeDelta=new Vector2(1920,1080);Surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;Surface.GetComponent<Canvas>().enabled=false;
                var original=AssetDatabase.LoadAssetAtPath<GameObject>(Hud);Assert.That(original,Is.Not.Null,Hud);var hud=(GameObject)PrefabUtility.InstantiatePrefab(original,Surface);foreach(var audio in hud.GetComponentsInChildren<AudioSource>(true))audio.enabled=false;var map=hud.GetComponent<BindingMap>();Assert.That(map.Require<GameText>("wave").font,Is.Not.Null,"Actual HUD wave font projection must resolve.");
                var source=AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>(Assets);Assert.That(source,Is.Not.Null);projection=ScriptableObject.CreateInstance<BattleOnlineTransitionAssets>();foreach(string name in new[]{"hudSprites","hudScoreLayout","hudScoreFont","zhHans"})Set(projection,name,Get(source,name));var copyType=typeof(BattleOnlineTransitionAssets).GetNestedType("Copy",BindingFlags.NonPublic);var copy=copyType.GetMethod("Load",S).Invoke(null,new[]{Get(projection,"zhHans")});var art=((Sprite[])Get(projection,"hudSprites")).ToDictionary(SourceAssetKey.Of,StringComparer.Ordinal);var avatar=art["_hero_s_bg_ally"];
                Online=Activator.CreateInstance(OnlineType,I,null,new object[]{map,new BattleOnlinePlayers("本方节点","对方节点","","",avatar,avatar),copy,new Dictionary<string,Sprite>(),projection,null},null);
                var effectType=typeof(BattleHudPreview).GetNestedType("SpineEffect",BindingFlags.NonPublic);Assert.That(effectType,Is.Not.Null,"Actual nested SpineEffect type");var effect=Activator.CreateInstance(effectType,true);effectType.GetField("skeleton",I).SetValue(effect,AssetDatabase.LoadAssetAtPath<TextAsset>(Effects+"Soul01Spine.json"));effectType.GetField("atlas",I).SetValue(effect,AssetDatabase.LoadAssetAtPath<TextAsset>(Effects+"Soul01Atlas.txt"));effectType.GetField("page",I).SetValue(effect,AssetDatabase.LoadAssetAtPath<Texture2D>(Effects+"Soul01.png"));foreach(string field in new[]{"skeleton","atlas","page"})Assert.That((Object)effectType.GetField(field,I).GetValue(effect),Is.Not.Null,"Soul01/"+field);var dot=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Hud/General/GameHudSoulDot.png");Assert.That(dot,Is.Not.Null,"Main physical GameHudSoulDot.png Sprite");Rail=Activator.CreateInstance(RailType,I,null,new[]{(object)Surface,effect,dot},null);Call(Rail,"Restore",0);
                var modeType=SessionType.GetProperty("Mode",I).PropertyType;Session=Activator.CreateInstance(SessionType,I,null,new object[]{new Uri("http://127.0.0.1:1"),"node-room","node-battle","node-content","node-fixture",true,Enum.Parse(modeType,mode),"node-catalog"},null);
                preview=Surface.gameObject.AddComponent<BattleHudPreview>();preview.enabled=false;preview.AutoStartBattle=false;Set(preview,"hud",map);Set(preview,"online",Session);Set(preview,"onlineCopy",copy);Call(preview,"BeginOnlineArrival");AssertReadOnly();
                }
                catch{Dispose();throw;}
            }
            internal void Resize(int width,int height){Scale=Mathf.Min(width/1920f,height/1080f);Surface.sizeDelta=new Vector2(width/Scale,height/Scale);Surface.localScale=new Vector3(Scale,Scale,1);Surface.position=new Vector3(width*.5f,height*.5f,0);Canvas.ForceUpdateCanvases();}
            internal void Frame(){Call(preview,"LateUpdate");Call(Online,"Tick",0f);Call(Rail,"Tick",0f);Canvas.ForceUpdateCanvases();}
            internal Dictionary<string,RectTransform> Targets(JObject scope)
            {
                var root=(RectTransform)Get(Online,"root");var result=new Dictionary<string,RectTransform>();foreach(string name in scope["targets"]){RectTransform r;if(name=="Opponent Soul Rail")r=(RectTransform)Get(Rail,"root");else if(name=="PvP Arena Title")r=(RectTransform)Surface.Find(NodeLabel.Path(name));else r=(RectTransform)root.Find(NodeLabel.Path(name));Assert.That(r,Is.Not.Null,name);Assert.That(r.name,Is.EqualTo(NodeLabel.Format(name)));result.Add(name,r);}Assert.That(result.Values.Distinct().Count(),Is.EqualTo(22));return result;
            }
            internal void AssertReadOnly(){Assert.That(Get(Session,"request"),Is.Null);Assert.That(Get(Session,"Snapshot"),Is.Null);Assert.That(Get(Session,"openingActions"),Is.Null);Assert.That((bool)Get(Session,"Submitting"),Is.False);Assert.That(Get(preview,"simulation"),Is.Null);Assert.That(Get(preview,"binder"),Is.Null);Assert.That(Surface.gameObject.activeInHierarchy,Is.False);Assert.That(Surface.GetComponentsInChildren<AudioSource>(true).Any(a=>a.isPlaying),Is.False);Assert.That(Surface.GetComponentsInChildren<MeshRenderer>(true),Is.Empty,"SoulRail ctor may parse the native source; no skeleton player/model may be constructed.");}
            public void Dispose(){if(preview)Set(preview,"online",null);(Session as IDisposable)?.Dispose();(Online as IDisposable)?.Dispose();(Rail as IDisposable)?.Dispose();if(Surface)Object.DestroyImmediate(Surface.gameObject);if(projection)Object.DestroyImmediate(projection);}
        }
        static JArray Boundary(RectTransform root,Transform surface,IEnumerable<RectTransform> targets){var owned=new HashSet<RectTransform>(targets);return new JArray(root.GetComponentsInChildren<RectTransform>(true).Where(r=>!owned.Contains(r)).Select(r=>new JObject{["path"]=NodePath(r,root),["root"]=Box(r,surface),["anchors"]=Saved(r),["visual"]=Visual(r)}));}
        static JObject Compare(JObject before,JObject after)
        {
            Assert.That((bool)before["complete"],Is.True);float maximum=0;int vectors=0;void V(JToken a,JToken b,string p){Assert.That(a.Count(),Is.EqualTo(b.Count()));float sq=0;for(int i=0;i<a.Count();i++){float d=(float)a[i]-(float)b[i];sq+=d*d;}float delta=Mathf.Sqrt(sq);maximum=Mathf.Max(maximum,delta);vectors++;Assert.That(delta,Is.LessThanOrEqualTo(.003f),p);}void B(JToken a,JToken b,string p){V(a["size"],b["size"],p+"/size");Exact(a["scale"],b["scale"]);foreach(string space in new[]{"world","relative"})for(int i=0;i<4;i++)V(a[space][i],b[space][i],p+"/"+space);}
            string K(JToken x)=>x["mode"]+"|"+x["resize"]+"|"+x["state"]+"|"+x["role"];var old=before["rows"].ToDictionary(K);Assert.That(old.Count,Is.EqualTo(660));Assert.That(after["rows"].Select(K),Is.EquivalentTo(old.Keys));foreach(var x in after["rows"]){var y=old[K(x)];Exact(y["path"],x["path"]);Exact(y["visual"],x["visual"]);Exact(y["anchors"]["pivot"],x["anchors"]["pivot"]);B(y["root"],x["root"],K(x));B(y["parent"],x["parent"],K(x)+"/parent");for(int i=0;i<2;i++)Assert.That(Axis((float)x["anchors"]["min"][i],(float)x["anchors"]["max"][i]),Is.True,K(x));}
            void Nodes(JToken a,JToken b,string p){var known=a.ToDictionary(x=>(string)x["path"]);Assert.That(b.Select(x=>(string)x["path"]),Is.EquivalentTo(known.Keys));foreach(var n in b){var o=known[(string)n["path"]];Exact(o["anchors"],n["anchors"]);Exact(o["visual"],n["visual"]);B(o["root"],n["root"],p+"/"+n["path"]);}}
            string F(JToken x)=>x["mode"]+"|"+x["resize"]+"|"+x["state"];var frames=before["frames"].ToDictionary(F);Assert.That(after["frames"].Count(),Is.EqualTo(30));foreach(var x in after["frames"]){var y=frames[F(x)];foreach(string f in new[]{"scaleFactor","logicalViewport","requestPending","snapshotPresent","simulationPresent","audioPlaying","skeletonPlayersCreated"})Exact(y[f],x[f]);B(y["surface"],x["surface"],F(x)+"/surface");Nodes(y["legalHeaderBoundaries"],x["legalHeaderBoundaries"],F(x)+"/boundary");Nodes(y["railSlots"],x["railSlots"],F(x)+"/rail");}var expectedPins=(JObject)before["sourceHashes"].DeepClone();const string sourceKeys="Assets/Game/Common/Resources/SourceKeys.json";Assert.That((string)expectedPins[sourceKeys],Is.EqualTo("0c02f2829de037acb3320971a6f7859ea1fc36590254b202e8002030b89707a9"));Assert.That((string)after["sourceHashes"][sourceKeys],Is.EqualTo("2b36b75bad93db482629ed77549f5bca82b78b5e188eea8b735a66071ed9c0c0"));expectedPins[sourceKeys]=after["sourceHashes"][sourceKeys].DeepClone();Exact(expectedPins,after["sourceHashes"]);return new JObject{["passed"]=true,["targets"]=22,["rows"]=660,["frames"]=30,["vectors"]=vectors,["maximumEuclidean"]=maximum,["tolerance"]=.003f,["zeroOrigins"]=3,["assetMetaExactExceptProvedSourceKeysAdditions"]=true,["sourceKeysProofSHA"]="26694b33cf4a3a02dbbe36f494d2382c48d507ea7aa5612c08599854df3c0a25",["boundaryAnchorsVisualsExactF32"]=true};
        }
        static void Exact(JToken a,JToken b){Assert.That(a.Type==JTokenType.Float||a.Type==JTokenType.Integer?b.Type==JTokenType.Float||b.Type==JTokenType.Integer:a.Type==b.Type,Is.True);if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer){Assert.That((float)a,Is.EqualTo((float)b));return;}if(a is JArray array){Assert.That(b.Count(),Is.EqualTo(array.Count));for(int i=0;i<array.Count;i++)Exact(array[i],b[i]);return;}if(a is JObject obj){Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)));foreach(var p in obj.Properties())Exact(p.Value,b[p.Name]);return;}Assert.That(JToken.DeepEquals(a,b),Is.True);}
        static JObject Visual(RectTransform r)
        {
            var j=new JObject{["activeSelf"]=r.gameObject.activeSelf,["activeInHierarchy"]=r.gameObject.activeInHierarchy,["parent"]=r.parent.name};var image=r.GetComponent<Image>();if(image)j["image"]=new JObject{["sprite"]=image.sprite?SourceAssetKey.Of(image.sprite):"",["type"]=image.type.ToString(),["fill"]=image.fillAmount,["fillMethod"]=image.fillMethod.ToString(),["fillOrigin"]=image.fillOrigin,["preserveAspect"]=image.preserveAspect,["raycast"]=image.raycastTarget,["color"]=new JArray(image.color.r,image.color.g,image.color.b,image.color.a)};var text=r.GetComponent<GameText>();if(text)j["text"]=new JObject{["value"]=text.text==null?JValue.CreateNull():new JValue(text.text),["font"]=AssetDatabase.GetAssetPath(text.font),["fontSize"]=text.fontSize,["style"]=text.fontStyle.ToString(),["weight"]=text.fontWeight.ToString(),["alignment"]=text.alignment.ToString(),["wrapping"]=text.enableWordWrapping,["overflow"]=text.overflowMode.ToString(),["color"]=new JArray(text.color.r,text.color.g,text.color.b,text.color.a),["raycast"]=text.raycastTarget};return j;
        }
        static JObject Box(RectTransform r,Transform relative){var c=new Vector3[4];r.GetWorldCorners(c);return new JObject{["size"]=new JArray(r.rect.width,r.rect.height),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["world"]=new JArray(c.Select(p=>new JArray(p.x,p.y,p.z))),["relative"]=new JArray(c.Select(p=>{var q=relative.InverseTransformPoint(p);return new JArray(q.x,q.y,q.z);}))};}
        static JObject Saved(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),["size"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y)};
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static string NodePath(Transform t,Transform root){var q=new Stack<string>();for(;t&&t!=root;t=t.parent)q.Push(t.name);return string.Join("/",q);}
        static object Get(object value,string key){var t=value.GetType();var f=t.GetField(key,I);return f!=null?f.GetValue(value):t.GetProperty(key,I).GetValue(value);}
        static void Set(object value,string key,object item)=>value.GetType().GetField(key,I).SetValue(value,item);
        static object Call(object value,string key,params object[] args)=>value.GetType().GetMethod(key,I).Invoke(value,args);
        static string Hash(string p){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
