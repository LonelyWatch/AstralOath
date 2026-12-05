#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class CommerceYooTests
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly (string Address, string Path, bool Prefab)[] Required = {
            ("chat/notice", "Assets/Game/Modules/ChannelChat/Res/Prefab/ChatNotice.prefab", true),
            ("common/quantity-select", "Assets/Game/Common/Res/Prefab/QuantitySelect.prefab", true),
            ("common/popup-backdrop", "Assets/Game/Common/Res/Prefab/PopupBackdrop.prefab", true),
            ("common/popup-rule", "Assets/Game/Common/Res/Prefab/PopupRule.prefab", true),
            ("common/popup-exchange", "Assets/Game/Common/Res/Prefab/PopupExchange.prefab", true),
            ("common/popup-title", "Assets/Game/Common/Res/Prefab/PopupTitle.prefab", true),
            ("shop/wallet-buy", "Assets/Game/Modules/Shop/Res/Prefab/WalletBuy.prefab", true),
            ("shop/purchase", "Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab", true),
            ("battle/mock-result", "Assets/Game/Modules/BattleScene/Res/Prefab/MockResult.prefab", true),
            ("battle/frenzy", "Assets/Game/Modules/BattleScene/Res/Prefab/BattleFrenzy.prefab", true),
            ("shop/motion", "Assets/Game/Modules/Shop/Res/Effects/Motion/ShopMotionArt.asset", false)
        };

        [UnityTest, Timeout(180000)]
        public IEnumerator ProductionEditorServiceLoadsElevenAddressesAndReleasesItsOnlyRuntime()
        {
            var serviceType = Find("AstralOath.Client.Bootstrap.YooAssetService");
            var sdk = Find("YooAsset.YooAssets");
            Assert.That(Initialized(sdk), Is.False, "Use an isolated PlayMode process; never take over another Yoo owner.");
            Assert.That(AssetBundle.GetAllLoadedAssetBundles().Any(), Is.False, "This probe may only clean up its own runtime.");
            string directory = Environment.GetEnvironmentVariable("ASTRAL_COMMERCE_YOO");
            Assert.That(string.IsNullOrWhiteSpace(directory), Is.False, "Set an explicit D-drive artifact output directory.");
            Assert.That(Path.GetFullPath(directory).StartsWith("D:\\", StringComparison.OrdinalIgnoreCase), Is.True);
            directory = Path.Combine(directory, "Run" + DateTime.UtcNow.ToString("MMddHHmmss") + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(directory);
            var rows = new JArray();
            var report = new JObject { ["status"] = "Running", ["provider"] = serviceType.FullName,
                ["mode"] = "Production InitializeAsync(token,null), EditorSimulateMode", ["loaded"] = rows,
                ["limits"] = "Real production Yoo/IAssetService Editor simulation, no business HTTP. Not native bundles, GPU/audio acceptance, intrinsic20-second init-timeout reproduction or distribution proof." };
            IDisposable owner = null;
            BindingScope scope = null;
            try
            {
                // The real initializer starts before cancellation. It may finish
                // naturally first; preserve that outcome rather than inventing a cancel.
                owner = NewOwner(serviceType);
                using (var cancellation = new CancellationTokenSource())
                {
                    var opening = Initialize(serviceType, owner, cancellation.Token);
                    bool completedBeforeCancel = opening.IsCompleted;
                    cancellation.Cancel();
                    yield return Completed(opening, "Controlled actual initialization cancellation", 35);
                    if (opening.IsCanceled)
                    {
                        Assert.Catch<OperationCanceledException>(() => opening.GetAwaiter().GetResult());
                        report["cancelAttemptOutcome"] = "ActuallyCanceled";
                    }
                    else
                    {
                        opening.GetAwaiter().GetResult();
                        report["cancelAttemptOutcome"] = "ActuallyCompletedNormally";
                    }
                    report["completedBeforeCancelRequest"] = completedBeforeCancel;
                }
                owner.Dispose(); owner = null;
                Assert.That(Initialized(sdk), Is.False, "The canceled/completed first owner must release the actual SDK runtime.");
                report["firstRuntimeReleased"] = true;

                owner = NewOwner(serviceType);
                Assert.That(Initialized(sdk), Is.True);
                Assert.Throws<InvalidOperationException>(() => { NewOwner(serviceType); }, "A second runtime constructor must be refused without stealing this owner.");
                using (var initializationDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                {
                    var opening = Initialize(serviceType, owner, initializationDeadline.Token);
                    yield return Completed(opening, "Production EditorSimulate initialization", 40);
                    opening.GetAwaiter().GetResult();
                }
                Assert.That((bool)Field(owner, "editorSimulate"), Is.True);
                var package = Field(owner, "package");
                var manager = Field(package, "_resourceManager");
                int baselineHandles = HandleCount(manager);
                Assert.That(baselineHandles, Is.Zero);
                report["baselineHandleCount"] = baselineHandles;
                report["playModeType"] = Field(package, "_playModeImpl").GetType().FullName;
                var assets = owner as IAssetService;
                Assert.That(assets, Is.Not.Null, "The reflected Bootstrap object must implement the actual Core IAssetService.");
                scope = new BindingScope(default);
                foreach (var row in Required)
                {
                    Task<Object> load = assets.LoadAsync<Object>(row.Address, scope);
                    yield return Completed(load, row.Address, 30);
                    Object asset = load.GetAwaiter().GetResult();
                    Assert.That(asset, Is.Not.Null, row.Address);
                    string physical = Resolve(row.Path);
                    string expectedGuid = ReadGuid(physical + ".meta");
                    Assert.That(UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string actualGuid, out long localId), Is.True);
                    Assert.That(actualGuid, Is.EqualTo(expectedGuid), row.Address + " actual Yoo asset GUID");
                    Assert.That(localId, Is.Not.Zero);
                    var identity = new JObject { ["address"] = row.Address, ["path"] = physical,
                        ["guid"] = actualGuid, ["fileID"] = localId, ["type"] = asset.GetType().FullName };
                    if (row.Prefab)
                    {
                        var prefab = asset as GameObject;
                        Assert.That(prefab, Is.Not.Null, row.Address);
                        var map = prefab.GetComponent<BindingMap>();
                        Assert.That(map, Is.Not.Null, row.Address); map.Validate();
                        Assert.That(map.transform, Is.SameAs(prefab.transform));
                        Assert.That(UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(map, out string mapGuid, out long mapId), Is.True);
                        Assert.That(mapGuid, Is.EqualTo(expectedGuid));
                        Assert.That(mapId, Is.EqualTo(RootBindingMapId(physical, localId)), row.Address + " serialized root BindingMap identity");
                        identity["bindingMapFileID"] = mapId;
                    }
                    else
                    {
                        Assert.That(asset, Is.InstanceOf<ScriptableObject>());
                        Assert.That(asset.GetType().FullName, Is.EqualTo("AstralOath.Client.Shop.ShopMotionArt"));
                    }
                    rows.Add(identity); asset = null; load = null;
                }
                Assert.That(rows.Count, Is.EqualTo(11));
                Assert.That(HandleCount(manager), Is.GreaterThanOrEqualTo(11));
                scope.Dispose(); scope = null;
                Assert.That(HandleCount(manager), Is.EqualTo(baselineHandles), "BindingScope must release all eleven real SDK asset handles.");
                var cleanup = ((IAssetCleanup)owner).CleanupAsync();
                yield return Completed(cleanup, "Production asset cleanup", 35); cleanup.GetAwaiter().GetResult();
                Assert.That(HandleCount(manager), Is.EqualTo(baselineHandles));
                report["releasedHandleCount"] = HandleCount(manager);
                report["productionCleanupCompleted"] = true;
                owner.Dispose(); owner = null;
                Assert.That(Initialized(sdk), Is.False);
                report["secondRuntimeReleased"] = true;
                // Reacquisition proves destruction did not strand the SDK singleton.
                owner = NewOwner(serviceType); owner.Dispose(); owner = null;
                Assert.That(Initialized(sdk), Is.False);
                report["runtimeReacquiredAndReleased"] = true;
                report["status"] = "Passed";
            }
            finally
            {
                try { scope?.Dispose(); }
                finally
                {
                    try { owner?.Dispose(); }
                    finally
                    {
                        report["sdkInitializedAfterFinally"] = Initialized(sdk);
                        File.WriteAllText(Path.Combine(directory, "Receipt.json"), report.ToString());
                    }
                }
            }
        }

        static IEnumerator Completed(Task task, string phase, float seconds)
        {
            double end = Time.realtimeSinceStartupAsDouble + seconds;
            while (!task.IsCompleted && Time.realtimeSinceStartupAsDouble < end) yield return null;
            Assert.That(task.IsCompleted, Is.True, phase + " did not complete within the finite probe deadline.");
        }
        static Type Find(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(value => value.GetType(name)).FirstOrDefault(value => value != null)
            ?? throw new InvalidOperationException("Production type unavailable: " + name);
        static IDisposable NewOwner(Type type)
        {
            try { return (IDisposable)type.GetConstructor(new[] { typeof(string) }).Invoke(new object[] { "Foundation" }); }
            catch (TargetInvocationException error) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        static Task Initialize(Type type, object owner, CancellationToken token) => (Task)type.GetMethod("InitializeAsync", Members, null,
            new[] { typeof(CancellationToken), typeof(string) }, null).Invoke(owner, new object[] { token, null });
        static bool Initialized(Type sdk) => (bool)sdk.GetProperty("Initialized", Statics).GetValue(null);
        static object Field(object owner, string name)
        {
            for (var type = owner.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, Members | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(owner);
            }
            throw new MissingFieldException(owner.GetType().FullName, name);
        }
        static int HandleCount(object manager)
        {
            var providers = (IDictionary)Field(manager, "ProviderDic");
            return providers.Values.Cast<object>().Sum(provider => (int)Field(provider, "_handles").GetType().GetProperty("Count").GetValue(Field(provider, "_handles")));
        }
        static string Resolve(string path) => (string)Find("AstralOath.Editor.AssetNamePaths").GetMethod("Resolve", Statics).Invoke(null, new object[] { path });
        static string ReadGuid(string path)
        {
            var match = Regex.Match(ReadProjectText(path), @"(?m)^guid: ([0-9a-f]{32})\r?$");
            Assert.That(match.Success, Is.True, path); return match.Groups[1].Value;
        }
        static long RootBindingMapId(string prefabPath, long gameObjectId)
        {
            string bindingScript = ReadGuid(Resolve("Assets/Game/Common/BindingMap.cs") + ".meta");
            var docs = Regex.Matches(ReadProjectText(prefabPath), @"(?ms)^--- !u!114 &(-?\d+)\r?\n(.*?)(?=^---|\z)");
            var matches = docs.Cast<Match>().Where(doc => Regex.IsMatch(doc.Groups[2].Value, @"(?m)^  m_GameObject: \{fileID: " + gameObjectId + @"\}\r?$") &&
                Regex.IsMatch(doc.Groups[2].Value, @"(?m)^  m_Script: \{fileID: 11500000, guid: " + bindingScript + @", type: 3\}\r?$" )).ToArray();
            Assert.That(matches.Length, Is.EqualTo(1), prefabPath + " root serialized BindingMap");
            return long.Parse(matches[0].Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        }
        static string ReadProjectText(string path) => File.ReadAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), path));
    }
}
#endif
