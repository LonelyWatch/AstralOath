using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Summon
{
    internal static class SummonResultCard
    {
        private static readonly string[] Elements = { "fire", "ice", "wind", "light", "dark" };

        // Slot order and the staggered three-column layout follow wnd/gacha_summary.csb.
        private static readonly Vector2[] TenSlots =
        {
            new Vector2(.386f, .313f),
            new Vector2(.386f, .485f),
            new Vector2(.135f, .399f),
            new Vector2(.638f, .399f),
            new Vector2(.386f, .143f),
            new Vector2(.386f, .666f),
            new Vector2(.135f, .225f),
            new Vector2(.638f, .225f),
            new Vector2(.135f, .575f),
            new Vector2(.638f, .575f)
        };

        // 给结果卡统一加字边与星级描边。template 是 BindingMap 类型的运行时卡片模板，owner 是管理窗口资源的 BindingScope。
        // 返回 void，所有结果卡共享一份独立的 TMP 材质，关闭窗口时释放，避免改变其他界面的字体。
        internal static void BindStyle(BindingMap template, BindingScope owner)
        {
            var label = template.Require<GameText>("name");
            var original = label.fontSharedMaterial;
            var ink = new Material(original) { name = "SummonResultInk", hideFlags = HideFlags.DontSave };
            ink.EnableKeyword("OUTLINE_ON");
            ink.SetColor("_OutlineColor", new Color(0,0,0,.64f));
            // 边框占用部分字面，补回白色笔画宽度，保证亮底和深底都可读。
            ink.SetFloat("_FaceDilate", .21f);
            ink.SetFloat("_OutlineWidth", .14f);
            ink.EnableKeyword("UNDERLAY_ON");
            ink.SetColor("_UnderlayColor", new Color(0, 0, 0, .5f));
            ink.SetFloat("_UnderlayOffsetX", .07f);
            ink.SetFloat("_UnderlayOffsetY", -.5f);
            ink.SetFloat("_UnderlayDilate", .06f);
            ink.SetFloat("_UnderlaySoftness", .12f);
            label.fontSharedMaterial = ink;
            label.fontSize = 28f;
            owner.Add(() =>
            {
                if (label && label.fontSharedMaterial == ink) label.fontSharedMaterial = original;
                if (Application.isPlaying) Object.Destroy(ink);
                else Object.DestroyImmediate(ink);
            });

            foreach (string prefix in new[] { "star", "badgeStar" })
            {
                for (int i = 0; i < 6; ++i)
                {
                    var star = template.Require<Image>(prefix + i);
                    if (!star.TryGetComponent<Outline>(out var border))
                        border = star.gameObject.AddComponent<Outline>();
                    border.effectColor = new Color(0, 0, 0, .56f);
                    border.effectDistance = prefix == "star" ? new Vector2(.88f, -.88f) : new Vector2(.67f, -.67f);
                }
            }
        }

        internal static void Place(RectTransform row, int position, int count)
        {
            Vector2 slot = count == 1 ? new Vector2(.386f, .431f) : TenSlots[position - 1];
            Place(row, slot.x, slot.y, .229f, .139f);
        }

        // 填充卡片。row 是 BindingMap 组件表，reward 是 SummonReward 回执项，name 为 string 本地化名称，
        // hero 和 artifact 分别是 HomeHeroArt.Hero 英雄与 ArtifactArtCatalog.Entry 神器资料，images 是 HeroArtImages 立绘服务。返回 void。
        internal static void Present(BindingMap row, SummonReward reward, string name,
            HomeHeroArt.Hero hero, ArtifactArtCatalog.Entry artifact, HeroArtImages images)
        {
            bool isArtifact = reward.kind == "artifact";
            string element = hero?.elementId;
            foreach (string option in Elements)
            {
                bool visible = !isArtifact && option == element;
                row.Require<Image>("background_" + option).enabled = visible;
                row.Require<Image>("frame_" + option).enabled = visible;
            }

            row.Require<GameObject>("artifact").SetActive(isArtifact);
            var heroArtwork = row.Require<Image>("icon");
            var artifactArtwork = row.Require<Image>("artifactArtwork");
            // gacha_unit_bar.csb scales face_l by 1.1 on the 720-high canvas.
            images.Sprite(heroArtwork,isArtifact?null:hero?.id,CharacterSpriteUse.Card,
                image=>image.rectTransform.sizeDelta=image.sprite.rect.size * (1.1f * 1080f / 720f));
            SetImage(artifactArtwork, artifact?.portrait);
            SetImage(row.Require<Image>("artifactBadge"), artifact?.combatIcon);
            var elementIcon = row.Require<Image>("element");
            SetImage(elementIcon, hero != null && hero.cardElement ? hero.cardElement : hero?.element);
            if (!isArtifact) Place(elementIcon.rectTransform, .104f, .036f, .119f, .350f);
            SetImage(row.Require<Image>("role"), hero?.role);

            var emblem = row.Require<Image>("artifactBadge").rectTransform;
            var field = (RectTransform)emblem.parent;
            float badgeCenter = field.pivot.x + (emblem.localPosition.x + emblem.rect.center.x * emblem.localScale.x) / field.rect.width;
            row.Require<Image>("new").enabled = reward.isNew;
            row.Require<Image>("storage").enabled = reward.inStorage;
            for (int i = 0; i < 6; ++i)
            {
                var star = row.Require<Image>("star" + i);
                star.enabled = i < reward.stars;
                Place(star.rectTransform, (isArtifact ? .332f : .041f) + i * .055f,
                    isArtifact ? .292f : .382f, .076f, .259f);
                var badgeStar = row.Require<Image>("badgeStar" + i);
                badgeStar.enabled = isArtifact && i < reward.stars;
                Place(badgeStar.rectTransform, badgeCenter - (reward.stars - 1) * .021f - .03f + i * .042f,
                    .879f, .060f, .176f);
            }
            var label = row.Require<GameText>("name");
            label.text = name;
            Place(label.rectTransform, isArtifact ? .332f : .032f, .594f, isArtifact ? .651f : .951f, .295f);
        }

        /// <summary>只用单卡回执构造折算明细。位置按 180×52 的结果卡比例计算，原卡按钮仍接收点击。</summary>
        /// <param name="row">BindingMap，原卡片的绑定表。</param>
        /// <param name="reward">SummonReward，这次抽取的单卡记录。</param>
        /// <param name="art">SummonPresentation，已绑定的材料图标。</param>
        /// <returns>CanvasGroup，等待蓝色勾边结束后显示的收益行。未折算及无明细的旧卡返回空。</returns>
        internal static CanvasGroup ConversionBenefits(BindingMap row, SummonReward reward, SummonPresentation art)
        {
            var detail = reward.conversion;
            if (!reward.converted || detail == null) return null;
            var line = new GameObject("ConversionBenefits", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<CanvasGroup>();
            line.gameObject.layer = row.gameObject.layer;
            line.transform.SetParent(row.transform, false);
            Place((RectTransform)line.transform, 0, 0, 1, 1);
            line.alpha = 0f;
            line.interactable = line.blocksRaycasts = false;
            var style = row.Require<GameText>("name");
            if (reward.kind == "hero")
            {
                Add(art.conversionSilver, detail.silverTransmitStones, 11, 65);
                var flower = detail.flowerId switch
                {
                    "ma_elemental_1" => art.conversionFlower1,
                    "ma_elemental_2" => art.conversionFlower2,
                    _ => null
                };
                Add(flower, detail.flowers, 65, 127);
            }
            else Add(art.groupPowder, detail.powder, 70, 127);
            Add(art.groupGold, detail.gold, 127, 179);
            return line;

            // sprite 为物品精灵，amount 为实际进账数量，left 和 right 是该列在参考卡上的左右像素。返回 void。
            void Add(Sprite sprite, int amount, float left, float right)
            {
                if (!sprite || amount <= 0) return;
                var icon = new GameObject("Material", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                icon.gameObject.layer = line.gameObject.layer;
                icon.transform.SetParent(line.transform, false);
                icon.sprite = sprite;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                Place(icon.rectTransform, left / 180f, 18.5f / 52f, 15f / 180f, 15f / 52f);
                var label = new GameObject("Amount", typeof(RectTransform), typeof(GameText)).GetComponent<GameText>();
                label.gameObject.layer = line.gameObject.layer;
                label.transform.SetParent(line.transform, false);
                label.raycastTarget = false;
                label.font = style.font;
                label.fontSharedMaterial = style.fontSharedMaterial;
                label.color = Color.white;
                label.alignment = TMPro.TextAlignmentOptions.Left;
                label.enableWordWrapping = false;
                label.fontSize = label.fontSizeMax = ((RectTransform)line.transform).rect.height * .213f;
                label.fontSizeMin = label.fontSize * .56f;
                label.enableAutoSizing = true;
                label.text = "+" + amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
                Place(label.rectTransform, (left + 20) / 180f, .26f, (right - left - 20) / 180f, .48f);
            }
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            var parent=(RectTransform)rect.parent;
            if(!parent||parent.rect.width<=0||parent.rect.height<=0)throw new System.InvalidOperationException("Summon card placement requires a positive actual parent.");
            var min=new Vector2(x,1-y-height);var max=new Vector2(x+width,1-y);
            var size=Vector2.Scale(max-min,parent.rect.size);var point=Vector2.Scale(min+Vector2.Scale(max-min,rect.pivot)-Vector2.one*.5f,parent.rect.size);
            rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=size;rect.anchoredPosition=point;
        }

        private static void SetImage(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.enabled = sprite;
        }
    }
}
