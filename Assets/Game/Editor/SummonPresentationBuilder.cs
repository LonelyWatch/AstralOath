using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using AstralOath.Client.Common;
using System;
using System.IO;
using System.Linq;
using AstralOath.Client.Summon;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    public static class SummonPresentationBuilder
    {
        public const string DirectoryPath = "Assets/Game/Modules/Summon/Res/Presentation/";
        public const string AssetPath = DirectoryPath + "SummonPresentation.asset";

        [Serializable] private sealed class Graph { public Group[] groups; public Skeleton[] skeletons; public Particle[] particles; public Sound[] audio; }
        [Serializable] private sealed class Group { public string id; public Part[] parts; }
        [Serializable] private sealed class Part
        {
            public string source, animation, format;
            public float x, y, delay, rotate, speed, scale;
            public bool loop;
        }
        [Serializable] private sealed class Skeleton { public string id, document, atlas; public Page[] pages; }
        [Serializable] private sealed class Particle { public string id, document; public Page[] pages; }
        [Serializable] private sealed class Page { public string name, asset; }
        [Serializable] private sealed class Sound { public string id, asset; }

        // A voice-only import must not reserialize existing geometry or change another cue.
        public static void AppendAcquisitionVoice()
        {
            AssetDatabase.ImportAsset(DirectoryPath + "Presentation.json", ImportAssetOptions.ForceSynchronousImport);
            var graph = JsonUtility.FromJson<Graph>(Read<TextAsset>("Presentation.json").text);
            var last = graph.audio.Last();
            if (!last.id.StartsWith("Voice_c", StringComparison.Ordinal) ||
                graph.audio.Count(row => row.id == last.id) != 1)
                throw new InvalidDataException("Expected a single new acquisition voice.");
            AssetDatabase.ImportAsset(DirectoryPath + last.asset, ImportAssetOptions.ForceSynchronousImport);
            var asset = Read<SummonPresentation>("SummonPresentation.asset");
            using var serialized = new SerializedObject(asset);
            var cues = serialized.FindProperty("cues");
            if (cues.arraySize != graph.audio.Length && cues.arraySize != graph.audio.Length - 1)
                throw new InvalidDataException("Expected one added cue or an identical rerun.");
            for (int index = 0; index < cues.arraySize; index++)
            {
                var cue = cues.GetArrayElementAtIndex(index);
                if (cue.FindPropertyRelative("id").stringValue != graph.audio[index].id ||
                    cue.FindPropertyRelative("clip").objectReferenceValue != Read<AudioClip>(graph.audio[index].asset))
                    throw new InvalidDataException("Previous cue changed: " + graph.audio[index].id);
            }
            if (cues.arraySize == graph.audio.Length) return;
            cues.arraySize++;
            var added = cues.GetArrayElementAtIndex(cues.arraySize - 1);
            added.FindPropertyRelative("id").stringValue = last.id;
            added.FindPropertyRelative("clip").objectReferenceValue = Read<AudioClip>(last.asset);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        // 从工程内的卡池、道具和通用弹窗绑定组合召唤所需素材。无参数，返回 void，缺少资源时停止生成。
        public static void BindGroupArt()
        {
            var asset = Read<SummonPresentation>("SummonPresentation.asset");
            // string path 为工程精灵路径，返回 Sprite，避免空引用进入发行版本。
            Sprite Load(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path) ?? throw new FileNotFoundException(path);
            asset.groupBeach = Load("Assets/Game/Modules/Summon/Res/Textures/Panels/GroupBeach.png");
            asset.groupCoin = Load("Assets/Game/Modules/Summon/Res/Textures/Panels/GroupCoin.png");
            asset.groupDivider = Load("Assets/Game/Modules/Summon/Res/Textures/Panels/GroupBar.png");
            asset.groupPowder = Load("Assets/Game/Modules/Mail/Res/Textures/Rewards/Powder.png");
            asset.groupAccessoryCharm = Load("Assets/Game/Modules/Home/Res/Textures/Inventory/EquipmentEnhancement/IconEqStoneAcce3.png");
            asset.groupEquipCharm = Load("Assets/Game/Modules/Home/Res/Textures/Inventory/EquipmentEnhancement/IconEqStoneEquip3.png");
            asset.groupGold = Load("Assets/Game/Common/Res/Textures/ItemIcon/Gold.png");
            asset.groupLeaf = Load("Assets/Game/Common/Res/Textures/ItemIcon/TokenLight.png");
            asset.groupRule = Load("Assets/Game/Modules/Summon/Res/Textures/Panels/Bar23.png");
            asset.groupPopup = Load("Assets/Game/Common/Res/Textures/FeatureNotice/RenewPopupBg2.png");
            asset.groupFrame = Load("Assets/Game/Modules/Summon/Res/Textures/RenewPopupBgAlpha.png");
            const string greenButton = "Assets/Game/Common/Res/Prefab/Styles/Green/ConfirmButton.prefab";
            asset.groupConfirm = AssetDatabase.LoadAssetAtPath<GameObject>(greenButton)?.GetComponent<BindingMap>()
                ?? throw new FileNotFoundException(greenButton);
            asset.groupGreen = Load("Assets/Game/Modules/Summon/Res/Textures/Controls/BtnGreen.png");
            asset.groupBlue = Load("Assets/Game/Modules/Summon/Res/Textures/Controls/BtnBlue.png");
            asset.groupBrown = Load("Assets/Game/Modules/Summon/Res/Textures/Controls/BtnGold.png");
            asset.groupBlack = Load("Assets/Game/Modules/Summon/Res/Textures/Controls/BtnSmallBlackLinear.png");
            asset.groupWhite = Load("Assets/Game/Modules/Summon/Res/Textures/Controls/BtnWhite.png");
            asset.groupBalloon = Load("Assets/Game/Modules/Summon/Res/Textures/Panels/CmBallonsm.png");
            asset.groupArrow = Load("Assets/Game/Modules/Summon/Res/Textures/Panels/CmIconEtcarrow2.png");
            asset.groupStar = Load("Assets/Game/Modules/Summon/Res/Textures/Panels/CmIconStarBig.png");
            asset.groupLight = Load("Assets/Game/Modules/Summon/Res/Textures/Panels/GrowWhite.png");
            asset.groupSelect = Load("Assets/Game/Modules/Summon/Res/Textures/Panels/GachaWishBox1.png");
            asset.groupLock = Load("Assets/Game/Modules/Arena/Res/Textures/LobbyIcons/CmIconEtclock.png");
            asset.groupZoom = Load("Assets/Game/Modules/Summon/Res/Textures/Panels/MoonZoom.png");
            asset.groupRibbon = Load("Assets/Game/Modules/Summon/Res/Textures/Panels/GachaWishBar.png");
            asset.groupShadow = Load("Assets/Game/Modules/Summon/Res/Textures/GachaTitleBg.png");
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        // 无参数，返回 void。单独更新自动传送所需的银光传承石、下级花和中级花，复用背包及通用道具图标。
        public static void BindConversionArt()
        {
            const string growth = "Assets/Game/Modules/Home/Res/Textures/Inventory/Growth/";
            var asset = Read<SummonPresentation>("SummonPresentation.asset");
            asset.conversionSilver = AssetDatabase.LoadAssetAtPath<Sprite>(growth + "TokenHero1.png");
            asset.conversionFlower1 = AssetDatabase.LoadAssetAtPath<Sprite>(growth + "MaElemental1.png");
            asset.conversionFlower2 = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/ItemIcon/MaElemental2.png");
            if (!asset.conversionSilver || !asset.conversionFlower1 || !asset.conversionFlower2)
                throw new FileNotFoundException("Missing summon transfer item icons.");
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        // 给通用自选与组合选择绑定同一组界面资源。无参数，返回 void，仅写入召唤展示资源。
        public static void BindSelectionArt()
        {
            const string panels = "Assets/Game/Modules/Summon/Res/Textures/Panels/";
            var asset = Read<SummonPresentation>("SummonPresentation.asset");
            asset.selectionSkill = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/HeroSkillButton.prefab")
                .GetComponent<BindingMap>();
            asset.selectionFrame = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/Popup/Select.png");
            asset.selectionRibbon = AssetDatabase.LoadAssetAtPath<Sprite>(panels+"GachaTitleFlag.png");
            asset.pairSlot = AssetDatabase.LoadAssetAtPath<Sprite>(panels+"PairSlot.png");
            asset.pairBackdrop = AssetDatabase.LoadAssetAtPath<Sprite>(panels+"ChoiceBackdrop.png");
            asset.pairVignette = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Arena/Res/Textures/LobbyControls/Vignetting.png");
            asset.limitedBadge = AssetDatabase.LoadAssetAtPath<Sprite>(panels+"LimitedBadge.png");
            asset.contentTag = AssetDatabase.LoadAssetAtPath<Sprite>(panels+"ContentTag.png");
            asset.expeditionTag = AssetDatabase.LoadAssetAtPath<Sprite>(panels+"ExpeditionTag.png");
            // 目前仅能从组合预览截图核实露娜的远征推荐标记。此名单不参与卡池投放或筛选。
            asset.expeditionHeroes = new[] { "c1066" };
            asset.selectionSss = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Inventory/Growth/HeroDediASss.png");
            if (!asset.selectionSkill || !asset.selectionFrame || !asset.selectionRibbon ||
                !asset.pairSlot || !asset.pairBackdrop || !asset.pairVignette || !asset.limitedBadge ||
                !asset.contentTag || !asset.expeditionTag || !asset.selectionSss)
                throw new FileNotFoundException("Missing summon selection art.");
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        // 复用工程中的光斑、星芒和加色材质，支持单独刷新结果卡引用。无参数，返回 void，保存召唤演出资源。
        public static void BindResultLights()
        {
            var asset = Read<SummonPresentation>("SummonPresentation.asset");
            asset.resultOrb = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/Game/Modules/CharacterPresentation/Res/Characters/C1062/Textures/Particle/Orb02.png");
            asset.resultStar = Read<Texture2D>("SummonZodiacStar1.png");
            asset.resultAdditive = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Common/Res/Materials/SourceAdditive.mat");
            if (!asset.resultOrb || !asset.resultAdditive)
                throw new FileNotFoundException("Missing summon result light assets.");
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        // 从召唤资源清单生成全部演出阶段，并绑定结果卡光效。无参数，返回 void，保存演出资源。
        [MenuItem("Tools/召唤/生成原版召唤演出")]
        public static void Generate()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Graph graph = JsonUtility.FromJson<Graph>(Read<TextAsset>("presentation.json").text);
            var skeletons = graph.skeletons.ToDictionary(item => item.id, StringComparer.Ordinal);
            var particles = graph.particles.ToDictionary(item => item.id, StringComparer.Ordinal);
            var phases = graph.groups.Select(group => new SummonPresentation.Phase
            {
                id = group.id,
                parts = group.parts.Select(part =>
                {
                    if (part.format == "particle")
                    {
                        Particle particle = particles[part.source];
                        return new SummonPresentation.Layer
                        {
                            particle = Read<TextAsset>(particle.document),
                            pageNames = particle.pages.Select(page => SourceAssetKey.Resolve(page.name)).ToArray(),
                            pages = particle.pages.Select(page => Read<Texture2D>(page.asset)).ToArray(),
                            x = part.x, y = part.y, delay = part.delay, rotate = part.rotate, speed = part.speed,
                            scale = part.scale, loop = part.loop
                        };
                    }
                    Skeleton skeleton = skeletons[part.source];
                    return new SummonPresentation.Layer
                    {
                        animation = part.animation, skeleton = Read<TextAsset>(skeleton.document),
                        atlas = Read<TextAsset>(skeleton.atlas),
                        pageNames = skeleton.pages.Select(page => SourceAssetKey.Resolve(page.name)).ToArray(),
                        pages = skeleton.pages.Select(page => Read<Texture2D>(page.asset)).ToArray(),
                        x = part.x, y = part.y, delay = part.delay, rotate = part.rotate, speed = part.speed,
                        scale = part.scale, loop = part.loop
                    };
                }).ToArray()
            }).ToArray();
            var cues = graph.audio.Select(entry => new SummonPresentation.Cue
            {
                id = entry.id, clip = Read<AudioClip>(entry.asset)
            }).ToArray();
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/Game/Modules/Arena/Resources/AstralOathArenaDraftPortrait.shader");
            if (!shader) throw new FileNotFoundException("The original skeleton composite shader is missing.");
            var asset = AssetDatabase.LoadAssetAtPath<SummonPresentation>(AssetPath);
            if (!asset)
            {
                asset = ScriptableObject.CreateInstance<SummonPresentation>();
                AssetDatabase.CreateAsset(asset, AssetPath);
            }
            asset.Configure(phases, cues, shader);
            BindResultLights();
            BindGroupArt();
            BindConversionArt();
            BindSelectionArt();
            AssetDatabase.SaveAssets();
        }

        private static T Read<T>(string name) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(DirectoryPath + name);
            if (!asset) throw new FileNotFoundException("Missing original summon asset", DirectoryPath + name);
            return asset;
        }
    }
}
