using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class HeroInformationBinder
    {
        public HeroInformationBinder(HeroInformation view, HomeHeroArt.Hero hero, ILocaleService locale, BindingScope scope, Action close, int level=1, int instanceStars=0, int awakenings=0)
        {
            var map=view.Map;
            var dismiss=map.Require<GameButton>("close");
            dismiss.KeepBrightnessOnPress=true;
            Hook(dismiss,()=>close());
            var portrait= new HeroRosterPortrait(map.Require<RawImage>("animated"),1024,true,15000,1.19f,.18f);
            var animated=portrait.Show(hero);
            portrait.SetVisible(animated);
            var fallback=map.Require<Image>("illustration");
            fallback.sprite=hero.illustration;
            fallback.enabled=!animated&&fallback.sprite;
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
            map.Require<Image>("imprintFormation").sprite = hero.imprintFormation;
            map.Require<Image>("imprintFormation").enabled = hero.imprintFormation;
            map.Require<Image>("imprintFormation").color = new Color32(94,94,94,255);
            var imprint = hero.imprint;
            map.Require<GameText>("imprintLock").text = locale.Resolve("home.catalog.imprint.locked");
            map.Require<GameText>("imprintLabel").text = imprint.stat + "\n" + locale.Resolve("home.catalog.imprint.bonus");
            var inspectImprint = map.Require<GameButton>("imprintButton");
            Hook(inspectImprint,()=>inspect.Show((RectTransform)inspectImprint.transform,
                new InfoPanelBinder.Card(hero.imprintFormation, locale.Resolve("home.catalog.imprint.title"),
                    imprint.stat + "\n" + imprint.release + "\n\n" + imprint.selfStat + "\n" + imprint.focus), preferRight:true));
            for(int i=0;i<3;i++)
            {
                var button=map.Require<GameButton>("skill"+i);
                var skill=hero.skills!=null && i<hero.skills.Length?hero.skills[i]:null;
                button.gameObject.SetActive(skill!=null);
                if(skill==null) continue;
                int slot=i;
                var icon=map.Require<Image>("skillIcon"+i);
                icon.sprite=skill.icon;
                icon.enabled=icon.sprite;
                map.Require<Image>("skillSoul"+i).enabled=!string.IsNullOrEmpty(skill.burnCost);
                var anchor = map.Require<RectTransform>("skillAnchor"+i);
                GameLongPress hold = null;
                hold = HoldTooltipBinding.Bind(button.gameObject,scope,()=>
                {
                    ShowSkill(inspect,anchor,hero,slot,awakenings,locale,hold);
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

        internal static void ShowSkill(InspectionPanel panel, RectTransform anchor, HomeHeroArt.Hero hero, int slot,
            int awakenings, ILocaleService locale, GameLongPress hold)
        {
            var skill = hero.skills[slot];
            if (hero.id == "c1011" && slot == 1 && awakenings < 3)
            {
                ShowSkill(panel, anchor, skill, hold, locale.Resolve("battle.skill.c1011.s2.unawakened.description"),
                    locale.Resolve("battle.inspect.extra_turn.name"));
                return;
            }
            ShowSkill(panel, anchor, skill, hold);
        }

        internal static void ShowSkill(InspectionPanel panel, RectTransform anchor, HomeHeroArt.Skill skill,
            GameLongPress hold, string description = null, string hiddenMechanic = null)
        {
            var related = skill.effects ?? Array.Empty<HomeHeroArt.RelatedEffect>();
            if (hiddenMechanic != null)
                related = Array.FindAll(related, effect => effect.isStatus || effect.name != hiddenMechanic);
            var effects=Array.ConvertAll(related,
                effect=>InfoPanelBinder.Card.Related(effect.icon,effect.name,effect.description,effect.isStatus,effect.debuff));
            panel.ShowSkill(anchor,new InfoPanelBinder.Card(skill.icon,skill.name,description ?? skill.description,
                soul:skill.soul,cooldown:skill.cooldown,burnTitle:skill.burnTitle,burnCost:skill.burnCost,
                burnDescription:skill.burnDescription,upgrades:skill.upgrades),effects,preferRight:true,hold:hold);
        }
    }
}
