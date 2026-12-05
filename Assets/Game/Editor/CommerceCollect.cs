using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using YooAsset.Editor;

namespace AstralOath.Editor
{
    // Only the eleven missing main-asset addresses. Existing ShopWindow, other
    // groups, optional backgrounds and every caller-owned record remain owned by callers.
    public static class CommerceCollect
    {
        static readonly (string Path, string Address)[] Required = {
            ("Assets/Game/Modules/ChannelChat/Res/Prefab/ChatNotice.prefab", "chat/notice"),
            ("Assets/Game/Common/Res/Prefab/QuantitySelect.prefab", "common/quantity-select"),
            ("Assets/Game/Common/Res/Prefab/PopupBackdrop.prefab", "common/popup-backdrop"),
            ("Assets/Game/Common/Res/Prefab/PopupRule.prefab", "common/popup-rule"),
            ("Assets/Game/Common/Res/Prefab/PopupExchange.prefab", "common/popup-exchange"),
            ("Assets/Game/Common/Res/Prefab/PopupTitle.prefab", "common/popup-title"),
            ("Assets/Game/Modules/Shop/Res/Prefab/WalletBuy.prefab", "shop/wallet-buy"),
            ("Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab", "shop/purchase"),
            ("Assets/Game/Modules/BattleScene/Res/Prefab/MockResult.prefab", "battle/mock-result"),
            ("Assets/Game/Modules/BattleScene/Res/Prefab/BattleFrenzy.prefab", "battle/frenzy"),
            ("Assets/Game/Modules/Shop/Res/Effects/Motion/ShopMotionArt.asset", "shop/motion")
        };

        [MenuItem("Tools/商店/仅补本轮收集地址")]
        public static void Generate()
        {
            var settings = FreshSettings();
            string path = AssetDatabase.GetAssetPath(settings), meta = path + ".meta";
            byte[] before = File.ReadAllBytes(path), beforeMeta = File.ReadAllBytes(meta);
            var snapshot = new Snapshot(settings);
            var group = Target(settings);
            int originalCount = group.Collectors.Count;
            string output = Output();
            Directory.CreateDirectory(output);
            File.WriteAllBytes(System.IO.Path.Combine(output, "SettingsBefore.asset"), before);
            File.WriteAllBytes(System.IO.Path.Combine(output, "SettingsBefore.meta"), beforeMeta);
            bool saved = false;
            try
            {
                int added = Append(settings);
                var addresses = Collected(settings); // Actual Yoo collector, before any save.
                snapshot.Check(settings, group, added);
                if (!File.ReadAllBytes(path).SequenceEqual(before) || !File.ReadAllBytes(meta).SequenceEqual(beforeMeta))
                    throw new InvalidOperationException("Collector settings changed on disk during preflight; reload the caller's latest settings.");
                if (added != 0)
                {
                    EditorUtility.SetDirty(settings);
                    AssetDatabase.SaveAssetIfDirty(settings); // Never save unrelated loaded assets.
                    saved = true;
                }
                if (!File.ReadAllBytes(meta).SequenceEqual(beforeMeta)) throw new InvalidDataException("Collector meta changed.");
                var after = File.ReadAllBytes(path);
                File.WriteAllBytes(System.IO.Path.Combine(output, "SettingsAfter.asset"), after);
                File.WriteAllText(System.IO.Path.Combine(output, "Receipt.json"), new JObject {
                    ["status"] = added == 0 ? "AlreadyCollectedNoWrite" : "AppendedOnlyMissingTaskCollectors",
                    ["settings"] = path, ["beforeSHA256"] = Hash(before), ["afterSHA256"] = Hash(after),
                    ["metaSHA256"] = Hash(beforeMeta), ["added"] = added, ["originalTargetRecords"] = originalCount,
                    ["preservedOriginalFieldsAndObjectIdentities"] = true, ["actualBeginCollect"] = true,
                    ["addresses"] = JObject.FromObject(addresses), ["limits"] = "No bundle build or runtime IAssetService loading. No optional Garden registration." }.ToString());
            }
            catch
            {
                // Append and BeginCollect are validated before saving. Restore only
                // our new tail in memory; never overwrite a concurrent caller's disk file.
                if (!saved && group.Collectors.Count > originalCount) group.Collectors.RemoveRange(originalCount, group.Collectors.Count - originalCount);
                throw;
            }
        }

        // Pure in-memory author entry for isolated clone tests; it does not save,
        // dirty the global setting singleton, clear a list or fix any existing record.
        public static int Append(AssetBundleCollectorSetting settings)
        {
            if (!settings) throw new ArgumentNullException(nameof(settings));
            var snapshot = new Snapshot(settings);
            var group = Target(settings);
            var pending = Preflight(settings, group);
            group.Collectors.AddRange(pending);
            snapshot.Check(settings, group, pending.Count);
            return pending.Count;
        }

        [MenuItem("Tools/商店/验证实际收集地址")]
        public static void ValidateCollected()
        {
            var settings = FreshSettings();
            var snapshot = new Snapshot(settings);
            var group = Target(settings);
            if (Preflight(settings, group).Count != 0) throw new InvalidOperationException("Task collectors are still missing; Generate must run after final asset adoption.");
            var addresses = Collected(settings);
            snapshot.Check(settings, group, 0);
            Debug.Log("CommerceCollect actual BeginCollect verified " + addresses.Count + " task addresses.");
        }

