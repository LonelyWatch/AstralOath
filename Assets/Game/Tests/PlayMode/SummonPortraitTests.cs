#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.Skeletons;
using AstralOath.Client.Summon;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SummonPortraitTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        [UnityTest,Timeout(90000)] public IEnumerator RaviPosterKeepsVisibleHairInsideTheActualPortraitCamera()=>Check("c1019",true);
        [UnityTest,Timeout(90000)] public IEnumerator IseriaPosterKeepsTheSameSourceScaleAndFacePosition()=>Check("c1024",false);

        // 无参数。返回宽屏实际立绘取景验证过程，允许发梢延伸到屏幕以外。
        [UnityTest,Timeout(90000)] public IEnumerator KisePosterCoversTheWideViewport()=>Check("c1006",false);

        static IEnumerator Check(string id,bool assertCoverage)
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_RAVI_POSTER_QA");
            if(string.IsNullOrWhiteSpace(output))output=Path.GetFullPath(".artifacts/RankFix/Ravi"+Guid.NewGuid().ToString("N"));
            output=Path.Combine(output,id);Assert.That(Directory.Exists(output),Is.False);Directory.CreateDirectory(output);
            var observations=new JArray();
            var clipping=new List<string>();
            var report=new JObject{["status"]="Running",["hero"]=id,["method"]="Actual saved SummonWindow and SummonWindowBinder featuredPortrait; narrow source hero references. Optional skill catalog is empty to keep the reported poster visible. No CUTIN substitute, login or API/economy calls.",["observations"]=observations};
            void Save()=>File.WriteAllText(Path.Combine(output,"Receipt.json"),report.ToString());
            Save();
            var heroes=ScriptableObject.CreateInstance<HomeHeroArt>();heroes.heroes=new[]{Hero(id)};
            var artifact=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var presentation=ScriptableObject.CreateInstance<SummonPresentation>();
            string authored=File.ReadAllText("Assets/Game/Modules/Summon/Res/Presentation/SummonPresentation.asset");
            string shaderGuid=Regex.Match(authored,@"(?m)^  composite:.*?guid: ([a-f0-9]{32})").Groups[1].Value;
            var shader=UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(UnityEditor.AssetDatabase.GUIDToAssetPath(shaderGuid));
            var cues=Regex.Matches(authored,@"(?m)^  - id: (Theme|Ceremony)\r?\n    clip:.*?guid: ([a-f0-9]{32})").Cast<Match>()
                .Select(match=>new SummonPresentation.Cue{id=match.Groups[1].Value,clip=UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(UnityEditor.AssetDatabase.GUIDToAssetPath(match.Groups[2].Value))}).ToArray();
            Assert.That(cues.Select(cue=>cue.id),Is.EquivalentTo(new[]{"Theme","Ceremony"}));
            Assert.That(cues.All(cue=>cue.clip),Is.True);
            presentation.Configure(Array.Empty<SummonPresentation.Phase>(),cues,shader);
            try
            {
                foreach(var size in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(1280,1024)})
                {
                    using var render=new AnchorRenderScope(size);
                    using var scope=new BindingScope(default);
                    var assets=new Assets();var registry=new UIViewRegistry();registry.Register<SummonWindow>();
                    var create=registry.CreateAsync<SummonWindow>(assets,render.Root.transform,scope);
                    while(!create.IsCompleted)yield return null;
                    var view=create.GetAwaiter().GetResult();var map=view.Root.GetComponent<BindingMap>();
                    foreach(var source in view.Root.GetComponentsInChildren<AudioSource>(true))source.mute=true;
                    using var api=new SummonApi(new Uri("http://127.0.0.1:1"),_=>throw new InvalidOperationException("No account/API call is allowed in this fixture."),scope.Token);
                    var binder=new SummonWindowBinder(view, api, heroes, global::AstralOath.Editor.TestCharacterArt.Open(view.Root),artifact,presentation,assets,new Labels(),()=>Task.CompletedTask);
                    var state=new SummonState{banners=new[]{new SummonBanner{id="qa-pickup",title="Pickup",featuredHero=id,bookmarksPerDraw=5,entries=Array.Empty<SummonEntry>()}},
                        wishHeroes=Array.Empty<string>(),wishArtifacts=Array.Empty<string>(),wishHeroCandidates=Array.Empty<string>(),wishArtifactCandidates=Array.Empty<string>(),ownedWishIds=Array.Empty<string>()};
                    var open=binder.OpenAsync(scope,state);while(!open.IsCompleted)yield return null;open.GetAwaiter().GetResult();
                    render.Layer();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                    var portrait=(HeroRosterPortrait)typeof(SummonWindowBinder).GetField("featuredPortrait",Private).GetValue(binder);
                    var player=(ISkeletonPlayer)typeof(HeroRosterPortrait).GetField("player",Private).GetValue(portrait);
                    var camera=(Camera)typeof(HeroRosterPortrait).GetField("camera",Private).GetValue(portrait);
                    var image=map.Require<RawImage>("upPortrait");
                    var surface=image.rectTransform;
                    var panel=(RectTransform)surface.parent;
                    Assert.That(surface.rect.width,Is.GreaterThanOrEqualTo(panel.rect.width+2f*Mathf.Abs(surface.anchoredPosition.x)-.2f),size.ToString());
                    Assert.That(camera.aspect,Is.EqualTo(surface.rect.width/surface.rect.height).Within(.001f),size.ToString());
                    var bounds=new Vector3[4];
                    surface.GetWorldCorners(bounds);
                    Assert.That(panel.InverseTransformPoint(bounds[0]).x,Is.LessThanOrEqualTo(panel.rect.xMin+.1f));
                    Assert.That(panel.InverseTransformPoint(bounds[2]).x,Is.GreaterThanOrEqualTo(panel.rect.xMax-.1f));
                    Assert.That(player,Is.Not.Null);player.Seek(0);
                    Assert.That(player.TryGetBoneSkeletonPosition("ui_face",out var face),Is.True);
                    float nativeSize=face.y*.5f*1.04f;
                    Assert.That(camera.orthographicSize,Is.EqualTo(nativeSize).Within(.0001f));
                    Assert.That(camera.transform.localPosition.x,Is.EqualTo(face.x).Within(.0001f));
                    Assert.That(camera.transform.localPosition.y,Is.EqualTo(face.y-nativeSize*(1f-2f*.23f)).Within(.0001f));
                    float required=1f;float overflow=0;
                    foreach(float time in Enumerable.Range(0,17).Select(index=>player.Duration*index/16f).Concat(new[]{2f}).Distinct())
                    {
                        player.Seek(time);camera.Render();
                        var mesh=player.Root.GetComponent<MeshFilter>().sharedMesh;
                        var vertices=mesh.vertices;var colors=mesh.colors;
                        var visible=vertices.Select((v,i)=>new{World=player.Root.transform.TransformPoint(v),Alpha=colors.Length==vertices.Length?colors[i].a:1f})
                            .Where(v=>v.Alpha>.01f).Select(v=>camera.WorldToViewportPoint(v.World)).Where(v=>v.y>=0&&v.y<=1).ToArray();
                        Assert.That(visible.Length,Is.GreaterThan(0));
                        float min=visible.Min(v=>v.x),max=visible.Max(v=>v.x);
                        overflow=Mathf.Max(overflow,Mathf.Max(-min,max-1));
                        required=Mathf.Max(required,camera.aspect*Mathf.Max(Mathf.Abs(min-.5f),Mathf.Abs(max-.5f))*2f);
                        observations.Add(new JObject{["width"]=size.x,["height"]=size.y,["time"]=time,["minViewportX"]=min,["maxViewportX"]=max,["requiredAspect"]=required,
                            ["surfaceWidth"]=image.rectTransform.rect.width,["surfaceHeight"]=image.rectTransform.rect.height,["cameraAspect"]=camera.aspect,["orthoSize"]=camera.orthographicSize,
                            ["cameraX"]=camera.transform.localPosition.x,["cameraY"]=camera.transform.localPosition.y});Save();
                    }
                    player.Seek(2f);camera.Render();
                    var frame=new AnchorRenderScope.Frame{width=size.x,height=size.y,state="Poster",crop=new Rect(0,0,size.x,size.y)};
                    render.Add(frame,"upPortrait",image.rectTransform);render.Capture(frame,output,null);Save();
                    if(assertCoverage&&overflow>.001f)clipping.Add(size.x+"x"+size.y+" overflow="+overflow.ToString("R",CultureInfo.InvariantCulture)+" requiredAspect="+required.ToString("R",CultureInfo.InvariantCulture));
                }
                report["status"]=clipping.Count==0?"Passed":"Failed";report["clipping"]=JArray.FromObject(clipping);Save();
                Assert.That(clipping,Is.Empty,"Visible poster mesh extends beyond the offscreen camera. Keep the same source height/face position and widen both sampling surface and viewport.");
            }
            finally{Object.Destroy(heroes);Object.Destroy(presentation);}
        }

        static HomeHeroArt.Hero Hero(string id)
        {
            string source=File.ReadAllText("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            string block=Regex.Match(source,@"(?ms)^  - id: "+id+@"\r?\n.*?(?=^  - id:|^  specialties:|\z)").Value;
            Assert.That(block,Is.Not.Empty,id);
            T Asset<T>(string key)where T:Object
            {
                string guid=Regex.Match(block,@"(?m)^    "+key+@":.*?guid: ([a-f0-9]{32})").Groups[1].Value;
                return string.IsNullOrEmpty(guid)?null:UnityEditor.AssetDatabase.LoadAssetAtPath<T>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            }
            string raw=Regex.Match(block,@"(?m)^    name: (.*)$").Groups[1].Value.Trim();
            return new HomeHeroArt.Hero{id=id,name=raw.StartsWith("\"")?JsonConvert.DeserializeObject<string>(raw):raw,
                element=Asset<Sprite>("element"),role=Asset<Sprite>("role")};
        }
        sealed class Assets:IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope scope)where T:Object
            {
                if(address==SummonWindow.Address)return Task.FromResult(global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<T>("Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab"));
                if(address==SummonSkillCatalog.Address)
                {
                    var document=new TextAsset("{\"entries\":[]}");scope.Add(()=>Object.Destroy(document));return Task.FromResult((T)(Object)document);
                }
                throw new InvalidOperationException("Unexpected asset request: "+address);
            }
        }
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";
            public event Action TextChanged{add{}remove{}}
            public void SelectText(string value){}public void SelectVoice(string value){}
            public string Resolve(string key)=>key;
        }
    }
}
#endif
