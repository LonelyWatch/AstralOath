using System;
using System.Collections.Generic;
using System.IO;
using AstralOath.Client.Skeletons;
using UnityEngine;

namespace AstralOath.Client.Home
{
    public sealed class MerurinAttendanceArt : ScriptableObject
    {
        public const string Address = "home/merurin-attendance-art";
        [Serializable]
        public sealed class Courier
        {
            public string id;
            public TextAsset skeleton, atlas;
            public Texture2D page;

            public SkeletonPlayerSource CreateSource()
            {
                if (!skeleton || !atlas || !page) throw new InvalidDataException("Incomplete attendance courier.");
                using var reader = new StringReader(atlas.text);
                string name;
                do { name = reader.ReadLine()?.Trim().TrimStart('\uFEFF'); } while (name != null && name.Length == 0);
                if (name == null) throw new InvalidDataException("Missing courier atlas page.");
                return new SkeletonPlayerSource(skeleton.text, atlas.text, new Dictionary<string,Texture2D> { [name] = page }, true);
            }
        }
        public Courier courier;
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
