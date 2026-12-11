using System.Linq;
using AstralOath.Client.BattleScene;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonLightTests
    {
        [Test]
        public void FormalOriginalStageExportContainsItsExplicitCombatBrightnessCalibration()
        {
            var source=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/Source.json");
            Assert.That(source,Is.Not.Null);
            var value=(float?)JObject.Parse(source.text)["presentation"]["combatBrightness"];
            Assert.That(value,Is.EqualTo(.5f),"The stage phase must use its explicit source-exported project calibration rather than a hidden runtime constant.");
        }
        [Test]
        public void ActualOriginalStageAssetReceivesTheConfiguredCombatBrightness()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DungeonStageCatalog>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/DamedStageArt.asset");
            Assert.That(catalog,Is.Not.Null);var stage=catalog.stages.Single(s=>s.id=="damed");
            var field=typeof(DungeonStageArt).GetField("combatBrightness");
            Assert.That(field,Is.Not.Null,"The neutral stage contract must carry the configured brightness to its runtime owner.");
            Assert.That((float)field.GetValue(stage),Is.EqualTo(.5f),"A declared field alone does not bind the actual generated stage asset.");
        }
    }
}
