using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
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
        /// <summary>按卡池顺序更新左侧入口，分别设置誓约的本地化标题、选中态和滚动区域。</summary>
        /// <param name="covenant">bool，当前卡池为誓约召唤时为真。</param>
        /// <returns>void，直接刷新页签和点选状态。</returns>
        private void RenderBannerTabs(bool covenant)
        {
            var pickups = state?.banners?.Where(item => !string.IsNullOrEmpty(item.featuredHero)).ToArray()
                ?? Array.Empty<SummonBanner>();
            var first = view.Button(Up);
            var normal = view.Button(Covenant);
            var origin = (RectTransform)first.transform;
            if (!tabViewport) initialTab = origin.anchoredPosition;
            var pitch = covenantPosition - initialTab;
            var galaxy = state?.banners?.FirstOrDefault(IsGalaxy);
            int rows = galaxy == null ? 4 : 3;
            bool overflow = pickups.Length > rows;
            if (tabViewport && !overflow) ClearExtraTabs();
            if (overflow && !tabViewport)
            {
                ClearExtraTabs();
                tabViewport = view.CreatePickupScroll(origin, initialTab, pitch);
            }
            if (tabViewport)
            {
                tabViewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, -pitch.y * rows);
                var content = (RectTransform)origin.parent;
                content.sizeDelta = new Vector2(0, -pitch.y * pickups.Length);
                content.anchoredPosition = new Vector2(0, Mathf.Clamp(content.anchoredPosition.y, 0, -pitch.y * (pickups.Length - rows)));
            }
            first.gameObject.SetActive(pickups.Length > 0);
            first.interactable = pickups.Length > 0;
            normal.interactable = state?.banners?.Any(item => item.id == Covenant) == true;
            ((RectTransform)normal.transform).anchoredPosition = initialTab + pitch * Mathf.Min(rows, pickups.Length);
            RenderGalaxyTab(galaxy, normal, pitch);
            normal.transform.localScale = Vector3.one * (covenant ? 1.1f : 1f);
            var mark = view.Image("covenantMark");
            bool chinese = locale.TextLocale == "zh-Hans";
            mark.gameObject.SetActive(chinese);
            view.Text("covenantLabel").gameObject.SetActive(!chinese);
            // 两种字图的星芒与渐变分别取自选中和未选中画面，随页签共用裁切框。
            view.Image(Covenant + "Poster").color = covenant ? Color.white : new Color32(194, 194, 194, 255);
            mark.overrideSprite = covenant ? null : view.Image("covenantIdle").sprite;
            // 录屏中两张字图按实际像素采样，抵消父节点的选中缩放，避免细笔画被二次拉伸。
            mark.rectTransform.sizeDelta = mark.overrideSprite.rect.size * (.9f / normal.transform.localScale.x);
            mark.rectTransform.anchoredPosition = covenant ? new Vector2(4.69f, -.82f) : new Vector2(4.96f, 0);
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
                var feature = selected ? CurrentFeature : DisplayFeatures(pool).ElementAtOrDefault(ActiveSide(pool));
                string hero = feature?.heroId ?? pool.featuredHero;
                string art = feature?.poster ?? (hero == RaviHero ? "ravi" : hero == IseriaHero ? "iseria" : "hero");
                bool moon = art == "hero" && pool.payment == SummonBanner.MysticMedals;
                var acquired = state.acquiredWishIds ?? state.ownedWishIds;
                var image = view.PickupPoster(button, selected, acquired != null &&
                    state.wishHeroCandidates?.Contains(hero) == true && !acquired.Contains(hero), moon);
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
                backdrop.texture = moon
                    ? view.Image("moonBackdrop").sprite.texture
                    : art == "ravi" ? view.Image("raviBackdrop").sprite.texture : iseriaBackdrop;
                backdrop.uvRect = iseriaBackdropUv;
                backdrop.enabled = backdrop.texture != null;
            }
            for (int i = Mathf.Max(0, pickups.Length - 1); i < extraTabs.Count; i++)
                extraTabs[i].gameObject.SetActive(false);
            RenderMoon();
        }

        private bool inspectingMoon;

        private int moonFirst;

        private bool TryMoonHero(int side, out HomeHeroArt.Hero hero, out int grade)
        {
            hero = null;
            grade = 0;
            var pool = Banner;
            if (pool?.payment != SummonBanner.MysticMedals) return false;
            var row = DisplayFeatures(pool).ElementAtOrDefault(moonFirst + side);
            string id = row?.heroId ?? (side == 0 ? pool.featuredHero : null);
            if (string.IsNullOrEmpty(id) || !heroes.TryGetValue(id, out hero)) return false;
            grade = pool.entries?.FirstOrDefault(entry => entry.kind == "hero" && entry.templateId == id)?.stars
                ?? hero.growth?.nativeStars ?? 5;
            return true;
        }

        private void RenderMoon()
        {
            int count = DisplayFeatures(Banner).Length;
            int current = HasSelection(Banner) ? ActiveSide(Banner) : count > 0 ? rotationIndex % count : 0;
            // Keep the inspected pair stable. An odd last hero shares the final pair with its predecessor.
            if (current == 0 || current < moonFirst || current > moonFirst + 1 || moonFirst + 1 >= count)
                moonFirst = Mathf.Max(0, Mathf.Min(current - current % 2, count - 2));
            bool visible = TryMoonHero(0, out var first, out int firstGrade);
            bool pair = TryMoonHero(1, out var second, out int secondGrade);
            view.ShowMoon(visible, visible && pair);
            if (visible)
            {
                bool CanChange(int grade) => HasSelection(Banner) &&
                    Banner.featuredHeroes.Count(item => item.stars == grade) > 1;
                view.ShowChoiceHint(false, CanChange(5) ? L("moon.edit") : null);
                view.ShowChoiceHint(true, CanChange(4) ? L("moon.edit") : null);
                view.Panel("artifactFrame").SetActive(false);
                view.Text("bannerTitle").text = Banner.title;
            }
            BindSlot("", first, firstGrade, moonFirst == current);
            BindSlot("2", second, secondGrade, moonFirst + 1 == current);

            void BindSlot(string suffix, HomeHeroArt.Hero hero, int grade, bool selected)
            {
                var avatar = view.MoonAvatar(suffix);
                var face = avatar.Require<Image>("face");
                if (hero == null)
                {
                    images.Clear(face);
                    SetImage(face, null);
                    return;
                }
                view.Group("moonSlot" + suffix).alpha = selected ? 1f : .64f;
                view.Panel("moonLight" + suffix).SetActive(selected);
                view.Button("moonSelect" + suffix).gameObject.SetActive(pair);
                view.Text("moonName" + suffix).text = hero.name;
                SetImage(avatar.Require<Image>("role"), hero.role);
                SetImage(view.Image("moonElement" + suffix), hero.element);
                HeroAvatarBinder.ShowStars(avatar, grade);
                var sprite = moonFaces?.Get(hero.id);
                if (sprite)
                {
                    images.Clear(face);
                    SetImage(face, sprite);
                }
                else images.Thumb(face, hero.id);
            }
        }

        // The poster rotates independently. Only an explicit confirmation changes the offer.
        private Task SelectMoon(int side)
        {
            if (PreviewPaused || openOverlay || !TryMoonHero(side, out _, out _)) return Task.CompletedTask;
            if (HasSelection(Banner)) return OpenMoonChoices(side);
            return SwitchBanner(Banner, moonFirst + side);
        }

        // The banner magnifier previews the acquisition scene without drawing an item.
        private Task InspectMoon(int side)
        {
            if (PreviewPaused || openOverlay || !TryMoonHero(side, out var hero, out int grade)) return Task.CompletedTask;
            inspectingMoon = true;
            ShowPanel("revealPanel");
            player.ShowRewardDetail(false, view.Image("revealArt").rectTransform);
            BindMiniature(hero);
            FillReveal(new SummonReward { kind = "hero", templateId = hero.id, stars = grade });
            view.Button("skip").gameObject.SetActive(false);
            view.Button("next").gameObject.SetActive(true);
            view.Text("nextLabel").text = L("moon.return");
            return Task.CompletedTask;
        }

        private bool CloseMoonInspection()
        {
            if (!inspectingMoon) return false;
            inspectingMoon = false;
            ResetReveal();
            player.Stop();
            if (view.Music) player.PlayTheme(view.Music, ceremony: false);
            ShowPanel(null);
            RenderMain();
            return true;
        }

        private static Color Tint(bool active) => active ? Color.white : new Color32(160, 160, 160, 255);

        private SummonFeature CurrentFeature => DisplayFeatures(Banner) is { Length: > 0 } rows
            ? rows[rotationIndex % rows.Length] : null;

        // The modal layer owns input only. The poster, skill, voice and rotation share
        // one clock until the full-page reveal or result actually replaces this page.
        private bool PreviewPaused => !view.Panel("mainPage").activeInHierarchy;

        private void UpdateFeaturedSkill()
        {
            var feature = CurrentFeature;
            string hero = feature?.heroId ?? Banner?.featuredHero;
            string key = string.IsNullOrEmpty(hero) ? null :
                $"{bannerId}/{hero}/{feature?.skillId}/{feature?.background}";
            if (key != featuredSkillKey)
            {
                ReleaseFeaturedSkill();
                // Keep all three poster layers black while the next roster pack loads.
                if (fadeNext && key != null) SetPosterOpacity(0f);
                else fadeNext = false;
                featuredSkillKey = key;
                nextPoster = Time.realtimeSinceStartupAsDouble + 5d;
                if (key != null)
                {
                    featuredSkillScope = new BindingScope(screen.Token);
                    _ = LoadFeaturedSkillAsync(hero, feature, featuredSkillScope);
                }
            }
            featuredSkill?.SetState(true, PreviewPaused);
        }

        private Task<BattleSkillPreviewDefinition> LoadStage()
        {
            if (stageTask == null || stageTask.IsFaulted || stageTask.IsCanceled)
                stageTask = assets.LoadAsync<BattleSkillPreviewDefinition>(BattleSkillPreviewDefinition.StageAddress, screen);
            return stageTask;
        }

        private async Task<SummonSkillLoop> LiveLoop(SummonFeature feature, BindingScope owner)
        {
            var stage = await LoadStage();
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
                featuredSkill.KeepDimStage = Banner?.payment != SummonBanner.MysticMedals;
                featuredSkill.RotateAtBlack = DisplayFeatures(Banner).Length > 1;
                featuredSkill.SetState(true, PreviewPaused);
                if (fadeNext) featuredSkill.FadeInPoster();
                if (openOverlay == view.Panel("infoPanel") && HasPickupCards)
                    view.Button("infoPreview").gameObject.SetActive(true);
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
