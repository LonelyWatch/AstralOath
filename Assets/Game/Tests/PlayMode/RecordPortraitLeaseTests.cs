#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using TestArt = global::AstralOath.Editor.TestCharacterArt;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class RecordPortraitLeaseTests
    {
        sealed class Assets : IAssetService
        {
            internal readonly List<string> Loads = new(), Releases = new();
            internal Action<string> Releasing;
            public Task<T> LoadAsync<T>(string address, BindingScope owner) where T : Object
            {
                Loads.Add(address);
                owner.Add(() => { Releasing?.Invoke(address); Releases.Add(address); });
                return Task.FromResult(TestArt.Read<T>(address));
            }
        }

        sealed class Feed : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                bool second = request.RequestUri.Query.Contains("before=");
                var records = new JArray();
                for (int i = 0; i < (second ? 1 : 20); ++i)
                    records.Add(new JObject {
                        ["id"] = i.ToString(), ["number"] = i.ToString(), ["outcome"] = 1, ["turns"] = 2,
                        ["ally"] = new JObject { ["avatarId"] = second ? "c1003" : "c1001" },
                        ["enemy"] = new JObject { ["avatarId"] = "c1002" }
                    });
                var data = new JObject { ["records"] = records, ["nextCursor"] = second ? null : "next" };
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(data.ToString()) });
            }
        }

        sealed class Labels : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string text) { }
            public void SelectVoice(string voice) { }
            public string Resolve(string key) => key;
        }

        [UnityTest]
        public IEnumerator PageOwnsOneGroupForFortyFacesAndClearsItOnReplacementAndExit()
            => CheckPages(false);

        [UnityTest]
        public IEnumerator ProviderClosingFirstClearsBothFacesBeforePageHandleRelease()
            => CheckPages(true);

        static IEnumerator CheckPages(bool closeProviderFirst)
        {
            const string group = "character/ui/thumbs/g0031";
            using var owner = new BindingScope(default);
            var assets = new Assets();
            using var provider = new BindingScope(default);
            var art = CharacterUiArt.CreateAsync(assets, provider).GetAwaiter().GetResult();
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab"));
            using var api = new BattleRecordApi(new Uri("http://records.invalid/"), "fixture");
            var http = typeof(BattleRecordApi).GetField("http", BindingFlags.Instance | BindingFlags.NonPublic);
            ((HttpClient)http.GetValue(api)).Dispose();
            http.SetValue(api, new HttpClient(new Feed()));
            try
            {
                var map = root.GetComponent<BindingMap>();
                var content = map.Require<ScrollRect>("list").content;
                Image[] Faces(string key = "allyFace") => content.Cast<Transform>().Where(row => row.name == "RecordRow" && row.gameObject.activeSelf)
                    .Select(row => row.GetComponent<BindingMap>().Require<Image>(key)).ToArray();
                var binder = new BattleRecordsBinder(BattleRecords.ForInstance(root), api, new Labels(),
                    null, id => id, () => Task.CompletedTask, null, null, art);
                var open = binder.OpenAsync(owner);
                float limit = Time.realtimeSinceStartup + 5;
                while (!open.IsCompleted && Time.realtimeSinceStartup < limit) yield return null;
                Assert.That(open.IsCompleted, Is.True);
                open.GetAwaiter().GetResult();
                var first = Faces();
                Assert.That(first.Length, Is.EqualTo(20));
                Assert.That(first.All(face => face.sprite == TestArt.Thumb("c1001")), Is.True);
                Assert.That(assets.Loads, Is.EqualTo(new[] { CharacterArtIndex.Address, group }));
                map.Require<GameButton>("next").onClick.Invoke();
                limit = Time.realtimeSinceStartup + 5;
                while (Faces().Length != 1 && Time.realtimeSinceStartup < limit) yield return null;
                var last = Faces().Single();
                Assert.That(last.sprite, Is.SameAs(TestArt.Thumb("c1003")));
                Assert.That(first.All(face => !face || !face.sprite), Is.True);
                Assert.That(assets.Releases.Count(address => address == group), Is.EqualTo(1));
                var enemy = Faces("enemyFace").Single();
                Assert.That(enemy.sprite, Is.SameAs(TestArt.Thumb("c1002")));
                bool? clearedAtRelease = null;
                assets.Releasing = address =>
                {
                    if (address == group)
                        clearedAtRelease = !last.sprite && !last.enabled && !enemy.sprite && !enemy.enabled;
                };
                if (closeProviderFirst)
                {
                    provider.Dispose();
                    Assert.That(Faces().Single(), Is.SameAs(last));
                }
                else owner.Dispose();
                Assert.That(clearedAtRelease, Is.True);
                Assert.That(last.sprite, Is.Null);
                owner.Dispose();
                provider.Dispose();
                Assert.That(assets.Releases, Is.EquivalentTo(assets.Loads));
            }
            finally { owner.Dispose(); Object.Destroy(root); }
        }
    }
}
#endif
