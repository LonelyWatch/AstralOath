using System;
using System.Collections.Generic;
using System.Linq;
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
        private sealed class ListOptions
        {
            public int order;
            public bool reversed;
            public readonly HashSet<int> stars = new HashSet<int>();
            public readonly bool[] options = new bool[4];
        }

        private readonly ListOptions bagOptions = new ListOptions { order = 2 }, pickerOptions = new ListOptions();
        private readonly string[] bagOptionKeys = { "hideLocked", "hideMax", "listOption1", "compact" };
        private Sprite checkPlate, checkMark;
        private readonly Image[] sortDirections = new Image[5];
        private BindingMap listOptionsView;
        private GameObject capacityNotice;
        private ListOptions CurrentOptions => pickerHero == null ? bagOptions : pickerOptions;
        private readonly string[] sortCaptionKeys = { "home.gear.singleSort", "arena.draft.filter.acquired",
            "home.hero_inventory.bag_grade", "arena.draft.filter.ability", "arena.draft.filter.name" };

        private void BindListOptions(BindingScope scope)
        {
            listOptionsView = ui.Get<BindingMap>("ListOptions");
            var mark = listOptionsView.Require<Image>("check3");
            checkMark = mark.sprite;
            checkPlate = mark.transform.parent.GetChild(mark.transform.GetSiblingIndex() - 1).GetComponent<Image>().sprite;
            capacityNotice = ui.Get<GameObject>("CapacityNotice");
            void Listen(GameButton button, Action action) => BindAction(scope, button, _ =>
            {
                action();
                return Task.CompletedTask;
            });
            foreach (var button in new[] { ui.Get<GameButton>("CapacityClick"), HeroControl<GameButton>("capacityClick") })
                Listen(button, () => panels.SetVisibleAsync(capacityNotice,true));
            foreach (string key in new[] { "CapacityOk", "CapacityDismiss" })
                Listen(ui.Get<GameButton>(key), () => panels.SetVisibleAsync(capacityNotice,false));
            Listen(listOptionsView.Require<GameButton>("dismiss"), () => panels.SetVisibleAsync(listOptionsView.gameObject,false));
            Listen(ui.Get<GameButton>("Sort"), OpenListOptions);
            Listen(HeroControl<GameButton>("sort"), OpenListOptions);
            for (int i = 0; i < 6; i++)
            {
                int stars = i == 0 ? 0 : 6 - i;
                Listen(listOptionsView.Require<GameButton>("rarity" + i), () =>
                {
                    if (stars == 0) CurrentOptions.stars.Clear();
                    else if (!CurrentOptions.stars.Add(stars)) CurrentOptions.stars.Remove(stars);
                    ApplyListOptions();
                });
            }
            for (int i = 0; i < 4; i++)
            {
                int option = i;
                Listen(listOptionsView.Require<GameButton>("option" + i), () =>
                {
                    CurrentOptions.options[option] = !CurrentOptions.options[option];
                    ApplyListOptions();
                });
            }
            for (int i = 0; i < sortCaptionKeys.Length; i++)
            {
                int index = i;
                var button = listOptionsView.Require<GameButton>("order" + i);
                var arrow = UnityEngine.Object.Instantiate(ui.Get<BindingMap>("SaleTools").Require<Image>("CmBtnSortingDown"),
                    button.transform, false);
                arrow.rectTransform.anchorMin = new Vector2(.715f,0);
                arrow.rectTransform.anchorMax = new Vector2(1,1);
                arrow.rectTransform.offsetMin = arrow.rectTransform.offsetMax = Vector2.zero;
                arrow.preserveAspect = true;
                sortDirections[i] = arrow;
                scope.Add(() =>
                {
                    if (!arrow) return;
                    if (Application.isPlaying) UnityEngine.Object.Destroy(arrow.gameObject);
                    else UnityEngine.Object.DestroyImmediate(arrow.gameObject);
                });
                Listen(button, () =>
                {
                    CurrentOptions.reversed = CurrentOptions.order == index && !CurrentOptions.reversed;
                    CurrentOptions.order = index;
                    ApplyListOptions();
                });
            }
            scope.Add(() => { if (capacityNotice) capacityNotice.SetActive(false); if (listOptionsView) listOptionsView.gameObject.SetActive(false); });
        }

        private bool CloseListOptions()
        {
            if (panels.IsOpen(capacityNotice)) _ = panels.SetVisibleAsync(capacityNotice,false);
            else if (listOptionsView && panels.IsOpen(listOptionsView.gameObject)) _ = panels.SetVisibleAsync(listOptionsView.gameObject,false);
            else return false;
            return true;
        }

        private void OpenListOptions()
        {
            _ = panels.SetVisibleAsync(listOptionsView.gameObject, true);
            PaintListOptions();
        }

        private void ApplyListOptions()
        {
            Refresh(true);
            PaintListOptions();
        }

        private void PaintListOptions()
        {
            var options = CurrentOptions;
            bool isBag = options == bagOptions;
            listOptionsView.GetComponent<ArtifactFilterLayout>().SetBagMode(isBag, options.options[3]);
            var white = ui.Get<Image>("DetailSkillActive").sprite;
            var black = ((Image)saleTools.Require<GameButton>("reset").targetGraphic).sprite;
            var panel = listOptionsView.Require<GameButton>("order0").transform.parent.GetComponent<Image>();
            panel.sprite = saleTools.Require<Image>("FilterMainBg").sprite;
            panel.type = Image.Type.Sliced;
            panel.pixelsPerUnitMultiplier = 3;
            panel.color = new Color32(247,247,247,255);
            for (int i = 0; i < 6; i++)
            {
                bool chosen = i == 0 ? options.stars.Count == 0 : options.stars.Contains(6 - i);
                var back = (Image)listOptionsView.Require<GameButton>("rarity" + i).targetGraphic;
                back.sprite = chosen ? white : black;
                var label = listOptionsView.Require<GameText>("rarity" + i + "Text");
                label.fontSize = 27;
                label.color = chosen ? Color.black : Color.white;
            }
            for (int i = 0; i < 4; i++)
            {
                var label = listOptionsView.Require<GameText>("option" + i + "Text");
                label.text = locale.Resolve(Prefix + (isBag ? bagOptionKeys[i] : "listOption" + i));
                var check = listOptionsView.Require<Image>("check" + i);
                check.enabled = options.options[i] || isBag && i == 3;
                label.color = options.options[i] ? Color.white : new Color32(127,136,146,255);
                label.fontSize = 25;
                if (i != 3) continue;
                var box = check.transform.parent.GetChild(check.transform.GetSiblingIndex() - 1).GetComponent<Image>();
                box.sprite = isBag ? saleTools.Require<Image>("FilterToggle").sprite : checkPlate;
                box.color = !isBag ? Color.white : options.options[i] ? new Color32(107,193,27,255) : new Color32(136,136,136,255);
                check.sprite = isBag ? saleTools.Require<Image>(options.options[i] ? "FilterToggleOn" : "FilterToggleOff").sprite : checkMark;
            }
            for (int i = 0; i < sortCaptionKeys.Length; i++)
            {
                bool chosen = options.order == i;
                var back = (Image)listOptionsView.Require<GameButton>("order" + i).targetGraphic;
                back.sprite = white;
                back.color = chosen ? Color.white : Color.clear;
                var label = listOptionsView.Require<GameText>("order" + i + "Text");
                label.alignment = TextAlignmentOptions.MidlineLeft;
                label.fontSize = 29;
                label.text = locale.Resolve(sortCaptionKeys[i]);
                sortDirections[i].enabled = chosen;
                if (chosen)
                    sortDirections[i].sprite = saleTools.Require<Image>(options.reversed ? "CmBtnSortingUp" : "CmBtnSortingDown").sprite;
                label.color = chosen ? Color.black : new Color32(206,206,206,255);
            }
        }

        private ArtifactInventoryItem[] OrderedArtifacts(IEnumerable<ArtifactInventoryItem> items, ListOptions options)
        {
            var filtered = items.Where(item =>
            {
                var template = art.Find(item.templateId).template;
                if (options == bagOptions)
                    return (options.stars.Count == 0 || options.stars.Contains(template.Stars)) &&
                        (!options.options[0] || !item.locked) &&
                        (!options.options[1] || item.level < 15 + item.limitBreaks * 3) &&
                        !options.options[2]; // No growth-bonus artifacts in the current combat catalog.
                return (options.stars.Count == 0 || options.stars.Contains(template.Stars)) &&
                    (!options.options[0] || !HasWearer(item)) && (!options.options[2] || template.HeroClass.Length == 0) &&
                    // The current catalog contains combat artifacts only; it has no growth bonus artifacts.
                    !options.options[1];
            });
            IEnumerable<ArtifactInventoryItem> ordered = options.order switch
            {
                1 => filtered.Reverse(), // The snapshot is ordered by persistent acquisition_order.
                // Keep the acquisition order within each grade in the bag, even after enhancing an item.
                2 when options == bagOptions => filtered.OrderByDescending(item => art.Find(item.templateId).template.Stars),
                2 => filtered.OrderByDescending(item => art.Find(item.templateId).template.Stars).ThenByDescending(item => item.level),
                3 => filtered.OrderByDescending(item => art.Find(item.templateId).template.AttackAt(item.level))
                    .ThenByDescending(item => art.Find(item.templateId).template.HealthAt(item.level)),
                4 => filtered.OrderBy(item => art.Find(item.templateId).template.Name, StringComparer.CurrentCulture),
                _ => filtered.OrderByDescending(item => item.level).ThenByDescending(item => art.Find(item.templateId).template.Stars)
            };
            return (options.reversed ? ordered.Reverse() : ordered).ToArray();
        }
    }
}
