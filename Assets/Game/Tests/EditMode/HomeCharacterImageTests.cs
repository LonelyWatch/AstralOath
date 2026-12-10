using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class HomeCharacterImageTests
    {
        sealed class Assets : IAssetService
        {
            internal readonly Dictionary<string,Object> data = new Dictionary<string,Object>();
            internal int groupReads, groupDrops;
            internal Action onGroupDrop;
            public Task<T> LoadAsync<T>(string address, BindingScope owner) where T:Object
            {
                if(address.Contains("/thumbs/")) { groupReads++; owner.Add(()=>{groupDrops++; onGroupDrop?.Invoke();}); }
                return Task.FromResult((T)data[address]);
            }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator RebindingVisibleImageChangesTemplateAndClosingClearsSprite()
        {
            var task=CheckAsync();
            while(!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator ProviderLifetimeClosingClearsImageBeforeGroupHandleRelease()
        {
            var task=CheckReleaseAsync();
            while(!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        static async Task CheckReleaseAsync()
        {
            var assets=new Assets();
            var index=new TextAsset(CharacterArtIndexTests.Index(CharacterArtIndexTests.Row("c1001")));
            var group=ScriptableObject.CreateInstance<CharacterThumbGroup>();
            var texture=new Texture2D(1,1);
            var sprite=Sprite.Create(texture,new Rect(0,0,1,1),Vector2.zero);
            var row=new GameObject("row",typeof(RectTransform),typeof(Image));
            try
            {
                using var lifetime=new BindingScope(default);
                using var window=new BindingScope(default);
                group.heroes=new[]{new CharacterThumbGroup.Entry{id="c1001",sprite=sprite}};
                assets.data[CharacterArtIndex.Address]=index;
                assets.data["character/ui/thumbs/g0031"]=group;
                var image=row.GetComponent<Image>();
                bool clearedBeforeRelease=false;
                assets.onGroupDrop=()=>clearedBeforeRelease=image.sprite==null && !image.enabled;
                var images=new HeroArtImages(await CharacterUiArt.CreateAsync(assets,lifetime),window);
                images.Thumb(image,"c1001");
                Assert.That(image.sprite,Is.SameAs(sprite));
                lifetime.Dispose();
                Assert.That(assets.groupDrops,Is.EqualTo(1));
                Assert.That(clearedBeforeRelease,Is.True,"The display must detach before the asset service releases the thumbnail handle.");
                Assert.That(window.Token.IsCancellationRequested,Is.False);
            }
            finally
            {
                foreach(var obj in new Object[]{row,sprite,texture,group,index}) Object.DestroyImmediate(obj);
            }
        }

        async Task CheckAsync()
        {
            var type=typeof(HomeHeroArt).Assembly.GetType("AstralOath.Client.Home.HeroArtImages");
            Assert.That(type,Is.Not.Null,"Home image slots must acquire only the displayed use.");
            var assets=new Assets();
            var index=new TextAsset(CharacterArtIndexTests.Index(CharacterArtIndexTests.Row("c1001"),CharacterArtIndexTests.Row("c1002")));
            var group=ScriptableObject.CreateInstance<CharacterThumbGroup>();
            var tex=new Texture2D(2,2);
            var a=Sprite.Create(tex,new Rect(0,0,1,1),Vector2.zero);
            var b=Sprite.Create(tex,new Rect(1,1,1,1),Vector2.zero);
            var row=new GameObject("row",typeof(RectTransform),typeof(Image));
            try
            {
                using var owner=new BindingScope(CancellationToken.None);
                assets.data[CharacterArtIndex.Address]=index;
                assets.data["character/ui/thumbs/g0031"]=group;
                group.heroes=new[]{new CharacterThumbGroup.Entry{id="c1001",sprite=a},new CharacterThumbGroup.Entry{id="c1002",sprite=b}};
                var images=Activator.CreateInstance(type, await CharacterUiArt.CreateAsync(assets,owner),owner);
                var image=row.GetComponent<Image>();
                var thumb=type.GetMethod("Thumb");
                void Paint(string hero)=>thumb.Invoke(images,new object[]{image,hero});
                Paint("c1001");Paint("c1001");
                Assert.That(image.sprite,Is.SameAs(a));
                Assert.That(assets.groupReads,Is.EqualTo(1));
                Paint("c1002");
                Assert.That(image.sprite,Is.SameAs(b));
                Assert.That(assets.groupDrops,Is.EqualTo(1));
                owner.Dispose();
                Assert.That(image.sprite,Is.Null);
                Assert.That(assets.groupDrops,Is.EqualTo(2));
            }
            finally
            {
                foreach(var obj in new Object[]{row,a,b,tex,group,index})Object.DestroyImmediate(obj);
            }
        }
    }
}
