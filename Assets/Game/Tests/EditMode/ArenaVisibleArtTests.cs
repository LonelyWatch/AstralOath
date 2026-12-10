using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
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
    public sealed class ArenaVisibleArtTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        const string A = "c1001", B = "c1002", Card = "character/ui/sprite/";
        const string First = CharacterArtIndexTests.GuidA, Second = "22222222222222222222222222222222";
        const string Group = "character/ui/thumbs/g0031";
        readonly List<Object> owned = new();
        Assets assets;
        BindingScope scope;
        CharacterUiArt art;
        Sprite a, b;

        sealed class Assets : IAssetService
        {
            internal readonly Dictionary<string,Object> Values = new();
            internal readonly List<string> Reads = new(), Released = new();
            internal readonly TaskCompletionSource<bool> Gate = new();
            internal Action<string> OnRelease;
            internal string Block;

            public async Task<T> LoadAsync<T>(string address, BindingScope owner) where T : Object
            {
                Reads.Add(address);
                if (address == Block) await Gate.Task;
                owner.Add(() => { Released.Add(address); OnRelease?.Invoke(address); });
                return (T)Values[address];
            }
        }

        T Own<T>(T value) where T : Object { owned.Add(value); return value; }
        static string Model(string id) => "character/ui/skeleton/" + id + "/model";
        static Type ArenaType(string name) => typeof(ArenaDraftBinder).Assembly.GetType("AstralOath.Client.Arena." + name, true);
        static object New(Type type, params object[] args) => Activator.CreateInstance(type, Private, null, args, null);
        static object Call(object obj, string method, params object[] args) => obj.GetType().GetMethod(method, Private).Invoke(obj, args);
        static ArenaDraftArt.Hero Hero(string id) => new() { Id = id, Name = id };
        static IEnumerator Until(Func<bool> done)
        {
            float deadline = Time.realtimeSinceStartup + 5;
            while (!done() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(done(), Is.True);
        }

        [SetUp]
        public void Prepare()
        {
            scope = new BindingScope(default);
            assets = new Assets();
            var page = Own(new Texture2D(2, 2));
            a = Own(Sprite.Create(page, new Rect(0, 0, 1, 1), Vector2.zero));
            b = Own(Sprite.Create(page, new Rect(1, 1, 1, 1), Vector2.zero));
            assets.Values[Card + First] = a;
            assets.Values[Card + Second] = b;
            var group = Own(ScriptableObject.CreateInstance<CharacterThumbGroup>());
            group.heroes = new[] { new CharacterThumbGroup.Entry { id = A, sprite = a }, new CharacterThumbGroup.Entry { id = B, sprite = b } };
            assets.Values[Group] = group;
            foreach (string id in new[] { A, B })
            {
                var model = Own(ScriptableObject.CreateInstance<CharacterSkeletonArt>());
                model.skeleton = Own(new TextAsset(id)); model.atlas = Own(new TextAsset("hero.png"));
                model.pages = new[] { page }; model.pageNames = new[] { "hero.png" };
                assets.Values[Model(id)] = model;
            }
            assets.Values[CharacterArtIndex.Address] = Own(new TextAsset(CharacterArtIndexTests.Index(
                CharacterArtIndexTests.Row(A), CharacterArtIndexTests.Row(B).Replace(First, Second))));
            art = CharacterUiArt.CreateAsync(assets, scope).GetAwaiter().GetResult();
        }

        [TearDown]
        public void Cleanup()
        {
            assets.Gate.TrySetResult(true);
            scope.Dispose();
            for (int i = owned.Count - 1; i >= 0; i--) Object.DestroyImmediate(owned[i]);
            owned.Clear();
        }

        [UnityTest]
        public IEnumerator ReusedDraftRowDropsLateCardAndReleasesOnScrollOut()
        {
            var page = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab");
            var row = Own(Object.Instantiate(page.GetComponent<BindingMap>().Require<GameObject>("row")));
            row.SetActive(true);
            var map = row.GetComponent<BindingMap>();
            var catalogue = Own(ScriptableObject.CreateInstance<ArenaDraftArt>());
            var choice = New(typeof(ArenaDraftBinder).GetNestedType("Choice", BindingFlags.NonPublic),
                map, catalogue, false, false, false, false, null);
            var face = map.Require<Image>("portrait");
            void Set(string id) => Call(choice, "Set", id, Hero(id), true, false, false);
            void Visible(bool value) => Call(choice, "UpdateArt", art, scope, value);
            assets.Block = Card + First;
            Set(A); Visible(false);
            Assert.That(assets.Reads, Is.EqualTo(new[] { CharacterArtIndex.Address }));
            Visible(true);
            Set(B); Visible(true);
            yield return Until(() => face.sprite == b);
            assets.Gate.SetResult(true);
            yield return Until(() => assets.Released.Contains(Card + First));
            Assert.That(face.sprite, Is.SameAs(b));
            Visible(false);
            Assert.That(face.sprite, Is.Null);
            Assert.That(assets.Released, Is.EquivalentTo(assets.Reads));
        }

        [UnityTest]
        public IEnumerator ProviderExitUnbindsDraftCardAndTowerBadgeBeforeTheirHandles()
        {
            using var display = new BindingScope(default);
            var page = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab");
            var row = Own(Object.Instantiate(page.GetComponent<BindingMap>().Require<GameObject>("row")));
            row.SetActive(true);
            var rowMap = row.GetComponent<BindingMap>();
            var face = rowMap.Require<Image>("portrait");
            var catalogue = Own(ScriptableObject.CreateInstance<ArenaDraftArt>());
            var choice = New(typeof(ArenaDraftBinder).GetNestedType("Choice", BindingFlags.NonPublic),
                rowMap, catalogue, false, false, false, false, null);
            Call(choice, "Set", A, Hero(A), true, false, false);
            Call(choice, "UpdateArt", art, display, true);

            var tower = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab");
            var stage = Own(Object.Instantiate(tower.GetComponent<BindingMap>().Require<GameObject>("row")));
            var badge = stage.GetComponent<BindingMap>().Require<Image>("portrait0");
            var binder = new ArenaTowerBinder(null, null, null, null, null, null, null, art, null, null, null, null);
            Call(binder, "SetBadge", display, badge, B, 1, 3, 0);
            yield return Until(() => face.sprite == a && badge.sprite == b);
            var stale = new List<string>();
            assets.OnRelease = address =>
            {
                var image = address == Card + First ? face : address == Group ? badge : null;
                if (image && (image.sprite || image.enabled)) stale.Add(address);
            };
            scope.Dispose();
            Assert.That(display.Token.IsCancellationRequested, Is.False);
            Assert.That(stale, Is.Empty);
            Assert.That(assets.Released, Is.EquivalentTo(assets.Reads));
        }

        [UnityTest]
        public IEnumerator FormationSeatClearsRendererBeforeReleasingModelOnSwapAndExit()
        {
            var stage = Own(new GameObject("seat", typeof(RectTransform), typeof(RawImage)));
            stage.SetActive(false);
            var fallback = Own(new GameObject("fallback", typeof(RectTransform), typeof(Image))).GetComponent<Image>();
            var renderer = New(ArenaType("ArenaDraftPortrait"), stage.GetComponent<RawImage>(), true);
            var surface = New(ArenaType("ArenaHeroSurface"), art, scope, renderer, fallback, CharacterSkeletonUse.Model);
            var source = renderer.GetType().GetField("source", Private);
            string Shown() => ((SkeletonPlayerSource)source.GetValue(renderer))?.Json;
            var stillReferenced = new List<string>();
            assets.OnRelease = address =>
            {
                if (Shown() is string current && Model(current) == address) stillReferenced.Add(current);
            };
            assets.Block = Model(A);
            var pending = (Task)Call(surface, "ShowAsync", A, "fire");
            var next = (Task)Call(surface, "ShowAsync", B, "ice");
            yield return Until(() => next.IsCompleted);
            next.GetAwaiter().GetResult();
            Assert.That(Shown(), Is.EqualTo(B));
            scope.Dispose();
            assets.Gate.SetResult(true);
            yield return Until(() => pending.IsCompleted && assets.Released.Contains(Model(A)));
            Assert.That(stillReferenced, Is.Empty);
            Assert.That(Shown(), Is.Null);
            Assert.That(fallback.sprite, Is.Null);
            Assert.That(assets.Reads, Is.EquivalentTo(new[] { CharacterArtIndex.Address, Model(A), Group, Model(B), Group }));
            Assert.That(assets.Released, Is.EquivalentTo(assets.Reads));
            ((IDisposable)renderer).Dispose();
        }
    }
}
