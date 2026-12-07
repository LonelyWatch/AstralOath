#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.CharacterLab;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AstralOath.Tests
{
    // Characterization only: actual project Spine/particle renderers and URP pixels.
    // No assertion here proves E7's field mapping or a finished CFX implementation.
    public sealed class LayerQueueProbeTests
    {
        [UnityTest] public IEnumerator Spine21QueueBoundaryPixels() => Probe("spine21");
        [UnityTest] public IEnumerator Spine38QueueBoundaryPixels() => Probe("spine38");
        [UnityTest] public IEnumerator BattleParticleQueueBoundaryPixels() => Probe("battleParticle");
        [UnityTest] public IEnumerator LabParticleQueueBoundaryPixels() => Probe("labParticle");

        static IEnumerator Probe(string kind)
        {
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null), "A graphics device is mandatory; -nographics cannot validate this probe.");
            Assert.That(GraphicsSettings.currentRenderPipeline, Is.Not.Null, "This is an actual URP probe, not a built-in-pipeline fallback.");
            Assert.That(GraphicsSettings.currentRenderPipeline.GetType().Name, Does.Contain("UniversalRenderPipeline"));
            string output = Environment.GetEnvironmentVariable("ASTRAL_LAYER_PROBE_OUTPUT");
            if (string.IsNullOrEmpty(output)) output = Path.GetFullPath(".artifacts/TestCaptures/LayerQueueProbeTests");
            Directory.CreateDirectory(output);
            var records = new JArray(); var failures = new List<string>();
            // Literal expected center colors: body green, CFX red, shield/actor blue, curtain yellow.
            foreach (var item in new[] {
                new Case("BehindDespiteNearerDistance",2999,-1f,0,Color.green),
                new Case("AheadDespiteFartherDistance",3001,1f,0,Color.red),
                new Case("ShieldOrder105StillAhead",4999,-1f,1,Color.blue),
                new Case("CinematicOrder30000StillAhead",4999,-1f,2,Color.yellow),
                new Case("AdjacentActorOrder101StillAhead",4999,-1f,3,Color.blue),
                new Case("AdjacentActorOrder99StaysBehind",2999,-1f,4,Color.green)
            })
            {
                using (var fixture = new Fixture())
                {
                    fixture.Body = fixture.Spine("2.1.25", Color.green, 100, 3000, 0f);
                    var effect = fixture.Effect(kind, item.Queue, item.Depth);
                    if (item.Barrier == 1) fixture.Spine("2.1.25",Color.blue,105,3000,2f);
                    if (item.Barrier == 2) fixture.Cinematic(Color.yellow,30000,3000,2f);
                    if (item.Barrier == 3) fixture.Spine("3.8.99",Color.blue,101,3000,2f);
                    if (item.Barrier == 4) fixture.Spine("3.8.99",Color.blue,99,4999,-2f);
                    fixture.AssignLayers();
                    yield return null;
                    string filename = Path.Combine(output,kind+"_"+item.Name+".png");
                    Color pixel = fixture.Capture(filename);
                    var bodyRenderer = fixture.Body.Root.GetComponent<MeshRenderer>();
                    Assert.That(bodyRenderer.sortingOrder,Is.EqualTo(100),"The probe must not renumber the body to achieve the expected result.");
                    Assert.That(bodyRenderer.sharedMaterials.All(m=>m.renderQueue==3000),Is.True,"The probe must not mutate body materials.");
                    Assert.That(effect.All(r=>r.sortingOrder==100),Is.True,"Only owned CFX renderQueue changes inside the body order band.");
                    if (!Matches(pixel,item.Expected)) failures.Add(item.Name+": actual="+pixel+" expected="+item.Expected);
                    records.Add(new JObject {
                        ["case"]=item.Name,["kind"]=kind,["pipeline"]=GraphicsSettings.currentRenderPipeline.GetType().FullName,
                        ["graphics"]=SystemInfo.graphicsDeviceType.ToString(),["cfxQueue"]=item.Queue,["cfxDepth"]=item.Depth,
                        ["bodyOrder"]=bodyRenderer.sortingOrder,["bodyQueues"]=new JArray(bodyRenderer.sharedMaterials.Select(m=>m.renderQueue)),
                        ["cfxShaders"]=new JArray(effect.SelectMany(r=>r.sharedMaterials).Select(m=>m.shader.name).Distinct()),
                        ["pixel"]=new JArray(pixel.r,pixel.g,pixel.b,pixel.a),
                        ["expected"]=new JArray(item.Expected.r,item.Expected.g,item.Expected.b,item.Expected.a),["file"]=filename
                    });
                }
                yield return null;
            }
            File.WriteAllText(Path.Combine(output,kind+".json"),records.ToString());
            Assert.That(failures,Is.Empty,"Queue lane is unusable if it crosses a fixed sortingOrder anchor: "+string.Join("; ",failures));
        }

        static bool Matches(Color a,Color b) => Mathf.Abs(a.r-b.r)<.12f && Mathf.Abs(a.g-b.g)<.12f && Mathf.Abs(a.b-b.b)<.12f;
        readonly struct Case
        {
            internal readonly string Name; internal readonly int Queue,Barrier; internal readonly float Depth; internal readonly Color Expected;
            internal Case(string name,int queue,float depth,int barrier,Color expected) { Name=name;Queue=queue;Depth=depth;Barrier=barrier;Expected=expected; }
        }
        sealed class Fixture : IDisposable
        {
            const int Layer = 30;
            const string Atlas="page.png\nsize: 16,16\nformat: RGBA8888\nfilter: Nearest,Nearest\nrepeat: none\nquad\n  rotate: false\n  xy: 0,0\n  size: 16,16\n  orig: 16,16\n  offset: 0,0\n  index: -1\n";
            readonly GameObject root; readonly Camera camera;
            readonly List<IDisposable> owners=new List<IDisposable>();
            readonly List<Object> owned=new List<Object>();
            internal ISkeletonPlayer Body;
            internal Fixture()
            {
                root=new GameObject("Isolated queue pixel probe"); root.layer=Layer;root.transform.position=new Vector3(24576,0,24576);
                var cameraRoot=new GameObject("Queue probe camera");cameraRoot.transform.SetParent(root.transform,false);
                camera=cameraRoot.AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.orthographicSize=1.5f;camera.aspect=1;
                camera.transform.localPosition=Vector3.back*10;camera.nearClipPlane=.1f;camera.farClipPlane=30;
                camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.cullingMask=1<<Layer;
                camera.allowHDR=false;camera.allowMSAA=false;
            }
            Texture2D Texture(Color color)
            {
                var t=new Texture2D(16,16,TextureFormat.RGBA32,false);t.SetPixels(Enumerable.Repeat(color,256).ToArray());t.Apply();owned.Add(t);return t;
            }
            static string SkeletonJson(string version)
            {
                var attachment=new JObject { ["body"]=new JObject { ["quad"]=new JObject { ["type"]="region",["width"]=2,["height"]=2 } } };
                JToken skins=version.StartsWith("2.",StringComparison.Ordinal)?new JObject { ["default"]=attachment }:
                    new JArray(new JObject { ["name"]="default",["attachments"]=attachment });
                return new JObject { ["skeleton"]=new JObject { ["hash"]="layer-queue-probe",["spine"]=version },
                    ["bones"]=new JArray(new JObject { ["name"]="root" }),
                    ["slots"]=new JArray(new JObject { ["name"]="body",["bone"]="root",["attachment"]="quad" }),
                    ["skins"]=skins,["animations"]=new JObject { ["idle"]=new JObject { ["bones"]=new JObject { ["root"]=new JObject { ["translate"]=new JArray(new JObject { ["time"]=0 },new JObject { ["time"]=1,["x"]=0 }) } } } } }.ToString();
            }
            internal ISkeletonPlayer Spine(string version,Color color,int order,int queue,float z)
            {
                var player=new SkeletonPlayerFactory().Create(new SkeletonPlayerSource(SkeletonJson(version),Atlas,
                    new Dictionary<string,Texture2D> { ["page.png"]=Texture(color) },premultipliedAlpha:true,scale:1f),root.transform);
                owners.Add(player);player.Play("idle",true);player.Tick(0);
                player.Root.transform.localPosition=Vector3.forward*z;
                var renderer=player.Root.GetComponent<MeshRenderer>();renderer.sortingOrder=order;Queue(renderer,queue);return player;
            }
            internal Renderer[] Effect(string kind,int queue,float z)
            {
                if(kind.StartsWith("spine",StringComparison.Ordinal))
                    return new Renderer[] { Spine(kind=="spine21"?"2.1.25":"3.8.99",Color.red,100,queue,z).Root.GetComponent<MeshRenderer>() };
                var holder=new GameObject("Owned CFX particle");holder.layer=Layer;holder.transform.SetParent(root.transform,false);holder.transform.localPosition=Vector3.forward*z;
                var emitter=new JObject {
                    ["name"]="queue pixel",["textureFileName"]="probe",["maxParticles"]=1,["emitterType"]=0,["scale"]=1,
                    ["burningType"]=kind=="battleParticle"?1:0,["repeat"]=1,["duration"]=1,["emissionRate"]=20,
                    ["blendFuncSource"]=1,["blendFuncDestination"]=771,["particleLifespan"]=5,
                    ["startParticleSize"]=kind=="battleParticle"?2:200,["finishParticleSize"]=kind=="battleParticle"?2:200,
                    ["startColorRed"]=1,["startColorGreen"]=1,["startColorBlue"]=1,["startColorAlpha"]=1,
                    ["finishColorRed"]=1,["finishColorGreen"]=1,["finishColorBlue"]=1,["finishColorAlpha"]=1
                };
                var doc=new JObject { ["emitters"]=new JArray(emitter) };var textures=new Dictionary<string,Texture2D> { ["probe"]=Texture(Color.red) };
                if(kind=="battleParticle")
                {
                    var asset=new TextAsset(doc.ToString());owned.Add(asset);
                    var type=Type.GetType("AstralOath.Client.BattleScene.BattleHudParticles, AstralOath.Client.BattleScene",true);
                    var particles=(IDisposable)Activator.CreateInstance(type,asset,textures,holder.transform,Vector2.zero,1f,100,true,false);
                    owners.Add(particles);type.GetMethod("Play").Invoke(particles,null);type.GetMethod("Tick").Invoke(particles,new object[]{.1f});
                }
                else
                {
                    var particles=new CharacterParticlePreview(doc,new JObject { ["lifeTime"]=1000,["timeScale"]=1 },Vector3.zero,textures,holder.transform,
                        diagnostic=>Assert.Fail("Probe emitter must be supported by the real Lab player: "+diagnostic),localPosition:true);
                    owners.Add(particles);particles.Tick(.1f);
                }
                var renderers=holder.GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers.Length,Is.EqualTo(1));
                Assert.That(holder.GetComponentInChildren<MeshFilter>().sharedMesh.vertexCount,Is.GreaterThan(0),"An empty particle mesh cannot validate queue sorting.");
                foreach(var renderer in renderers){renderer.sortingOrder=100;Queue(renderer,queue);}return renderers;
            }
            internal void Cinematic(Color color,int order,int queue,float z)
            {
                var shader=Resources.Load<Shader>("CharacterLabUnlit");Assert.That(shader,Is.Not.Null);
                var quad=new GameObject("Fixed cinematic queue barrier",typeof(MeshFilter),typeof(MeshRenderer));quad.transform.SetParent(root.transform,false);quad.transform.localPosition=Vector3.forward*z;
                var mesh=new Mesh { vertices=new[]{new Vector3(-1,-1),new Vector3(-1,1),new Vector3(1,1),new Vector3(1,-1)},
                    uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right},colors=new[]{Color.white,Color.white,Color.white,Color.white},triangles=new[]{0,1,2,2,3,0} };
                owned.Add(mesh);quad.GetComponent<MeshFilter>().sharedMesh=mesh;
                var material=new Material(shader) { mainTexture=Texture(color),renderQueue=queue };owned.Add(material);
                var renderer=quad.GetComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.sortingOrder=order;
            }
            static void Queue(Renderer renderer,int queue){foreach(var material in renderer.sharedMaterials)material.renderQueue=queue;}
            internal void AssignLayers(){foreach(var t in root.GetComponentsInChildren<Transform>(true))t.gameObject.layer=Layer;}
            internal Color Capture(string path)
            {
                var texture=new RenderTexture(128,128,24,RenderTextureFormat.ARGB32);texture.Create();var readback=new Texture2D(128,128,TextureFormat.RGBA32,false);
                var previous=RenderTexture.active;var target=camera.targetTexture;
                try
                {
                    camera.targetTexture=texture;camera.Render();RenderTexture.active=texture;readback.ReadPixels(new Rect(0,0,128,128),0,0);readback.Apply();
                    File.WriteAllBytes(path,readback.EncodeToPNG());return readback.GetPixel(64,64);
                }
                finally{camera.targetTexture=target;RenderTexture.active=previous;Object.DestroyImmediate(readback);texture.Release();Object.DestroyImmediate(texture);}
            }
            public void Dispose()
            {
                foreach(var owner in owners.AsEnumerable().Reverse())owner.Dispose();owners.Clear();
                Object.DestroyImmediate(root);foreach(var value in owned.AsEnumerable().Reverse())if(value)Object.DestroyImmediate(value);owned.Clear();
            }
        }
    }
}
#endif
