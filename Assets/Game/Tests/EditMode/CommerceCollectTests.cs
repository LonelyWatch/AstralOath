using System;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using AstralOath.Editor;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using YooAsset.Editor;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class CommerceCollectTests
    {
        static readonly string[] Paths = {
            "Assets/Game/Modules/ChannelChat/Res/Prefab/ChatNotice.prefab",
            "Assets/Game/Common/Res/Prefab/QuantitySelect.prefab",
            "Assets/Game/Common/Res/Prefab/PopupBackdrop.prefab",
            "Assets/Game/Common/Res/Prefab/PopupRule.prefab",
            "Assets/Game/Common/Res/Prefab/PopupExchange.prefab",
            "Assets/Game/Common/Res/Prefab/PopupTitle.prefab",
            "Assets/Game/Modules/Shop/Res/Prefab/WalletBuy.prefab",
            "Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab",
            "Assets/Game/Modules/BattleScene/Res/Prefab/MockResult.prefab",
            "Assets/Game/Modules/BattleScene/Res/Prefab/BattleFrenzy.prefab",
            "Assets/Game/Modules/Shop/Res/Effects/Motion/ShopMotionArt.asset"
        };

        [Test]
        public void CurrentFoundationContainsAllElevenTaskCollectors()
        {
            var group = Target(AssetBundleCollectorSettingData.Setting);
            string[] missing = Paths.Where(path => group.Collectors.Count(row => Actual(row.CollectPath) == Actual(path)) != 1).ToArray();
            Assert.That(missing, Is.Empty, "Declared C# addresses are not Yoo collection records. Missing or duplicate: " + string.Join(", ", missing));
        }

        [Test]
        public void AppendingIsIdempotentAndPreservesCallerGroupsRecordsAndFields()
        {
            var clone = Object.Instantiate(AssetBundleCollectorSettingData.Setting);
            try
            {
                var group = Target(clone);
                group.Collectors.RemoveAll(row => Paths.Any(path => Actual(path) == Actual(row.CollectPath)));
                var extra = new AssetBundleCollectorGroup { GroupName = "CallerHero", GroupDesc = "Caller-owned approved record", AssetTags = "CallerTag" };
                string avatar = Actual("Assets/Game/Common/Res/Prefab/PlayerAvatar.prefab");
                extra.Collectors.Add(new AssetBundleCollector { CollectPath = avatar, CollectorGUID = AssetDatabase.AssetPathToGUID(avatar), UserData = "CallerData" });
                clone.GetPackage("Foundation").Groups.Add(extra);
                var oldRecords = clone.Packages.SelectMany(p => p.Groups).SelectMany(g => g.Collectors).ToArray();
                var oldFields = oldRecords.Select(JsonUtility.ToJson).ToArray();
                var packages = clone.Packages.ToArray(); var groups = clone.Packages.SelectMany(p => p.Groups).ToArray();
                Assert.That(Append(clone), Is.EqualTo(Paths.Length));
                for (int i = 0; i < oldRecords.Length; i++)
                {
                    Assert.That(clone.Packages.SelectMany(p => p.Groups).SelectMany(g => g.Collectors).Any(row => ReferenceEquals(row, oldRecords[i])), Is.True);
                    Assert.That(JsonUtility.ToJson(oldRecords[i]), Is.EqualTo(oldFields[i]), "Existing collector fields are immutable.");
                }
                Assert.That(clone.Packages.SequenceEqual(packages), Is.True);
                Assert.That(clone.Packages.SelectMany(p => p.Groups).SequenceEqual(groups), Is.True);
                Assert.That(extra.GroupDesc, Is.EqualTo("Caller-owned approved record")); Assert.That(extra.AssetTags, Is.EqualTo("CallerTag"));
                string after = EditorJsonUtility.ToJson(clone);
                Assert.That(Append(clone), Is.Zero);
                Assert.That(EditorJsonUtility.ToJson(clone), Is.EqualTo(after), "Second append must make no serialized change.");
            }
            finally { Object.DestroyImmediate(clone); }
        }

        [Test]
        public void DuplicateTaskAddressFailsBeforeChangingAnyRecord()
        {
            var clone = Object.Instantiate(AssetBundleCollectorSettingData.Setting);
            try
            {
                var group = Target(clone);
                group.Collectors.RemoveAll(row => Paths.Any(path => Actual(path) == Actual(row.CollectPath)));
                string path = Actual(Paths[0]); string guid = AssetDatabase.AssetPathToGUID(path);
                for (int i = 0; i < 2; i++) group.Collectors.Add(new AssetBundleCollector {
                    CollectPath = path, CollectorGUID = guid, AddressRuleName = nameof(HomeArenaAddressRule), PackRuleName = nameof(PackDirectory) });
                string before = EditorJsonUtility.ToJson(clone);
                Assert.Throws<InvalidOperationException>(() => Append(clone));
                Assert.That(EditorJsonUtility.ToJson(clone), Is.EqualTo(before), "Preflight rejection may not normalize, clear or append records.");
            }
            finally { Object.DestroyImmediate(clone); }
        }

        [Test]
        public void SnapshotAcceptsTheActualUnityEditorJsonEnvelope()
        {
            var clone = Object.Instantiate(AssetBundleCollectorSettingData.Setting);
            try
            {
                var serialized = JObject.Parse(EditorJsonUtility.ToJson(clone));
                Debug.Log("CommerceCollect snapshot JSON root keys: " + string.Join(",", serialized.Properties().Select(p => p.Name)));
                string before = EditorJsonUtility.ToJson(clone);
                Assert.DoesNotThrow(() => CheckSnapshot(clone), "An unchanged real Unity settings clone must satisfy the preservation snapshot.");
                Assert.That(EditorJsonUtility.ToJson(clone), Is.EqualTo(before));
            }
            finally { Object.DestroyImmediate(clone); }
        }

        [Test]
        public void NullCallerListsAndEmptyMetadataRemainDistinctDuringAppend()
        {
            var clone = Object.Instantiate(AssetBundleCollectorSettingData.Setting);
            try
            {
                // Foundation collection does not traverse another package's groups,
                // or an inactive group's collectors. Neither belongs to this author.
                var caller = new AssetBundleCollectorPackage { PackageName = "CallerNull", PackageDesc = null, Groups = null };
                clone.Packages.Add(caller);
                var inactive = new AssetBundleCollectorGroup { GroupName = "CallerInactive", GroupDesc = "", ActiveRuleName = "DisableGroup", Collectors = null };
                clone.GetPackage("Foundation").Groups.Add(inactive);
                var empty = new AssetBundleCollectorGroup { GroupName = "CallerEmpty", GroupDesc = null };
                clone.GetPackage("Foundation").Groups.Add(empty);
                Assert.DoesNotThrow(() => Append(clone), "A narrow author must not coalesce or enumerate unrelated nullable lists.");
                Assert.That(caller.Groups, Is.Null); Assert.That(caller.PackageDesc, Is.Null);
                Assert.That(inactive.Collectors, Is.Null); Assert.That(inactive.GroupDesc, Is.EqualTo(""));
                Assert.That(empty.Collectors, Is.Not.Null.And.Empty); Assert.That(empty.GroupDesc, Is.Null);
                string after = EditorJsonUtility.ToJson(clone);
                Assert.That(Append(clone), Is.Zero);
                Assert.That(EditorJsonUtility.ToJson(clone), Is.EqualTo(after));
            }
            finally { Object.DestroyImmediate(clone); }
        }

        static void CheckSnapshot(AssetBundleCollectorSetting settings)
        {
            var author = typeof(ArenaUiBuilder).Assembly.GetType("AstralOath.Editor.CommerceCollect");
            Assert.That(author, Is.Not.Null);
            var type = author.GetNestedType("Snapshot", BindingFlags.NonPublic);
            Assert.That(type, Is.Not.Null);
            var constructor = type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                new[] { typeof(AssetBundleCollectorSetting) }, null);
            var check = type.GetMethod("Check", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(constructor, Is.Not.Null); Assert.That(check, Is.Not.Null);
            try { check.Invoke(constructor.Invoke(new object[] { settings }), new object[] { settings, Target(settings), 0 }); }
            catch (TargetInvocationException error) when (error.InnerException != null)
            { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }

        static string Actual(string path) => AssetNamePaths.Resolve(path);
        static AssetBundleCollectorGroup Target(AssetBundleCollectorSetting setting) => setting.GetPackage("Foundation").Groups.Single(group => group.GroupName == "HomeArena");
        static int Append(AssetBundleCollectorSetting settings)
        {
            var type = typeof(ArenaUiBuilder).Assembly.GetType("AstralOath.Editor.CommerceCollect");
            Assert.That(type, Is.Not.Null, "A narrow append-only collector author is required instead of ConfigureTaskAssets' global rewrite.");
            var method = type.GetMethod("Append", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(AssetBundleCollectorSetting) }, null);
            Assert.That(method, Is.Not.Null);
            try { return (int)method.Invoke(null, new object[] { settings }); }
            catch (TargetInvocationException error) when (error.InnerException != null)
            { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
    }
}
