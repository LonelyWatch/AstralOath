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

        private void BindBagDetail(BindingScope scope)
        {
            detailBadge = new NotificationBadgeBinder(ui.Get<BindingMap>("DetailBadge"));
            unlockedPlate = (ui.Action("lock").targetGraphic as Image).sprite;
            var skill = ui.Get<GameText>("Skill");
            skill.textPreprocessor = skillInk;
            scope.Add(() => { if (skill && skill.textPreprocessor == skillInk) skill.textPreprocessor = null; });
            foreach (var action in new[] { ui.Action("unequip"), ui.Get<GameButton>("Change"), ui.Action("enhance") })
            {
                var cell = action.GetComponent<LayoutElement>();
                cell.preferredWidth = cell.minWidth = 0;
                cell.flexibleWidth = action == ui.Action("enhance") ? 1.4f : 1;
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
                ? new Color32(225,124,233,255) : new Color32(109,175,239,255);
            SetImage(ui.Get<Image>("DetailEmblem"), entry.combatIcon);
            detailBadge.Set(false, selected.level, 15 + 3 * selected.limitBreaks);
            ui.Get<GameObject>("DetailWearerFrame").SetActive(HasWearer(selected));
            heroPortrait?.Invoke(ui.Get<Image>("DetailWearer"),HasWearer(selected)?selected.heroInstanceId:null);
            int role = Array.IndexOf(FilterClasses, entry.template.HeroClass);
            SetImage(ui.Get<Image>("DetailClass"), role > 0 ? classIcons[role] : null);
            var icon = ui.Get<Image>(selected.locked ? "LockOn" : "LockOff");
            icon.color = selected.locked ? Color.black : new Color32(145,148,151,255);
            ui.Get<Image>("LockOn").enabled = selected.locked;
            ui.Get<Image>("LockOff").enabled = !selected.locked;
            ((Image)ui.Action("lock").targetGraphic).sprite = selected.locked ? ui.Get<Image>("DetailSkillActive").sprite : unlockedPlate;
            ui.Get<Image>("SellGlyph").color = selected.locked || HasWearer(selected)
                ? new Color32(116,128,141,130) : new Color32(153,154,156,255);
            var change = ui.Get<GameButton>("Change");
            change.gameObject.SetActive(!organizing && pickerHero == null);
            change.interactable = HasWearer(selected) && !busy;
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
            ui.Get<GameText>("DetailSkillLabel").color = bagStory ? Color.gray : Color.black;
            ui.Get<Image>("DetailSkillGlyph").color = bagStory ? Color.gray : Color.black;
            ui.Get<GameText>("DetailStoryLabel").color = bagStory ? Color.black : Color.gray;
        }
    }
}
