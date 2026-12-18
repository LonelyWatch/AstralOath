using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using TestCharacterArt = global::AstralOath.Editor.TestCharacterArt;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class SummonRewardLayoutTests
    {
        [Serializable] private sealed class Message { public string key, text; }
        [Serializable] private sealed class Messages { public Message[] rows; }

        [TestCase("c1004", 190)]
        [TestCase("c1001", 222)]
        [TestCase("c1088", 326)]
        [TestCase("ef301", 260)]
        public void ResultCardBindsNativeArtworkWithoutStretching(string id, int width)
        {
            var template = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab")
                .GetComponent<BindingMap>().Require<GameObject>("resultCardTemplate");
            var row = UnityEngine.Object.Instantiate(template);
            try
            {
                var bindings = row.GetComponent<BindingMap>();
                bool isHero = id[0] == 'c';
                var presenter = Type.GetType("AstralOath.Client.Summon.SummonResultCard, AstralOath.Client.Summon", true)
                    .GetMethod("Present", BindingFlags.Static | BindingFlags.NonPublic);
                var parameters = presenter.GetParameters();
                var reward = JsonUtility.FromJson("{\"kind\":\"" + (isHero ? "hero" : "artifact") + "\",\"stars\":4}", parameters[1].ParameterType);
                var catalog = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Game/Modules/Home/Configs/" +
                    (isHero ? "HomeHeroArt.asset" : "ArtifactArtCatalog.asset"));
                object hero = null, artifact = null;
                if (isHero)
                {
                    var heroes = (Array)catalog.GetType().GetField("heroes").GetValue(catalog);
                    var heroId = parameters[3].ParameterType.GetField("id");
                    hero = heroes.Cast<object>().Single(entry => (string)heroId.GetValue(entry) == id);
                }
                else artifact = catalog.GetType().GetMethod("Find").Invoke(catalog, new object[] { id });

                // The production presenter binds the card through the visibility-aware
                // hero-art service. A detached, inactive template has no visible area.
                var host = (RectTransform)row.transform;
                host.sizeDelta = new Vector2(339, 99) * 1.5f;
                row.SetActive(true);
                using var scope = new BindingScope(CancellationToken.None);
                var images = new HeroArtImages(TestCharacterArt.Open(scope), scope);
                presenter.Invoke(null, new[] { bindings, reward, id, hero, artifact, images });
                var artwork = bindings.Require<Image>(isHero ? "icon" : "artifactArtwork");
                Assert.That(artwork.enabled, Is.True);
                Assert.That(artwork.sprite.rect.size, Is.EqualTo(new Vector2(width, isHero ? 89 : 92)));
                Assert.That(artwork.preserveAspect, Is.True, "The artwork must retain its original pixel aspect.");
                if (!isHero)
                {
                    Assert.That(bindings.Require<Image>("icon").enabled, Is.False);
                    return;
                }
                var rect = artwork.rectTransform;
                Assert.That(rect.rect.width, Is.EqualTo(width * 1.1f * 1.5f).Within(.02f));
                Assert.That(rect.rect.height, Is.EqualTo(89 * 1.1f * 1.5f).Within(.02f));
                Assert.That(rect.pivot, Is.EqualTo(new Vector2(1, 0)));
                var mask = (RectTransform)rect.parent;
                Assert.That(mask.GetComponent<RectMask2D>(), Is.Not.Null);
                Assert.That(mask.rect.size, Is.EqualTo(new Vector2(339, 99) * 1.5f));
                Vector2 anchor = (Vector2)mask.InverseTransformPoint(rect.position) - mask.rect.min;
                Assert.That(anchor.x, Is.EqualTo(352 * 1.5f).Within(.02f));
                Assert.That(anchor.y, Is.EqualTo(1 * 1.5f).Within(.02f));
            }
            finally { UnityEngine.Object.DestroyImmediate(row); }
        }

        [Test]
        public void EverySummonHeroHasSeparatePortraitBattleModelAndLocalizedAcquisitionLine()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var locale = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/arena-zh-hans.json");
            var lines = JsonUtility.FromJson<Messages>(locale.text).rows.ToDictionary(row => row.key, row => row.text);
            var heroes = ((HomeHeroArt)catalog).heroes;
            var index = CharacterArtIndex.Parse(TestCharacterArt.Read<TextAsset>(CharacterArtIndex.Address).text);
            Assert.That(heroes, Is.Not.Empty);
            string AssetPath(UnityEngine.Object asset) =>
                global::AstralOath.Editor.AssetNamePaths.Original(AssetDatabase.GetAssetPath(asset));
            foreach (var hero in heroes)
            {
                string id = hero.id;
                var entry = index.Get(id);
                var portrait = TestCharacterArt.Read<CharacterSkeletonArt>(entry.portraitAddress);
                var model = TestCharacterArt.Read<CharacterSkeletonArt>(entry.modelAddress);
                Assert.That(AssetPath(portrait.skeleton), Does.Contain("/Animations/portrait/"), id);
                Assert.That(AssetPath(model.skeleton), Does.Contain("/Animations/model/"), id);
                Assert.That(AssetPath(model.atlas), Does.Contain("/Atlas/model/"), id);
                Assert.That(model.pages, Is.Not.Empty, id);
                foreach (var texture in model.pages)
                    Assert.That(AssetPath(texture), Does.Contain("/Textures/model/"), id);
            }

            // The gallery now also includes specialty changes and other non-summonable
            // forms. Check the real server pool and every authored reveal independently.
            const string config = "Server/Host/Summon/SummonBanners.json";
            var root = Directory.GetParent(Application.dataPath);
            while (root != null && !File.Exists(Path.Combine(root.FullName, config))) root = root.Parent;
            Assert.That(root, Is.Not.Null, config);
            var pool = JObject.Parse(File.ReadAllText(Path.Combine(root.FullName, config)));
            var ids = pool["heroes"].Values<string>().ToHashSet(StringComparer.Ordinal);
            Assert.That(ids, Is.Not.Empty);
            ids.UnionWith(pool.SelectTokens("banners[*].featuredHeroes[*].heroId").Values<string>());
            ids.UnionWith(pool.SelectTokens("banners[*].featuredHero").Values<string>().Where(id => !string.IsNullOrEmpty(id)));
            ids.UnionWith(lines.Keys.Where(key => key.StartsWith("summon.reveal.c", StringComparison.Ordinal) &&
                key.EndsWith(".line", StringComparison.Ordinal)).Select(key => key.Split('.')[2]));
            foreach (var id in ids)
            {
                Assert.That(heroes.Any(hero => hero.id == id), Is.True, id);
                foreach (var field in new[] { "line", "cv", "intro", "story" })
                    Assert.That(lines["summon.reveal." + id + "." + field], Is.Not.Empty, id);
            }
            Assert.That(lines["summon.reveal.c1001.line"], Is.EqualTo("今天也要尽好我的职责！"));
            var map = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Summon/Res/Prefab/SummonWindow.prefab").GetComponent<BindingMap>();
            Assert.That(map.Require<GameText>("revealQuote").transform.IsChildOf(map.Require<GameObject>("revealSpeech").transform), Is.True);
            Assert.That(map.Require<RawImage>("revealHero").GetComponent<AspectRatioFitter>().aspectRatio, Is.EqualTo(1f));
            foreach (var key in new[] { "revealVoice", "revealDetails", "revealDismiss" }) map.Require<GameButton>(key);
            foreach (var key in new[] { "revealElement", "revealRole", "revealZodiac" }) map.Require<Image>(key);
            var row = map.Require<GameObject>("heroCaption").GetComponent<HorizontalLayoutGroup>();
            Assert.That(row.childControlWidth && row.childControlHeight, Is.True, "Attribute icons and labels must get their preferred sizes.");
            for (int i = 0; i < 6; i++)
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<GameObject>("revealStar" + i).GetComponent<Image>().sprite), Is.EqualTo("cm_icon_star"));
        }
    }
}
