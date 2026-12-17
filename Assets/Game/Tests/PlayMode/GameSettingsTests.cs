#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GameSettingsTests
    {
        [Test]
        public void HasFiveVolumeChannelsAndFunctionalDisplayControls()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/GameSettings.prefab");
            Assert.That(prefab, Is.Not.Null);
            var map = prefab.GetComponent<BindingMap>();
            Assert.That(prefab.GetComponentsInChildren<Slider>(true), Has.Length.EqualTo(5));
            foreach (string key in new[] { "master", "music", "battle", "ui", "voice" })
            {
                Assert.That(map.Require<Slider>(key).wholeNumbers, Is.True);
                Assert.That(map.Require<Slider>(key).maxValue, Is.EqualTo(100));
                Assert.That(map.Require<GameButton>(key + ".mute"), Is.Not.Null);
            }
            Assert.That(map.Require<GameButton>("click.on"), Is.Not.Null);
            Assert.That(map.Require<GameButton>("fullscreen.off"), Is.Not.Null);
        }

        [Test]
        public void OnlyTheSettingsBackdropUsesTheReferenceBlackLevel()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/GameSettings.prefab");
            var backdrop = prefab.GetComponent<Image>();
            Assert.That(AssetDatabase.GetAssetPath(backdrop.sprite), Does.EndWith("/Panels/BaseMenu.png"));
            Assert.That(backdrop.color, Is.EqualTo(Color.white));
            var corrected = prefab.GetComponentsInChildren<Graphic>(true)
                .Where(g => g.material && g.material.IsKeywordEnabled("REFERENCE_BLACK_LEVEL"));
            Assert.That(corrected, Is.EquivalentTo(new[] { backdrop }));
        }

        sealed class Assets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                Assert.That(address, Is.EqualTo("home/settings"));
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Home/Res/Prefab/GameSettings.prefab"));
            }
        }

        [UnityTest]
        public IEnumerator SettingsTabsRetainControlsAndSavedValuesAfterReturning()
        {
            var prefs = new[] { "master", "music", "battle", "ui", "voice", "click" }
                .SelectMany(id => new[] { "AstralOath.settings." + id, "AstralOath.settings." + id + ".mute" })
                .ToDictionary(key => key, key => PlayerPrefs.HasKey(key) ? (int?)PlayerPrefs.GetInt(key) : null);
            using var render = new AnchorRenderScope(new Vector2Int(2348, 1320));
            using var owner = new BindingScope(CancellationToken.None);
            var sections = new UIPanelBase.Panels(owner.Token);
            var registry = new UIViewRegistry();
            registry.Register<GameSettings>();
            var task = registry.CreateAsync<GameSettings>(new Assets(), render.Root.transform, owner);
            while (!task.IsCompleted) yield return null;
            var page = task.GetAwaiter().GetResult();
            page.Root.SetActive(false);
            var map = page.Root.GetComponent<BindingMap>();
            var locale = new LocaleService(new Dictionary<string, IReadOnlyDictionary<string, string>>
            {
                ["zh"] = new Dictionary<string, string> { ["settings.zh"] = "简体中文", ["settings.ja"] = "日语" }
            }, "zh", "ja", "ja");
            var binder = new GameSettingsBinder(page, locale, null, "demo01");
            void Click(string key) => map.Require<GameButton>(key).onClick.Invoke();
            void Capture(string state)
            {
                var folder = Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
                if (string.IsNullOrEmpty(folder)) return;
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame { state = state, crop = new Rect(0, 0, 2348, 1320) }, folder, null);
            }
            var media = render.Root.AddComponent<AudioSource>();
            media.volume = .5f;
            var clip = AudioClip.Create("PreferenceSample", 44100, 1, 44100, false);
            UiAudioPlayback track = null;
            try
            {
                foreach (var key in prefs.Keys) PlayerPrefs.DeleteKey(key);
                using (var opening = new BindingScope(owner.Token))
                {
                    bool closed = false;
                    binder.Open(opening, sections, () => closed = true);
                    yield return new WaitForSecondsRealtime(.5f);
                    Capture("Volume");
                    var slider = map.Require<Slider>("music");
                    Assert.That(slider.value, Is.EqualTo(80));
                    track = UiAudioPlayback.Play(media, clip, AudioBus.Music, loop: true);
                    var output = track.GetComponent<AudioSource>();
                    Assert.That(output.volume, Is.EqualTo(.4f).Within(.001f));
                    map.Require<Slider>("master").value = 50;
                    slider.value = 60;
                    Assert.That(ClientPreferences.Gain(AudioBus.Music), Is.EqualTo(.3f).Within(.001f));
                    Assert.That(ClientPreferences.Gain(AudioBus.Battle), Is.EqualTo(.5f).Within(.001f));
                    yield return null;
                    Assert.That(output.volume, Is.EqualTo(.15f).Within(.001f));
                    Click("music.mute");
                    yield return null;
                    Assert.That(output.volume, Is.Zero);
                    Assert.That(ClientPreferences.Gain(AudioBus.Music), Is.Zero);
                    Click("display.tab");
                    Assert.That(map.Require<RectTransform>("display.page").gameObject.activeInHierarchy, Is.True);
                    Capture("Display");
                    Click("click.off");
                    Assert.That(ClientPreferences.ClickEffects, Is.False);
                    Click("language.tab");
                    Capture("Language");
                    Assert.That(map.Require<GameText>("dubbing.value").text, Is.EqualTo("日语"));
                    Click("account.tab");
                    Capture("Account");
                    Assert.That(map.Require<GameText>("name.value").text, Is.EqualTo("demo01"));
                    Click("volume.tab");
                    Click("music.mute");
                    Assert.That(ClientPreferences.Gain(AudioBus.Music), Is.EqualTo(.3f).Within(.001f));
                    yield return null;
                    Assert.That(output.volume, Is.EqualTo(.15f).Within(.001f));
                    Click("back");
                    Assert.That(closed, Is.True);
                }
                using var again = new BindingScope(owner.Token);
                binder.Open(again, sections, () => { });
                yield return null;
                Assert.That(map.Require<Slider>("music").value, Is.EqualTo(60));
                Click("display.tab");
                Click("click.on");
                Assert.That(ClientPreferences.ClickEffects, Is.True);
            }
            finally
            {
                if (track) Object.DestroyImmediate(track.gameObject);
                Object.DestroyImmediate(clip);
                foreach (var pair in prefs)
                    if (pair.Value.HasValue) PlayerPrefs.SetInt(pair.Key, pair.Value.Value);
                    else PlayerPrefs.DeleteKey(pair.Key);
                PlayerPrefs.Save();
            }
        }
    }
}
#endif
