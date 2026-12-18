using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        private string GuaranteeHint(SummonBanner banner, bool confirmation = false)
        {
            if (banner == null || banner.guaranteeAfter <= 0) return "";
            int left = Math.Max(0, banner.guaranteeAfter - banner.misses);
            int count = banner.featuredHeroes?.Length ?? 0;
            if (count <= 1 && banner.payment == SummonBanner.MysticMedals)
            {
                if (left == 0) return L("mystic_ready");
                var target = banner.entries?.FirstOrDefault(e => e.kind == "hero" && e.featured);
                if (!confirmation && target != null && IsMoonlight(target))
                    return F("mystic_remaining", target.stars, left);
                return F("mystic_confirm", left);
            }
            if (count <= 1)
            {
                string id = banner.featuredHeroes?.FirstOrDefault()?.heroId ?? banner.featuredHero;
                if (confirmation || string.IsNullOrEmpty(id)) return F("remaining", left);
                var hero = Name("hero", id);
                return left == 0 ? F("pickup_ready", hero) : F("pickup_left", hero, left);
            }
            return left == 0 ? F("shared_ready", count) : F("shared_remaining", count, left);
        }

        private void ShowRepeatGuarantee(SummonBanner banner)
        {
            string id = banner?.featuredHeroes?.FirstOrDefault()?.heroId ?? banner?.featuredHero;
            bool show = banner != null && banner.payment != SummonBanner.MysticMedals && banner.guaranteeAfter > 0 &&
                (banner.featuredHeroes?.Length ?? 0) <= 1 && !string.IsNullOrEmpty(id);
            view.Panel("resultHint").SetActive(show);
            if (!show) return;
            string hero = Name("hero", id);
            int left = Math.Max(0, banner.guaranteeAfter - banner.misses);
            view.Text("resultPickup").text = F("repeat_title", hero);
            view.Text("resultGuarantee").text = left == 0 ? F("repeat_ready", hero) : F("repeat_left", hero, left);
        }

        private string[] PickupNotices(SummonBanner banner)
        {
            var members = banner.featuredHeroes;
            string names = members?.Length > 0 ? string.Join("、", members.Select(member => Name("hero", member.heroId)))
                : string.IsNullOrEmpty(banner.featuredHero) ? "" : Name("hero", banner.featuredHero);
            return new[]
            {
                names.Length == 0 ? "" : F("info.pickup1", names),
                string.IsNullOrEmpty(banner.featuredArtifact) ? "" : F("info.pickup2", Name("artifact", banner.featuredArtifact)),
                banner.guaranteeAfter <= 0 ? "" : F(members?.Length > 1 ? "info.shared_pity" : "info.pity", banner.guaranteeAfter),
                L("info.pickup4")
            };
        }

        private Task InspectPickup(bool hero, CancellationToken token)
        {
            if (openOverlay || !view.Panel("mainPage").activeInHierarchy) return Task.CompletedTask;
            var id = hero ? CurrentFeature?.heroId ?? Banner?.featuredHero : Banner?.featuredArtifact;
            if (string.IsNullOrEmpty(id) || OpenInformation == null) return Task.CompletedTask;
            if (!hero && view.Group("featuredOfferLayer").alpha < .1f) return Task.CompletedTask;
            return OpenInformation(hero, id, token);
        }

        private bool HasPickupCards => Banner != null && Banner.payment != SummonBanner.MysticMedals &&
            !Banner.usesWishlist && Banner.featuredHeroes?.Length is not > 1 &&
            !string.IsNullOrEmpty(Banner.featuredHero) && heroes.ContainsKey(Banner.featuredHero);

        private Task InspectRateCard(bool hero, CancellationToken token)
        {
            if (!HasPickupCards || OpenInformation == null) return Task.CompletedTask;
            var id = hero ? Banner.featuredHero : Banner.featuredArtifact;
            return string.IsNullOrEmpty(id) ? Task.CompletedTask : OpenInformation(hero, id, token);
        }

        private async Task PreviewRateSkill(CancellationToken token)
        {
            var preview = featuredSkill;
            if (preview == null || !HasPickupCards) return;
            await layers.BackAsync(() => ClosePanel(token));
            if (!token.IsCancellationRequested && !openOverlay && preview == featuredSkill) preview.ReplayCast();
        }

        private void ShowPickupCards()
        {
            var hero = heroes[Banner.featuredHero];
            images.Thumb(view.Image("infoHeroIcon"), hero.id);
            SetImage(view.Image("infoRole"), hero.role);
            SetImage(view.Image("infoElement"), hero.cardElement ?? hero.element);
            view.Text("infoHeroName").text = hero.name;
            view.Text("infoPreviewLabel").text = L("info.preview");
            view.Button("infoPreview").gameObject.SetActive(featuredSkill != null);
            var item = string.IsNullOrEmpty(Banner.featuredArtifact) ? null : artifactArt.Find(Banner.featuredArtifact);
            view.Button("infoArtifactInspect").gameObject.SetActive(item != null);
            if (item != null)
            {
                SetImage(view.Image("infoArtifactIcon"), item.combatIcon);
                view.Text("infoArtifactName").text = item.template.Name;
            }
            var grade = Banner.entries?.FirstOrDefault(e => e.kind == "hero" && e.templateId == hero.id)?.stars
                ?? hero.growth?.nativeStars ?? 5;
            for (int i = 0; i < 6; i++)
            {
                view.Panel("infoHeroStar" + i).SetActive(i < grade);
                view.Panel("infoArtifactStar" + i).SetActive(item != null && i < item.template.Stars);
            }
        }

        private Task ShowInfo()
        {
            var banner = Banner;
            if (banner == null) return Task.CompletedTask;
            ShowPanel("infoPanel");
            bool wishes = banner.usesWishlist;
            view.Text("infoNoteTitle").text = L(wishes ? "info.covenant_notes" : "info.pickup_notes");
            string[] notices = wishes ? new[] { L("info.wish1"), L("info.wish2"), L("info.wish3"), L("info.wish4") }
                : PickupNotices(banner);
            float y = ((RectTransform)view.Text("infoNote0").transform.parent).anchoredPosition.y;
            for (int index = 0; index < notices.Length; ++index)
            {
                var label = view.Text("infoNote" + index);
                label.text = notices[index];
                var line = (RectTransform)label.transform.parent;
                line.gameObject.SetActive(notices[index].Length > 0);
                if (!line.gameObject.activeSelf) continue;
                line.anchoredPosition = new Vector2(line.anchoredPosition.x, y);
                y -= line.rect.height;
                if (index != 0) continue;
                // Keep the icon on the first line and reserve space for all following notices.
                label.enableWordWrapping = true;
                var rect = label.rectTransform;
                float height = Mathf.Clamp(label.preferredHeight, line.rect.height,
                    ((RectTransform)line.parent).rect.height - 4 * line.rect.height);
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, (line.rect.height - height) * .5f);
                y -= height - line.rect.height;
            }
            var pickup = HasPickupCards;
            view.LayoutRates(pickup, L(pickup && banner.guaranteeAfter > 0 ? "info.guarantee" : "info.notes"));
            if (pickup) ShowPickupCards();
            return ShowRateTab(pickup);
        }

        private Task ShowRateTab(bool rates)
        {
            view.Panel("infoRatesTabSelected").SetActive(rates);
            view.Panel("infoNotesTabSelected").SetActive(!rates);
            view.Panel("infoNotes").SetActive(!rates);
            view.Panel("infoRates").SetActive(rates);
            if (!rates) return Task.CompletedTask;
            var entries = Banner.entries ?? Array.Empty<SummonEntry>();
            var totalWeight = entries.Sum(entry => (long)entry.weight);
            var heroGroups = entries.Where(entry => entry.kind == "hero").GroupBy(entry =>
                (Moonlight: IsMoonlight(entry), Stars: entry.stars)).ToArray();
            var artifactGroups = entries.Where(entry => entry.kind == "artifact").GroupBy(entry =>
                (Moonlight: false, Stars: entry.stars)).ToArray();
            // Keep the two item breakdowns on a common baseline, including when their grade counts differ.
            int gradeRows = Math.Max(heroGroups.Length, artifactGroups.Length);
            float heroHeight = DrawProbabilityColumn("Hero", "hero", heroGroups, gradeRows, totalWeight);
            float artifactHeight = DrawProbabilityColumn("Artifact", "artifact", artifactGroups, gradeRows, totalWeight);
            var header = view.Panel("infoPickup");
            var extra = header.activeSelf ? ((RectTransform)header.transform).rect.height : 0;
            view.Items("infoItems").SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                extra + Mathf.Max(heroHeight, artifactHeight));
            var scroll = view.Panel("infoRates").GetComponent<ScrollRect>();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1;
            return Task.CompletedTask;
        }

        private bool IsMoonlight(SummonEntry entry) => heroes.TryGetValue(entry.templateId, out var art)
            && art.elementId is "light" or "dark";

        private float DrawProbabilityColumn(string key, string kind,
            IGrouping<(bool Moonlight, int Stars), SummonEntry>[] groups, int gradeRows, long totalWeight)
        {
            string columnKey = "info" + key + "Column";
            Clear(columnKey);
            var column = view.Items(columnKey);
            var template = view.Panel("infoRowTemplate");
            string displayKind = L("entry." + kind);
            groups = groups.OrderBy(group => group.Key.Moonlight).ThenByDescending(group => group.Key.Stars).ToArray();
            string Percent(long weight) => (totalWeight > 0 ? 100m * weight / totalWeight : 0m)
                .ToString("0.#####", CultureInfo.InvariantCulture) + "%";
            string Grade((bool Moonlight, int Stars) group) => F("info.stars", group.Stars, group.Moonlight ? L("info.moonlight") : displayKind);
            view.Text("info" + key + "Total").text = F("info.total", displayKind,
                Percent(groups.SelectMany(group => group).Sum(entry => (long)entry.weight)));
            const float scale = 1.5f;
            float y = 0;
            void Row(string name, string value, float height, string id = null, bool divider = false)
            {
                var instance = UnityEngine.Object.Instantiate(template, column, false);
                var rect = (RectTransform)instance.transform;
                rect.sizeDelta = new Vector2(0, height * scale);
                rect.anchoredPosition = new Vector2(0, -y * scale);
                var map = instance.GetComponent<BindingMap>();
                var label = map.Require<GameText>("name");
                var rate = map.Require<GameText>("detail");
                label.text = name;
                rate.text = value;
                bool item = !string.IsNullOrEmpty(id);
                var inspect = instance.GetComponent<GameButton>();
                inspect.enabled = inspect.image.raycastTarget = item && OpenInformation != null;
                if (inspect.enabled)
                    inspect.Bind(screen, token => OpenInformation(kind == "hero", id, token));
                label.color = rate.color = item ? new Color32(166, 204, 210, 148) : Color.white;
                map.Require<Image>("divider").enabled = divider;
                instance.SetActive(true);
                y += height;
            }
            foreach (var group in groups)
                Row(Grade(group.Key), Percent(group.Sum(entry => (long)entry.weight)), 30);
            y = gradeRows * 30;
            Row("", "", 8, divider: true);
            foreach (var group in groups)
            {
                Row(Grade(group.Key), "", 23);
                foreach (var entry in group.OrderByDescending(entry => entry.featured).ThenBy(entry => entry.templateId, StringComparer.Ordinal))
                    Row(Name(kind, entry.templateId), Percent(entry.weight), 23, entry.templateId);
            }
            return (98f + y) * scale;
        }
    }
}
