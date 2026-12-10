#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Editor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public class HeroRowArtLeaseTests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

        sealed class Source : IAssetService
        {
            internal readonly List<string> read = new List<string>(), dropped = new List<string>();
            public Task<T> LoadAsync<T>(string address,BindingScope owner) where T:Object
            {
                read.Add(address);
                var value = TestCharacterArt.Read<T>(address);
                owner.Add(()=>dropped.Add(address));
                return Task.FromResult(value);
            }
        }

        [UnityTest]
        public IEnumerator BagRowSharesDuplicateTemplateAndReleasesOnReuseAndClose()
        {
            var source = new Source();
            using var window = new BindingScope(default);
            var service = CharacterUiArt.CreateAsync(source,window).GetAwaiter().GetResult();
            var prefab=NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var row=Object.Instantiate(prefab.GetComponent<BindingMap>().Require<GameObject>("bagRow"));
            try
            {
                var cardType=typeof(HeroInventoryBinder).GetNestedType("Card",BindingFlags.NonPublic);
                var card=Activator.CreateInstance(cardType,Members,null,new object[]{row,false},null);
                var display=cardType.GetMethod("Display",Members);
                cardType.GetField("Images",Members).SetValue(card,new HeroArtImages(service,window));
                void Paint(string instance,string template)
                {
                    var item=new HeroInventoryItem{instanceId=instance,templateId=template,stars=3,level=1};
                    display.Invoke(card,new object[]{item,instance,"Lv.1",new HomeHeroArt.Hero{id=template},null,null,false,0});
                }

                var face=row.GetComponent<BindingMap>().Require<Image>("portrait");
                const string group="character/ui/thumbs/g0031";
                Paint("one","c1001");
                Paint("two","c1001");
                Assert.That(face.sprite,Is.SameAs(TestCharacterArt.Thumb("c1001")));
                Assert.That(source.read,Is.EqualTo(new[]{CharacterArtIndex.Address,group}));
                Paint("three","c1002");
                Assert.That(face.sprite,Is.SameAs(TestCharacterArt.Thumb("c1002")));
                Assert.That(source.dropped,Is.EqualTo(new[]{CharacterArtIndex.Address,group}));
                cardType.GetMethod("ClearArt",Members).Invoke(card,null);
                Assert.That(face.sprite,Is.Null);
                Paint("one","c1001");
                window.Dispose();
                Assert.That(face.sprite,Is.Null);
                Assert.That(source.dropped,Is.EquivalentTo(source.read));
                yield return null;
            }
            finally { Object.Destroy(row); }
        }
    }
}
#endif
