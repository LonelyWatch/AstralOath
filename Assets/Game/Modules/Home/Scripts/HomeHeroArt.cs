using System;
using AstralOath.Shared.Battle;
using UnityEngine;

namespace AstralOath.Client.Home
{
    public sealed class HomeHeroArt : ScriptableObject
    {
        public const string Address = "home/hero-art";

        [Serializable]
        public sealed class Skill
        {
            public string name, description, soul, cooldown, burnTitle, burnCost, burnDescription, upgrades;
            public Sprite icon;
            public RelatedEffect[] effects;
        }

        [Serializable]
        public sealed class RelatedEffect
        {
            public string name, description;
            public Sprite icon;
            public bool isStatus, debuff;
        }

        [Serializable]
        public sealed class Hero
        {
            public string id, name, heroClass, elementId, zodiac;
            public string[] filterEffects;
            public BattleCatalogData.GrowthRow growth;
            public BattleCatalogData.AwakeningRow[] awakeningSteps;
            public Skill[] skills;
            public Imprint imprint;
            public Sprite imprintFormation;
            public Sprite portrait, cardPortrait, illustration, element, cardElement, role, zodiacIcon;
            public TextAsset skeleton, atlas;
            public Texture2D page;
            public TextAsset modelSkeleton, modelAtlas;
            public Texture2D modelPage;
        }

        [Serializable]
        public sealed class Imprint
        {
            public string id, direction, stat, release, selfStat, focus;
        }

        public Hero[] heroes = Array.Empty<Hero>();
        public BattleCatalogData.SpecialtyRow[] specialties = Array.Empty<BattleCatalogData.SpecialtyRow>();

        public HeroSpecialtyStats GetSpecialty(string heroId) =>
            Array.Find(specialties ?? Array.Empty<BattleCatalogData.SpecialtyRow>(),
                row => row != null && StringComparer.Ordinal.Equals(row.heroId, heroId))?.ToStats();
        public Sprite star, awakenedStar;
        [Serializable] public sealed class GrowthCircle
        {
            public TextAsset skeleton, atlas, particles;
            public Texture2D page, particleTexture;
            public Shader promotionRingShader;
            public TextAsset zodiacEmitters;
            public Texture2D zodiacStar;
        }
        public GrowthCircle growthCircle;
        [Serializable] public sealed class PromotionLayer
        {
            public string source;
            public float xScale;
            public TextAsset skeleton,atlas;
            public Texture2D page;
        }
        [Serializable] public sealed class PromotionStar
        {
            public PromotionLayer[] layers;
            public TextAsset particles;
            public Texture2D fire;
        }
        public PromotionStar promotionStar;
        [Serializable] public sealed class Constellations { public Constellation[] signs; }
        [Serializable] public sealed class Constellation { public string sign; public Stone[] points; public Link[] edges; }
        [Serializable] public sealed class Stone { public float x,y; public bool major; }
        [Serializable] public sealed class Link { public float x,y,dx,dy,width; }
        public Constellations constellations;
    }
}
