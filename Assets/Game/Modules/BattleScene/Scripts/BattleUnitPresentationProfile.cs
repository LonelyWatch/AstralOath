using AstralOath.Client.Common;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
namespace AstralOath.Client.BattleScene
{
    // Presentation policy and native resources, separate from authoritative health values.
    [CreateAssetMenu(menuName = "AstralOath/Battle Unit Presentation")]
    public sealed class BattleUnitPresentationProfile : ScriptableObject
    {
        public string StatusAnchor = "top";
        public Vector2 StatusOffset;
        [Min(1)] public int HealthSections = 10;
        public Sprite HealthDivider, Shield;
        public Sprite ResourceFrame, FocusFill, FightingSpiritFill;
        public Sprite SoulCostIcon;
        public Material SoulCostGrayscale;
        public TextAsset StatusManifest, EffectWordCopy;
        public AudioClip ChainFlash;
        public TMP_FontAsset EffectWordFont, LevelFont;
        [SerializeField] internal TMP_FontAsset StatusFont, ComboFont;
        public Material EffectWordOutline;
        public Sprite[] StatusGlyphs, StatusDigits;
        [Range(1, BattleStatusIcons.MaximumColumns)] public int StatusIconsPerRow = BattleStatusIcons.MaximumColumns;
        public BattleSkillPresentationAsset ShieldAura;
        public TextAsset ShieldAuraEffect;
        public BattleSkillPresentationAsset InvincibleAura;
        public TextAsset InvincibleAuraEffect;
        public BattleSkillPresentationAsset StunStars;
        public TextAsset StunStarsEffect;
        public BattleSkillPresentationAsset SleepSymbols;
        public TextAsset SleepSymbolsEffect;
        public TextAsset StealthParticles;
        public Texture2D[] StealthTextures;
        public BattleSkillPresentationAsset FrostbiteApplication;
        public TextAsset FrostbiteApplicationEffect;
        [Min(.001f)] public float DamageSeconds = .16f, HealSeconds = .18f, TrailSeconds = 1.05f;
        [Min(0)] public float TrailDelaySeconds = .25f;
        public TextAsset DeathParticles, OnlineDeathParticles;
        public Texture2D[] DeathTextures;
        [Min(.001f)] public float DeathDarkenSeconds = BattleDeathPresentation.DefaultDarkenSeconds,
            DeathFadeSeconds = BattleDeathPresentation.DefaultFadeSeconds;
        [Min(0f)] public float DeathHoldSeconds = BattleDeathPresentation.DefaultHoldSeconds;
        internal BattleStatusArt CreateStatusArt()
        {
            var art = new BattleStatusArt(StatusManifest, StatusGlyphs, StatusFont, StatusDigits);
            if (!StatusFont && StatusManifest) art.ValidateDigits();
            return art;
        }

        public void ValidateStatusArt() => CreateStatusArt().Validate();

        internal TextAsset GetDeathParticles(bool online) =>
            online && OnlineDeathParticles ? OnlineDeathParticles : DeathParticles;

        internal IReadOnlyDictionary<string, Texture2D> CreateDeathTextures()
        {
            var result = new Dictionary<string, Texture2D>(System.StringComparer.Ordinal);
            if (DeathTextures != null) foreach (var texture in DeathTextures) if (texture) result.Add(SourceAssetKey.Of(texture), texture);
            return result;
        }
    }
}
