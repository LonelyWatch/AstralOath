#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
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
    public sealed class ArenaDialogProbe
    {
        const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
        const BindingFlags Statics=BindingFlags.NonPublic|BindingFlags.Static;
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_ARENA_DIALOG_QA");
        static JObject Contract(){Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);string path=Path.Combine(Folder,"Scope.json");Assert.That(Hash(path),Is.EqualTo("b471e6fde5a9f62688f7695e258b40cf3b7655f7dc8b4438fc82e96c20506764"));return JObject.Parse(File.ReadAllText(path));}
        static Dictionary<string,RectTransform> Sources(GameObject source,JObject spec)
        {
            var wanted=spec["targets"].Select(x=>(string)x["id"]).ToHashSet();var result=new Dictionary<string,RectTransform>();foreach(var r in source.GetComponentsInChildren<RectTransform>(true))
                if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(r,out string guid,out long id)&&guid==(string)spec["guid"]&&wanted.Contains(id.ToString(CultureInfo.InvariantCulture)))result.Add(id.ToString(CultureInfo.InvariantCulture),r);
            Assert.That(result.Count,Is.EqualTo(wanted.Count),"All exactsaved dialog sourceIDs required.");return result;
        }
        [Test] public void SavedCreate41AndPassword10UseStandardAnchors()
        {
            foreach(JObject spec in Contract()["specs"])foreach(var item in Sources(AssetDatabase.LoadAssetAtPath<GameObject>((string)spec["asset"]),spec))foreach(float n in new[]{item.Value.anchorMin.x,item.Value.anchorMin.y,item.Value.anchorMax.x,item.Value.anchorMax.y})Assert.That(n==0||n==.5f||n==1,Is.True,"Dialog51 canonical: "+spec["name"]+"/"+item.Key);
        }
        [UnityTest,Timeout(180000)] public IEnumerator ActualCreateAndPrivatePasswordKeepGeometry()
        {
            Assert.That(Application.isPlaying,Is.True);var c=Contract();string phase=Environment.GetEnvironmentVariable("ASTRAL_ARENA_DIALOG_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);
            var specs=c["specs"].Cast<JObject>().ToArray();var sourceCreate=AssetDatabase.LoadAssetAtPath<GameObject>((string)specs[0]["asset"]);var sourcePassword=AssetDatabase.LoadAssetAtPath<GameObject>((string)specs[1]["asset"]);var createTargets=Sources(sourceCreate,specs[0]);var passwordTargets=Sources(sourcePassword,specs[1]);
            var hashes=new Dictionary<string,string>();foreach(var spec in specs)
            {
                string path=(string)spec["asset"];hashes[path]=Hash(path);hashes[path+".meta"]=Hash(path+".meta");if(phase=="Before"){Assert.That(hashes[path],Is.EqualTo((string)spec["sha256"]));Assert.That(hashes[path+".meta"],Is.EqualTo((string)spec["metaSha256"]));}
                var docs=Regex.Matches(File.ReadAllText(path),@"(?ms)^--- !u!\d+ &(-?\d+)(?: stripped)?\r?\n.*?(?=^--- |\z)").Cast<Match>().ToDictionary(m=>m.Groups[1].Value,m=>m.Value);foreach(var t in spec["targets"])Assert.That(HashText(Regex.Replace(docs[(string)t["id"]],@"(?m)^  m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): \{[^\r\n]+\}","LAYOUT")),Is.EqualTo((string)t["nonLayoutSha256"]));
            }
            string directoryPath=(string)c["directory"]["asset"];if(phase=="Before")Assert.That(Hash(directoryPath),Is.EqualTo((string)c["directory"]["sha256"]));var directorySource=AssetDatabase.LoadAssetAtPath<GameObject>(directoryPath);var savedConsumer=directorySource.GetComponent<BindingMap>().Require<GameObject>("password");
            var consumer=new Dictionary<string,RectTransform>();foreach(var r in savedConsumer.GetComponentsInChildren<RectTransform>(true))
            {var original=global::AstralOath.Editor.NamePrefabs.GetCorrespondingObjectFromOriginalSource(r);if(!original)original=r;if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id)&&guid==(string)specs[1]["guid"]&&passwordTargets.ContainsKey(id.ToString(CultureInfo.InvariantCulture)))consumer.Add(id.ToString(CultureInfo.InvariantCulture),r);}
            Assert.That(consumer.Count,Is.EqualTo(10),"Directory's actual saved nestedPassword GUID/IDs, no disconnected clone GUID guess.");
            string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);string manifest=Path.Combine(run,phase+".json");var owners=new JArray();var proof=new JObject{["phase"]=phase,["complete"]=false,["owners"]=owners,["hashes"]=JObject.FromObject(hashes),["directorySha256"]=Hash(directoryPath),
                ["method"]="Reuse DirectoryProbe's actualAssets/inmemoryReplies without invoking its oldcontracts. RealUIViewRegistry/ArenaDirectoryBinder/WindowCoordinator opensCreate andprivateJoin password. NoRoom224/chat/HomeHeroArt/network/create/join submission, noPNG/audio/forcedmesh/glyph. Only51 source definitions, matchingnaturalowner states; closedotherdialog isnot prewarmed orpresentedasvisible.",
                ["keyboardBoundary"]="Actual OnScreenKeyboardInset privateApply80/reset0, sampled sameframe before desktopLateUpdate clearsIMEinset. Includesactualparentresize/Canvaslayout with80 retained; thenreset/finally restores0. Explicitnumericwriter seam, not physicalmobilekeyboard orOSresize."};Save();
            foreach(var ratio in c["ratios"])
            {
                using var render=new AnchorRenderScope(new Vector2Int((int)ratio[0],(int)ratio[1]));render.Camera.enabled=false;using var owner=new BindingScope(CancellationToken.None);using var windows=new WindowCoordinator(owner.Token);using var replies=(HttpMessageHandler)Activator.CreateInstance(typeof(DirectoryProbe).GetNestedType("Replies",BindingFlags.NonPublic),true);using var api=new ArenaApi(new Uri("http://dialog.invalid"),owner.Token,new GameAccountSession("directory-fixture","Fixture","Fixture","c1001"),replies);GameObject events=null;OnScreenKeyboardInset keyboard=null;
                try
                {
                    if(!EventSystem.current)events=new GameObject("DialogEvents",typeof(EventSystem));var safe=AnchorRenderScope.Box(render.Root.transform,"DialogSafe",Vector2.zero,Vector2.zero);Safe(0,0,1,1);
                    var assets=(IAssetService)Activator.CreateInstance(typeof(DirectoryProbe).GetNestedType("Assets",BindingFlags.NonPublic),true);var registry=new UIViewRegistry();registry.Register<ArenaDirectory>();registry.Register<ArenaCreateRoom>();var a=registry.CreateAsync<ArenaDirectory>(assets,safe,owner);var b=registry.CreateAsync<ArenaCreateRoom>(assets,safe,owner);var labels=ArenaLabels.LoadAsync(assets,owner,"zh-Hans","ja");yield return Wait(()=>a.IsCompleted&&b.IsCompleted&&labels.IsCompleted,"Dialog source assets");var directory=a.GetAwaiter().GetResult();var create=b.GetAwaiter().GetResult();
                    var mappedCreate=createTargets.ToDictionary(x=>x.Key,x=>At(sourceCreate.transform,create.Root.transform,x.Value));var mappedPassword=consumer.ToDictionary(x=>x.Key,x=>At(directorySource.transform,directory.Root.transform,x.Value));int references=0;
                    foreach(var pair in new[]{(sourceCreate,create.Root),(directorySource,directory.Root)})foreach(var map in pair.Item1.GetComponentsInChildren<BindingMap>(true)){var t=map.transform==pair.Item1.transform?pair.Item2.transform:At(pair.Item1.transform,pair.Item2.transform,map.transform);references+=VerifyMap(map,t.GetComponent<BindingMap>(),pair.Item1.transform,pair.Item2.transform);}
                    Silent(directory.Root);Silent(create.Root);render.Layer();var password=ArenaPasswordEntry.FromInstance(directory.Password);var binder=new ArenaDirectoryBinder(directory,create,labels.GetAwaiter().GetResult(),api,windows,(_,__)=>throw new InvalidOperationException("Dialog geometry must never enterRoom."),()=>Task.CompletedTask,"Fixture");var opening=windows.ShowPageAsync(binder.OpenAsync);yield return Wait(()=>opening.IsCompleted,"Directory naturalopening");opening.GetAwaiter().GetResult();yield return Ready(directory.Create);
                    var states=new JArray();var data=new JObject{["width"]=(int)ratio[0],["height"]=(int)ratio[1],["bindingReferencesVerified"]=references,["states"]=states};owners.Add(data);
                    Click(directory.Create);yield return Ready(create.Confirm);yield return Settle();Record("Create","Default");create.Locked.isOn=true;yield return Settle();Record("Create","Locked");create.RoomName.SetTextWithoutNotify("RoomFixture");create.Password.SetTextWithoutNotify("1234");yield return Settle();Record("Create","Filled");Click(create.Deny);yield return Settle();Record("Create","ChatDenied");
                    var rules=new[]{"wild","draft","round","no_duplicate_class","basic"};for(int i=0;i<rules.Length;i++){create.Rules.horizontalNormalizedPosition=i/4f;yield return Settle();var button=create.Rule(rules[i]);var center=RectTransformUtility.WorldToScreenPoint(render.Camera,button.transform.TransformPoint(((RectTransform)button.transform).rect.center));var corners=render.Corners(create.Rules.viewport);Assert.That(center.x,Is.InRange(corners.Min(x=>x.x)-.003f,corners.Max(x=>x.x)+.003f),"Actual rule button center inviewport.");Click(button);yield return Settle();Assert.That(create.Selection(rules[i]).enabled,Is.True);Record("Create","Rule"+i);}
                    create.Locked.isOn=false;Assert.That(create.Password.text,Is.Empty);yield return Settle();Record("Create","Unlocked");Safe(.06f,.07f,.94f,.91f);yield return Settle();Record("Create","Resized");Click(create.Cancel);yield return Wait(()=>!create.Root.activeInHierarchy,"Naturalcreateclose");Safe(0,0,1,1);yield return Settle();Click(directory.Create);yield return Ready(create.Confirm);yield return Settle();Record("Create","Reopened");Click(create.Dismiss);yield return Wait(()=>!create.Root.activeInHierarchy,"Naturalcreatedismiss");
                    var privateRow=directory.List.content.Cast<Transform>().First(x=>x.gameObject.activeInHierarchy).GetComponent<BindingMap>();Click(privateRow.Require<GameButton>("join"));yield return Ready(password.Confirm);yield return Settle();Record("Password","Open");password.Input.SetTextWithoutNotify("1234");yield return Settle();Record("Password","Typed");
                    keyboard=password.Input.GetComponentInParent<OnScreenKeyboardInset>();Assert.That(keyboard,Is.Not.Null);var focus=(RectTransform)keyboard.transform;var before=focus.anchoredPosition;Keyboard(80);Canvas.ForceUpdateCanvases();Assert.That(focus.anchoredPosition.y-before.y,Is.EqualTo(80).Within(.003f));Record("Password","KeyboardLift");Safe(.06f,.07f,.94f,.91f);Canvas.ForceUpdateCanvases();Record("Password","KeyboardResize");Keyboard(0);Canvas.ForceUpdateCanvases();Record("Password","KeyboardReset");Safe(0,0,1,1);yield return Settle();Record("Password","Restored");Click(password.Dismiss);yield return Wait(()=>!directory.Password.activeInHierarchy,"Naturalpasswordclose");Click(privateRow.Require<GameButton>("join"));yield return Ready(password.Confirm);yield return Settle();Record("Password","Reopened");Click(password.Dismiss);yield return Wait(()=>!directory.Password.activeInHierarchy,"Naturalpasswordfinalclose");
                    Assert.That((int)replies.GetType().GetField("Forbidden",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(replies),Is.Zero);Save();
                    void Keyboard(float inset)=>typeof(OnScreenKeyboardInset).GetMethod("Apply",Hidden).Invoke(keyboard,new object[]{inset});
                    void Safe(float x,float y,float right,float top){safe.anchorMin=new Vector2(x,y);safe.anchorMax=new Vector2(right,top);safe.offsetMin=safe.offsetMax=Vector2.zero;}
                    JObject Measure(RectTransform r)
                    {
                        var p=r.parent as RectTransform;var g=r.GetComponent<Graphic>();return new JObject{["size"]=V(r.rect.size),["parentSize"]=p?V(p.rect.size):null,["parentLocalPivot"]=p?V(p.InverseTransformPoint(r.position)):null,["corners"]=new JArray(render.Corners(r).Select(x=>(JToken)V(x))),["pivot"]=V(r.pivot),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["anchorMin"]=V(r.anchorMin),["anchorMax"]=V(r.anchorMax),["active"]=r.gameObject.activeInHierarchy,["alpha"]=Alpha(r),["graphicEnabled"]=g?(JToken)g.enabled:null,["spriteGuid"]=g is Image image?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(image.sprite)):null};
                    }
                    void Record(string family,string state)
                    {
                        var targets=family=="Create"?mappedCreate:mappedPassword;var root=family=="Create"?create.Root:directory.Password;var rows=new JArray(targets.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>{var m=Measure(x.Value);m["id"]=x.Key;m["path"]=PathOf(x.Value,root.transform);return m;}));foreach(var row in rows){Assert.That((bool)row["active"],Is.True,"Dialog ownerisnaturallyopen: "+family+"/"+state);Assert.That((float)row["parentSize"][0]>0&&(float)row["parentSize"][1]>0,Is.True,"Actual positive native parent, never inferfromsavedzeros.");}
                        var native=new JArray(root.GetComponentsInChildren<AspectRatioFitter>(true).Select(x=>new JObject{["path"]=PathOf(x.transform,root.transform),["mode"]=x.aspectMode.ToString(),["ratio"]=x.aspectRatio,["rect"]=Measure((RectTransform)x.transform)}));var value=new JObject{["family"]=family,["state"]=state,["root"]=Measure((RectTransform)root.transform),["parent"]=Measure((RectTransform)root.transform.parent),["rows"]=rows,["nativeFitters"]=native};
                        if(family=="Create")value["rules"]=new JObject{["viewport"]=Measure(create.Rules.viewport),["content"]=Measure(create.Rules.content),["normalized"]=V(create.Rules.normalizedPosition),["slots"]=new JArray(create.Rules.content.Cast<Transform>().Select(t=>new JObject{["name"]=t.name,["preferredWidth"]=t.GetComponent<LayoutElement>().preferredWidth,["rect"]=Measure((RectTransform)t)}))};
                        else value["keyboard"]=new JObject{["focus"]=Measure((RectTransform)password.Input.GetComponentInParent<OnScreenKeyboardInset>().transform),["inset"]=typeof(OnScreenKeyboardInset).GetField("inset",Hidden).GetValue(password.Input.GetComponentInParent<OnScreenKeyboardInset>()).ToString()};
                        states.Add(value);Save();
                    }
                }
                finally{if(keyboard)typeof(OnScreenKeyboardInset).GetMethod("Apply",Hidden).Invoke(keyboard,new object[]{0f});windows.Dispose();owner.Dispose();if(events)Object.DestroyImmediate(events);}
                yield return null;
            }
            Assert.That(owners.Count,Is.EqualTo(4));Assert.That(owners.All(x=>x["states"].Count()==19),Is.True);foreach(var p in hashes)Assert.That(Hash(p.Key),Is.EqualTo(p.Value));proof["complete"]=true;Save();File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString());
            if(phase=="After"){string baseline=(string)JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")))["manifest"];Assert.That(Hash(baseline),Is.EqualTo("b7f04b2aa92e1a29c48391f85ce0ef29c45d807f94905e1b24255bc062fbc97b"));Compare(proof,JObject.Parse(File.ReadAllText(baseline)));}
            void Save()=>File.WriteAllText(manifest,proof.ToString(Formatting.None));
        }
        static void Compare(JObject a,JObject b)
        {
            Assert.That((bool)b["complete"],Is.True);double max=0;foreach(var owner in a["owners"]){var prior=b["owners"].Single(x=>(int)x["width"]==(int)owner["width"]&&(int)x["height"]==(int)owner["height"]);foreach(var state in owner["states"]){var old=prior["states"].Single(x=>(string)x["family"]==(string)state["family"]&&(string)x["state"]==(string)state["state"]);foreach(string key in new[]{"root","parent"})Near(state[key],old[key]);foreach(var row in state["rows"])Near(row,old["rows"].Single(x=>(string)x["id"]==(string)row["id"]));foreach(var fitter in state["nativeFitters"])Near(fitter["rect"],old["nativeFitters"].Single(x=>(string)x["path"]==(string)fitter["path"])["rect"]);if(state["rules"]!=null){foreach(string key in new[]{"viewport","content"})Near(state["rules"][key],old["rules"][key]);foreach(var slot in state["rules"]["slots"])Near(slot["rect"],old["rules"]["slots"].Single(x=>(string)x["name"]==(string)slot["name"])["rect"]);}if(state["keyboard"]!=null)Near(state["keyboard"]["focus"],old["keyboard"]["focus"]);}}
            Assert.That(max,Is.LessThanOrEqualTo(.003),"All51dialog roles/nativefit/scroll/keyboardFocus geometry mustremain.");
            void Near(JToken x,JToken y){foreach(string key in new[]{"size","parentSize","parentLocalPivot","corners","pivot","scale"}){double[] Values(JToken z)=>z is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Select(v=>(double)v).ToArray():Array.Empty<double>();var p=Values(x[key]);var q=Values(y[key]);Assert.That(p.Length,Is.EqualTo(q.Length));for(int i=0;i<p.Length;i++)max=Math.Max(max,Math.Abs(p[i]-q[i]));}foreach(string key in new[]{"active","graphicEnabled","spriteGuid"})if(x[key]!=null)Assert.That((string)x[key],Is.EqualTo((string)y[key]),key);}
        }
        static IEnumerator Ready(GameButton b)=>Wait(()=>b.gameObject.activeInHierarchy&&b.IsInteractable()&&Alpha(b.transform)>.1f,"Natural dialog: "+b.name);
        static IEnumerator Wait(Func<bool> ready,string reason){double end=Time.realtimeSinceStartupAsDouble+4;while(!ready()&&Time.realtimeSinceStartupAsDouble<end)yield return null;Assert.That(ready(),Is.True,reason);}
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static void Click(GameButton b){Assert.That(b.gameObject.activeInHierarchy&&b.IsInteractable()&&Alpha(b.transform)>.1f,Is.True,b.name);b.FeedbackSound=GameUiFeedback.Sound.Silent;b.onClick.Invoke();}
        static void Silent(GameObject root){foreach(var b in root.GetComponentsInChildren<GameButton>(true))b.FeedbackSound=GameUiFeedback.Sound.Silent;}
        static float Alpha(Transform t){float value=1;for(;t;t=t.parent){bool stop=false;foreach(var g in t.GetComponents<CanvasGroup>()){value*=g.alpha;stop|=g.ignoreParentGroups;}if(stop)break;}return value;}
        static RectTransform At(Transform saved,Transform clone,Transform r)=>(RectTransform)typeof(RosterPageProbe).GetMethod("At",Statics).Invoke(null,new object[]{saved,clone,r});
        static int VerifyMap(BindingMap saved,BindingMap clone,Transform a,Transform b)=>(int)typeof(RosterPageProbe).GetMethod("VerifyMap",Statics).Invoke(null,new object[]{saved,clone,a,b});
        static string PathOf(Transform t,Transform root){var path=new Stack<string>();for(;t!=root;t=t.parent)path.Push(t.name);return string.Join("/",path);}
        static JArray V(Vector2 v)=>new JArray(v.x,v.y);static string Hash(string p)=>HashBytes(File.ReadAllBytes(p));static string HashText(string s)=>HashBytes(Encoding.UTF8.GetBytes(s));static string HashBytes(byte[] b){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(b)).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
