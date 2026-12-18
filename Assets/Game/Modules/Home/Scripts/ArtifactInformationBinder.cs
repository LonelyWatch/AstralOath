using System;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class ArtifactInformationBinder
    {
        public ArtifactInformationBinder(ArtifactInformation view, ArtifactArtCatalog.Entry entry, ILocaleService locale, BindingScope scope, Action close,
            bool showMaximum = false)
        {
            var map=view.Map;
            var panels=new UIPanelBase.Panels(scope.Token);
            var template=entry.template;
            var dismiss=map.Require<GameButton>("close");
            dismiss.KeepBrightnessOnPress=true;
            Hook(dismiss,()=>close());
            Art("card",entry.card);
            Art("icon",entry.combatIcon);
            Art("paintingArt",entry.card);
            var painting=map.Require<GameObject>("painting");
            var image=map.Require<Image>("paintingArt");
            var gestures=new ArtifactPaintingGestures(image.rectTransform);
            bool rotated=false;
            Vector2 lastSize=Vector2.zero;
            map.Require<GameText>("paintingTitle").text=template.Name;
            map.Require<GameText>("rotateLabel").text=locale.Resolve("home.artifacts.rotate");
            map.Require<GameText>("gestureHelp").text=locale.Resolve("home.artifacts.painting_help");
            Hook(map.Require<GameButton>("zoom"),()=>
            {
                rotated=false; lastSize=Vector2.zero;
                _ = panels.SetVisibleAsync(painting,true); Orient(); gestures.Reset();
            });
            Hook(map.Require<GameButton>("paintBack"),()=>panels.SetVisibleAsync(painting,false));
            Hook(map.Require<GameButton>("rotate"),()=>{rotated=!rotated;lastSize=Vector2.zero;Orient();gestures.Reset();});
            Canvas.willRenderCanvases+=RenderPainting;
            scope.Add(()=>Canvas.willRenderCanvases-=RenderPainting);
            map.Require<GameText>("name").text=template.Name;
            for (int i = 0; i < 5; i++)
                map.Require<Image>("star" + i).enabled = i < template.Stars;
            var grade = map.Require<GameText>("grade");
            grade.text = locale.Resolve("home.artifacts.rarity" + template.Stars);
            grade.color = template.Stars switch
            {
                5 => new Color32(250,121,70,255),
                4 => new Color32(225,124,233,255),
                _ => new Color32(109,175,239,255)
            };
            foreach (var role in new[]{"warrior","knight","ranger","mage","thief","soul_weaver"})
                map.Require<Image>("class."+role).enabled=role==template.HeroClass;
            map.Require<GameText>("attackLabel").text=locale.Resolve("home.hero_inventory.stat.attack");
            map.Require<GameText>("healthLabel").text=locale.Resolve("home.catalog.health");
            map.Require<GameText>("attack").SetText("{0}",template.AttackAt(0));
            map.Require<GameText>("health").SetText("{0}",template.HealthAt(0));
            var skill=map.Require<GameButton>("skill");
            var story=map.Require<GameButton>("story");
            map.Require<GameText>("skillLabel").text=locale.Resolve("home.artifacts.catalogSkill");
            map.Require<GameText>("storyLabel").text=locale.Resolve("home.artifacts.catalogStory");
            string skillFormat = Regex.Replace(template.Description, @"\{[01]\}%?", "<color=#FFAA27>$0</color>");
            string skillDescription = template.FormatDescription(0, skillFormat);
            view.ShowMaximum(showMaximum);
            if (showMaximum)
            {
                const int maximumLevel = 30;
                map.Require<GameText>("maxTitle").text = locale.Resolve("home.artifacts.maxStats");
                map.Require<GameText>("maxAttackLabel").text = locale.Resolve("home.hero_inventory.stat.attack");
                map.Require<GameText>("maxHealthLabel").text = locale.Resolve("home.catalog.health");
                map.Require<GameText>("maxAttack").SetText("{0}", template.AttackAt(maximumLevel));
                map.Require<GameText>("maxHealth").SetText("{0}", template.HealthAt(maximumLevel));
                map.Require<GameText>("maxDescription").text = template.FormatDescription(maximumLevel, skillFormat);
            }
            Hook(skill,()=>Select(false));
            Hook(story,()=>Select(true));
            Select(false);
            view.Show();

            void Select(bool background)
            {
                var description = map.Require<GameText>("description");
                description.richText = !background;
                description.text = background ? locale.Resolve("home.artifacts.story."+template.Id) : skillDescription;
                skill.targetGraphic.color=background?Color.clear:Color.white;
                story.targetGraphic.color=background?Color.white:Color.clear;
                map.Require<GameText>("skillLabel").color=background?Color.gray:Color.black;
                map.Require<Image>("skillGlyph").color=background?Color.gray:Color.black;
                map.Require<GameText>("storyLabel").color=background?Color.black:Color.gray;
                var scroll=map.Require<ScrollRect>("descriptionScroll");
                scroll.StopMovement();scroll.content.anchoredPosition=Vector2.zero;
            }
            void RenderPainting()
            {
                if (!painting || !painting.activeInHierarchy) return;
                Orient();
                gestures.Tick();
            }
            void Orient()
            {
                var size=((RectTransform)painting.transform).rect.size;
                if(size==lastSize) return;
                lastSize=size;
                view.OrientPainting(rotated);
            }
            void Art(string key,Sprite sprite)
            {
                var image=map.Require<Image>(key);
                image.sprite=sprite;
                image.enabled=sprite;
            }
            void Hook(GameButton button,UnityAction action)
            {
                button.onClick.AddListener(action);
                scope.Add(()=>{if(button)button.onClick.RemoveListener(action);});
            }
        }
    }
}
