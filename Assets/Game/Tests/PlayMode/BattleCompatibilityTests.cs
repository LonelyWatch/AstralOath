#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class BattleCompatibilityTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static Type BattleType(string name) => typeof(BattleOnlineLaunch).Assembly.GetType("AstralOath.Client.BattleScene." + name, true);
        static TextAsset Catalog => AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");

        [Test]
        public void WorkspaceCompatibilityAcceptsOnlyTextChanges()
        {
            var current = JsonConvert.DeserializeObject<BattleCatalogData>(Catalog.text);
            var frozen = JObject.FromObject(current);
            frozen["messages"][0]["zhCn"] = "Earlier text";
            var method = typeof(BattleReplayData).GetMethod("MatchesWorkspaceCatalog", Static);
            Assert.That(method, Is.Not.Null, "A text-only catalog change currently blocks all old workspace battles.");
            bool Accepts(JToken catalog) => (bool)method.Invoke(null, new object[] { catalog, current });
            Assert.That(Accepts(frozen), Is.True);
            Assert.That(Accepts(null), Is.False);
            frozen["skills"][0]["presentationId"] = "unknown";
            Assert.That(Accepts(frozen), Is.False);
            frozen = JObject.FromObject(current);
            frozen["skills"][0]["resourceCost"] = 999;
            Assert.That(Accepts(frozen), Is.False);
        }

        [TestCase(0, false)]
        [TestCase(4, false)]
        [TestCase(5, true)]
        public void OnlinePreviewRequiresFocusBeforeSelectingDefeat(int amount, bool available)
        {
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(Catalog.text);
            var match = BattlePreviewFactory.Create("focus", 7723, catalog,
                new[] { "c5004", "c1002", "c1008", "c1005" },
                new[] { "c1003", "c1004", "c1062", "c1007" }, duel: true);
            var snapshot = match.Snapshot;
            var actor = snapshot.Units.Single(unit => unit.DefinitionId == "c5004");
            typeof(BattleSnapshot).GetField("<CurrentActorId>k__BackingField", Instance).SetValue(snapshot, actor.InstanceId);
            typeof(BattleResourceSnapshot).GetField("<Amount>k__BackingField", Instance).SetValue(actor.Resource, amount);
            var type = BattleType("BattleOnlineSession");
            using var session = (IDisposable)Activator.CreateInstance(type, Instance, null,
                new object[] { new Uri("http://localhost"), "room", "focus", "hash", "fixture", true,
                    Enum.Parse(type.GetProperty("Mode", Instance).PropertyType, "Tower"), null }, null);
            type.GetProperty("Snapshot", Instance).SetValue(session, snapshot);
            var preview = BattleType("BattleSimulationPreview");
            var hud = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(preview);
            preview.GetField("online", Instance).SetValue(hud, session);
            preview.GetField("ai", Instance).SetValue(hud, new BattleAiPolicy(catalog));
            preview.GetField("maximumCostDiscount", Instance).SetValue(hud, catalog.enhancements
                .Where(row => row.kind == "resource_cost").GroupBy(row => row.skillId)
                .ToDictionary(group => group.Key, group => group.Sum(row => row.value)));
            bool Selectable(string skill) => (bool)preview.GetMethod("CanPreviewSkill", Instance)
                .Invoke(hud, new object[] { catalog.skills.Single(s => s.id == skill) });
            Assert.That(Selectable("c5004.s1"), Is.True);
            Assert.That(Selectable("c5004.s3"), Is.EqualTo(available));
            typeof(BattleUnitSnapshot).GetField("<Statuses>k__BackingField", Instance)
                .SetValue(actor, new[] { BattlePresentationWire.Status(BattleStatusKind.Silence, 1, 0, "opponent", 1) });
            Assert.That(Selectable("c5004.s1"), Is.True, "Silence leaves the basic attack enabled.");
            Assert.That(Selectable("c5004.s3"), Is.False, "A silenced actor cannot aim a fully charged skill.");
        }
    }
}
#endif
