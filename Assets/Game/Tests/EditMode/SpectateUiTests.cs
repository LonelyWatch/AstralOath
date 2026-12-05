#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using AstralOath.Client.Arena;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SpectateUiTests
    {
        const string Watch = "Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab";
        const string Result = "Assets/Game/Modules/BattleScene/Res/Prefab/MockResult.prefab";
        [Test] public void SpectatorReusesTheOriginalDraftWithAHiddenSharedExit()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Watch);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(AssetDatabase.AssetPathToGUID(Watch), Is.EqualTo("afdeac38d9e4a274fad0ab58301149e1"));
            Assert.That(ArenaDraft.Address, Is.EqualTo("arena/draft"));
            var map = prefab.GetComponent<BindingMap>();
            map.Validate();
            var leave = map.Require<GameButton>("watchExit");
            Assert.That(leave.gameObject.activeSelf, Is.False, "Only the observing runtime branch shows exit.");
            var original = UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(leave);
            Assert.That(UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original, out string guid, out long _), Is.True);
            Assert.That(guid, Is.EqualTo("5dd9086a88a2bdc4e84b9300976c7703"));
            // The original participant controls stay authored and functional.
            // Read-only runtime bindings/tints are covered by DraftObserverTests.
            _ = map.Require<GameButton>("action"); _ = map.Require<GameButton>("preAction");
            _ = map.Require<TMPro.TMP_InputField>("search"); _ = map.Require<ScrollRect>("roster");
            for (int i = 0; i < 5; i++) { _ = map.Require<BindingMap>("blue" + i); _ = map.Require<BindingMap>("red" + i); }
            _ = map.Require<RawImage>("featured");
            _ = map.Require<GameText>("status");
        }

        [Test] public void MockResultKeepsWinnerProfileAndConfirmSeparateFromFriendshipStatistics()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Result);
            Assert.That(prefab, Is.Not.Null, "Mock-arena winner follows result_base/n_pvplive_watch.");
            var map = prefab.GetComponent<BindingMap>();
            map.Validate();
            _ = map.Require<RectTransform>("emblem");
            _ = map.Require<GameText>("winnerLabel");
            _ = map.Require<GameText>("winnerName");
            _ = map.Require<GameText>("realmName");
            _ = map.Require<Image>("avatar");
            _ = map.Require<Image>("rank");
            _ = map.Require<GameButton>("confirm");
            foreach (string key in new[] { "statistics", "details", "friendship", "guildName" })
                Assert.Throws<InvalidOperationException>(() => map.Require<Component>(key));
        }

        [TestCase(Result)]
        public void NewFixedPagesUseStandardAnchorsAndBoundedNativeDesign(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null);
            foreach (var rect in prefab.GetComponentsInChildren<RectTransform>(true))
                foreach (float value in new[] { rect.anchorMin.x, rect.anchorMin.y, rect.anchorMax.x, rect.anchorMax.y })
                    Assert.That(value == 0 || value == .5f || value == 1, Is.True, rect.name + " anchor expresses ownership.");
            Assert.That(prefab.GetComponentsInChildren<AudioSource>(true).All(audio => !audio.playOnAwake), Is.True);
        }
    }
}
#endif
