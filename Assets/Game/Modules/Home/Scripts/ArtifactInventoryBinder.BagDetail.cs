using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    internal sealed partial class ArtifactInventoryBinder
    {
        private readonly Func<string, HeroInventoryItem> findWearer;
        private NotificationBadgeBinder detailBadge;
        private Sprite unlockedPlate;
        private string detailInstance;
        private bool bagStory;

        // Preserve the plain description for accessibility and highlight only the values
        // supplied by the template, never fixed thresholds or numbers in the story.
        private sealed class SkillInk : ITextPreprocessor
        {
            internal string Markup;
            public string PreprocessText(string text) => Markup ?? text;
        }

        private readonly SkillInk skillInk = new SkillInk();

        // A lock is a direct, idempotent write of the desired value. Keep it out of the
        // confirmation state so neither a refresh nor a rejected write can open a dialog.
        private async Task ToggleLockAsync(CancellationToken token)
        {
            if (busy || loading || failed || pending != null || selected == null) return;
            string id = selected.instanceId;
            bool desired = !selected.locked;
            var button = pickerHero == null ? ui.Action("lock") : HeroControl<GameButton>("lock");
            busy = true;
            button.interactable = ui.Action("sell").interactable = false;
            failure = null;
            try
            {
                ArtifactInventorySnapshot fresh;
                try
                {
                    fresh = await api.LockAsync(id, Guid.NewGuid().ToString("N"), desired, token);
                }
                catch (Exception error) when (error is System.IO.IOException or System.Net.Http.HttpRequestException)
                {
                    token.ThrowIfCancellationRequested();
                    // A timeout can arrive after commit. Read back once, never toggle again.
                    fresh = await fetch(token);
                }
                token.ThrowIfCancellationRequested();
                snapshot = fresh;
                unconfirmedProgressSnapshot = null;
                if (!fresh.artifacts.Any(item => item.instanceId == id && item.locked == desired))
                    failure = "action_failed";
                else if (button && button.isActiveAndEnabled)
                    GameUiFeedback.Play(button, GameUiFeedback.Sound.ItemLock);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                Debug.LogWarning("Unable to verify artifact lock: " + error.GetType().Name);
                failed = true;
                InvalidateEquippedProgress();
            }
            finally
            {
                busy = false;
                if (button) button.interactable = !failed;
            }
            if (token.IsCancellationRequested) return;
            Refresh(reset: false);
            onChanged();
        }

        // scope 管理背包详情页事件的生命周期。返回 void，绑定立绘、技能与背景标签以及操作按钮。
        private void BindBagDetail(BindingScope scope)
        {
            detailBadge = new NotificationBadgeBinder(ui.Get<BindingMap>("DetailBadge"));
            var lockPlate = (Image)ui.Action("lock").targetGraphic;
            unlockedPlate = lockPlate.sprite;
            lockPlate.pixelsPerUnitMultiplier = .72f;
            ((Image)ui.Action("sell").targetGraphic).pixelsPerUnitMultiplier = .65f;
            ui.Action("lock").KeepBrightnessWhenDisabled = true;
            var skill = ui.Get<GameText>("Skill");
            var layout = ui.Get<GameObject>("Detail").GetComponent<ArtifactDetailLayout>();
            layout.Frame.color = new Color32(187,206,240,255);
            layout.ZoomGlyph.color = new Color32(138,138,138,255);
            var wash = ui.Get<Image>("DetailPainting");
            // The sliced frame keeps its transparent perimeter at a fixed pixel width on every aspect ratio.
            // Fit the wash to that inner edge, independent of the clamped width of the bag detail.
            wash.rectTransform.SetParent(layout.Frame.rectTransform, false);
            wash.rectTransform.anchorMin = Vector2.zero;
            wash.rectTransform.anchorMax = Vector2.one;
            float pixels = layout.Frame.pixelsPerUnit * layout.Frame.pixelsPerUnitMultiplier;
            wash.rectTransform.offsetMin = new Vector2(35,40) / pixels;
            wash.rectTransform.offsetMax = new Vector2(-35,-35) / pixels;
            wash.color = new Color32(90,97,100,48);
            ui.Get<Image>("Portrait").color = new Color32(245,245,245,255);
            ui.Get<GameText>("DetailGrade").fontSize = 22;
            ui.Get<GameText>("Title").fontSize = 26;
            var level = ui.Get<GameText>("Level");
            level.textPreprocessor = ArtifactRankInk.Instance;
            var prefix = level.GetComponentInChildren<Image>(true);
            level.margin = new Vector4(prefix.rectTransform.sizeDelta.x + 2f, 0, 0, 0);
            level.characterSpacing = 1f;
            layout.AttackHeading.fontSize = layout.HealthHeading.fontSize = 28;
            layout.AttackHeading.color = layout.HealthHeading.color = new Color32(131,131,131,255);
            ui.Get<GameText>("Attack").fontSize = ui.Get<GameText>("Health").fontSize = 30;
            foreach (string tab in new[] { "DetailSkill", "DetailStory" })
            {
                var caption = ui.Get<GameText>(tab + "Label");
                caption.fontSize = caption.fontSizeMax = 26;
                caption.fontSizeMin = 18;
                caption.enableAutoSizing = true;
                ui.Get<GameButton>(tab + "Tab").targetGraphic.color = new Color(0,0,0,.4f);
            }
            skill.fontSize = 25;
            skill.lineSpacing = 3;
            skill.color = new Color32(234,234,234,255);
            skill.textPreprocessor = skillInk;
            scope.Add(() => { if (skill && skill.textPreprocessor == skillInk) skill.textPreprocessor = null; });
            foreach (var action in new[] { ui.Action("unequip"), ui.Get<GameButton>("Change"), ui.Action("enhance") })
            {
                var cell = action.GetComponent<LayoutElement>();
                cell.preferredWidth = cell.minWidth = 0;
                cell.flexibleWidth = action == ui.Action("enhance") ? 1.4f : 1;
                var label = action.GetComponentInChildren<GameText>(true);
                // These three actions have no inline icon or price. The nested caption
                // layout otherwise retains the previous button width for a resize pass.
                // Stretch the text with its parent even when the canvas changes camera.
                label.GetComponent<LayoutElement>().ignoreLayout = true;
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
                label.fontSize = action == ui.Action("enhance") ? 26 : 27;
                label.alignment = TextAlignmentOptions.Midline;
                if (action != ui.Action("enhance")) label.fontStyle = FontStyles.Normal;
                label.enableWordWrapping = false;
                label.margin = Vector4.zero;
            }
            void Hook(string key, Action action) => BindAction(scope, ui.Get<GameButton>(key), _ =>
            {
                if (!busy && pending == null && selected != null) action();
                return Task.CompletedTask;
            });
            Hook("DetailZoom", OpenArtifactPainting);
            Hook("Change", () => OpenReplacementFromBag(findWearer?.Invoke(selected.heroInstanceId), selected));
            Hook("DetailSkillTab", () => SelectBagDetailTab(false));
            Hook("DetailStoryTab", () => SelectBagDetailTab(true));
        }

        private void SelectBagDetailTab(bool showStory)
        {
            if (bagStory == showStory) return;
            bagStory = showStory;
            DrawBagDescription(art.Find(selected.templateId));
            ResetBagDescriptionScroll();
        }

        private void ResetBagDescriptionScroll()
        {
            var scroll = ui.Get<ScrollRect>("DescriptionScroll");
            scroll.StopMovement();
            scroll.content.anchoredPosition = Vector2.zero;
        }

        private void PaintBagDetail(ArtifactArtCatalog.Entry entry)
        {
            SetImage(ui.Get<Image>("DetailPainting"), entry.card);
            if (detailInstance != selected.instanceId)
            {
                detailInstance = selected.instanceId;
                bagStory = false;
                ResetBagDescriptionScroll();
            }
            var grade = ui.Get<GameText>("DetailGrade");
            grade.text = locale.Resolve(Prefix + "rarity" + entry.template.Stars);
            grade.color = entry.template.Stars == 5 ? new Color32(250,121,70,255) : entry.template.Stars == 4
                ? new Color32(225,124,233,255) : new Color32(90,149,208,255);
            SetImage(ui.Get<Image>("DetailEmblem"), entry.combatIcon);
            detailBadge.Set(false, selected.level, 15 + 3 * selected.limitBreaks);
            ui.Get<GameObject>("DetailWearerFrame").SetActive(HasWearer(selected));
            heroPortrait?.Invoke(ui.Get<Image>("DetailWearer"),HasWearer(selected)?selected.heroInstanceId:null);
            int role = Array.IndexOf(FilterClasses, entry.template.HeroClass);
            SetImage(ui.Get<Image>("DetailClass"), role > 1 ? classIcons[role] : null);
            var icon = ui.Get<Image>(selected.locked ? "LockOn" : "LockOff");
            icon.color = selected.locked ? Color.black : new Color32(134,134,134,255);
            ui.Get<Image>("LockOn").enabled = selected.locked;
            ui.Get<Image>("LockOff").enabled = !selected.locked;
            var lockPlate = (Image)ui.Action("lock").targetGraphic;
            lockPlate.sprite = selected.locked ? ui.Get<Image>("DetailSkillActive").sprite : unlockedPlate;
            lockPlate.color = selected.locked ? Color.white : new Color32(130,136,147,239);
            // Let GameButton dim the bin once. Double tinting made it disappear on equipped artifacts.
            bool canSell = CanSell(selected);
            ui.Action("sell").targetGraphic.color = canSell ? new Color32(130,136,147,239) : new Color32(132,142,155,170);
            ui.Get<Image>("SellGlyph").color = canSell ? new Color32(132,132,132,255) : new Color32(110,118,130,255);
            var change = ui.Get<GameButton>("Change");
            change.gameObject.SetActive(!organizing && pickerHero == null);
            change.interactable = HasWearer(selected) && !busy;
            Color actionText = HasWearer(selected) ? Color.white : new Color32(222,222,222,255);
            ui.ActionLabel("unequip").color = actionText;
            change.GetComponentInChildren<GameText>(true).color = actionText;
            DrawBagDescription(entry);
        }

        private void DrawBagDescription(ArtifactArtCatalog.Entry entry)
        {
            var text = ui.Get<GameText>("Skill");
            var plain = bagStory ? ArtifactStory(selected) : entry.template.DescriptionAt(selected.level);
            if (text.text != plain || (skillInk.Markup == null) != bagStory)
            {
                skillInk.Markup = bagStory ? null : entry.template.FormatDescription(selected.level,
                    Regex.Replace(entry.template.Description, @"\{[01]\}%?", "<color=#FFAA27>$0</color>"));
                text.richText = !bagStory;
                text.text = plain;
            }
            ui.Get<Image>("DetailSkillActive").enabled = !bagStory;
            ui.Get<Image>("DetailStoryActive").enabled = bagStory;
            Color inactive = new Color32(86,86,86,255);
            ui.Get<GameText>("DetailSkillLabel").color = bagStory ? inactive : Color.black;
            ui.Get<Image>("DetailSkillGlyph").color = bagStory ? inactive : Color.black;
            ui.Get<GameText>("DetailStoryLabel").color = bagStory ? Color.black : inactive;
        }
    }
}