        static AssetBundleCollectorSetting FreshSettings()
        {
            var current = AssetBundleCollectorSettingData.Setting;
            if (EditorUtility.IsDirty(current) || AssetBundleCollectorSettingData.IsDirty)
                throw new InvalidOperationException("Collector settings have unsaved caller edits; save that target first.");
            string path = AssetDatabase.GetAssetPath(current);
            string expected = AssetNamePaths.Resolve("Assets/Game/Modules/FoundationDemo/AssetBundleCollectorSetting.asset");
            if (path != expected) throw new InvalidOperationException("Unexpected collector settings: " + path);
            // Reload only the target to include records appended by other callers
            // since the previous Editor session/static Setting cache was created.
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<AssetBundleCollectorSetting>(path)
                ?? throw new InvalidOperationException("Cannot reload collector settings.");
        }

        static AssetBundleCollectorGroup Target(AssetBundleCollectorSetting settings)
        {
            var package = settings.Packages.SingleOrDefault(p => p != null && p.PackageName == "Foundation")
                ?? throw new InvalidOperationException("Foundation package is required; this author never creates packages.");
            if (!package.EnableAddressable) throw new InvalidOperationException("Foundation must already use addresses.");
            var group = package.Groups?.SingleOrDefault(g => g != null && g.GroupName == "HomeArena")
                ?? throw new InvalidOperationException("HomeArena group is required; this author never creates groups.");
            if (group.Collectors == null) throw new InvalidOperationException("HomeArena collector list is required; this author never normalizes a null target list.");
            return group;
        }

        static List<AssetBundleCollector> Preflight(AssetBundleCollectorSetting settings, AssetBundleCollectorGroup target)
        {
            var inputs = Required.Select(row => {
                string path = AssetNamePaths.Resolve(row.Path), guid = AssetDatabase.AssetPathToGUID(path);
                if (!File.Exists(path) || string.IsNullOrEmpty(guid) || AssetDatabase.GUIDToAssetPath(guid) != path)
                    throw new InvalidOperationException("Adopt/import the exact task asset before collecting: " + path);
                if (ArenaUiBuilder.AddressFor(path) != row.Address) throw new InvalidOperationException("Task address registry mismatch: " + path);
                return (Path: path, row.Address, Guid: guid);
            }).ToArray();
            if (inputs.Select(x => x.Guid).Distinct().Count() != inputs.Length || inputs.Select(x => x.Address).Distinct().Count() != inputs.Length)
                throw new InvalidOperationException("Task asset GUID/address collision.");
            var package = settings.GetPackage("Foundation");
            foreach (var group in package.Groups)
            {
                if (group == null) throw new InvalidOperationException("Foundation contains a null group.");
                if (!AssetBundleCollectorSettingData.GetActiveRuleInstance(group.ActiveRuleName).IsActiveGroup(new GroupData(group.GroupName))) continue;
                if (group.Collectors == null) throw new InvalidOperationException("Active collector group has a null list: " + group.GroupName);
                foreach (var row in group.Collectors)
                {
                    if (row == null) throw new InvalidOperationException("Active collector group has a null record: " + group.GroupName);
                    string path = AssetNamePaths.Resolve(row.CollectPath);
                    var own = inputs.Where(x => x.Path == path || x.Guid == row.CollectorGUID).ToArray();
                    if (own.Length != 0 && !ReferenceEquals(group, target)) throw new InvalidOperationException("Task asset already belongs to another group: " + path);
                    if (row.CollectorType != ECollectorType.MainAssetCollector || !File.Exists(path)) continue;
                    string address = AssetBundleCollectorSettingData.GetAddressRuleInstance(row.AddressRuleName)
                        .GetAssetAddress(new AddressRuleData(path, row.CollectPath, group.GroupName, row.UserData));
                    if (inputs.Any(x => x.Address == address && x.Path != path)) throw new InvalidOperationException("Task address is already assigned to another asset: " + address);
                }
            }
            var pending = new List<AssetBundleCollector>();
            foreach (var input in inputs)
            {
                var found = target.Collectors.Where(row => AssetNamePaths.Resolve(row.CollectPath) == input.Path || row.CollectorGUID == input.Guid).ToArray();
                if (found.Length > 1) throw new InvalidOperationException("Duplicate task collector/address: " + input.Address);
                if (found.Length == 1)
                {
                    var row = found[0];
                    if (row.CollectPath != input.Path || row.CollectorGUID != input.Guid || row.CollectorType != ECollectorType.MainAssetCollector ||
                        row.AddressRuleName != nameof(HomeArenaAddressRule) || row.PackRuleName != nameof(PackDirectory) || row.FilterRuleName != nameof(CollectAll))
                        throw new InvalidOperationException("Existing task collector fields differ; no implicit normalization: " + input.Address);
                    continue;
                }
                pending.Add(new AssetBundleCollector { CollectPath = input.Path, CollectorGUID = input.Guid,
                    CollectorType = ECollectorType.MainAssetCollector, AddressRuleName = nameof(HomeArenaAddressRule),
                    PackRuleName = nameof(PackDirectory), FilterRuleName = nameof(CollectAll), AssetTags = "", UserData = "" });
            }
            return pending;
        }

