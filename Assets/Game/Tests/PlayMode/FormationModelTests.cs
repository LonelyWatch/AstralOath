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
using AstralOath.Client.CharacterPresentation;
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
            static CharacterSkeletonArt Load(string id,string kind)
            {
                string path="Assets/Game/Modules/CharacterPresentation/Res/Characters/"+id.ToUpperInvariant()+"/Ui/"+kind+".asset";
                var result=AssetDatabase.LoadAssetAtPath<CharacterSkeletonArt>(path);
                Assert.That(result,Is.Not.Null,"Exercise the real imported skeleton: "+path);return result;
            }
            static string Guid(string id)=>new string(id==B?'2':'1',32);
            static string Row(string id)
            {
                string sprite="character/ui/sprite/"+Guid(id),skeleton="character/ui/skeleton/"+id+"/";
                return "{\"id\":\""+id+"\",\"thumbnailGroupAddress\":\""+Group(id)+"\",\"detailAddress\":\""+sprite+"\",\"wideAddress\":\""+sprite+"\",\"cardAddress\":\""+sprite+"\",\"portraitAddress\":\""+skeleton+"portrait\",\"modelAddress\":\""+skeleton+"model\",\"skills\":[]}";
            }
            T Own<T>(T value) where T:Object{owned.Add(value);return value;}
            internal Task Show(string id)=> (Task)surface.GetType().GetMethod("ShowAsync",Private).Invoke(surface,new object[]{id,"fire"});
            internal bool HasSkeleton=>(bool)surface.GetType().GetProperty("HasSkeleton",Private).GetValue(surface);
            internal SkeletonPlayerSource Source=>(SkeletonPlayerSource)renderer.GetType().GetField("source",Private).GetValue(renderer);
            internal string Json=>Source?.Json;
            internal bool ReadThumbnail=>Provider.Reads.Any(p=>p.StartsWith("character/ui/thumbs/",StringComparison.Ordinal));
            public void Dispose()
            {
                ((IDisposable)surface).Dispose();lifetime.Dispose();
                foreach(var gate in Provider.Gates.Values)gate.TrySetResult(true);
                ((IDisposable)renderer).Dispose();
                for(int i=owned.Count-1;i>=0;i--)if(owned[i])Object.DestroyImmediate(owned[i]);
            }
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
        public IEnumerator ModelIsPreparedBeforeAnInactiveRendererEverCreatesItsPlayer()
        {
            using var view=new Fixture();
            view.Output.gameObject.SetActive(false);
            yield return Wait(view.Show(A));
            Assert.That(view.Source,Is.Not.Null);
            Assert.That(typeof(SkeletonPlayerSource).GetField("ParsedData",Private).GetValue(view.Source),Is.Not.Null,
                "Do not parse the whole live skeleton on first render.");
        }

        [UnityTest]
        public IEnumerator FullFallbackRigIsAlsoPreparedBeforeActivationWithoutLosingAnyTracks()
        {
            // c1009 contains an escaped event field, c1055 is an actual 3.8 export.
            foreach(string id in new[]{"c1009","c1055"})
            {
                using var view=new Fixture(first:id);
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
