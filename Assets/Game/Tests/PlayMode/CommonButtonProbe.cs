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
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class CommonButtonProbe
    {
        const string ScopeSha="6c2f6bce8c4443ff565cf9dbcb90a3057e7accb511ff1a177a0f303a673a20a4";
        const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
        const BindingFlags Statics=BindingFlags.NonPublic|BindingFlags.Static;
        readonly Dictionary<Object,string> identities=new Dictionary<Object,string>();
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_COMMON_BUTTON_QA");
        static readonly string[] MemberIds={"8949492793430205776","8428230972827397225","7024617306070921131","1842888605740086899","2362528017543857363","7671400822879906899"};
        static JObject Contract(){Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);string file=Path.Combine(Folder,"Scope.json");Assert.That(Hash(file),Is.EqualTo(ScopeSha));return JObject.Parse(File.ReadAllText(file));}
        string Identity(Object value)
        {
            if(identities.TryGetValue(value,out string cached))return cached;
            var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);if(!original)original=value;
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id),Is.True,value.name);
            string key=guid+":"+id.ToString(CultureInfo.InvariantCulture);identities.Add(value,key);return key;
        }
        string SourceId(Object value)=>Identity(value).Split(':')[1];
        static RectTransform Rect(Object value)=>(RectTransform)(value is GameObject go?go.transform:((Component)value).transform);

        [Test]
        public void SixDefaultStyleMembersExpressStandardSemanticAnchors()
        {
            identities.Clear();Contract();
            foreach(var style in new[]{"Gold","RoundedGold","GreenCost","Check"})
            {
                string asset="Assets/Game/Common/Res/Prefab/Styles/"+style+"/"+(style.EndsWith("Gold",StringComparison.Ordinal)?"CancelButton":"ConfirmButton")+".prefab";
                var map=AssetDatabase.LoadAssetAtPath<GameObject>(asset).GetComponent<BindingMap>();
                string[] keys=style=="GreenCost"?new[]{"costIcon","cost","costPlate"}:style=="Check"?new[]{"checkFrame"}:new[]{"label"};
                foreach(string key in keys){var r=Rect(map.Require<Object>(key));foreach(float n in new[]{r.anchorMin.x,r.anchorMin.y,r.anchorMax.x,r.anchorMax.y})Assert.That(n==0||n==.5f||n==1,Is.True,style+"/"+key+" default source anchor");}
            }
        }

        [Test]
        public void LocalCaptionAndPriceOwnersAreExcludedBeforeActivation()
        {
            Contract();const string home="Assets/Game/Modules/Home/Res/Prefab/";const string arena="Assets/Game/Modules/Arena/Res/Prefab/";
            var replay=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab").GetComponent<BindingMap>();foreach(string key in new[]{"previousTurn","previous","pause","next","nextTurn"})Excluded(replay.Require<GameButton>(key));
            Excluded(AssetDatabase.LoadAssetAtPath<GameObject>(home+"EquipmentReview.prefab").GetComponent<BindingMap>().Require<GameButton>("refresh"));
            var tower=AssetDatabase.LoadAssetAtPath<GameObject>(arena+"ArenaTower.prefab").GetComponent<BindingMap>();var start=tower.Require<GameObject>("overlay").GetComponent<BindingMap>().Require<GameButton>("confirm");Excluded(start);
            foreach(var local in new[]{("costPlate",new Vector2(-80.136f,-1.35f),new Vector2(127.764f,65.34f)),("costIcon",new Vector2(-144.396f,1.782f),new Vector2(77.868f,80.676f)),("cost",new Vector2(-72.765f,-.54f),new Vector2(92.61f,75.6f))})
            {
                var price=Rect(start.GetComponent<BindingMap>().Require<Object>(local.Item1));Assert.That(price.anchorMin,Is.EqualTo(Vector2.one*.5f));Assert.That(price.anchorMax,Is.EqualTo(Vector2.one*.5f));Assert.That(Vector2.Distance(price.anchoredPosition,local.Item2),Is.LessThanOrEqualTo(.003f),"Explicit local price must deserialize its original378x108 frame before activation: "+local.Item1);Assert.That(Vector2.Distance(price.sizeDelta,local.Item3),Is.LessThanOrEqualTo(.003f),"Explicit local price must never inherit changed default source sizes: "+local.Item1);
            }
            var parent=new GameObject("DefaultOwnerFixture",typeof(RectTransform));parent.SetActive(false);
            try
            {
                var root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/Styles/Gold/CancelButton.prefab"),parent.transform);var owner=root.GetComponent<ButtonDefaultLayout>();owner.ReleaseDefault();var label=root.GetComponent<BindingMap>().Require<GameText>("label").rectTransform;label.anchorMin=label.anchorMax=Vector2.one*.5f;label.anchoredPosition=new Vector2(17,-11);label.sizeDelta=new Vector2(79,31);owner.SetLayoutHorizontal();parent.SetActive(true);((RectTransform)root.transform).sizeDelta*=1.5f;owner.SetLayoutVertical();
                Assert.That(label.anchorMin,Is.EqualTo(Vector2.one*.5f));Assert.That(label.anchorMax,Is.EqualTo(Vector2.one*.5f));Assert.That(label.anchoredPosition,Is.EqualTo(new Vector2(17,-11)));Assert.That(label.sizeDelta,Is.EqualTo(new Vector2(79,31)),"Explicit foreign ownership must survive enable/resize/layout order without inspecting anchors");
            }
            finally{Object.DestroyImmediate(parent);}
            void Excluded(GameButton button){var owner=button.GetComponent<ButtonDefaultLayout>();Assert.That(owner,Is.Not.Null,button.name);Assert.That(owner.OwnsDefault,Is.False,"Foreign instance must deserialize its explicit ownership before any OnEnable/layout write: "+button.name);}
        }

        [Test]
        public void InactiveRecordPrototypePublishesItsActualDefaultCaptionWidth()
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab").GetComponent<BindingMap>().Require<GameObject>("row");var holder=new GameObject("RecordCaptionFixture",typeof(RectTransform));
            try
            {
                var parent=(RectTransform)holder.transform;var row=Object.Instantiate(source,parent,false);row.SetActive(false);var controller=row.GetComponent<RecordsLayout>();Assert.That(controller,Is.Not.Null);
                foreach(float width in new[]{1536f,1774.08f})
                {
                    parent.sizeDelta=new Vector2(width,0);controller.SetLayoutHorizontal();var map=row.GetComponent<BindingMap>();var button=map.Require<GameButton>("result");var label=button.GetComponent<BindingMap>().Require<GameText>("label").rectTransform;
                    Assert.That(row.activeSelf,Is.False);Assert.That(((RectTransform)row.transform).rect.height,Is.EqualTo(0));Assert.That(label.rect.width,Is.EqualTo(((RectTransform)button.transform).rect.width*.94f).Within(.003f),"The actual row controller must publish inactive child geometry without OnEnable or a fake positive row height");
                }
            }
            finally{Object.DestroyImmediate(holder);}
        }

        [UnityTest,Timeout(240000)]
        public IEnumerator ActualDefaultAndOverriddenButtonMembersKeepFourRatioGeometry()
        {
            identities.Clear();Assert.That(Application.isPlaying,Is.True);var spec=Contract();string phase=Environment.GetEnvironmentVariable("ASTRAL_COMMON_BUTTON_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);
            string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);
            var pins=new JObject();foreach(var check in spec["checks"]){string asset=(string)check["asset"];pins[asset]=Hash(asset);pins[asset+".meta"]=Hash(asset+".meta");if(phase=="Before"&&(bool)check["strictSource"])Assert.That(Hash(asset),Is.EqualTo((string)check["sha256"]),asset);Assert.That(Hash(asset+".meta"),Is.EqualTo((string)check["metaSha256"]));File.WriteAllBytes(Path.Combine(run,(string)check["freezeName"]),File.ReadAllBytes(asset));File.WriteAllBytes(Path.Combine(run,(string)check["freezeName"]+".meta"),File.ReadAllBytes(asset+".meta"));}
            var owners=new JArray();var result=new JObject{["phase"]=phase,["complete"]=false,["scopeSha256"]=ScopeSha,["sourcePins"]=pins,["owners"]=owners,["method"]="Complete actual saved hosts, original nested instance overrides, source GUID/fileID and full sibling-index/component/BindingMap mapping. HeroInventory.Attach/FitInventoryLayout/FitEquipmentLayout and existing native layouts. Hidden entrances are explicitly isolated layout seams, not natural gameplay openings. Native Records row clone uses its original LayoutElement/VLG; H0 source template is retained separately. No business Binder Open, networking, onClick, audio, screenshot, forced mesh/glyph, catalog/HomeHeroArt or skeleton upload. Existing selected/press/disabled feedback only; no alpha/interactable parent override. Blue defaults and every local label/price/HLG are observed boundaries."};string manifest=Path.Combine(run,phase+".json");Save();GameObject events=null;
            try
            {
                if(!EventSystem.current)events=new GameObject("ButtonProbeEvents",typeof(EventSystem));
                foreach(var ratio in spec["ratios"])
                {
                    using var canvas=new AnchorRenderScope(new Vector2Int((int)ratio[0],(int)ratio[1]));canvas.Camera.enabled=false;int eligible=0;
                    foreach(var check in spec["checks"])
                    {
                        string asset=(string)check["asset"];Progress(asset,"LoadSavedHost",(int)ratio[0]);var saved=AssetDatabase.LoadAssetAtPath<GameObject>(asset);Assert.That(saved,Is.Not.Null,asset);var sourceMembers=saved.GetComponentsInChildren<RectTransform>(true).Where(r=>MemberIds.Contains(SourceId(r))).ToArray();
                        var roots=sourceMembers.Select(r=>r.GetComponentInParent<GameButton>(true)).Where(b=>b).Distinct().ToArray();var expected=spec["targets"].Where(t=>(string)t["asset"]==asset).ToArray();
                        var selected=sourceMembers.Where(r=>expected.Any(t=>(string)t["path"]==PathOf(r,saved.transform)&&(string)t["fileID"]==SourceId(r))).ToArray();Assert.That(selected.Length,Is.EqualTo(expected.Length),asset+" full exact saved target identities");eligible+=selected.Length;
                        var safe=AnchorRenderScope.Box(canvas.Root.transform,"ButtonSafe",Vector2.zero,Vector2.zero);safe.anchorMin=Vector2.zero;safe.anchorMax=Vector2.one;safe.offsetMin=safe.offsetMax=Vector2.zero;
                        Progress(asset,"InstantiateAndMap",(int)ratio[0]);var host=(GameObject)PrefabUtility.InstantiatePrefab(saved,safe);Silent(host);HeroInventory view=null;var mapping=new Dictionary<Transform,RectTransform>();
                        RectTransform Mapped(Transform node){if(mapping.TryGetValue(node,out var known))return known;var mapped=At(saved.transform,host.transform,node);mapping.Add(node,mapped);return mapped;}
                        try
                        {
                            int refs=0;foreach(var map in saved.GetComponentsInChildren<BindingMap>(true)){var target=Mapped(map.transform);refs+=VerifyMap(map,target.GetComponent<BindingMap>(),saved.transform,host.transform);}
                            if(asset.EndsWith("/HeroInventory.prefab",StringComparison.Ordinal)){view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[]{host});}
                            var active=host.GetComponentsInChildren<Transform>(true).ToDictionary(t=>t.gameObject,t=>t.gameObject.activeSelf);
                            foreach(var originalButton in roots)
                            {
                                foreach(var pair in active)pair.Key.SetActive(pair.Value);
                                var root=Mapped(originalButton.transform);var button=root.GetComponent<GameButton>();var sourceRows=sourceMembers.Where(r=>r.GetComponentInParent<GameButton>(true)==originalButton).ToArray();var memberRects=sourceRows.ToDictionary(r=>r,r=>Mapped(r));
                                GameObject recordTemplate=null;bool nativePrototype=false;if(asset.EndsWith("/BattleRecords.prefab",StringComparison.Ordinal)){recordTemplate=saved.GetComponent<BindingMap>().Require<GameObject>("row");nativePrototype=originalButton.transform.IsChildOf(recordTemplate.transform);}
                                if(nativePrototype)Activate(Mapped(recordTemplate.transform).parent,host.transform);else Activate(root,host.transform);Fit();canvas.Layer();yield return Settle();
                                var states=new JArray();var entry=new JObject{["asset"]=asset,["sourceButtonIdentity"]=Identity(originalButton),["address"]=Address(originalButton.transform,saved.transform),["path"]=PathOf(originalButton.transform,saved.transform),["width"]=(int)ratio[0],["height"]=(int)ratio[1],["bindingReferencesVerified"]=refs,["originalActiveSelf"]=active[root.gameObject],["isolatedLayoutSeam"]=true,["inactiveNativePrototypeRetained"]=nativePrototype,["members"]=new JArray(sourceRows.Select(r=>new JObject{["sourceIdentity"]=Identity(r),["address"]=Address(r,saved.transform),["path"]=PathOf(r,saved.transform),["eligibleDefault"]=selected.Contains(r)})),["states"]=states};owners.Add(entry);
                                bool interactable=button.interactable;var imageChecks=button.GetComponent<BindingMap>();Image checkImage=null;if(imageChecks){var data=new SerializedObject(imageChecks);var entries=data.FindProperty("entries");for(int i=0;i<entries.arraySize;i++){var item=entries.GetArrayElementAtIndex(i);if(item.FindPropertyRelative("key").stringValue=="check")checkImage=item.FindPropertyRelative("component").objectReferenceValue as Image;}}
                                Capture("Original");
                                bool checkedBefore=checkImage&&checkImage.enabled;EventSystem.current.SetSelectedGameObject(button.gameObject);if(checkImage)checkImage.enabled=true;yield return Settle();Capture("Selected");
                                var pointer=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left};button.OnPointerDown(pointer);yield return Settle();Capture("Pressed");button.OnPointerUp(pointer);EventSystem.current.SetSelectedGameObject(null);if(checkImage)checkImage.enabled=checkedBefore;yield return Settle();Capture("Released");
                                button.interactable=false;yield return Settle();Capture("Disabled");button.interactable=interactable;yield return Settle();Capture("Restored");
                                safe.offsetMin=new Vector2(31,27);safe.offsetMax=new Vector2(-47,-19);Fit();yield return Settle();Capture("SafeInset");safe.offsetMin=safe.offsetMax=Vector2.zero;Fit();yield return Settle();Capture("ResizeRestored");
                                if(asset.EndsWith("/BattleRecords.prefab",StringComparison.Ordinal))
                                {
                                    var template=saved.GetComponent<BindingMap>().Require<GameObject>("row");if(originalButton.transform.IsChildOf(template.transform))
                                    {
                                        var liveTemplate=Mapped(template.transform);var scroll=host.GetComponent<BindingMap>().Require<ScrollRect>("list");Assert.That(liveTemplate.parent,Is.SameAs(scroll.content));var clone=Object.Instantiate(liveTemplate.gameObject,scroll.content,false);clone.SetActive(true);Silent(clone);
                                        try
                                        {
                                            // ListAsync completes this same ScrollRect lifecycle after creating its rows.
                                            scroll.verticalNormalizedPosition=1;scroll.velocity=Vector2.zero;LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);yield return Settle();
                                            var cloneButton=At(template.transform,clone.transform,originalButton.transform).GetComponent<GameButton>();var fields=new JArray();foreach(var r in sourceRows)fields.Add(new JObject{["sourceIdentity"]=Identity(r),["rect"]=Measure(At(template.transform,clone.transform,r))});
                                            var element=clone.GetComponent<LayoutElement>();var layout=scroll.content.GetComponent<VerticalLayoutGroup>();var fitter=scroll.content.GetComponent<ContentSizeFitter>();
                                            entry["nativeRowClone"]=new JObject{["root"]=Measure((RectTransform)clone.transform),["button"]=Measure((RectTransform)cloneButton.transform),["content"]=Measure(scroll.content),["viewport"]=Measure(scroll.viewport),["members"]=fields,["bindingsVerified"]=VerifyMap(template.GetComponent<BindingMap>(),clone.GetComponent<BindingMap>(),template.transform,clone.transform),["nativeDriver"]=new JObject{["elementPreferred"]=element.preferredHeight,["elementMin"]=element.minHeight,["elementIgnore"]=element.ignoreLayout,["vlgActive"]=layout.isActiveAndEnabled,["vlgControlHeight"]=layout.childControlHeight,["vlgPreferred"]=layout.preferredHeight,["fitterActive"]=fitter.isActiveAndEnabled,["fitterVertical"]=(int)fitter.verticalFit,["activeChain"]=new JArray(Chain(clone.transform).Select(t=>new JObject{["name"]=t.name,["activeSelf"]=t.gameObject.activeSelf,["active"]=t.gameObject.activeInHierarchy}))},["seam"]="Real prototype clone, original LayoutElement/VLG/Fitter and actual Binder top-scroll lifecycle; explicit native content rebuild, no row width/height assignment, no data fill/gameplay claim"};
                                            Assert.That(element.preferredHeight,Is.EqualTo(162).Within(.003));Assert.That(((RectTransform)clone.transform).rect.height,Is.EqualTo(element.preferredHeight).Within(.003),"Original native LayoutElement/VLG must finish before clone sampling; never set a row height to satisfy this check");
                                        }
                                        finally{Object.DestroyImmediate(clone);}
                                    }
                                }
                                void Fit(){if(view!=null){typeof(HeroInventory).GetMethod("FitInventoryLayout",Hidden).Invoke(view,new object[]{false});typeof(HeroInventory).GetMethod("FitEquipmentLayout",Hidden).Invoke(view,Array.Empty<object>());}}
                                void Capture(string state)
                                {
                                    var members=new JArray();foreach(var r in sourceRows)members.Add(new JObject{["sourceIdentity"]=Identity(r),["address"]=Address(r,saved.transform),["rect"]=Measure(memberRects[r])});
                                    var layouts=new JArray(root.GetComponentsInChildren<HorizontalLayoutGroup>(true).Select(l=>new JObject{["address"]=Address(l.transform,host.transform),["enabled"]=l.enabled,["spacing"]=l.spacing,["padding"]=new JArray(l.padding.left,l.padding.right,l.padding.top,l.padding.bottom),["controlWidth"]=l.childControlWidth,["controlHeight"]=l.childControlHeight,["forceWidth"]=l.childForceExpandWidth,["forceHeight"]=l.childForceExpandHeight}));
                                    states.Add(new JObject{["state"]=state,["root"]=Measure(root),["parent"]=Measure((RectTransform)root.parent),["safe"]=Measure(safe),["members"]=members,["captionLayouts"]=layouts,["interactable"]=button.interactable,["effectiveInteractable"]=button.IsInteractable(),["selected"]=EventSystem.current.currentSelectedGameObject==button.gameObject,["checkEnabled"]=checkImage?(JToken)checkImage.enabled:null});
                                }
                            }
                        }
                        finally{Save();Progress(asset,"HostCheckpointSaved",(int)ratio[0]);Object.DestroyImmediate(host);Object.DestroyImmediate(safe.gameObject);}
                        yield return null;
                    }
                    Assert.That(eligible,Is.EqualTo((int)spec["expectedEligibleSavedTargets"]),"Default scope does not include Replay/Tower/Directory local overrides.");
                }
            }
            finally{if(events)Object.DestroyImmediate(events);}
            foreach(var pin in pins.Properties())Assert.That(Hash(pin.Name),Is.EqualTo((string)pin.Value),"Read-only node probe must not save any source");result["complete"]=true;Save();if(phase=="After"){string before=(string)JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")))["manifest"];Assert.That(Hash(before),Is.EqualTo("40435772c5bee37e8a9398620950f5a1b31794e6a28d996105a1bb169a3b3bc9"));Compare(result,JObject.Parse(File.ReadAllText(before)));Save();}File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString());
            void Save()=>File.WriteAllText(manifest,result.ToString(Formatting.None));
            void Progress(string asset,string stage,int width)=>File.WriteAllText(Path.Combine(run,"Progress.json"),new JObject{["asset"]=asset,["stage"]=stage,["width"]=width,["owners"]=owners.Count,["utc"]=DateTime.UtcNow.ToString("O",CultureInfo.InvariantCulture)}.ToString(Formatting.None));
            JObject Measure(RectTransform rect)
            {
                var parent=rect.parent as RectTransform;var graphic=rect.GetComponent<Graphic>();var surface=rect.GetComponentInParent<Canvas>(true);var camera=surface?surface.worldCamera:null;var corners=new Vector3[4];rect.GetWorldCorners(corners);var row=new JObject{["size"]=V(rect.rect.size),["parentSize"]=parent?V(parent.rect.size):null,["parentLocalPivot"]=parent?V((Vector2)parent.InverseTransformPoint(rect.position)):null,["corners"]=new JArray(corners.Select(p=>(JToken)V(RectTransformUtility.WorldToScreenPoint(camera,p)))),["pivot"]=V(rect.pivot),["scale"]=new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),["rotation"]=new JArray(rect.localRotation.x,rect.localRotation.y,rect.localRotation.z,rect.localRotation.w),["anchorMin"]=V(rect.anchorMin),["anchorMax"]=V(rect.anchorMax),["activeSelf"]=rect.gameObject.activeSelf,["active"]=rect.gameObject.activeInHierarchy,["zeroParent"]=parent&&(parent.rect.width<=0||parent.rect.height<=0),["graphicEnabled"]=graphic?(JToken)graphic.enabled:null};
                if(graphic)row["tint"]=new JArray(graphic.color.r,graphic.color.g,graphic.color.b,graphic.color.a);if(graphic is Image image){row["spriteGuid"]=GuidOf(image.sprite);row["overrideGuid"]=GuidOf(image.overrideSprite);row["type"]=(int)image.type;row["raycast"]=image.raycastTarget;}if(graphic is GameText text)row["text"]=new JObject{["value"]=text.text,["fontGuid"]=GuidOf(text.font),["materialGuid"]=GuidOf(text.fontSharedMaterial),["size"]=text.fontSize,["style"]=(int)text.fontStyle,["alignment"]=(int)text.alignment};return row;
            }
        }
        static void Compare(JObject after,JObject before)
        {
            Assert.That((bool)before["complete"],Is.True);double maximum=0;string worst="";var a=(JArray)after["owners"];var b=(JArray)before["owners"];Assert.That(a.Count,Is.EqualTo(b.Count));
            for(int i=0;i<a.Count;i++)Walk(a[i],b[i],i.ToString(CultureInfo.InvariantCulture));after["maximumAxisError"]=maximum;after["maximumAt"]=worst;Assert.That(maximum,Is.LessThanOrEqualTo(.003),worst);
            void Walk(JToken x,JToken y,string where){if(x is JObject obj){foreach(var p in obj.Properties()){if(p.Name=="anchorMin"||p.Name=="anchorMax")continue;Walk(p.Value,y[p.Name],where+"/"+p.Name);}return;}if(x is JArray array){Assert.That(array.Count,Is.EqualTo(y.Count()),where);for(int j=0;j<array.Count;j++)Walk(array[j],y[j],where+"/"+j);return;}if(x.Type==JTokenType.Float||y.Type==JTokenType.Float){double delta=Math.Abs((double)x-(double)y);if(delta>maximum){maximum=delta;worst=where;}}else Assert.That(x.ToString(Formatting.None),Is.EqualTo(y.ToString(Formatting.None)),where);}
        }
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static IEnumerable<Transform> Chain(Transform t){for(;t;t=t.parent)yield return t;}
        static void Activate(Transform node,Transform stop){for(var t=node;t;t=t.parent){t.gameObject.SetActive(true);if(t==stop)break;}}
        static void Silent(GameObject root){foreach(var b in root.GetComponentsInChildren<GameButton>(true))b.FeedbackSound=GameUiFeedback.Sound.Silent;foreach(var a in root.GetComponentsInChildren<AudioSource>(true)){a.playOnAwake=false;a.Stop();a.clip=null;a.mute=true;}}
        static JArray Address(Transform t,Transform root){var a=new Stack<int>();for(;t!=root;t=t.parent)a.Push(t.GetSiblingIndex());return new JArray(a);}
        static string PathOf(Transform t,Transform root){var a=new Stack<string>();for(;t&&t!=root;t=t.parent)a.Push(t.name);a.Push(root.name);return string.Join("/",a);}
        static RectTransform At(Transform saved,Transform clone,Transform node)=>node==saved?(RectTransform)clone:(RectTransform)typeof(RosterPageProbe).GetMethod("At",Statics).Invoke(null,new object[]{saved,clone,node});
        static int VerifyMap(BindingMap a,BindingMap b,Transform saved,Transform clone)=>(int)typeof(RosterPageProbe).GetMethod("VerifyMap",Statics).Invoke(null,new object[]{a,b,saved,clone});
        static JArray V(Vector2 v)=>new JArray(v.x,v.y);
        static string GuidOf(Object value)=>value?AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(value)):null;
        static string Hash(string file){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(file))).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
