using Directory = global::AstralOath.Editor.NameDirs;
using EditorSceneManager = global::AstralOath.Editor.NameScenes;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Object = UnityEngine.Object;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene.Editor
{
    public static partial class BattleSceneBuilder
    {
        private const string HudEffects = Module + "/Res/Effects/Hud/";

        private const string ArtifactCatalogPath = "Assets/Game/Modules/Home/Configs/artifact-catalog.json";

        /// <summary>无参数。为现有战斗场景单独补充神器名称表引用，保留 HUD 布局与所有原有资源。</summary>
        /// <returns>void，成功时保存场景，找不到配置或保存失败时抛出异常。</returns>
        public static void InstallArtifactCues()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var host = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleHudPreview>(true)).Single();
            var properties = new SerializedObject(host);
            properties.FindProperty("artifactCatalog").objectReferenceValue = Asset<TextAsset>(ArtifactCatalogPath);
            if (properties.ApplyModifiedPropertiesWithoutUndo() && !EditorSceneManager.SaveScene(scene))
                throw new IOException("Unable to save " + ScenePath);
            Debug.Log("ASTRAL_BATTLE_ARTIFACT_CUES_READY");
        }

        // Run in an isolated editor project to preserve existing layout and prefab references.
        public static void InstallHudEffects()
        {
            ImportHudEffectTextures();
            ImportSprites(HudTextures + "Faces");
            string path = Prefabs + "BattleHud.prefab";
            var prefab = PrefabUtility.LoadPrefabContents(path);
            try
            {
                ConfigureHudButtons(prefab.GetComponent<BindingMap>());
                if (!PrefabUtility.SaveAsPrefabAsset(prefab, path))
                    throw new IOException("Unable to save " + path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefab);
            }

            var scene = EditorSceneManager.OpenScene(ScenePath);
            var hud = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BindingMap>(true))
                .Single(map => map.gameObject.name == global::AstralOath.Client.Core.NodeLabel.Format("BattleHud"));
            ConfigureHudScene(hud);
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException("Unable to save " + ScenePath);
            AssetDatabase.SaveAssets();
            InstallRosterAssets();
            ValidateHud();
            Debug.Log("ASTRAL_BATTLE_HUD_EFFECTS_READY");
        }

        [MenuItem("Tools/战斗场景/更新角色资源引用")]
        public static void InstallHeroRoster()
        {
            InstallRosterAssets();
            Debug.Log("ASTRAL_BATTLE_ROSTER_READY");
        }

        private static void ConfigureHudButtons(BindingMap map)
        {
            var active = map.Require<Image>("activePortrait").transform.parent;
            var readiness = map.Require<Image>("orderHourglass").transform.parent;
            if (active.GetSiblingIndex() > readiness.GetSiblingIndex())
                active.SetSiblingIndex(readiness.GetSiblingIndex());
            foreach (string key in new[] { "pause", "soulBurn", "skill1", "skill2", "skill3" })
            {
                var button = map.Require<GameButton>(key);
                button.targetGraphic.raycastTarget = true;
                button.interactable = true;
            }

            var burn = map.Require<GameButton>("soulBurn");
            burn.transition = Selectable.Transition.SpriteSwap;
            var sprites = burn.spriteState;
            sprites.pressedSprite = Asset<Sprite>(HudTextures + "game_hud_btn_burn_p.png");
            burn.spriteState = sprites;
            ConfigureSkillSelectionArtwork(map);
            ConfigurePreviewEntry(map);
        }

        private static void ConfigurePreviewEntry(BindingMap map)
        {
            const string key = "startPreview";
            var serialized = new SerializedObject(map);
            var entries = serialized.FindProperty("entries");
            for (int i = 0; i < entries.arraySize; i++)
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == key)
                    return;

            var background = Picture((RectTransform)map.transform, "Start Preview", "_btn_small_black",
                1190f, 621f, 148f, 48f);
            background.type = Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = 1f / PixelScale;
            background.raycastTarget = true;
            var button = background.gameObject.AddComponent<GameButton>();
            button.targetGraphic = background;

            var label = Text(background.rectTransform, "Caption", "开始试玩", 0f, 0f, 142f, 40f, 21f,
                fontOverride: Asset<global::TMPro.TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset"));
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            label.rectTransform.anchoredPosition = Vector2.zero;
            background.gameObject.SetActive(false);

            var entry = entries.GetArrayElementAtIndex(entries.arraySize++);
            entry.FindPropertyRelative("key").stringValue = key;
            entry.FindPropertyRelative("component").objectReferenceValue = button;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureSkillSelectionArtwork(BindingMap map)
        {
            var serialized = new SerializedObject(map);
            var entries = serialized.FindProperty("entries");
            for (int slot = 1; slot <= 3; slot++)
            {
                string key = "skillSelected" + slot;
                SerializedProperty entry = null;
                for (int i = 0; i < entries.arraySize; i++)
                {
                    var candidate = entries.GetArrayElementAtIndex(i);
                    if (candidate.FindPropertyRelative("key").stringValue == key)
                    {
                        entry = candidate;
                        break;
                    }
                }

                var artwork = entry?.FindPropertyRelative("component").objectReferenceValue as Image;
                if (!artwork)
                {
                    var icon = (RectTransform)map.Require<GameButton>("skill" + slot).transform;
                    // hud_skill.csb draws the 114×120 selected layer 3 px left and 4 px above the icon.
                    Vector2 center = icon.anchoredPosition / PixelScale + new Vector2(-3f, 4f);
                    artwork = Picture((RectTransform)icon.parent, $"Skill {slot} Selected", "cm_select_skill",
                        center.x, center.y, 114f, 120f);
                    if (entry == null)
                    {
                        int index = entries.arraySize++;
                        entry = entries.GetArrayElementAtIndex(index);
                    }
                    entry.FindPropertyRelative("key").stringValue = key;
                    entry.FindPropertyRelative("component").objectReferenceValue = artwork;
                }
                artwork.gameObject.SetActive(false);
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureHudScene(BindingMap hud, bool rosterOnly = false)
        {
            if (!rosterOnly) BattleTurnHudAssets.Import();
            var canvas = hud.GetComponentInParent<Canvas>();
            if (!canvas.GetComponent<GraphicRaycaster>())
                canvas.gameObject.AddComponent<GraphicRaycaster>();
            if (!canvas.TryGetComponent(out BattleHudPreview preview))
                preview = canvas.gameObject.AddComponent<BattleHudPreview>();

            var properties = new SerializedObject(preview);
            SetObject("rosterIndex", Asset<TextAsset>(global::AstralOath.Editor.BattleRosterCollect.IndexPath));
            SetObject("battleCatalog", Asset<TextAsset>(Module + "/Configs/battle-catalog.json"));
            SetObject("artifactCatalog", Asset<TextAsset>(ArtifactCatalogPath));
            var audio = Asset<TextAsset>("Assets/Game/Modules/CharacterLab/Configs/catalog.json");
            SetObject("audioCatalog", audio);
            SetObject("impactBank", null);
            var paths = BattleSkillPresentationAssets.AddressMap();
            SetArray("audioBanks", JObject.Parse(audio.text)["sharedBanks"].Values<string>()
                .Select(address => BattleSkillPresentationAssets.Load<TextAsset>(address, paths)).ToArray());
            SetObject("skillTimelineOverrides", Asset<TextAsset>(SkillTimelineOverrides.AssetPath));
            properties.FindProperty("heroModels").arraySize = 0;
            SetArray("battleGraphs", Array.Empty<Object>());
            properties.FindProperty("skillAssets").arraySize = 0;
            SetArray("battleSprites", Array.Empty<Object>());
            if (rosterOnly) { properties.ApplyModifiedPropertiesWithoutUndo(); return; }

            // New layouts get generic ID-only actors. Existing authored instances and their
            // transforms/formation parameters are retained; source handles are installed at runtime.
            var units = canvas.gameObject.scene.GetRootGameObjects().Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
            foreach (var team in new[] { ("Allies", false, BattleHudPreview.DefaultAllyHeroIds), ("Enemies", true, BattleHudPreview.DefaultEnemyHeroIds) })
                for (int slotIndex = 0; slotIndex < Slots.Length; slotIndex++)
                {
                    var slot = units.Find(global::AstralOath.Client.Core.NodeLabel.Path(team.Item1)).GetChild(slotIndex);
                    if (slot.GetComponentInChildren<BattlePreviewActor>(true)) continue;
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(GetBattleActorPrefab(), slot);
                    instance.transform.localScale = Vector3.one * Slots[slotIndex].Scale;
                    var options = new SerializedObject(instance.GetComponent<BattlePreviewActor>());
                    options.FindProperty("heroId").stringValue = team.Item3[slotIndex];
                    options.FindProperty("faceLeft").boolValue = team.Item2;
                    options.FindProperty("drawOrder").intValue = ActorDrawOrder(Slots[slotIndex].Y);
                    options.ApplyModifiedPropertiesWithoutUndo();
                }

            SetObject("hud", hud);
            SetObject("inspectionPrefab", Asset<GameObject>("Assets/Game/Common/Res/Prefab/InfoPanel.prefab"));
            SetObject("confirmPrefab", Asset<GameObject>("Assets/Game/Common/Res/Prefab/ConfirmButton.prefab"));
            SetObject("battleDamageFont", BuildDamageDigits());
            SetObject("stageBackground", canvas.gameObject.scene.GetRootGameObjects()
                .Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Forest2Stage") || root.name == global::AstralOath.Client.Core.NodeLabel.Format("Forest3Stage")));
            SetObject("burnPressed", Asset<Sprite>(HudTextures + "game_hud_btn_burn_p.png"));
            SetObject("cancelNormal", Asset<Sprite>(HudEffects + "game_hud_btn_burnc_d.png"));
            SetObject("cancelPressed", Asset<Sprite>(HudEffects + "game_hud_btn_burnc_p.png"));
            SetSpine("burnButton", "soul_burn_bt");
            SetSpine("skillSelection", "hud_icon_select");
            SetSpine("burnIntro", "hud_icon_burneff");
            SetSpine("soulUse", "ui_soul_burn_use");
            SetSpine("soulDisplay", "soul_01");
            SetSpine("soulConsume", "soul_grow");
            SetSpine("soulGain.drop", "soul_drop");
            SetSpine("soulGain.arrival", "soul_hit");
            SetObject("soulGain.dropParticles", Asset<TextAsset>(HudEffects + "Particles/soul_dorp_pati.particle.json"));
            SetObject("soulGain.arrivalParticles", Asset<TextAsset>(HudEffects + "Particles/soul_hit_pati.particle.json"));
            const string sharedDustAtlas = "Assets/Game/Modules/CharacterPresentation/Res/Characters/c1003/";
            var dust = properties.FindProperty("readyDust");
            dust.FindPropertyRelative("skeleton").objectReferenceValue = Asset<TextAsset>(
                "Assets/Game/Modules/BattleScene/Res/Effects/TurnEntry/dust.spine.json");
            dust.FindPropertyRelative("atlas").objectReferenceValue = Asset<TextAsset>(
                sharedDustAtlas + "Atlas/effect/effect.atlas.txt");
            dust.FindPropertyRelative("page").objectReferenceValue = Asset<Texture2D>(
                sharedDustAtlas + "Textures/effect/effect.png");
            SetArray("particles", Directory.GetFiles(HudEffects + "Particles", "*.particle.json")
                .OrderBy(path => path, System.StringComparer.Ordinal)
                .Select(path => Asset<TextAsset>(path.Replace('\\', '/'))).ToArray());
            SetArray("particleTextures", Directory.GetFiles(HudEffects + "Particles", "*.png")
                .OrderBy(path => path, System.StringComparer.Ordinal)
                .Select(path => Asset<Texture2D>(path.Replace('\\', '/'))).ToArray());
            properties.ApplyModifiedPropertiesWithoutUndo();

            var scene = canvas.gameObject.scene;
            var input = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<EventSystem>(true)).SingleOrDefault();
            if (!input)
            {
                var owner = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Event System"));
                owner.SetActive(false);
                input = owner.AddComponent<EventSystem>();
                owner.AddComponent<StandaloneInputModule>();
                input.enabled = false;
                owner.SetActive(true);
            }
            input.enabled = false;

            void SetObject(string field, Object value) => properties.FindProperty(field).objectReferenceValue = value;

            void SetSpine(string field, string name)
            {
                var property = properties.FindProperty(field);
                property.FindPropertyRelative("skeleton").objectReferenceValue = Asset<TextAsset>(HudEffects + name + ".spine.json");
                property.FindPropertyRelative("atlas").objectReferenceValue = Asset<TextAsset>(HudEffects + name + ".atlas.txt");
                property.FindPropertyRelative("page").objectReferenceValue = Asset<Texture2D>(HudEffects + name + ".png");
            }

            void SetArray(string field, Object[] assets)
            {
                var property = properties.FindProperty(field);
                property.arraySize = assets.Length;
                for (int i = 0; i < assets.Length; i++)
                    property.GetArrayElementAtIndex(i).objectReferenceValue = assets[i];
            }
        }

        private static void ConfigureAuthoredTeams(BindingMap hud, SerializedObject properties, GameObject prefab,
            IReadOnlyDictionary<string, SerializedProperty> models)
        {
            var allies = properties.FindProperty("allyHeroIds");
            var enemies = properties.FindProperty("enemyHeroIds");
            var oldDefaults = new[] { "c1001", "c1062", "c1005", "c1001" };
            if (enemies.arraySize == 0 && allies.arraySize == oldDefaults.Length &&
                Enumerable.Range(0, oldDefaults.Length).All(i => allies.GetArrayElementAtIndex(i).stringValue == oldDefaults[i]))
                allies.arraySize = 0;

            var units = hud.gameObject.scene.GetRootGameObjects().Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
            ConfigureTeam("Allies", allies, BattleHudPreview.DefaultAllyHeroIds, false);
            ConfigureTeam("Enemies", enemies, BattleHudPreview.DefaultEnemyHeroIds, true);
            allies.arraySize = 0;
            enemies.arraySize = 0;

            void ConfigureTeam(string name, SerializedProperty overrides, IReadOnlyList<string> defaults, bool enemy)
            {
                for (int i = 0; i < Slots.Length; i++)
                {
                    var slot = units.Find(global::AstralOath.Client.Core.NodeLabel.Path(name)).GetChild(i);
                    var currentActor = slot.GetComponentInChildren<BattlePreviewActor>(true);
                    var currentId = currentActor
                        ? new SerializedObject(currentActor).FindProperty("heroId").stringValue
                        : null;
                    string requested = i < overrides.arraySize ? overrides.GetArrayElementAtIndex(i).stringValue : null;
                    string id = !string.IsNullOrEmpty(requested) ? requested :
                        string.IsNullOrEmpty(currentId) ? defaults[i] : currentId;
                    if (!models.TryGetValue(id, out var model))
                        throw new InvalidOperationException("Unknown battle hero ID: " + id);
                    PlaceHero(slot, prefab, id, model.FindPropertyRelative("label").stringValue, model, enemy, i);
                }
            }
        }

        private static void ImportHudEffectTextures()
        {
            foreach (string path in Directory.GetFiles(HudEffects, "*.png", SearchOption.AllDirectories))
            {
                var importer = (TextureImporter)global::AstralOath.Editor.NameImporter.GetAtPath(path.Replace('\\', '/'));
                bool isButtonSprite = Path.GetFileName(global::AstralOath.Editor.AssetNamePaths.OriginalNative(path)).StartsWith("game_hud_btn_burnc_", System.StringComparison.Ordinal);
                if (importer.userData == "AstralOath.ImportOverride")
                    continue;
                importer.userData = "AstralOath.ImportOverride";
                importer.textureType = isButtonSprite ? TextureImporterType.Sprite : TextureImporterType.Default;
                if (isButtonSprite)
                    importer.spriteImportMode = SpriteImportMode.Single;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.alphaIsTransparency = isButtonSprite;
                importer.isReadable = false;
                importer.mipmapEnabled = false;
                importer.sRGBTexture = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                foreach (string platform in new[] { "Standalone", "Android" })
                {
                    var settings = importer.GetPlatformTextureSettings(platform);
                    settings.overridden = true;
                    settings.format = TextureImporterFormat.RGBA32;
                    settings.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SetPlatformTextureSettings(settings);
                }
                importer.SaveAndReimport();
            }
        }
    }
}
