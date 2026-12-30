using System;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    [Serializable, Preserve] public sealed class TowerPageDto
    {
        public int highestCleared, currentStage;
        public int score, scorePerClear, division;
        public TowerRankDto[] ranks;
        public int playerRank, opponentRank, winStreak, nextWinBonus;
        public int simulationHeroCount;
        public long flags, conquestPoints, gold, crystals;
        public string playerName;
        public string rankId;
        public TowerStageDto[] stages;
    }
    [Serializable, Preserve] public sealed class TowerRankDto
    {
        public string rankId;
        public int division, requiredScore, skystones, weeklySkystones, weeklyMedals;
        public bool claimed;
    }
    [Serializable, Preserve] public sealed class TowerRewardDto
    {
        public int stage, basePoints, streakBonus, creditedPoints, winStreak;
        public int scoreBefore, scoreAfter, scoreGain, division, rankSkystones;
        public string rankId;
    }
    [Serializable, Preserve] public sealed class TowerStageDto
    {
        public int stage, level, reward;
        public string[] heroIds;
        public int[] heroStars, heroAwakenings;
        public bool cleared, unlocked;
    }
    [Serializable, Preserve] public sealed class TowerTeamDto
    {
        public int stage;
        public TowerHeroDto[] heroes;
        public string[] defenderHeroIds;
    }
    [Serializable, Preserve] public sealed class TowerHeroDto
    {
        public string instanceId, heroId, displayName;
        public string[] activeSets;
        public int level, stars, awakenings, slot, combatPower;
        public int skillPlus;
        [NonSerialized] public Sprite imprintBadge, lockBadge;
        public bool favorite, representative;
    }
    [Serializable, Preserve] public sealed class TowerSquadDto
    {
        public int number;
        public string name;
        public string[] heroInstanceIds;
    }
    [Serializable, Preserve] public sealed class TowerSquadsDto
    {
        public int selectedSquad;
        public TowerSquadDto[] squads;
    }

    public sealed class ArenaTower : UIBaseView
    {
        public const string Address = "arena/tower";
        public override string PrefabPath => Address;
        internal GameButton Button(string key) => Bindings.Require<GameButton>(key);
        internal GameText Text(string key) => Bindings.Require<GameText>(key);
        internal GameText Season => Bindings.transform.Find(NodeLabel.Path("Season profile/Season")).GetComponent<GameText>();
        internal BindingMap Ranks => Bindings.Require<BindingMap>("rankPanel");
        internal BindingMap RankDot => Bindings.Require<BindingMap>("rankDot");
        internal Image RankProgress => Bindings.Require<Image>("rankProgress");
        internal Image RankIcon => Bindings.Require<Image>("rankIcon");
        internal Sprite RankArt(string rank) => Bindings.Require<Image>("rank." + rank).sprite;
        internal Sprite Element(string id) => Bindings.Require<Image>("element." + id).sprite;
        internal ScrollRect List => Bindings.Require<ScrollRect>("list");
        internal GameObject Row => Bindings.Require<GameObject>("row");
        internal BindingMap Overlay => Bindings.Require<GameObject>("overlay").GetComponent<BindingMap>();
        public override void Validate()
        {
            foreach (string key in new[] { "back", "shop", "simulation", "record", "challenge" }) _ = Button(key);
            _ = Text("rank"); _ = Text("progress"); _ = Text("status"); _ = RankIcon; _ = List; _ = Row;
            _ = Button("rankOpen"); _ = Button("rankInspect"); _ = RankDot; _ = RankProgress;
            _ = Ranks.Require<ScrollRect>("scroll");
            _ = Ranks.Require<GameObject>("group"); _ = Ranks.Require<GameObject>("row");
            if (!Season) throw new InvalidOperationException("Tower season heading is missing.");
            if (!Overlay) throw new InvalidOperationException("Tower formation overlay requires a BindingMap.");
        }
    }
}
