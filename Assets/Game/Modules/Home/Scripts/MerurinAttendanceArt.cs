using UnityEngine;

namespace AstralOath.Client.Home
{
    public sealed class MerurinAttendanceArt : ScriptableObject
    {
        public const string Address = "home/merurin-attendance-art";
        public HomeHeroArt.Hero courier;
        public Sprite[] icons;
        public Sprite fallbackIcon;
        public Sprite[] itemBackgrounds;
    }
}
