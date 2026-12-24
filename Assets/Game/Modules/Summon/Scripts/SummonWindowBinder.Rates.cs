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
            if (banner == null) return "";
            if (IsGalaxy(banner))
                return HasBonus(banner) ? L("galaxy_ready")
                    : F("galaxy_remaining", Math.Max(0, banner.bonusAfter - banner.bonusProgress));
            if (banner.guaranteeAfter <= 0) return "";
            int left = Math.Max(0, banner.guaranteeAfter - banner.misses);
            int count = banner.featuredHeroes?.Length ?? 0;
            if (banner.payment == SummonBanner.MysticMedals && (HasSelection(banner) || count <= 1))
            {
                if (left == 0) return L("mystic_ready");
                if (confirmation) return F("mystic_confirm", left);
                if (HasSelection(banner)) return F("mystic_remaining", banner.guaranteeStars, left);
                var target = banner.entries?.FirstOrDefault(e => e.kind == "hero" && e.featured);
                if (target != null && IsMoonlight(target))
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
            if (banner.group != null)
                return new[] { L("group.rule1"), L("group.rule2"), L("group.rule3"), L("group.rule4") };
            if (IsGalaxy(banner))
                return new[]
                {
                    F("info.galaxy_cost", banner.bookmarksPerDraw),
                    F("info.galaxy_cycle", banner.bonusAfter),
                    GalaxyChances("info.galaxy_normal", banner.entries),
                    GalaxyChances("info.galaxy_bonus", banner.bonusEntries)
                };
            if (HasSelection(banner))
            {
                return new[]
                {
                    MysticChance(banner, banner.selectedFive, 5, banner.fiveGuaranteeAfter, banner.fiveMisses),
                    MysticChance(banner, banner.selectedFour, 4, banner.fourGuaranteeAfter, banner.fourMisses),
                    F("info.mystic_target", banner.guaranteeStars, Name("hero", ActiveTarget(banner))),
                    L("info.mystic_count")
                };
            }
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

        private static string Percent(long weight, long total) => (total > 0 ? 100m * weight / total : 0m)
            .ToString("0.#####", CultureInfo.InvariantCulture) + "%";

        private string MysticChance(SummonBanner banner, string id, int stars, int threshold, int misses)
        {
            var up = banner.entries?.FirstOrDefault(entry => entry.kind == "hero" && entry.featured &&
                entry.stars == stars && entry.templateId == id);
            if (up == null) return "";
            var chance = Percent(up.weight, banner.entries.Sum(entry => (long)entry.weight));
            return F("info.mystic_up", stars, Name("hero", id), chance, Math.Max(0, threshold - misses));
        }

        private string GalaxyChances(string key, SummonEntry[] entries)
        {
            if (entries == null || entries.Length == 0) return "";
            long total = entries.Sum(entry => (long)entry.weight);
            var grades = entries.GroupBy(entry => entry.stars).OrderByDescending(group => group.Key)
                .Select(group => F("info.galaxy_grade", group.Key, Percent(group.Sum(entry => (long)entry.weight), total)));
            return F("info.galaxy_chance", L(key), string.Join("、", grades));
        }

        private Task InspectPickupArtifact(CancellationToken token)
        {
            if (openOverlay || !view.Panel("mainPage").activeInHierarchy) return Task.CompletedTask;
            var id = Banner?.featuredArtifact;
            if (string.IsNullOrEmpty(id) || OpenInformation == null) return Task.CompletedTask;
            if (view.Group("featuredOfferLayer").alpha < .1f) return Task.CompletedTask;
            return OpenInformation(false, id, token);
        }

        private bool HasPickupCards => Banner != null && Banner.group == null && Banner.payment != SummonBanner.MysticMedals &&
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
            bool mystic = HasSelection(banner);
            view.Text("infoNoteTitle").text = L(IsGalaxy(banner) ? "info.galaxy_title" : mystic ? "info.mystic_title"
                : wishes ? "info.covenant_notes" : "info.pickup_notes");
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
                // Both UP names and the guarantee explanation may wrap. Keep each icon on its first line.
                label.enableWordWrapping = true;
                var rect = label.rectTransform;
                float height = Mathf.Clamp(label.preferredHeight, line.rect.height,
                    ((RectTransform)line.parent).rect.height - 4 * line.rect.height);
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, (line.rect.height - height) * .5f);
                y -= height - line.rect.height;
            }
            var pickup = HasPickupCards;
            view.LayoutRates(pickup, L(mystic || pickup && banner.guaranteeAfter > 0 ? "info.guarantee" : "info.notes"),
                ratesFirst: mystic);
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
            var banner = Banner;
            bool galaxy = IsGalaxy(banner);
            bool bonus = galaxy && HasBonus(banner);
            // Galaxy uses both columns for heroes. Each draw mode has its own denominator.
            var left = banner.entries ?? Array.Empty<SummonEntry>();
            var right = galaxy ? banner.bonusEntries ?? Array.Empty<SummonEntry>() : left;
            if (bonus) (left, right) = (right, left);
            var leftGroups = left.Where(entry => entry.kind == "hero").GroupBy(entry =>
                (Moonlight: galaxy || IsMoonlight(entry), Stars: entry.stars)).ToArray();
            var rightKind = galaxy ? "hero" : "artifact";
            var rightGroups = right.Where(entry => entry.kind == rightKind).GroupBy(entry =>
                (Moonlight: galaxy, Stars: entry.stars)).ToArray();
            // Keep the two item breakdowns on a common baseline, including when their grade counts differ.
            int gradeRows = Math.Max(leftGroups.Length, rightGroups.Length);
            float leftHeight = DrawProbabilityColumn("Hero", "hero", leftGroups, gradeRows,
                left.Sum(entry => (long)entry.weight), galaxy ? L(bonus ? "info.galaxy_bonus" : "info.galaxy_normal") : null);
            float rightHeight = DrawProbabilityColumn("Artifact", rightKind, rightGroups, gradeRows,
                right.Sum(entry => (long)entry.weight), galaxy ? L(bonus ? "info.galaxy_normal" : "info.galaxy_bonus") : null);
            var header = view.Panel("infoPickup");
            var extra = header.activeSelf ? ((RectTransform)header.transform).rect.height : 0;
            view.Items("infoItems").SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                extra + Mathf.Max(leftHeight, rightHeight));
            var scroll = view.Panel("infoRates").GetComponent<ScrollRect>();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1;
            return Task.CompletedTask;
        }

        private bool IsMoonlight(SummonEntry entry) => heroes.TryGetValue(entry.templateId, out var art)
            && art.elementId is "light" or "dark";

        private float DrawProbabilityColumn(string key, string kind,
            IGrouping<(bool Moonlight, int Stars), SummonEntry>[] groups, int gradeRows, long totalWeight, string heading)
        {
            string columnKey = "info" + key + "Column";
            Clear(columnKey);
            var column = view.Items(columnKey);
            var template = view.Panel("infoRowTemplate");
            string displayKind = L("entry." + kind);
            groups = groups.OrderBy(group => group.Key.Moonlight).ThenByDescending(group => group.Key.Stars).ToArray();
            string Grade((bool Moonlight, int Stars) group) => F("info.stars", group.Stars, group.Moonlight ? L("info.moonlight") : displayKind);
            view.Text("info" + key + "Total").text = F("info.total", heading ?? displayKind,
                Percent(groups.SelectMany(group => group).Sum(entry => (long)entry.weight), totalWeight));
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
                Row(Grade(group.Key), Percent(group.Sum(entry => (long)entry.weight), totalWeight), 30);
            y = gradeRows * 30;
            Row("", "", 8, divider: true);
            foreach (var group in groups)
            {
                Row(Grade(group.Key), "", 23);
                foreach (var entry in group.OrderByDescending(entry => entry.featured).ThenBy(entry => entry.templateId, StringComparer.Ordinal))
                    Row(Name(kind, entry.templateId), Percent(entry.weight, totalWeight), 23, entry.templateId);
            }
            return (98f + y) * scale;
        }
    }
}
