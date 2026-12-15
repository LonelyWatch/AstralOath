using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        private Task<BattleSkillPreviewDefinition> stageTask;
        private Task<TextAsset> rosterTask;
        private readonly List<GameButton> extraTabs = new();
        private RectTransform tabViewport;

        private void ClearExtraTabs()
        {
            foreach (var button in extraTabs)
            {
                if (!button) continue;
                button.gameObject.SetActive(false);
                Object.Destroy(button.gameObject);
            }
            extraTabs.Clear();
            if (tabViewport)
            {
                var original = view.Button(Up).transform;
                original.SetParent(tabViewport.parent, false);
                original.SetSiblingIndex(tabViewport.GetSiblingIndex());
                ((RectTransform)original).anchoredPosition = initialTab;
                Object.Destroy(tabViewport.gameObject);
                tabViewport = null;
            }
        }

        private Vector2 initialTab;
        private void RenderBannerTabs(bool covenant)
        {
            var pickups = state?.banners?.Where(item => !string.IsNullOrEmpty(item.featuredHero)).ToArray()
                ?? Array.Empty<SummonBanner>();
            var first = view.Button(Up);
            var normal = view.Button(Covenant);
            var origin = (RectTransform)first.transform;
            if (!tabViewport) initialTab = origin.anchoredPosition;
            var pitch = covenantPosition - initialTab;
            bool overflow = pickups.Length > 4;
            if (tabViewport && !overflow) ClearExtraTabs();
            if (overflow && !tabViewport)
            {
                ClearExtraTabs();
                tabViewport = view.CreatePickupScroll(origin, initialTab, pitch);
            }
            if (tabViewport)
            {
                var content = (RectTransform)origin.parent;
                content.sizeDelta = new Vector2(0, -pitch.y * pickups.Length);
                content.anchoredPosition = new Vector2(0, Mathf.Clamp(content.anchoredPosition.y, 0, -pitch.y * (pickups.Length - 4)));
            }
            first.gameObject.SetActive(pickups.Length > 0);
            first.interactable = pickups.Length > 0;
            normal.interactable = state?.banners?.Any(item => item.id == Covenant) == true;
            ((RectTransform)normal.transform).anchoredPosition = initialTab + pitch * Mathf.Min(4, pickups.Length);
            normal.transform.localScale = Vector3.one * (covenant ? 1.1f : 1f);
            view.Image(Covenant + "Poster").color = Tint(covenant);
            view.Panel(Covenant + "Selected").SetActive(covenant);
            for (int i = 0; i < pickups.Length; i++)
            {
                if (i > extraTabs.Count)
                {
                    var clone = Object.Instantiate(first, origin.parent, false);
                    clone.gameObject.name = NodeLabel.Format("Summon pickup " + i);
                    clone.transform.SetSiblingIndex(origin.GetSiblingIndex() + i);
                    extraTabs.Add(clone);
                    int index = i;
                    clone.onClick.AddListener(() =>
                    {
                        if (!clone.isActiveAndEnabled || !clone.IsInteractable()) return;
                        var pool = state.banners.Where(x => !string.IsNullOrEmpty(x.featuredHero)).ElementAtOrDefault(index);
                        if (pool != null) RunClick(_ => ChooseBanner(pool.id), false);
                    });
                }
                var button = i == 0 ? first : extraTabs[i - 1];
                button.gameObject.SetActive(true);
                ((RectTransform)button.transform).anchoredPosition = origin.anchoredPosition + i * pitch;
                var pool = pickups[i];
                bool selected = pool.id == bannerId;
                var feature = selected ? CurrentFeature : pool.featuredHeroes?.FirstOrDefault();
                string hero = feature?.heroId ?? pool.featuredHero;
                string art = feature?.poster ?? (hero == RaviHero ? "ravi" : hero == IseriaHero ? "iseria" : "hero");
                var image = view.PickupPoster(button, selected, state.ownedWishIds != null &&
                    state.wishHeroCandidates?.Contains(hero) == true && !state.ownedWishIds.Contains(hero));
                image.color = Tint(selected);
                if (art == "hero") images.Sprite(image, hero, CharacterSpriteUse.Wide);
                else
                {
                    images.Clear(image);
                    image.sprite = art == "ravi" ? view.Image("raviBanner").sprite : iseriaBanner;
                    image.enabled = image.sprite;
                }
                if (!selected) continue;
                var backdrop = view.Raw("featuredBackdropImage");
                backdrop.texture = art == "ravi" ? view.Image("raviBackdrop").sprite.texture : iseriaBackdrop;
                backdrop.uvRect = iseriaBackdropUv;
                backdrop.enabled = backdrop.texture != null;
            }
            for (int i = Mathf.Max(0, pickups.Length - 1); i < extraTabs.Count; i++)
                extraTabs[i].gameObject.SetActive(false);
        }

        private static Color Tint(bool active) => active ? Color.white : new Color32(160, 160, 160, 255);

        private SummonFeature CurrentFeature => Banner?.featuredHeroes is { Length: > 0 } rows
            ? rows[rotationIndex % rows.Length] : null;

        private bool PreviewPaused => !view.Panel("mainPage").activeSelf || openOverlay != null;

        private void UpdateFeaturedSkill()
        {
            var feature = CurrentFeature;
            string hero = feature?.heroId ?? Banner?.featuredHero;
            string key = string.IsNullOrEmpty(hero) ? null :
                $"{bannerId}/{hero}/{feature?.skillId}/{feature?.background}/{PreviewEnabled}";
            if (key != featuredSkillKey)
            {
                ReleaseFeaturedSkill();
                // Keep all three poster layers black while the next roster pack loads.
                if (fadeNext && key != null && PreviewEnabled) SetPosterOpacity(0f);
                else fadeNext = false;
                featuredSkillKey = key;
                nextPoster = Time.realtimeSinceStartupAsDouble + 5d;
                if (key != null && PreviewEnabled)
                {
                    featuredSkillScope = new BindingScope(screen.Token);
                    _ = LoadFeaturedSkillAsync(hero, feature, featuredSkillScope);
                }
            }
            featuredSkill?.SetState(true, PreviewPaused);
        }

        private async Task<SummonSkillLoop> LiveLoop(SummonFeature feature, BindingScope owner)
        {
            if (stageTask == null || stageTask.IsFaulted || stageTask.IsCanceled)
                stageTask = assets.LoadAsync<BattleSkillPreviewDefinition>(BattleSkillPreviewDefinition.StageAddress, screen);
            var stage = await stageTask;
            owner.Token.ThrowIfCancellationRequested();
            if (rosterTask == null || rosterTask.IsFaulted || rosterTask.IsCanceled)
                rosterTask = assets.LoadAsync<TextAsset>("battle/roster/index", screen);
            var index = await rosterTask;
            owner.Token.ThrowIfCancellationRequested();
            var roster = new BattleRosterAssets(assets, index, owner);
            await roster.SelectAsync(new[] { feature.heroId }, owner.Token);
            owner.Token.ThrowIfCancellationRequested();
            var cast = stage.ForSkill(roster, feature.heroId, feature.skillId, feature.background);
            owner.Add(() => Object.Destroy(cast));
            var live = ScriptableObject.CreateInstance<SummonSkillLoop>();
            owner.Add(() => Object.Destroy(live));
            live.Configure(cast, null);
            return live;
        }

        // Only servers predating featuredHeroes use the legacy pair of authored previews.
        private async Task<SummonSkillLoop> LegacyLoop(string hero, BindingScope owner)
        {
            var catalog = await (featuredSkillCatalog ??= ReadFeaturedSkillCatalogAsync());
            owner.Token.ThrowIfCancellationRequested();
            var entry = catalog?.Find(hero);
            if (catalog != null && entry == null) return null;
            var loop = await assets.LoadAsync<SummonSkillLoop>(entry?.address ?? SummonSkillLoop.Address, owner);
            return loop && loop.HeroId == hero && (entry == null || loop.GraphId == entry.graphId) ? loop : null;
        }

        private async Task LoadFeaturedSkillAsync(string hero, SummonFeature feature, BindingScope owner)
        {
            try
            {
                var loop = feature == null ? await LegacyLoop(hero, owner) : await LiveLoop(feature, owner);
                owner.Token.ThrowIfCancellationRequested();
                if (!loop || featuredSkillScope != owner) return;
                featuredSkill = loop.CreatePlayer(view.Raw("featuredSkillCanvas"), view.FeaturedSkillAudio, owner,
                    view.Group("featuredScenery"), view.Group("featuredActorLayer"), view.Group("featuredOfferLayer"));
                featuredSkill.RotateAtBlack = Banner?.featuredHeroes?.Length > 1;
                featuredSkill.SetState(true, PreviewPaused);
                if (fadeNext) featuredSkill.FadeInPoster();
            }
            catch (Exception error)
            {
                if (!owner.Token.IsCancellationRequested)
                    Debug.LogWarning($"Summon skill preview unavailable for {hero}: {error.Message}");
            }
            finally
            {
                if (featuredSkillScope == owner)
                {
                    fadeNext = false;
                    if (featuredSkill == null)
                    {
                        featuredSkillScope = null;
                        SetPosterOpacity(1f);
                        owner.Dispose();
                    }
                }
            }
        }

        private async Task<SummonSkillCatalog> ReadFeaturedSkillCatalogAsync()
        {
            TextAsset document;
            try { document = await assets.LoadAsync<TextAsset>(SummonSkillCatalog.Address, screen); }
            catch (InvalidOperationException) when (!screen.Token.IsCancellationRequested)
            {
                // Earlier content supplied one standalone loop without a catalog.
                return null;
            }
            return SummonSkillCatalog.Parse(document);
        }

        private void SetPosterOpacity(float opacity)
        {
            if (!view.Root) return;
            view.Group("featuredScenery").alpha = view.Group("featuredActorLayer").alpha =
                view.Group("featuredOfferLayer").alpha = opacity;
        }

        private void ReleaseFeaturedSkill()
        {
            var previous = featuredSkillScope;
            featuredSkillScope = null;
            featuredSkillKey = null;
            featuredSkill = null;
            previous?.Dispose();
            if (previous != null) SetPosterOpacity(1f);
        }

    }
}
