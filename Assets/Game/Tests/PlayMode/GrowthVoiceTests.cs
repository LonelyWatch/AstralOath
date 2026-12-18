#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Assets = global::AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GrowthVoiceTests
    {
        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale { get; private set; } = "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string locale) { }
            public void SelectVoice(string locale) => VoiceLocale = locale;
            public string Resolve(string key) => key;
        }

        sealed class Lines : IAssetService
        {
            public int Loads, Releases;
            public string Address;
            public TaskCompletionSource<AudioClip> Pending;

            public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                Loads++;
                Address = address;
                scope.Add(() => Releases++);
                if (Pending != null) return await Pending.Task as T;
                return Assets.LoadAssetAtPath<T>("Assets/Game/Modules/Home/Res/Sounds/LevelVoices/LevelJaC1095.ogg");
            }
        }

        [Test]
        public void EachRegisteredHeroHasAnImportedJapaneseLevelClip()
        {
            const string home = "Assets/Game/Modules/Home/";
            var art = Assets.LoadAssetAtPath<HomeHeroArt>(home + "Configs/HomeHeroArt.asset");
            Assert.That(art.heroes, Is.Not.Empty);
            foreach (var hero in art.heroes)
            {
                var path = home + "Res/Sounds/LevelVoices/LevelJaC" + hero.id.Substring(1) + ".ogg";
                var clip = Assets.LoadAssetAtPath<AudioClip>(path);
                Assert.That(clip, Is.Not.Null, hero.id);
                Assert.That(clip.samples, Is.GreaterThan(0), hero.id);
                Assert.That(UiAudioPlayback.ClipAddress(clip.name), Is.EqualTo("ui/audio/levelja" + hero.id));
            }
        }

        [UnityTest]
        public IEnumerator OnlyTheCurrentJapaneseLevelLinePlaysAndClosesWithItsPanel()
        {
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            const string home = "Assets/Game/Modules/Home/";
            using var owner = new BindingScope(default);
            var root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(home + "Res/Prefab/HeroInventory.prefab"));
            var labels = new Labels();
            var lines = new Lines();
            var view = new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach", fields).Invoke(view, new object[] { root });
            var binder = new HeroInventoryBinder(view, Assets.LoadAssetAtPath<HomeHeroArt>(home + "Configs/HomeHeroArt.asset"),
                global::AstralOath.Editor.TestCharacterArt.Open(owner), labels, null, null) { LevelVoiceAssets = lines };
            var growth = root.GetComponent<BindingMap>().Require<BindingMap>("growth");
            var audio = growth.Require<AudioSource>("growthAudio");
            for (var node = audio.transform; node; node = node.parent) node.gameObject.SetActive(true);
            audio.mute = true;
            typeof(HeroInventoryBinder).GetField("screen", fields).SetValue(binder, owner);
            typeof(HeroInventoryBinder).GetField("growth", fields).SetValue(binder, growth);
            void Call(string method, params object[] args) => typeof(HeroInventoryBinder).GetMethod(method, fields).Invoke(binder, args);
            UiAudioPlayback Playing() => (UiAudioPlayback)typeof(HeroInventoryBinder).GetField("levelPlayback", fields).GetValue(binder);
            try
            {
                labels.SelectVoice("other");
                Call("PrepareLevelVoice", "c1001");
                Call("PlayLevelVoice", "c1001");
                Assert.That(lines.Loads, Is.Zero);
                labels.SelectVoice("ja");
                var delayed = lines.Pending = new TaskCompletionSource<AudioClip>();
                Call("PrepareLevelVoice", "c1001");
                Call("PlayLevelVoice", "c1001");
                Assert.That(lines.Address, Is.EqualTo("ui/audio/leveljac1001"));
                lines.Pending = null;
                Call("PrepareLevelVoice", "c1095");
                delayed.SetResult(Assets.LoadAssetAtPath<AudioClip>(home + "Res/Sounds/LevelVoices/LevelJaC1001.ogg"));
                yield return null;
                Assert.That(Playing(), Is.Null, "Preparation and stale loads must be silent.");
                Assert.That(lines.Address, Is.EqualTo("ui/audio/leveljac1095"));
                Assert.That(lines.Releases, Is.EqualTo(1));
                Call("PlayLevelVoice", "c1095");
                var current = Playing();
                Assert.That(current, Is.Not.Null);
                Assert.That(current.GetComponent<AudioSource>().clip.name, Is.EqualTo("LevelJaC1095"));
                Assert.That(typeof(UiAudioPlayback).GetField("bus", fields).GetValue(current), Is.EqualTo(AudioBus.Voice));
                Call("StopLevelVoice");
                Assert.That(Playing(), Is.Null);
                Call("PlayLevelVoice", "c1095");
                Assert.That(lines.Loads, Is.EqualTo(2), "A second successful level uses the warm clip.");
                Call("ReleaseLevelVoice");
                Assert.That(lines.Releases, Is.EqualTo(2));
                Assert.That(Playing(), Is.Null);
                yield return new WaitForSecondsRealtime(UiAudioPlayback.FadeSeconds + .15f);
                Assert.That(!current, Is.True);
            }
            finally
            {
                Call("ReleaseLevelVoice");
                Object.DestroyImmediate(root);
            }
        }
    }
}
#endif
