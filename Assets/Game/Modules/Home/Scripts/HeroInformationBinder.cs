using System;
using System.Collections.Generic;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class HeroInformationBinder
    {
        // 构建英雄信息页。view 为界面，hero、characterArt 指定模板和美术，locale 指定语言，scope、close 控制生命周期。
        // level、instanceStars、awakenings、skillRanks 分别为等级、星数、觉醒及该实例的技能进度。未传技能进度时预览零强化。
        public HeroInformationBinder(HeroInformation view, HomeHeroArt.Hero hero, CharacterUiArt characterArt, ILocaleService locale, BindingScope scope, Action close, int level=1, int instanceStars=0, int awakenings=0, HeroGrowthSkill[] skillRanks=null,
            int imprintRank=0, bool imprintSelf=false, Sprite focusMark=null)
        {
            var map=view.Map;
            view.FitDismissArea();
            var dismiss=map.Require<GameButton>("close");
            dismiss.KeepBrightnessOnPress=true;
            Hook(dismiss,()=>close());
            var portrait= new HeroRosterPortrait(view.FitPortrait(scope),1024,true,15000,1.19f,.18f,matchSurfaceAspect:true);
            var images=new HeroArtImages(characterArt,scope);
            portrait.Attach(characterArt,scope);
            portrait.ShowWithFallback(hero,images,map.Require<Image>("illustration"));
            Canvas.willRenderCanvases+=portrait.Tick;
            scope.Add(()=>{ Canvas.willRenderCanvases-=portrait.Tick;portrait.Dispose(); });
            var inspect=new InspectionPanel(map.Require<GameObject>("skillTemplate"),(RectTransform)view.Root.transform,scope.Token);
            Canvas.willRenderCanvases+=inspect.Tick;
            scope.Add(()=>{Canvas.willRenderCanvases-=inspect.Tick;inspect.Dispose();});
            var name=map.Require<GameText>("name");
            name.text=hero.name;
            var stars=map.Require<RectTransform>("stars");
            view.PlaceRarity(name);
            level = Mathf.Clamp(level, 1, 60);
            int grade = instanceStars > 0 ? Mathf.Clamp(instanceStars, 1, 6) : Mathf.Max(hero.growth?.nativeStars ?? 5, (level+9)/10);
            map.Require<GameText>("currentLevel").text=level.ToString(System.Globalization.CultureInfo.InvariantCulture)+
                "<color=#C5C5C5>/"+(grade*10).ToString(System.Globalization.CultureInfo.InvariantCulture)+"</color>";
            HeroGradeStars.Show(stars, grade, awakenings, map.Require<Image>("gradeGold").sprite,
                map.Require<Image>("gradeAwakened").sprite);
            string introKey="summon.reveal."+hero.id+".intro";
            var intro=map.Require<GameText>("intro");
            try { intro.text=locale.Resolve(introKey); }
            catch (KeyNotFoundException) { intro.gameObject.SetActive(false); }
            float tagX = 36;
            Tag("element",hero.element,hero.elementId);
            Tag("role",hero.role,hero.heroClass);
            Tag("zodiac",hero.zodiacIcon,hero.zodiac);
            var imprint = hero.imprint;
            PaintCatalogImprint(map,hero,locale,imprintRank,imprintSelf,focusMark);
            var inspectImprint = map.Require<GameButton>("imprintButton");
            Hook(inspectImprint,()=>inspect.Show((RectTransform)inspectImprint.transform,
                new InfoPanelBinder.Card(map.Require<Image>("imprintFormation").sprite, locale.Resolve("home.catalog.imprint.title"),
                    imprint.stat + "\n" + imprint.release + "\n\n" + imprint.selfStat + "\n" + imprint.focus), preferRight:true));
            for(int i=0;i<3;i++)
            {
                var button=map.Require<GameButton>("skill"+i);
                var skill=hero.skills!=null && i<hero.skills.Length?hero.skills[i]:null;
                button.gameObject.SetActive(skill!=null);
                if(skill==null) continue;
                int slot=i;
                var icon=map.Require<Image>("skillIcon"+i);
                images.Skill(icon,hero.id,skill.id);
                map.Require<Image>("skillSoul"+i).enabled=!string.IsNullOrEmpty(skill.burnCost);
                int rank = skillRanks == null ? 0 : Array.Find(skillRanks, item => item?.skillId == skill.id)?.rank ?? 0;
                var anchor = icon.rectTransform;
                GameLongPress hold = null;
                hold = HoldTooltipBinding.Bind(button.gameObject,scope,()=>
                {
                    ShowSkill(inspect,anchor,hero,slot,awakenings,locale,hold,icon.sprite,rank);
                });
            }
            view.Show();

            void Tag(string type,Sprite sprite,string id)
            {
                var image=map.Require<Image>(type);
                image.sprite=sprite;
                image.enabled=sprite;
                var label = map.Require<GameText>(type+"Name");
                label.text=locale.Resolve("summon.reveal."+type+"."+id);
                Position(image.rectTransform, tagX, 44);
                tagX += 44;
                float width = label.preferredWidth + 4;
                Position(label.rectTransform, tagX, width);
                tagX += width + 7;
            }
            void Position(RectTransform rect,float left,float width)
            {
                HeroInformation.PlaceTag(rect,left,width);
            }
            void Hook(GameButton button,UnityAction action)
            {
                button.onClick.AddListener(action);
                scope.Add(()=>{if(button)button.onClick.RemoveListener(action);});
            }
        }

        // 仅有有效实例档位才显示当前加成，纯图鉴和未刻印实例均保留锁定预览。
        static void PaintCatalogImprint(BindingMap map, HomeHeroArt.Hero hero, ILocaleService locale,
            int rank, bool self, Sprite focus)
        {
            var bonus=OwnedHeroStats.ImprintBonus(hero,self,rank);
            bool active=!string.IsNullOrEmpty(bonus);
            var icon=map.Require<Image>("imprintFormation");
            icon.sprite=active && self ? focus : hero.imprintFormation;
            icon.enabled=icon.sprite;
            icon.color=active ? Color.white : new Color32(94,94,94,255);
            icon.transform.parent.Find("LockedImprint").gameObject.SetActive(!active);
            var state=map.Require<GameText>("imprintLock");
            state.text=locale.Resolve(active ? (self ? "home.growth.focus" : "home.growth.release") : "home.catalog.imprint.locked");
            map.Require<GameText>("imprintLabel").text=active ? bonus : hero.imprint.stat + "\n" + locale.Resolve("home.catalog.imprint.bonus");
        }

        // 根据 hero 模板、slot 技能槽、awakenings 觉醒数、locale 语言及 upgradeRank 实际强化档数选择技能说明。
        // panel 为弹板，anchor 为定位点，hold 为长按来源，icon 为技能图标。返回 void。
        public static void ShowSkill(InspectionPanel panel, RectTransform anchor, HomeHeroArt.Hero hero, int slot,
            int awakenings, ILocaleService locale, GameLongPress hold, Sprite icon, int upgradeRank=0)
        {
            var skill = hero.skills[slot];
            if (hero.id == "c1011" && slot == 1 && awakenings < 3)
            {
                ShowSkill(panel, anchor, skill, hold, icon, locale.Resolve("battle.skill.c1011.s2.unawakened.description"),
                    locale.Resolve("battle.inspect.extra_turn.name"), upgradeRank);
                return;
            }
            ShowSkill(panel, anchor, skill, hold, icon, upgradeRank:upgradeRank);
        }

        // 在 panel 的 anchor 处显示 skill、icon 和 upgradeRank 对应的强化效果，hold 为长按来源。
        // description 可覆盖描述，hiddenMechanic 可排除未觉醒机制。返回 void。
        internal static void ShowSkill(InspectionPanel panel, RectTransform anchor, HomeHeroArt.Skill skill,
            GameLongPress hold, Sprite icon, string description = null, string hiddenMechanic = null, int upgradeRank=0)
        {
            var related = skill.effects ?? Array.Empty<HomeHeroArt.RelatedEffect>();
            if (hiddenMechanic != null)
                related = Array.FindAll(related, effect => effect.isStatus || effect.name != hiddenMechanic);
            var effects=Array.ConvertAll(related,
                effect=>InfoPanelBinder.Card.Related(effect.icon,effect.name,effect.description,effect.isStatus,effect.debuff));
            panel.ShowSkill(anchor,new InfoPanelBinder.Card(icon,skill.name,description ?? skill.description,
                soul:skill.soul,cooldown:skill.cooldown,burnTitle:skill.burnTitle,burnCost:skill.burnCost,
                burnDescription:skill.burnDescription,upgrades:skill.upgrades,upgradeRank:upgradeRank),effects,preferRight:true,hold:hold);
        }
    }
}
