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

        // 无参数，返回 void。只共享遗迹图片，不改原始关卡编号、进度和关卡表。
        [Test]
        public void ArtifactStoneUsesAncientRuinsForOnlyItsEightTiers()
        {
            var art=AssetDatabase.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
            var waves=AssetDatabase.LoadAssetAtPath<DungeonWaveArt>("Assets/Game/Modules/BattleScene/Configs/DungeonWaveArt.asset");
            var method=typeof(DungeonWaveArt).GetMethod("ResolveStage",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
            Assert.NotNull(method,"战斗预览与实战需要同一个副本场景查找入口");
            var original=waves.stages.Single(x=>x.id=="accessory");
            Assert.That(art.StageBackdrop("artifact_stone"),Is.SameAs(art.StageBackdrop("accessory")));
            Assert.That(AssetDatabase.GetAssetPath(art.StageBackdrop("artifact_stone")),Does.EndWith("AncientRuins.png"));
            foreach(string suffix in new[] {"starter","1","10","20","30","40","50","60"})
            {
                string key="artifact_stone_"+suffix;
                Assert.That(method.Invoke(waves,new object[]{key}),Is.SameAs(original),key);
                Assert.That(original.stageIds,Does.Not.Contain(key),"共享背景不可覆写饰品关卡");
            }
            foreach(string invalid in new[] {"artifact_stone_0","artifact_stone_70","artifact_stone_stone_1","artifact_stone_01"})
                Assert.That(method.Invoke(waves,new object[]{invalid}),Is.Null,invalid);
            foreach(var stage in waves.stages)
            foreach(string key in stage.stageIds)
                Assert.That(method.Invoke(waves,new object[]{key}),Is.SameAs(stage),key);
        }

        // 无参数，返回 void。副本菜单、奖励预览和结算的三级神器强化石应和已有强化面板使用同一套物品图和品质框。
        [Test]
        public void ArtifactStoneMenuAndRewardArtUseExistingSprites()
        {
            const string root="Assets/Game/Modules/Dungeons/";
            var art=AssetDatabase.LoadAssetAtPath<DungeonUiArt>(root+"Res/DungeonArt.asset");
            var labels=Newtonsoft.Json.Linq.JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(root+"Configs/Labels.json").text)["rows"]
                .ToDictionary(r=>(string)r["key"], r=>(string)r["text"]);
            Assert.That(art.TypeCard("artifact_stone"),Is.Not.Null);
            Assert.That(art.TypeCard("artifact_stone"),Is.Not.SameAs(art.TypeCard("accessory_stone")));
            Assert.That(labels["dungeon.type.artifact_stone"],Is.EqualTo("神器强化石"));
            Assert.That(labels["dungeon.category.stone.description"],Does.Contain("神器"));
            foreach(var row in new[] {("lesserCharm",1,"下级"),("greaterCharm",2,"上级"),("epicCharm",3,"传说")})
            {
                string id=row.Item1;
                var icon=art.Material(id);
                Assert.That(icon,Is.Not.Null,id);
                Assert.That(AssetDatabase.GetAssetPath(icon),Does.EndWith("/ArtifactEnhancement/IconStoneArt"+row.Item2+".png"));
                Assert.That(art.FrameForItem(id),Is.Not.Null,id);
                Assert.That(art.FrameForItem(id),Is.SameAs(art.Frame("quality"+AstralOath.Client.Common.ItemFrames.Grade(id))));
                Assert.That(labels["dungeon.item."+id],Is.EqualTo(row.Item3+"神器强化石"));
            }
        }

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
            Assert.AreEqual(48,catalog.stages.SelectMany(s=>s.stageIds).Distinct().Count());
            foreach(var stage in catalog.stages)
            {
                Assert.True((bool)typeof(DungeonStageArt).GetField("coverViewport").GetValue(stage));
                Assert.AreEqual(.5f,stage.combatBrightness);Assert.AreEqual(0,stage.runDistance);
                Assert.AreEqual(8,stage.stageIds.Length);Assert.AreEqual(1,stage.layers.Length);
                Assert.AreEqual(0,stage.layers[0].parallax);Assert.AreEqual(0,stage.layers[0].speed);
                var renderer=stage.stagePrefab.GetComponentsInChildren<SpriteRenderer>(true).Single();
                Assert.AreEqual(stage.designSize.x,renderer.sprite.rect.width);Assert.AreEqual(stage.designSize.y,renderer.sprite.rect.height);
                Assert.AreEqual("AstralOath/DungeonStageSprite",renderer.sharedMaterial.shader.name);
                Assert.AreEqual(0,renderer.sharedMaterial.GetFloat("_PmaSrgb"));
            }
        }
    }
}
