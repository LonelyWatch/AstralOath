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
        const string A="c1001",B="c1002",Group="character/ui/thumbs/g0031";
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
            internal Fixture(bool portrait=false)
            {
                var root=Own(new GameObject("FormationModels",typeof(RectTransform),typeof(Canvas)));
                root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
                var model=new GameObject("Model",typeof(RectTransform),typeof(RawImage));model.transform.SetParent(root.transform,false);
                Output=model.GetComponent<RawImage>();Output.rectTransform.sizeDelta=new Vector2(320,440);
                var fallback=new GameObject("Fallback",typeof(RectTransform),typeof(Image));fallback.transform.SetParent(root.transform,false);
                Fallback=fallback.GetComponent<Image>();Fallback.enabled=false;
                var texture=Own(new Texture2D(2,2));Picture=Own(Sprite.Create(texture,new Rect(0,0,2,2),Vector2.one*.5f));
                var group=Own(ScriptableObject.CreateInstance<CharacterThumbGroup>());
                group.heroes=new[]{new CharacterThumbGroup.Entry{id=A,sprite=Picture},new CharacterThumbGroup.Entry{id=B,sprite=Picture}};
                Provider.Values[Group]=group;
                foreach(string id in new[]{A,B})
                {
                    Provider.Values[Address(id)]=Load(id,"Model");
                    Provider.Values[Address(id,true)]=Load(id,"Portrait");
                    Provider.Values["character/ui/sprite/"+Guid(id)]=Picture;
                }
                Provider.Values[CharacterArtIndex.Address]=Own(new TextAsset("{\"schema\":1,\"heroes\":["+Row(A)+","+Row(B)+"]}"));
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
            static string Guid(string id)=>new string(id==A?'1':'2',32);
            static string Row(string id)
            {
                string sprite="character/ui/sprite/"+Guid(id),skeleton="character/ui/skeleton/"+id+"/";
                return "{\"id\":\""+id+"\",\"thumbnailGroupAddress\":\""+Group+"\",\"detailAddress\":\""+sprite+"\",\"wideAddress\":\""+sprite+"\",\"cardAddress\":\""+sprite+"\",\"portraitAddress\":\""+skeleton+"portrait\",\"modelAddress\":\""+skeleton+"model\",\"skills\":[]}";
            }
            T Own<T>(T value) where T:Object{owned.Add(value);return value;}
            internal Task Show(string id)=> (Task)surface.GetType().GetMethod("ShowAsync",Private).Invoke(surface,new object[]{id,"fire"});
            internal bool HasSkeleton=>(bool)surface.GetType().GetProperty("HasSkeleton",Private).GetValue(surface);
            internal string Json=>((SkeletonPlayerSource)renderer.GetType().GetField("source",Private).GetValue(renderer))?.Json;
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
            Assert.That(f.Json==expected,Is.True,"The new slot must show B before A completes.");
            gate.SetResult(true);yield return Wait(previous);yield return null;
            Assert.That(f.Json==expected,Is.True,"Late A must not overwrite B.");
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
        }
    }
}
#endif
