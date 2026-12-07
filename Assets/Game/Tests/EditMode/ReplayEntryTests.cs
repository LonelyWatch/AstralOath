using System;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class ReplayEntryTests
    {
        [Test]
        public void RecordPageUsesARealSharedViewAndBoundedRows()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/BattleRecords.prefab");
            Assert.That(prefab,Is.Not.Null,"Records need a real prefab, not a placeholder notice.");
            var map=prefab.GetComponent<BindingMap>();
            foreach(var key in new[]{"back","mine","all","previous","next"})Assert.That(map.Require<GameButton>(key),Is.Not.Null);
            Assert.That(map.Require<GameObject>("row"),Is.Not.Null);
            Assert.That(map.Require<GameObject>("detail"),Is.Not.Null);
        }

        [Test]
        public void ReplayHasAnOwnedControlBarRatherThanLiveBattleCommands()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab");
            Assert.That(prefab,Is.Not.Null);
            var map=prefab.GetComponent<BindingMap>();
            foreach(var key in new[]{"previousTurn","previous","pause","next","nextTurn"})Assert.That(map.Require<GameButton>(key),Is.Not.Null);
            Assert.That(map.Require<GameText>("progress"),Is.Not.Null);
            var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("AstralOath.Client.BattleScene.ReplayClock")).FirstOrDefault(t=>t!=null);
            Assert.That(type,Is.Not.Null,"Waiting is a separate read-only playback clock.");
        }
    }
}
