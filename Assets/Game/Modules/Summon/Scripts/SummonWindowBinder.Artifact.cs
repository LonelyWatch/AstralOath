using System;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        private RectTransform artifactTrack;
        private Image rewardPainting, rewardInsignia;
        private readonly Image[] rewardGradeStars = new Image[5];
        private GameText rewardCardName, rewardAttack, rewardHealth;
        private Action resetArtifactCaption;

        // 无参数，返回 RectTransform。为神器建立独立的居中挂点，同一轮十连复用。
        // 骨骼驱动整张卡片，插画、角饰、星级和攻血数值同步移动，不改变英雄立绘的挂点。
        private RectTransform ArtifactTrack()
        {
            if (artifactTrack) return artifactTrack;
            var parent = view.Panel("revealPanel").transform;
            artifactTrack = GroupBox(parent, "ArtifactReveal", 0, 0, 562, 888);
            artifactTrack.SetSiblingIndex(view.Image("revealArt").transform.GetSiblingIndex() + 1);
            artifactTrack.gameObject.SetActive(false);
            rewardPainting = GroupImage(artifactTrack, "Painting", null, 0, 0, 562, 888);
            var border = GroupImage(artifactTrack, "Border", view.Image("revealBorder").sprite, 3, -4, 577, 903);
            border.type = Image.Type.Sliced;
            border.pixelsPerUnitMultiplier = 1f / 1.5f;
            GroupImage(artifactTrack, "Filigree", view.Image("revealFiligree").sprite, -155, 265, 253, 359);
            rewardInsignia = GroupImage(artifactTrack, "Insignia", null, -213, 370, 130, 134);
            rewardInsignia.preserveAspect = true;
            for (int star = 0; star < rewardGradeStars.Length; ++star)
                rewardGradeStars[star] = GroupImage(artifactTrack, "Star" + star,
                    view.Panel("artifactStar" + star).GetComponent<Image>().sprite, 246, 402 - 44 * star, 45, 44);
            GroupImage(artifactTrack, "Ornament", view.Image("revealOrnament").sprite, 0, -332, 562, 221).preserveAspect = true;
            GroupImage(artifactTrack, "AttackIcon", view.Image("revealAttack").sprite, -229, -410, 36, 38).preserveAspect = true;
            GroupImage(artifactTrack, "HealthIcon", view.Image("revealHealth").sprite, 174, -410, 36, 38).preserveAspect = true;
            rewardCardName = GroupLabel(artifactTrack, "CardName", "", 38, 0, -329, 516, 64);
            rewardAttack = GroupLabel(artifactTrack, "Attack", "", 35, -134, -410, 144, 50, TextAlignmentOptions.MidlineLeft);
            rewardHealth = GroupLabel(artifactTrack, "Health", "", 35, 238, -410, 83, 50, TextAlignmentOptions.MidlineLeft);
            screen.Add(() =>
            {
                resetArtifactCaption?.Invoke();
                resetArtifactCaption = null;
                if (artifactTrack) Object.Destroy(artifactTrack.gameObject);
                if (!groupLayer && groupInk) Object.Destroy(groupInk);
            });
            return artifactTrack;
        }

        // 参数 item 为神器模板和配图。返回 void。显示初始数值并临时切换左侧说明布局，下一张恢复原排版。
        private void ShowArtifactReward(ArtifactArtCatalog.Entry item)
        {
            var template = item.template;
            rewardPainting.sprite = item.card;
            rewardInsignia.sprite = item.combatIcon;
            rewardCardName.text = template.Name;
            rewardAttack.SetText("{0}", template.AttackAt(0));
            rewardHealth.SetText("{0}", template.HealthAt(0));
            for (int i = 0; i < rewardGradeStars.Length; i++) rewardGradeStars[i].enabled = i < template.Stars;
            artifactTrack.gameObject.SetActive(true);

            // rect 为现有标题子节点，x、y 为距左上角的中心坐标，w、h 为设计宽高。返回 void，并登记还原操作。
            void Place(RectTransform rect, float x, float y, float w, float h)
            {
                var min = rect.anchorMin;
                var max = rect.anchorMax;
                var pivot = rect.pivot;
                var size = rect.sizeDelta;
                var position = rect.anchoredPosition;
                resetArtifactCaption += () =>
                {
                    if (!rect) return;
                    rect.anchorMin = min;
                    rect.anchorMax = max;
                    rect.pivot = pivot;
                    rect.sizeDelta = size;
                    rect.anchoredPosition = position;
                };
                rect.anchorMin = rect.anchorMax = Vector2.up;
                rect.pivot = Vector2.one * .5f;
                rect.sizeDelta = new Vector2(w, h);
                rect.anchoredPosition = new Vector2(x, -y);
            }

            var caption = view.Panel("revealCaption").transform;
            var type = view.Text("revealStars");
            var role = view.Text("revealLabel");
            var name = view.Text("revealName");
            var oldRoleColor = role.color;
            var oldRoleAlignment = role.alignment;
            var oldNameSize = name.fontSize;
            var oldTypeSize = type.fontSize;
            var oldTypeColor = type.color;
            var oldRoleSize = role.fontSize;
            var bolt = GroupImage(caption, "Bolt", view.Image("revealBolt").sprite, 0, 0, 36, 40);
            bolt.preserveAspect = true;
            bolt.color = new Color32(251, 203, 45, 255);
            var hero = heroes.Values.FirstOrDefault(h => h.heroClass == template.HeroClass);
            var symbol = GroupImage(caption, "Profession", hero?.role, 0, 0, 49, 49);
            symbol.enabled = hero != null;
            symbol.preserveAspect = true;
            resetArtifactCaption += () =>
            {
                if (bolt) { bolt.gameObject.SetActive(false); Object.Destroy(bolt.gameObject); }
                if (symbol) { symbol.gameObject.SetActive(false); Object.Destroy(symbol.gameObject); }
                if (!role) return;
                role.color = oldRoleColor;
                role.alignment = oldRoleAlignment;
                role.fontSize = oldRoleSize;
                name.fontSize = oldNameSize;
                type.fontSize = oldTypeSize;
                type.color = oldTypeColor;
            };
            Place(bolt.rectTransform, 69, 57, 36, 40);
            Place(type.rectTransform, 342, 57, 494, 53);
            type.text = locale.Resolve("home.artifacts.rarity" + template.Stars);
            type.fontSize = 29;
            type.color = template.Stars switch
            {
                5 => new Color32(250, 121, 70, 255),
                4 => new Color32(225, 124, 233, 255),
                _ => new Color32(109, 175, 239, 255)
            };
            Place(name.rectTransform, 400, 129, 702, 78);
            name.fontSize = 58;
            Place(view.Items("revealGrade"), 145, 198, 189, 44);
            Place(symbol.rectTransform, 72, 261, 49, 49);
            Place(role.rectTransform, hero != null ? 340 : 291, 261, 480, 56);
            role.alignment = TextAlignmentOptions.MidlineLeft;
            role.color = new Color32(204, 204, 204, 255);
            role.fontSize = 30;
            role.text = hero == null ? L("wish.all_classes") : GameText.Format(locale, "home.artifacts.class_only",
                template.HeroClass == "thief" ? L("reveal.artifactThief") : L("reveal.role." + template.HeroClass));
            Place((RectTransform)view.Button("revealDetails").transform, 211, 340, 332, 76);
            var arrow = view.Button("next").transform.GetChild(1).GetComponent<Image>();
            var oldArrowColor = arrow.color;
            resetArtifactCaption += () => { if (arrow) arrow.color = oldArrowColor; };
            arrow.color = new Color32(129, 193, 35, 255);
            Place((RectTransform)view.Panel("revealNew").transform, 334, 189, 90, 90);
        }
    }
}
