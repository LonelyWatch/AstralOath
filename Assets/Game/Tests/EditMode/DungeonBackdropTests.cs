using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonBackdropTests
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static string[] Types=>DungeonSelection.Categories.SelectMany(DungeonSelection.Types).ToArray();

        // 无参数，返回 void。显式配置的类型背景优先，类别封面不参与背景解析。
        [Test]
        public void ExplicitTypeBackdropsOverrideAnySharedBackground()
        {
            WithArt((art,images)=>
            {
                var method=typeof(DungeonUiArt).GetMethod("StageBackdrop",Members);
                Assert.That(method,Is.Not.Null,"Stage backgrounds are keyed by dungeon types, not their five menu categories.");
                for(int i=0;i<Types.Length;i++)
                    for(int difficulty=0;difficulty<=7;difficulty++)
                        Assert.That(method.Invoke(art,new object[]{Types[i]}),Is.SameAs(images[i]));
                Assert.That(method.Invoke(art,new object[]{"unknown"}),Is.Null);
            });
        }

        [UnityTest]
        public IEnumerator ReturningToTheSameTypeKeepsItsBackdropAndBackingOutClearsTheSelection()
        {
            Task work=WithArtAsync(Menu);
            while(!work.IsCompleted)yield return null;work.GetAwaiter().GetResult();
        }
        static async Task Menu(DungeonUiArt art,Sprite[] images)
        {
            var prefab=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonMenu.prefab");
            var root=Object.Instantiate(prefab);((RectTransform)root.transform).sizeDelta=new Vector2(1920,1080);
            var map=root.GetComponent<BindingMap>();BindingScope owner=null;
            var services=new DungeonUiServices{Art=art,ReadPage=_=>Task.FromResult(new DungeonPageDto{rank=70,stages=new[]{Stage(1),Stage(7)}})};
            var binder=new DungeonMenuBinder(new DungeonMenu(map),new Locale(),services,(_,__)=>Task.CompletedTask,()=>Task.CompletedTask);
            try
            {
                owner=new BindingScope(CancellationToken.None);await binder.OpenAsync(owner,Stage(1));
                var expected=images[Array.IndexOf(Types,"gold")];
                Assert.That(map.Require<Image>("categoryArt").sprite,Is.SameAs(expected),"The difficulty page must show the selected type's background, not its category card.");
                var topShade=map.Require<Image>("stageTopShade");
                Assert.That(topShade.enabled,Is.True,"The selected landscape enables its header fade.");
                Assert.That(topShade.rectTransform.parent,Is.SameAs(root.transform),"The header fade spans the viewport rather than the fixed-width design layer.");
                Assert.That(topShade.rectTransform.anchorMin,Is.EqualTo(new Vector2(0,1)));
                Assert.That(topShade.rectTransform.anchorMax,Is.EqualTo(Vector2.one));
                Assert.That(topShade.rectTransform.sizeDelta,Is.EqualTo(new Vector2(0,169.5f)));
                var fitter=map.Require<Image>("categoryArt").GetComponent<AspectRatioFitter>();
                Assert.That(fitter,Is.Not.Null);Assert.That(fitter.aspectMode,Is.EqualTo(AspectRatioFitter.AspectMode.EnvelopeParent));
                Assert.That(fitter.aspectRatio,Is.EqualTo(16f/9f).Within(.0001f));
                owner.Dispose();owner=new BindingScope(CancellationToken.None);await binder.OpenAsync(owner,Stage(7));
                Assert.That(map.Require<Image>("categoryArt").sprite,Is.SameAs(expected),"Changing difficulty must not reroll the type's theme.");
                map.Require<GameButton>("back").onClick.Invoke();
                Assert.That(map.Require<Image>("categoryArt").sprite,Is.Null);
                Assert.That(map.Require<Image>("categoryArt").enabled,Is.False);
                Assert.That(topShade.enabled,Is.False,"Returning to the category directory removes the landscape's header fade.");
                owner.Dispose();owner=new BindingScope(CancellationToken.None);await binder.OpenAsync(owner);
                Assert.That(map.Require<Image>("categoryArt").sprite,Is.Null,"A menu reopened after Back must not retain the old selected background.");
                Assert.That(topShade.enabled,Is.False);
            }
            finally{owner?.Dispose();Object.DestroyImmediate(root);}
        }
        static DungeonStageDto Stage(int difficulty)=>new DungeonStageDto{id="gold_"+difficulty,typeId="gold",difficulty=difficulty,
            displayName="Gold",unlockRank=1,unlocked=true,battleAvailable=true};

        static void WithArt(Action<DungeonUiArt,Sprite[]> inspect)
        {
            var art=MakeArt(out var texture,out var images);
            try{inspect(art,images);}
            finally{DestroyArt(art,texture,images);}
        }
        static async Task WithArtAsync(Func<DungeonUiArt,Sprite[],Task> inspect)
        {
            var art=MakeArt(out var texture,out var images);
            try{await inspect(art,images);}
            finally{DestroyArt(art,texture,images);}
        }
        // texture（out Texture2D）为测试纹理，images（out Sprite[]）分别模拟各类型与分类卡。返回 DungeonUiArt。
        static DungeonUiArt MakeArt(out Texture2D texture,out Sprite[] images)
        {
            var art=ScriptableObject.CreateInstance<DungeonUiArt>();texture=new Texture2D(16,9);
            var source=texture;images=Enumerable.Range(0,Types.Length+1).Select(i=>Sprite.Create(source,new Rect(0,0,16,9),Vector2.one*.5f,1)).ToArray();
            var cards=images;
            art.categories=DungeonSelection.Categories.Select(id=>new DungeonUiArt.Entry{id=id,image=cards[Types.Length]}).ToArray();
            var entries=Types.Select((id,i)=>new DungeonUiArt.Entry{id=id,image=cards[i]}).ToArray();
            typeof(DungeonUiArt).GetField("stageBackdrops",Members)?.SetValue(art,entries);
            return art;
        }
        static void DestroyArt(DungeonUiArt art,Texture2D texture,Sprite[] images)
        {Object.DestroyImmediate(art);foreach(var image in images)Object.DestroyImmediate(image);Object.DestroyImmediate(texture);}
        sealed class Locale:ILocaleService
        {
            public string TextLocale=>"zh-CN";public string VoiceLocale=>"ja-JP";
            public event Action TextChanged{add{}remove{}}
            public void SelectText(string locale){}public void SelectVoice(string locale){}public string Resolve(string key)=>key;
        }
    }
}
