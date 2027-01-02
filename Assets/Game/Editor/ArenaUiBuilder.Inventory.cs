using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using AstralOath.Client.BattleScene;
using AstralOath.Shared.Battle;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string HeroInventoryPrefabPath = Home + "Res/Prefab/HeroInventory.prefab";
        private const string HomeMoreMenuPrefabPath = Home + "Res/Prefab/HomeMoreMenu.prefab";
        private const string HomeHeroArtPath = Home + "Configs/HomeHeroArt.asset";
        private const string InventoryPrefix = "home.hero_inventory.";
        private const string InventoryTextures = Home + "Res/Textures/Inventory/";

        [MenuItem("Tools/游戏主页/生成英雄背包")]
        public static void GenerateInventory()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            labels = JsonUtility.FromJson<LabelFile>(File.ReadAllText(Assets[4].Path)).rows
                .ToDictionary(row => row.key, row => row.text);
            GenerateMail();
            BuildSummonAssets();
            BuildInventoryAssets();
            SaveInventoryNavigation();
        }

        private static void BuildInventoryAssets()
        {
            BuildCommonInventoryButtons();
            BuildEquipmentSlotAssets();
            Save(BuildHomeMoreMenu(), HomeMoreMenuPrefabPath);
            Save(BuildHeroInventory(), HeroInventoryPrefabPath);
            BuildHomeHeroArt();
            UIViewRegistry.ValidatePrefab<HomeMoreMenu>(Load<GameObject>(HomeMoreMenuPrefabPath));
            UIViewRegistry.ValidatePrefab<HeroInventory>(Load<GameObject>(HeroInventoryPrefabPath));
        }

        private static Sprite InventoryArt(string stem) => Load<Sprite>(InventoryTextures + stem + ".png");

        // Preserve inventory's existing grade-one sprite. Higher grades now belong to the shared ItemCard atlas.
        internal static string InventoryFramePath(int grade) => grade == 1
            ? InventoryTextures + "EquipmentEnhancement/ItembgStuff1.png"
            : Common + "Textures/ItemCard/ItembgStuff" + grade + ".png";

        private static Sprite InventoryFrame(int grade) => Load<Sprite>(InventoryFramePath(grade));

        private static GameObject BuildHeroInventory()
        {
            BuildBagFilterTabPrefab();
            var root = Root("HeroInventory");
            var bag = Area(root, "Bag", 0, 0, 1, 1);
            var bagBindings = BuildNativeHeroBag(bag);
            var capacity = Text(bag, "Hero capacity", null, 24, .776f, .124f, .085f, .06f,
                new Color32(171, 179, 191, 255), TextAlignmentOptions.MidlineRight);
            bagBindings.Add(("capacity", capacity));
            var roster = Area(root, "Hero roster", 0, 0, 1, 1);
            var rosterBindings = BuildHeroRosterLayout(roster, out var heroComposition);
            PlaceAccountHeader(bag, AccountHeaderPage.Bag);
            var heading = Area(root, "Inventory header", 0, 0, 1, 1);
            var top = Area(heading, "Title bar", 0, 0, 1, .092f);
            Paint(Area(top, "Header rule", 0, .985f, 1, .015f), null, new Color32(255, 255, 255, 34));
            var back = SharedHeaderBack(top);
            var title = AccountPageTitle(top,"Title",InventoryPrefix+"bag");
            var status = Text(root, "Inventory status", InventoryPrefix + "loading", 31, .30f, .398f, .41f, .074f,
                Mist, TextAlignmentOptions.Center);
            var retry = Action(root, "Retry", InventoryPrefix + "retry", 26, .432f, .486f, .145f, .060f,
                out var retryLabel, CommonArt("_btn_green"));
            retry.gameObject.SetActive(false);
            var bindings = new List<(string Key, Object Target)>
            {
                ("bag", bag.gameObject), ("roster", roster.gameObject), ("back", back), ("title", title),
                ("inventoryHeader", heading),
                ("status", status), ("retry", retry), ("retryLabel", retryLabel)
            };
            bindings.AddRange(bagBindings);
            bindings.AddRange(rosterBindings);
            BuildNativeArtifactManagement(root, bag, heroComposition, bindings);
            BuildOwnedEquipment(root, heroComposition, bindings);
            BuildGrowthBag(root, bag, bindings);
            BuildEquipmentEnhancement();
            var enhancement = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(EquipmentEnhancementPath), root);
            Place((RectTransform)enhancement.transform, 0, 0, 1, 1);
            enhancement.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(enhancement.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(enhancement);
            bindings.Add(("gearEnhancement", enhancement.GetComponent<BindingMap>()));
            BuildReforge();
            bindings.Add(("reforge", EmbedReforge(root)));
            ApplyHeroRosterPresentation(bindings);
            BuildHeroGrowth(root, bindings);
            Bind(root, bindings.ToArray());
            BagChromeAuthor.ConfigureNew(root.GetComponent<BindingMap>());
            ConfirmTailAuthor.ConfigureNew(root.GetComponent<BindingMap>());
            BagPageAuthor.ConfigureNew(root.GetComponent<BindingMap>());
            SlotPlaceAuthor.ConfigureInventory(root.GetComponent<BindingMap>());
            AuthorRosterPage(root.GetComponent<BindingMap>());
            SkillAnchorAuthor.ConfigureHero(root.GetComponent<BindingMap>());
            HeroOwnAuthor.ConfigureNew(root.GetComponent<BindingMap>());
            ResponsiveAuthor.ConfigureHero(root.GetComponent<BindingMap>());
            CaptionAnchorAuthor.ConfigureHero(root.GetComponent<BindingMap>());
            roster.gameObject.SetActive(false);
            return root.gameObject;
        }

        private static ScrollRect InventoryScroll(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var frame = Area(parent, name, x, y, w, h);
            var scroll = frame.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 68;
            var viewport = Area(frame, "Viewport", 0, 0, 1, 1);
            viewport.gameObject.AddComponent<RectMask2D>();
            var hit = Paint(viewport, null, Color.clear, true);
            hit.canvasRenderer.cullTransparentMesh = false;
            var content = Area(viewport, "Content", 0, 0, 1, 0);
            content.pivot = new Vector2(.5f, 1f);
            scroll.viewport = viewport;
            scroll.content = content;
            return scroll;
        }

        [Serializable] private sealed class ImprintTable { public HomeHeroArt.Imprint[] heroes; }
        [Serializable] private sealed class StatusArtworkTable { public StatusArtwork[] statuses; }
        [Serializable] private sealed class StatusArtwork { public string kind, group, asset; }

        private static BattleCatalogData ReadHomeBattleCatalog() =>
            JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json"));

        // 与 InventoryStore.ImprintFamily 一致，以稳定名称键合并月光、转职和限定形态，魔神的暗影独立成组。
        private static string ImprintFamily(BattleCatalogData.HeroRow hero)
        {
            if (hero.id == "c5004") return hero.id;
            foreach (string suffix in new[] { "_m.name", "_c.name", "_a01.name" })
                if (hero.nameKey.EndsWith(suffix, StringComparison.Ordinal))
                    return hero.nameKey.Substring(0, hero.nameKey.Length - suffix.Length) + ".name";
            return hero.nameKey;
        }

        // 只更新英雄索引的刻印分组，无参数，无返回值。材料可用性仍以服务端的实例清单为准。
        [MenuItem("Tools/游戏主页/同步英雄刻印分组")]
        public static void SyncImprintFamilies()
        {
            var catalog = Load<HomeHeroArt>(HomeHeroArtPath);
            var families = ReadHomeBattleCatalog().heroes.ToDictionary(hero => hero.id, ImprintFamily, StringComparer.Ordinal);
            var groups = catalog.heroes.Select(hero => families[hero.id]).ToArray();
            if (catalog.heroes.Select(hero => hero.imprintFamily).SequenceEqual(groups)) return;
            for (int i = 0; i < groups.Length; i++) catalog.heroes[i].imprintFamily = groups[i];
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }

        // catalog 为 HomeHeroArt 英雄资源索引。绑定名册锁标、同组卡片底图、提升标记及从 D 到 SSS 的原有档位图，无返回值。
        static void BindImprintArt(HomeHeroArt catalog)
        {
            catalog.rosterLock = Load<Sprite>(Arena + "Res/Textures/LobbyIcons/CmIconEtclock.png");
            catalog.imprintPlate = Load<Sprite>(InventoryTextures + "Growth/ImprintPlate.png");
            catalog.imprintTag = Load<Sprite>(InventoryTextures + "Growth/ImprintTag.png");
            catalog.imprintSocket = Load<Sprite>(InventoryTextures + "Growth/ImprintSocket.png");
            catalog.imprintGrades = new[] { "d", "c", "b", "a", "s", "ss", "sss" }
                .Select(grade => GrowthArt("hero_dedi_a_" + grade)).ToArray();
        }

        private static void BuildHomeHeroArt()
        {
            var source = ReadHomeBattleCatalog();
            var catalog = AssetDatabase.LoadAssetAtPath<HomeHeroArt>(HomeHeroArtPath);
            if (!catalog)
            {
                catalog = ScriptableObject.CreateInstance<HomeHeroArt>();
                AssetDatabase.CreateAsset(catalog, HomeHeroArtPath);
            }
            BindImprintArt(catalog);
            catalog.gearCards = Load<GearCardArt>(GearCardImporter.PathName);
            catalog.star = CommonArt("HeroRoster/cm_icon_star");
            catalog.awakenedStar = CommonArt("HeroRoster/cm_icon_star_j");
            catalog.constellations=JsonUtility.FromJson<HomeHeroArt.Constellations>(File.ReadAllText(InventoryTextures+"Growth/constellations.json"));
            string circlePath=InventoryTextures+"Growth/hero_enchant_circle";
            catalog.growthCircle=new HomeHeroArt.GrowthCircle{
                skeleton=Load<TextAsset>(circlePath+".json"),atlas=Load<TextAsset>(circlePath+".atlas.txt"),
                particles=Load<TextAsset>(circlePath+"_pati.json"),page=Load<Texture2D>(circlePath+".png"),
                particleTexture=Load<Texture2D>("Assets/Game/Modules/CharacterPresentation/Res/Shared/Textures/particle/pati_01.png"),
                promotionRingShader=Load<Shader>(InventoryTextures+"Growth/PromotionRing.shader"),
                zodiacEmitters=Load<TextAsset>(InventoryTextures+"Growth/zodiac_sky.json"),
                zodiacStar=Load<Texture2D>("Assets/Game/Modules/Arena/Res/Animations/Formation/Particles/zodiac_star1.png")
            };
            string starPath=InventoryTextures+"Growth/uieff_char_promotion_star_";
            catalog.promotionStar=new HomeHeroArt.PromotionStar{
                imprintDecoration = ImprintDecoration(),
                layers=new[]{"sideline","sideline","centerimpect","centereff_1","centereff_2"}.Select((part,i)=>
                    new HomeHeroArt.PromotionLayer{
                        source="uieff_char_promotion_star_"+part,
                        xScale=i==1?-2.24f:2.24f,
                        skeleton=Load<TextAsset>(starPath+part+".json"),atlas=Load<TextAsset>(starPath+part+".atlas.txt"),
                        page=Load<Texture2D>(starPath+part+".png")
                    }).ToArray(),
                particles=Load<TextAsset>(starPath+"pat.json"),fire=Load<Texture2D>(InventoryTextures+"Growth/fire.png")
            };
            PopulateHomeHeroes(catalog, source);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        static Sprite ImprintDecoration() => InventoryArt("Standalone/Growth/MemoryImprintBg3");

        // 同步名册锁标、刻印材料槽和候选列表的素材引用，无参数，无返回值。保留英雄索引、觉醒及升星资源。
        [MenuItem("Tools/游戏主页/同步刻印材料槽装饰")]
        public static void SyncImprintArt()
        {
            var catalog = Load<HomeHeroArt>(HomeHeroArtPath);
            var decoration = ImprintDecoration();
            BindImprintArt(catalog);
            catalog.promotionStar.imprintDecoration = decoration;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }

        // 无参数，返回 void。只同步已导入的十二星座坐标，不重建英雄资料和背包预制体。
        public static void SyncHomeConstellations()
        {
            var catalog = Load<HomeHeroArt>(HomeHeroArtPath);
            var charts = JsonUtility.FromJson<HomeHeroArt.Constellations>(
                File.ReadAllText(InventoryTextures + "Growth/Constellations.json"));
            if (charts?.signs?.Length != 12 || charts.signs.Any(s => s.points?.Length != 12 || s.edges == null || s.edges.Length == 0))
                throw new InvalidDataException("Incomplete hero awakening constellations.");
            catalog.constellations = charts;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }

        // Hero releases update only the existing hero index and full specialty stat profiles.
        public static void SyncHomeHeroes()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<HomeHeroArt>(HomeHeroArtPath);
            if (!catalog) throw new InvalidOperationException("Existing HomeHeroArt is required for hero sync.");
            var source = ReadHomeBattleCatalog();
            PopulateHomeHeroes(catalog, source);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }

        private static void PopulateHomeHeroes(HomeHeroArt catalog, BattleCatalogData source)
        {
            var growth = source.growthPresets.ToDictionary(preset => preset.id, StringComparer.Ordinal);
            var filterData=ReadDraftFilterCatalog();
            var effectsBySkill=filterData.effects.ToLookup(effect=>effect.skillId,StringComparer.Ordinal);
            var filterEffects=filterData.skills.ToLookup(skill=>skill.heroId,StringComparer.Ordinal);
            var names = source.messages.ToDictionary(row => row.key, row => row.zhCn);
            var hudText = Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string, string>>(
                File.ReadAllText("Assets/Game/Modules/BattleScene/Res/Configs/BattleEffectWords.zh-Hans.json"));
            var inspection = new BattleInspectionContent(source, hudText);
            var imprints = JsonUtility.FromJson<ImprintTable>(File.ReadAllText(Home + "Configs/hero-catalog-imprints.json")).heroes.ToDictionary(row => row.id);
            const string statusPath = "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses/";
            var statusIcons = RosterStatusIcons();
            var statusArt = JsonUtility.FromJson<StatusArtworkTable>(File.ReadAllText(statusPath + "source.json")).statuses.ToDictionary(row => row.kind);
            catalog.specialties = source.specialties ?? Array.Empty<BattleCatalogData.SpecialtyRow>();
            catalog.heroes = source.heroes.OrderBy(hero => hero.id, StringComparer.Ordinal).Select(hero =>
            {
                string role = hero.heroClass == "soul_weaver" ? "manauser" : hero.heroClass == "thief" ? "assassin" : hero.heroClass;
                return new HomeHeroArt.Hero
                {
                    id = hero.id,
                    name = names[hero.nameKey],
                    heroClass = hero.heroClass,
                    filterEffects = HeroEffectKeys(filterEffects[hero.id], effectsBySkill),
                    elementId = hero.element,
                    zodiac = hero.zodiac,
                    zodiacIcon = HeroZodiacArt(hero.zodiac),
                    growth = growth[hero.growthPresetId],
                    awakeningSteps = source.awakeningSteps.Where(step => step.heroId == hero.id).OrderBy(step => step.rank).ToArray(),
                    imprintFamily = ImprintFamily(hero),
                    imprint = imprints[hero.id],
                    imprintFormation = InventoryArt("Catalog/hero_dedi_p_" + imprints[hero.id].direction),
                    skills = source.skills.Where(skill => skill.heroId == hero.id && !skill.hidden).OrderBy(skill => skill.slot)
                        .Select(BuildSkill).ToArray(),
                    element = HudSprite("cm_icon_prom" + hero.element),
                    cardElement = HeroCardElementArt(hero.element),
                    role = HudSprite("cm_icon_role_" + role)
                };
            }).ToArray();

            HomeHeroArt.Skill BuildSkill(BattleCatalogData.SkillRow skill)
            {
                string upgrades = inspection.SkillEnhancements(skill);
                string Cooldown(int stage)
                {
                    int turns = inspection.SkillCooldownAtAwakening(skill, stage);
                    return turns > 0 ? string.Format(names["battle.inspect.cooldown"], turns) : null;
                }

                HomeHeroArt.RelatedEffect[] Related(int stage) =>
                    inspection.SkillAuxiliaryEffectsAtAwakening(skill, stage).Select(effect =>
                    {
                        StatusArtwork metadata = null;
                        if (effect.Status.HasValue) statusArt.TryGetValue(effect.Status.Value.ToString(), out metadata);
                        return new HomeHeroArt.RelatedEffect
                        {
                            name = effect.Title, description = effect.Description, isStatus = effect.Status.HasValue,
                            icon = metadata == null ? null : statusIcons["status_" + metadata.kind],
                            debuff = metadata?.group == "Debuff"
                        };
                    }).ToArray();

                var result = new HomeHeroArt.Skill
                {
                    id = skill.id, name = names[skill.nameKey], description = inspection.SkillDescription(skill),
                    soul = skill.soulGain > 0 ? string.Format(names["battle.inspect.soul_gain"], skill.soulGain) : null,
                    cooldown = Cooldown(3),
                    burnTitle = skill.soulBurnCost > 0 ? names["battle.inspect.burn_header"] : null,
                    burnCost = skill.soulBurnCost > 0 ? string.Format(names["battle.inspect.soul_burn"], skill.soulBurnCost) : null,
                    burnDescription = inspection.SkillBurnDescription(skill),
                    upgrades = string.IsNullOrEmpty(upgrades) ? null : "<color=#ff7800>" + names["battle.inspect.enhancement_header"] + "</color>\n" + upgrades,
                    effects = Related(3)
                };
                string original = inspection.SkillDescriptionAtAwakening(skill, 0);
                string cooldown = Cooldown(0);
                if (original != result.description || cooldown != result.cooldown ||
                    !inspection.SkillAuxiliaryEffectsAtAwakening(skill, 0).SequenceEqual(inspection.SkillAuxiliaryEffects(skill)))
                {
                    result.unawakenedDescription = original;
                    result.unawakenedCooldown = cooldown;
                    result.unawakenedEffects = Related(0);
                }
                return result;
            }
        }
    }
}
