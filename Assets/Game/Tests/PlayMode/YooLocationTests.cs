#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class YooLocationTests
    {
        [UnityTest]
        public IEnumerator MissingEditorAddressFailsWithoutSdkErrorsOrLeakedHandles() =>
            Pump(Check(null, "qa/missing-summon-skill-catalog"));

        [UnityTest]
        public IEnumerator MissingR66CatalogFailsWithoutSdkErrorsOrLeakedHandles()
        {
            string root = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_R66_ROOT");
            if (string.IsNullOrWhiteSpace(root))
                Assert.Ignore("Set ASTRAL_SUMMON_R66_ROOT to the original R66 Foundation offline package.");
            return Pump(Check(Path.GetFullPath(root), "summon/skill-catalog"));
        }

        private static IEnumerator Pump(Task operation)
        {
            while (!operation.IsCompleted) yield return null;
            operation.GetAwaiter().GetResult();
        }

        private static async Task Check(string offlineRoot, string missingAddress)
        {
            var sdk = Type.GetType("YooAsset.YooAssets, YooAsset", true);
            Assert.That((bool)sdk.GetProperty("Initialized").GetValue(null), Is.False,
                "Run in an isolated PlayMode process; never take over another runtime.");
            Assert.That(AssetBundle.GetAllLoadedAssetBundles().Any(), Is.False);
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/SummonCatalogFix",
                "Run" + Guid.NewGuid().ToString("N"), "LocationCheck.json"));
            var report = new JObject { ["mode"] = offlineRoot == null ? "EditorSimulate" : "OfflineR66",
                ["offlineRoot"] = offlineRoot, ["missingAddress"] = missingAddress, ["status"] = "Running" };
            var logs = new List<string>();
            void Log(string message, string stack, LogType type)
            {
                if (type != LogType.Log) logs.Add(type + ": " + message);
            }
            using var service = new YooAssetService();
            try
            {
                using var live = new BindingScope(default);
                await YooLifeProbe.Wait(service.InitializeAsync(live.Token, offlineRoot));
                var package = YooLifeProbe.Field(service, "package");
                var manager = YooLifeProbe.Field(package, "_resourceManager");
                string version = (string)YooLifeProbe.Call(package, "GetPackageVersion");
                report["packageVersion"] = version;
                if (offlineRoot != null) Assert.That(version, Is.EqualTo("foundation-66"));
                var neighbor = await service.LoadAsync<TextAsset>("arena/zh-hans", live);
                string expected = neighbor.text;
                var before = Counts(manager);
                report["before"] = before;
                Exception failure = null;
                Application.logMessageReceived += Log;
                try
                {
                    Assert.That((bool)YooLifeProbe.Call(package, "CheckLocationValid", missingAddress), Is.False,
                        "The fixture must target an actually absent entry in the mounted manifest.");
                    using var missing = new BindingScope(default);
                    try { await service.LoadAsync<TextAsset>(missingAddress, missing); }
                    catch (Exception error) { failure = error; }
                }
                finally { Application.logMessageReceived -= Log; }
                var after = Counts(manager);
                report["after"] = after;
                report["failureType"] = failure?.GetType().FullName;
                report["failureMessage"] = failure?.Message;
                report["sdkLogs"] = new JArray(logs);
                using var subsequent = new BindingScope(default);
                var reloaded = await service.LoadAsync<TextAsset>("arena/zh-hans", subsequent);
                report["existingAssetReadableAfterFailure"] = neighbor && reloaded && reloaded.text == expected;
                Save(output, report);

                Assert.That(failure, Is.TypeOf<InvalidOperationException>(),
                    "Missing required resources must still fault; do not turn this into a successful null load.");
                Assert.That(failure.Message, Does.Contain(missingAddress));
                Assert.That(logs, Is.Empty,
                    "Reject the location before Yoo creates its failed handle and emits mapping/load/unload diagnostics.");
                Assert.That(JToken.DeepEquals(after, before), Is.True,
                    "The missing request must not change live provider, loader or handle ownership.");
                Assert.That(neighbor && reloaded && reloaded.text == expected, Is.True);
                report["status"] = "Passed";
            }
            catch (Exception error)
            {
                report["status"] = "Failed";
                report["exception"] = error.ToString();
                throw;
            }
            finally
            {
                service.Dispose();
                report["runtimeReleased"] = !(bool)sdk.GetProperty("Initialized").GetValue(null);
                Save(output, report);
            }
        }

        private static JObject Counts(object manager)
        {
            var providers = (IDictionary)YooLifeProbe.Field(manager, "ProviderDic");
            return new JObject { ["providers"] = providers.Count,
                ["loaders"] = ((IDictionary)YooLifeProbe.Field(manager, "LoaderDic")).Count,
                ["handles"] = providers.Values.Cast<object>()
                    .Sum(provider => (int)YooLifeProbe.Property(YooLifeProbe.Field(provider, "_handles"), "Count")) };
        }

        private static void Save(string output, JObject report)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllText(output, report + "\n");
        }
    }
}
#endif
