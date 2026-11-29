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
            DrawNativeTopBarIcons(Area(bag, "Bag top bar icons", 0, 0, 1, 1), dimmed: true);
            Picture(bag, "Bag help glyph", Art("cm_hud_top_btn_help"), .112f, .013f, .043f, .067f, true);
            var heading = Area(root, "Inventory header", 0, 0, 1, 1);
            var top = Area(heading, "Title bar", 0, 0, 1, .092f);
            Paint(Area(top, "Header rule", 0, .985f, 1, .015f), null, new Color32(255, 255, 255, 34));
            var back = SharedHeaderBack(top);
            var title = Text(top, "Title", InventoryPrefix + "bag", 36, .048f, .035f, .28f, .84f);
            title.rectTransform.anchorMin = new Vector2(0, title.rectTransform.anchorMin.y);
            title.rectTransform.offsetMin = new Vector2(61f * HomeDesignScale, 0f);
            title.fontStyle = FontStyles.Bold;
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
            BuildEquipmentEnhancement();
            var enhancement = (GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(EquipmentEnhancementPath), root);
            Place((RectTransform)enhancement.transform, 0, 0, 1, 1);
            enhancement.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(enhancement.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(enhancement);
            bindings.Add(("gearEnhancement", enhancement.GetComponent<BindingMap>()));
            ApplyHeroRosterPresentation(bindings);
            Bind(root, bindings.ToArray());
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

        private static void BuildHomeHeroArt()
        {
            const string battleCatalog = "Assets/Game/Modules/BattleScene/Configs/battle-catalog.json";
            var source = JsonUtility.FromJson<BattleCatalogData>(File.ReadAllText(battleCatalog));
            var baseModels=ReadRosterBaseModels();
            var growth = source.growthPresets.ToDictionary(preset => preset.id, StringComparer.Ordinal);
            var names = source.messages.ToDictionary(row => row.key, row => row.zhCn);
            var inspection = new BattleInspectionContent(source);
            var imprints = JsonUtility.FromJson<ImprintTable>(File.ReadAllText(Home + "Configs/hero-catalog-imprints.json")).heroes.ToDictionary(row => row.id);
            const string statusPath = "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Statuses/";
            var statusArt = JsonUtility.FromJson<StatusArtworkTable>(File.ReadAllText(statusPath + "source.json")).statuses.ToDictionary(row => row.kind);
            var catalog = AssetDatabase.LoadAssetAtPath<HomeHeroArt>(HomeHeroArtPath);
            if (!catalog)
            {
                catalog = ScriptableObject.CreateInstance<HomeHeroArt>();
                AssetDatabase.CreateAsset(catalog, HomeHeroArtPath);
            }
            catalog.star = DraftSprite("TeamBadges/cm_icon_star");
            catalog.heroes = source.heroes.OrderBy(hero => hero.id, StringComparer.Ordinal).Select(hero =>
            {
                string role = hero.heroClass == "soul_weaver" ? "manauser" : hero.heroClass == "thief" ? "assassin" : hero.heroClass;
                string portrait = "Assets/Game/Modules/CharacterPresentation/Res/Characters/" + hero.id + "/";
                string model=baseModels[hero.id];
                return new HomeHeroArt.Hero
                {
                    id = hero.id,
                    name = names[hero.nameKey],
                    heroClass = hero.heroClass,
                    elementId = hero.element,
                    zodiac = hero.zodiac,
                    zodiacIcon = HeroZodiacArt(hero.zodiac),
                    growth = growth[hero.growthPresetId],
                    imprint = imprints[hero.id],
                    imprintFormation = InventoryArt("Catalog/hero_dedi_p_" + imprints[hero.id].direction),
                    skills = source.skills.Where(skill => skill.heroId == hero.id).OrderBy(skill => skill.slot)
                        .Select(BuildSkill).ToArray(),
                    modelSkeleton = Load<TextAsset>(portrait + "Animations/model/" + model + ".spine.json"),
                    modelAtlas = Load<TextAsset>(portrait + "Atlas/model/" + model + ".atlas.txt"),
                    modelPage = Load<Texture2D>(portrait + "Textures/model/" + model + ".png"),
                    skeleton = Load<TextAsset>(portrait + "Animations/portrait/" + hero.id + ".spine.json"),
                    atlas = Load<TextAsset>(portrait + "Atlas/portrait/" + hero.id + ".atlas.txt"),
                    page = Load<Texture2D>(portrait + "Textures/portrait/" + hero.id + ".png"),
                    portrait = HudSprite("Faces/" + hero.id + "_s"),
                    cardPortrait = AssetDatabase.LoadAssetAtPath<Sprite>(Arena + "Res/Textures/Draft/Heroes/" + hero.id + "_l.png"),
                    illustration = AssetDatabase.LoadAssetAtPath<Sprite>(Arena + "Res/Textures/Draft/Heroes/" + hero.id + "_fu.png")
                        ?? AssetDatabase.LoadAssetAtPath<Sprite>(Arena + "Res/Textures/Draft/Heroes/" + hero.id + "_l.png"),
                    element = HudSprite("cm_icon_prom" + hero.element),
                    cardElement = HeroCardElementArt(hero.element),
                    role = HudSprite("cm_icon_role_" + role)
                };
            }).ToArray();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();

            HomeHeroArt.Skill BuildSkill(BattleCatalogData.SkillRow skill)
            {
                string upgrades = inspection.SkillEnhancements(skill);
                return new HomeHeroArt.Skill
                {
                    name = names[skill.nameKey], description = inspection.SkillDescription(skill),
                    icon = Load<Sprite>(skill.iconAsset),
                    soul = skill.soulGain > 0 ? string.Format(names["battle.inspect.soul_gain"], skill.soulGain) : null,
                    cooldown = skill.cooldownTurns > 0 ? string.Format(names["battle.inspect.cooldown"], skill.cooldownTurns) : null,
                    burnTitle = skill.soulBurnCost > 0 ? names["battle.inspect.burn_header"] : null,
                    burnCost = skill.soulBurnCost > 0 ? string.Format(names["battle.inspect.soul_burn"], skill.soulBurnCost) : null,
                    burnDescription = inspection.SkillBurnDescription(skill),
                    upgrades = string.IsNullOrEmpty(upgrades) ? null : "<color=#ff7800>" + names["battle.inspect.enhancement_header"] + "</color>\n" + upgrades,
                    effects = inspection.SkillAuxiliaryEffects(skill).Select(effect =>
                    {
                        StatusArtwork metadata = null;
                        if (effect.Status.HasValue) statusArt.TryGetValue(effect.Status.Value.ToString(), out metadata);
                        return new HomeHeroArt.RelatedEffect
                        {
                            name = effect.Title, description = effect.Description, isStatus = effect.Status.HasValue,
                            icon = metadata == null ? null : Load<Sprite>(statusPath + metadata.asset),
                            debuff = metadata?.group == "Debuff"
                        };
                    }).ToArray()
                };
            }
        }
    }
}
