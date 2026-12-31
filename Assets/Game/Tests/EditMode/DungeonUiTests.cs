using System;
using System.Linq;
using AstralOath.Client.Dungeons;
using NUnit.Framework;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonUiTests
    {
        static readonly DungeonHeroDto[] Owned =
        {
            new DungeonHeroDto { instanceId="a",templateId="c1001" },
            new DungeonHeroDto { instanceId="b",templateId="c1001" },
            new DungeonHeroDto { instanceId="c",templateId="c1005" }
        };
        // 无参数，返回 void。强化石菜单保留旧顺序并在末位接入独立的神器关卡。
        [Test] public void FiveCategoriesCoverEightTypesExactlyOnce()
        {
            Assert.That(DungeonSelection.Categories.Length,Is.EqualTo(5));
            Assert.That(DungeonSelection.Categories.SelectMany(DungeonSelection.Types),Is.EquivalentTo(new[]{
                "equipment","accessory","equipment_stone","accessory_stone","artifact_stone","gold","penguin","spirit_flower"}));
            Assert.That(DungeonSelection.Types("stone"), Is.EqualTo(new[] { "equipment_stone", "accessory_stone", "artifact_stone" }));
            var stage = new DungeonStageDto { typeId="artifact_stone", unlockRank=10, unlocked=true, battleAvailable=true };
            Assert.That(DungeonSelection.CanEnter(stage, 10), Is.True);
            Assert.That(DungeonSelection.CanEnter(stage, 9), Is.False);
        }
        [Test] public void UnknownCategoryDoesNotCreateAnotherDungeon()
        { Assert.Throws<ArgumentException>(()=>DungeonSelection.Types("fake")); }
        [Test] public void ServerGateAndPendingEquipmentBothPreventEntry()
        {
            var stage=new DungeonStageDto { typeId="equipment",unlockRank=10,unlocked=true,battleAvailable=true,equipmentAvailable=true };
            Assert.That(DungeonSelection.CanEnter(stage,10),Is.True);
            Assert.That(DungeonSelection.CanEnter(stage,9),Is.False);
            stage.equipmentAvailable=false;Assert.That(DungeonSelection.CanEnter(stage,10),Is.False);
            stage.typeId="gold";Assert.That(DungeonSelection.CanEnter(stage,10),Is.True);
            stage.unlocked=false;Assert.That(DungeonSelection.CanEnter(stage,10),Is.False);
        }
        [Test] public void CopyKeepsFourPositionGapsAndNeverAliasesSavedSquad()
        {
            var source=new[]{"a","","c"};var copy=DungeonSelection.CopySlots(source);
            Assert.That(copy,Is.EqualTo(new[]{"a","","c",""}));copy[0]="";Assert.That(source[0],Is.EqualTo("a"));
        }
        [Test] public void FourSlotsRejectDuplicateTemplateEvenWithDifferentInstances()
        {
            Assert.That(DungeonSelection.IsValid(new[]{"a","","c",""},Owned),Is.True);
            Assert.That(DungeonSelection.IsValid(new[]{"a","b","",""},Owned),Is.False);
            Assert.That(DungeonSelection.IsValid(new[]{"unknown","","",""},Owned),Is.False);
            Assert.That(DungeonSelection.IsValid(new[]{"","","",""},Owned),Is.False);
            Assert.That(DungeonSelection.IsValid(new[]{"","","",""},Owned,false),Is.True);
        }
        // 无参数。返回 void，验证保存时拒绝重复模板，改选同模板实例则移动至指定位置且不改动原队。
        [Test] public void AssignmentRejectsSameTemplateAndPreservesThePreviousFormation()
        {
            var source=new[]{"a","","",""};
            var duplicate=new[]{"a","b","",""};
            Assert.That(DungeonSelection.IsValid(duplicate,Owned,false),Is.False);
            Assert.Throws<ArgumentException>(()=>DungeonSelection.Assign(duplicate,3,"c",Owned));
            Assert.That(duplicate,Is.EqualTo(new[]{"a","b","",""}));
            Assert.Throws<ArgumentException>(()=>DungeonSelection.Assign(source,2,"unknown",Owned));
            var moved=DungeonSelection.Assign(source,2,"b",Owned);
            Assert.That(moved,Is.EqualTo(new[]{"","b","",""}));
            Assert.That(DungeonSelection.IsValid(moved,Owned),Is.True);
            Assert.That(DungeonSelection.Assign(source,4,"c",Owned),Is.EqualTo(new[]{"a","","","c"}));
            Assert.That(source,Is.EqualTo(new[]{"a","","",""}));
        }
        [Test] public void RemovingOneHeroCanRepairAnOldInvalidSquad()
        { Assert.That(DungeonSelection.Assign(new[]{"a","b","",""},2,"",Owned),Is.EqualTo(new[]{"a","","",""})); }
        [Test] public void SquadOutsideFourPositionsIsRejected()
        { Assert.Throws<ArgumentException>(()=>DungeonSelection.CopySlots(new[]{"a","","","","c"})); }
    }
}
