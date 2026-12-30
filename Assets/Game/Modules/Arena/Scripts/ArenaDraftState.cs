using System;
using UnityEngine.Scripting;

namespace AstralOath.Client.Arena
{
    [Serializable, Preserve]
    public sealed class ArenaDraftState
    {
        public string id, roomId, phase, firstPick, activeSide, mySide, battleId, contentHash, deadlineAt;
        public int version, prebanCount, picksRemainingInWindow, previewSequence;
        public string previewHeroId;
        public bool banProtection;
        public string[] eligibleHeroIds;
        public ArenaDraftHeroInfo[] ownedHeroes;
        public ArenaDraftSeat host, guest;

        internal bool IsHost => mySide == "host";
        internal ArenaDraftSeat Own => IsHost ? host : guest;
        internal ArenaDraftSeat Opponent => IsHost ? guest : host;
        internal bool OwnTurn => activeSide == mySide;
        internal bool InProgress => phase != "cancelled" && phase != "battle";
    }

    [Serializable, Preserve]
    public sealed class ArenaDraftSeat
    {
        public ArenaPlayer player;
        public string[] prebans, picks, formation;
        public string ban, protectedHeroId;
        public bool submitted;
        public ArenaDraftHeroInfo[] pickedHeroes;
    }

    [Serializable, Preserve]
    public sealed class ArenaDraftHeroInfo
    {
        public string heroId;
        public int level, stars, awakenings, attack, defense, health, speed, power;
        public int imprintRank;
        public bool locked;
    }

    [Serializable, Preserve]
    internal sealed class ArenaDraftPreview
    {
        public string draftId, heroId;
        public int version, sequence;
    }

    [Serializable, Preserve]
    internal sealed class ArenaDraftAction
    {
        public string requestId, draftId, kind;
        public int version;
        public string[] heroIds;
    }
}
