#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
#endif
#if UNITY_EDITOR
using AstralOath.Client.Common;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Core;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class HeroSkillEnhancementStyleTests
    {
        [Test]
        public void EverySkillStepHasTextAndVioletListsEachEvasionIncrease()
        {
            var data=JsonUtility.FromJson<BattleCatalogData>(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/BattleScene/Configs/battle-catalog.json").text);
            var hudText=Newtonsoft.Json.JsonConvert.DeserializeObject<System.Collections.Generic.Dictionary<string,string>>(
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Res/Configs/BattleEffectWords.zh-Hans.json").text);
            var content=new BattleInspectionContent(data,hudText);
            var home=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var defeat=data.skills.Single(s=>s.id=="c5004.s3");
            Assert.That(content.SkillDescriptionAtAwakening(defeat,0), Does.Contain("消耗 5 点专注力"));
            Assert.That(home.heroes.Single(h=>h.id=="c5004").skills.Single(s=>s.id==defeat.id).description,
                Does.Contain("消耗 5 点专注力"));
            var text=home.heroes.Single(h=>h.id=="c2074").skills.Single(s=>s.id=="c2074.s2").upgrades;
            var increments=new[]{2,3,3,3,4};
            for(int i=0;i<increments.Length;i++)
                Assert.That(text, Does.Contain("+"+(i+1)+"  回避率提高 "+increments[i]+" 个百分点"));
            foreach(var levels in data.enhancements.GroupBy(row=>row.skillId))
            {
                var skill=data.skills.Single(s=>s.id==levels.Key);
                var lines=content.SkillEnhancements(skill).Split('\n');
                Assert.That(lines.Length, Is.EqualTo(levels.Count()), levels.Key);
                foreach(var step in levels)
                    Assert.That(lines[step.step-1],Does.StartWith("+"+step.step+"  "),levels.Key);
            }
        }

        [Test]
        public void LongHeroNameClearsHelpAndActionsFollowTheCurrentPage()
        {
            using var render=new AnchorRenderScope(new Vector2Int(2348,1320));
            var page=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"),render.Root.transform,false);
            page.SetActive(false);
            var header=page.GetComponentsInChildren<BindingMap>(true).Single(x=>
                x.name==NodeLabel.Format(AccountHeader.InstancePrefix+AccountHeaderPage.Growth));
            var title=page.GetComponent<BindingMap>().Require<BindingMap>("growth").Require<GameText>("title");
            title.transform.SetParent(render.Root.transform,false);
            header.transform.SetParent(render.Root.transform,false);
            header.gameObject.SetActive(true);
            title.gameObject.SetActive(true);
            var mail=header.Require<CanvasGroup>("mailGroup").GetComponentInChildren<BindingMap>(true);
            var counter=mail.Require<GameObject>("counter");
            counter.SetActive(true);
            ((RectTransform)counter.transform).sizeDelta=new Vector2(46.5f,45f);
            mail.Require<GameText>("count").text="1";
            render.Layer();
            var output=System.Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
            foreach(var mode in new[]{AccountHeaderPage.Skill,AccountHeaderPage.Hero})
            {
                AccountHeader.ShowPage(header,mode);
                title.text="残影的菲奥雷托";
                AccountHeader.FitHelp(header,title);
                Canvas.ForceUpdateCanvases();
                title.ForceMeshUpdate();
                var help=(RectTransform)header.Require<GameButton>("help").transform;
                var last=title.textInfo.characterInfo[title.text.Length-1].topRight;
                Assert.That(help.InverseTransformPoint(title.transform.TransformPoint(last)).x,Is.LessThan(help.rect.xMin));
                foreach(var key in AccountHeader.ActionKeys)
                {
                    var group=header.Require<CanvasGroup>(key+"Group");
                    Assert.That(group.interactable && group.blocksRaycasts,Is.EqualTo(mode==AccountHeaderPage.Hero||key=="chat"),key);
                }
                if(!string.IsNullOrEmpty(output))
                    render.Capture(new AnchorRenderScope.Frame {state=mode+"Header",crop=new Rect(0,1180,2348,140)},output,null);
            }
        }

        [TestCase(1920,1080)]
        [TestCase(2464,1200)]
        [TestCase(1536,960)]
        public void MaxedVioletPassiveShowsAllFiveCostsAndEffects(int width, int height)
        {
            using var render = new AnchorRenderScope(new Vector2Int(width, height));
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"), render.Root.transform, false);
            var view = new HeroInventory();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;
            typeof(UIBaseView).GetMethod("Attach", flags).Invoke(view, new object[]{instance});
            var growth = instance.GetComponent<BindingMap>().Require<BindingMap>("growth");
            // Render the actual skill subpage without the unbound inventory layers.
            instance.SetActive(false);
            var skills = growth.Require<GameObject>("skillPage");
            for (var current = skills.transform; current != instance.transform; current = current.parent)
            {
                foreach (Transform child in current.parent)
                    child.gameObject.SetActive(child == current);
            }
            instance.SetActive(true);
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var hero = art.heroes.Single(row=>row.id=="c2074");
            var scope = global::AstralOath.Editor.TestCharacterArt.Scope(instance);
            var images = global::AstralOath.Editor.TestCharacterArt.Open(scope);
            var locale = new LocaleService(new System.Collections.Generic.Dictionary<string,System.Collections.Generic.IReadOnlyDictionary<string,string>>
                {{"zh-Hans",new System.Collections.Generic.Dictionary<string,string>{{"home.growth.maxSkill","已达最高强化"}}}}, "zh-Hans","ja","ja");
            var binder = new HeroInventoryBinder(view, art, images, locale, null, null);
            void Set(string name, object value) => typeof(HeroInventoryBinder).GetField(name, flags).SetValue(binder, value);
            Set("images", new HeroArtImages(images, scope));
            var root=instance.GetComponent<BindingMap>();
            Set("inventoryMap",root);
            Set("growthBag",root.Require<BindingMap>("bagGrowth"));
            Set("growth", growth);
            typeof(HeroInventoryBinder).GetMethod("BindSkillRanks",flags).Invoke(binder,null);
            Set("selected",new HeroInventoryItem{templateId=hero.id});
            Set("section","skill");
            Set("chosenSkill", 1);
            Set("allSkillCosts", true);
            Set("growthState", new HeroGrowthState { items = new[]{new HeroGrowthItem{itemId="ma_moragora1",icon="ma_moragora1",quantity=0}},
                skills = hero.skills.Select(s=>new HeroGrowthSkill {skillId=s.id, materialId="ma_moragora1", rank=5, maxRank=5, steps=Enumerable.Range(1,5)
                    .Select(i=>new HeroGrowthSkillCost {rank=i, gold=new[]{4000,4000,29000,47000,80000}[i-1], mola=new[]{1,1,2,3,5}[i-1]}).ToArray()}).ToArray() });
            typeof(HeroInventoryBinder).GetMethod("PaintSkills", flags).Invoke(binder, new object[]{hero});
            render.Layer();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)skills.transform);
            Canvas.ForceUpdateCanvases();
            var folder = System.Environment.GetEnvironmentVariable("ASTRAL_VIOLET_CAPTURE");
            var effects = Enumerable.Range(0,5).Select(i=>growth.Require<GameText>("costEffect"+i)).ToArray();
            if (!string.IsNullOrEmpty(folder))
                render.Capture(new AnchorRenderScope.Frame { state="VioletS2", crop=new Rect(0,0,width,height) }, folder, null);
            Assert.That(growth.Require<BindingMap>("currentRank").Require<GameText>("label").text, Is.EqualTo("+5"));
            var slot=growth.Require<GameButton>("skill1").GetComponent<BindingMap>();
            Assert.That(slot.Require<BindingMap>("enhancement").transform.GetSiblingIndex(),
                Is.GreaterThan(growth.Require<Image>("skillSelection1").transform.GetSiblingIndex()));
            Assert.That(growth.Require<GameText>("skillSubmitLabel").fontStyle,Is.EqualTo(TMPro.FontStyles.Normal));
            Assert.That(growth.Require<Image>("molaIcon").sprite, Is.Not.Null);
            for(int step=0;step<5;step++)
                Assert.That(growth.Require<Image>("costMolaIcon"+step).sprite,Is.Not.Null);
            var details = growth.Require<GameButton>("skillDetails");
            Assert.That(SourceAssetKey.Of(((Image)details.targetGraphic).sprite), Is.EqualTo("_btn_small_white"),
                "Expanded costs keep the detail button visibly selected.");
            for (int i=0;i<effects.Length;i++)
            {
                Assert.That(effects[i].gameObject.activeInHierarchy, Is.True);
                Assert.That(effects[i].text, Is.EqualTo("回避率提高 "+new[]{2,3,3,3,4}[i]+" 个百分点"));
                effects[i].ForceMeshUpdate();
                Assert.That(effects[i].isTextTruncated, Is.False);
            }
            var fixedIcon = growth.Require<GameButton>("skill0").transform;
            var header = growth.Require<Image>("currentIcon").transform;
            float left = fixedIcon.position.x, right = header.position.x;
            void Run(string key,params object[] args) =>
                typeof(HeroInventoryBinder).GetMethod(key,flags).Invoke(binder,args);
            Run("BeginSkillCostSwitch");
            Run("TickSkillCostSwitch",.09f);
            Assert.That(header.position.x,Is.GreaterThan(right));
            Assert.That(fixedIcon.position.x,Is.EqualTo(left).Within(.01f));
            Assert.That(details.IsInteractable(),Is.False);
            Run("TickSkillCostSwitch",.32f);
            Assert.That(header.position.x,Is.EqualTo(right).Within(.01f));
            Assert.That(fixedIcon.position.x,Is.EqualTo(left).Within(.01f));
            Assert.That(SourceAssetKey.Of(((Image)details.targetGraphic).sprite),Is.EqualTo("_btn_small_black"));
            Assert.That(details.IsInteractable(),Is.True);
            Run("BeginSkillCostSwitch");
            Run("TickSkillCostSwitch",.09f);
            Run("StopSkillCostSwitch");
            Assert.That(header.position.x,Is.EqualTo(right).Within(.01f));
            Assert.That(details.IsInteractable(),Is.True);
        }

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
                // Both fields use centred anchors. Check the actual edges in their common parent.
                Assert.That(current.parent, Is.SameAs(next.parent));
                Assert.That(current.localPosition.x + current.rect.xMax, Is.LessThanOrEqualTo(next.localPosition.x + next.rect.xMin));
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
