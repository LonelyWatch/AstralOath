using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        private GameButton galaxyTab;
        private string galaxyId;
        private GalaxyStage galaxyStage;
        private SummonBanner choiceOffer;
        private MoonChoices moonChoices;
        private string pendingTarget;

        private static bool HasSelection(SummonBanner banner) =>
            banner?.payment == SummonBanner.MysticMedals &&
            !string.IsNullOrEmpty(banner.selectedFive) && !string.IsNullOrEmpty(banner.selectedFour);

        private static int ActiveSide(SummonBanner banner) => banner?.guaranteeStars == 4 ? 1 : 0;
        private static string ActiveTarget(SummonBanner banner) =>
            ActiveSide(banner) == 0 ? banner.selectedFive : banner.selectedFour;

        private static SummonFeature[] DisplayFeatures(SummonBanner banner)
        {
            if (banner?.group != null) return Array.Empty<SummonFeature>();
            var rows = banner?.featuredHeroes ?? Array.Empty<SummonFeature>();
            if (!HasSelection(banner)) return rows;
            // The network snapshot is immutable for a given selection. Never rotate through unselected candidates.
            return banner.displayPair ??= new[] {
                rows.First(row => row.heroId == banner.selectedFive),
                rows.First(row => row.heroId == banner.selectedFour)
            };
        }

        private static bool IsGalaxy(SummonBanner banner) => banner?.payment == SummonBanner.GalaxyBookmarks;
        private static bool HasBonus(SummonBanner banner) => IsGalaxy(banner) && banner.bonusAvailable > 0;
        private static int BatchCount(SummonBanner banner) => !IsGalaxy(banner) ? 10 :
            HasBonus(banner) ? 0 : Mathf.Clamp(banner.bonusAfter - banner.bonusProgress, 0, 10);

        private static int QuoteCost(SummonBanner banner, SummonRequest request) =>
            request.payment is Free or SummonBanner.GalaxyBonus ? 0 : banner.bookmarksPerDraw * request.count;

        /// <summary>根据服务端报价显示月光召唤入口，复用已创建的舞台。</summary>
        /// <param name="galaxy">SummonBanner，月光召唤报价，未开放时为 null。</param>
        /// <param name="normal">GameButton，提供页签布局的誓约召唤按钮。</param>
        /// <param name="pitch">Vector2，两个相邻页签之间的坐标增量。</param>
        /// <returns>void，同步入口位置、点击目标与选中状态。</returns>
        private void RenderGalaxyTab(SummonBanner galaxy, GameButton normal, Vector2 pitch)
        {
            if (galaxy == null)
            {
                galaxyStage?.Show(false);
                if (galaxyTab) galaxyTab.gameObject.SetActive(false);
                return;
            }
            galaxyId = galaxy.id;
            if (!galaxyTab)
            {
                galaxyTab = Object.Instantiate(normal, normal.transform.parent, false);
                galaxyTab.name = "GalaxyTab";
                galaxyTab.onClick.AddListener(() => RunClick(_ => ChooseBanner(galaxyId), false));
                bool chinese = locale.TextLocale == "zh-Hans";
                galaxyStage = new GalaxyStage(view, galaxyTab, galaxy.title, L("galaxy.tagline"),
                    F("galaxy.cycle", galaxy.bonusAfter), chinese && galaxy.title == L("galaxy.title"),
                    chinese && galaxy.bonusAfter == 20, presentation);
            }
            galaxyTab.gameObject.SetActive(true);
            galaxyTab.interactable = true;
            ((RectTransform)galaxyTab.transform).anchoredPosition = ((RectTransform)normal.transform).anchoredPosition + pitch;
            galaxyStage.Show(bannerId == galaxy.id);
        }

        private Task OpenMoonChoices(int side)
        {
            if (api.Pending != null) return Recover(screen.Token);
            var offer = Banner;
            int grade = side == 0 ? 5 : 4;
            var rows = offer.featuredHeroes.Where(row => row.stars == grade).ToArray();
            if (rows.Length == 0 || rows.Length == 1 && side == ActiveSide(offer)) return Task.CompletedTask;
            int remaining = side == 0 ? offer.fiveGuaranteeAfter - offer.fiveMisses :
                offer.fourGuaranteeAfter - offer.fourMisses;
            choiceOffer = offer;
            var current = ActiveTarget(offer);
            pendingTarget = side == 0 ? offer.selectedFive : offer.selectedFour;
            moonChoices = new MoonChoices(view, rows.Length, L("moon.choose"), F("moon.message", grade),
                F("moon.remaining", Math.Max(0, remaining)), L("moon.change"));
            var sheet = moonChoices;
            sheet.Confirm.onClick.AddListener(() => RunClick(SaveMoonChoice, false));
            sheet.Cancel.onClick.AddListener(() => RunClick(_ => CloseMoonChoices(), false));
            foreach (var candidate in rows)
            {
                string id = candidate.heroId;
                var cell = sheet.AddHero(id);
                if (!heroes.TryGetValue(id, out var hero))
                {
                    cell.Button.interactable = false;
                    continue;
                }
                cell.Label.text = hero.name;
                SetImage(cell.Avatar.Require<Image>("role"), hero.role);
                SetImage(cell.Element, hero.element);
                HeroAvatarBinder.ShowStars(cell.Avatar, grade);
                images.Thumb(cell.Face, id);
                cell.Button.onClick.AddListener(() =>
                {
                    if (busy || moonChoices != sheet) return;
                    pendingTarget = id;
                    sheet.Highlight(id, current);
                });
            }
            sheet.Highlight(pendingTarget, current);
            openOverlay = view.Panel("confirmPanel");
            layers.ShowOverlay(openOverlay, CloseMoonChoices);
            if (FadePanel != null) _ = FadePanel(openOverlay, true);
            return Task.CompletedTask;
        }

        private bool ChoosingCurrentOffer() => choiceOffer != null && Banner?.id == choiceOffer.id &&
            Banner.revision == choiceOffer.revision;

        private async Task SaveMoonChoice(CancellationToken token)
        {
            if (!ChoosingCurrentOffer() || pendingTarget == ActiveTarget(choiceOffer)) return;
            var target = pendingTarget;
            var offer = choiceOffer;
            drawGeneration++;
            SummonState fresh;
            try
            {
                fresh = await api.SelectAsync(offer, target, token);
                token.ThrowIfCancellationRequested();
                var changed = fresh.banners?.FirstOrDefault(b => b.id == offer.id);
                if (!HasSelection(changed) || ActiveTarget(changed) != target)
                    throw new IOException("Inconsistent summon selection.");
            }
            catch (Exception error) when ((error is IOException or HttpRequestException) && !token.IsCancellationRequested)
            {
                // A timed out PUT might have reached the server. Re-read instead of guessing the new revision.
                DismissMoonChoices();
                await ReadState(token);
                token.ThrowIfCancellationRequested();
                SetStatus(error is SummonRequestException { Status: 409 } ? "status.changed" : "status.error");
                return;
            }
            await CloseMoonChoices();
            token.ThrowIfCancellationRequested();
            state = fresh;
            bannerId = offer.id;
            await SwitchBanner(Banner, ActiveSide(Banner), force: true);
        }

        private async Task CloseMoonChoices()
        {
            if (moonChoices != null && await FadeOutOverlay()) DismissMoonChoices();
        }

        private void DismissMoonChoices()
        {
            if (moonChoices == null) return;
            ShowPanel(null);
            ClearMoonChoices();
        }

        private void ClearMoonChoices()
        {
            if (moonChoices == null) return;
            foreach (var cell in moonChoices.Cells)
                if (cell.Face) images.Clear(cell.Face);
            moonChoices.Dispose();
            moonChoices = null;
            pendingTarget = null;
            choiceOffer = null;
        }

        private void ReleaseMoonControls()
        {
            ClearMoonChoices();
            galaxyStage?.Dispose();
            galaxyStage = null;
            if (galaxyTab)
            {
                galaxyTab.gameObject.SetActive(false);
                Object.Destroy(galaxyTab.gameObject);
            }
            galaxyTab = null;
        }
    }
}
