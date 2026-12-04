#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class CoreButtonProbe
    {
        const BindingFlags I=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        const string ScopeSha="2f19cfea91f1fd39d40beb7adc064fdc596915b15893e705f745ec200dba64cb",ReuseSha="197dd09146c5434f2701d1a9eb7e8dbe1a43202944bd5f6f2df122de63dd9efe";
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_CORE_BUTTON_QA");
        sealed class Labels:ILocaleService
        {public string TextLocale=>"zh-Hans";public string VoiceLocale=>"GeometryOnly";public event Action TextChanged{add{}remove{}}public void SelectText(string x){}public void SelectVoice(string x){}public string Resolve(string key)=>key;}
        static JObject Scope(){Assert.That(Path.IsPathRooted(Folder),Is.True);Assert.That(Hash(Path.Combine(Folder,"Scope.json")),Is.EqualTo(ScopeSha));return Read(Path.Combine(Folder,"Scope.json"));}
        [Test]public void FourOriginalConsumerRootsUseStandardSavedAxes()
        {
            var failures=new List<string>();foreach(var role in Scope()["targets"]){var source=AssetDatabase.LoadAssetAtPath<GameObject>((string)role["asset"]);var rect=Source(source,role);if(!Axis(rect.anchorMin.x,rect.anchorMax.x)||!Axis(rect.anchorMin.y,rect.anchorMax.y))failures.Add((string)role["nodePath"]);}Assert.That(failures,Is.Empty,"Only2Create+Draft1+Attendance1; labels/Password/Tower and21group excluded.");
        }
        [Test]public void NativeTmpNamesDoNotGrantRuntimeIdentity()
        {
            var fake=new GameObject("TMP SubMeshUI [TextMeshPro/Mobile/Distance Field +  1]",typeof(RectTransform));
            try{Assert.Throws<InvalidDataException>(()=>ID(fake.transform));}
            finally{Object.DestroyImmediate(fake);}
        }
        [Test]public void All16HistoricalLookupsRetainTheirExactOriginalViewportAndIdentity()
        {
            var scope=Scope();Assert.That(Hash(Path.Combine(Folder,"Reused.json")),Is.EqualTo(ReuseSha));var reuse=Read(Path.Combine(Folder,"Reused.json"));int queries=0,gaps=0;
            foreach(var ratio in Ratios(scope))foreach(var role in scope["targets"])
            {
                int w=(int)ratio[0],h=(int)ratio[1];if(w==2464&&h==1080&&(string)role["family"]!="Draft")continue;
                if((string)role["family"]=="Draft"&&w==3440&&h==1440){Assert.That(reuse["draftRoot44"].Any(f=>(int)f["width"]==w&&(int)f["height"]==h),Is.False);gaps++;continue;}
                HistoricalFrame(role,w,h,reuse);queries++;
            }
            Assert.That(queries,Is.EqualTo(16));Assert.That(gaps,Is.EqualTo(1));
        }
        [UnityTest,Timeout(180000)]public IEnumerator ActualNativeParentsAndFourButtonTreesThroughResize()
        {
            var scope=Scope();Assert.That(Hash(Path.Combine(Folder,"Reused.json")),Is.EqualTo(ReuseSha));var reuse=Read(Path.Combine(Folder,"Reused.json"));foreach(var p in ((JObject)reuse["sources"]).Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value));string phase=Environment.GetEnvironmentVariable("ASTRAL_CORE_BUTTON_PHASE")??"Before";Assert.That(new[]{"Before","After"},Does.Contain(phase));
            string file=Path.Combine(Folder,phase,"Geometry.json");Assert.That(File.Exists(file),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(file));var hashes=scope["targets"].Select(r=>(string)r["asset"]).Distinct().SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,Hash);var rows=new JArray();var checks=new JArray();var result=new JObject{["complete"]=false,["sourceHashes"]=JObject.FromObject(hashes),["rows"]=rows,["historicalChecks"]=checks,["method"]="Only4consumerroots/smalltrees. CreateactualArenaCreateRoomBinder.Open+realUIPanel scopedfade, submitthrows. DraftactualView.Attach/FitLayout and AttendanceactualView.Attach/FitCalendarLayout, nofullart/NPC/Binder claim. Reuse prior44actualDraftBinder and16actualAttendanceBinder rootrecords;48naturalCreate dialogparentrecords. NativeUGUI actualfourratios/default/safeinset/restored. NoAPI/economy/PNG/audio/forcedglyphmesh/FX.",["limits"]="Createold41measuredparent directly, notforeign2roots; thislightprobe records those2roots directly. Draft/Attendance newprobe is View/nativegeometry, originalnaturalBinder histories remain independent exactinputs. No21/all-button/14label/Tower scope."};Save(file,result);
            GameObject events=null;
            try
            {
                if(!EventSystem.current)events=new GameObject("CoreButtonEvents",typeof(EventSystem));
                foreach(var ratio in Ratios(scope))
                {
                    using var render=new AnchorRenderScope(new Vector2Int((int)ratio[0],(int)ratio[1]));render.Camera.enabled=false;var safe=AnchorRenderScope.Box(render.Root.transform,"CoreButtonSafe",Vector2.zero,Vector2.zero);SetSafe(false);
                    foreach(var group in scope["targets"].GroupBy(t=>(string)t["asset"]))
                    {
                        string asset=group.Key,family=(string)group.First()["family"];var source=AssetDatabase.LoadAssetAtPath<GameObject>(asset);var sourceRoles=group.ToDictionary(t=>(string)t["binding"],t=>Source(source,t));Pin(group,asset);using var life=new BindingScope(CancellationToken.None);GameObject clone=null;
                        if((int)ratio[0]==2464&&(int)ratio[1]==1080&&family!="Draft")continue;
                        try
                        {
                            SetSafe(false);clone=(GameObject)PrefabUtility.InstantiatePrefab(source,safe);clone.SetActive(false);foreach(var audio in clone.GetComponentsInChildren<AudioSource>(true)){audio.enabled=false;audio.mute=true;audio.Stop();}foreach(var button in clone.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                            UIBaseView view=family=="Create"?(UIBaseView)new ArenaCreateRoom():family=="Draft"?new ArenaDraft():new MerurinAttendance();typeof(UIBaseView).GetMethod("Attach",I).Invoke(view,new object[]{clone});int submissions=0;
                            if(family=="Create")
                            {
                                var create=(ArenaCreateRoom)view;var panels=new UIPanelBase.Panels(life.Token);var type=typeof(ArenaCreateRoom).Assembly.GetType("AstralOath.Client.Arena.ArenaCreateRoomBinder",true);Func<ArenaCreateRequest,CancellationToken,Task> submit=(_,__)=>{submissions++;throw new InvalidOperationException("No actual create request.");};var binder=Activator.CreateInstance(type,I,null,new object[]{create,new Labels(),submit,new Action(()=>{}),null},null);type.GetMethod("Open",I).Invoke(binder,new object[]{life,panels});yield return Await(panels.SetVisibleAsync(clone,true));
                            }
                            else{clone.SetActive(true);Fit(view,family);}
                            yield return Settle();Fit(view,family);yield return Settle();
                            foreach(string state in new[]{"Default","Resized","Restored"})
                            {
                                SetSafe(state=="Resized");Fit(view,family);yield return Settle();Fit(view,family);yield return Settle();
                                foreach(var role in group)
                                {
                                    var rect=At(source.transform,clone.transform,sourceRoles[(string)role["binding"]]);var mapRect=(RectTransform)clone.GetComponent<BindingMap>().Require<GameButton>((string)role["binding"]).transform;Assert.That(rect,Is.SameAs(mapRect));var parent=(RectTransform)rect.parent;Assert.That(parent.rect.width>0&&parent.rect.height>0&&rect.rect.width>0&&rect.rect.height>0,Is.True,(string)role["nodePath"]+"/actualPositiveParent");var tree=new JArray(rect.GetComponentsInChildren<RectTransform>(true).Select(r=>Node(render,r,clone.transform)));rows.Add(new JObject{["width"]=(int)ratio[0],["height"]=(int)ratio[1],["family"]=family,["state"]=state,["placement"]=role["key"].DeepClone(),["localAlias"]=role["localAlias"].DeepClone(),["parent"]=Box(render,parent),["tree"]=tree});
                                    if(state=="Default"&&!(family=="Draft"&&(int)ratio[0]==3440&&(int)ratio[1]==1440))Historical(role,render,rect,reuse,checks);
                                }
                                Assert.That(submissions,Is.Zero);Save(file,result);
                            }
                        }
                        finally{life.Dispose();if(clone)Object.DestroyImmediate(clone);}
                    }
                    void SetSafe(bool inset){safe.anchorMin=inset?new Vector2(.06f,.07f):Vector2.zero;safe.anchorMax=inset?new Vector2(.94f,.91f):Vector2.one;safe.offsetMin=safe.offsetMax=Vector2.zero;}
                }
                Assert.That(rows.Count,Is.EqualTo(51));Assert.That(checks.Count,Is.EqualTo(16));result["historicalCoverage"]="Original4viewport48rows remain. Extra actualDraft2464x1080 Default/Resized/Restored adds3rows and exact original44 Authored lookup. No original3440 Draft historical record exists; its3new rows are direct Before for futureAfter, without crossviewport projection.";foreach(var p in hashes)Assert.That(Hash(p.Key),Is.EqualTo(p.Value),"No persistent asset writes");result["complete"]=true;Save(file,result);if(phase=="After"){var original=Read(Path.Combine(Folder,"Before","Geometry.json"));Assert.That((bool)original["complete"],Is.True);Compare(original["rows"],rows,"rows");Compare(original["historicalChecks"],checks,"historicalChecks");}
            }
            finally{Save(file,result);if(events)Object.DestroyImmediate(events);}
        }
        static System.Collections.Generic.IEnumerable<JToken> Ratios(JObject scope)=>scope["ratios"].Concat(new JToken[]{new JArray(2464,1080)});
        static JToken HistoricalFrame(JToken role,int width,int height,JObject reuse)
        {
            string family=(string)role["family"];int oldHeight=family=="Create"&&width==1280&&height==1080?1024:height;
            var candidates=reuse[family=="Draft"?"draftRoot44":family=="Attendance"?"attendanceRoot16":"createParent48"].Where(f=>(int)f["width"]==width&&(int)f["height"]==oldHeight&&(family=="Attendance"?(int)f["claimed"]==0:(string)f["state"]==(family=="Draft"?"Authored":"Default"))).ToArray();
            Assert.That(candidates.Length,Is.EqualTo(1),family+"/historical exactviewport "+width+"x"+oldHeight);var frame=candidates[0];var source=AssetDatabase.LoadAssetAtPath<GameObject>((string)role["asset"]);var rect=Source(source,role);string guid=AssetDatabase.AssetPathToGUID((string)role["originAsset"]),uid=(string)role["fileID"];
            if(family=="Draft"){Assert.That(JToken.DeepEquals(frame["node"]["identity"],ID(rect)),Is.True);Assert.That(JToken.DeepEquals(frame["node"]["parent"]["identity"],ID(rect.parent)),Is.True);Assert.That((string)frame["node"]["instancePath"],Is.EqualTo(OriginalPath(rect,source.transform)));}
            else if(family=="Attendance"){Assert.That((string)frame["id"],Is.EqualTo("Boundary:Confirm"));Assert.That((string)frame["reference"],Is.EqualTo(guid+":"+uid));}
            else{Assert.That((string)frame["parent"]["id"],Is.EqualTo((string)ID(rect.parent)["fileID"]));Assert.That((string)frame["parent"]["path"],Is.EqualTo(PathOf(rect.parent,source.transform)));}
            return frame;
        }
        static string OriginalPath(Transform node,Transform root)=>node==root?"":OriginalPath(node.parent,root)+"/"+node.name+"["+node.GetSiblingIndex()+"]";
        static void Historical(JToken role,AnchorRenderScope render,RectTransform rect,JObject reuse,JArray checks)
        {
            string family=(string)role["family"];var size=render.Resolution;var parent=(RectTransform)rect.parent;
            if(family=="Draft")
            {
                var frame=HistoricalFrame(role,size.x,size.y,reuse);CompareRect(frame["node"]["root"],Box(render,rect),"reusedDraftActualRoot");CompareRect(frame["node"]["parent"],Box(render,parent),"reusedDraftActualParent");
            }
            else if(family=="Attendance")
            {
                var frame=HistoricalFrame(role,size.x,size.y,reuse);CompareArrayRect(frame["rect"],Box(render,rect),"reusedAttendanceActualRoot");CompareArrayRect(frame["parent"],Box(render,parent),"reusedAttendanceActualParent");
            }
            else
            {
                // Original narrowCreate was1280x1024, not1280x1080; only its actual
                // logical parent size is reusable for that different viewport.
                var frame=HistoricalFrame(role,size.x,size.y,reuse);Point(new Vector2((float)frame["parent"]["size"][0],(float)frame["parent"]["size"][1]),parent.rect.size,"reusedCreateActualParentSize");
            }
            checks.Add(new JObject{["width"]=size.x,["height"]=size.y,["placement"]=role["key"].DeepClone(),["family"]=family,["checked"]=family=="Create"?"Prioractualpositiveparentsize; newdirectrootcapture":"Prioractualroot+parentworldquads"});
        }
        static void Fit(UIBaseView view,string family)
        {if(family!="Create")view.GetType().GetMethod(family=="Draft"?"FitLayout":"FitCalendarLayout",I).Invoke(view,null);}
        static RectTransform Source(GameObject source,JToken role)
        {
            var rect=(RectTransform)source.GetComponent<BindingMap>().Require<GameButton>((string)role["binding"]).transform;Assert.That(PathOf(rect,source.transform),Is.EqualTo(((string)role["nodePath"]).Substring(source.name.Length+1)));var alias=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(rect,(string)role["asset"]);if(!alias&&AssetDatabase.GetAssetPath(rect)==(string)role["asset"])alias=rect;Assert.That(alias,Is.Not.Null);Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(alias,out string guid,out long uid),Is.True);Assert.That(guid,Is.EqualTo(AssetDatabase.AssetPathToGUID((string)role["asset"])));Assert.That(uid.ToString(),Is.EqualTo((string)role["localAlias"]));var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);var id=ID(original?original:rect);Assert.That((string)id["guid"],Is.EqualTo(AssetDatabase.AssetPathToGUID((string)role["originAsset"])));Assert.That((string)id["fileID"],Is.EqualTo((string)role["fileID"]));return rect;
        }
        static void Pin(IEnumerable<JToken> roles,string asset)
        {
            string raw=File.ReadAllText(asset).Replace("\r\n","\n");bool after=Environment.GetEnvironmentVariable("ASTRAL_CORE_BUTTON_PHASE")=="After";JObject receipt=null;string prior=null;
            if(after){string output=Environment.GetEnvironmentVariable("ASTRAL_CORE_BUTTON_GEN");var plan=Read(Path.Combine(output,"Plan.json"));int index=plan["paths"].Select((p,i)=>(p,i)).Single(x=>(string)x.p==asset).i;receipt=(JObject)plan["receipts"].Single(r=>(string)r["asset"]==asset);Assert.That(Hash(asset),Is.EqualTo((string)receipt["candidateSHA256"]));prior=File.ReadAllText(Path.Combine(output,"Before"+index+".prefab")).Replace("\r\n","\n");}
            foreach(var role in roles)
            {
                Assert.That(Hash(asset+".meta"),Is.EqualTo((string)role["metaSHA256"]));string pattern=@"(?ms)^--- !u!1001 &"+(string)role["rawInstance"]+@"\n.*?(?=^---|\z)";string doc=Regex.Match(raw,pattern).Value,old=after?Regex.Match(prior,pattern).Value:doc;Assert.That(HashBytes(Encoding.UTF8.GetBytes(old)),Is.EqualTo((string)role["rawDocumentSHA256"]));
                if(after)
                {
                    var command=receipt["commands"].Single(c=>(string)c["instance"]==(string)role["rawInstance"]);Assert.That((string)command["guid"],Is.EqualTo((string)role["rawGuid"]));Assert.That((string)command["target"],Is.EqualTo((string)role["rawTarget"]));string vectors=@"(?m)^    - target: \{fileID: "+(string)role["rawTarget"]+", guid: "+(string)role["rawGuid"]+@", type: 3\}\n      propertyPath: m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.[xy]\n      value:[^\n]*\n      objectReference: \{fileID: 0\}\n";Assert.That(Regex.Replace(doc,vectors,""),Is.EqualTo(Regex.Replace(old,vectors,"")),"All other exact consumer overrides preserved");
                }
            }
        }
        static void Compare(JToken a,JToken b,string label)
        {
            if(a is JObject obj)
            {
                Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),label);
                if(obj["size"]!=null&&obj["corners"]!=null){Point(new Vector2((float)a["size"]["x"],(float)a["size"]["y"]),new Vector2((float)b["size"]["x"],(float)b["size"]["y"]),label+"/size");for(int i=0;i<4;i++)Point(new Vector2((float)a["corners"][i]["x"],(float)a["corners"][i]["y"]),new Vector2((float)b["corners"][i]["x"],(float)b["corners"][i]["y"]),label+"/corner"+i);foreach(string k in new[]{"pivot","scale","rotation"})Compare(a[k],b[k],label+"/"+k);return;}
                foreach(var p in obj.Properties())Compare(p.Value,b[p.Name],label+"/"+p.Name);return;
            }
            if(a is JArray array){Assert.That(b.Count(),Is.EqualTo(array.Count),label);for(int i=0;i<array.Count;i++)Compare(array[i],b[i],label+"/"+i);return;}
            if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer)Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),label);else Assert.That(JToken.DeepEquals(a,b),Is.True,label);
        }
        static RectTransform At(Transform source,Transform clone,Transform rect)
        {if(rect==source)return (RectTransform)clone;var path=new Stack<Transform>();for(var r=rect;r!=source;r=r.parent)path.Push(r);while(path.Count>0){var r=path.Pop();clone=clone.GetChild(r.GetSiblingIndex());Assert.That(clone.name,Is.EqualTo(r.name));}return (RectTransform)clone;}
        static JObject Node(AnchorRenderScope render,RectTransform rect,Transform root)=>new JObject{["identity"]=ID(rect),["path"]=PathOf(rect,root),["activeSelf"]=rect.gameObject.activeSelf,["active"]=rect.gameObject.activeInHierarchy,["root"]=Box(render,rect),["parent"]=Box(render,(RectTransform)rect.parent),["style"]=Style(rect)};
        static JObject Box(AnchorRenderScope render,RectTransform rect)=>new JObject{["size"]=V(rect.rect.size),["corners"]=new JArray(render.Corners(rect).Select(v=>(JToken)V(v))),["min"]=V(rect.anchorMin),["max"]=V(rect.anchorMax),["position"]=V(rect.anchoredPosition),["delta"]=V(rect.sizeDelta),["pivot"]=V(rect.pivot),["scale"]=new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),["rotation"]=new JArray(rect.localRotation.x,rect.localRotation.y,rect.localRotation.z,rect.localRotation.w)};
        static JObject Style(RectTransform rect)
        {var j=new JObject();if(rect.TryGetComponent<Graphic>(out var g)){j["enabled"]=g.enabled;j["raycast"]=g.raycastTarget;j["color"]=new JArray(g.color.r,g.color.g,g.color.b,g.color.a);}if(rect.TryGetComponent<Image>(out var i)){j["sprite"]=ID(i.sprite);j["material"]=ID(i.material);j["type"]=(int)i.type;j["ppu"]=i.pixelsPerUnitMultiplier;j["preserveAspect"]=i.preserveAspect;}if(rect.TryGetComponent<GameText>(out var t)){j["font"]=ID(t.font);j["material"]=ID(t.fontSharedMaterial);j["size"]=t.fontSize;j["style"]=(int)t.fontStyle;j["text"]=t.text;j["spacing"]=t.characterSpacing;j["lineSpacing"]=t.lineSpacing;}if(rect.TryGetComponent<GameButton>(out var b)){j["interactable"]=b.interactable;j["transition"]=(int)b.transition;}return j;}
        static JToken ID(Object value)
        {if(!value)return JValue.CreateNull();if(value is Material material&&ReferenceEquals(material,Graphic.defaultGraphicMaterial))return new JObject{["builtin"]="Graphic.defaultGraphicMaterial",["shader"]=material.shader.name};var origin=PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);if(origin)value=origin;if(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long uid))return new JObject{["guid"]=guid,["fileID"]=uid.ToString()};if(value is RectTransform rect&&rect.TryGetComponent<TMP_SubMeshUI>(out var sub))return NativeTmpIdentity(rect,sub);throw new InvalidDataException("Expected original persistent identity: "+value.name);}
        static JObject NativeTmpIdentity(RectTransform rect,TMP_SubMeshUI sub)
        {
            // TMP creates these children in AddSubTextObject; identify the actual native
            // owner slot and resource graph, never a generated name or instance ID.
            var owner=rect.parent?rect.parent.GetComponent<TextMeshProUGUI>():null;
            Assert.That(owner,Is.Not.Null,"TMP submesh direct text parent");Assert.That(sub.textComponent,Is.SameAs(owner));
            Assert.That(rect.GetComponents<TMP_SubMeshUI>().Length,Is.EqualTo(1));
            var slots=(TMP_SubMeshUI[])typeof(TextMeshProUGUI).GetField("m_subTextObjects",I).GetValue(owner);
            var indices=Enumerable.Range(1,slots.Length-1).Where(i=>ReferenceEquals(slots[i],sub)).ToArray();
            Assert.That(indices.Length,Is.EqualTo(1),"Only native-owned TMP submesh slots accepted");int index=indices[0];
            var glyphs=new JArray();var info=owner.textInfo;
            // TMP_Text.m_materialReferences is static scratch state shared by other
            // texts. Only this owner's retained meshInfo is valid evidence here.
            Assert.That((int)typeof(TMP_SubMeshUI).GetField("m_materialReferenceIndex",I).GetValue(sub),Is.EqualTo(index));
            Assert.That(index,Is.LessThan(info.meshInfo.Length));Assert.That(info.meshInfo[index].material,Is.SameAs(sub.sharedMaterial));
            for(int c=0;c<info.characterCount;c++)
            {
                var character=info.characterInfo[c];if(character.materialReferenceIndex!=index)continue;
                if(character.elementType==TMP_TextElementType.Character)Assert.That(character.fontAsset,Is.SameAs(sub.fontAsset));
                else Assert.That(character.spriteAsset,Is.SameAs(sub.spriteAsset));
                glyphs.Add(new JObject{["characterIndex"]=c,["unicode"]=(int)character.character,["glyphIndex"]=character.textElement.glyph.index,["font"]=ID(character.fontAsset),["sprite"]=ID(character.spriteAsset)});
            }
            int atlas=-1;var texture=sub.sharedMaterial.GetTexture(ShaderUtilities.ID_MainTex);
            if(sub.fontAsset)
            {
                var atlases=sub.fontAsset.atlasTextures;var pages=Enumerable.Range(0,atlases.Length).Where(i=>ReferenceEquals(atlases[i],texture)).ToArray();
                Assert.That(pages.Length,Is.EqualTo(1),"Native submesh uses its actual font atlas");atlas=pages[0];
            }
            else Assert.That(texture,Is.SameAs(sub.spriteAsset.spriteSheet));
            if(sub.fallbackMaterial){Assert.That(sub.sharedMaterial,Is.SameAs(sub.fallbackMaterial));Assert.That(sub.fallbackSourceMaterial,Is.Not.Null);}
            else Assert.That(EditorUtility.IsPersistent(sub.sharedMaterial),Is.True,"Nonfallback submesh material must retain source identity");
            return new JObject{["kind"]="NativeTmpSubmesh",["owner"]=ID(owner.rectTransform),["siblingAddress"]=SiblingAddress(rect,owner.transform),["nativeSlot"]=index,["font"]=ID(sub.fontAsset),["sprite"]=ID(sub.spriteAsset),["fontMaterial"]=ID(sub.fontAsset?sub.fontAsset.material:null),["materialSource"]=ID(sub.fallbackMaterial?sub.fallbackSourceMaterial:sub.sharedMaterial),["ownerFont"]=ID(owner.font),["ownerMaterial"]=ID(owner.fontSharedMaterial),["shader"]=sub.sharedMaterial.shader.name,["atlasPage"]=atlas,["glyphOwnership"]=glyphs};
        }
        static string SiblingAddress(Transform node,Transform owner)
        {var parts=new Stack<int>();for(var current=node;current!=owner;current=current.parent){Assert.That(current,Is.Not.Null);parts.Push(current.GetSiblingIndex());}return string.Join("/",parts);}
        static string PathOf(Transform rect,Transform root)=>rect==root?"":rect.parent==root?rect.name:PathOf(rect.parent,root)+"/"+rect.name;
        static void CompareRect(JToken old,JToken current,string label){Point(new Vector2((float)old["size"]["x"],(float)old["size"]["y"]),new Vector2((float)current["size"]["x"],(float)current["size"]["y"]),label+"/size");for(int i=0;i<4;i++)Point(new Vector2((float)old["corners"][i]["x"],(float)old["corners"][i]["y"]),new Vector2((float)current["corners"][i]["x"],(float)current["corners"][i]["y"]),label+"/world");}
        static void CompareArrayRect(JToken old,JToken current,string label){Point(new Vector2((float)old["size"][0],(float)old["size"][1]),new Vector2((float)current["size"]["x"],(float)current["size"]["y"]),label+"/size");for(int i=0;i<4;i++)Point(new Vector2((float)old["world"][i][0],(float)old["world"][i][1]),new Vector2((float)current["corners"][i]["x"],(float)current["corners"][i]["y"]),label+"/world");}
        static void Point(Vector2 a,Vector2 b,string label)=>Assert.That(Vector2.Distance(a,b),Is.LessThanOrEqualTo(.003f),label);
        static JObject V(Vector2 v)=>new JObject{["x"]=v.x,["y"]=v.y};
        static bool Axis(float x,float y)=>x==y&&(x==0||x==.5f||x==1)||x==0&&y==1;
        static IEnumerator Await(Task task){while(!task.IsCompleted)yield return null;task.GetAwaiter().GetResult();}
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static JObject Read(string path)=>JObject.Parse(File.ReadAllText(path));
        static string Hash(string path)=>HashBytes(File.ReadAllBytes(path));
        static string HashBytes(byte[] data){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
        static void Save(string file,JObject data)=>File.WriteAllText(file,data.ToString(Newtonsoft.Json.Formatting.None));
    }
}
#endif
