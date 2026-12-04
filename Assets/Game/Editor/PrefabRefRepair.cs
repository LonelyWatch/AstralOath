using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    // One reviewed migration. Never regenerate the owning page or replace its concrete objects.
    public static class PrefabRefRepair
    {
        const string Home = "Assets/Game/Modules/Home/Res/Prefab/";
        const string Host = Home + "HeroInventory.prefab";
        const string BeforeSha = "3eae4424d97737d009ec6cde52e7f71d136067d55367d1e827762a98cf640bb7";
        const string AfterSha = "06f9cbc06e0e83fa39e6a275292fbaa1a644ea2d66eef3cab2854e372e1b483d";
        const string HostMetaSha = "ca37a77e8f7b9983a7d45ed7825dca089d3e7006ce3787517c0b143915ab7582";
        const string HostGuid = "5df659e978850ac4abd5aaa2b21c121a";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        static readonly Regex Modification = new Regex(@"(?m)^    - target: \{fileID: (?<id>-?\d+), guid: (?<guid>\w+), type: 3\}\r?\n      propertyPath: (?<property>[^\r\n]+)\r?\n      value: (?<value>[^\r\n]*)\r?\n      objectReference: \{fileID: 0\}");
        static readonly Source[] Sources = {
            new Source("SingleSlotEquipment", "52b9bcf0fa9d81e418f292935efb04bc", "1198516913459573490",
                "cbd10bf833c1bd9e3fa59c5cf940f582c2104248eac362c56db7c850e85a0187", "ee43876177e89e85cad77d6b5e5baf8fab4f6e2cb4ba8d54a6ecd0b00a694d7a"),
            new Source("EquipmentEnhancement", "13c818b709820cb40b851e0c3ff4887d", "2926061324170376976",
                "8cf647c6c3dc877b69d55c5a6fe814487b6969e437f76f7c50e56328fc3665ff", "7e72c169c6fa459c7d3c434390655915d237340f02d66e79a815a289fffe8b62") };
        static readonly Target[] Targets = {
            new Target(0, "SingleSlotEquipment/SingleSlotComparison/SideBySideComparison/CurrentlyEquipped/VisibleItem/SquareEquipmentArt/Square", "1079377411890750891", "7257638020105724100"),
            new Target(0, "SingleSlotEquipment/SingleSlotComparison/SideBySideComparison/SelectedCandidate/VisibleItem/SquareEquipmentArt/Square", "3514016073519564730", "7921577845513694474"),
            new Target(0, "SingleSlotEquipment/EquippedItemDetail/DetailSafeArea/EquipmentDetails/WornItem/VisibleItem/SquareEquipmentArt/Square", "7502835212504757224", "6922759787618088007", true),
            new Target(1, "EquipmentEnhancement/SquareEquipmentArt/Square", "102622449410506742", "6714941606163773929"),
            new Target(1, "EquipmentEnhancement/EquipmentInformation/SquareEquipmentArt/Square", "5906959105177311524", "5087880869318246286") };

        [MenuItem("Tools/游戏主页/修复本批缩略图旧引用")]
        public static void GenerateThumbnailRefs()
        {
            string hostPath = Physical(Host);
            byte[] before = File.ReadAllBytes(hostPath);
            string beforeSha = Hash(before);
            Require(HashFile(hostPath + ".meta") == HostMetaSha && AssetDatabase.AssetPathToGUID(Host) == HostGuid, "Hero meta/GUID differs from the reviewed baseline.");
            foreach (var source in Sources) ValidateSource(source);
            string text = Utf8.GetString(before);
            Require(before.SequenceEqual(Utf8.GetBytes(text)), "The source encoding cannot round-trip byte-for-byte.");
            var changes = FindChanges(text);
            int stale = changes.Count(change => change.OldId != change.Target.Current);
            Require(stale == 0 || stale == 11, "Partially repaired references: stop instead of guessing the remaining changes.");
            if (stale == 0)
            {
                Require(beforeSha == AfterSha, "All targets resolve, but other host bytes differ from the approved repaired snapshot.");
                Debug.Log("Thumbnail refs already match the approved snapshot; no file, receipt or import was written. SHA256 " + beforeSha);
                return;
            }
            Require(beforeSha == BeforeSha, "Hero bytes differ from the reviewed original snapshot.");
            var builder = new StringBuilder(text);
            foreach (var change in changes.OrderByDescending(change => change.Offset))
            {
                builder.Remove(change.Offset, change.OldId.Length);
                builder.Insert(change.Offset, change.Target.Current);
            }
            byte[] candidate = Utf8.GetBytes(builder.ToString());
            Require(Hash(candidate) == AfterSha, "The candidate contains an unreviewed byte change.");
            var final = FindChanges(builder.ToString());
            Require(final.All(change => change.OldId == change.Target.Current), "The complete candidate must resolve all eleven references.");

            string output = Environment.GetEnvironmentVariable("ASTRAL_THUMB_REF_REPAIR");
            Require(!string.IsNullOrWhiteSpace(output), "Set ASTRAL_THUMB_REF_REPAIR to a new, empty audit directory on the project's volume.");
            output = Path.GetFullPath(output);
            var project = new DirectoryInfo(Path.GetDirectoryName(Application.dataPath));
            string repository = project.Parent?.Name == ".artifacts" ? project.Parent.Parent.FullName : project.FullName;
            string auditRoot = Path.GetFullPath(Path.Combine(repository, ".artifacts/stat-row-anchor-review/ThumbnailRefs")) + Path.DirectorySeparatorChar;
            Require(output.StartsWith(auditRoot, StringComparison.OrdinalIgnoreCase), "Audit output must stay inside this repository's ThumbnailRefs artifacts.");
            Require(string.Equals(Path.GetPathRoot(output), Path.GetPathRoot(hostPath), StringComparison.OrdinalIgnoreCase), "The atomic candidate and host must be on the same volume.");
            Require(!Directory.Exists(output) || !Directory.EnumerateFileSystemEntries(output).Any(), "Use a fresh audit directory; retain earlier evidence.");
            Directory.CreateDirectory(output);
            string candidatePath = Path.Combine(output, "HeroCandidate.prefab");
            string backupPath = Path.Combine(output, "HeroBackup.prefab");
            File.WriteAllBytes(Path.Combine(output, "HeroBefore.prefab"), before);
            File.WriteAllBytes(Path.Combine(output, "HeroMeta.txt"), File.ReadAllBytes(hostPath + ".meta"));
            File.WriteAllBytes(candidatePath, candidate);
            var receipt = new JObject { ["status"] = "PreparedNotApplied", ["host"] = hostPath,
                ["beforeSha256"] = beforeSha, ["expectedAfterSha256"] = AfterSha, ["metaSha256"] = HostMetaSha,
                ["sourceSha256"] = JObject.FromObject(Sources.ToDictionary(source => source.AssetPath, source => source.Sha)),
                ["changes"] = new JArray(changes.Select(change => new JObject { ["instance"] = Sources[change.Target.SourceIndex].Instance,
                    ["sourceGuid"] = Sources[change.Target.SourceIndex].Guid, ["sourcePath"] = change.Target.Path,
                    ["oldFileID"] = change.OldId, ["newFileID"] = change.Target.Current,
                    ["property"] = change.Property, ["value"] = change.Value, ["characterOffset"] = change.Offset })),
                ["scope"] = "Only eleven target.fileID numeric tokens in two existing HeroInventory PrefabInstance regions. No prefab save/regeneration or source-object replacement.",
                ["failurePolicy"] = "Atomic File.Replace, no deletion, metadata-ignore option or automatic retry. Preserve prepared/backup artifacts and re-audit any failure." };
            string receiptPath = Path.Combine(output, "Receipt.json");
            File.WriteAllText(receiptPath, receipt.ToString(), Utf8);
            Require(HashFile(hostPath) == beforeSha && HashFile(hostPath + ".meta") == HostMetaSha, "The host changed during preparation.");
            foreach (var source in Sources) ValidateSource(source);
            try
            {
                File.Replace(candidatePath, hostPath, backupPath);
                Require(HashFile(hostPath) == AfterSha && HashFile(backupPath) == BeforeSha, "Atomic replacement did not produce the approved host/backup hashes.");
                Require(HashFile(hostPath + ".meta") == HostMetaSha, "The host meta changed.");
                AssetDatabase.ImportAsset(Host, ImportAssetOptions.ForceUpdate);
                Require(HashFile(hostPath) == AfterSha && HashFile(hostPath + ".meta") == HostMetaSha && AssetDatabase.AssetPathToGUID(Host) == HostGuid,
                    "The importer changed host bytes/meta/GUID.");
                foreach (var source in Sources) ValidateSource(source);
                receipt["status"] = "AppliedTargetOnly";
                receipt["afterSha256"] = HashFile(hostPath);
                File.WriteAllText(receiptPath, receipt.ToString(), Utf8);
            }
            catch (Exception error)
            {
                receipt["status"] = "FailedRequiresAudit";
                receipt["exceptionType"] = error.GetType().FullName;
                receipt["hresult"] = error.HResult;
                receipt["observedHostSha256"] = File.Exists(hostPath) ? HashFile(hostPath) : null;
                File.WriteAllText(receiptPath, receipt.ToString(), Utf8);
                throw;
            }
            Debug.Log("Applied eleven thumbnail target references only. SHA256 " + AfterSha + "; receipt " + receiptPath);
        }

        static List<Change> FindChanges(string text)
        {
            var changes = new List<Change>();
            for (int sourceIndex = 0; sourceIndex < Sources.Length; sourceIndex++)
            {
                var source = Sources[sourceIndex];
                var regions = Regex.Matches(text, @"(?ms)^--- !u!1001 &" + source.Instance + @"\r?\n.*?(?=^--- !u!|\z)");
                Require(regions.Count == 1, "The reviewed host instance must occur once: " + source.Instance);
                var region = regions[0];
                Require(Regex.Matches(region.Value, @"(?m)^  m_SourcePrefab: \{fileID: 100100000, guid: " + source.Guid + @", type: 3\}\r?$").Count == 1,
                    "The host instance source GUID changed: " + source.Instance);
                foreach (var target in Targets.Where(target => target.SourceIndex == sourceIndex))
                {
                    foreach (var property in target.Properties)
                    {
                        var matches = Modification.Matches(region.Value).Cast<Match>().Where(match => match.Groups["guid"].Value == source.Guid &&
                            match.Groups["property"].Value == property.Key && (match.Groups["id"].Value == target.Stale || match.Groups["id"].Value == target.Current)).ToArray();
                        Require(matches.Length == 1, "Missing or duplicated authored override: " + target.Path + "/" + property.Key);
                        var match = matches[0];
                        Require(match.Groups["value"].Value == property.Value, "The authored override value changed: " + target.Path + "/" + property.Key);
                        changes.Add(new Change(target, match.Groups["id"].Value, region.Index + match.Groups["id"].Index, property.Key, property.Value));
                    }
                }
            }
            Require(changes.Count == 11 && changes.Select(change => change.Offset).Distinct().Count() == 11, "The complete eleven-token plan must be unambiguous.");
            return changes;
        }

        static void ValidateSource(Source source)
        {
            Require(HashFile(Physical(source.AssetPath)) == source.Sha && HashFile(Physical(source.AssetPath) + ".meta") == source.MetaSha,
                "The source bytes/meta differ from the reviewed Main baseline: " + source.AssetPath);
            Require(AssetDatabase.AssetPathToGUID(source.AssetPath) == source.Guid, "The source GUID changed: " + source.AssetPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(source.AssetPath);
            Require(prefab, "The real source prefab is unavailable: " + source.AssetPath);
            foreach (var target in Targets.Where(target => Sources[target.SourceIndex] == source))
            {
                var nodes = prefab.GetComponentsInChildren<RectTransform>(true).Where(rect => NodePath(rect) == target.Path).ToArray();
                Require(nodes.Length == 1, "The concrete source node is not unique: " + target.Path);
                Require(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(nodes[0], out string guid, out long id) && guid == source.Guid &&
                    id.ToString(System.Globalization.CultureInfo.InvariantCulture) == target.Current, "The existing source Rect identity changed: " + target.Path);
            }
        }

        static string Physical(string logical) => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Application.dataPath), logical));
        static string NodePath(Transform node) => node.parent ? NodePath(node.parent) + "/" + node.name : node.name;
        static string HashFile(string path) => Hash(File.ReadAllBytes(path));
        static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
        static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        sealed class Source
        {
            internal readonly string AssetPath, Guid, Instance, Sha, MetaSha;
            internal Source(string name, string guid, string instance, string sha, string metaSha)
            { AssetPath = Home + name + ".prefab"; Guid = guid; Instance = instance; Sha = sha; MetaSha = metaSha; }
        }
        sealed class Target
        {
            internal readonly int SourceIndex;
            internal readonly string Path, Stale, Current;
            internal readonly KeyValuePair<string, string>[] Properties;
            internal Target(int sourceIndex, string path, string stale, string current, bool hasWidth = false)
            {
                SourceIndex = sourceIndex; Path = path; Stale = stale; Current = current;
                var properties = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("m_AnchorMax.x", "1"), new KeyValuePair<string, string>("m_AnchorMax.y", "1") };
                if (hasWidth) properties.Add(new KeyValuePair<string, string>("m_SizeDelta.x", "-1.8252106"));
                Properties = properties.ToArray();
            }
        }
        sealed class Change
        {
            internal readonly Target Target;
            internal readonly string OldId, Property, Value;
            internal readonly int Offset;
            internal Change(Target target, string oldId, int offset, string property, string value)
            { Target = target; OldId = oldId; Offset = offset; Property = property; Value = value; }
        }
    }
}
