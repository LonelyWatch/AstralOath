using System.Linq;
using AstralOath.Client.BattleScene;
using NUnit.Framework;
using UnityEngine;
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonPhaseTests
    {
        [Test]
        public void OriginalRockTilePhaseAndWaveTravelMatchTheTwoRegisteredBattleFrames()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DungeonStageCatalog>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/DamedStageArt.asset");
            Assert.That(catalog,Is.Not.Null);var stage=catalog.stages.Single(s=>s.id=="damed");
            var bounds=stage.stagePrefab.transform.Find("Layer18").GetComponentsInChildren<SpriteRenderer>().Select(s=>s.bounds).ToArray();
            // At2348x1320 original real damed0 begins around525px inW1 and294px
            // inW2 (independently registered atlas patches), without changing its
            // center pivot or3.55..3.58px/source-px battle scale.
            Assert.That(bounds.Any(b=>b.min.x>=-3.8f&&b.min.x<=-3.3f),Is.True,
                "The unchanged source rock tile has the wrong initial horizontal phase.");
            var ground=stage.layers.Single(l=>l.path=="Layer18");
            float travel=stage.runDistance*stage.sourcePixel*ground.parallax;
            Assert.That(travel,Is.InRange(1.2f,1.36f),"Wave movement should advance about66 source pixels, not160.");
        }
    }
}
