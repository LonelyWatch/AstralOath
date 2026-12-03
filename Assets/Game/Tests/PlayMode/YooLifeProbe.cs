#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace AstralOath.Client.Tests
{
    // Test-only reader/owner. No package/step rewriting, no object UnloadAsset or forced GC.
    internal sealed class YooLifeProbe
    {
        internal const string Target = "battle/roster/index", Neighbor = "arena/zh-hans";
        internal YooAssetService Service;
        internal object Package, Manager, FileSystem;
        internal readonly JObject Report;
        internal readonly JArray Samples = new JArray();
        internal readonly string Output;
        internal BindingScope NeighborScope;
        internal TextAsset NeighborAsset;
        private string neighborText;
        private BattleOnlineLaunch.Preparation preparation;
        private ILoadedScene sceneHandle;
        private Scene home;
        private bool ownsRuntime;

        internal YooLifeProbe(string test)
        {
            string run = "Yl" + Guid.NewGuid().ToString("N").Substring(0, 16);
            Output = Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/arena-editor-crash/YooLife", run, "Receipt.json"));
            Report = new JObject { ["test"] = test, ["createdUtc"] = DateTime.UtcNow.ToString("O"), ["status"] = "Running", ["unity"] = Application.unityVersion,
                ["graphics"] = SystemInfo.graphicsDeviceType.ToString(), ["device"] = SystemInfo.graphicsDeviceName,
                ["sdk"] = "YooAsset 2.3.19", ["providerMode"] = "EditorSimulateMode",
                ["dedicatedGpuBytes"] = JValue.CreateNull(), ["memoryLimit"] = "Texture native size/process readings are not dedicated VRAM or proof of reclamation.",
                ["resourceGcDuringMeasurement"] = false, ["samples"] = Samples };
        }

        internal async Task OpenAsync()
        {
            var sdk = Type.GetType("YooAsset.YooAssets, YooAsset", true);
            bool initialized = (bool)sdk.GetProperty("Initialized", BindingFlags.Static | BindingFlags.Public).GetValue(null);
            if (initialized) Report["environmentBlocked"] = "Another Yoo runtime already owns this process.";
            Assert.That(initialized, Is.False, "Run this fixture in an isolated PlayMode process; never destroy another runtime owner.");
            Assert.That(AssetBundle.GetAllLoadedAssetBundles().Any(), Is.False, "Yoo teardown must not claim unknown pre-existing bundles.");
            Assert.That(BattleOnlineLaunch.IsActive, Is.False);
            Assert.That(SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath).isLoaded, Is.False);
            home = SceneManager.GetActiveScene();
            Service = new YooAssetService(); ownsRuntime = true;
            await Wait(Service.InitializeAsync(CancellationToken.None, null));
            Package = Field(Service, "package"); Manager = Field(Package, "_resourceManager");
            var mode = Field(Package, "_playModeImpl");
            FileSystem = ((IEnumerable)Field(mode, "FileSystems")).Cast<object>()
                .Single(item => item.GetType().FullName == "YooAsset.DefaultEditorFileSystem");
            Assert.That((bool)Property(Manager, "AutoUnloadBundleWhenUnused"), Is.True);
            Report["weakReferenceHandles"] = (bool)Property(Manager, "UseWeakReferenceHandle");
            Assert.That((bool)Property(Manager, "UseWeakReferenceHandle"), Is.False, "This probe counts the production strong-handle set.");
            Report["fileSystemType"] = FileSystem.GetType().FullName;
            NeighborScope = new BindingScope(CancellationToken.None);
            NeighborAsset = await Service.LoadAsync<TextAsset>(Neighbor, NeighborScope);
            neighborText = NeighborAsset.text;
            Capture("BaselineNeighborAlive");
        }

        internal void SetSimulateFrames(int frames)
        {
            var define = Type.GetType("YooAsset.FileSystemParametersDefine, YooAsset", true);
            foreach (string field in new[] { "ASYNC_SIMULATE_MIN_FRAME", "ASYNC_SIMULATE_MAX_FRAME" })
                Call(FileSystem, "SetParameter", define.GetField(field, BindingFlags.Static | BindingFlags.Public).GetValue(null), frames);
            Assert.That((int)Property(FileSystem, "AsyncSimulateMinFrame"), Is.EqualTo(frames));
            Assert.That((int)Property(FileSystem, "AsyncSimulateMaxFrame"), Is.EqualTo(frames));
            Report["configuredSimulateFrames"] = frames;
        }
        internal bool NeighborAlive => NeighborAsset && NeighborAsset.text == neighborText;
        internal IDictionary Providers => (IDictionary)Field(Manager, "ProviderDic");
        internal IDictionary Loaders => (IDictionary)Field(Manager, "LoaderDic");
        internal object FindTarget() => Providers.Values.Cast<object>().SingleOrDefault(provider => AssetPath(provider).EndsWith("/Configs/BattleRoster.json", StringComparison.Ordinal));
        private static string AssetPath(object provider) => (string)Property(Property(provider, "MainAssetInfo"), "AssetPath");
        internal async Task PackageUnused()
        {
            object operation = Call(Package, "UnloadUnusedAssetsAsync", 10);
            await Until(() => (bool)Property(operation, "IsDone"));
            Assert.That(Property(operation, "Status").ToString(), Is.EqualTo("Succeed"));
            await Frames(2);
        }

        internal JObject Capture(string label)
        {
            var providerRows = new JArray();
            foreach (object provider in Providers.Values)
            {
                providerRows.Add(new JObject { ["path"] = AssetPath(provider), ["type"] = provider.GetType().FullName,
                    ["refs"] = (int)Property(provider, "RefCount"), ["handles"] = (int)Property(Field(provider, "_handles"), "Count"),
                    ["loading"] = (bool)Property(provider, "IsLoading"), ["done"] = (bool)Property(provider, "IsDone"),
                    ["status"] = Property(provider, "Status").ToString(),
                    ["assetPresent"] = (UnityEngine.Object)Property(provider, "AssetObject") != null });
            }
            var loaders = new JArray();
            foreach (DictionaryEntry entry in Loaders)
                loaders.Add(new JObject { ["bundle"] = (string)entry.Key, ["refs"] = (int)Property(entry.Value, "RefCount"),
                    ["done"] = (bool)Property(entry.Value, "IsDone") });
            var textures = new JArray(); long textureBytes = 0; int textureCount = 0;
            // Do not retain Unity objects in the report, a field, or the next sample.
            foreach (var texture in Resources.FindObjectsOfTypeAll<Texture2D>())
            {
                string path = UnityEditor.AssetDatabase.GetAssetPath(texture);
                if (!path.StartsWith("Assets/Game/Modules/CharacterPresentation/", StringComparison.Ordinal) &&
                    !path.StartsWith("Assets/Game/Modules/BattleScene/", StringComparison.Ordinal)) continue;
                long bytes = Profiler.GetRuntimeMemorySizeLong(texture); textureBytes += bytes; textureCount++;
                textures.Add(new JObject { ["path"] = path, ["id"] = texture.GetInstanceID(), ["nativeBytes"] = bytes,
                    ["width"] = texture.width, ["height"] = texture.height });
            }
            long working, privateBytes;
            using (var process = Process.GetCurrentProcess()) { process.Refresh(); working = process.WorkingSet64; privateBytes = process.PrivateMemorySize64; }
            var sample = new JObject { ["label"] = label, ["frame"] = Time.frameCount,
                ["providerCount"] = Providers.Count, ["loaderCount"] = Loaders.Count,
                ["sceneHandles"] = ((ICollection)Field(Manager, "SceneHandles")).Count,
                ["sharedModelCache"] = ((IDictionary)typeof(BattlePreviewActor).GetField("SharedSources", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)).Count,
                ["neighborAlive"] = NeighborAlive, ["providers"] = providerRows, ["loaders"] = loaders,
                ["battleTextureCount"] = textureCount, ["battleTextureNativeBytes"] = textureBytes, ["textures"] = textures,
                ["unityAllocatedBytes"] = Profiler.GetTotalAllocatedMemoryLong(), ["unityReservedBytes"] = Profiler.GetTotalReservedMemoryLong(),
                ["processPrivateBytes"] = privateBytes, ["processWorkingSetBytes"] = working };
            Samples.Add(sample); Save(); return sample;
        }

        // Uses the real Stage/scene/provider path and a local match, with no HTTP/DB dependency.
        internal async Task Cycle(string heroSet, string[] heroes)
        {
            Assert.That(heroes.Length, Is.EqualTo(4)); Assert.That(heroes.Distinct().Count(), Is.EqualTo(4));
            preparation = BattleOnlineLaunch.BeginPreload(Service, Service, CancellationToken.None);
            Assert.That(preparation, Is.Not.Null);
            // The real launch waits for its transition-art lease before taking the stage.
            await Wait((Task)Property(preparation, "Assets"));
            var take = (Task)Call(preparation, "TakeSceneAsync");
            await Wait(take);
            object staged = Property(take, "Result");
            sceneHandle = (ILoadedScene)Field(staged, "Handle");
            var host = (BattleHudPreview)Field(staged, "Host");
            typeof(BattleHudPreview).GetField("allyHeroIds", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(host, heroes.ToArray());
            typeof(BattleHudPreview).GetField("enemyHeroIds", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(host, heroes.ToArray());
            Call(staged, "Activate");
            try
            {
                await Wait(host.StartPreviewAsync(Service, CancellationToken.None));
                Assert.That(host.SimulationSnapshot, Is.Not.Null);
                Assert.That(sceneHandle.Scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattlePreviewActor>(true)).Count(), Is.EqualTo(8));
                Assert.That(ReferenceEquals(Field(host, "rosterProvider"), Service), Is.True, "Never measure a hidden offline AssetDatabase fallback as the online Yoo provider.");
                await Frames(3); Capture(heroSet + "Entered");
            }
            finally
            {
                if (home.IsValid() && home.isLoaded) SceneManager.SetActiveScene(home);
                await sceneHandle.UnloadAsync(); sceneHandle = null;
                preparation.Dispose(); await Wait((Task)Property(preparation, "Cleanup")); preparation = null;
                take = null; staged = null; host = null;
                await Wait(((IAssetCleanup)Service).CleanupAsync());
                Report["productionAssetCleanupCompleted"] = true;
                Report["resourceGcDuringMeasurement"] = true; // This fixture uses actual EditorSimulate.
            }
            // This method returns no object/pack/task result to the post-exit sampler.
        }

        internal async Task CloseAsync()
        {
            var errors = new JArray();
            try
            {
                if (sceneHandle != null)
                {
                    try { if (home.IsValid() && home.isLoaded) SceneManager.SetActiveScene(home); await sceneHandle.UnloadAsync(); sceneHandle = null; }
                    catch (Exception error) { errors.Add(error.ToString()); }
                }
                if (preparation != null)
                {
                    try { preparation.Dispose(); await Wait((Task)Property(preparation, "Cleanup")); preparation = null; }
                    catch (Exception error) { errors.Add(error.ToString()); }
                }
                try { NeighborScope?.Dispose(); NeighborScope = null; NeighborAsset = null; }
                catch (Exception error) { errors.Add(error.ToString()); }
                if (ownsRuntime)
                {
                    try { Service.Dispose(); ownsRuntime = false; Service = null; Package = Manager = FileSystem = null; }
                    catch (Exception error) { errors.Add(error.ToString()); }
                }
            }
            finally { Report["cleanupErrors"] = errors; Report["fixtureClosed"] = !ownsRuntime && sceneHandle == null && preparation == null; Save(); }
            if (errors.Count > 0) throw new Exception("Owned fixture cleanup failed; see receipt.");
        }
        internal void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Output));
            File.WriteAllText(Output, Report.ToString() + "\n");
        }
        internal static async Task Until(Func<bool> condition, double timeout = 45)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + timeout;
            while (!condition() && Time.realtimeSinceStartupAsDouble < deadline) await Task.Yield();
            Assert.That(condition(), Is.True, "Fixture timed out; do not classify it as a leak/green.");
        }
        internal static async Task Wait(Task task)
        { await Until(() => task.IsCompleted); await task; }
        internal static Task Frames(int count)
        { int frame = Time.frameCount; return Until(() => Time.frameCount >= frame + count); }
        internal static object Field(object value, string name)
        {
            for (var type = value.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(value);
            }
            throw new MissingFieldException(value.GetType().FullName, name);
        }
        internal static object Property(object value, string name)
        {
            for (var type = value.GetType(); type != null; type = type.BaseType)
            {
                var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (property != null) return property.GetValue(value);
            }
            throw new MissingMemberException(value.GetType().FullName, name);
        }
        internal static object Call(object value, string name, params object[] arguments)
        {
            var method = value.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Single(item => item.Name == name && item.GetParameters().Length == arguments.Length);
            try { return method.Invoke(value, arguments); }
            catch (TargetInvocationException error) when (error.InnerException != null)
            { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
    }
}
#endif
