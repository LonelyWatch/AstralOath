#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class FormationModelTests
    {
        const string A="c1001",B="c1002";
        static string Group(string id)
        {
            var culture=System.Globalization.CultureInfo.InvariantCulture;
            return "character/ui/thumbs/g"+((int.Parse(id.Substring(1),culture)-1)/32).ToString("D4",culture);
        }
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        static string Address(string id,bool portrait=false)=>"character/ui/skeleton/"+id+(portrait?"/portrait":"/model");

        sealed class Assets:IAssetService
        {
            internal readonly Dictionary<string,Object> Values=new();
            internal readonly Dictionary<string,TaskCompletionSource<bool>> Gates=new();
            internal readonly List<string> Reads=new(),Released=new();
            internal string Failure;
            internal TaskCompletionSource<bool> Delay(string address)
            {
                var gate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                Gates.Add(address,gate);return gate;
            }
            public async Task<T> LoadAsync<T>(string address,BindingScope owner) where T:Object
            {
                Reads.Add(address);
                if(Gates.TryGetValue(address,out var gate))await gate.Task;
                if(address==Failure)throw new IOException("Controlled formation model failure.");
                owner.Add(()=>Released.Add(address));
                return (T)Values[address];
            }
        }

        sealed class Fixture:IDisposable
        {
            internal readonly Assets Provider=new();
            readonly BindingScope lifetime=new(default);
            readonly List<Object> owned=new();
            readonly object renderer,surface;
            internal readonly RawImage Output;
            internal readonly Image Fallback;
            internal readonly Sprite Picture;
            internal Fixture(bool portrait=false,string first=A)
            {
                var root=Own(new GameObject("FormationModels",typeof(RectTransform),typeof(Canvas)));
                root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
                var model=new GameObject("Model",typeof(RectTransform),typeof(RawImage));model.transform.SetParent(root.transform,false);
                Output=model.GetComponent<RawImage>();Output.rectTransform.sizeDelta=new Vector2(320,440);
                var fallback=new GameObject("Fallback",typeof(RectTransform),typeof(Image));fallback.transform.SetParent(root.transform,false);
                Fallback=fallback.GetComponent<Image>();Fallback.enabled=false;
                var texture=Own(new Texture2D(2,2));Picture=Own(Sprite.Create(texture,new Rect(0,0,2,2),Vector2.one*.5f));
                var group=Own(ScriptableObject.CreateInstance<CharacterThumbGroup>());
                group.heroes=new[]{new CharacterThumbGroup.Entry{id=first,sprite=Picture},new CharacterThumbGroup.Entry{id=B,sprite=Picture}};
                foreach(string id in new[]{first,B})
                {
                    Provider.Values[Group(id)]=group;
                    Provider.Values[Address(id)]=Load(id,"Model");
                    Provider.Values[Address(id,true)]=Load(id,"Portrait");
                    Provider.Values["character/ui/sprite/"+Guid(id)]=Picture;
                }
                Provider.Values[CharacterArtIndex.Address]=Own(new TextAsset("{\"schema\":1,\"heroes\":["+Row(first)+","+Row(B)+"]}"));
                var art=CharacterUiArt.CreateAsync(Provider,lifetime).GetAwaiter().GetResult();
                Type Type(string name)=>typeof(ArenaDraftBinder).Assembly.GetType("AstralOath.Client.Arena."+name,true);
                renderer=Activator.CreateInstance(Type("ArenaDraftPortrait"),Private,null,new object[]{Output,!portrait},null);
                surface=Activator.CreateInstance(Type("ArenaHeroSurface"),Private,null,new[]{art,(object)lifetime,renderer,Fallback,portrait?CharacterSkeletonUse.Portrait:CharacterSkeletonUse.Model},null);
            }
            internal static CharacterSkeletonArt Load(string id,string kind)
            {
                string path="Assets/Game/Modules/CharacterPresentation/Res/Characters/"+id.ToUpperInvariant()+"/Ui/"+kind+".asset";
                var result=AssetDatabase.LoadAssetAtPath<CharacterSkeletonArt>(path);
                Assert.That(result,Is.Not.Null,"Exercise the real imported skeleton: "+path);return result;
            }
            static string Guid(string id)=>new string(id==B?'2':'1',32);
            internal static string Row(string id)
            {
                string sprite="character/ui/sprite/"+Guid(id),skeleton="character/ui/skeleton/"+id+"/";
                return "{\"id\":\""+id+"\",\"thumbnailGroupAddress\":\""+Group(id)+"\",\"detailAddress\":\""+sprite+"\",\"wideAddress\":\""+sprite+"\",\"cardAddress\":\""+sprite+"\",\"portraitAddress\":\""+skeleton+"portrait\",\"modelAddress\":\""+skeleton+"model\",\"skills\":[]}";
            }
            // 登记夹具创建的 Unity 对象 T value，返回相同的 T 供测试使用，结束时统一释放。
            internal T Own<T>(T value) where T:Object{owned.Add(value);return value;}
            internal Task Show(string id)=> (Task)surface.GetType().GetMethod("ShowAsync",Private).Invoke(surface,new object[]{id,"fire"});
            internal bool HasSkeleton=>(bool)surface.GetType().GetProperty("HasSkeleton",Private).GetValue(surface);
            internal SkeletonPlayerSource Source=>(SkeletonPlayerSource)renderer.GetType().GetField("source",Private).GetValue(renderer);
            internal string Json=>Source?.Json;
            internal CharacterArtLease<SkeletonPlayerSource> ModelLease=>
                ((IEnumerable<Action>)typeof(BindingScope).GetField("cleanup",Private).GetValue(lifetime))
                    .Select(cleanup=>cleanup.Target).OfType<CharacterArtLease<SkeletonPlayerSource>>().Single();
            internal bool ReadThumbnail=>Provider.Reads.Any(p=>p.StartsWith("character/ui/thumbs/",StringComparison.Ordinal));
            public void Dispose()
            {
                ((IDisposable)surface).Dispose();lifetime.Dispose();
                foreach(var gate in Provider.Gates.Values)gate.TrySetResult(true);
                ((IDisposable)renderer).Dispose();
                for(int i=owned.Count-1;i>=0;i--)if(owned[i])Object.DestroyImmediate(owned[i]);
            }
        }

        sealed class Teams:IDisposable
        {
            internal readonly Assets Provider=new();
            internal readonly BindingScope Page=new(default);
            internal readonly FormationHero[] Heroes;
            internal readonly RawImage[] Outputs;
            internal readonly Image[] Faces;
            internal readonly GameObject[] Tags;
            internal Task<bool> Opening=Task.FromResult(true);
            internal int Publications;
            readonly FormationRendering rendering;
            readonly BindingScope library=new(default);
            readonly GameObject root;
            readonly TextAsset index;
            // 创建配队夹具。int count 为默认英雄数，bool covered 指示入场遮罩，string[] templates 可指定模板，构造无返回值。
            internal Teams(int count,bool covered=false,string[] templates=null)
            {
                var ids=templates??Enumerable.Range(1001,count).Select(n=>"c"+n).ToArray();
                Heroes=ids.Select(id=>new FormationHero{instanceId=id,templateId=id,elementId="fire",level=10}).ToArray();
                foreach(string id in ids)
                {
                    Provider.Values[Address(id)]=Fixture.Load(id,"Model");
                    var path="Assets/Game/Modules/BattleScene/Res/Formation/"+id.ToUpperInvariant()+".asset";
                    if(File.Exists(path))Provider.Values["battle/formation/"+id]=AssetDatabase.LoadAssetAtPath<BattleHeroAssets>(path);
                }
                index=new TextAsset("{\"schema\":1,\"heroes\":["+string.Join(",",ids.Select(Fixture.Row))+"]}");
                Provider.Values[CharacterArtIndex.Address]=index;
                var art=CharacterUiArt.CreateAsync(Provider,library).GetAwaiter().GetResult();
                root=new GameObject("FormationTeams",typeof(RectTransform),typeof(Canvas));
                root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
                var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/TeamFormation.prefab");
                var instance=Object.Instantiate(source,root.transform,false);instance.SetActive(true);
                var map=instance.GetComponent<BindingMap>();
                Outputs=Enumerable.Range(0,4).Select(i=>map.Require<RawImage>("allyModel"+i)).ToArray();
                Faces=Enumerable.Range(0,4).Select(i=>map.Require<Image>("allyFace"+i)).ToArray();
                Tags=Enumerable.Range(0,4).Select(i=>map.Require<GameObject>("allyTag"+i)).ToArray();
                Canvas.ForceUpdateCanvases();
                rendering=covered
                    ? FormationPresenter.BindModels(map,art,null,Page,Heroes,task=>{Opening=task;Publications++;},
                        new FormationPresenter.PreviewCache(Page,Provider))
                    : FormationPresenter.BindModels(map,art,null,Page,Heroes);
            }
            internal SkeletonPlayerSource[] Sources =>
                ((IEnumerable<Action>)typeof(BindingScope).GetField("cleanup", Private).GetValue(library))
                .Select(action => action.Target).OfType<CharacterArtLease<SkeletonPlayerSource>>()
                .Select(lease => lease.Value).Where(source => source != null).ToArray();
            internal void Preload(params int[] team)=>rendering.PreloadTeam(team.Select(i=>Heroes[i].instanceId).ToArray());
            // team 为候选席位编号，返回 Task，模拟空闲时只解析后续队伍的待机骨骼。
            internal Task Warm(params int[] team)=>rendering.WarmSources(team.Select(i=>Heroes[i].instanceId).ToArray());
            internal void CancelPreload()=>rendering.CancelPreload();
            internal void Show(params int[] team)=>rendering.ShowTeam(team.Select(i=>i<0?null:Heroes[i].instanceId).ToArray());
            internal IEnumerator Ready(int count=4)
            {
                double until=Time.realtimeSinceStartupAsDouble+20;
                while(Outputs.Count(o=>o.enabled&&o.texture)!=count && Time.realtimeSinceStartupAsDouble<until)yield return null;
                Assert.That(Outputs.Count(o=>o.enabled&&o.texture),Is.EqualTo(count));
                Assert.False(Faces.Any(face=>face.enabled||face.sprite));
                yield return null;
            }
            internal IEnumerator Replaced(Texture prior)
            {
                double until=Time.realtimeSinceStartupAsDouble+20;
                while(Outputs[0].texture==prior&&Time.realtimeSinceStartupAsDouble<until)yield return null;
                Assert.That(Outputs[0].texture,Is.Not.SameAs(prior));
                Assert.True(Outputs.All(o=>o.enabled&&o.texture));
            }
            internal void Close()
            {
                Page.Dispose();
                Assert.False(Outputs.Any(o=>o.enabled||o.texture));
                CollectionAssert.AreEquivalent(Provider.Reads,Provider.Released,"The character library outlives the page. No warm model may outlive that page.");
            }
            public void Dispose()
            {
                Page.Dispose();library.Dispose();
                foreach(var gate in Provider.Gates.Values)gate.TrySetResult(true);
                Object.DestroyImmediate(root);Object.DestroyImmediate(index);
            }
        }

        static void CheckFrames(RawImage[] outputs,string phase=null)
        {
            var folder=phase==null?null:Environment.GetEnvironmentVariable("ASTRAL_FORMATION_SWAP_DIR");
            bool capture=!string.IsNullOrWhiteSpace(folder);
            if(!capture&&phase!=null&&phase!="Ready")return;
            if(capture)Directory.CreateDirectory(folder);
            for(int i=0;i<outputs.Length;i++)
            {
                var output=outputs[i];
                Assert.True(output.isActiveAndEnabled);
                var target=(RenderTexture)output.texture;
                Assert.True(target&&target.IsCreated(),"A bound but unrendered texture is not a first frame.");
                var prior=RenderTexture.active;
                var image=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
                try
                {
                    RenderTexture.active=target;
                    image.ReadPixels(new Rect(0,0,image.width,image.height),0,0,false);
                    Assert.That(image.GetPixels32().Count(p=>p.a>120),Is.GreaterThan(100),"The actor must have drawn before reveal.");
                    if(capture)File.WriteAllBytes(Path.Combine(folder,phase+i+".png"),image.EncodeToPNG());
                }
                finally{RenderTexture.active=prior;Object.DestroyImmediate(image);}
            }
        }

        // 预览必须复用身体的渲染层和动作时钟。换位后不能丢挂件，换人后不能把光球留给新角色。
        [UnityTest,Timeout(60000)]
        public IEnumerator FormationIdleAttachmentsFollowSwapAndRelease()
        {
            using var f=new Teams(4,true,new[]{"c2050","c1076",A,B});
            yield return Wait(f.Warm(0,1,2,3));
            f.Show(0,1,2,3);
            yield return Wait(f.Opening);
            Assert.True(f.Opening.Result);
            Camera Slot(int i)=>Resources.FindObjectsOfTypeAll<Camera>().Single(c=>c.targetTexture==f.Outputs[i].texture);
            var dark=Slot(0);var diene=Slot(1);
            yield return new WaitForSecondsRealtime(.62f);
            CheckFrames(f.Outputs,"Hand");
            MeshRenderer[] Visible(Camera c)=>c.transform.parent.GetComponentsInChildren<MeshRenderer>()
                .Where(r=>r.enabled&&(c.cullingMask&(1<<r.gameObject.layer))!=0).ToArray();
            MeshRenderer FindRig(Camera c,string key)=>Visible(c).SingleOrDefault(r=>r.name==NodeLabel.Format(key));
            var orb=FindRig(dark,"tenebria_idle_eff");
            Assert.True(orb,"Dark mage idle orb must be drawn by the same offscreen camera.");
            CollectionAssert.AreEquivalent(new[]{"battle/formation/c2050","battle/formation/c1076"},
                f.Provider.Reads.Where(address=>address.StartsWith("battle/formation/")));
            Assert.True(FindRig(diene,"diene_skeff_idle_f")&&FindRig(diene,"diene_skeff_idle_b"));
            var origin=orb.transform.position;
            double deadline=Time.realtimeSinceStartupAsDouble+2;
            while(orb.transform.position==origin&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            Assert.That(orb.transform.position,Is.Not.EqualTo(origin),"Follow the moving eff_pos bone.");
            f.Show(1,0,2,3);
            yield return f.Ready();
            Assert.That(Slot(1),Is.SameAs(dark));
            Assert.That(FindRig(Slot(1),"tenebria_idle_eff"),Is.SameAs(orb));
            CheckFrames(f.Outputs,"Swapped");
            f.Show(1,2,-1,3);
            yield return f.Ready(3);
            Assert.False(FindRig(Slot(1),"tenebria_idle_eff"));
            Assert.False(orb&&orb.gameObject.activeInHierarchy);
            f.Close();
            yield return null;
            Assert.False(orb||dark||diene);
            CollectionAssert.AreEquivalent(f.Provider.Reads.Where(address=>address.StartsWith("battle/formation/")),
                f.Provider.Released.Where(address=>address.StartsWith("battle/formation/")));
        }

        // 无参数，返回 IEnumerator。用四名真实导入角色复现前页预读、首次进入以及关页回收。
        [UnityTest,Timeout(45000)]
        public IEnumerator FirstOpeningConsumesPreparedModelsOnce()
        {
            using var f=new Teams(4,true,new[]{"c1005","c2007","c2011","c2049"});
            int reads=f.Provider.Reads.Count;
            double begin=Time.realtimeSinceStartupAsDouble;
            yield return Wait(f.Warm(0,1,2,3));
            int prepared=f.Provider.Reads.Count;
            var start=Time.realtimeSinceStartupAsDouble;
            int frame=Time.frameCount;
            f.Show(0,1,2,3);
            yield return Wait(f.Opening);
            Assert.True(f.Opening.Result);
            Assert.That(f.Outputs.All(item=>item.enabled&&item.texture),Is.True);
            Debug.Log($"ASTRAL_OPENING_MODELS preloadMs={(start-begin)*1000:F1} enterMs={(Time.realtimeSinceStartupAsDouble-start)*1000:F1} frames={Time.frameCount-frame} preloadReads={prepared-reads} extraReads={f.Provider.Reads.Count-prepared}");
            Assert.That(prepared-reads,Is.EqualTo(4));
            Assert.That(f.Provider.Reads.Count,Is.EqualTo(prepared),"已预读的四个待机模型不应在首次展示时释放并重新取包");
            f.Close();
        }

        // 无参数，返回 IEnumerator。覆盖玩家在预读中进场、换队未命中及结束后回收三个边界。
        [UnityTest,Timeout(30000)]
        public IEnumerator OpeningAdoptsPendingReadsAndReleasesUnselectedModels()
        {
            using var f=new Teams(4,true);
            var ally=f.Provider.Delay(Address(A));
            var unused=f.Provider.Delay(Address(B));
            var warming=f.Warm(0,1,2,3);
            f.Show(0,-1,-1,-1);
            Assert.That(f.Provider.Reads.Count(path=>path==Address(A)),Is.EqualTo(1));
            ally.SetResult(true);
            yield return Wait(f.Opening);
            Assert.True(f.Opening.Result);
            Assert.False(f.Provider.Released.Contains(Address(A)));
            unused.SetResult(true);
            yield return Wait(warming);
            Assert.True(f.Provider.Released.Contains(Address(B)));
            Assert.False(f.Provider.Reads.Contains(Address("c1003")),"实际队伍绑定后停止预测下一组");
            f.Close();
        }

        [UnityTest,Timeout(60000)]
        public IEnumerator UncoveredSquadAppearsTogether()
        {
            using var f=new Teams(4);
            var gate=f.Provider.Delay(Address("c1004"));
            var prior=Resources.FindObjectsOfTypeAll<Camera>();
            f.Show(0,1,2,3);
            var until=Time.realtimeSinceStartupAsDouble+20;
            int prepared=0;
            while(prepared<3&&Time.realtimeSinceStartupAsDouble<until)
            {
                yield return null;
                Assert.False(f.Outputs.Any(o=>o.enabled&&o.texture),"No partial lineup while the last model loads.");
                Assert.False(f.Tags.Any(tag=>tag.activeSelf),"Labels must wait for their models.");
                prepared=Resources.FindObjectsOfTypeAll<Camera>().Count(c=>!prior.Contains(c)&&c.targetTexture&&
                    c.targetTexture.name=="Arena draft preview"&&c.targetTexture.IsCreated());
            }
            Assert.That(prepared,Is.EqualTo(3));
            gate.SetResult(true);
            yield return f.Ready();
            Assert.True(f.Tags.All(tag=>tag.activeSelf));
            CheckFrames(f.Outputs);
            f.Close();
        }

        [UnityTest,Timeout(60000)]
        public IEnumerator CoveredFormationSpreadsColdCameraCreationAcrossFrames()
        {
            using var f=new Teams(4,covered:true);
            var gates=Enumerable.Range(1,4).Select(i=>f.Provider.Delay(Address("c100"+i))).ToArray();
            f.Show(0,1,2,3);
            foreach(var gate in gates)gate.SetResult(true);
            int count=0;
            do
            {
                yield return null;
                int visible=f.Outputs.Count(o=>o.enabled&&o.texture);
                Assert.That(visible-count,Is.LessThanOrEqualTo(1),"Do not build all occupied slots in the same frame.");
                count=visible;
            }while(!f.Opening.IsCompleted);
            Assert.True(f.Opening.Result);
            CheckFrames(f.Outputs);
        }

        [UnityTest,Timeout(60000)]
        public IEnumerator FirstFrameWaitsForTheLastActorAndPublishesRealPixelsOnce()
        {
            using var f=new Teams(4,covered:true);
            var gate=f.Provider.Delay(Address("c1004"));
            f.Show(0,1,2,3);yield return f.Ready(3);
            Assert.False(f.Opening.IsCompleted,"The page must stay covered with just three actors.");
            var original=f.Opening;
            gate.SetResult(true);
            yield return Wait(original);
            Assert.True(original.Result);
            CheckFrames(f.Outputs);
            f.Show();f.Show(3,0,1,2);
            Assert.That(f.Publications,Is.EqualTo(1),"Later swaps do not open another curtain.");
            Assert.True(f.Outputs.All(o=>o.enabled&&o.texture));
            f.Close();
        }

        [UnityTest]
        public IEnumerator FirstFrameOnlyWaitsForOccupiedSlots()
        {
            using var f=new Teams(1,covered:true);
            f.Show(-1,0,-1,-1);
            yield return Wait(f.Opening);
            Assert.True(f.Opening.Result);
            Assert.True(f.Outputs[1].enabled&&f.Outputs[1].texture);
            Assert.That(f.Provider.Reads.Count(x=>x==Address(A)),Is.EqualTo(1));
            f.Close();
            using var empty=new Teams(1,covered:true);
            empty.Show(-1,-1,-1,-1);
            Assert.True(empty.Opening.IsCompleted&&empty.Opening.Result);
            Assert.That(empty.Publications,Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator FirstFrameExitsOnFailureOrCancellationWithoutWaitingForLateArt()
        {
            using var failed=new Teams(1,covered:true);
            failed.Provider.Failure=Address(A);
            LogAssert.Expect(LogType.Exception,new Regex("IOException: Controlled formation model failure\\."));
            failed.Show(0);
            yield return Wait(failed.Opening);
            Assert.False(failed.Opening.Result,"Failure releases the curtain without claiming a rendered frame.");
            using var f=new Teams(1,covered:true);
            var gate=f.Provider.Delay(Address(A));
            f.Show(0);
            Assert.False(f.Opening.IsCompleted);
            f.Page.Dispose();
            for(int i=0;i<10&&!f.Opening.IsCompleted;i++)yield return null;
            Assert.True(f.Opening.IsCanceled);
            gate.SetResult(true);
            for(int i=0;i<10&&!f.Provider.Released.Contains(Address(A));i++)yield return null;
            f.Close();
        }

        [UnityTest,Timeout(60000)]
        public IEnumerator SpeculativeModelsWaitForSelectionAndDrawAcrossFrames()
        {
            using var f=new Teams(8);
            f.Show(0,1,2,3);yield return f.Ready();
            var old=f.Outputs.Select(o=>o.texture).ToArray();
            var prior=Resources.FindObjectsOfTypeAll<Camera>();
            var observed=new HashSet<int>();
            f.Preload(4,5,6,7);
            var until=Time.realtimeSinceStartupAsDouble+15;
            while(observed.Count<4&&Time.realtimeSinceStartupAsDouble<until)
            {
                CollectionAssert.AreEqual(old,f.Outputs.Select(o=>o.texture),"No changes before selection is confirmed.");
                var loaded=Resources.FindObjectsOfTypeAll<Camera>().Where(c=>!prior.Contains(c)&&c.targetTexture&&
                    c.targetTexture.name=="Arena draft preview"&&c.targetTexture.IsCreated()).ToArray();
                int added=loaded.Count(c=>observed.Add(c.GetInstanceID()));
                Assert.That(added,Is.LessThanOrEqualTo(1),"Avoid a single frame with multiple model/camera setups.");
                Assert.True(loaded.All(c=>!c.isActiveAndEnabled));
                yield return null;
            }
            Assert.That(observed.Count,Is.EqualTo(4));
            yield return null;
            CollectionAssert.AreEqual(old,f.Outputs.Select(o=>o.texture));
            int reads=f.Provider.Reads.Count;
            f.Show(4,5,6,7);
            Assert.That(f.Provider.Reads.Count,Is.EqualTo(reads));
            Assert.True(f.Outputs.All(o=>o.enabled&&o.texture&&!old.Contains(o.texture)));
            CheckFrames(f.Outputs);
            f.Close();
        }

        [UnityTest,Timeout(60000)]
        public IEnumerator ExplicitSquadPreloadSupersedesAnUnfinishedNeighbor()
        {
            using var f = new Teams(3);
            f.Show(0);
            yield return f.Ready(1);
            var initial = f.Outputs[0].texture;
            var neighbor = f.Provider.Delay(Address(B));
            var requested = f.Provider.Delay(Address("c1003"));
            f.Preload(1);
            f.Preload(2);
            Assert.That(f.Provider.Reads.Count(a => a == Address("c1003")), Is.EqualTo(1),
                "A pending prediction must not delay work for the player's chosen team.");
            neighbor.SetResult(true);
            while(!f.Provider.Released.Contains(Address(B))) yield return null;
            Assert.That(f.Outputs[0].texture, Is.SameAs(initial));
            f.Show(2);
            requested.SetResult(true);
            while(f.Outputs[0].texture == initial) yield return null;
            yield return f.Ready(1);
            Assert.That(f.Provider.Reads.Count(a => a == Address("c1003")), Is.EqualTo(1));
            f.Close();
        }

        [UnityTest,Timeout(60000)]
        public IEnumerator SelectionCanPromoteOrRejectAPendingLoadWithoutStaleFrames()
        {
            using var f=new Teams(3);
            f.Show(0);yield return f.Ready(1);
            var old=f.Outputs[0].texture;
            var reject=f.Provider.Delay(Address(B));
            f.Preload(1);
            f.CancelPreload();
            var accept=f.Provider.Delay(Address("c1003"));
            f.Preload(2);
            f.Show(2);
            Assert.That(f.Outputs[0].texture,Is.SameAs(old));
            accept.SetResult(true);
            while(f.Outputs[0].texture==old)yield return null;
            yield return f.Ready(1);
            var chosen=f.Outputs[0].texture;
            reject.SetResult(true);
            while(!f.Provider.Released.Contains(Address(B)))yield return null;
            Assert.That(f.Outputs[0].texture,Is.SameAs(chosen));
            Assert.That(f.Provider.Reads.Count(address=>address==Address("c1003")),Is.EqualTo(1));
            f.Close();
        }

        [UnityTest,Timeout(90000)]
        public IEnumerator ReadySquadAfterIdleCommitsWithAcknowledgement()
        {
            var ids = Enumerable.Range(1001,8).Select(n => "c"+n).ToArray();
            var provider = new Assets();
            foreach(string id in ids) provider.Values[Address(id)] = Fixture.Load(id,"Model");
            var index = new TextAsset("{\"schema\":1,\"heroes\":["+string.Join(",",ids.Select(Fixture.Row))+"]}");
            using var lifetime = new BindingScope(default);
            lifetime.Add(() => Object.DestroyImmediate(index));
            provider.Values[CharacterArtIndex.Address] = index;
            var art = CharacterUiArt.CreateAsync(provider,lifetime).GetAwaiter().GetResult();
            using var f = new FormationEdgeTests.ReadyFixture();
            var open = f.Open((ui,heroes,scope) => Task.FromResult(FormationPresenter.BindModels(ui,art,null,scope,heroes)));
            while(!open.IsCompleted) yield return null;
            open.GetAwaiter().GetResult();
            var outputs = Enumerable.Range(0,4).Select(i => f.Shared.Require<RawImage>("allyModel"+i)).ToArray();
            while(outputs.Any(o => !o.enabled || !o.texture)) yield return null;
            var old = outputs.Select(o => o.texture).ToArray();
            double deadline = Time.realtimeSinceStartupAsDouble + 1.0;
            do { yield return null; } while(Time.realtimeSinceStartupAsDouble < deadline);
            int reads = provider.Reads.Count;
            f.SelectGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Choose(2); yield return null;
            CollectionAssert.AreEqual(old,outputs.Select(o => o.texture));
            double start = Time.realtimeSinceStartupAsDouble, last = start, max = 0;
            int frames = 0;
            f.SelectGate.SetResult(true);
            while(outputs[0].texture == old[0])
            {
                yield return null; frames++;
                var now = Time.realtimeSinceStartupAsDouble;
                max = Math.Max(max,now-last); last = now;
            }
            double elapsed = last-start;
            Assert.True(outputs.All(o => o.enabled && o.texture && !old.Contains(o.texture)));
            f.SelectGate = null;
            f.Choose(1);
            CollectionAssert.AreEqual(old,outputs.Select(o => o.texture));
            Debug.Log($"ASTRAL_SQUAD_IDLE ackFrames={frames} ackMs={elapsed*1000:F2} maxFrameMs={max*1000:F2} additionalReads={provider.Reads.Count-reads}");
            Assert.That(provider.Reads.Count,Is.EqualTo(reads),"An idle page should have prepared its one other lineup before the first switch.");
            Assert.That(frames,Is.LessThanOrEqualTo(2),"Do not leave a confirmed team waiting on four serial preview frames after idle.");
        }

        [UnityTest,Timeout(90000)]
        public IEnumerator RepeatedReadySquadsKeepEightModelsWithoutRebindingThePage()
        {
            using var f = new Teams(8);
            var a = new[] {0,1,2,3};
            var b = new[] {4,5,6,7};
            f.Show(a);
            yield return f.Ready();
            var first = f.Outputs.Select(o => o.texture).ToArray();
            f.Show(b);
            yield return f.Replaced(first[0]);
            var second = f.Outputs.Select(o => o.texture).ToArray();
            int reads = f.Provider.Reads.Count;
            f.Show(a);
            yield return null;
            using var sample = new SquadSwitchSample();
            for(int i = 0; i < 16; ++i)
            {
                var team = i % 2 == 0 ? b : a;
                sample.Measure(() => f.Show(team));
                CollectionAssert.AreEqual(i % 2 == 0 ? second : first, f.Outputs.Select(o => o.texture));
                yield return null;
            }
            sample.Report("models");
            Assert.That(f.Provider.Reads.Count, Is.EqualTo(reads));
            f.Close();
            sample.AssertAllocationBudget(160);
        }

        [UnityTest,Timeout(90000)]
        public IEnumerator ReturnToReadySquadRestoresAllFourSurfacesBeforeTheNextFrame()
        {
            using var f=new Teams(8);
            f.Show(0,1,2,3);yield return f.Ready();
            CheckFrames(f.Outputs,"Before");
            var first=f.Outputs.Select(o=>o.texture).ToArray();
            Assert.That(first.Distinct().Count(),Is.EqualTo(4));
            var cameras=first.Select(t=>Resources.FindObjectsOfTypeAll<Camera>().Single(c=>c.targetTexture==t)).ToArray();
            var frames=cameras.Select(c=>(c.orthographicSize,c.transform.localPosition)).ToArray();
            var centers=f.Outputs.Select(o=>o.rectTransform.TransformPoint(o.rectTransform.rect.center)).ToArray();
            var gate=f.Provider.Delay(Address("c1008"));
            var priorCameras=Resources.FindObjectsOfTypeAll<Camera>();
            f.Show(4,5,6,7);
            CollectionAssert.AreEqual(first,f.Outputs.Select(o=>o.texture),"Do not blank the old team while loading the next one.");
            // Hold the last model until the other three have real frames. No player may
            // appear one by one and no new camera should tick while its frame is waiting.
            var until=Time.realtimeSinceStartupAsDouble+20;
            int prepared=0;
            while(prepared<3&&Time.realtimeSinceStartupAsDouble<until)
            {
                yield return null;
                CollectionAssert.AreEqual(first,f.Outputs.Select(o=>o.texture));
                Assert.True(f.Outputs.All(o=>o.enabled)&&cameras.All(c=>c.isActiveAndEnabled));
                prepared=Resources.FindObjectsOfTypeAll<Camera>().Count(c=>!priorCameras.Contains(c)&&!c.isActiveAndEnabled&&
                    c.targetTexture&&c.targetTexture.name=="Arena draft preview"&&c.targetTexture.IsCreated());
            }
            Assert.That(prepared,Is.EqualTo(3));
            CheckFrames(f.Outputs,"Pending");
            gate.SetResult(true);
            while(f.Outputs[0].texture==first[0]&&Time.realtimeSinceStartupAsDouble<until)
            {
                CollectionAssert.AreEqual(first,f.Outputs.Select(o=>o.texture));
                yield return null;
            }
            Assert.True(f.Outputs.All(o=>o.enabled&&o.texture is RenderTexture rt&&rt.IsCreated()&&!first.Contains(rt)),
                "All four new textures must be visible in the same rendered frame.");
            CheckFrames(f.Outputs,"Ready");
            var second=f.Outputs.Select(o=>o.texture).ToArray();
            var secondCameras=second.Select(t=>Resources.FindObjectsOfTypeAll<Camera>().Single(c=>c.targetTexture==t)).ToArray();
            int reads=f.Provider.Reads.Count;
            var timer=System.Diagnostics.Stopwatch.StartNew();
            f.Show(0,1,2,3);
            timer.Stop();
            Debug.Log("ASTRAL_FORMATION_RETURN elapsedMs="+timer.Elapsed.TotalMilliseconds);
            Assert.True(f.Outputs.All(o=>o.enabled&&o.texture),"Switching back must not leave tags over missing actors for even one frame.");
            CollectionAssert.AreEqual(first,f.Outputs.Select(o=>o.texture));
            CheckFrames(f.Outputs,"Return");
            Assert.True(cameras.All(c=>c.isActiveAndEnabled));
            Assert.True(secondCameras.All(c=>!c.isActiveAndEnabled&&!c.transform.parent.gameObject.activeSelf),
                "A squad held for reuse must not continue rendering.");
            f.Show(3,0,1,2);
            CollectionAssert.AreEqual(new[]{first[3],first[0],first[1],first[2]},f.Outputs.Select(o=>o.texture));
            CollectionAssert.AreEqual(frames,cameras.Select(c=>(c.orthographicSize,c.transform.localPosition)));
            CollectionAssert.AreEqual(centers,f.Outputs.Select(o=>o.rectTransform.TransformPoint(o.rectTransform.rect.center)));
            f.Show();Assert.False(f.Outputs.Any(o=>o.enabled||o.texture));
            f.Show(3,0,1,2);
            CollectionAssert.AreEqual(new[]{first[3],first[0],first[1],first[2]},f.Outputs.Select(o=>o.texture));
            Assert.That(f.Provider.Reads.Count,Is.EqualTo(reads));
            f.Close();
            yield return null;
            Assert.False(cameras.Concat(secondCameras).Any(c=>c));
            Assert.False(first.Concat(second).Any(t=>t));
        }

        [UnityTest]
        public IEnumerator ReturningDuringAColdLoadCannotReplaceOrClearTheReboundModel()
        {
            using var f=new Teams(2);
            f.Show(0);yield return f.Ready(1);
            var first=f.Outputs[0].texture;
            var gate=f.Provider.Delay(Address(B));
            f.Show(1);
            Assert.That(f.Outputs[0].texture,Is.SameAs(first));
            f.Show(-1,-1,0);
            Assert.True(f.Outputs[2].enabled&&f.Outputs[2].texture);
            Assert.That(f.Outputs[2].texture,Is.SameAs(first));
            gate.SetResult(true);
            yield return Wait(WaitForRelease());
            async Task WaitForRelease(){while(!f.Provider.Released.Contains(Address(B))&&!f.Page.Token.IsCancellationRequested)await Task.Yield();}
            Assert.That(f.Outputs[2].texture,Is.SameAs(first));
            Assert.False(f.Outputs[0].enabled||f.Outputs[0].texture);
            Assert.That(f.Provider.Reads.Count(p=>p==Address(A)),Is.EqualTo(1));
            f.Close();
        }

        [UnityTest]
        public IEnumerator ColdSwapChangesTagsWithModelsAndDropsFailedAndCancelledActors()
        {
            using var f=new Teams(4);
            f.Show(0);yield return f.Ready(1);
            var first=f.Outputs[0].texture;
            var gate=f.Provider.Delay(Address(B));
            f.Provider.Failure=Address("c1003");
            LogAssert.Expect(LogType.Exception,new Regex("IOException: Controlled formation model failure\\."));
            f.Show(-1,1,2);
            Assert.True(f.Tags[0].activeSelf&&!f.Tags[1].activeSelf&&!f.Tags[2].activeSelf);
            Assert.That(f.Outputs[0].texture,Is.SameAs(first));
            gate.SetResult(true);
            var until=Time.realtimeSinceStartupAsDouble+10;
            while(!f.Outputs[1].enabled&&Time.realtimeSinceStartupAsDouble<until)yield return null;
            Assert.True(f.Outputs[1].enabled&&f.Outputs[1].texture);
            Assert.True(!f.Tags[0].activeSelf&&f.Tags[1].activeSelf&&!f.Tags[2].activeSelf);
            Assert.False(f.Outputs[0].enabled||f.Outputs[2].enabled);
            var late=f.Provider.Delay(Address("c1004"));
            f.Show(3);
            f.Page.Dispose();
            late.SetResult(true);
            while(!f.Provider.Released.Contains(Address("c1004"))&&Time.realtimeSinceStartupAsDouble<until)yield return null;
            Assert.That(f.Provider.Released,Does.Contain(Address("c1004")));
            Assert.False(f.Outputs.Any(o=>o.enabled||o.texture));
        }

        // 在三支满编队之间轮换，检查切换帧的主线程分配和画面完整性。无参数，返回 IEnumerator 驱动跨帧测试。
        // 无入参。返回 IEnumerator，对三队真实模型分别验证首屏、预热切入、回切的等待帧数与相机预算。
        [UnityTest,Timeout(90000)]
        public IEnumerator ThirdSquadUsesIdleTimeWithoutAllocatingMoreCameras()
        {
            using var f=new Teams(12,true,new[]{"c1005","c2007","c2011","c2049","c1001","c1002","c1003","c1004","c1006","c1007","c1008","c1009"});
            f.Show(0,1,2,3);
            while(!f.Opening.IsCompleted)yield return null;
            Assert.True(f.Opening.Result);
            int startReads=f.Provider.Reads.Count;
            f.Preload(4,5,6,7);
            var warming=f.Warm(8,9,10,11);
            while(!warming.IsCompleted)yield return null;
            warming.GetAwaiter().GetResult();
            double deadline=Time.realtimeSinceStartupAsDouble+10;
            while((f.Provider.Reads.Count<startReads+8||f.Sources.Length!=8||f.Provider.Released.Count<4)
                &&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
            Assert.That(f.Sources.Length,Is.EqualTo(8));
            foreach(int first in new[]{4,8,4,0})
            {
                var old=f.Outputs[0].texture;
                int frame=Time.frameCount;
                double mark=Time.realtimeSinceStartupAsDouble;
                f.Show(first,first+1,first+2,first+3);
                while(f.Outputs[0].texture==old&&Time.frameCount-frame<30)yield return null;
                Debug.Log($"ASTRAL_SQUAD_WARM team={first/4+1} frames={Time.frameCount-frame} elapsedMs={(Time.realtimeSinceStartupAsDouble-mark)*1000:F2}");
                Assert.That(f.Outputs[0].texture,Is.Not.SameAs(old));
                Assert.That(Time.frameCount-frame,Is.LessThanOrEqualTo(5),"已解析的四个新席位只应消耗分帧绘制预算。");
                Assert.That(f.Sources.Length,Is.LessThanOrEqualTo(8));
                yield return null;
            }
        }

        [UnityTest,Timeout(90000)]
        public IEnumerator ThreeFullSquadsBoundSynchronousPreviewWork()
        {
            using var f=new Teams(12,true,new[]{"c1005","c2007","c2011","c2049","c1001","c1002","c1003","c1004","c1006","c1007","c1008","c1009"});
            yield return null;
            var seen = new HashSet<SkeletonPlayerSource>();
            long worst=0;
            for(int phase=0;phase<7;phase++)
            {
                int i=phase%3*4;
                var old=f.Outputs[0].texture;
                int reads=f.Provider.Reads.Count,frames=0;
                double start=Time.realtimeSinceStartupAsDouble,prior=start,peak=0;
                long before=UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                f.Show(i,i+1,i+2,i+3);
                long bytes=UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong()-before;
                double click=Time.realtimeSinceStartupAsDouble-start;
                while((phase==0?!f.Opening.IsCompleted:f.Outputs[0].texture==old)&&Time.realtimeSinceStartupAsDouble-start<20)
                {
                    if(phase>0)Assert.True(f.Outputs.All(o=>o.enabled&&o.texture));
                    yield return null;
                    double now=Time.realtimeSinceStartupAsDouble;
                    peak=Math.Max(peak,now-prior);
                    prior=now;
                    frames++;
                }
                Debug.Log($"ASTRAL_FORMATION_CYCLE phase={phase} elapsedMs={(Time.realtimeSinceStartupAsDouble-start)*1000:F1} clickMs={click*1000:F2} clickBytes={bytes} frames={frames} peakMs={peak*1000:F2} reads={f.Provider.Reads.Count-reads}");
                Assert.That(f.Outputs[0].texture,Is.Not.SameAs(old));
                Assert.True(f.Outputs.All(o=>o.enabled&&o.texture));
                seen.UnionWith(f.Sources);
                Assert.That(f.Sources.Length, Is.LessThanOrEqualTo(8), "最多八份有效模型租约。");
                worst=Math.Max(worst,bytes);
                yield return null;
            }
            f.Close();
            Assert.That(seen.Count, Is.EqualTo(12), "三队的相同源资源重新取得租约后应复用已解析的待机数据。");
            Assert.Less(worst,4L*1024*1024,"打开或切队的调用栈不应分配整份战斗骨骼。");
        }

        [UnityTest,Timeout(90000)]
        public IEnumerator ReadyModelRetentionIsBoundedAndUsesTheSelectedSkin()
        {
            using var f=new Teams(9);
            f.Show(0,1,2,3);yield return f.Ready();
            var first=f.Outputs[0].texture;
            f.Show(4,5,6,7);yield return f.Replaced(first);
            var second=f.Outputs.Select(o=>o.texture).ToArray();
            f.Show(8,5,6,7);yield return f.Replaced(second[0]);
            Assert.That(f.Provider.Released.Count(p=>p.EndsWith("/model",StringComparison.Ordinal)),Is.EqualTo(1),
                "Keep at most four active actors plus four recent ones.");
            f.Show(4,5,6,7);CollectionAssert.AreEqual(second,f.Outputs.Select(o=>o.texture));
            f.Heroes[4].elementId="ice";
            f.Show(4,5,6,7);yield return f.Replaced(second[0]);
            Assert.That(f.Outputs[0].texture,Is.Not.SameAs(second[0]),"A different skin must not reuse a stale player.");
            Assert.That(f.Provider.Reads.Count(p=>p==Address("c1005")),Is.EqualTo(2));
            f.Close();
        }

        static IEnumerator Wait(Task task)
        {
            float until=Time.realtimeSinceStartup+10;
            while(!task.IsCompleted&&Time.realtimeSinceStartup<until)yield return null;
            Assert.That(task.IsCompleted,Is.True,"The controlled provider must settle.");task.GetAwaiter().GetResult();
        }

        // Use a full token reader independent of the runtime shortcut. Skip unwanted
        // clips in the original to avoid allocating a 32 MB document as a JObject.
        static void AssertIdleOnly(string original,string actual,string id,string idle="idle")
        {
            Assert.That(actual.Length,Is.LessThan(original.Length),id+" still parses every combat animation");
            var reduced=JObject.Parse(actual);
            var clips=(JObject)reduced["animations"];
            Assert.That(clips.Properties().Select(p=>p.Name),Is.EqualTo(new[]{idle}),id);
            using var reader=new JsonTextReader(new StringReader(original));
            Assert.True(reader.Read());
            var kept=new HashSet<string>();
            bool matched=false;
            while(reader.Read()&&reader.TokenType==JsonToken.PropertyName)
            {
                var key=(string)reader.Value;
                Assert.True(kept.Add(key));Assert.True(reader.Read());
                if(key!="animations")
                {
                    Assert.True(JToken.DeepEquals(JToken.ReadFrom(reader),reduced[key]),id+" changed "+key);
                    continue;
                }
                while(reader.Read()&&reader.TokenType==JsonToken.PropertyName)
                {
                    var name=(string)reader.Value;Assert.True(reader.Read());
                    if(name!=idle){reader.Skip();continue;}
                    Assert.False(matched);
                    Assert.True(JToken.DeepEquals(JToken.ReadFrom(reader),clips[name]),id+" changed "+idle);
                    matched=true;
                }
            }
            Assert.True(matched,id+" lacks its original "+idle);
            CollectionAssert.AreEquivalent(kept,reduced.Properties().Select(p=>p.Name));
        }

        // 核对技能事件文本含换行转义的真实导出。无参数，返回 void，逐项验证裁剪后仅移除了非待机动画。
        [Test]
        public void EscapedLineBreakInCombatEventsKeepsTheIdleFastPath()
        {
            var asset = Fixture.Load("c1009", "Model");
            var bytes = asset.skeleton.bytes;
            int length = CharacterSkeletonArt.CompactIdlePreview(bytes);
            AssertIdleOnly(asset.skeleton.text, System.Text.Encoding.UTF8.GetString(bytes, 0, length), "c1009");
        }

        [UnityTest,Timeout(90000)]
        public IEnumerator FourReadyModelsUseOnlyTheOriginalIdleAndKeepEveryOtherRootField()
        {
            var ids=new[]{"c1005","c2007","c2011","c2049"};
            var views=ids.Select(id=>new Fixture(first:id)).ToArray();
            try
            {
                var watch=System.Diagnostics.Stopwatch.StartNew();
                var pending=Task.WhenAll(views.Select((view,i)=>view.Show(ids[i])));
                yield return Wait(pending);
                watch.Stop();
                Debug.Log("ASTRAL_FORMATION_FOUR showMs="+watch.ElapsedMilliseconds);
                for(int i=0;i<ids.Length;i++)
                {
                    string id=ids[i];var view=views[i];
                    var art=(CharacterSkeletonArt)view.Provider.Values[Address(id)];
                    Assert.True(view.HasSkeleton&&view.Output.enabled,id);
                    Assert.False(view.ReadThumbnail);
                    var source=view.Source;
                    string original=art.skeleton.text;
                    var copy=typeof(CharacterSkeletonArt).GetMethod("CopyIndexedIdle",BindingFlags.NonPublic|BindingFlags.Instance);
                    Assert.That(copy,Is.Not.Null,"常用模型应直接读取待机片段。");
                    var bytes=(byte[])copy.Invoke(art,null);
                    Assert.That(bytes,Is.Not.Null,id);
                    if(i==0)
                    {
                        var fresh=ScriptableObject.CreateInstance<CharacterSkeletonArt>();
                        var invalid=new TextAsset(" "+original.Substring(1));
                        try
                        {
                            fresh.skeleton=invalid;
                            Assert.That(copy.Invoke(fresh,null),Is.Null,"相同字节数的其他导出必须走完整读取");
                        }
                        finally{UnityEngine.Object.Destroy(fresh);UnityEngine.Object.Destroy(invalid);}
                    }
                    var all=art.skeleton.bytes;
                    int length=CharacterSkeletonArt.CompactIdlePreview(all);
                    Assert.That(bytes.Length,Is.EqualTo(length).And.LessThan(all.Length/2));
                    Assert.That(System.Text.Encoding.UTF8.GetString(bytes),Is.EqualTo(System.Text.Encoding.UTF8.GetString(all,0,length)),id);
                    Debug.Log("ASTRAL_FORMATION_SOURCE id="+id+" originalChars="+original.Length+" shownChars="+source.Json.Length);
                    AssertIdleOnly(original,source.Json,id);
                    Assert.That(source.Atlas,Is.EqualTo(art.atlas.text));
                    Assert.That(source.Scale,Is.EqualTo(art.scale));
                    Assert.That(source.PremultipliedAlpha,Is.EqualTo(art.premultipliedAlpha));
                    Assert.That(source.TemplateMaterial,Is.SameAs(art.materialTemplate));
                    CollectionAssert.AreEquivalent(art.pageNames,source.Textures.Keys);
                    for(int p=0;p<art.pages.Length;p++)Assert.That(source.Textures[art.pageNames[p]],Is.SameAs(art.pages[p]));
                    Assert.True(art.CreateSource().Json==original,"The shared source still needs every combat clip.");
                }
            }
            finally{foreach(var view in views)view.Dispose();}
        }

        [UnityTest]
        public IEnumerator ModelLeaseOnlyRetainsThePreparedPreview()
        {
            const string id="c1005";
            using var f=new Fixture(first:id);
            yield return Wait(f.Show(id));
            Assert.True(f.HasSkeleton);
            Assert.That(f.Source.Json.Length,Is.LessThan(((CharacterSkeletonArt)f.Provider.Values[Address(id)]).skeleton.text.Length));
            var lease=f.ModelLease;
            Assert.True(ReferenceEquals(lease.Value,f.Source),"The page still holds the full combat JSON alongside its idle preview.");
            Assert.That(f.Provider.Released,Does.Not.Contain(Address(id)),"Borrowed textures must stay leased.");
            yield return Wait(f.Show(null));
            Assert.That(lease.Value,Is.Null);
            Assert.That(f.Provider.Released.Count(p=>p==Address(id)),Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ModelIsPreparedBeforeAnInactiveRendererEverCreatesItsPlayer()
        {
            using var view=new Fixture();
            view.Output.gameObject.SetActive(false);
            yield return Wait(view.Show(A));
            Assert.That(view.Source,Is.Not.Null);
            Assert.That(typeof(SkeletonPlayerSource).GetField("ParsedData",Private).GetValue(view.Source),Is.Not.Null,
                "Do not parse the whole live skeleton on first render.");
        }

        // 验证 Unicode 转义和新版导出都能完整解析。无参数，返回 IEnumerator 等待后台任务。
        [UnityTest]
        public IEnumerator FullFallbackRigIsAlsoPreparedBeforeActivationWithoutLosingAnyTracks()
        {
            foreach(string id in new[]{"c1009","c1055"})
            {
                using var view=new Fixture(first:id);
                if (id == "c1009")
                {
                    // 同一事件将换行改写为等价的 Unicode 转义。只修改夹具的私有副本。
                    var copy = view.Own(Object.Instantiate((CharacterSkeletonArt)view.Provider.Values[Address(id)]));
                    string source = copy.skeleton.text;
                    copy.skeleton = view.Own(new TextAsset(source.Replace("\\n", "\\u000a")));
                    Assert.That(copy.skeleton.text.Length, Is.GreaterThan(source.Length));
                    view.Provider.Values[Address(id)] = copy;
                }
                view.Output.gameObject.SetActive(false);
                yield return Wait(view.Show(id));
                Assert.That(view.Source,Is.Not.Null,id);
                Assert.True(view.Source.Json==((CharacterSkeletonArt)view.Provider.Values[Address(id)]).skeleton.text,id);
                Assert.That(typeof(SkeletonPlayerSource).GetField("ParsedData",Private).GetValue(view.Source),Is.Not.Null,
                    id+" must not defer its full parse to the first visible frame.");
            }
        }

        [UnityTest]
        public IEnumerator IdlePreviewRetainsRuntimeGeometryColoursAndBlendModes()
        {
            const string id="c1005";
            using var view=new Fixture(first:id);
            view.Output.gameObject.SetActive(false);
            yield return Wait(view.Show(id));
            var original=((CharacterSkeletonArt)view.Provider.Values[Address(id)]).CreateSource();
            var factory=new SkeletonPlayerFactory();
            using var full=factory.Create(original,view.Output.transform);
            using var preview=factory.Create(view.Source,view.Output.transform);
            foreach(var player in new[]{full,preview})
            {
                if(player.Skins.Contains("fire"))player.SetSkin("fire");
                player.Play("idle",true);
            }
            Assert.That(preview.Duration,Is.EqualTo(full.Duration));
            foreach(float fraction in new[]{0f,.33f,.84f})
            {
                full.Seek(full.Duration*fraction);
                preview.Seek(preview.Duration*fraction);
                var a=full.Root.GetComponent<MeshFilter>().sharedMesh;
                var b=preview.Root.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(a.vertexCount,Is.GreaterThan(0));
                Assert.True(a.vertices.SequenceEqual(b.vertices)&&a.triangles.SequenceEqual(b.triangles),"Geometry");
                Assert.True(a.uv.SequenceEqual(b.uv)&&a.colors.SequenceEqual(b.colors),"Texture coordinates and light tint");
                var darkA=new List<Vector4>();var darkB=new List<Vector4>();
                a.GetUVs(1,darkA);b.GetUVs(1,darkB);
                Assert.True(darkA.SequenceEqual(darkB),"Dark tint");
                var first=full.Root.GetComponent<MeshRenderer>().sharedMaterials;
                var second=preview.Root.GetComponent<MeshRenderer>().sharedMaterials;
                Assert.That(second.Length,Is.EqualTo(first.Length).And.GreaterThan(0));
                for(int i=0;i<first.Length;i++)
                {
                    Assert.That(second[i].mainTexture,Is.SameAs(first[i].mainTexture));
                    Assert.That(second[i].shader,Is.SameAs(first[i].shader));
                    foreach(string key in new[]{"_PremultipliedAlpha","_PmaSrgb","_SrcBlend","_DstBlend"})
                        Assert.That(second[i].GetFloat(key),Is.EqualTo(first[i].GetFloat(key)),key);
                }
            }
        }

        [Test]
        public void MiniatureCanFallBackToBattleIdleButLeavesUnknownLayoutsIntact()
        {
            var project=typeof(ArenaDraftBinder).Assembly.GetType("AstralOath.Client.Arena.ArenaHeroSurface",true)
                .GetMethod("IdleJson",BindingFlags.NonPublic|BindingFlags.Static);
            string Preview(string json)=>(string)project.Invoke(null,new object[]{json});
            using var view=new Fixture();
            string original=((CharacterSkeletonArt)view.Provider.Values[Address(A)]).skeleton.text;
            string alternate=original.Replace("\"idle\":{\"slots\":{","\"standby\":{\"slots\":{");
            AssertIdleOnly(alternate,Preview(alternate),A,"b_idle");
            void Full(string json)=>Assert.True(ReferenceEquals(json,Preview(json)),"Unrecognized input must retain the full source.");
            Full(alternate.Replace("\"b_idle\":{\"slots\":{","\"standby2\":{\"slots\":{"));
            Full(original.Replace("\"idle\":{\"slots\":{","\"i\\u0064le\":{\"slots\":{"));
            Full(original.Replace("\"idle\":{\"slots\":{","\"idle\": {\"slots\":{"));
            Full(original.Substring(0,original.Length-1)+",\"other\":{\"nested\":{\"data\":[1]}}}");
            Full(original.Replace("\"spine\":\"2.1.27\"","\"spine\":\"3.8\""));
        }

        [UnityTest]
        public IEnumerator ReturningToTheSameHeroCannotReuseAnExpiredPreparation()
        {
            using var f=new Fixture();
            var late=f.Provider.Delay(Address(A));
            var first=f.Show(A);
            f.Provider.Gates.Remove(Address(A));
            var middle=f.Show(B);
            var last=f.Show(A);
            Assert.That(f.Show(A),Is.SameAs(last));
            yield return Wait(last);
            var selected=f.Source;
            Assert.That(selected,Is.Not.Null);
            late.SetResult(true);
            yield return Wait(Task.WhenAll(first,middle));
            yield return null;
            Assert.That(f.Source,Is.SameAs(selected));
            Assert.True(f.Output.enabled);
            Assert.That(f.Provider.Released.Count(p=>p==Address(A)),Is.EqualTo(1));
            Assert.That(f.Provider.Released.Count(p=>p==Address(B)),Is.EqualTo(1));
            yield return Wait(f.Show(string.Empty));
            Assert.That(f.Source,Is.Null);
            CollectionAssert.AreEquivalent(f.Provider.Reads,f.Provider.Released);
        }

        [UnityTest]
        public IEnumerator PendingModelDoesNotLoadOrDisplayARoundPortrait()
        {
            using var f=new Fixture();var gate=f.Provider.Delay(Address(A));
            var pending=f.Show(A);yield return null;
            Assert.That(pending.IsCompleted,Is.False);
            Assert.That(f.ReadThumbnail,Is.False,"A formation actor must not acquire a thumbnail while waiting for its model.");
            Assert.That(f.Fallback.enabled,Is.False,"The real delayed model must not temporarily become a round portrait.");
            Assert.That(f.Fallback.sprite,Is.Null);
            gate.SetResult(true);yield return Wait(pending);
            Assert.That(f.HasSkeleton,Is.True);Assert.That(f.Output.enabled,Is.True);Assert.That(f.Fallback.enabled,Is.False);
        }

        [UnityTest]
        public IEnumerator AChangedSlotDropsTheLatePreviousModelWithoutThumbnailReads()
        {
            using var f=new Fixture();var gate=f.Provider.Delay(Address(A));
            var previous=f.Show(A);var current=f.Show(B);yield return Wait(current);
            string expected=((CharacterSkeletonArt)f.Provider.Values[Address(B)]).skeleton.text;
            AssertIdleOnly(expected,f.Json,B);
            var shown=f.Source;
            gate.SetResult(true);yield return Wait(previous);yield return null;
            Assert.That(f.Source,Is.SameAs(shown),"Late A must not overwrite B.");
            Assert.That(f.HasSkeleton,Is.True);Assert.That(f.ReadThumbnail,Is.False);
            Assert.That(f.Provider.Released,Does.Contain(Address(A)),"A late lease must still release.");
        }

        [UnityTest]
        public IEnumerator ModelFailureStillReportsTheErrorWithoutSubstitutingAPortrait()
        {
            using var f=new Fixture();f.Provider.Failure=Address(A);
            LogAssert.Expect(LogType.Exception,new Regex("IOException: Controlled formation model failure\\."));
            yield return Wait(f.Show(A));
            Assert.That(f.HasSkeleton,Is.False);Assert.That(f.Output.enabled,Is.False);
            Assert.That(f.ReadThumbnail,Is.False);Assert.That(f.Fallback.enabled,Is.False);Assert.That(f.Fallback.sprite,Is.Null);
        }

        [UnityTest]
        public IEnumerator PortraitUseRetainsItsDetailFallbackUntilTheActualPortraitLoads()
        {
            using var f=new Fixture(portrait:true);var gate=f.Provider.Delay(Address(A,true));
            var pending=f.Show(A);yield return null;
            Assert.That(f.Fallback.enabled,Is.True);Assert.That(f.Fallback.sprite,Is.SameAs(f.Picture));
            Assert.That(f.ReadThumbnail,Is.False,"Portrait fallback remains the detail sprite, never a thumbnail.");
            gate.SetResult(true);yield return Wait(pending);
            Assert.That(f.HasSkeleton,Is.True);Assert.That(f.Output.enabled,Is.True);Assert.That(f.Fallback.enabled,Is.False);
            Assert.True(f.Json==((CharacterSkeletonArt)f.Provider.Values[Address(A,true)]).skeleton.text);
        }
    }
}
#endif