        static Dictionary<string, string> Collected(AssetBundleCollectorSetting settings)
        {
            var actual = settings.BeginCollect("Foundation", true, false).CollectAssets;
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var row in Required)
            {
                string path = AssetNamePaths.Resolve(row.Path);
                var matches = actual.Where(asset => asset.Address == row.Address).ToArray();
                if (matches.Length != 1 || matches[0].AssetInfo.AssetPath != path)
                    throw new InvalidOperationException("Actual Yoo address/path is missing or ambiguous: " + row.Address);
                result.Add(row.Address, path);
            }
            return result;
        }

        sealed class Snapshot
        {
            readonly JToken json;
            readonly AssetBundleCollectorPackage[] packages;
            readonly Dictionary<AssetBundleCollectorPackage, AssetBundleCollectorGroup[]> groups;
            readonly Dictionary<AssetBundleCollectorGroup, AssetBundleCollector[]> records;
            readonly (object Target, FieldInfo Field, object Value)[] strings;
            internal Snapshot(AssetBundleCollectorSetting settings)
            {
                json = JToken.Parse(EditorJsonUtility.ToJson(settings)); packages = settings.Packages.ToArray();
                groups = packages.Where(p => p != null).ToDictionary(p => p, p => p.Groups?.ToArray());
                records = groups.Values.Where(x => x != null).SelectMany(x => x).Where(g => g != null)
                    .ToDictionary(g => g, g => g.Collectors?.ToArray());
                // Unity serialization may encode null strings like empty strings;
                // retain their actual CLR values as well as the complete JSON document.
                var models = packages.Where(p => p != null).Cast<object>().Concat(records.Keys.Cast<object>())
                    .Concat(records.Values.Where(x => x != null).SelectMany(x => x).Where(r => r != null).Cast<object>());
                strings = models.SelectMany(model => model.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance)
                    .Where(field => field.FieldType == typeof(string)).Select(field => (model, field, field.GetValue(model)))).ToArray();
            }
            internal void Check(AssetBundleCollectorSetting settings, AssetBundleCollectorGroup target, int added)
            {
                if (!Same(settings.Packages, packages) || groups.Any(pair => !Same(pair.Key.Groups, pair.Value)) ||
                    records.Any(pair => pair.Value == null ? pair.Key.Collectors != null : pair.Key.Collectors == null ||
                        pair.Key.Collectors.Count != pair.Value.Length + (ReferenceEquals(pair.Key, target) ? added : 0) ||
                        !pair.Key.Collectors.Take(pair.Value.Length).SequenceEqual(pair.Value)) ||
                    strings.Any(value => !Equals(value.Value, value.Field.GetValue(value.Target))))
                    throw new InvalidOperationException("Original collector object identity/order changed.");
                var after = JToken.Parse(EditorJsonUtility.ToJson(settings));
                // EditorJsonUtility's real Unity2022 settings envelope is MonoBehaviour.
                // Keep it in the exact comparison rather than discarding metadata.
                var packagesJson = after["MonoBehaviour"]?["Packages"] as JArray
                    ?? throw new InvalidDataException("Unexpected Unity collector JSON envelope.");
                var list = (JArray)packagesJson.Single(p => (string)p["PackageName"] == "Foundation")["Groups"]
                    .Single(g => (string)g["GroupName"] == "HomeArena")["Collectors"];
                for (int i = 0; i < added; i++) list.RemoveAt(list.Count - 1);
                if (!JToken.DeepEquals(json, after)) throw new InvalidOperationException("Original settings/package/group/collector fields changed.");
            }
            static bool Same<T>(IEnumerable<T> current, T[] original) => original == null ? current == null : current != null && current.SequenceEqual(original);
        }

        static string Output()
        {
            string requested = Environment.GetEnvironmentVariable("ASTRAL_COMMERCE_COLLECT");
            DirectoryInfo workspace = null;
            for (var folder = new DirectoryInfo(Application.dataPath).Parent; folder != null; folder = folder.Parent)
                if (File.Exists(System.IO.Path.Combine(folder.FullName, "AGENTS.md"))) workspace = folder;
            if (workspace == null || string.IsNullOrEmpty(requested) || !System.IO.Path.IsPathRooted(requested))
                throw new InvalidOperationException("ASTRAL_COMMERCE_COLLECT must name a fresh workspace artifact directory.");
            string output = System.IO.Path.GetFullPath(requested);
            if (!output.StartsWith(System.IO.Path.Combine(workspace.FullName, ".artifacts") + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new InvalidOperationException("Collector receipt output must be fresh and within workspace .artifacts.");
            return output;
        }

        static string Hash(byte[] value)
        { using var algorithm = SHA256.Create(); return BitConverter.ToString(algorithm.ComputeHash(value)).Replace("-", "").ToLowerInvariant(); }
    }
}
