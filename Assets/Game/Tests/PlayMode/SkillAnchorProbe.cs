#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SkillAnchorProbe
    {
        const string ScopeSha="f4c9d124ed1a611e4bcbcbb736f71fba058fdc4edd30b3d0ce865a9352fd1724";
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const BindingFlags Statics=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_SKILL_ANCHOR_QA");
        static JObject Contract(){Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);string p=Path.Combine(Folder,"Scope.json");Assert.That(Hash(p),Is.EqualTo(ScopeSha));return JObject.Parse(File.ReadAllText(p));}

        // 无参数。返回 void，核对普通按钮切换消耗与尺寸时灵魂火的数量、位置、复用及强化档数。
        [Test]
        public void SkillSoulCostTracksSelectionAndResize()
        {
            var host = new GameObject("SoulCostFixture", typeof(RectTransform));
            try
            {
                var frame = (RectTransform)host.transform;
                frame.sizeDelta = new Vector2(80,80);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/HeroSkillButton.prefab");
                var root = Object.Instantiate(prefab, frame, false);
                var map = root.GetComponent<BindingMap>();
                var button = new HeroSkillButton(map);
                button.SetRank(3);
                var first = map.Require<Image>("soul");
                var layout = root.GetComponent<SkillButtonLayout>();
                button.SetSoulCost(null);
                Assert.IsFalse(first.enabled);
                button.SetSoulCost("消耗灵魂10点");
                Assert.IsTrue(first.enabled);
                Assert.AreEqual(1, Array.FindAll(root.GetComponentsInChildren<Image>(true), x=>x.sprite==first.sprite).Length);
                button.SetSoulCost("消耗灵魂20点");
                var second = Array.Find(root.GetComponentsInChildren<Image>(true), x=>x!=first && x.sprite==first.sprite);
                Assert.IsNotNull(second);
                Assert.IsFalse(second.raycastTarget);
                foreach (var size in new[] { new Vector2(80,80), new Vector2(120,110) })
                {
                    frame.sizeDelta = size;
                    layout.SetLayoutHorizontal();
                    var a = first.rectTransform;
                    var b = second.rectTransform;
                    Assert.IsTrue(first.isActiveAndEnabled && second.isActiveAndEnabled);
                    Assert.AreEqual(Vector2.zero, b.anchorMin);
                    Assert.AreEqual(Vector2.one, b.anchorMax);
                    Assert.Less(Vector2.Distance(a.rect.size, b.rect.size), .01f);
                    var left = a.InverseTransformPoint(b.TransformPoint(b.rect.center));
                    Assert.AreEqual(a.rect.center.y, left.y, .01f);
                    Assert.That(a.rect.center.x - left.x, Is.InRange(a.rect.width * .80f, a.rect.width * 1.15f));
                }
                button.SetSoulCost("消耗灵魂10点");
                Assert.IsTrue(first.enabled);
                Assert.IsFalse(second.isActiveAndEnabled);
                button.SetSoulCost("");
                Assert.IsFalse(first.enabled || second.isActiveAndEnabled);
                button.SetSoulCost("消耗灵魂20点");
                Assert.IsTrue(second.isActiveAndEnabled);
                Assert.AreEqual(2, Array.FindAll(root.GetComponentsInChildren<Image>(true), x=>x.sprite==first.sprite).Length);
                Assert.AreEqual(3, button.Rank);
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void SkillStagesCoexistWithExistingRosterLayoutWithoutLayoutInput()
        {
            Assert.That(typeof(ILayoutController).IsAssignableFrom(typeof(SkillStageLayout)),Is.True);
            Assert.That(typeof(LayoutGroup).IsAssignableFrom(typeof(SkillStageLayout)),Is.False,"The already verified RosterPageLayout remains the sole LayoutGroup on detail.");
            Assert.That(typeof(ILayoutElement).IsAssignableFrom(typeof(SkillStageLayout)),Is.False,"New placement must not provide a competing size input.");
            Assert.That(typeof(SkillStageLayout).GetField("buttons",Hidden).FieldType,Is.EqualTo(typeof(RectTransform[])),"Geometry references must reuse the existing13 original Rect aliases; five Button aliases did not exist.");
            var host=new GameObject("SkillStageFixture",typeof(RectTransform));
            try
            {
                var previous=host.AddComponent<RosterPageLayout>();var added=host.AddComponent<SkillStageLayout>();
                Assert.That(added,Is.Not.Null);Assert.That(host.GetComponents<LayoutGroup>(),Is.EqualTo(new LayoutGroup[]{previous}));
                added.SetLayoutHorizontal();added.SetLayoutVertical();host.SetActive(false);host.SetActive(true);
                Assert.That(host.GetComponent<RosterPageLayout>(),Is.SameAs(previous));Assert.That(host.GetComponent<SkillStageLayout>(),Is.SameAs(added));
                var frame=(RectTransform)host.transform;frame.sizeDelta=new Vector2(120,114);
                var shared=(GameObject)global::AstralOath.Editor.NamePrefabs.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/HeroSkillButton.prefab"),frame);
                var map=shared.GetComponent<BindingMap>();var badge=map.Require<BindingMap>("enhancement");badge.gameObject.SetActive(false);
                var owner=shared.GetComponent<SkillButtonLayout>();var attachment=badge.GetComponent<OwnedBadgeLayout>();Assert.That(owner&&attachment,Is.True);
                attachment.SetLayoutHorizontal();var rect=(RectTransform)badge.transform;Vector2 originalSize=rect.rect.size,originalPosition=rect.anchoredPosition;
                frame.sizeDelta=new Vector2(180,171);owner.SetLayoutHorizontal();
                Assert.That(badge.gameObject.activeSelf,Is.False,"Layout must not activate a hidden enhancement.");
                Assert.That(Vector2.Distance(rect.rect.size,originalSize*1.5f),Is.LessThanOrEqualTo(.003f),"The active skill owner must resize its inactive attachment.");
                Assert.That(Vector2.Distance(rect.anchoredPosition,originalPosition*1.5f),Is.LessThanOrEqualTo(.003f));
            }
            finally{Object.DestroyImmediate(host);}
        }

        [Test]
        public void SharedSkillRoundAndBadgeTargetsUseStandardSemanticAnchors()
        {
            var contract=Contract();
            foreach(var group in contract["targets"].GroupBy(c=>(string)c["asset"]))
            {
                var saved=AssetDatabase.LoadAssetAtPath<GameObject>(group.Key);Assert.That(saved,Is.Not.Null);
                foreach(var target in group)
                {
                    string path=(string)target["nodePath"];int slash=path.IndexOf('/');var rect=slash<0?(RectTransform)saved.transform:saved.transform.Find(path.Substring(slash+1)) as RectTransform;
                    Assert.That(rect,Is.Not.Null,path);
                    foreach(float n in new[]{rect.anchorMin.x,rect.anchorMin.y,rect.anchorMax.x,rect.anchorMax.y})Assert.That(n==0||n==.5f||n==1,Is.True,path+" must express a standard layout anchor.");
                }
            }
        }

        [UnityTest,Timeout(180000)]
        public IEnumerator RealSkillRoundAndBadgeOwnersKeepFourRatioGeometry()
        {
            Assert.That(Application.isPlaying,Is.True);var contract=Contract();string phase=Environment.GetEnvironmentVariable("ASTRAL_SKILL_ANCHOR_PHASE")??"Before";
            Assert.That(phase=="Before"||phase=="After",Is.True);string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);
            var hashes=contract["checks"].Select(c=>(string)c["path"]).SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,Hash);
            var rows=new JArray();var identityOnly=new JArray();var result=new JObject{["phase"]=phase,["complete"]=false,["scopeSha256"]=ScopeSha,["hashes"]=JObject.FromObject(hashes),["owners"]=rows,["identityOnlySources"]=identityOnly,
                ["method"]="Complete real saved hosts and original instance overrides. Actual HeroInventory.Attach/FitInventoryLayout/FitEquipmentLayout and native ShowCards row dimensions. Local memory HomeHeroArt contains1 metadata-only hero, no full catalog load, OpenAsync, skeleton/GPU, requests, font/glyph force, PNG/audio. Hidden pages/slots are explicitly isolated layout seams; no natural gameplay claim. Zero-reference Skill/Round sources are identity-only, calibrated through their actual default consumers."};
            string file=Path.Combine(run,phase+".json");Save(file,result);
            foreach(var ratio in contract["ratios"])
            {
                var resolution=new Vector2Int((int)ratio[0],(int)ratio[1]);using var canvas=new AnchorRenderScope(resolution);canvas.Camera.enabled=false;
                foreach(var group in contract["cases"].GroupBy(c=>(string)c["asset"]))
                {
                    var saved=AssetDatabase.LoadAssetAtPath<GameObject>(group.Key);Assert.That(saved,Is.Not.Null);
                    var cases=group.ToArray();foreach(var c in cases){var t=Find(saved.transform,(string)c["path"]);Assert.That(t,Is.Not.Null,(string)c["key"]);Source(t,c);}
                    if(cases.All(c=>(bool)c["identityOnlySource"]))
                    {
                        if(resolution.x==1920)foreach(var c in cases)identityOnly.Add(new JObject{["key"]=(string)c["key"],["asset"]=group.Key,["path"]=(string)c["path"],["sourceGuid"]=(string)c["sourceGuid"],["sourceFileID"]=(string)c["sourceFileID"],["reason"]=(string)c["sourceCalibration"]});
                        continue;
                    }
                    var host=(GameObject)global::AstralOath.Editor.NamePrefabs.InstantiatePrefab(saved,canvas.Root.transform);HomeHeroArt art=null;
                    using var scope=new BindingScope(CancellationToken.None);
                    try
                    {
                        foreach(var audio in host.GetComponentsInChildren<AudioSource>(true)){audio.playOnAwake=false;audio.mute=true;audio.Stop();}
                        foreach(var b in host.GetComponentsInChildren<GameButton>(true))b.FeedbackSound=GameUiFeedback.Sound.Silent;
                        var originalActive=host.GetComponentsInChildren<Transform>(true).ToDictionary(t=>t.gameObject,t=>t.gameObject.activeSelf);
                        HeroInventory view=null;RectTransform liveRow=null,template=null;int rowBindings=0;
                        if(group.Key.EndsWith("/HeroInventory.prefab",StringComparison.Ordinal))
                        {
                            view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[]{host});
                            if(cases.Any(c=>(bool)c["bagRow"]))
                            {
                                var page=host.GetComponent<BindingMap>();template=(RectTransform)page.Require<GameObject>("bagRow").transform;var map=template.GetComponent<BindingMap>();
                                art=ScriptableObject.CreateInstance<HomeHeroArt>();var portrait=AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath("9202a49f69995d947b4cd2718f213774"));Assert.That(portrait,Is.Not.Null);
                                art.heroes=new[]{new HomeHeroArt.Hero{id="c1001",name="Skill geometry",element=map.Require<Image>("element").sprite,role=map.Require<Image>("role").sprite}};
                                var roster=page.Require<GameObject>("rosterRow").GetComponent<BindingMap>();art.star=roster.Require<Image>("baseStar").sprite;art.awakenedStar=roster.Require<Image>("awakenedStar").sprite;
                                var texts=(ILocaleService)Activator.CreateInstance(typeof(FilterSortLife).GetNestedType("Texts",BindingFlags.NonPublic),true);
                                var imageScope=global::AstralOath.Editor.TestCharacterArt.Scope(view.Root);
                                var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(imageScope);
                                var binder=new HeroInventoryBinder(view, art, imageArt,texts,_=>throw new InvalidOperationException("Geometry fixture forbids inventory requests."),()=>Task.CompletedTask);
                                typeof(HeroInventoryBinder).GetField("images",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(binder,new HeroArtImages(imageArt,imageScope));
                                var hero=new HeroInventoryItem{instanceId="SkillGeometry",templateId="c1001",level=1,stars=3};Set(binder,"snapshot",new HeroInventorySnapshot{heroes=new[]{hero}});Set(binder,"visible",new[]{hero});Set(binder,"screen",scope);
                                var scroll=page.Require<ScrollRect>("bagScroll");Activate(scroll.transform,host.transform);typeof(HeroInventoryBinder).GetProperty("Scroll",Hidden).SetValue(binder,scroll);
                                Canvas.ForceUpdateCanvases();Call(binder,"ResizeGridContent");Call(binder,"ShowCards");var cards=((IEnumerable)Field(binder,"bagCards")).Cast<object>().ToArray();Assert.That(cards.Length,Is.EqualTo(1));liveRow=(RectTransform)Field(cards[0],"Root");
                                Assert.That(liveRow.rect.height,Is.EqualTo(217.5f).Within(.003));
                                rowBindings=(int)typeof(RosterPageProbe).GetMethod("VerifyMap",Statics).Invoke(null,new object[]{template.GetComponent<BindingMap>(),liveRow.GetComponent<BindingMap>(),template,liveRow});
                            }
                        }
                        foreach(var c in cases.Where(c=>!(bool)c["identityOnlySource"]))
                        {
                            foreach(var active in originalActive)active.Key.SetActive(active.Value);
                            var original=Find(host.transform,(string)c["path"]);var target=(bool)c["bagRow"]?At(template,liveRow,original):original;
                            Activate(target,host.transform);bool isRoster=((string)c["path"]).StartsWith("HeroRoster/",StringComparison.Ordinal);
                            if(view!=null){Call(view,"FitInventoryLayout",isRoster);Call(view,"FitEquipmentLayout");}
                            canvas.Layer();LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)host.transform);Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)host.transform);Canvas.ForceUpdateCanvases();
                            Assert.That(((RectTransform)target.parent).rect.width,Is.GreaterThan(0),(string)c["key"]+" actual parent width");Assert.That(((RectTransform)target.parent).rect.height,Is.GreaterThan(0),(string)c["key"]+" actual parent height");
                            Assert.That(target.rect.width>0&&target.rect.height>0,Is.True,(string)c["key"]+" actual positive target size; no guessed parent");
                            var map=target.GetComponent<BindingMap>();Assert.That(map,Is.Not.Null);map.Validate();string family=(string)c["family"];
                            var snapshots=new JArray();var entry=new JObject{["key"]=(string)c["key"],["asset"]=group.Key,["path"]=(string)c["path"],["width"]=resolution.x,["height"]=resolution.y,["sourceGuid"]=(string)c["sourceGuid"],["sourceFileID"]=(string)c["sourceFileID"],["isolatedLayoutSeam"]=true,["originalActiveSelf"]=originalActive[original.gameObject],["factory"]=(bool)c["bagRow"]?"Actual HeroInventoryBinder.ShowCards and mapped original row BindingMap":"Actual saved page/parent layout and original instance override",["rowBindingReferences"]=rowBindings,["states"]=snapshots};
                            rows.Add(entry);
                            if(family=="NotificationBadge")
                            {
                                Capture("Original");var badge=new NotificationBadgeBinder(map);badge.Set(true);Canvas.ForceUpdateCanvases();Capture("Dot");badge.Set(false,9,15);Canvas.ForceUpdateCanvases();Capture("Level9");badge.Set(false,15,15);Canvas.ForceUpdateCanvases();Capture("Maximum15");
                            }
                            else if(family=="HeroSkillButton")
                            {
                                var skill=new HeroSkillButton(map);Capture("Original");skill.SetRank(9);Canvas.ForceUpdateCanvases();Capture("Rank9");
                            }
                            else{var round=new RoundActionButton();typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(round,new object[]{map.gameObject});Capture("Original");}
                            Save(file,result);
                            void Capture(string state)
                            {
                                var members=new JObject();
                                if(family=="HeroSkillButton"){members["icon"]=Measure(map.Require<Image>("icon").rectTransform);members["soul"]=Measure(map.Require<Image>("soul").rectTransform);members["enhancement"]=Measure((RectTransform)map.Require<BindingMap>("enhancement").transform);}
                                else if(family=="RoundActionButton"){members["icon"]=Measure(map.Require<Image>("icon").rectTransform);members["caption"]=Measure(map.Require<GameText>("caption").rectTransform);}
                                else{members["sourceGroup"]=Measure(map.Require<RectTransform>("sourceGroup"));foreach(string key in new[]{"mark","normalPlate","maximumPlate"})members[key]=Measure(map.Require<Image>(key).rectTransform);members["label"]=Measure(map.Require<GameText>("label").rectTransform);}
                                snapshots.Add(new JObject{["state"]=state,["root"]=Measure(target),["parent"]=Measure((RectTransform)target.parent),["members"]=members});
                            }
                            JObject Measure(RectTransform rect)
                            {
                                JArray V(Vector2 v)=>new JArray(v.x,v.y);var parent=rect.parent as RectTransform;var graphic=rect.GetComponent<Graphic>();
                                var m=new JObject{["size"]=V(rect.rect.size),["parentSize"]=parent?V(parent.rect.size):null,["parentLocalPivot"]=parent?V((Vector2)parent.InverseTransformPoint(rect.position)):null,["corners"]=new JArray(canvas.Corners(rect).Select(v=>(JToken)V(v))),["anchorMin"]=V(rect.anchorMin),["anchorMax"]=V(rect.anchorMax),["pivot"]=V(rect.pivot),["localScale"]=new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),["activeSelf"]=rect.gameObject.activeSelf,["activeInHierarchy"]=rect.gameObject.activeInHierarchy,["graphicEnabled"]=graphic?(JToken)graphic.enabled:null,["components"]=new JArray(rect.GetComponents<Component>().Where(x=>x).Select(x=>x.GetType().FullName))};
                                if(graphic)m["color"]=new JArray(graphic.color.r,graphic.color.g,graphic.color.b,graphic.color.a);
                                if(graphic is Image image){m["spriteGuid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(image.sprite));m["imageType"]=(int)image.type;m["preserveAspect"]=image.preserveAspect;m["raycast"]=image.raycastTarget;}
                                if(graphic is GameText text)m["text"]=new JObject{["value"]=text.text,["fontGuid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(text.font)),["materialGuid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(text.fontSharedMaterial)),["fontSize"]=text.fontSize,["fontSizeMin"]=text.fontSizeMin,["fontSizeMax"]=text.fontSizeMax,["autoSize"]=text.enableAutoSizing,["style"]=(int)text.fontStyle,["alignment"]=(int)text.alignment};
                                return m;
                            }
                        }
                    }
                    finally{scope.Dispose();Object.DestroyImmediate(host);if(art)Object.DestroyImmediate(art);}
                    yield return null;
                }
            }
            Assert.That(rows.Count,Is.EqualTo(260));Assert.That(identityOnly.Count,Is.EqualTo(3));foreach(var h in hashes)Assert.That(Hash(h.Key),Is.EqualTo(h.Value),"Numerical probe must never save source: "+h.Key);
            result["complete"]=true;Save(file,result);File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=file,["sha256"]=Hash(file)}.ToString());
            if(phase=="After")
            {
                string baseline=(string)JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")))["manifest"];
                Assert.That(Hash(baseline),Is.EqualTo("acb7352eef3ca47c7df724d6f4eaf621e27a13c15a9123ae6c1f060c778ad969"),"Keep complete actual260owner Before immutable.");
                Compare(result,JObject.Parse(File.ReadAllText(baseline)));
            }
        }
        static RectTransform Find(Transform root,string path)=>string.IsNullOrEmpty(path)?(RectTransform)root:root.Find(path) as RectTransform;
        static void Source(RectTransform rect,JToken c){var source=global::AstralOath.Editor.NamePrefabs.GetCorrespondingObjectFromOriginalSource(rect);if(!source)source=rect;Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long id),Is.True);Assert.That(guid,Is.EqualTo((string)c["sourceGuid"]));Assert.That(id.ToString(CultureInfo.InvariantCulture),Is.EqualTo((string)c["sourceFileID"]));}
        static RectTransform At(Transform template,Transform clone,Transform node)=>(RectTransform)typeof(RosterPageProbe).GetMethod("At",Statics).Invoke(null,new object[]{template,clone,node});
        static void Activate(Transform node,Transform root){for(var t=node;t;t=t.parent){t.gameObject.SetActive(true);if(t==root)break;}}
        static object Field(object target,string key)=>target.GetType().GetField(key,Hidden).GetValue(target);
        static void Set(object target,string key,object value)=>target.GetType().GetField(key,Hidden).SetValue(target,value);
        static object Call(object target,string key,params object[] values)=>target.GetType().GetMethod(key,Hidden).Invoke(target,values);
        static void Compare(JObject after,JObject before)
        {
            Assert.That((bool)before["complete"],Is.True);double maximum=0;
            foreach(var row in after["owners"])
            {
                var old=before["owners"].Single(x=>(string)x["key"]==(string)row["key"]&&(int)x["width"]==(int)row["width"]&&(int)x["height"]==(int)row["height"]);
                foreach(var state in row["states"]){var previous=old["states"].Single(x=>(string)x["state"]==(string)state["state"]);Near(state["root"],previous["root"]);Near(state["parent"],previous["parent"]);foreach(var member in ((JObject)state["members"]).Properties())Near(member.Value,previous["members"][member.Name]);}
            }
            Assert.That(maximum,Is.LessThanOrEqualTo(.003),"Every actual owner/instance override/member must retain node geometry; no font/glyph acceptance.");
            void Near(JToken a,JToken b)
            {
                foreach(string field in new[]{"size","parentSize","parentLocalPivot","corners","pivot","localScale"}){double[] Values(JToken x)=>x is JContainer c?c.DescendantsAndSelf().OfType<JValue>().Select(v=>(double)v).ToArray():Array.Empty<double>();var aa=Values(a[field]);var bb=Values(b[field]);Assert.That(aa.Length,Is.EqualTo(bb.Length));for(int i=0;i<aa.Length;i++)maximum=Math.Max(maximum,Math.Abs(aa[i]-bb[i]));}
                foreach(string key in new[]{"spriteGuid","imageType","preserveAspect","raycast","activeSelf","activeInHierarchy","graphicEnabled","color","text"})if(a[key]!=null)Exact(a[key],b[key],key);
            }
            void Exact(JToken a,JToken b,string key)
            {
                Assert.That(b,Is.Not.Null,key);
                if(a is JObject obj){Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EqualTo(obj.Properties().Select(p=>p.Name)),key);foreach(var p in obj.Properties())Exact(p.Value,b[p.Name],key+"/"+p.Name);}
                else if(a is JArray array){Assert.That(b.Count(),Is.EqualTo(array.Count),key);for(int i=0;i<array.Count;i++)Exact(array[i],b[i],key+"/"+i);}
                else if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer)Assert.That(a.Value<float>(),Is.EqualTo(b.Value<float>()),key);
                else Assert.That(JToken.DeepEquals(a,b),Is.True,key);
            }
        }
        static string Hash(string path){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-",string.Empty).ToLowerInvariant();}
        static void Save(string path,JObject value)=>File.WriteAllText(path,value.ToString(Formatting.None));
    }
}
#endif
