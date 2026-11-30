using System;
using AstralOath.Client.Common;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    [Serializable]
    public sealed class AttendanceReward
    {
        public int day, quantity, rarity;
        public string itemId, name, icon, description;
    }

    [Serializable]
    public sealed class AttendanceCalendar
    {
        public int cycle, claimedDays, consecutiveDays;
        public string serviceDay;
        public bool canClaim;
        public AttendanceReward[] rewards;
    }

    public sealed class MerurinAttendance : UIPanelBase
    {
        public const string Address = "home/merurin-attendance";
        public override string PrefabPath => Address;
        internal BindingMap Map => Bindings;
        public override void Validate()
        {
            Bindings.Require<RawImage>("portrait");
            Bindings.Require<GameButton>("confirm");
            Bindings.Require<BindingMap>("itemTooltip");
            for (int i = 1; i <= 28; i++) Bindings.Require<BindingMap>("day" + i);
        }
    }
}
