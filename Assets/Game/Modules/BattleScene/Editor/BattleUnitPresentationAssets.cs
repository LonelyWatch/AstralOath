using Directory = global::AstralOath.Editor.NameDirs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
namespace AstralOath.Client.BattleScene.Editor
{
    public static class BattleUnitPresentationAssets
    {
        const string Root = "Assets/Game/Modules/BattleScene/";
        internal static BattleUnitPresentationProfile Load()
        {
            string directory = Root + "Res/Configs";
            Directory.CreateDirectory(directory); AssetDatabase.Refresh();
            var profile = AssetDatabase.LoadAssetAtPath<BattleUnitPresentationProfile>(directory + "/UnitPresentation.asset");
            if (!profile) { profile = ScriptableObject.CreateInstance<BattleUnitPresentationProfile>(); AssetDatabase.CreateAsset(profile, directory + "/UnitPresentation.asset"); }
            profile.HealthDivider = ImportSprite("game_hud_bar_split.png");
            profile.ResourceFrame = AssetDatabase.LoadAssetAtPath<Sprite>(Root + "Res/Textures/Hud/game_hud_bar_bg.png");
            profile.FocusFill = AssetDatabase.LoadAssetAtPath<Sprite>(Root + "Res/Textures/Hud/game_hud_bar_cp.png");
            profile.FightingSpiritFill = AssetDatabase.LoadAssetAtPath<Sprite>(Root + "Res/Textures/Hud/game_hud_bar_bp.png");
            profile.SoulCostIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/cm_icon_star_s.png");
            profile.SoulCostGrayscale = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Common/Res/Materials/FilterDisabled.mat");
            if (!profile.SoulCostIcon || !profile.SoulCostGrayscale)
                throw new InvalidOperationException("Missing shared soul icon or grayscale material.");
            if (!profile.ResourceFrame || !profile.FocusFill || !profile.FightingSpiritFill)
                throw new InvalidOperationException("Missing native Battle HUD personal resource sprites.");
            UpdateStatusAndShield(profile);
            UpdateDeathEffects(profile);
            EditorUtility.SetDirty(profile); AssetDatabase.SaveAssetIfDirty(profile);
            return profile;
        }
        public static void RefreshStatusArt()
        {
            var profile = AssetDatabase.LoadAssetAtPath<BattleUnitPresentationProfile>(Root + "Res/Configs/UnitPresentation.asset");
            if (!profile) throw new InvalidOperationException("Missing battle unit presentation profile.");
            UpdateStatusAndShield(profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
        }

        public static void RefreshStealthArt()
        {
            var profile = AssetDatabase.LoadAssetAtPath<BattleUnitPresentationProfile>(Root + "Res/Configs/UnitPresentation.asset");
            if (!profile) throw new InvalidOperationException("Missing battle unit presentation profile.");
            UpdateStealth(profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
        }

        private static void UpdateStealth(BattleUnitPresentationProfile profile)
        {
            // The same source particle textures are already part of the battle feedback package.
            const string effects = "Assets/Game/Modules/CharacterPresentation/Res/Shared/Effects/effect/";
            const string textures = Root + "Res/Effects/ActionFeedback/Particles/";
            profile.StealthParticles = AssetDatabase.LoadAssetAtPath<TextAsset>(effects + "stse_hide_pati_01.particle.json");
            profile.StealthTextures = new[]
            {
                AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "aura_02.png"),
                AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "aura_03.png")
            };
            if (!profile.StealthParticles || profile.StealthTextures.Any(texture => !texture))
                throw new InvalidOperationException("Missing stse_hide_pati_01 or its two aura textures.");
        }

        public static void RefreshDeathEffects()
        {
            var profile = AssetDatabase.LoadAssetAtPath<BattleUnitPresentationProfile>(Root + "Res/Configs/UnitPresentation.asset");
            if (!profile) throw new InvalidOperationException("Missing battle unit presentation profile.");
            UpdateDeathEffects(profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
        }

        private static void UpdateDeathEffects(BattleUnitPresentationProfile profile)
        {
            const string folder = Root + "Res/Effects/Death/Particles/";
            profile.DeathParticles = AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "death_pati_02.particle.json");
            profile.OnlineDeathParticles = AssetDatabase.LoadAssetAtPath<TextAsset>(folder + "death_pati_01.particle.json");
            profile.DeathTextures = Directory.GetFiles(folder, "*.png").OrderBy(path => path, StringComparer.Ordinal)
                .Select(path => AssetDatabase.LoadAssetAtPath<Texture2D>(path.Replace('\\', '/'))).ToArray();
            if (!profile.DeathParticles || !profile.OnlineDeathParticles ||
                profile.DeathTextures.Length == 0 || profile.DeathTextures.Any(texture => !texture))
                throw new InvalidOperationException("Run Tools/BattleScene/ImportDeathEffects.py first.");
        }

