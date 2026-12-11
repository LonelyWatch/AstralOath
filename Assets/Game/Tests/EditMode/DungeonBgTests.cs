using System;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Dungeons;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.U2D;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonBgTests
    {
        const string Root="Assets/Game/Common/Res/Textures/DungeonBackdrops/";
        static readonly string[] Types={"equipment","accessory","equipment_stone","accessory_stone","gold","penguin","spirit_flower"};

        [Test]
        public void CommonAtlasGenerationExplicitlyExcludesWholeDungeonBackgrounds()
        {
            var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("AstralOath.Editor.CommonAtlases")).First(t=>t!=null);
            var method=type.GetMethod("IsAtlasSourceFolder",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static);
            Assert.NotNull(method,"Whole dungeon backgrounds need the same explicit atlas-purpose boundary on future generation.");
            Assert.False((bool)method.Invoke(null,new object[]{Root.TrimEnd('/')}));
            Assert.True((bool)method.Invoke(null,new object[]{"Assets/Game/Common/Res/Textures/Hud"}));
        }

        [Test]
        public void AuthoredBackgroundsUseSevenUniqueOriginalSpritesAndKeepLargestPage()
        {
            var art=AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
            Assert.NotNull(art,"Fixture prerequisite: generate the existing Dungeon UI and new original background author.");
            var field=typeof(DungeonUiArt).GetField("stageBackdrops");Assert.NotNull(field);
            var rows=(DungeonUiArt.Entry[])field.GetValue(art);
            CollectionAssert.AreEquivalent(Types,rows.Select(r=>r.id).ToArray());
            Assert.AreEqual(7,rows.Select(r=>r.image).Distinct().Count());
            foreach(var row in rows)
            {
                Assert.NotNull(row.image,row.id);
                StringAssert.StartsWith(Root,AssetDatabase.GetAssetPath(row.image));
                Assert.Greater(row.image.rect.width,row.image.rect.height);
            }
            var ice=rows.Single(r=>r.id=="accessory_stone").image;
            Assert.AreEqual(2370,ice.texture.width,"The original ice background must not be silently reduced by the importer.");
            Assert.AreEqual(1080,ice.texture.height);
            foreach(string id in AssetDatabase.FindAssets("t:SpriteAtlas",new[]{"Assets/Game"}))
            {
                var atlas=AssetDatabase.LoadAssetAtPath<SpriteAtlas>(AssetDatabase.GUIDToAssetPath(id));
                Assert.False(rows.Any(r=>atlas.CanBindTo(r.image)),AssetDatabase.GetAssetPath(atlas));
            }
        }

        [Test]
        public void SixStaticStagesCoverTheirOriginalAspectWithoutReplacingEquipmentDamed()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DungeonStageCatalog>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Backdrops/BackdropStages.asset");
            Assert.NotNull(catalog,"Fixture prerequisite: DungeonBgAuthor.BuildStages must generate the bounded static stage catalog.");
            Assert.AreEqual(6,catalog.stages.Length);
            CollectionAssert.AreEquivalent(Types.Where(t=>t!="equipment").ToArray(),catalog.stages.Select(s=>s.id).ToArray());
            Assert.AreEqual(42,catalog.stages.SelectMany(s=>s.stageIds).Distinct().Count());
            foreach(var stage in catalog.stages)
            {
                Assert.True((bool)typeof(DungeonStageArt).GetField("coverViewport").GetValue(stage));
                Assert.AreEqual(.5f,stage.combatBrightness);Assert.AreEqual(0,stage.runDistance);
                Assert.AreEqual(7,stage.stageIds.Length);Assert.AreEqual(1,stage.layers.Length);
                Assert.AreEqual(0,stage.layers[0].parallax);Assert.AreEqual(0,stage.layers[0].speed);
                var renderer=stage.stagePrefab.GetComponentsInChildren<SpriteRenderer>(true).Single();
                Assert.AreEqual(stage.designSize.x,renderer.sprite.rect.width);Assert.AreEqual(stage.designSize.y,renderer.sprite.rect.height);
                Assert.AreEqual("AstralOath/DungeonStageSprite",renderer.sharedMaterial.shader.name);
                Assert.AreEqual(0,renderer.sharedMaterial.GetFloat("_PmaSrgb"));
            }
        }
    }
}
