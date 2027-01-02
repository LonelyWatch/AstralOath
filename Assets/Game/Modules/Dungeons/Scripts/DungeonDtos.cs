using System;
using UnityEngine;

namespace AstralOath.Client.Dungeons
{
    [Serializable] public sealed class DungeonPageDto
    {
        public ulong revision;
        public int rank, naturalEnergyCap, sweepRequiredWins, sweepLimit;
        public long energy;
        public DungeonStageDto[] stages = Array.Empty<DungeonStageDto>();
    }
    [Serializable] public sealed class DungeonStageDto
    {
        public string id, typeId, displayName, equipmentDropTableId;
        public int difficulty, unlockRank, energyCost, accountExperience;
        public bool unlocked, battleAvailable, equipmentAvailable, sweepUnlocked, cleared, recent;
        public int sweepStreak;
        public DungeonItemDto[] fixedRewards = Array.Empty<DungeonItemDto>();
        public DungeonItemDto[] chanceRewards = Array.Empty<DungeonItemDto>();
    }
    [Serializable] public sealed class DungeonSweepRequest
    {
        public string requestId;
        public int count;
        public ulong revision;
        // Only the client uses the original quote. The server computes the actual debit.
        [NonSerialized] public long expectedEnergyCost;
    }
    public sealed class DungeonSweepResult
    {
        public int rank, naturalEnergyCap;
        public long energy;
        public Func<AstralOath.Client.Core.BindingScope, System.Threading.Tasks.Task> ShowRewards;
    }
    [Serializable] public sealed class DungeonItemDto
    {
        public string id, instanceId;
        public long quantity;
        public int itemLevel;
        public int probabilityBp; // 仅关卡预览使用，实际结算数量取自已发放的 items。
        public Sprite setIcon;
        internal bool IsEquipment => itemLevel > 0 || !string.IsNullOrEmpty(instanceId);
    }
    [Serializable] public sealed class DungeonHeroDto
    {
        public string instanceId, templateId, name, elementId, formationEffect, classId;
        public string[] activeSets=Array.Empty<string>(), filterEffects=Array.Empty<string>();
        public int level, maxLevel, stars, awakenings, combatPower;
        public int skillPlus;
        public int imprintRank;
        public bool favorite, representative, imprintSelf, imprintUnlocked;
        public Sprite face, card, role, element, imprintFormation, imprintBadge, lockBadge;
    }
    [Serializable] public sealed class DungeonEnemyDto
    {
        public string id, name, element, role, zodiac, intro, strategy, formId, presentationId, rank;
        public string[] skillIds=Array.Empty<string>();
        public bool isBoss;
        public Sprite roleIcon, elementIcon;
        public int level;
        public Sprite face;
    }
    [Serializable] public sealed class DungeonSquadsDto
    {
        public int selectedSquad, maximumSquads;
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
        public int energyRefund;
        public long? rankExpCurrent, rankExpRequired;
        public Sprite accountFace;
        public DungeonHeroDto mvp;
        public DungeonRewardHero[] heroes = Array.Empty<DungeonRewardHero>();
        public DungeonItemDto[] items = Array.Empty<DungeonItemDto>();
    }
}
