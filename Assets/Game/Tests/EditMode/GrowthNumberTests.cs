using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GrowthNumberTests
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

        static BindingMap Saved() => AssetDatabase.LoadAssetAtPath<GameObject>(Page)
            .GetComponent<BindingMap>().Require<BindingMap>("growth");

        [TestCase("level")]
        [TestCase("levelAfter")]
        [TestCase("cap")]
        [TestCase("capAfter")]
        [TestCase("resultRankGain")]
        public void GrowthLevelNumbersReuseSharedOriginalDigits(string key)
        {
            var label = Saved().Require<GameText>(key);
            Assert.That(label.font.name, Is.EqualTo("HeroLevelDigits"), key);
            Assert.That(label.fontSharedMaterial, Is.SameAs(label.font.material), key);
            Assert.That(label.fontStyle, Is.EqualTo(FontStyles.Normal), key);
            Assert.That(label.color, Is.EqualTo(Color.white), "Original orange pixels must not be tinted a second time.");
        }

        [Test]
        public void TrainingAttributeValuesHaveSourceDarkOutlineWithoutChangingResultNewValues()
        {
            var map = Saved();
            for (int i = 1; i <= 9; i++)
                foreach (string prefix in new[] { "statBefore", "statAfter" })
                {
                    var ink = map.Require<GameText>(prefix + i).fontSharedMaterial;
                    Assert.That(ink.IsKeywordEnabled("OUTLINE_ON"), Is.True, prefix + i);
                    Assert.That(ink.GetFloat("_OutlineWidth"), Is.GreaterThan(0), prefix + i);
                    Assert.That(ink.GetColor("_OutlineColor"), Is.EqualTo(((Color)new Color32(26, 26, 26, 255)).linear));
                }
            for (int i = 0; i < 4; i++)
                Assert.That(map.Require<GameText>("resultAfter" + i).fontSharedMaterial.IsKeywordEnabled("OUTLINE_ON"),
                    Is.False, "The source explicitly disables outline on new result values.");
        }

        [Test]
        public void PenguinHintHasOriginalPortraitShadeBehindControls()
        {
            var training = Saved().Require<GameObject>("training").transform;
            var shade = training.Find("TrainingShade");
            Assert.That(shade, Is.Not.Null, "unit_level_up/CENTER/grow must cover the portrait behind the penguin hint.");
            var image = shade.GetComponent<Image>();
            Assert.That(image.sprite, Is.Not.Null);
            Assert.That(image.color.a, Is.EqualTo(178f / 255f).Within(.001f));
            Assert.That(image.raycastTarget, Is.False);
            Assert.That(shade.GetSiblingIndex(), Is.Zero, "The shade must stay below training controls.");
        }

        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => key;
        }

        [Test]
        public void PromotionAndLevelResultsKeepBitmapNumbersAndCorrectPrefixesAfterReentryAndResize()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Page);
            var surface = new GameObject("GrowthNumbers", typeof(RectTransform), typeof(Canvas));
            surface.SetActive(false);
            var root = Object.Instantiate(source, surface.transform, false);
            var art = ScriptableObject.CreateInstance<HomeHeroArt>();
            HeroRosterPortrait portrait = null;
            try
            {
                foreach (var behaviour in root.GetComponentsInChildren<Behaviour>(true))
                    if (behaviour is RawImage || behaviour is AudioSource || behaviour is Animator || behaviour is Animation)
                        behaviour.enabled = false;
                foreach (var particle in root.GetComponentsInChildren<ParticleSystem>(true))
                { var settings = particle.main; settings.playOnAwake = false; }
                var view = new HeroInventory();
                typeof(UIBaseView).GetMethod("Attach", Members).Invoke(view, new object[] { root });
                var growth = root.GetComponent<BindingMap>().Require<BindingMap>("growth");
                var hero = new HomeHeroArt.Hero { id = "c1001"};
                var field = typeof(HomeHeroArt.Hero).GetField("growth");
                var preset = Activator.CreateInstance(field.FieldType);
                foreach (var value in new[] { ("nativeStars", 4), ("attackCoefficientMilli", 150000),
                    ("healthCoefficientMilli", 250000), ("defenseCoefficientMilli", 70000), ("speedMilli", 100000) })
                    preset.GetType().GetField(value.Item1).SetValue(preset, value.Item2);
                preset.GetType().GetField("id").SetValue(preset, hero.id);
                field.SetValue(hero, preset);
                art.heroes = new[] { hero };
                var imageScope=global::AstralOath.Editor.TestCharacterArt.Scope(view.Root);
                var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(imageScope);
                var binder = new HeroInventoryBinder(view, art, imageArt, new Labels(), null, null);
                typeof(HeroInventoryBinder).GetField("images",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(binder,new HeroArtImages(imageArt,imageScope));
                void Set(string name, object value) => typeof(HeroInventoryBinder).GetField(name, Members).SetValue(binder, value);
                Set("growth", growth);
                portrait = new HeroRosterPortrait(null, 32, false);portrait.Attach(imageArt,imageScope);
                Set("resultPortrait", portrait);
                Set("enterGrowthResult", new Func<float, double?, Task<bool>>((seconds, start) => Task.FromResult(true)));
                surface.SetActive(true);
                HeroGrowthState State(int level, int stars, int cap) => new HeroGrowthState
                { instanceId = hero.id, heroId = hero.id, level = level, stars = stars, levelCap = cap,
                    awakeningSteps = Array.Empty<HeroGrowthAwakening>() };
                foreach (var size in new[] { new Vector2(1920, 1080), new Vector2(2560, 1080), new Vector2(1440, 1080) })
                {
                    ((RectTransform)surface.transform).sizeDelta = size;
                    foreach (string action in new[] { "level", "promote", "level" })
                    {
                        var before = State(40, 4, 40);
                        var after = action == "level" ? State(50, 5, 50) : State(40, 5, 50);
                        Set("growthState", before);
                        var task = (Task)typeof(HeroInventoryBinder).GetMethod("DisplayGrowthResult", Members)
                            .Invoke(binder, new object[] { before, after, action, null });
                        Assert.That(task.IsCompleted, Is.True);
                        task.GetAwaiter().GetResult();
                        growth.Require<MerurinClaimEffect>("resultLight").Stop();
                        for (int row = 0; row < 4; row++)
                            foreach (string key in new[] { "resultBefore", "resultAfter", "resultBonus" })
                                Assert.That(growth.Require<GameText>(key + row).text, Does.Not.Contain(","), key + row);
                        Assert.That(growth.Require<GameObject>("resultLevelArt").activeSelf, Is.True, action);
                        Assert.That(growth.Require<GameText>("resultRank").gameObject.activeSelf, Is.False, action);
                        Assert.That(growth.Require<GameText>("resultLevelBefore").text, Is.EqualTo("40"));
                        Assert.That(growth.Require<GameText>("resultLevelAfter").text, Is.EqualTo("50"));
                        foreach (string key in new[] { "resultLevelBefore", "resultLevelAfter" })
                            Assert.That(growth.Require<GameText>(key).transform.parent.Find(
                                key == "resultLevelBefore" ? "ResultLevelBeforeTag" : "ResultLevelAfterTag").gameObject.activeSelf,
                                Is.EqualTo(action == "level"), action);
                        if (size.x == 1440)
                        {
                            var power = growth.Require<GameText>("resultAfter0");
                            power.text = "›   16141";
                            power.ForceMeshUpdate(true, true);
                            var visible = new string(power.textInfo.characterInfo.Take(power.textInfo.characterCount)
                                .Where(character => character.isVisible).Select(character => character.character).ToArray());
                            Assert.That(visible, Is.EqualTo("›16141"), "A narrow result must retain every combat-power digit.");
                        }
                    }
                }
            }
            finally
            {
                portrait?.Dispose();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(surface);
                Object.DestroyImmediate(art);
            }
        }
    }
}
