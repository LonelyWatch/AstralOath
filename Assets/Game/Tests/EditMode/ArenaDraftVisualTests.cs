using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using File = global::AstralOath.Editor.NameFiles;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class ArenaDraftVisualTests
    {
        private const string Path = "Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab";

        [Test]
        public void ThreeRostersUseOneNestedHeroRosterCard()
        {
            const string cardPath="Assets/Game/Common/Res/Prefab/HeroRosterCard.prefab";
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(cardPath);
            Assert.That(source,Is.Not.Null);
            foreach(var path in new[]{Path,"Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",
                "Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab",
                "Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab"})
            {
                var page=AssetDatabase.LoadAssetAtPath<GameObject>(path);
                // 备战页面通过 TeamFormation 间接引用，校验最终来源和真正用于克隆的模板。
                var rows=page.GetComponentsInChildren<BindingMap>(true)
                    .Where(m=>PrefabUtility.GetCorrespondingObjectFromOriginalSource(m.gameObject)==source).ToArray();
                Assert.That(rows.Length,Is.EqualTo(1),path);
                var nested=rows.Single();
                Assert.That(nested.gameObject.activeSelf,Is.False,path);
                var formation=page.GetComponentInChildren<FormationLayout>(true);
                if(formation)
                    Assert.That(formation.GetComponent<BindingMap>().Require<GameObject>("row"),Is.EqualTo(nested.gameObject),path);
                if(path.EndsWith("ArenaTower.prefab"))
                    Assert.That(page.GetComponent<BindingMap>().Require<GameObject>("overlay").GetComponent<BindingMap>()
                        .Require<GameObject>("row"),Is.EqualTo(nested.gameObject),path);
                var shade=nested.Require<GameButton>("button").targetGraphic.GetComponent<Shadow>();
                Assert.That(shade.effectDistance.y,Is.LessThan(0),path);
                Assert.That(shade.effectColor.a,Is.InRange(.2f,.6f),path);
            }
        }

        [TestCase("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset", "Heroes", "Id", "FilterEffects")]
        [TestCase("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset", "heroes", "id", "filterEffects")]
        public void GeneratedRostersIncludeConditionalAndDirectRevivers(string asset, string rows, string idField, string effectsField)
        {
            var source = JObject.Parse(File.ReadAllText("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json"));
            var owners = source["skills"].ToDictionary(skill => (string)skill["id"], skill => (string)skill["heroId"]);
            var roster = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(asset)).FindProperty(rows);
            var indexed = Enumerable.Range(0, roster.arraySize).Select(roster.GetArrayElementAtIndex)
                .Where(hero =>
                {
                    var keys = hero.FindPropertyRelative(effectsField);
                    return Enumerable.Range(0, keys.arraySize).Any(i => keys.GetArrayElementAtIndex(i).stringValue == "effect_revive");
                })
                .Select(hero => hero.FindPropertyRelative(idField).stringValue).ToArray();

            foreach (string operation in new[] { "revive", "revive_random_ally_on_kill" })
            {
                var expected = source["effects"].Where(effect => (string)effect["operation"] == operation)
                    .Select(effect => owners[(string)effect["skillId"]]).Distinct().ToArray();
                Assert.That(expected, Is.Not.Empty, operation);
                Assert.That(indexed, Is.SupersetOf(expected), asset + " " + operation);
            }
        }

        [TestCase("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset", "Heroes", "Id")]
        [TestCase("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset", "heroes", "id")]
        public void RosterArtworkCoversEveryBattleHero(string asset, string rows, string idField)
        {
            var source = JObject.Parse(File.ReadAllText("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json"));
            var expected = source["heroes"].Select(row => (string)row["id"]).ToArray();
            var heroes = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(asset)).FindProperty(rows);
            var index = CharacterArtIndex.Parse(File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Res/Ui/Index.json"));
            var ids = Enumerable.Range(0, heroes.arraySize).Select(i => heroes.GetArrayElementAtIndex(i)
                .FindPropertyRelative(idField).stringValue).ToArray();
            Assert.That(ids, Is.EquivalentTo(expected));
            foreach (string id in ids)
            {
                var entry = index.Get(id);
                foreach (string address in new[] { entry.cardAddress, entry.detailAddress, entry.wideAddress })
                {
                    string guid = address.Substring("character/ui/sprite/".Length);
                    var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(guid));
                    Assert.That(sprite, Is.Not.Null, id + "/" + address);
                }
                string folder = "Assets/Game/Modules/CharacterPresentation/Res/Characters/" + id.ToUpperInvariant() + "/Ui/";
                foreach (string use in new[] { "Model", "Portrait" })
                {
                    var data = AssetDatabase.LoadAssetAtPath<CharacterSkeletonArt>(folder + use + ".asset");
                    Assert.That(data, Is.Not.Null, id + "/" + use);
                    Assert.That(data.skeleton, Is.Not.Null, id + "/" + use);
                    if (id == "c1067" && use == "Model")
                        Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(AssetDatabase.GetAssetPath(data.skeleton)),
                            Does.EndWith("/model/tamarinne.spine.json"), "Inventory and draft must start in the ordinary form.");
                }
            }
        }

        [TestCase("c1054", "status_GreaterAttackUp", "status_CriticalChanceUp", "status_CriticalDamageUp", "status_DefenseUp", "status_ContinuousHealing", "status_EvasionUp", "status_Immunity")]
        [TestCase("c1053", "status_AttackDown", "status_DefenseDown", "status_Unhealable", "status_Silence", "effect_cleanse")]
        [TestCase("c1044", "effect_raise")]
        [TestCase("c1046", "effect_raise")]
        [TestCase("c1048", "effect_raise")]
        [TestCase("c1050", "effect_raise")]
        [TestCase("c1060", "effect_barrier", "effect_cleanse")]
        [TestCase("c1065", "effect_raise")]
        [TestCase("c1067", "status_Idol", "effect_reduce_cd")]
        [TestCase("c1069", "effect_raise")]
        [TestCase("c1073", "status_MagicBarrier", "effect_extend_cd")]
        [TestCase("c1074", "status_Perception", "effect_raise")]
        [TestCase("c1076", "status_PenetrationResistanceUp", "effect_cleanse", "effect_raise")]
        [TestCase("c1082", "effect_barrier")]
        [TestCase("c1085", "effect_raise")]
        [TestCase("c1083", "status_Frostbite", "status_Rupture", "effect_dispel")]
        public void GeneratedHeroEffectsIncludeActualSkillOutcomes(string id, params string[] keys)
        {
            var rows = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset")).FindProperty("Heroes");
            var row = Enumerable.Range(0, rows.arraySize).Select(i => rows.GetArrayElementAtIndex(i))
                .Single(hero => hero.FindPropertyRelative("Id").stringValue == id);
            var effects = row.FindPropertyRelative("FilterEffects");
            var actual = Enumerable.Range(0, effects.arraySize).Select(i => effects.GetArrayElementAtIndex(i).stringValue);
            Assert.That(actual, Is.SupersetOf(keys), id);
            if(id=="c1060")Assert.That(actual,Does.Not.Contain("status_Venom"),"Reacting to venom does not apply it.");
        }

        [TestCase("c3093", "effect_critical effect_counter status_Stun")]
        [TestCase("c3094", "status_Provoke effect_share effect_cleanse effect_barrier status_Immunity")]
        [TestCase("c3095", "status_AttackDown status_DefenseDown")]
        [TestCase("c2036", "status_Stun effect_share effect_raise effect_counter effect_cleanse status_DefenseUp status_CriticalResistanceUp effect_barrier")]
        [TestCase("c1096", "status_Unhealable status_Immortality status_Immunity effect_reduce_cd effect_dispel status_Curse effect_extra_turn")]
        [TestCase("c2046", "status_DefenseDown effect_no_counter effect_dispel status_Laceration effect_extra_turn effect_extend_cd effect_raise status_SkillNullifier status_Stealth")]
        [TestCase("c1091", "effect_cleanse effect_guard status_Invincible status_EffectResistanceUp effect_heal effect_raise")]
        [TestCase("c4065", "effect_hit effect_reduce effect_raise effect_reduce_cd status_Targeted status_Stealth effect_reduce_buff status_Stun status_SpeedDown")]
        [TestCase("c2043", "effect_dispel status_DefenseDown status_Silence effect_reduce effect_extra_turn")]
        [TestCase("c1100", "status_DefenseDown effect_injury status_MindsEye effect_dispel status_DefenseUp effect_raise")]
        [TestCase("c2042", "status_Provoke effect_reduce_soul effect_cleanse status_Rage status_Stun status_DefenseDown")]
        [TestCase("c2065", "status_Bleed status_DamageLimit effect_cleanse status_Stealth status_Lifesteal effect_raise status_Unbuffable status_Silence")]
        [TestCase("c4023", "status_DefenseDown status_CriticalChanceUp effect_raise status_AttackUp status_EffectivenessUp")]
        [TestCase("c2009", "status_Immunity effect_critical effect_guard effect_raise effect_hit effect_no_revive effect_heal")]
        [TestCase("c1102", "effect_barrier effect_heal effect_raise status_ReviveBuff")]
        [TestCase("c2062", "status_DefenseDown effect_dual_attack effect_no_revive effect_heal effect_cleanse status_Immortality status_AttackUp status_SpeedUp")]
        [TestCase("c5001", "effect_dispel effect_raise effect_barrier status_DefenseDown status_Immunity effect_dual_attack status_DefenseUp effect_heal")]
        [TestCase("c1105", "status_Unbuffable status_AttackUp status_DefenseDown effect_dispel status_Sleep effect_extra_turn")]
        [TestCase("c2039", "effect_dispel effect_barrier status_Immunity status_BloodAura effect_revive status_Immortality effect_heal")]
        [TestCase("c1090", "effect_cleanse effect_heal effect_barrier status_Immunity")]
        [TestCase("c1103", "status_Stealth effect_cleanse effect_ignore_damage_share status_EvasionUp status_Barrier effect_heal effect_raise")]
        [TestCase("c2074", "status_HitChanceDown effect_evasion status_AttackUp effect_raise effect_extra_turn")]
        [TestCase("c2024", "status_DefenseDown effect_hit effect_no_revive status_Immortality effect_dispel status_Unbuffable")]
        [TestCase("c2070", "status_SpeedUp effect_reduce_cd effect_barrier status_Immunity")]
        [TestCase("c1109", "effect_raise status_Stealth effect_reduce_cd effect_no_counter status_Barrier effect_extra_turn")]
        [TestCase("c1107", "effect_cleanse effect_heal status_AttackUp effect_barrier status_SpeedUp")]
        [TestCase("c3026", "status_AttackDown effect_heal effect_reduce_cd status_DefenseDown status_Immunity")]
        [TestCase("c5016", "status_Burn effect_evasion effect_cleanse status_AttackUp effect_raise")]
        [TestCase("c4073", "status_HitChanceDown effect_guard status_Sleep status_SpeedDown effect_raise status_Stun status_DefenseDown effect_reduce_cd")]
        [TestCase("c1101", "effect_raise effect_reduce_cd effect_heal status_CriticalResistanceUp status_Immunity effect_counter effect_extra_turn")]
        [TestCase("c1080", "status_HitChanceDown status_AttackUp effect_no_counter effect_ignore_damage_share effect_extra_turn")]
        [TestCase("c2012", "status_Provoke effect_heal effect_ignore_damage_share effect_no_revive")]
        [TestCase("c2013", "status_Provoke effect_evasion status_DefenseDown status_Stun")]
        [TestCase("c3014", "status_SpeedDown effect_evasion effect_reduce_cd status_SpeedUp status_Silence")]
        [TestCase("c3101", "status_Targeted status_HitChanceDown status_AttackDown status_SpeedUp status_EffectivenessUp")]
        [TestCase("c3102", "effect_dispel status_AttackUp effect_extra_turn status_HitChanceDown status_SkillNullifier")]
        [TestCase("c3103", "status_DefenseDown effect_hit effect_no_revive status_Torrent status_GreaterAttackUp status_HitChanceUp effect_extra_turn")]
        [TestCase("c3104", "status_Barrier effect_heal effect_cleanse status_Immunity")]
        [TestCase("c3105", "status_DefenseDown effect_raise effect_cleanse effect_heal status_AttackUp status_SpeedUp")]
        [TestCase("c1108", "status_DefenseDown effect_raise status_Immunity status_Counter effect_barrier effect_extra_turn")]
        [TestCase("c2082", "effect_ignore_damage_share effect_raise status_SpeedUp effect_extra_turn status_AttackUp effect_no_revive status_Stealth status_Barrier effect_reduce_cd")]
        [TestCase("c4044", "status_HitChanceDown effect_raise effect_guard effect_heal status_DefenseUp status_ContinuousHealing effect_cleanse")]
        [TestCase("c1110", "status_DefenseDown status_AttackUp status_CriticalDamageUp effect_raise effect_extend_cd effect_reduce effect_extra_turn")]
        [TestCase("c2072", "effect_heal status_AttackUp effect_extra_turn effect_reduce_buff effect_reduce")]
        [TestCase("c2018", "status_SpeedDown effect_heal status_Barrier effect_dispel status_AttackUp effect_raise")]
        [TestCase("c3053", "status_HitChanceDown effect_cleanse status_ContinuousHealing status_SpeedUp")]
        [TestCase("c4035", "effect_raise effect_heal status_DamageLimit effect_reduce effect_extra_turn")]
        [TestCase("c4025", "effect_injury effect_extend_cd effect_heal effect_raise effect_dispel effect_reduce_cd")]
        [TestCase("c2021", "status_DefenseDown effect_heal status_Invincible status_AttackUp effect_extra_turn")]
        [TestCase("c4001", "effect_dispel status_DamageLimit effect_heal effect_raise")]
        [TestCase("c1004", "effect_reduce effect_cleanse effect_raise status_SpeedDown status_SpeedUp effect_extra_turn")]
        [TestCase("c1021", "status_Bleed status_Burn effect_heal effect_cleanse status_CriticalChanceUp effect_reduce_cd effect_extra_turn")]
        [TestCase("c1104", "status_DefenseDown effect_no_counter effect_counter status_Fear effect_heal effect_barrier status_SpeedUp")]
        [TestCase("c5050", "status_RedirectedProvoke effect_dispel status_Unbuffable status_Silence status_DefenseDown status_SpeedDown effect_extra_turn")]
        [TestCase("c4071", "status_Unhealable effect_heal effect_raise effect_reduce status_SpeedDown status_SpeedUp status_EffectivenessUp effect_dispel status_Unbuffable status_GreaterAttackUp status_AttackUp status_DefenseUp")]
        [TestCase("c5004", "status_Seal effect_guard effect_no_counter status_DefenseDown status_Burn effect_extra_turn effect_raise")]
        [TestCase("c1112", "status_Stun status_HitChanceDown status_Unbuffable effect_reduce_buff effect_raise effect_extra_turn")]
        public void DraftAndHomeFilterActualOutcomesAcrossAllSlots(string id, string keys)
        {
            var expected = keys.Split(' ');
            AssertEffects("Assets/Game/Modules/Arena/Configs/ArenaDraftArt.asset", "Heroes", "Id", "FilterEffects");
            AssertEffects("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset", "heroes", "id", "filterEffects");

            void AssertEffects(string asset, string rows, string key, string field)
            {
                var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(asset)).FindProperty(rows);
                var hero = Enumerable.Range(0, data.arraySize).Select(data.GetArrayElementAtIndex)
                    .Single(item => item.FindPropertyRelative(key).stringValue == id);
                var effects = hero.FindPropertyRelative(field);
                var actual = Enumerable.Range(0, effects.arraySize).Select(i => effects.GetArrayElementAtIndex(i).stringValue);
                Assert.That(actual, Is.EquivalentTo(expected), asset + "/" + id);
            }
        }

        [TestCase("status_Barrier", "effect_barrier", true)]
        [TestCase("status_Barrier", "status_Barrier", true)]
        [TestCase("status_Barrier", "effect_heal", false)]
        [TestCase("effect_counter", "status_Counter", true)]
        [TestCase("effect_counter", "effect_counter", true)]
        [TestCase("status_Counter", "effect_counter", false)]
        [TestCase("status_HitChanceUp", "effect_hit", false)]
        public void RosterSelectionRespectsNativeAndComputedEffects(string filter, string effect, bool expected)
        {
            var match = typeof(RosterFilterControls).GetMethod("MatchesSelectedEffect",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.That(match, Is.Not.Null);
            var selected = new System.Collections.Generic.HashSet<string> { filter };
            Assert.That(match.Invoke(null, new object[] { selected, new[] { effect } }), Is.EqualTo(expected));
        }

        [TestCase("weaken", "status_Curse")]
        [TestCase("weaken", "status_Fear")]
        [TestCase("weaken", "status_RedirectedProvoke")]
        [TestCase("weaken", "status_Seal")]
        [TestCase("weaken", "status_Laceration")]
        [TestCase("enhance", "status_EffectResistanceUp")]
        [TestCase("enhance", "status_MindsEye")]
        [TestCase("enhance", "status_Lifesteal")]
        [TestCase("enhance", "status_BloodAura")]
        [TestCase("enhance", "status_HitChanceUp")]
        [TestCase("enhance", "status_Torrent")]
        [TestCase("general", "effect_no_revive")]
        [TestCase("general", "effect_reduce_soul")]
        [TestCase("general", "effect_evasion")]
        [TestCase("general", "effect_ignore_damage_share")]
        [TestCase("general", "effect_no_counter")]
        [TestCase("general", "effect_reduce_buff")]
        [TestCase("general", "effect_critical")]
        [TestCase("general", "effect_share")]
        [TestCase("general", "effect_hit")]
        [TestCase("general", "effect_guard")]
        public void RosterEffectsUseOneSelectableSourceSlot(string group, string key)
        {
            var view = AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>();
            var filters = view.Require<GameObject>("rosterFilters").GetComponent<BindingMap>();
            var choices = new[] { "weaken", "enhance", "general" }.SelectMany(kind =>
                filters.Require<BindingMap>(kind).Require<RectTransform>("options").Cast<Transform>());
            var slot = choices.Single(t => global::AstralOath.Client.Core.NodeLabel.Original(t.name) == key);
            Assert.That(slot.parent, Is.EqualTo(filters.Require<BindingMap>(group).Require<RectTransform>("options")));
            Assert.That(slot.GetComponent<BindingMap>().Require<GameButton>("button").interactable, Is.True, key);
            if (group == "general") return;
            var icon = slot.Find(global::AstralOath.Client.Core.NodeLabel.Path("Filter choice icon")).GetComponent<Image>();
            Assert.That(icon.sprite, Is.Not.Null, key);
            Assert.That(icon.color.a, Is.EqualTo(1f), key);
            Assert.That(icon.material.HasProperty("_Desaturation") && icon.material.GetFloat("_Desaturation") > 0f, Is.False, key);
        }

        [TestCase("weaken", "Fear")]
        [TestCase("weaken", "RedirectedProvoke")]
        [TestCase("weaken", "Seal")]
        [TestCase("weaken", "MagicNail")]
        [TestCase("weaken", "Sleep")]
        [TestCase("weaken", "Restrict")]
        [TestCase("weaken", "Bind")]
        [TestCase("enhance", "SkillNullifier")]
        [TestCase("enhance", "Vigor")]
        [TestCase("enhance", "Idol")]
        [TestCase("enhance", "MagicBarrier")]
        [TestCase("enhance", "Perception")]
        [TestCase("enhance", "Reflect")]
        [TestCase("enhance", "Lifesteal")]
        [TestCase("enhance", "BloodAura")]
        [TestCase("weaken", "Bomb")]
        [TestCase("weaken", "VampiricTouch")]
        [TestCase("weaken", "Frostbite")]
        [TestCase("weaken", "Rupture")]
        [TestCase("general", "PenetrationResistanceUp")]
        public void NewStatusFiltersAppearInTheirSourceGroup(string group, string status)
        {
            var view = AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>();
            var filters = view.Require<GameObject>("rosterFilters").GetComponent<BindingMap>();
            var options = filters.Require<BindingMap>(group).Require<RectTransform>("options");
            string key = "status_" + status;
            var option = options.Find(global::AstralOath.Client.Core.NodeLabel.Path(key));
            Assert.That(option, Is.Not.Null);
            var choices = JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/FilterChoices.json"))["choices"];
            var source = choices.SingleOrDefault(row => (string)row["key"] == key);
            if (source == null) return; // Extra project statuses follow the fixed source slots.
            Assert.That((string)source["group"], Is.EqualTo(group));
            var slots = options.Cast<Transform>().Where(t => global::AstralOath.Client.Core.NodeLabel.Original(t.name) != "all");
            Assert.That(slots.ElementAt((int)source["order"] - 1), Is.EqualTo(option));
        }

        [Test]
        public void TeamPortraitsKeepNativeAspectAndOpposingOrientation()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var bindings = prefab.GetComponent<BindingMap>();
            var own = bindings.Require<BindingMap>("blue0").Require<Image>("portrait");
            var enemy = bindings.Require<BindingMap>("red0").Require<Image>("portrait");
            Assert.That(own.preserveAspect && enemy.preserveAspect, Is.True, "Portrait crops must not stretch to the differently sized trays.");
            Assert.That(own.rectTransform.lossyScale.x, Is.LessThan(0));
            Assert.That(enemy.rectTransform.lossyScale.x, Is.GreaterThan(0));
        }

        // 原布局按 720 高度提供坐标，项目预制体按 1080 高度保存。
        private const float SourceScale = 1080f / 720f;

        [Test]
        public void PendingSlotOverlaySharesTheTraySilhouetteOnBothTeams()
        {
            var bindings = AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>();
            foreach (var side in new[] { "blue", "red" })
            for (int index = 0; index < 5; index++)
            {
                var card = bindings.Require<BindingMap>(side + index);
                var tray = (Image)card.Require<GameButton>("button").targetGraphic;
                var pending = card.Require<Image>("pending");
                var confirmation = card.Require<RawImage>("confirm");
                Vector2 center = Center(tray.rectTransform);
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(pending.sprite), Is.EqualTo(global::AstralOath.Client.Common.SourceAssetKey.Of(tray.sprite) + "_glow_" + side));
                Assert.That(Vector2.Distance(Center(pending.rectTransform), center), Is.LessThan(.001f));
                Assert.That(Vector2.Distance(Center(confirmation.rectTransform), center), Is.LessThan(.001f));
                Assert.That(pending.rectTransform.rect.width - tray.rectTransform.rect.width, Is.EqualTo(44f * SourceScale).Within(.02f),
                    "待选光边应比槽底左右各宽 22 个设计单位");
                Assert.That(pending.rectTransform.localScale.x, Is.GreaterThan(0),
                    "The source red outline is already mirrored.");
                Assert.That(confirmation.raycastTarget, Is.False);
                Assert.That(confirmation.transform.GetSiblingIndex(), Is.GreaterThan(pending.transform.GetSiblingIndex()));

                // picture 为图片矩形，返回卡槽内的实际中心坐标。中心锚与拉伸锚可以形成同一矩形。
                Vector2 Center(RectTransform picture) =>
                    card.transform.InverseTransformPoint(picture.TransformPoint(picture.rect.center));
            }
        }

        [Test]
        public void FormationHasNativeChangeControlsAndReadableSeparatedFloorRings()
        {
            var bindings = AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>();
            var upper = bindings.Require<BindingMap>("formation2");
            var lower = bindings.Require<BindingMap>("formation1");
            var change = upper.Require<Image>("change");
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(change.sprite), Is.EqualTo("hero_config_btn_change"));
            // map 为站位绑定，返回底圈在编队容器中的中心，固定矩形的锚点均为正中央。
            Vector2 Center(BindingMap map)
            {
                var ring = (RectTransform)map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Floor ring"));
                return map.transform.parent.InverseTransformPoint(ring.TransformPoint(ring.rect.center));
            }
            var gap = (Center(upper) - Center(lower)) / SourceScale;
            Assert.That(gap.x, Is.EqualTo(-16.8f).Within(.1f));
            Assert.That(gap.y, Is.EqualTo(126.7f).Within(.1f));
        }
    }
}
