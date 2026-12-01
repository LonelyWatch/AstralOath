#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
#endif
#if UNITY_EDITOR
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class HeroSkillEnhancementStyleTests
    {
        [Test]
        public void TrainingProjectsValuesInSeparateColumnsWithMatchingArrowArtwork()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var map = prefab.GetComponent<BindingMap>().Require<BindingMap>("growth");
            Assert.That(map.Require<GameText>("powerValues").font.name, Is.EqualTo("DinmedNumbers"));
            Assert.That(map.Require<GameText>("powerAfter").font, Is.SameAs(map.Require<GameText>("powerValues").font));
            for (int i = 1; i <= 9; i++)
            {
                var current = map.Require<GameText>("statBefore" + i).rectTransform;
                var next = map.Require<GameText>("statAfter" + i).rectTransform;
                Assert.That(current.anchorMax.x, Is.LessThan(next.anchorMin.x));
                var arrow = map.Require<Image>("statArrow" + i);
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(arrow.sprite), Is.EqualTo("cm_icon_etcarrow"));
                Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(arrow.sprite)),
                    Is.EqualTo("ebddc26b8fcd5b49a2f7d26b546fd567"),"Use the original arrow at full opacity.");
                Assert.That(arrow.rectTransform.localEulerAngles.z, Is.EqualTo(90f).Within(.01f));
                Assert.That((Color32)arrow.color, Is.EqualTo(new Color32(255,120,0,255)));
            }
            var ingredient = map.Require<GameButton>("row0");
            Assert.That(map.Require<GameText>("materialExp0").transform.IsChildOf(ingredient.transform));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<Image>("bloomRowRule0").sprite), Is.EqualTo("_bar_2"));
        }

        [Test]
        public void EnhancementUsesSharedSkillSlotsAndTheOriginalSelectionAndRankArtwork()
        {
            var page = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var map = page.GetComponent<BindingMap>().Require<BindingMap>("growth");
            for (int i = 0; i < 3; i++)
            {
                var slot = map.Require<GameButton>("skill" + i);
                Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(slot.gameObject)),
                    Does.EndWith("/HeroSkillButton.prefab"));
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<Image>("skillRim" + i).sprite), Is.EqualTo("_cm_skill_frm"));
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<Image>("skillSelection" + i).sprite), Is.EqualTo("cm_select_skill"));
            }
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<Image>("nextRankBadge").sprite), Is.EqualTo("_skillup_bg_un"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<Image>("skillClock").sprite), Is.EqualTo("cm_icon_etctime_b"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<Image>("skillHeadDivider").sprite), Is.EqualTo("_bar_2"));
            Assert.That(map.Require<GameText>("skillSoul").color.b, Is.GreaterThan(map.Require<GameText>("skillSoul").color.r));
        }
    }
}
#endif
