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
        public AudioClip[] claimCues;
        public AudioClip[] courierVoices;
        public string voiceLocale = "ja";
        [Range(0,1)] public float claimVolume = 1;
        [Range(0,1)] public float voiceVolume = 1;
    }
}
