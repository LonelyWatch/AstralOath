using System;
using UnityEngine;

namespace AstralOath.Client.Dungeons
{
    [Serializable] public sealed class DungeonPageDto
    {
        public ulong revision;
        public int rank, naturalEnergyCap;
        public long energy;
        public DungeonStageDto[] stages = Array.Empty<DungeonStageDto>();
    }
    [Serializable] public sealed class DungeonStageDto
    {
        public string id, typeId, displayName, equipmentDropTableId;
        public int difficulty, unlockRank, energyCost, accountExperience;
        public bool unlocked, battleAvailable, equipmentAvailable;
        public DungeonItemDto[] fixedRewards = Array.Empty<DungeonItemDto>();
    }
    [Serializable] public sealed class DungeonItemDto
    {
        public string id;
        public long quantity;
        public int itemLevel;
        public Sprite setIcon;
    }
    [Serializable] public sealed class DungeonHeroDto
    {
        public string instanceId, templateId, name, elementId;
        public int level, stars, awakenings, combatPower;
        public Sprite face, card, role, element;
    }
    [Serializable] public sealed class DungeonEnemyDto
    {
        public string id, name, element;
        public int level;
        public Sprite face;
    }
    [Serializable] public sealed class DungeonSquadsDto
    {
        public int selectedSquad;
        public DungeonSquadDto[] squads = Array.Empty<DungeonSquadDto>();
    }
    [Serializable] public sealed class DungeonSquadDto
    {
        public int number;
        public string name;
        public string[] heroInstanceIds = Array.Empty<string>();
    }
    public sealed class DungeonRewardHero
    {
        public DungeonHeroDto hero;
        public long? experience;
    }
    public sealed class DungeonRewardDto
    {
        public string battleId, outcome;
        public int rank;
        public long accountExperience, energyCredit;
        public DungeonHeroDto mvp;
        public DungeonRewardHero[] heroes = Array.Empty<DungeonRewardHero>();
        public DungeonItemDto[] items = Array.Empty<DungeonItemDto>();
    }
}