        private static void UpdateStatusAndShield(BattleUnitPresentationProfile profile)
        {
            const string hud = Root + "Res/Textures/Hud/";
            const string status = hud + "Statuses/";
            const string shield = Root + "Res/Effects/Shield/stse_protect";
            profile.Shield = AssetDatabase.LoadAssetAtPath<Sprite>(Root + "Res/Textures/Hud/game_hud_bar_sh.png");
            profile.StatusManifest = AssetDatabase.LoadAssetAtPath<TextAsset>(status + "source.json");
            profile.ChainFlash = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "Res/Sounds/PvpGate/ChainFlash.wav");
            if (!profile.ChainFlash)
                throw new InvalidOperationException("Run ImportPvpGateAudio.py to import the chained action sound.");
            profile.EffectWordCopy = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + "Res/Configs/BattleEffectWords.zh-Hans.json");
            profile.EffectWordFont = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(
                "Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            profile.EffectWordOutline = AssetDatabase.LoadAssetAtPath<Material>(Root + "Res/Fonts/BattleEffectWordOutline.mat");
            if (!profile.EffectWordCopy || !profile.EffectWordFont || !profile.EffectWordOutline)
                throw new InvalidOperationException("Missing native battle effect word font or localization.");
            // Several status sprites share their physical assets with the formation controls.
            // Resolve the manifest's original keys through the project mapping, including moved icons.
            if (!profile.StatusManifest) throw new InvalidDataException("Missing status manifest.");
            profile.StatusGlyphs = Newtonsoft.Json.Linq.JObject.Parse(profile.StatusManifest.text)["statuses"]
                .Select(row => global::AstralOath.Client.Common.SourceAssetKey.Resolve(
                    Path.GetFileNameWithoutExtension((string)row["asset"])))
                .Distinct(StringComparer.Ordinal).OrderBy(key => key, StringComparer.Ordinal)
                .Select(key => AssetDatabase.LoadAssetAtPath<Sprite>(status + key + ".png")).ToArray();
            global::AstralOath.Editor.UiDigitFonts.BindBattleDigits(profile);
            profile.LevelFont = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(
                "Assets/Game/Common/Res/Fonts/EquipmentEnhancementDigits.asset");
            profile.ShieldAura = LoadAura(shield, "stse_protect", out profile.ShieldAuraEffect);
            profile.InvincibleAura = LoadAura(Root + "Res/Effects/Invincible/stse_invincible", "stse_invincible",
                out profile.InvincibleAuraEffect);
            profile.StunStars = LoadAura(Root + "Res/Effects/Stun/stse_stun", "stse_stun",
                out profile.StunStarsEffect);
            profile.SleepSymbols = LoadAura(Root + "Res/Effects/Sleep/stse_sleep", "stse_sleep",
                out profile.SleepSymbolsEffect);
            UpdateStealth(profile);
            profile.FrostbiteApplication = LoadAura(Root + "Res/Effects/Frostbite/freezing", "freezing",
                out profile.FrostbiteApplicationEffect, "deb_freezing");
            if (!profile.Shield || !profile.StatusManifest || profile.StatusGlyphs.Any(sprite => !sprite) ||
                !profile.LevelFont)
                throw new InvalidOperationException("Run ImportStatusHud.py before updating the unit profile.");
            profile.ValidateStatusArt();
        }
        private static BattleSkillPresentationAsset LoadAura(string path, string stem, out TextAsset effect, string cfxStem = null)
        {
            string cfxPath = cfxStem == null ? path : path.Substring(0, path.LastIndexOf('/') + 1) + cfxStem;
            effect = AssetDatabase.LoadAssetAtPath<TextAsset>(cfxPath + ".cfx.json");
            var asset = new BattleSkillPresentationAsset
            {
                source = "effect/" + stem + ".scsp",
                document = AssetDatabase.LoadAssetAtPath<TextAsset>(path + ".json"),
                atlas = AssetDatabase.LoadAssetAtPath<TextAsset>(path + ".atlas.txt"),
                pageNames = new[] { stem + ".sct" },
                pages = new[] { AssetDatabase.LoadAssetAtPath<Texture2D>(path + ".png") },
                premultipliedAlpha = true,
                scale = .01f
            };
            if (!effect || !asset.document || !asset.atlas || !asset.pages[0])
                throw new InvalidOperationException("Missing native status aura: " + path);
            return asset;
        }

        static Sprite ImportSprite(string name)
        {
            string path = Root + "Res/Textures/Hud/" + name;
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)global::AstralOath.Editor.NameImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false; importer.alphaIsTransparency = true; importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp; importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
        [MenuItem("Tools/战斗场景/更新血条、状态与死亡资源引用")]
        public static void UpgradeScene() => BattleSceneBuilder.MigrateActorStatusTemplates();
    }
}
