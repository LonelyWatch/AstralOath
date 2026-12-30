using System;
using AstralOath.Shared.Battle;
using UnityEngine;

namespace AstralOath.Client.Home
{
    public sealed class HomeHeroArt : ScriptableObject
    {
        public const string Address = "home/hero-art";
        public GearCardArt gearCards;
        public Sprite rosterLock;
        public Sprite imprintPlate, imprintTag, imprintSocket;
        public Sprite[] imprintGrades = Array.Empty<Sprite>();

        // nativeStars（int）是英雄原生星级，rank（int）是该实例刻印次数。返回 Sprite，零档或越界时不显示。
        // 原生三星从 D 起，四星从 C 起，五星从 B 起。升星及切换自身刻印不会改变档位。
        public Sprite ImprintIcon(int nativeStars, int rank)
        {
            if (rank < 1 || nativeStars < 3 || nativeStars > 5 || imprintGrades == null) return null;
            int index = nativeStars - 3 + (rank - 1);
            return index >= 0 && index < imprintGrades.Length ? imprintGrades[index] : null;
        }

        [Serializable]
        public sealed class Skill
        {
            public string id, name, description, soul, cooldown, burnTitle, burnCost, burnDescription, upgrades;
            public RelatedEffect[] effects;
            public string unawakenedDescription, unawakenedCooldown;
            public RelatedEffect[] unawakenedEffects;

            // awakenings 是该实例的觉醒次数。三觉前整组切换，允许旧阶段没有冷却或关联效果。
            public (string Description, string Cooldown, RelatedEffect[] Effects) DetailsAt(int awakenings) =>
                awakenings < 3 && !string.IsNullOrEmpty(unawakenedDescription)
                    ? (unawakenedDescription, unawakenedCooldown, unawakenedEffects)
                    : (description, cooldown, effects);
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
            public string imprintFamily;
            public Imprint imprint;
            public Sprite imprintFormation;
            public Sprite element, cardElement, role, zodiacIcon;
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
            public Sprite imprintDecoration;
        }
        public PromotionStar promotionStar;
        [Serializable] public sealed class Constellations { public Constellation[] signs; }
        [Serializable] public sealed class Constellation { public string sign; public Stone[] points; public Link[] edges; }
        [Serializable] public sealed class Stone { public float x,y; public bool major; }
        [Serializable] public sealed class Link { public float x,y,dx,dy,width; }
        public Constellations constellations;
    }
}
