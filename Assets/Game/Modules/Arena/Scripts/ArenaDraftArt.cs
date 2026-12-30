using System;
using AstralOath.Client.Skeletons;
using TMPro;
using UnityEngine;

namespace AstralOath.Client.Arena
{
    public sealed class ArenaDraftArt : ScriptableObject
    {
        public const string Address = "arena/draft-art";

        [Serializable]
        public sealed class Hero
        {
            public string Id, Name, Element, Class;
            public int Level, Stars, Awakenings, BaseStars, Attack, Defense, Health, Speed;
            public string[] FilterEffects = Array.Empty<string>();
            public Sprite ElementIcon, ClassIcon;

            internal Sprite ImprintBadge { get; private set; }

            internal Sprite LockBadge { get; private set; }

            // stats（ArenaDraftHeroInfo）提供冻结属性，imprintBadge、lockBadge（Sprite）仅用于己方持有名册。
            // 返回 Hero 的独立副本，公共模板和其他席位不保留己方标记。
            internal Hero WithStats(ArenaDraftHeroInfo stats, Sprite imprintBadge = null, Sprite lockBadge = null)
            {
                var hero = (Hero)MemberwiseClone();
                hero.ImprintBadge = imprintBadge;
                hero.LockBadge = lockBadge;
                hero.Level = stats.level;
                hero.Stars = stats.stars;
                hero.Awakenings = stats.awakenings;
                hero.Attack = stats.attack;
                hero.Defense = stats.defense;
                hero.Health = stats.health;
                hero.Speed = stats.speed;
                return hero;
            }
        }

        [Serializable]
        public sealed class NativeEffect
        {
            public TextAsset Skeleton, Atlas, Particles;
            public Texture2D Page;
            private SkeletonPlayerSource source;
            internal SkeletonPlayerSource MakeSource() =>
                source ??= ArenaDraftPortrait.CreateSource(Skeleton, Atlas, Page);
        }

        public NativeEffect[] BluePick = Array.Empty<NativeEffect>(), RedPick = Array.Empty<NativeEffect>();
        public NativeEffect FinalBan, BlueGuide, RedGuide, Preban;
        public NativeEffect FormationBack, FormationFront;
        public Texture2D FormationStar;
        public TextAsset PrebanFlashParticles;
        public Texture2D[] ParticleTextures = Array.Empty<Texture2D>();
        public Hero[] Heroes = Array.Empty<Hero>();
        public Sprite[] ScoreDigits = Array.Empty<Sprite>();
        [SerializeField] private TMP_FontAsset scoreFont;
        internal TMP_FontAsset ScoreFont => scoreFont;
        public Sprite GradeGold, GradeAwakened;
        public Sprite ActionGreen, ActionGreenPressed, ActionRed, ActionRedPressed;
    }
}
